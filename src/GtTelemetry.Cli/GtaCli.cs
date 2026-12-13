using System.Diagnostics;
using GtTelemetry.Core.Gta;

namespace GtTelemetry.Cli;

/// <summary>
/// gtt gta: GTA VI in VODKA, read from vodka.exe (read-only). Works beside the app, which reads it the same way.
/// </summary>
internal static class GtaCli
{
    public static int Run(List<string> a)
    {
        if (a.Count == 0) return Help();
        return a[0].ToLowerInvariant() switch
        {
            "info" => Info(),
            "watch" => Watch(),
            _ => Help(),
        };
    }

    private static int Help()
    {
        Console.WriteLine("""
            gtt gta — GTA VI (build 1.0.2.1) in VODKA

              gta info     vodka.exe, where the game is in it, and where the player is
              gta watch    Where the player sits and the vehicle's motion, 10 times a second (Ctrl+C stops):
                           seat, speed, velocity and acceleration in the car's frame (right, up, forward), the yaw rate,
                           and where the vehicle's pose was found
            """);
        return 0;
    }

    private static GtaLive? Attach()
    {
        var live = new GtaLive();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            live.Sample(default);
            if (live.Attached) return live;
            Thread.Sleep(500);
        }
        Console.Error.WriteLine(live.Why ?? "Couldn't attach to vodka.exe.");
        live.Dispose();
        return null;
    }

    private static int Info()
    {
        using var live = Attach();
        if (live == null) return 2;
        var s = live.Sample(default);
        Console.WriteLine($"vodka.exe PID {live.Pid}, game image at 0x{live.ImageBase:X}");
        Console.WriteLine($"In play: {s.Look.InPlay}, seat: {s.Look.Seat}, vehicle: 0x{s.Look.Vehicle:X} (type {s.Look.VehicleType})");
        Console.WriteLine(live.PoseDetail);
        if (s.Look.Pose is { } p)
            Console.WriteLine($"Rows: {p.Row0:F3} {p.Row1:F3} {p.Row2:F3}  position {p.Position:F2}");
        return 0;
    }

    private static int Watch()
    {
        using var live = Attach();
        if (live == null) return 2;
        Console.WriteLine("seat         km/h   v right/up/fwd (m/s)     a right/up/fwd (m/s²)   yaw °/s  pose");
        var shown = Stopwatch.StartNew();
        while (true)
        {
            var s = live.Sample(default);
            if (shown.ElapsedMilliseconds >= 100)
            {
                shown.Restart();
                var m = s.Motion;
                string seat = !s.Look.InPlay ? "(paused)" : s.Frozen ? $"{s.Look.Seat} (frozen)" : s.Look.Seat.ToString();
                Console.WriteLine(m.Valid
                    ? $"{seat,-12} {m.SpeedKmh,5:0}  {m.LocalVelocity.X,6:0.0} {m.LocalVelocity.Y,6:0.0} {m.LocalVelocity.Z,6:0.0}   " +
                      $"{m.LocalAccel.X,6:0.0} {m.LocalAccel.Y,6:0.0} {m.LocalAccel.Z,6:0.0}   {m.YawRate * 180 / MathF.PI,6:0}   {live.PoseDetail}"
                    : $"{seat,-12}     -  {(s.Look.Vehicle != 0 ? live.PoseDetail : "")}");
            }
            Thread.Sleep(8);
        }
    }
}
