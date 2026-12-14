using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace GtTelemetry.App.Input;

/// <summary>
/// GTA VI's pad inside VODKA: the SimEffectsPad mod (SimEffectsPad/src/pad.c), loaded by VODKA from its mods folder,
/// plugs a gamepad into VODKA's SDL while this app asks for one and gives it the state written here. Shared memory,
/// named <see cref="MappingName"/>, which this app makes and the mod opens; the layout is the mod's <c>Shared</c>.
/// </summary>
public sealed class InGamePad : IDisposable
{
    public const string MappingName = @"Local\SimEffectsTelemetry.GtaPad";
    private const uint Magic = 0x44504553;   // "SEPD"
    private const uint Version = 1;
    private const int Size = 4096;

    // The app's part.
    private const int OMagic = 0, OVersion = 4, OSeq = 8, OActive = 12, OAppQpc = 16, OAxes = 24, OButtons = 36;
    // The mod's part.
    private const int OModVersion = 40, OModState = 44, OModQpc = 48, ORumbleLow = 56, ORumbleHigh = 58,
        OAppliedQpc = 64, OAppliedFrom = 72, OModPid = 84;
    private const int OAppBeat = 88;

    /// <summary>SDL's gamepad buttons, by the names the bindings use (their numbers are the bits).</summary>
    private static readonly (string Name, int Bit)[] Buttons =
    [
        ("a", 0), ("b", 1), ("x", 2), ("y", 3), ("view", 4), ("menu", 6), ("ls", 7), ("rs", 8), ("lb", 9), ("rb", 10),
        ("up", 11), ("down", 12), ("left", 13), ("right", 14),
    ];

    private readonly MemoryMappedFile? map;
    private readonly MemoryMappedViewAccessor? view;
    private uint seq;
    private PadOutput? sent;
    private long lastApplied;
    private double latencyMs = double.NaN;

    public InGamePad()
    {
        try
        {
            map = MemoryMappedFile.CreateOrOpen(MappingName, Size, MemoryMappedFileAccess.ReadWrite);
            view = map.CreateViewAccessor(0, Size);
            view.Write(OActive, 0u);
            view.Write(OVersion, Version);
            view.Write(OMagic, Magic);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            view?.Dispose();
            map?.Dispose();
            view = null;
            map = null;
        }
    }

    public enum ModState : uint { Starting = 0, WaitingForSdl = 1, Plugged = 2, Refused = 3, Idle = 4 }

    /// <summary>The mod is running in VODKA (it marked the shared memory in the last second).</summary>
    public bool ModRunning => view != null && view.ReadUInt32(OModVersion) == Version
        && Stopwatch.GetTimestamp() - view.ReadInt64(OModQpc) < Stopwatch.Frequency;

    public ModState State => view == null ? ModState.Starting : (ModState)view.ReadUInt32(OModState);

    /// <summary>The VODKA process the mod runs in.</summary>
    public int ModPid => view == null ? 0 : (int)view.ReadUInt32(OModPid);

    /// <summary>The pad is plugged into the game.</summary>
    public bool IsConnected => ModRunning && State == ModState.Plugged;

    /// <summary>The game's rumble on the pad, 0-255.</summary>
    public byte Large => IsConnected ? (byte)(view!.ReadUInt16(ORumbleLow) >> 8) : (byte)0;

    public byte Small => IsConnected ? (byte)(view!.ReadUInt16(ORumbleHigh) >> 8) : (byte)0;

    /// <summary>From writing a state here to the game's SDL taking it, ms, averaged; NaN until measured.</summary>
    public double LatencyMs => latencyMs;

    /// <summary>Asks for the pad (true) or for it to go (false). Call often: the mod unplugs it when this app stops
    /// writing for half a second.</summary>
    public void Want(bool on)
    {
        if (view == null) return;
        view.Write(OActive, on ? 1u : 0u);
        view.Write(OAppBeat, Stopwatch.GetTimestamp());
        if (!on) { sent = null; latencyMs = double.NaN; }
        Measure();
    }

    /// <summary>Sends the state (sticks and triggers in SDL's raw axis values), when it differs from the last.</summary>
    public void Send(PadOutput o)
    {
        if (view == null) return;
        if (sent != null && Same(sent, o)) return;
        view.Write(OSeq, ++seq);         // odd: being written
        view.Write(OAppQpc, Stopwatch.GetTimestamp());
        view.Write(OAxes + 0, Stick(o.LeftX));
        view.Write(OAxes + 2, Stick(-o.LeftY));     // SDL's y is down
        view.Write(OAxes + 4, Stick(o.RightX));
        view.Write(OAxes + 6, Stick(-o.RightY));
        view.Write(OAxes + 8, Trigger(o.LeftTrigger));
        view.Write(OAxes + 10, Trigger(o.RightTrigger));
        uint bits = 0;
        foreach (var (name, bit) in Buttons)
            if (o.Buttons.Contains(name)) bits |= 1u << bit;
        view.Write(OButtons, bits);
        Thread.MemoryBarrier();
        view.Write(OSeq, ++seq);         // even: whole
        sent = o;
    }

    private void Measure()
    {
        long applied = view!.ReadInt64(OAppliedQpc);
        if (applied == lastApplied || applied == 0) return;
        lastApplied = applied;
        double ms = (applied - view.ReadInt64(OAppliedFrom)) * 1000.0 / Stopwatch.Frequency;
        if (ms < 0 || ms > 1000) return;
        latencyMs = double.IsNaN(latencyMs) ? ms : latencyMs + (ms - latencyMs) * 0.05;
    }

    private static bool Same(PadOutput a, PadOutput b) =>
        Stick(a.LeftX) == Stick(b.LeftX) && Stick(a.LeftY) == Stick(b.LeftY) && Stick(a.RightX) == Stick(b.RightX) && Stick(a.RightY) == Stick(b.RightY)
        && Trigger(a.LeftTrigger) == Trigger(b.LeftTrigger) && Trigger(a.RightTrigger) == Trigger(b.RightTrigger)
        && a.Buttons.SetEquals(b.Buttons);

    private static short Stick(double v) => (short)Math.Round(Math.Clamp(v, -1, 1) * 32767);

    /// <summary>SDL maps a trigger's whole axis, -32768 to 32767, to released to pressed.</summary>
    private static short Trigger(double v) => (short)(Math.Round(Math.Clamp(v, 0, 1) * 65535) - 32768);

    public void Dispose()
    {
        if (view != null)
        {
            try { view.Write(OActive, 0u); } catch { }
            view.Dispose();
        }
        map?.Dispose();
    }
}
