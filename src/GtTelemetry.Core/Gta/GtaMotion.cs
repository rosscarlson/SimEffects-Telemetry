using System.Numerics;

namespace GtTelemetry.Core.Gta;

/// <summary>The vehicle's motion in its own frame: X right, Y up, Z forward (as <see cref="Telemetry.TelemetryFrame"/>).</summary>
public readonly record struct GtaMotionState(
    bool Valid,
    float Speed,
    Vector3 LocalVelocity,
    Vector3 LocalAccel,
    float YawRate,
    float Yaw, float Pitch, float Roll,
    Vector3 Position,
    Vector3 LocalImpact = default)
{
    public float SpeedKmh => Speed * 3.6f;
}

/// <summary>
/// Turns the vehicle's poses into motion. The game moves the vehicle once a frame (30 to 60 times a second) and the
/// poses are read more often, so velocity is the distance between two different positions over the time between them,
/// smoothed; acceleration is the velocity's change, smoothed more. A jump (a teleport, a new vehicle, a long pause)
/// starts over.
///
/// Which of the pose's rows points forward and which up isn't assumed for certain. It starts as RAGE has them (right,
/// forward, up) and follows what the car does: up is the row nearest the world's up (Z) on average, and forward the
/// row the car moves along while the throttle is pressed.
///
/// Impacts (a wall, another car, landing a jump) are kept apart from that smoothing, which would flatten them: the
/// velocity over the last ~0.1 s against that over ~0.2 s before, from the positions themselves; a change beyond what
/// driving does (<see cref="ImpactThreshold"/>), while the game rumbles (it always does for a crash; a stutter, which
/// looks the same in the positions, doesn't), is an impact, given as a short acceleration spike that dies away.
/// </summary>
public sealed class GtaMotion
{
    private const double VelocityTau = 0.08;    // s
    private const double AccelTau = 0.25;       // s
    private const double MaxGap = 0.25;         // s between new positions before starting over
    private const float MaxSpeed = 200;         // m/s; faster than this between two frames is a jump

    private Vector3 lastPos;
    private double lastPosTime = double.NaN;
    private Vector3 velocity;                   // world, smoothed
    private Vector3 accel;                      // world, smoothed
    private bool haveVelocity;
    private float lastYaw = float.NaN;
    private float yawRate;

    /// <summary>A change of velocity this big (m/s, about 2.5 g over the window) is an impact.</summary>
    public const float ImpactThreshold = 6;
    private const double ImpactWindow = 0.12, ImpactGap = 0.08, ImpactHold = 0.25, ImpactQuiet = 0.5;
    private readonly List<(double T, Vector3 P)> track = [];
    private Vector3 impact;                     // world, m/s²
    private double impactAt = double.NegativeInfinity;
    private double rumbledAt = double.NegativeInfinity;
    private const byte ImpactRumble = 80;
    private const double RumbleWithin = 0.3, StoppedAfter = 0.1;

    // Axis learning: per row, how much the car's motion and the world's up line up with it.
    private readonly double[] alongMotion = new double[3];
    private readonly double[] alongUp = new double[3];
    private double forwardSign;                 // sum of the sign of motion along the forward row while accelerating
    private int motionSamples;

    /// <summary>The pose's row that points forward (0-2), and whether it points backward instead.</summary>
    public int ForwardRow { get; private set; } = 1;

    public int UpRow { get; private set; } = 2;

    public bool ForwardFlipped { get; private set; }

    public bool UpFlipped { get; private set; }

    public void Reset()
    {
        lastPosTime = double.NaN;
        haveVelocity = false;
        velocity = accel = Vector3.Zero;
        lastYaw = float.NaN;
        yawRate = 0;
        track.Clear();
        impact = Vector3.Zero;
        impactAt = double.NegativeInfinity;
        rumbledAt = double.NegativeInfinity;
    }

