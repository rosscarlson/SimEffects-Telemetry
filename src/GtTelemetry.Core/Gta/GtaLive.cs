using System.Diagnostics;
using GtTelemetry.Core.Telemetry;

namespace GtTelemetry.Core.Gta;

/// <summary>The player's pedals and wheel as the wheel service last read them, and the game's rumble on the virtual pad
/// (big and small motors, 0-255), for telemetry.</summary>
public readonly record struct GtaInputs(float Throttle, float Brake, float Handbrake, float Steer, byte RumbleLarge = 0, byte RumbleSmall = 0);

/// <summary>One sample of the game: where the player is, the vehicle's motion, and the time it was read (s).</summary>
public sealed record GtaSample(GtaLook Look, GtaMotionState Motion, GtaInputs Inputs, double Time, bool Frozen = false)
{
    public static readonly GtaSample None = new(default, default, default, 0);

    /// <summary>In the driver's seat of something with wheels or a hull, and the game is running (not paused: nothing
    /// around the car is frozen).</summary>
    public bool Driving => Look.InPlay && !Frozen && Look.Seat is GtaSeat.Driver or GtaSeat.BoatDriver;
}

/// <summary>
/// The link to GTA VI in VODKA: attaches when vodka.exe has the game loaded (retrying every few seconds), samples it
/// when asked (by the wheel service's thread), and keeps the latest sample for anyone else (telemetry, the app's
/// readout). Read-only.
/// </summary>
public sealed class GtaLive : IDisposable
{
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(3);

    private readonly object gate = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly GtaMotion motion = new();
    private GtaGame? game;
    private DateTime retryAt = DateTime.MinValue;
    private ulong lastVehicle;
    private ulong? worldSignature;
    private double worldMovedAt, worldCheckAt;

    /// <summary>Nothing around the car moving for this long is the game paused, s.</summary>
    public const double FrozenAfter = 0.4;
    private volatile GtaSample latest = GtaSample.None;

    /// <summary>Attached to vodka.exe with the game loaded.</summary>
    public bool Attached { get; private set; }

    /// <summary>Why it isn't attached, or null.</summary>
    public string? Why { get; private set; } = "vodka.exe isn't running.";

    public int? Pid => game?.Pid;

    public ulong ImageBase => game?.ImageBase ?? 0;

    /// <summary>Where the vehicle's pose is in its object (-1 until found), and which of its rows are forward and up.
    /// Shown for checking.</summary>
    public string PoseDetail => game is not { PoseOffset: >= 0 } g ? "pose not found yet"
        : $"pose at +0x{g.PoseOffset:X}, forward row {motion.ForwardRow}{(motion.ForwardFlipped ? " (flipped)" : "")}, up row {motion.UpRow}{(motion.UpFlipped ? " (flipped)" : "")}";

    public GtaSample Latest => latest;

    /// <summary>Reads the game now. Call from one thread. <paramref name="inputs"/> are the pedals, which tell the car's
    /// forward from its backward.</summary>
    public GtaSample Sample(GtaInputs inputs)
    {
        lock (gate)
        {
            if (!EnsureAttached()) return latest = GtaSample.None with { Inputs = inputs, Time = clock.Elapsed.TotalSeconds };
            double now = clock.Elapsed.TotalSeconds;
            GtaLook look;
            try { look = game!.Look(); }
            catch (Exception ex)
            {
                Detach($"Lost vodka.exe ({ex.Message}).");
                return latest = GtaSample.None with { Inputs = inputs, Time = now };
            }
            if (look.Vehicle != lastVehicle)
            {
                motion.Reset();
                lastVehicle = look.Vehicle;
                worldSignature = null;
                worldMovedAt = now;
            }
            if (look.Vehicle != 0 && now >= worldCheckAt)
            {
                worldCheckAt = now + 0.1;
                var sig = game!.WorldSignature(look.Vehicle);
                if (sig == null || sig != worldSignature) worldMovedAt = now;
                worldSignature = sig;
            }
            bool frozen = look.Vehicle != 0 && now - worldMovedAt > FrozenAfter;
            var m = look.Pose is { } pose
                ? motion.Update(pose, now, inputs.Throttle, inputs.Brake, Math.Max(inputs.RumbleLarge, inputs.RumbleSmall))
                : default;
            if (look.Pose == null) motion.Reset();
            return latest = new GtaSample(look, m, inputs, now, frozen);
        }
    }

