using System.Diagnostics;
using System.IO;
using GtTelemetry.Core.Gta;

namespace GtTelemetry.App.Gta;

/// <summary>
/// Installs the SimEffectsPad mod (SimEffectsPad/, built into this app) as SimEffectsPad.dll in the mods folder beside
/// vodka.exe, which VODKA loads into itself as it starts. It changes nothing else: VODKA, the game and its other mods are
/// left as they are. A copy that's in use (VODKA running) can't be replaced; the new one goes in at the next chance.
/// </summary>
public static class GtaPadMod
{
    public const string DllName = "SimEffectsPad.dll";

    private static byte[]? mod;

    public static byte[] Mod => mod ??= Read();

    private static byte[] Read()
    {
        using var s = typeof(GtaPadMod).Assembly.GetManifestResourceStream("SimEffectsPad.dll")
            ?? throw new InvalidOperationException("The VODKA mod isn't built into this copy of the app.");
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    public static bool IsVodkaFolder(string? folder) =>
        !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, GtaGame.ProcessName + ".exe"));

    /// <summary>The folder of a running vodka.exe, or null.</summary>
    public static string? RunningFolder()
    {
        foreach (var p in Process.GetProcessesByName(GtaGame.ProcessName))
        {
            try { if (Path.GetDirectoryName(p.MainModule?.FileName) is { } dir) return dir; }
            catch { }
            finally { p.Dispose(); }
        }
        return null;
    }

    public static string DllPath(string vodkaFolder) => Path.Combine(vodkaFolder, "mods", DllName);

    public enum Result { Installed, UpToDate, InUse, Failed }

    /// <summary>Puts this app's copy of the mod in place, when it isn't there or differs.</summary>
    public static Result Install(string vodkaFolder, out string? error)
    {
        error = null;
        string path = DllPath(vodkaFolder);
        try
        {
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(Mod)) return Result.UpToDate;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".new";
            File.WriteAllBytes(temp, Mod);
            File.Move(temp, path, overwrite: true);
            return Result.Installed;
        }
        catch (IOException ex) when (File.Exists(path))
        {
            error = ex.Message;
            try { File.Delete(path + ".new"); } catch { }
            return Result.InUse;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return Result.Failed;
        }
    }

    /// <summary>Takes the mod out, when it isn't in use.</summary>
    public static bool Remove(string vodkaFolder)
    {
        string path = DllPath(vodkaFolder);
        try
        {
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch { return false; }
    }
}
