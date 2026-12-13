using System.Globalization;
using System.IO;
using GtTelemetry.Core.Gta;

namespace GtTelemetry.App.Input;

/// <summary>
/// What the GTA wheel service did, ten times a second, to %LOCALAPPDATA%\SimEffectsTelemetry\gta-wheel.csv (started
/// over each time the app opens): where the player was, the car's motion, the wheel, the pad and the forces. For tuning
/// the force feedback from a real drive.
/// </summary>
public sealed class GtaWheelLog : IDisposable
{
    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimEffectsTelemetry", "gta-wheel.csv");

    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(100);
    private readonly DateTime started = DateTime.UtcNow;
    private DateTime next;
    private StreamWriter? writer;

    public GtaWheelLog()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            writer = new StreamWriter(FilePath, false) { AutoFlush = true };
            writer.WriteLine("t,in_play,seat,valid,kmh,v_right,v_fwd,a_right,a_fwd,yaw_dps,steer_deg,stick,gas,brake,constant,spring,damper,vibration,large,small");
        }
        catch { writer = null; }
    }

    public void Write(DateTime now, GtaSample s, double steerDegrees, PadOutput pad, GtaForces f, byte large, byte small)
    {
        if (writer == null || now < next) return;
        next = now + Every;
        var m = s.Motion;
        var c = CultureInfo.InvariantCulture;
        try
        {
            writer.WriteLine(string.Join(",",
                ((now - started).TotalSeconds).ToString("0.00", c), s.Look.InPlay ? 1 : 0, s.Look.Seat, m.Valid ? 1 : 0,
                m.SpeedKmh.ToString("0.0", c), m.LocalVelocity.X.ToString("0.00", c), m.LocalVelocity.Z.ToString("0.00", c),
                m.LocalAccel.X.ToString("0.00", c), m.LocalAccel.Z.ToString("0.00", c), (m.YawRate * 180 / MathF.PI).ToString("0", c),
                steerDegrees.ToString("0.0", c), pad.LeftX.ToString("0.000", c), pad.RightTrigger.ToString("0.00", c), pad.LeftTrigger.ToString("0.00", c),
                f.Constant, f.Spring, f.Damper, f.Vibration, large, small));
        }
        catch { writer = null; }
    }

    public void Dispose() => writer?.Dispose();
}
