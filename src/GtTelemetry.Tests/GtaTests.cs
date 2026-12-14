using System.Numerics;
using GtTelemetry.App.Gta;
using GtTelemetry.Core.Gta;
using Xunit;

public class GtaSteeringTests
{
    [Fact]
    public void CentredWheelIsCentredStick()
    {
        Assert.Equal(0, GtaSteering.Stick(0.5, 900, 540, 0.15));
        // A wheel resting a degree off the middle (32867 of 65535 on a 900° wheel) doesn't steer.
        Assert.Equal(0, GtaSteering.Stick(32867 / 65535.0, 900, 540, 0.15));
    }

    [Fact]
    public void FullLockIsReachedAtTheLockAngle()
    {
        // 900° wheel, full lock at 540° lock to lock: 270° right is 0.5 + 270/900.
        Assert.Equal(1, GtaSteering.Stick(0.5 + 270.0 / 900, 900, 540, 0.15), 6);
        Assert.Equal(-1, GtaSteering.Stick(0.5 - 400.0 / 900, 900, 540, 0.15), 6);  // past the lock stays at full
    }

    [Fact]
    public void ASmallTurnStepsOverTheGamesDeadzone()
    {
        double x = GtaSteering.Stick(0.5 + 10.0 / 900, 900, 540, 0.15);
        Assert.InRange(x, 0.15, 0.2);
        Assert.True(GtaSteering.Stick(0.5 - 10.0 / 900, 900, 540, 0.15) < -0.15);
    }

    [Fact]
    public void PedalDeadzone()
    {
        Assert.Equal(0, GtaSteering.Pedal(0.02, 0.03));
        Assert.Equal(1, GtaSteering.Pedal(1, 0.03), 6);
        Assert.Equal(0.5, GtaSteering.Pedal(0.515, 0.03), 2);
    }
}

public class GtaForceTests
{
    private static GtaMotionState Moving(float speed, float sideways) =>
        new(true, speed, new Vector3(0, 0, speed), new Vector3(sideways, 0, 0), 0, 0, 0, 0, Vector3.Zero);

    private static GtaForces F(bool driving = true, float speed = 20, float sideways = 0, double steer = 0, double lockDeg = 540,
        byte large = 0, byte small = 0, double centring = 1, double cornering = 1, bool invert = false) =>
        GtaForceModel.Compute(new GtaForceInput(driving, Moving(speed, sideways), steer, lockDeg, large, small, centring, cornering, invert));

    [Fact]
    public void OutOfTheSeatOnlyTheRestSpring() => Assert.Equal(GtaForces.Idle, F(driving: false, sideways: 5, steer: 90, large: 200));

    [Fact]
    public void TheWheelIsPulledBackToTheMiddle()
    {
        Assert.True(F(steer: 45).Constant < 0);
        Assert.True(F(steer: -45).Constant > 0);
        Assert.Equal(0, F(steer: 0).Constant);
        Assert.True(F(steer: 45, invert: true).Constant > 0);
    }

    [Fact]
    public void CentringFollowsTheGamesLockNotTheWheelsRotation()
    {
        // A quarter of the way to the lock pulls hard, whatever the wheel's rotation (it isn't an input).
        Assert.True(Math.Abs(F(speed: 30, steer: 67.5).Constant) > 6000);
        // Firmer when moving than when stopped.
        Assert.True(Math.Abs(F(speed: 30, steer: 30).Constant) > Math.Abs(F(speed: 0, steer: 30).Constant));
        Assert.True(Math.Abs(F(speed: 0, steer: 30).Constant) > 1000);
    }

    [Fact]
    public void TurningRightPushesTheWheelLeft()
    {
        Assert.True(F(sideways: 6, centring: 0).Constant < 0);
        Assert.True(F(sideways: -6, centring: 0).Constant > 0);
        Assert.Equal(0, F(speed: 0.5f, sideways: 6, centring: 0).Constant);   // not at walking pace
    }

