using GtTelemetry.App.Azimuth;
using GtTelemetry.App.Input;
using GtTelemetry.Core.Gta;

namespace GtTelemetry.App.Gta;

/// <summary>How the wheel and pedals drive GTA: the settings the mapping uses.</summary>
public sealed record GtaTuning(double Rotation, double SteeringLock, double Deadzone, double PedalDeadzone, double Linearity, bool AxesOnlyWhenDriving)
{
    public GtaCentre Centre { get; init; } = GtaCentre.Plain;

    /// <summary>Where each pedal gives all of its trigger (part of its travel), and its curve (1 straight).</summary>
    public double ThrottleFull { get; init; } = 1;
    public double BrakeFull { get; init; } = 1;
    public double ThrottleCurve { get; init; } = 1;
    public double BrakeCurve { get; init; } = 1;

    public static GtaTuning From(AppSettings s) => new(
        Math.Clamp(s.GtaRotation, 180, 2520), Math.Clamp(s.GtaSteeringLock, 90, 2520), s.GtaDeadzone / 100.0,
        s.GtaPedalDeadzone / 100.0, s.GtaLinearity / 100.0, s.GtaAxesOnlyWhenDriving)
    {
        Centre = new GtaCentre(Math.Clamp(s.GtaRestTenths, 0, 50) / 10.0, Math.Clamp(s.GtaEaseTenths, 0, 100) / 10.0, s.GtaReversalAssist),
        ThrottleFull = Math.Clamp(s.GtaThrottleFull, 30, 100) / 100.0,
        BrakeFull = Math.Clamp(s.GtaBrakeFull, 30, 100) / 100.0,
        ThrottleCurve = Math.Clamp(s.GtaThrottleCurve, 30, 300) / 100.0,
        BrakeCurve = Math.Clamp(s.GtaBrakeCurve, 30, 300) / 100.0,
    };
}

/// <summary>Ready-made steering setups: how much wheel is full lock, the response, and the middle. Choosing one sets
/// those settings; changing any of them afterwards makes it Custom.</summary>
public sealed record GtaProfile(string Name, string About, int SteeringLock, int Linearity, int RestTenths, int EaseTenths, bool ReversalAssist)
{
    public const string Custom = "Custom";

    public static readonly GtaProfile[] All =
    [
        new("Street", "Everyday driving: 540° to full lock, straight response.", 540, 100, 5, 0, true),
        new("Sport", "Quicker: 450° to full lock, a tighter middle.", 450, 100, 3, 0, true),
        new("Cruise", "Relaxed: 720° to full lock, gentle near the middle.", 720, 140, 10, 10, false),
        new("Drift", "Fast hands: 360° to full lock, quick counter-steer.", 360, 100, 0, 0, true),
    ];

    /// <summary>The middles the profiles had in 0.7.1 (rest, ease in tenths of a degree): wide enough that the first few
    /// degrees of wheel did nothing in the game.</summary>
    private static readonly Dictionary<string, (int rest, int ease)> Before = new()
    {
        ["Street"] = (15, 20), ["Sport"] = (8, 10), ["Cruise"] = (15, 30), ["Drift"] = (5, 5),
    };

    /// <summary>Settings still on a profile's old middle get its new one.</summary>
    public static void Upgrade(AppSettings s)
    {
        if (!Before.TryGetValue(s.GtaProfile, out var old) || s.GtaRestTenths != old.rest || s.GtaEaseTenths != old.ease) return;
        var p = All.Single(p => p.Name == s.GtaProfile);
        s.GtaRestTenths = p.RestTenths;
        s.GtaEaseTenths = p.EaseTenths;
    }

    public void ApplyTo(AppSettings s)
    {
        s.GtaSteeringLock = SteeringLock;
        s.GtaLinearity = Linearity;
        s.GtaRestTenths = RestTenths;
        s.GtaEaseTenths = EaseTenths;
        s.GtaReversalAssist = ReversalAssist;
        s.GtaProfile = Name;
    }

    /// <summary>The profile the settings match, or <see cref="Custom"/>.</summary>
    public static string Matching(AppSettings s) =>
        All.FirstOrDefault(p => p.SteeringLock == s.GtaSteeringLock && p.Linearity == s.GtaLinearity && p.RestTenths == s.GtaRestTenths
            && p.EaseTenths == s.GtaEaseTenths && p.ReversalAssist == s.GtaReversalAssist)?.Name ?? Custom;
}

/// <summary>
/// GTA's controls on the wheel: each binding (in Azimuth's form, "&lt;pid&gt;&lt;vid&gt;:axis|button|hat:…", so the
/// Controls tab's Bind… and live picture work as they do for Azimuth) and the Xbox control it presses on the virtual
/// pad. GTA VI's layout in a car (from VODKA's keyboard driving): RT gas, LT brake and reverse, A handbrake, Y in and
/// out, LS horn, RS look behind, RB the car's weapon.
/// </summary>
public static class GtaControls
{
    public static readonly (string key, string label, CaptureKind kind)[] Actions =
    {
        ("steering", "Steering", CaptureKind.Steering),
        ("throttle", "Gas (RT)", CaptureKind.Pedal),
        ("brake", "Brake / reverse (LT)", CaptureKind.Pedal),
        ("handbrake", "Handbrake (A)", CaptureKind.Pedal),
        ("y", "Enter / exit (Y)", CaptureKind.Button),
        ("horn", "Horn (LS)", CaptureKind.Button),
        ("look_behind", "Look behind (RS)", CaptureKind.Button),
        ("look_left", "Look left", CaptureKind.Button),
        ("look_right", "Look right", CaptureKind.Button),
        ("a", "A", CaptureKind.Button),
        ("b", "B", CaptureKind.Button),
        ("x", "X", CaptureKind.Button),
        ("left_paddle", "LB", CaptureKind.Button),
        ("right_paddle", "RB (car weapon)", CaptureKind.Button),
        ("view", "View (camera)", CaptureKind.Button),
        ("menu", "Menu (pause)", CaptureKind.Button),
        ("dpad_up", "D-pad up (phone)", CaptureKind.Button),
        ("dpad_down", "D-pad down", CaptureKind.Button),
        ("dpad_left", "D-pad left", CaptureKind.Button),
        ("dpad_right", "D-pad right", CaptureKind.Button),
    };

