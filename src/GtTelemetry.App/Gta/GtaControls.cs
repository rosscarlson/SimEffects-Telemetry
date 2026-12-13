using GtTelemetry.App.Azimuth;
using GtTelemetry.App.Input;
using GtTelemetry.Core.Gta;

namespace GtTelemetry.App.Gta;

/// <summary>How the wheel and pedals drive GTA: the settings the mapping uses.</summary>
public sealed record GtaTuning(double Rotation, double SteeringLock, double Deadzone, double PedalDeadzone, double Linearity, bool AxesOnlyWhenDriving)
{
    public static GtaTuning From(AppSettings s) => new(
        Math.Clamp(s.GtaRotation, 180, 2520), Math.Clamp(s.GtaSteeringLock, 90, 2520), s.GtaDeadzone / 100.0,
        s.GtaPedalDeadzone / 100.0, s.GtaLinearity / 100.0, s.GtaAxesOnlyWhenDriving);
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
    /// foot; buttons always work, for the menus.</summary>
    public static (PadOutput Pad, GtaInputs Inputs) Map(IReadOnlyDictionary<string, double> v, GtaTuning t, bool axesLive)
    {
        double steering = v.GetValueOrDefault("steering", 0.5);
        double throttle = GtaSteering.Pedal(v.GetValueOrDefault("throttle"), t.PedalDeadzone);
        double brake = GtaSteering.Pedal(v.GetValueOrDefault("brake"), t.PedalDeadzone);
        double handbrake = v.GetValueOrDefault("handbrake");
        var inputs = new GtaInputs((float)throttle, (float)brake, (float)handbrake, (float)GtaSteering.WheelPosition(steering));

        var buttons = new HashSet<string>();
        foreach (var (key, button) in PadButton)
            if (v.GetValueOrDefault(key) > 0.5) buttons.Add(button);
        double rightX = (v.GetValueOrDefault("look_right") > 0.5 ? 1 : 0) - (v.GetValueOrDefault("look_left") > 0.5 ? 1 : 0);

        if (!axesLive) return (PadOutput.Neutral with { RightX = rightX, Buttons = buttons }, inputs);
        if (handbrake > 0.5) buttons.Add("a");
        double stick = GtaSteering.Stick(steering, t.Rotation, t.SteeringLock, t.Deadzone, t.Linearity);
        return (new PadOutput(stick, 0, rightX, 0, brake, throttle, buttons), inputs);
    }
}