    [Fact]
    public void RumbleBecomesVibration()
    {
        var big = F(large: 255);
        var buzz = F(small: 255);
        Assert.Equal(GtaForceModel.LowPeriodUs, big.PeriodUs);
        Assert.Equal(GtaForceModel.HighPeriodUs, buzz.PeriodUs);
        Assert.True(big.Vibration > buzz.Vibration && buzz.Vibration > 0);
        Assert.Equal(0, F().Vibration);
    }
}

public class GtaMotionTests
{
    // A car whose rows are RAGE's (right, forward, up) at the given heading (radians from +Y towards +X).
    private static GtaPose Pose(Vector3 position, float heading)
    {
        var forward = new Vector3(MathF.Sin(heading), MathF.Cos(heading), 0);
        var right = new Vector3(MathF.Cos(heading), -MathF.Sin(heading), 0);
        return new GtaPose(right, forward, Vector3.UnitZ, position);
    }

    [Fact]
    public void DrivingStraightReadsForwardSpeed()
    {
        var m = new GtaMotion();
        GtaMotionState s = default;
        // 15 m/s along +Y; the game moves the car 30 times a second, read 120 times a second.
        for (int i = 0; i < 240; i++)
        {
            double t = i / 120.0;
            double frameT = Math.Floor(t * 30) / 30;
            s = m.Update(Pose(new Vector3(100, 200 + (float)(15 * frameT), 10), 0), t, 1, 0);
        }
        Assert.True(s.Valid);
        Assert.InRange(s.Speed, 14.5f, 15.5f);
        Assert.InRange(s.LocalVelocity.Z, 14.5f, 15.5f);
        Assert.InRange(Math.Abs(s.LocalVelocity.X), 0, 0.2f);
        Assert.InRange(Math.Abs(s.LocalAccel.Z), 0, 0.5f);
    }

    [Fact]
    public void TurningRightIsAccelerationToTheRightAndAPositiveYawRate()
    {
        var m = new GtaMotion();
        GtaMotionState s = default;
        const float r = 50, speed = 20;   // 8 m/s² towards the centre
        var centre = new Vector3(r, 0, 0);
        for (int i = 0; i < 240; i++)
        {
            double t = i / 120.0;
            float frameT = (float)(Math.Floor(t * 60) / 60);
            float a = speed / r * frameT;   // clockwise seen from above: heading increases
            var pos = centre + new Vector3(-r * MathF.Cos(a), r * MathF.Sin(a), 0);
            s = m.Update(Pose(pos, a), t, 1, 0);
        }
        Assert.InRange(s.Speed, 19, 21);
        Assert.InRange(s.LocalAccel.X, 6.5f, 9.5f);
        Assert.InRange(s.YawRate, 0.3f, 0.5f);
    }

    // 30 frames a second, read every 4 ms; speed(t) in m/s along +Y.
    private static List<GtaMotionState> Drive(Func<double, double> speed, double seconds, byte rumble = 255)
    {
        var m = new GtaMotion();
        var states = new List<GtaMotionState>();
        double y = 0, lastFrame = 0;
        for (double t = 0; t < seconds; t += 0.004)
        {
            double frame = Math.Floor(t * 30) / 30;
            if (frame > lastFrame) { y += speed(frame) * (frame - lastFrame); lastFrame = frame; }
            states.Add(m.Update(Pose(new Vector3(0, (float)y, 0), 0), t, 1, 0, rumble));
        }
        return states;
    }

    [Fact]
    public void HittingAWallIsAnImpact()
    {
        var s = Drive(t => t < 1.5 ? 25 : 0, 2.2);   // 90 km/h into a wall
        float peak = s.Max(x => -x.LocalImpact.Z);
        Assert.True(peak > 3 * 9.81f);
        Assert.Equal(Vector3.Zero, s[^1].LocalImpact);   // gone again
    }

    [Fact]
    public void WithoutTheGamesRumbleItIsNotAnImpact() =>
        Assert.All(Drive(t => t < 1.5 ? 25 : 0, 2.2, rumble: 0), x => Assert.Equal(Vector3.Zero, x.LocalImpact));