    /// <summary>Takes a pose read at <paramref name="time"/> (seconds). <paramref name="throttle"/> and
    /// <paramref name="brake"/> (0-1, from the pedals) tell which way is forward. <paramref name="rumble"/> is the
    /// game's rumble now (0-255, the stronger motor), which confirms an impact.</summary>
    public GtaMotionState Update(GtaPose pose, double time, double throttle = 0, double brake = 0, byte rumble = 255)
    {
        if (rumble >= ImpactRumble) rumbledAt = time;
        var rows = new[] { pose.Row0, pose.Row1, pose.Row2 };
        LearnUp(rows);

        if (double.IsNaN(lastPosTime))
        {
            lastPos = pose.Position;
            lastPosTime = time;
        }
        else if (pose.Position != lastPos)
        {
            double dt = time - lastPosTime;
            var step = pose.Position - lastPos;
            if (dt <= 0 || step.Length() / dt > MaxSpeed)
            {
                Reset();   // a jump: a teleport or a new vehicle
            }
            else if (dt > MaxGap)
            {
                // Moving off after standing still (or a pause): the speed is known from the next frame on.
                velocity = accel = Vector3.Zero;
                haveVelocity = true;
            }
            else
            {
                var v = step / (float)dt;
                if (!haveVelocity)
                {
                    velocity = v;
                    accel = Vector3.Zero;
                    haveVelocity = true;
                }
                else
                {
                    var before = velocity;
                    velocity += (v - velocity) * Alpha(dt, VelocityTau);
                    var a = (velocity - before) / (float)dt;
                    accel += (a - accel) * Alpha(dt, AccelTau);
                }
                LearnForward(rows, v, throttle, brake);
                float heading = Heading(Axes(rows).Forward);
                if (!float.IsNaN(lastYaw))
                {
                    float d = heading - lastYaw;
                    if (d > MathF.PI) d -= 2 * MathF.PI;
                    if (d < -MathF.PI) d += 2 * MathF.PI;
                    yawRate += (d / (float)dt - yawRate) * Alpha(dt, VelocityTau);
                }
                lastYaw = heading;
                Track(time, pose.Position);
            }
            lastPos = pose.Position;
            lastPosTime = time;
        }
        else if (time - lastPosTime > StoppedAfter && haveVelocity)
        {
            // No new position for a while: stopped (maybe dead, against a wall).
            Track(time, pose.Position);
        }
        if (pose.Position == lastPos && time - lastPosTime > MaxGap)
        {
            // Not moving at all (stopped, or the game is paused): no speed, no acceleration. Still a valid state:
            // standing still in the car is still driving.
            velocity = accel = Vector3.Zero;
            haveVelocity = true;
        }

        // The impact dies away over ImpactHold.
        double since = time - impactAt;
        var impactNow = since < ImpactHold ? impact * (float)(1 - since / ImpactHold) : Vector3.Zero;

        var (right, up, forward) = Axes(rows);
        var local = new Vector3(Vector3.Dot(velocity, right), Vector3.Dot(velocity, up), Vector3.Dot(velocity, forward));
        var localAccel = new Vector3(Vector3.Dot(accel, right), Vector3.Dot(accel, up), Vector3.Dot(accel, forward));

        // Heading in the world's ground plane (Z up); the turn rate is worked out once per game frame, above.
        float yaw = Heading(forward);
        if (!haveVelocity) yawRate = 0;
        float pitch = MathF.Asin(Math.Clamp(forward.Z, -1, 1));
        float roll = MathF.Asin(Math.Clamp(-right.Z, -1, 1));

        var localImpact = new Vector3(Vector3.Dot(impactNow, right), Vector3.Dot(impactNow, up), Vector3.Dot(impactNow, forward));
        return new GtaMotionState(haveVelocity, velocity.Length(), local, localAccel, yawRate, yaw, pitch, roll, pose.Position, localImpact);
    }

