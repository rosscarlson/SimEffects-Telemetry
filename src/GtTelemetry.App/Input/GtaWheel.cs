using System.Runtime.InteropServices;
using GtTelemetry.App.Gta;
using GtTelemetry.Core.Gta;
using GtTelemetry.Core.Nfsu2;

namespace GtTelemetry.App.Input;

/// <summary>
/// GTA VI in VODKA with a wheel, on its own thread while GTA is the game: reads the wheel and pedals (DirectInput, as
/// the Controls tab binds them) about 250 times a second, reads the game (where the player sits, the car's motion),
/// sends the wheel to the game as a pad, and plays force feedback made from the car's motion and the game's rumble on
/// that pad (<see cref="GtaForceModel"/>) through <see cref="FfbPlayer"/>. The pad is the SimEffectsPad mod's, inside
/// VODKA (<see cref="InGamePad"/>), when it's running; otherwise a virtual Xbox pad through ViGEmBus.
/// </summary>
public sealed class GtaWheel : IDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(4);
    private static readonly TimeSpan GameTick = TimeSpan.FromMilliseconds(3);
    private static readonly TimeSpan RefreshDevices = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan CheckMod = TimeSpan.FromSeconds(3);
    /// <summary>How long VODKA is given to show the mod, and a running mod to plug its pad in (VODKA starts its pads with
    /// the game), before ViGEmBus is used.</summary>
    private static readonly TimeSpan ModGrace = TimeSpan.FromSeconds(6), PlugGrace = TimeSpan.FromSeconds(60);
    private const int TestForce = 2500;
    private const int MaxStep = 600;
    private static readonly TimeSpan TestLength = TimeSpan.FromMilliseconds(700);

    private readonly AppState state;
    private readonly IntPtr window;
    private readonly Thread thread;
    private volatile bool stopping;
    private long testUntil;     // UTC ticks
    private volatile int testDirection;

    public GtaWheel(AppState state, IntPtr window)
    {
        this.state = state;
        this.window = window;
        thread = new Thread(Run) { IsBackground = true, Name = "GTA wheel", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    /// <summary>One line on the virtual pad, and whether it's a problem.</summary>
    public string PadStatus { get; private set; } = "Off";

    public bool PadError { get; private set; }

    /// <summary>One line on force feedback, and whether it's a problem.</summary>
    public string FfbStatus { get; private set; } = "Off";

    public bool FfbError { get; private set; }

    /// <summary>The effects as last played.</summary>
    public IReadOnlyList<FfbShown> Effects { get; private set; } = [];

    /// <summary>What the pad sends now.</summary>
    public PadOutput Pad { get; private set; } = PadOutput.Neutral;

    /// <summary>The pad is the mod's, inside VODKA.</summary>
    public bool InGame { get; private set; }

    /// <summary>The mod in VODKA's mods folder: one line, or null when it's not in use.</summary>
    public string? ModStatus { get; private set; }

    /// <summary>The game's rumble now: big and small motors, 0-255.</summary>
    public (byte Large, byte Small) Rumble { get; private set; }

    /// <summary>The forces asked of the wheel now.</summary>
    public GtaForces Forces { get; private set; } = GtaForces.Idle;

    /// <summary>Pushes the wheel one way for a moment, to check which way the forces go: -1 left, 1 right.</summary>
    public void Test(int direction)
    {
        testDirection = Math.Sign(direction);
        Interlocked.Exchange(ref testUntil, (DateTime.UtcNow + TestLength).Ticks);
    }

    private void Run()
    {
        var vigem = new VirtualPad();
        InGamePad? inGame = null;
        var player = new FfbPlayer(window);
        var reversal = new GtaReversal();
        var runaway = new GtaRunaway();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var modCheckAt = DateTime.MinValue;
        DateTime? waitingSince = null;   // VODKA seen, the mod's pad not plugged in yet
        int gaveUpOn = 0;                // the VODKA (pid) whose mod didn't plug its pad in: ViGEmBus for it
        WheelInput? wheels = null;
        var refreshAt = DateTime.MinValue;
        var gameAt = DateTime.MinValue;
        var inputs = default(GtaInputs);
        int constant = 0;
        using var log = new GtaWheelLog();
        bool fineTimer = false;
        try
        {
            while (!stopping)
            {
                var s = state.Settings;
                if (!state.UsesVodka)
                {
                    vigem.Disconnect();
                    inGame?.Want(false);
                    InGame = false;
                    ModStatus = null;
                    if (player.IsOpen || player.Error != null) player.Close();
                    wheels?.Dispose();
                    wheels = null;
                    if (fineTimer) { timeEndPeriod(1); fineTimer = false; }
                    Effects = [];
                    (PadStatus, PadError, FfbStatus, FfbError) = ("Off", false, "Off", false);
                    Thread.Sleep(200);
                    continue;
                }
                if (!fineTimer) fineTimer = timeBeginPeriod(1) == 0;   // 4 ms ticks, not Windows' usual 15.6

                var now = DateTime.UtcNow;
                // ---- the wheel and pedals ----
                List<WheelSnapshot> shots = [];
                if (s.GtaWheelEnabled || s.GtaFfbEnabled)
                {
                    wheels ??= new WheelInput(window);
                    if (now >= refreshAt && MissingDevice(wheels, s))
                    {
                        try { wheels.Refresh(); } catch { }
                        refreshAt = now + RefreshDevices;
                    }
                    try { shots = wheels.Read(); } catch { }
                }
                var values = GtaControls.Values(s.GtaBindings, shots);

                // ---- the game ----
                var sample = state.Gta.Latest;
                if (now >= gameAt)
                {
                    sample = state.Gta.Sample(inputs);
                    gameAt = now + GameTick;
                }
                bool axesLive = !s.GtaAxesOnlyWhenDriving || !state.Gta.Attached || sample.Driving;
                var (padOut, newInputs) = GtaControls.Map(values, GtaTuning.From(s), axesLive, reversal, clock.Elapsed.TotalSeconds);
                byte large = InGame ? inGame!.Large : vigem.Large, small = InGame ? inGame!.Small : vigem.Small;
                inputs = newInputs with { RumbleLarge = large, RumbleSmall = small };

                // ---- the mod ----
                if (s.GtaInGamePad && now >= modCheckAt)
                {
                    modCheckAt = now + CheckMod;
                    inGame ??= new InGamePad();
                    ModStatus = InstallMod(s, inGame);
                }
                else if (!s.GtaInGamePad)
                {
                    inGame?.Want(false);
                    ModStatus = null;
                }

                // ---- the pad ----
                if (s.GtaWheelEnabled && state.VodkaRunning)
                {
                    waitingSince ??= now;
                    bool tryMod = s.GtaInGamePad && inGame != null && (!inGame.ModRunning || inGame.ModPid != gaveUpOn);
                    if (tryMod && inGame!.ModRunning) inGame.Want(true);
                    else inGame?.Want(false);
                    if (tryMod && inGame!.IsConnected)
                    {
                        vigem.Disconnect();
                        inGame.Send(padOut);
                        InGame = true;
                        Pad = padOut;
                        string latency = double.IsNaN(inGame.LatencyMs) ? "" : $", {inGame.LatencyMs:0.0} ms to the game";
                        (PadStatus, PadError) = ("In-game pad (VODKA mod): " + Describe(sample, axesLive) + latency, false);
                    }
                    else if (tryMod && !vigem.IsConnected && now - waitingSince < (!inGame!.ModRunning ? ModGrace
                             : inGame.State == InGamePad.ModState.Refused ? TimeSpan.Zero : PlugGrace))
                    {
                        InGame = false;
                        Pad = PadOutput.Neutral;
                        (PadStatus, PadError) = ("Plugging in the in-game pad…", false);
                    }
                    else
                    {
                        if (tryMod && inGame!.ModRunning) gaveUpOn = inGame.ModPid;
                        inGame?.Want(false);
                        InGame = false;
                        if (vigem.Connect())
                        {
                            try { vigem.Send(padOut); }
                            catch (Exception ex) { vigem.Disconnect(); (PadStatus, PadError) = ($"The virtual pad stopped ({ex.Message}).", true); }
                            Pad = padOut;
                            (PadStatus, PadError) = ("Virtual Xbox pad (ViGEmBus): " + Describe(sample, axesLive), false);
                        }
                        else (PadStatus, PadError) = (vigem.Error ?? "No virtual pad.", true);
                    }
                }
                else
                {
                    vigem.Disconnect();
                    inGame?.Want(false);
                    InGame = false;
                    waitingSince = null;
                    if (!state.VodkaRunning) gaveUpOn = 0;
                    Pad = PadOutput.Neutral;
                    (PadStatus, PadError) = (!s.GtaWheelEnabled ? "Off" : "Waiting for VODKA", false);
                }
                Rumble = (large, small);

                // ---- force feedback ----
                bool testing = now.Ticks < Interlocked.Read(ref testUntil);
                if ((s.GtaFfbEnabled && state.VodkaRunning) || testing)
                {
                    double steerDegrees = inputs.Steer * Math.Clamp(s.GtaRotation, 180, 2520) / 2.0;
                    var forces = testing
                        ? new GtaForces(testDirection * TestForce * (s.GtaFfbInvert ? -1 : 1), 0, GtaForceModel.BaseDamper, 0, GtaForceModel.LowPeriodUs)
                        : GtaForceModel.Compute(new GtaForceInput(sample.Driving, sample.Motion, steerDegrees, s.GtaSteeringLock,
                            large, small, s.GtaFfbSpring / 100.0, s.GtaFfbCornering / 100.0, s.GtaFfbInvert));
                    // The constant force moves at most MaxStep a tick (full range in ~70 ms): no knocks from a sudden jump.
                    constant += Math.Clamp(forces.Constant - constant, -MaxStep, MaxStep);
                    if (!testing) constant = runaway.Filter(constant, steerDegrees, clock.Elapsed.TotalSeconds);
                    forces = forces with { Constant = constant };
                    Forces = forces;
                    Guid? wheel = Guid.TryParse(s.FfbWheel, out var g) ? g : null;
                    // Centring and cornering share the constant force and have their strengths in it already.
                    var gains = testing ? new FfbGains(1, 1, 0, 0, 0)
                        : new FfbGains(s.GtaFfbStrength / 100.0, 1, s.GtaFfbVibration / 100.0, s.GtaFfbSpring / 100.0, s.GtaFfbDamper / 100.0);
                    log.Write(now, sample, steerDegrees, padOut, forces, large, small);
                    Effects = player.Update(AsEffects(forces), wheel, gains);
                    (FfbStatus, FfbError) = player.Error != null ? (player.Error, true)
                        : !player.IsOpen ? ("Opening the wheel…", false)
                        : testing ? ($"{player.WheelName}: pushing {(testDirection < 0 ? "left" : "right")}", false)
                        : runaway.Tripped ? ($"{player.WheelName}: the wheel ran away from the force, so it's off until the wheel is back near the middle. If it keeps happening, change Invert.", true)
                        : !state.Gta.Attached ? ($"{player.WheelName}: waiting for the game", false)
                        : !sample.Driving ? ($"{player.WheelName}: centring only (not driving)", false)
                        : ($"{player.WheelName}: playing", false);
                }
                else
                {
                    if (player.IsOpen || player.Error != null) player.Close();
                    Effects = [];
                    Forces = GtaForces.Idle;
                    constant = 0;
                    runaway.Reset();
                    (FfbStatus, FfbError) = (!s.GtaFfbEnabled ? "Off" : "Waiting for VODKA", false);
                }

                Thread.Sleep(Tick);
            }
        }
        finally
        {
            if (fineTimer) timeEndPeriod(1);
            vigem.Dispose();
            inGame?.Dispose();
            player.Dispose();
            wheels?.Dispose();
        }
    }

    /// <summary>Puts the mod in VODKA's mods folder (vodka.exe's, as running or last seen), and says where it stands.</summary>
    private static string InstallMod(AppSettings s, InGamePad inGame)
    {
        string? running = GtaPadMod.RunningFolder();
        string? folder = running ?? (GtaPadMod.IsVodkaFolder(s.GtaVodkaFolder) ? s.GtaVodkaFolder : null);
        if (folder == null) return "The in-game pad goes in VODKA's mods folder once VODKA has run with this app open.";
        if (running != null && !string.Equals(running, s.GtaVodkaFolder, StringComparison.OrdinalIgnoreCase))
        {
            s.GtaVodkaFolder = running;
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(s.Save);
        }
        var result = GtaPadMod.Install(folder, out var error);
        string where = GtaPadMod.DllPath(folder);
        return result switch
        {
            GtaPadMod.Result.Failed => $"Couldn't put the in-game pad in {where} ({error}).",
            _ when inGame.ModRunning => $"In-game pad mod running ({where}).",
            GtaPadMod.Result.InUse => $"A different copy of {GtaPadMod.DllName} is in use; restart GTA to update it.",
            _ when running != null => $"Installed {where}. Restart GTA (VODKA) to use it; ViGEmBus until then.",
            _ => $"Installed {where}; VODKA loads it when it next starts.",
        };
    }

    /// <summary>A bound device isn't in the list (plugged in after the list was made, or never listed yet).</summary>
    private static bool MissingDevice(WheelInput wheels, AppSettings s)
    {
        if (wheels.Devices.Count == 0) return true;
        foreach (var b in s.GtaBindings.Values)
        {
            int colon = b.IndexOf(':');
            if (colon > 0 && !wheels.Devices.Any(d => d.Id.Equals(b[..colon], StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    private string Describe(GtaSample sample, bool axesLive)
    {
        if (!state.Gta.Attached) return "plugged in; waiting for the game";
        var look = sample.Look;
        string where = !look.InPlay || sample.Frozen ? "paused or in a menu"
            : look.Seat switch
            {
                GtaSeat.Driver or GtaSeat.BoatDriver => sample.Motion.Valid ? $"driving, {sample.Motion.SpeedKmh:0} km/h" : "driving",
                GtaSeat.AircraftPilot => "flying",
                GtaSeat.Passenger => "a passenger",
                _ => "on foot",
            };
        return where + (axesLive ? "" : " (wheel and pedals rest)");
    }

    /// <summary>The forces as the effects <see cref="FfbPlayer"/> plays: a constant force, a spring, a damper and a sine
    /// vibration, each in its own slot for as long as GTA is the game.</summary>
    private static Nfsu2Ffb AsEffects(GtaForces f)
    {
        static Nfsu2Effect Effect(int slot, Nfsu2EffectKind kind, int magnitude = 0, uint period = 0, bool playing = true) => new(
            slot, (uint)(slot + 1), kind, Nfsu2Effect.Infinite, 10000, 0, magnitude, 0, period,
            false, 0, 0, 0, 0, playing, 1, 0, false);
        return new Nfsu2Ffb(
            true,
            [
                // DirectInput gives a force's direction as where it comes from: a positive constant force pushes the
                // wheel left, so the model's right is negative here.
                Effect(0, Nfsu2EffectKind.Constant, -f.Constant),
                Effect(1, Nfsu2EffectKind.Spring),
                Effect(2, Nfsu2EffectKind.Damper),
                // Always playing, at zero when the game isn't rumbling: starting and stopping it knocks on some wheels.
                Effect(3, Nfsu2EffectKind.Sine, f.Vibration, f.PeriodUs),
            ],
            new Nfsu2Condition(0, f.Spring, 10000),
            f.Damper,
            -f.Constant);
    }

    public void Dispose()
    {
        stopping = true;
        thread.Join(1000);
    }

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint period);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint period);
}