    [Fact]
    public void HardBrakingIsNotAnImpact()
    {
        var s = Drive(t => Math.Max(0, 30 - 10 * t), 3.5);   // 1 g to a stop
        Assert.All(s, x => Assert.Equal(Vector3.Zero, x.LocalImpact));
    }

    [Fact]
    public void ATeleportStartsOver()
    {
        var m = new GtaMotion();
        m.Update(Pose(new Vector3(0, 0, 0), 0), 0);
        m.Update(Pose(new Vector3(0, 1, 0), 0), 0.05);
        var s = m.Update(Pose(new Vector3(5000, 0, 0), 0), 0.1);
        Assert.False(s.Valid);
    }

    [Fact]
    public void LearnsWhichRowIsForward()
    {
        // A pose whose rows are stored (forward, right, up) instead: the car moves along row 0.
        var m = new GtaMotion();
        for (int i = 0; i < 200; i++)
        {
            double t = i / 60.0;
            var pose = new GtaPose(Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, new Vector3(10, 10 + (float)(20 * t), 0));
            m.Update(pose, t, 1, 0);
        }
        Assert.Equal(0, m.ForwardRow);
        Assert.Equal(2, m.UpRow);
        Assert.False(m.ForwardFlipped);
    }
}

public class GtaPoseTests
{
    private static void Put(byte[] b, int at, params float[] v)
    {
        for (int i = 0; i < v.Length; i++) BitConverter.GetBytes(v[i]).CopyTo(b, at + i * 4);
    }

    [Fact]
    public void FindsThePoseAndSkipsAnIdentity()
    {
        var block = new byte[GtaGame.PoseSearch];
        new Random(1).NextBytes(block.AsSpan(0, 0x10));
        Put(block, 0x10, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);   // identity at 0
        float c = MathF.Cos(0.3f), s = MathF.Sin(0.3f);
        Put(block, 0x70, c, -s, 0, 0, s, c, 0, 0, 0, 0, 1, 0, 1234.5f, -876.25f, 31, 1);
        Assert.Equal(0x70, GtaGame.FindPose(block));
    }

    [Fact]
    public void SeatsByVehicleType()
    {
        Assert.Equal(GtaSeat.Driver, GtaGame.ClassifyDriverSeat(0));        // car
        Assert.Equal(GtaSeat.Driver, GtaGame.ClassifyDriverSeat(7));        // bike
        Assert.Equal(GtaSeat.AircraftPilot, GtaGame.ClassifyDriverSeat(5)); // heli
        Assert.Equal(GtaSeat.BoatDriver, GtaGame.ClassifyDriverSeat(9));    // boat
    }
}

public class GtaEngineTests
{
    [Fact]
    public void RpmRisesSmoothlyWithoutShiftDrops()
    {
        Assert.Equal(GtaLive.IdleRpm, GtaLive.EstimateRpm(0, 0));
        float last = 0;
        for (int kmh = 0; kmh <= 250; kmh++)
        {
            float rpm = GtaLive.EstimateRpm(kmh / 3.6f, 0.5f);
            Assert.True(rpm >= last);
            Assert.True(rpm <= GtaLive.MaxRpm);
            last = rpm;
        }
    }

    [Fact]
    public void TheGearIsAlwaysFirst()
    {
        var look = new GtaLook(true, GtaSeat.Driver, 0, 1, null);
        foreach (float v in new[] { -10f, 0f, 10f, 60f })
        {
            var m = new GtaMotionState(true, Math.Abs(v), new System.Numerics.Vector3(0, 0, v), default, 0, 0, 0, 0, default);
            Assert.Equal(1, GtaLive.Frame(new GtaSample(look, m, default, 0)).Gear);
        }
    }
}