    /// <summary>Keeps the last half second of positions and looks for an impact in them.</summary>
    private void Track(double time, Vector3 position)
    {
        track.Add((time, position));
        while (track.Count > 0 && track[0].T < time - 0.5) track.RemoveAt(0);
        if (time - impactAt < ImpactQuiet || time - rumbledAt > RumbleWithin) return;
        // Velocity over the newest window, and over the window before it (with a gap, so they don't share frames).
        var after = Velocity(time - ImpactWindow, time);
        var before = Velocity(time - 2 * ImpactWindow - ImpactGap, time - ImpactWindow - ImpactGap);
        if (after is not { } va || before is not { } vb) return;
        var change = va - vb;
        if (change.Length() < ImpactThreshold) return;
        impact = change / (float)(ImpactWindow + ImpactGap);
        if (impact.Length() > 15 * 9.81f) impact = Vector3.Normalize(impact) * 15 * 9.81f;
        impactAt = time;
    }

    /// <summary>The average velocity between the first position at or after <paramref name="from"/> and the last at or
    /// before <paramref name="to"/>; null without two positions far enough apart in time.</summary>
    private Vector3? Velocity(double from, double to)
    {
        int a = track.FindIndex(x => x.T >= from), b = track.FindLastIndex(x => x.T <= to);
        if (a < 0 || b <= a || track[b].T - track[a].T < ImpactWindow * 0.5) return null;
        return (track[b].P - track[a].P) / (float)(track[b].T - track[a].T);
    }

    private static float Heading(Vector3 forward) => MathF.Atan2(forward.X, forward.Y);

    private static float Alpha(double dt, double tau) => (float)(1 - Math.Exp(-dt / tau));

    /// <summary>Right, up and forward as unit vectors in the world.</summary>
    public (Vector3 Right, Vector3 Up, Vector3 Forward) Axes(GtaPose pose) => Axes([pose.Row0, pose.Row1, pose.Row2]);

    private (Vector3 Right, Vector3 Up, Vector3 Forward) Axes(Vector3[] rows)
    {
        var forward = rows[ForwardRow] * (ForwardFlipped ? -1 : 1);
        var up = rows[UpRow] * (UpFlipped ? -1 : 1);
        // RAGE's world is right-handed with Z up: right × forward = up, so right = forward × up.
        var right = Vector3.Normalize(Vector3.Cross(forward, up));
        return (right, up, forward);
    }

    private void LearnUp(Vector3[] rows)
    {
        for (int i = 0; i < 3; i++) alongUp[i] = alongUp[i] * 0.995 + rows[i].Z;
        int best = 0;
        for (int i = 1; i < 3; i++) if (Math.Abs(alongUp[i]) > Math.Abs(alongUp[best])) best = i;
        if (Math.Abs(alongUp[best]) < 5) return;   // not enough seen yet
        UpRow = best;
        UpFlipped = alongUp[best] < 0;
        if (ForwardRow == UpRow) ForwardRow = UpRow == 1 ? 0 : 1;
    }

    private void LearnForward(Vector3[] rows, Vector3 v, double throttle, double brake)
    {
        float speed = v.Length();
        if (speed < 4) return;
        var dir = v / speed;
        motionSamples++;
        for (int i = 0; i < 3; i++) alongMotion[i] = alongMotion[i] * 0.99 + Math.Abs(Vector3.Dot(dir, rows[i]));
        if (motionSamples < 30) return;
        int best = -1;
        for (int i = 0; i < 3; i++)
            if (i != UpRow && (best < 0 || alongMotion[i] > alongMotion[best])) best = i;
        ForwardRow = best;
        // The car goes forward when the throttle is pressed and the brake isn't (the brake reverses).
        if (throttle > 0.3 && brake < 0.05)
        {
            forwardSign = Math.Clamp(forwardSign + Math.Sign(Vector3.Dot(dir, rows[ForwardRow])), -50, 50);
            ForwardFlipped = forwardSign < -10;
        }
    }
}
