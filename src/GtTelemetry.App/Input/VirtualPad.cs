using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace GtTelemetry.App.Input;

/// <summary>A pad's state: sticks -1 to 1 (up and right positive), triggers 0 to 1, and the buttons held.</summary>
public sealed record PadOutput(double LeftX, double LeftY, double RightX, double RightY, double LeftTrigger, double RightTrigger, IReadOnlySet<string> Buttons)
{
    public static readonly PadOutput Neutral = new(0, 0, 0, 0, 0, 0, new HashSet<string>());

    /// <summary>The pad buttons, by the names the bindings use.</summary>
    public static readonly IReadOnlyDictionary<string, Xbox360Button> ButtonsByName = new Dictionary<string, Xbox360Button>
    {
        ["a"] = Xbox360Button.A, ["b"] = Xbox360Button.B, ["x"] = Xbox360Button.X, ["y"] = Xbox360Button.Y,
        ["lb"] = Xbox360Button.LeftShoulder, ["rb"] = Xbox360Button.RightShoulder,
        ["ls"] = Xbox360Button.LeftThumb, ["rs"] = Xbox360Button.RightThumb,
        ["view"] = Xbox360Button.Back, ["menu"] = Xbox360Button.Start,
        ["up"] = Xbox360Button.Up, ["down"] = Xbox360Button.Down, ["left"] = Xbox360Button.Left, ["right"] = Xbox360Button.Right,
    };
}

/// <summary>
/// A virtual Xbox 360 pad through ViGEmBus, which VODKA (through SDL or XInput) takes as a pad like any other. The game's
/// rumble for it comes back as <see cref="Large"/> and <see cref="Small"/>.
/// </summary>
public sealed class VirtualPad : IDisposable
{
    private ViGEmClient? client;
    private IXbox360Controller? pad;
    private PadOutput? sent;
    private volatile int motors;   // large << 8 | small

    /// <summary>Why there's no pad, or null.</summary>
    public string? Error { get; private set; }

    public bool IsConnected => pad != null;

    /// <summary>The game's rumble on this pad: the big (left) and small (right) motors, 0-255.</summary>
    public byte Large => (byte)(motors >> 8);

    public byte Small => (byte)motors;

    /// <summary>Plugs the pad in. False (with <see cref="Error"/>) when ViGEmBus isn't installed.</summary>
    public bool Connect()
    {
        if (pad != null) return true;
        try
        {
            client ??= new ViGEmClient();
            var p = client.CreateXbox360Controller();
            p.AutoSubmitReport = false;
            p.FeedbackReceived += (_, e) => motors = (e.LargeMotor << 8) | e.SmallMotor;
            p.Connect();
            pad = p;
            sent = null;
            Error = null;
            return true;
        }
        catch (Exception ex)
        {
            Error = ex is Nefarius.ViGEm.Client.Exceptions.VigemBusNotFoundException
                ? "ViGEmBus isn't installed. Install it from github.com/nefarius/ViGEmBus/releases, then restart this app."
                : $"Couldn't make the virtual pad ({ex.Message}).";
            client?.Dispose();
            client = null;
            return false;
        }
    }

    /// <summary>Unplugs the pad: the game sees it go.</summary>
    public void Disconnect()
    {
        if (pad == null) return;
        try { pad.Disconnect(); } catch { }
        pad = null;
        sent = null;
        motors = 0;
    }

    /// <summary>Sends the state, when it differs from the last one sent.</summary>
    public void Send(PadOutput o)
    {
        if (pad == null || (sent != null && Same(sent, o))) return;
        pad.SetAxisValue(Xbox360Axis.LeftThumbX, Axis(o.LeftX));
        pad.SetAxisValue(Xbox360Axis.LeftThumbY, Axis(o.LeftY));
        pad.SetAxisValue(Xbox360Axis.RightThumbX, Axis(o.RightX));
        pad.SetAxisValue(Xbox360Axis.RightThumbY, Axis(o.RightY));
        pad.SetSliderValue(Xbox360Slider.LeftTrigger, Trigger(o.LeftTrigger));
        pad.SetSliderValue(Xbox360Slider.RightTrigger, Trigger(o.RightTrigger));
        foreach (var (name, button) in PadOutput.ButtonsByName) pad.SetButtonState(button, o.Buttons.Contains(name));
        pad.SubmitReport();
        sent = o;
    }

    private static bool Same(PadOutput a, PadOutput b) =>
        Axis(a.LeftX) == Axis(b.LeftX) && Axis(a.LeftY) == Axis(b.LeftY) && Axis(a.RightX) == Axis(b.RightX) && Axis(a.RightY) == Axis(b.RightY)
        && Trigger(a.LeftTrigger) == Trigger(b.LeftTrigger) && Trigger(a.RightTrigger) == Trigger(b.RightTrigger)
        && a.Buttons.SetEquals(b.Buttons);

    private static short Axis(double v) => (short)Math.Round(Math.Clamp(v, -1, 1) * 32767);

    private static byte Trigger(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);

    public void Dispose()
    {
        Disconnect();
        client?.Dispose();
        client = null;
    }
}