    /// <summary>The pad button each button binding presses (names as <see cref="PadOutput.ButtonsByName"/>).</summary>
    private static readonly Dictionary<string, string> PadButton = new()
    {
        ["a"] = "a", ["b"] = "b", ["x"] = "x", ["y"] = "y",
        ["left_paddle"] = "lb", ["right_paddle"] = "rb", ["horn"] = "ls", ["look_behind"] = "rs",
        ["view"] = "view", ["menu"] = "menu",
        ["dpad_up"] = "up", ["dpad_down"] = "down", ["dpad_left"] = "left", ["dpad_right"] = "right",
    };

    /// <summary>The Azimuth bindings GTA takes as its first ones: the same wheel, pedals and buttons.</summary>
    private static readonly string[] FromAzimuth =
        ["steering", "throttle", "brake", "handbrake", "a", "b", "x", "y", "view", "menu", "left_paddle", "right_paddle", "dpad_up", "dpad_down", "dpad_left", "dpad_right"];

    public static List<BindingRow> NewRows() =>
        Actions.Select(a => new BindingRow { Key = a.key, Label = a.label, Kind = a.kind }).ToList();

    /// <summary>First use: the wheel bindings already set up for Azimuth (Forza), with the same rotation. Returns
    /// whether any were found.</summary>
    public static bool ImportFromAzimuth(AppSettings s)
    {
        if (WideScreen.Folder(s.AzimuthFolder) is not string folder) return false;
        AzimuthControls.Loaded? loaded;
        try { loaded = AzimuthControls.Load(folder); }
        catch { return false; }
        if (loaded == null) return false;
        bool any = false;
        foreach (var key in FromAzimuth)
            if (loaded.Bindings.GetValueOrDefault(key) is { Length: > 0 } v && !s.GtaBindings.ContainsKey(key))
            {
                s.GtaBindings[key] = v;
                any = true;
            }
        if (int.TryParse(loaded.Rotation, out int r) && r is >= 180 and <= 2520) s.GtaRotation = r;
        return any;
    }

    /// <summary>Each binding's value now (axes 0-1, steering 0.5 centred; buttons 0 or 1), for the live picture and
    /// the pad. Bindings whose device isn't connected are left out.</summary>
    public static Dictionary<string, double> Values(IReadOnlyDictionary<string, string> bindings, IReadOnlyList<WheelSnapshot> shots)
    {
        var values = new Dictionary<string, double>();
        foreach (var (key, _, kind) in Actions)
        {
            if (!bindings.TryGetValue(key, out var b) || b.Length == 0) continue;
            double rest = kind == CaptureKind.Steering ? 0.5 : 0;
            if (AzimuthControls.Evaluate(b, shots, rest) is double v) values[key] = v;
        }
        return values;
    }

    /// <summary>The pad's state from the bindings' values. <paramref name="axesLive"/> false (out of the driver's seat,
    /// when the axes only steer while driving) leaves the stick and triggers alone, so a pad or the keyboard works on
    /// foot; buttons always work, for the menus.
    /// <paramref name="reversal"/> (with <paramref name="now"/>, s) is the reversal assist's state, kept by the caller.</summary>
    public static (PadOutput Pad, GtaInputs Inputs) Map(IReadOnlyDictionary<string, double> v, GtaTuning t, bool axesLive,
        GtaReversal? reversal = null, double now = 0)
    {
        double steering = v.GetValueOrDefault("steering", 0.5);
        double throttle = GtaSteering.Pedal(v.GetValueOrDefault("throttle"), t.PedalDeadzone, t.ThrottleFull, t.ThrottleCurve);
        double brake = GtaSteering.Pedal(v.GetValueOrDefault("brake"), t.PedalDeadzone, t.BrakeFull, t.BrakeCurve);
        double handbrake = v.GetValueOrDefault("handbrake");
        var inputs = new GtaInputs((float)throttle, (float)brake, (float)handbrake, (float)GtaSteering.WheelPosition(steering));

        var buttons = new HashSet<string>();
        foreach (var (key, button) in PadButton)
            if (v.GetValueOrDefault(key) > 0.5) buttons.Add(button);
        double rightX = (v.GetValueOrDefault("look_right") > 0.5 ? 1 : 0) - (v.GetValueOrDefault("look_left") > 0.5 ? 1 : 0);

        if (!axesLive) return (PadOutput.Neutral with { RightX = rightX, Buttons = buttons }, inputs);
        if (handbrake > 0.5) buttons.Add("a");
        bool snap = false;
        if (reversal != null)
        {
            if (t.Centre.ReversalAssist) snap = reversal.Update((steering - 0.5) * t.Rotation, t.Centre.RestDegrees, now);
            else reversal.Reset();
        }
        double stick = GtaSteering.Stick(steering, t.Rotation, t.SteeringLock, t.Deadzone, t.Linearity, t.Centre, snap);
        return (new PadOutput(stick, 0, rightX, 0, brake, throttle, buttons), inputs);
    }
}