public class GtaRoadTests
{
    [Fact]
    public void TheGamesRumbleIsTheRoad()
    {
        var quiet = GtaLive.Road(0, 0, 20, 0.01);
        Assert.Equal(0, quiet.SurfaceRumble);
        Assert.Equal(0.5f, quiet.SuspensionNormalized, 3);
        Assert.InRange(quiet.RotationSpeed, 58, 60);
        var joints = Enumerable.Range(0, 20).Select(i => GtaLive.Road(255, 0, 20, i / 60.0)).ToList();
        Assert.All(joints, w => Assert.InRange(w.SuspensionNormalized, 0, 1));
        Assert.True(joints.Max(w => w.SuspensionNormalized) - joints.Min(w => w.SuspensionNormalized) > 0.4f);
        Assert.InRange(joints[0].SurfaceRumble, 0.79f, 0.81f);
    }
}

public class GtaControlsTests
{
    private static readonly GtaTuning Tuning = new(900, 540, 0.15, 0.03, 1, true);

    [Fact]
    public void PedalsAreTriggersAndTheHandbrakeIsA()
    {
        var v = new Dictionary<string, double> { ["steering"] = 0.5, ["throttle"] = 1, ["brake"] = 0.5, ["handbrake"] = 1, ["y"] = 1 };
        var (pad, inputs) = GtaControls.Map(v, Tuning, axesLive: true);
        Assert.Equal(1, pad.RightTrigger, 3);
        Assert.InRange(pad.LeftTrigger, 0.45, 0.5);
        Assert.Contains("a", pad.Buttons);
        Assert.Contains("y", pad.Buttons);
        Assert.Equal(1, inputs.Throttle, 3);
    }

    [Fact]
    public void OnFootTheAxesRestButButtonsWork()
    {
        var v = new Dictionary<string, double> { ["steering"] = 0.9, ["throttle"] = 1, ["handbrake"] = 1, ["menu"] = 1 };
        var (pad, _) = GtaControls.Map(v, Tuning, axesLive: false);
        Assert.Equal(0, pad.LeftX);
        Assert.Equal(0, pad.RightTrigger);
        Assert.DoesNotContain("a", pad.Buttons);
        Assert.Contains("menu", pad.Buttons);
    }
}

public class GtaCentreTests
{
    private static readonly GtaCentre Eased = new(1.5, 2, false);

    private static double At(double degrees, GtaCentre centre, bool snap = false) =>
        GtaSteering.Stick(0.5 + degrees / 900, 900, 540, 0.15, 1, centre, snap);

    [Fact]
    public void EaseStartsFromZeroAndRisesSteadily()
    {
        Assert.Equal(0, At(1.5, Eased), 9);
        double prev = 0;
        for (double d = 1.55; d <= 10; d += 0.05)
        {
            double x = At(d, Eased);
            Assert.True(x >= prev, $"{d}: {x} < {prev}");
            Assert.True(x - prev < 0.03, $"{d}: a jump of {x - prev}");
            prev = x;
        }
    }

    [Fact]
    public void PastTheEaseItIsThePlainCurve()
    {
        Assert.Equal(At(20, GtaCentre.Plain), At(20, Eased), 9);
        Assert.Equal(1, At(270, Eased), 6);
    }

    [Fact]
    public void ZeroEaseIsTheOldStep()
    {
        Assert.True(At(1.6, new GtaCentre(1.5, 0)) >= 0.15);
    }

    [Fact]
    public void SnapSkipsTheRestZone()
    {
        Assert.Equal(0, At(1, Eased));
        Assert.True(At(1, Eased, snap: true) >= 0.15);
        Assert.True(At(-0.3, Eased, snap: true) <= -0.15);
    }

    [Fact]
    public void QuickReversalSnapsUntilTheWheelSettles()
    {
        var r = new GtaReversal();
        Assert.False(r.Update(20, 1.5, 0.00));
        Assert.False(r.Update(0, 1.5, 0.05));
        Assert.True(r.Update(-0.5, 1.5, 0.10));     // crossed within the window
        Assert.True(r.Update(-10, 1.5, 0.20));
        Assert.True(r.Update(0, 1.5, 0.30));        // back in the middle, not settled yet
        Assert.False(r.Update(0, 1.5, 0.50));       // settled
        Assert.False(r.Update(0.5, 1.5, 0.60));
    }

