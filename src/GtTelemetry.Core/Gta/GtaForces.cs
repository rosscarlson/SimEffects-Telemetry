namespace GtTelemetry.Core.Gta;

/// <summary>What the wheel should do this tick, in DirectInput's units (±10000): a constant force (positive pushes the
/// wheel right), a spring's and a damper's strength, and a vibration's strength and period.</summary>
public readonly record struct GtaForces(int Constant, int Spring, int Damper, int Vibration, uint PeriodUs)
{
    public static readonly GtaForces Idle = new(0, GtaForceModel.RestSpring, GtaForceModel.BaseDamper, 0, GtaForceModel.LowPeriodUs);
}

/// <summary>What the force model works from this tick.</summary>
/// <param name="Driving">In the driver's seat of a car, bike or boat, and the game is running.</param>
/// <param name="Motion">The vehicle's motion.</param>
/// <param name="SteerDegrees">The wheel's angle from the middle, degrees, positive right.</param>
/// <param name="LockDegrees">Wheel degrees, lock to lock, that turn the car's wheels all the way (the Controls tab's
/// "Full lock at").</param>
/// <param name="Large">The game's big rumble motor, 0-255.</param>
/// <param name="Small">The game's small rumble motor, 0-255.</param>
/// <param name="Centring">The Centring slider, 0-1.</param>
/// <param name="Cornering">The Cornering slider, 0-1.</param>
/// <param name="Invert">Push the other way (for a wheel that turns the wrong way).</param>
public readonly record struct GtaForceInput(
    bool Driving, GtaMotionState Motion, double SteerDegrees, double LockDegrees,
    byte Large, byte Small, double Centring, double Cornering, bool Invert);

/// <summary>
/// GTA has no wheel force feedback of its own, so it's made here from what the car does and what the game asks a pad
/// to do:
/// <list type="bullet">
/// <item>Centring (in the constant force): pulls the wheel back to the middle like a car's self-aligning torque, measured
/// against the game's steering lock (not the wheel's whole rotation, so a 900° wheel centres as firmly as a 360° one).
/// It builds quickly off centre and then levels out; some when stopped, more with speed.</item>
/// <item>Cornering (in the constant force): the car's sideways acceleration pushes the wheel towards the outside of the
/// turn, as the tyres' grip does; when the car slides it drops and the wheel goes light.</item>
/// <item>A light spring the wheel itself runs (steady at the very middle, and all that's left out of the driver's
/// seat), and a damper for weight, a step firmer with speed.</item>
/// <item>Vibrations: the game's own rumble on the pad (bumps, crashes, gunfire, the engine) as a vibration.</item>
/// </list>
/// The strengths of centring and cornering are applied here (they share the constant force); the player applies the
/// overall strength, and the spring's, damper's and vibration's.
/// </summary>
public static class GtaForceModel
{
    public const int Full = 10000;
    public const int RestSpring = 2500;
    public const int BaseDamper = 2500;
    public const uint LowPeriodUs = 40_000;     // 25 Hz: the big motor
    public const uint HighPeriodUs = 16_000;    // ~60 Hz: the small motor

    /// <summary>Speed at which centring and damping are as firm as they get, m/s (90 km/h).</summary>
    public const float FirmSpeed = 25;

    /// <summary>Sideways acceleration that gives the full cornering force, m/s² (1.2 g).</summary>
    public const float FullCornering = 1.2f * 9.81f;

    /// <summary>Centring when stopped, as a part of when moving fast.</summary>
    public const double StoppedCentring = 0.35;

    public static GtaForces Compute(GtaForceInput i)
    {
        if (!i.Driving)
            return GtaForces.Idle;

        var m = i.Motion;
        float speed = m.Valid ? m.Speed : 0;
        double firm = Math.Clamp(speed / FirmSpeed, 0, 1);

        // Centring: tanh over the half lock rises steeply off centre (a quarter of the way to the lock gives ~65%).
        double half = Math.Max(i.LockDegrees, 10) / 2;
        double off = Math.Clamp(i.SteerDegrees / half, -1.5, 1.5);
        double centring = -Math.Tanh(3 * off) * (StoppedCentring + (1 - StoppedCentring) * firm) * i.Centring;

        // Cornering: below walking pace the sideways acceleration is mostly noise from the frame steps.
        double fadeIn = Math.Clamp((speed - 1) / 4, 0, 1);
        double lateral = m.Valid ? Math.Clamp(m.LocalAccel.X / FullCornering, -1, 1) : 0;
        double cornering = -lateral * fadeIn * i.Cornering;

        int constant = (int)Math.Round(Math.Clamp(centring + cornering, -1, 1) * Full);
        if (i.Invert) constant = -constant;

        // The damper changes in a few steps, not every tick: some wheels knock when a condition effect is updated.
        int damper = BaseDamper + 500 * (int)Math.Round(firm * 4);
        return new GtaForces(constant, RestSpring, damper, Vibration(i.Large, i.Small), Period(i.Large, i.Small));
    }

    private static int Vibration(byte large, byte small) =>
        (int)Math.Round(Math.Max(large * 0.8, small * 0.5) / 255.0 * Full);

    private static uint Period(byte large, byte small) => large * 0.8 >= small * 0.5 ? LowPeriodUs : HighPeriodUs;
}

/// <summary>
/// A safety catch for the constant force: if it pushes the wheel away from the middle and the wheel goes that way fast,
/// well off centre, for a moment (hands off, and the force the wrong way round for this wheel), the force stops until
/// the wheel is back near the middle. Centring and cornering never do that to a wheel left alone.
/// </summary>
public sealed class GtaRunaway
{
    /// <summary>Wheel speed away from the middle that counts, degrees a second.</summary>
    public const double Fast = 180;

    /// <summary>How far off centre before it counts, degrees.</summary>
    public const double Off = 60;

    /// <summary>How long it has to keep going, s.</summary>
    public const double For = 0.15;

    /// <summary>Back within this of the middle and the force comes back, degrees.</summary>
    public const double Back = 20;

    private double lastDegrees = double.NaN, lastTime, since = double.NaN;

    /// <summary>The force is stopped.</summary>
    public bool Tripped { get; private set; }

    /// <summary>Times it has tripped.</summary>
    public int Trips { get; private set; }

    /// <summary>The constant force to play: <paramref name="constant"/> (positive pushes right), or 0 while tripped.
    /// <paramref name="degrees"/> is the wheel's angle (positive right) at <paramref name="now"/> (s).</summary>
    public int Filter(int constant, double degrees, double now)
    {
        double speed = double.IsNaN(lastDegrees) || now <= lastTime ? 0 : (degrees - lastDegrees) / (now - lastTime);
        lastDegrees = degrees;
        lastTime = now;
        if (Tripped)
        {
            if (Math.Abs(degrees) < Back) Tripped = false;
            else return 0;
        }
        int side = Math.Sign(degrees);
        bool away = Math.Abs(degrees) > Off && side != 0 && Math.Sign(constant) == side && speed * side > Fast;
        if (!away) since = double.NaN;
        else if (double.IsNaN(since)) since = now;
        else if (now - since >= For)
        {
            Tripped = true;
            Trips++;
            since = double.NaN;
            return 0;
        }
        return constant;
    }

    public void Reset()
    {
        lastDegrees = since = double.NaN;
        Tripped = false;
    }
}
