using System.Buffers.Binary;
using System.Diagnostics;
using System.Numerics;
using GtTelemetry.Core.Azimuth;

namespace GtTelemetry.Core.Gta;

/// <summary>Where the player sits, as VODKA's vehicle controls tell it (crates/larp-hle/src/vehicle.rs).</summary>
public enum GtaSeat { None, Driver, BoatDriver, AircraftPilot, Passenger }

/// <summary>The player's vehicle this instant: its rows (unit vectors as the game stores them) and its position.</summary>
public readonly record struct GtaPose(Vector3 Row0, Vector3 Row1, Vector3 Row2, Vector3 Position);

/// <summary>One look at the game: where the player sits, and the vehicle's pose when in one.</summary>
public readonly record struct GtaLook(bool InPlay, GtaSeat Seat, uint VehicleType, ulong Vehicle, GtaPose? Pose);

/// <summary>
/// GTA VI (build 1.0.2.1) in VODKA, read from vodka.exe from the outside, read-only. The game runs as a module of
/// vodka.exe (larp-image-<build>.dll: game_scarlett_master.exe as VODKA prepares it, mapped with LoadLibrary), so its globals are at the module's base plus the RVAs
/// VODKA's own vehicle controls use (crates/larp-hle/src/vehicle.rs, ported as is: pause flags, the local player, the
/// ECS components that say which vehicle the player is in and whether they drive it). The vehicle's pose is the
/// rotation and position block in the vehicle object, found by its shape (three unit rows at right angles, then a
/// position), not by a fixed offset.
/// </summary>
public sealed class GtaGame : IDisposable
{
    /// <summary>VODKA's process, by name: vodka-continued.exe (the fork carried on after VODKA ended) or vodka.exe.</summary>
    public static readonly string[] ProcessNames = ["vodka-continued", "vodka"];

    /// <summary>Running VODKA processes, the newest name first.</summary>
    public static Process[] FindProcesses() => ProcessNames.SelectMany(Process.GetProcessesByName).ToArray();

