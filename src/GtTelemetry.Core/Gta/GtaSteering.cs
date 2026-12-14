namespace GtTelemetry.Core.Gta;

/// <summary>How the wheel's middle behaves: how far either way still reads as centred, over how many degrees the stick
/// eases up to the game's deadzone, and whether a quick turn through the middle skips both (counter-steering).</summary>
public sealed record GtaCentre(double RestDegrees = GtaSteering.RestDegrees, double EaseDegrees = 0, bool ReversalAssist = false)
{
    public static readonly GtaCentre Plain = new();
}

/// <summary>
/// The wheel and pedals as a pad's left stick and triggers. GTA steers with the stick, so full lock in the game is the
/// stick pushed all the way: that's reached at <c>lock</c> degrees of wheel (lock to lock), and the wheel's own rotation
/// says how many degrees a binding's full travel is. The game ignores a stick near the middle (its deadzone), which
/// would make the first few degrees of wheel do nothing; the deadzone setting starts the stick just past it, eased in
/// over the first few degrees (<see cref="GtaCentre.EaseDegrees"/>) so a deadzone set a little high isn't a jolt.
/// </summary>
public static class GtaSteering
{
    /// <summary>Wheel this close to the middle, in degrees either way, reads as centred, so a wheel resting a little off
    /// the middle (without force feedback holding it) doesn't steer. The default; <see cref="GtaCentre"/> sets it.</summary>
    public const double RestDegrees = 1.5;

    /// <summary>While the reversal assist holds, the stick reaches the deadzone over this many degrees.</summary>
    public const double SnapDegrees = 0.25;

    /// <param name="steering">The steering binding: 0 full left, 0.5 centre, 1 full right.</param>
    /// <param name="rotation">The wheel's rotation, lock to lock, degrees.</param>
    /// <param name="lockDegrees">Wheel degrees, lock to lock, that turn the game's wheels all the way.</param>
    /// <param name="deadzone">The game's stick deadzone to step over, 0-0.5.</param>
    /// <param name="linearity">1 is straight; above 1 is gentler near the middle.</param>
    /// <param name="centre">The middle's rest zone and easing; null is <see cref="GtaCentre.Plain"/>.</param>
    /// <param name="snap">The reversal assist holds (<see cref="GtaReversal"/>): no rest zone, the deadzone reached
    /// within <see cref="SnapDegrees"/>.</param>
    /// <returns>The stick, -1 (left) to 1 (right).</returns>
    public static double Stick(double steering, double rotation, double lockDegrees, double deadzone, double linearity = 1,
        GtaCentre? centre = null, bool snap = false)
    {
        centre ??= GtaCentre.Plain;
        double degrees = (steering - 0.5) * rotation;
        double half = Math.Max(lockDegrees, 10) / 2;
        double rest = snap ? 0 : Math.Clamp(centre.RestDegrees, 0, half / 2);
        double ease = snap ? SnapDegrees : Math.Max(centre.EaseDegrees, 0);
        double off = Math.Abs(degrees);
        if (off <= rest) return 0;
        double past = off - rest;
        double mag = Math.Clamp(past / (half - rest), 0, 1);
        mag = Math.Pow(mag, Math.Max(linearity, 0.1));
        double dz = Math.Clamp(deadzone, 0, 0.5);
        double lift = ease > 0 ? SmoothStep(past / ease) : 1;
        return Math.Sign(degrees) * (dz * lift + (1 - dz) * mag);
    }

    /// <summary>0 at 0, 1 from 1 on, flat at both ends.</summary>
    private static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>A pedal (0-1) as a trigger: nothing until past <paramref name="deadzone"/>, all of the trigger at
    /// <paramref name="full"/> of the pedal's travel, and <paramref name="curve"/> above 1 gentler at the start.</summary>
    public static double Pedal(double value, double deadzone, double full = 1, double curve = 1)
    {
        double dz = Math.Clamp(deadzone, 0, 0.5);
        double end = Math.Clamp(full, dz + 0.05, 1);
        if (value <= dz) return 0;
        double y = Math.Clamp((value - dz) / (end - dz), 0, 1);
        return Math.Pow(y, Math.Clamp(curve, 0.2, 5));
    }

    /// <summary>The wheel's angle from the middle as a part of its half-rotation: -1 at its left stop, 1 at its right.</summary>
    public static double WheelPosition(double steering) => Math.Clamp((steering - 0.5) * 2, -1, 1);
}

/// <summary>
/// The reversal assist: a turn of the wheel through the middle to the other side, quickly (a counter-steer), shouldn't
/// lose its first degrees to the rest zone and the game's deadzone. From the moment the wheel crosses to the other side
/// within <see cref="Window"/> of steering the first way, the stick steps straight to the deadzone
/// (<see cref="GtaSteering.Stick"/>'s snap), until the wheel has been back in the middle for <see cref="Settle"/>.
/// </summary>
public sealed class GtaReversal
{
    /// <summary>Steering one way, then the other side within this long, s, is a reversal.</summary>
    public const double Window = 0.25;

    /// <summary>The wheel this long in the middle ends the assist, s.</summary>
    public const double Settle = 0.15;

    /// <summary>Within this many degrees of the middle is the middle.</summary>
    public const double Middle = 0.1;

    private int side;
    private double sideAt = double.NegativeInfinity, middleSince = double.NaN;

    /// <summary>The assist holds.</summary>
    public bool Snapping { get; private set; }

    /// <summary>The wheel now: degrees from the middle (right positive) and the time, s. Returns whether the assist
    /// holds.</summary>
    public bool Update(double degrees, double rest, double now)
    {
        double off = Math.Abs(degrees);
        if (off <= Middle)
        {
            if (double.IsNaN(middleSince)) middleSince = now;
            if (now - middleSince >= Settle) Snapping = false;
            return Snapping;
        }
        middleSince = double.NaN;
        int s = Math.Sign(degrees);
        if (side != 0 && s != side && now - sideAt <= Window) Snapping = true;
        else if (s != side) Snapping = false;
        // Steering one way: past the rest zone, or anywhere while the assist holds.
        if (off > rest || Snapping)
        {
            side = s;
            sideAt = now;
        }
        return Snapping;
    }

    public void Reset()
    {
        side = 0;
        sideAt = double.NegativeInfinity;
        middleSince = double.NaN;
        Snapping = false;
    }
}