    [Fact]
    public void SlowReversalDoesNotSnap()
    {
        var r = new GtaReversal();
        r.Update(20, 1.5, 0);
        r.Update(0, 1.5, 0.1);
        Assert.False(r.Update(-5, 1.5, 1.0));
    }

    [Fact]
    public void PedalFullPointAndCurve()
    {
        Assert.Equal(1, GtaSteering.Pedal(0.8, 0, 0.8), 6);
        Assert.Equal(0.5, GtaSteering.Pedal(0.4, 0, 0.8), 6);
        Assert.Equal(0.25, GtaSteering.Pedal(0.5, 0, 1, 2), 6);
        Assert.Equal(0, GtaSteering.Pedal(0.02, 0.03, 0.8, 2));
    }

    [Fact]
    public void ProfilesSetAndMatch()
    {
        var s = new GtTelemetry.App.AppSettings();
        Assert.Equal("Street", GtaProfile.Matching(s));    // the defaults are Street
        GtaProfile.All.Single(p => p.Name == "Drift").ApplyTo(s);
        Assert.Equal("Drift", GtaProfile.Matching(s));
        Assert.Equal(360, s.GtaSteeringLock);
        s.GtaLinearity = 117;
        Assert.Equal(GtaProfile.Custom, GtaProfile.Matching(s));
    }

    [Fact]
    public void OldProfileMiddlesAreUpgraded()
    {
        var s = new GtTelemetry.App.AppSettings { GtaRestTenths = 15, GtaEaseTenths = 20 };   // Street in 0.7.1
        GtaProfile.Upgrade(s);
        Assert.Equal("Street", GtaProfile.Matching(s));
        var custom = new GtTelemetry.App.AppSettings { GtaProfile = GtaProfile.Custom, GtaRestTenths = 15, GtaEaseTenths = 20 };
        GtaProfile.Upgrade(custom);
        Assert.Equal(15, custom.GtaRestTenths);   // set by hand: left alone
    }
}

public class GtaRunawayTests
{
    /// <summary>Plays the wheel from <paramref name="from"/> degrees at <paramref name="speed"/> degrees a second for
    /// <paramref name="seconds"/>, in 4 ms ticks, with <paramref name="constant"/>; the last force played.</summary>
    private static int Run(GtaRunaway r, int constant, double from, double speed, double seconds, ref double t)
    {
        int played = constant;
        for (double d = 0; d < seconds; d += 0.004, t += 0.004) played = r.Filter(constant, from + speed * d, t);
        return played;
    }

    [Fact]
    public void WheelSpinningWithAnOutwardForceStopsIt()
    {
        // The cutscene: a push left (negative) and the wheel running left from -70°.
        var r = new GtaRunaway();
        double t = 0;
        Assert.Equal(0, Run(r, -2000, -70, -900, 0.3, ref t));
        Assert.True(r.Tripped);
        // Still off while the wheel is out there, back once it's near the middle.
        Assert.Equal(0, Run(r, -2000, -200, 0, 0.5, ref t));
        Assert.Equal(-2000, Run(r, -2000, -5, 0, 0.1, ref t));
        Assert.False(r.Tripped);
        Assert.Equal(1, r.Trips);
    }

    [Fact]
    public void CentringAndSteeringDontTripIt()
    {
        var r = new GtaRunaway();
        double t = 0;
        // Centring pushes back (positive) while the driver turns left hard.
        Assert.Equal(2000, Run(r, 2000, -70, -900, 0.5, ref t));
        // The wheel returning to the middle with the force.
        Assert.Equal(2000, Run(r, 2000, -300, 900, 0.3, ref t));
        // A quick outward flick shorter than the catch's time.
        Assert.Equal(-2000, Run(r, -2000, -70, -900, 0.1, ref t));
        Assert.Equal(-2000, Run(r, -2000, -160, 0, 0.1, ref t));
        Assert.False(r.Tripped);
    }
}