    /// <summary>VODKA is running.</summary>
    public static bool IsRunning()
    {
        var found = FindProcesses();
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    /// <summary>VODKA maps the title from its cache as larp-image-&lt;first 16 hex digits of its BLAKE3&gt;.dll.</summary>
    public const string ModulePrefix = "larp-image-";

    /// <summary>Build 1.0.2.1, the one these addresses are for (as VODKA's vehicle.rs checks it).</summary>
    public const string Build = "b99f876b74d4a77f";

    // vehicle.rs, build 1.0.2.1 (RVAs from the image base).
    private const ulong UiFrontendActive = 0x0984_8c01;
    private const ulong UserPause = 0x0abb_e2e0;
    private const ulong MenuPause = 0x0abb_e2e1;
    private const ulong SysPause = 0x0744_6278;
    private const ulong LocalPlayer = 0x0ab5_6e38;
    private const byte EntityTypeVehicle = 2;
    private const byte EntityTypePed = 3;
    private const uint InvalidHandleIdx = 0x0001_ffff;
    private const byte ModelTypeMask = 0x07;
    private const byte ModelTypeVehicle = 5;
    private const ulong VehModelTypeOff = 0x1dc;
    private const uint VehTypeAircraftMask = 0x62;
    private const uint VehTypeBoatMask = 0x0e00;
    private const ulong PedCompStride = 0x0abb_eecc;
    private const ulong PedCompMap = 0x0abb_eed8;
    private const ulong PedCompPools = 0x0abb_eee8;
    private const int PedCompVehAlt = 0x46;
    private const int PedCompVehicle = 0x47;
    private const uint PedInVehicleBit = 0x20;
    private const ulong PedPool = 0x0abb_6918;
    private const ulong EntityPoolPed = 0x0abb_e7d8;
    private const ulong GlobalCompRegistry = 0x0abb_f3b0;
    private const ulong GlobalCompRegStride = 0x238;
    private const ulong VehSeatCompSlotOff = 0x77;

    /// <summary>How much of the vehicle object is searched for its pose.</summary>
    public const int PoseSearch = 0x1000;

    private readonly GameProcess process;
    private int poseOffset = -1;

    private GtaGame(GameProcess process, ulong imageBase, int imageSize)
    {
        this.process = process;
        ImageBase = imageBase;
        ImageSize = imageSize;
    }

    public ulong ImageBase { get; }

    public int ImageSize { get; }

    public int Pid => process.Pid;

    public bool HasExited => process.HasExited;

    /// <summary>Where the pose sits in the vehicle object, once found (-1 until then).</summary>
    public int PoseOffset => poseOffset;

    /// <summary>Attaches to a running vodka.exe with the game mapped, or explains why not.</summary>
    public static GtaGame? Attach(out string? why)
    {
        why = null;
        var found = FindProcesses();
        if (found.Length == 0)
        {
            why = "VODKA isn't running.";
            return null;
        }
        foreach (var p in found)
        {
            ProcessModule? module = null;
            try
            {
                // VODKA Continued maps several images (the game and its helpers); the supported build's is the one.
                foreach (ProcessModule m in p.Modules)
                    if (m.ModuleName.StartsWith(ModulePrefix, StringComparison.OrdinalIgnoreCase)
                        && (module == null || m.ModuleName.Contains(Build, StringComparison.OrdinalIgnoreCase)))
                        module = m;
            }
            catch (Exception ex)
            {
                why = $"Couldn't look inside VODKA ({ex.Message}). If VODKA runs as administrator, run this app as administrator too.";
                continue;
            }
            if (module == null)
            {
                why ??= "VODKA is running but the game isn't loaded yet.";
                continue;
            }
            if (!module.ModuleName.Contains(Build, StringComparison.OrdinalIgnoreCase))
            {
                why = $"This GTA VI build ({module.ModuleName}) isn't supported; only 1.0.2.1 ({Build}) is.";
                continue;
            }
            var gp = GameProcess.Attach(p);
            if (gp == null)
            {
                why = "Couldn't open VODKA to read it.";
                continue;
            }
            return new GtaGame(gp, (ulong)module.BaseAddress, module.ModuleMemorySize);
        }
        return null;
    }

    /// <summary>Where the player is and, when in a vehicle, its pose. Every pointer is checked as VODKA checks it; a read
    /// that fails reads as "not in play".</summary>
    public GtaLook Look()
    {
        if (!InPlay()) return default;
        if (!U64(ImageBase + LocalPlayer, out ulong player) || !PtrOk(player)) return new(true, GtaSeat.None, 0, 0, null);
        if (!U32(player + 0x9c, out uint handle)) return new(true, GtaSeat.None, 0, 0, null);
        if (VehiclePedIsIn(player, handle) is not ulong veh) return new(true, GtaSeat.None, 0, 0, null);
        uint type = VehicleModelType(veh) ?? uint.MaxValue;
        var seat = IsDriverOf(veh, player) ? ClassifyDriverSeat(type) : GtaSeat.Passenger;
        return new(true, seat, type, veh, Pose(veh));
    }

    private bool InPlay() =>
        U8(ImageBase + UiFrontendActive, out byte ui) && ui == 0
        && U8(ImageBase + UserPause, out byte up) && up == 0
        && U8(ImageBase + MenuPause, out byte mp) && mp == 0
        // Not the system pause (SysPause): it's set whenever the game's window isn't in front, and the game still runs
        // then (driving with a wheel while another window has focus).
        && U64(ImageBase + LocalPlayer, out ulong lp) && lp != 0;

    // ---- the vehicle's pose ----

    private GtaPose? Pose(ulong veh)
    {
        if (poseOffset >= 0 && ReadPose(veh, poseOffset) is { } known) return known;
        var block = new byte[PoseSearch];
        if (!process.Read(veh, block)) return null;
        int at = FindPose(block);
        if (at < 0) return null;
        poseOffset = at;
        return PoseAt(block, at);
    }

    private GtaPose? ReadPose(ulong veh, int offset)
    {
        Span<byte> b = stackalloc byte[64];
        if (!process.Read(veh + (ulong)offset, b)) return null;
        return PoseAt(b, 0) is { } p && LooksLikePose(p) ? p : null;
    }

    /// <summary>The first 16-byte-aligned offset holding a pose: three rows of four floats whose first three are unit
    /// vectors at right angles, then a position that isn't zero and is inside any plausible map. -1 if none.</summary>
    public static int FindPose(ReadOnlySpan<byte> block)
    {
        for (int at = 0; at + 64 <= block.Length; at += 16)
            if (PoseAt(block, at) is { } p && LooksLikePose(p)) return at;
        return -1;
    }

    private static GtaPose? PoseAt(ReadOnlySpan<byte> b, int at)
    {
        return new GtaPose(Row(b, at), Row(b, at + 16), Row(b, at + 32), Row(b, at + 48));
    }

    private static Vector3 Row(ReadOnlySpan<byte> b, int at) => new(F(b, at), F(b, at + 4), F(b, at + 8));

    private static float F(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadSingleLittleEndian(b[at..]);

    public static bool LooksLikePose(GtaPose p)
    {
        static bool Unit(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && MathF.Abs(v.Length() - 1) < 0.01f;
        if (!Unit(p.Row0) || !Unit(p.Row1) || !Unit(p.Row2)) return false;
        if (MathF.Abs(Vector3.Dot(p.Row0, p.Row1)) > 0.01f || MathF.Abs(Vector3.Dot(p.Row0, p.Row2)) > 0.01f || MathF.Abs(Vector3.Dot(p.Row1, p.Row2)) > 0.01f)
            return false;
        // An identity block (a default transform somewhere in the object) isn't the vehicle's.
        if (p.Row0 == Vector3.UnitX && p.Row1 == Vector3.UnitY && p.Row2 == Vector3.UnitZ && p.Position == Vector3.Zero) return false;
        var pos = p.Position;
        if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y) || !float.IsFinite(pos.Z)) return false;
        float far = MathF.Max(MathF.Abs(pos.X), MathF.Max(MathF.Abs(pos.Y), MathF.Abs(pos.Z)));
        return far > 1 && far < 100_000;
    }

    // ---- is the world moving? ----

    /// <summary>Bytes either side of the vehicle checked for movement: the vehicle sits among others (each with its own
    /// pose), so this covers the cars around it.</summary>
    public const int WorldSpan = 0x2000;

    /// <summary>A fingerprint of every pose's position around the vehicle. It stays the same only while nothing there
    /// moves: the game is paused (pause menu, map), since traffic and AI cars move even when the player stands still.
    /// Null if it couldn't be read.</summary>
    public ulong? WorldSignature(ulong veh)
    {
        var block = new byte[2 * WorldSpan];
        ulong start = veh - WorldSpan;
        if (!process.Read(start, block))
        {
            block = new byte[WorldSpan];
            start = veh;
            if (!process.Read(start, block)) return null;
        }
        return Signature(block);
    }

    /// <summary>The positions of every pose in the block, hashed (FNV-1a).</summary>
    public static ulong Signature(ReadOnlySpan<byte> block)
    {
        ulong hash = 14695981039346656037;
        for (int at = 0; at + 64 <= block.Length; at += 16)
        {
            if (PoseAt(block, at) is not { } p || !LooksLikePose(p)) continue;
            foreach (byte b in block.Slice(at + 48, 12))
                hash = (hash ^ b) * 1099511628211;
        }
        return hash;
    }

    // ---- vehicle.rs, ported ----

    private static bool PtrOk(ulong at) => at >= 0x1_0000 && (at >> 47) == 0 && (at & 3) == 0;

    private static bool PtrOkU16(ulong at) => at >= 0x1_0000 && (at >> 47) == 0 && (at & 1) == 0;

    private ulong? EcsSlotPtr(ulong entIdx, ulong stride, ulong map, ulong pools, ulong compId)
    {
        if (entIdx >= 0x1_0000 || stride == 0 || stride > 0x400 || compId >= stride || !PtrOkU16(map) || !PtrOk(pools)) return null;
        if (!U16(map + (entIdx * stride + compId) * 2, out ushort slot) || slot == 0xffff) return null;
        if (!U64(pools + compId * 16, out ulong poolBase) || !U64(pools + compId * 16 + 8, out ulong elemSize)) return null;
        if (!PtrOk(poolBase) || elemSize < 1 || elemSize > 0x4_0000) return null;
        ulong comp = poolBase + slot * elemSize;
        return PtrOk(comp) ? comp : null;
    }

    private ulong? PedComp(uint pedHandle, int compId)
    {
        if ((pedHandle & 0x003e_0000) != 0x0006_0000) return null;
        if (!U32(ImageBase + PedCompStride, out uint stride) || !U64(ImageBase + PedCompMap, out ulong map) || !U64(ImageBase + PedCompPools, out ulong pools))
            return null;
        return EcsSlotPtr(pedHandle & InvalidHandleIdx, stride, map, pools, (ulong)compId);
    }

    private ulong? PedFromPoolRef(uint pedRef)
    {
        uint idx = pedRef & InvalidHandleIdx;
        if (idx == InvalidHandleIdx) return null;
        if (!U64(ImageBase + PedPool, out ulong pool) || !PtrOk(pool))
            if (!U64(ImageBase + EntityPoolPed, out pool) || !PtrOk(pool)) return null;
        if (!U64(pool, out ulong storage) || !U32(pool + 0x08, out uint elemSize) || !U64(pool + 0x28, out ulong flagsPtr) || !U32(pool + 0x30, out uint occMask))
            return null;
        if (!PtrOk(storage) || !PtrOk(flagsPtr) || occMask == 0 || elemSize < 1 || elemSize > 0x4_0000) return null;
        if (!U32(flagsPtr + (ulong)idx * 4, out uint flag)) return null;
        if ((flag & occMask) != occMask || (flag & 0x07fe_0000) != (pedRef & 0xfffe_0000)) return null;
        ulong ped = storage + (ulong)idx * elemSize;
        return PtrOk(ped) && U8(ped + 0x30, out byte t) && t == EntityTypePed ? ped : null;
    }

    private ulong? VehiclePedIsIn(ulong player, uint pedHandle)
    {
        if (!U8(player + 0x30, out byte type) || type != EntityTypePed) return null;
        if (PedComp(pedHandle, PedCompVehicle) is ulong comp
            && U32(comp + 0x10, out uint flags) && U64(comp + 0x898, out ulong veh)
            && (flags & PedInVehicleBit) != 0 && IsVehicle(veh))
            return veh;
        if (PedComp(pedHandle, PedCompVehAlt) is ulong alt
            && U8(alt + 0xdb2, out byte inside) && (inside & 1) != 0
            && U64(alt + 0xda0, out ulong veh2) && IsVehicle(veh2))
            return veh2;
        return null;
    }

    private bool IsVehicle(ulong veh) => PtrOk(veh) && U8(veh + 0x30, out byte t) && t == EntityTypeVehicle;

    private ulong? VehSeatComp(uint vehHandle)
    {
        if ((vehHandle & 0x003e_0000) != 0x0004_0000) return null;
        ulong entIdx = vehHandle & InvalidHandleIdx;
        ulong typeIdx = (vehHandle >> 17) & 0x1f;
        ulong reg = ImageBase + GlobalCompRegistry + typeIdx * GlobalCompRegStride;
        if (!U32(reg + 0x14, out uint stride) || !U8(reg + VehSeatCompSlotOff, out byte compSlot) || compSlot == 0xff) return null;
        if (!U64(reg + 0x20, out ulong map) || !U64(reg + 0x30, out ulong pools)) return null;
        return EcsSlotPtr(entIdx, stride, map, pools, compSlot);
    }

    private bool IsDriverOf(ulong veh, ulong player)
    {
        if (!U32(veh + 0x9c, out uint vehHandle) || VehSeatComp(vehHandle) is not ulong seatComp) return false;
        ulong seatMgr = seatComp + 0x40;
        if (!U8(seatMgr, out byte driverSeat) || driverSeat > 0x0f) return false;
        if (!U32(seatMgr + 0x44 + (ulong)driverSeat * 4, out uint pedRef)) return false;
        return PedFromPoolRef(pedRef) == player;
    }

    private uint? VehicleModelType(ulong veh)
    {
        veh &= ~0x0fUL;
        if (!PtrOk(veh) || !U64(veh + 0x20, out ulong modelInfo) || !PtrOk(modelInfo)) return null;
        if (!U8(modelInfo + 0x99, out byte mt) || (mt & ModelTypeMask) != ModelTypeVehicle) return null;
        return U32(modelInfo + VehModelTypeOff, out uint t) ? t : null;
    }

    public static GtaSeat ClassifyDriverSeat(uint vehType) =>
        vehType <= 31 && ((VehTypeAircraftMask >> (int)vehType) & 1) != 0 ? GtaSeat.AircraftPilot
        : vehType <= 31 && ((VehTypeBoatMask >> (int)vehType) & 1) != 0 ? GtaSeat.BoatDriver
        : GtaSeat.Driver;

    // ---- reads ----

    private bool U8(ulong at, out byte v)
    {
        Span<byte> b = stackalloc byte[1];
        v = 0;
        if (!process.Read(at, b)) return false;
        v = b[0];
        return true;
    }

    private bool U16(ulong at, out ushort v)
    {
        Span<byte> b = stackalloc byte[2];
        v = 0;
        if (!process.Read(at, b)) return false;
        v = BinaryPrimitives.ReadUInt16LittleEndian(b);
        return true;
    }

    private bool U32(ulong at, out uint v) => process.TryU32(at, out v);

    private bool U64(ulong at, out ulong v) => process.TryU64(at, out v);

    public void Dispose() => process.Dispose();
}