    private bool EnsureAttached()
    {
        if (game != null)
        {
            if (!game.HasExited) return true;
            Detach("vodka.exe closed.");
        }
        if (DateTime.UtcNow < retryAt) return false;
        retryAt = DateTime.UtcNow + Retry;
        game = GtaGame.Attach(out var why);
        Attached = game != null;
        Why = why;
        return Attached;
    }

    private void Detach(string why)
    {
        game?.Dispose();
        game = null;
        Attached = false;
        Why = why;
        lastVehicle = 0;
        motion.Reset();
    }

    /// <summary>The latest sample as telemetry: speed, motion, position and the player's pedals and steering. GTA's
    /// own RPM isn't found yet, so it's estimated from the speed and throttle (<see cref="EstimateRpm"/>); the gear is
    /// always 1.</summary>
    public static TelemetryFrame Frame(GtaSample s)
    {
        if (!s.Driving || !s.Motion.Valid) return TelemetryFrame.NotDriving;
        var m = s.Motion;
        float rpm = EstimateRpm(m.LocalVelocity.Z, s.Inputs.Throttle);
        var wheel = Road(s.Inputs.RumbleLarge, s.Inputs.RumbleSmall, m.LocalVelocity.Z, s.Time);
        return new TelemetryFrame
        {
            Driving = true,
            SpeedMps = m.Speed,
            VelocityRightMps = m.LocalVelocity.X,
            VelocityUpMps = m.LocalVelocity.Y,
            VelocityForwardMps = m.LocalVelocity.Z,
            // Impacts ride on top of the smoothed acceleration as a short spike (SimHub's impact effects).
            AccelRight = m.LocalAccel.X + m.LocalImpact.X,
            AccelUp = m.LocalAccel.Y + m.LocalImpact.Y,
            AccelForward = m.LocalAccel.Z + m.LocalImpact.Z,
            YawRate = m.YawRate,
            Yaw = m.Yaw,
            Pitch = m.Pitch,
            Roll = m.Roll,
            PositionX = m.Position.X,
            PositionY = m.Position.Y,
            PositionZ = m.Position.Z,
            Throttle = s.Inputs.Throttle,
            Brake = s.Inputs.Brake,
            Handbrake = s.Inputs.Handbrake,
            Steer = s.Inputs.Steer,
            Rpm = rpm,
            Wheels = [wheel, wheel, wheel, wheel],
            IdleRpm = IdleRpm,
            MaxRpm = MaxRpm,
            // Always 1: GTA's gear isn't known, and made-up shifts set off bass shakers' gear-shift effects.
            Gear = 1,
        };
    }

    public const float IdleRpm = 800, MaxRpm = 7000;

    /// <summary>The road under the car, for road effects (bass shakers): GTA's own rumble (what it sends a pad over
    /// expansion joints, kerbs, rough ground and crashes) as the surface's rumble, and as the suspension working around
    /// its middle at 15 Hz, as far as the rumble is strong. The wheels turn with the car's speed (tyres of 0.34 m).
    /// The same for all four wheels.</summary>
    public static WheelState Road(byte large, byte small, float forwardMps, double time)
    {
        float level = (float)(Math.Max(large * 0.8, small * 0.5) / 255.0);
        float travel = 0.5f + 0.4f * level * MathF.Sin((float)(2 * Math.PI * 15 * time));
        return new WheelState
        {
            SurfaceRumble = level,
            SuspensionNormalized = travel,
            SuspensionMeters = travel * 0.15f,
            RotationSpeed = forwardMps / 0.34f,
        };
    }

    /// <summary>An engine's RPM made up from the car's speed (m/s, either way) and the throttle: one smooth curve that
    /// rises with speed and a little with the throttle, never dropping as a gear change would (bass shakers would take
    /// a drop for a shift).</summary>
    public static float EstimateRpm(float forwardMps, float throttle)
    {
        float kmh = Math.Abs(forwardMps) * 3.6f;
        float rpm = IdleRpm + (MaxRpm - 500 - IdleRpm) * (1 - MathF.Exp(-kmh / 90)) + 1500 * Math.Clamp(throttle, 0, 1);
        return Math.Min(rpm, MaxRpm);
    }

    public void Dispose()
    {
        lock (gate) Detach("Closed.");
    }
}
