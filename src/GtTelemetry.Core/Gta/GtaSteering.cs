namespace GtTelemetry.Core.Gta;

/// <summary>
/// The wheel and pedals as a pad's left stick and triggers. GTA steers with the stick, so full lock in the game is the
/// stick pushed all the way: that's reached at <c>lock</c> degrees of wheel (lock to lock), and the wheel's own rotation
/// says how many degrees a binding's full travel is. The game ignores a stick near the middle (its deadzone), which
/// would make the first few degrees of wheel do nothing; the deadzone setting starts the stick just past it.
/// </summary>
public static class GtaSteering
{
    /// <summary>Wheel this close to the middle, in degrees either way, reads as centred, so a wheel resting a little off
    /// the middle (without force feedback holding it) doesn't steer.</summary>
    public const double RestDegrees = 1.5;

    /// <param name="steering">The steering binding: 0 full left, 0.5 centre, 1 full right.</param>
    /// <param name="rotation">The wheel's rotation, lock to lock, degrees.</param>
    /// <param name="lockDegrees">Wheel degrees, lock to lock, that turn the game's wheels all the way.</param>
    /// <param name="deadzone">The game's stick deadzone to step over, 0-0.5.</param>
    /// <param name="linearity">1 is straight; above 1 is gentler near the middle.</param>
    /// <returns>The stick, -1 (left) to 1 (right).</returns>
    public static double Stick(double steering, double rotation, double lockDegrees, double deadzone, double linearity = 1)
    {
        double degrees = (steering - 0.5) * rotation;
        double half = Math.Max(lockDegrees, 10) / 2;
        double off = Math.Abs(degrees);
        if (off < RestDegrees) return 0;
        double mag = Math.Clamp((off - RestDegrees) / (half - RestDegrees), 0, 1);
        mag = Math.Pow(mag, Math.Max(linearity, 0.1));
        double dz = Math.Clamp(deadzone, 0, 0.5);
        return Math.Sign(degrees) * (dz + (1 - dz) * mag);
    }

    /// <summary>A pedal (0-1) as a trigger: nothing until past <paramref name="deadzone"/>, then all of the trigger's
    /// travel.</summary>
    public static double Pedal(double value, double deadzone)
    {
        double dz = Math.Clamp(deadzone, 0, 0.5);
        return value <= dz ? 0 : Math.Clamp((value - dz) / (1 - dz), 0, 1);
    }

    /// <summary>The wheel's angle from the middle as a part of its half-rotation: -1 at its left stop, 1 at its right.</summary>
    public static double WheelPosition(double steering) => Math.Clamp((steering - 0.5) * 2, -1, 1);
}
