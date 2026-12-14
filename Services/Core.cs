using System.IO;
using System.Text.Json;

namespace CrypTrap.Services;

public static class Paths
{
    public static readonly string Base = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrypTrap");
    public static readonly string Versions = Path.Combine(Base, "Versions");
    public static readonly string Downloads = Path.Combine(Base, "Downloads");
    public static readonly string Mods = Path.Combine(Base, "Mods");
    public static readonly string SettingsFile = Path.Combine(Base, "settings.json");
    public static readonly string HistoryFile = Path.Combine(Base, "history.json");
    public static readonly string StatsFile = Path.Combine(Base, "stats.json");
    public static readonly string FavoritesFile = Path.Combine(Base, "favorites.json");
    public static readonly string KnownVersionsFile = Path.Combine(Base, "known-versions.json");
    public static readonly string LogFile = Path.Combine(Base, "cryptrap.log");
    public static readonly string RobloxLogs = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");

    public static void Ensure()
    {
        Directory.CreateDirectory(Base);
        Directory.CreateDirectory(Versions);
        Directory.CreateDirectory(Downloads);
        Directory.CreateDirectory(Mods);
        try { Directory.Delete(Path.Combine(Base, "WebView"), true); } catch { }
        try
        {
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 2_000_000) File.Delete(LogFile);
        }
        catch { }
    }
}

public static class Log
{
    public static event Action<string>? Line;
    private static readonly object Gate = new();
    private static readonly List<string> Buffer = new();

    public static IReadOnlyList<string> Lines
    {
        get { lock (Gate) return Buffer.ToList(); }
    }

    public static void Write(string text)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {text}";
        lock (Gate)
        {
            Buffer.Add(line);
            if (Buffer.Count > 1000) Buffer.RemoveAt(0);
            try { File.AppendAllText(Paths.LogFile, line + Environment.NewLine); } catch { }
        }
        Line?.Invoke(line);
    }
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static T Load<T>(string path) where T : new()
    {
        try
        {
            if (File.Exists(path)) return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();
        }
        catch (Exception e) { Log.Write($"Could not read {Path.GetFileName(path)}: {e.Message}"); }
        return new T();
    }

    // Throws on a read error so callers never overwrite a file they could not read.
    public static T LoadStrict<T>(string path) where T : new()
    {
        if (!File.Exists(path)) return new T();
        var text = File.ReadAllText(path);
        if (string.IsNullOrWhiteSpace(text)) return new T();
        return JsonSerializer.Deserialize<T>(text, Options) ?? new T();
    }

    public static void Save<T>(string path, T value)
    {
        try
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
            File.Move(tmp, path, true);
        }
        catch (Exception e) { Log.Write($"Could not save {Path.GetFileName(path)}: {e.Message}"); }
    }
}

public class Settings
{
    public bool UseLatest { get; set; } = true;
    public string PinnedVersion { get; set; } = "";

    public bool MinimizeOnLaunch { get; set; }
    public bool CloseToTray { get; set; }
    public bool ShowToasts { get; set; } = true;
    public bool ReduceMotion { get; set; }
    public string Theme { get; set; } = "default";
    public int BreakReminder { get; set; }
    public bool KillRobloxOnExit { get; set; }

    public bool DiscordRpc { get; set; } = true;
    public bool DiscordShowRoblox { get; set; }
    public bool DiscordShowGame { get; set; }
    public bool DiscordShowButtons { get; set; }
    public bool DiscordJoinButton { get; set; }
    public bool DiscordShowLocation { get; set; }
    public bool ServerLocation { get; set; } = true;
    public bool ShareUsage { get; set; } = true;
    public string UsageId { get; set; } = "";
    public bool MultiInstance { get; set; }
    public bool SaveHistory { get; set; } = true;
    public string Priority { get; set; } = "normal";

    public bool FpsUnlock { get; set; }
    public int FpsCap { get; set; } = 240;
    public string GraphicsApi { get; set; } = "auto";
    public int Msaa { get; set; } = -1;
    public int TextureQuality { get; set; } = -1;
    public int QualityLevel { get; set; }
    public bool NoGrass { get; set; }
    public bool GraySky { get; set; }
    public bool AltEnterFix { get; set; }
    public bool LowDetailMeshes { get; set; }
    public bool PauseVoxelizer { get; set; }
    public bool StillGrass { get; set; }
    public bool NoDpiScale { get; set; }
    public Dictionary<string, string> CustomFlags { get; set; } = new();

    public bool ModsEnabled { get; set; } = true;
    public bool CustomFont { get; set; }
    public int CursorSize { get; set; } = 32;
    public double[][] CursorHot { get; set; } = { new[] { 0.0, 0.0 }, new[] { 0.0, 0.0 } };

    public string LastServerPlace { get; set; } = "";

    public bool AskAccount { get; set; }
    public string JoinMode { get; set; } = "default";
    public string WindowMode { get; set; } = "default";
    public long ActiveAccount { get; set; }
    public string ActiveGroup { get; set; } = "";

    public string? SavedProtocolCommand { get; set; }
    public string? SavedRobloxProtocolCommand { get; set; }

    public static Settings Current { get; private set; } = new();

    public static void Load() => Current = Fix(Json.Load<Settings>(Paths.SettingsFile));
    public static void Save() => Json.Save(Paths.SettingsFile, Current);
    public static void Replace(Settings s)
    {
        Current = Fix(s);
        Save();
    }

    private static Settings Fix(Settings s)
    {
        s.CustomFlags ??= new();
        s.PinnedVersion ??= "";
        s.GraphicsApi ??= "auto";
        s.Theme ??= "neon";
        s.Priority ??= "normal";
        s.LastServerPlace ??= "";
        s.ActiveGroup ??= "";
        s.JoinMode ??= "default";
        s.WindowMode ??= "default";
        return s;
    }
}

public static class Format
{
    public static string Size(long bytes)
    {
        string[] u = { "B", "KB", "MB", "GB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:0.#} {u[i]}";
    }

    public static string Count(long n) => n switch
    {
        >= 999_950 => $"{n / 1_000_000.0:0.#}M",
        >= 1_000 => $"{n / 1_000.0:0.#}K",
        _ => n.ToString(),
    };

    public static string Duration(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return $"{Math.Max(0, (int)t.TotalSeconds)}s";
        if (t.TotalHours < 1) return $"{(int)t.TotalMinutes}m";
        return $"{(int)t.TotalHours}h {t.Minutes}m";
    }

    public static string Clock(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";

    public static long DirSize(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        try
        {
            return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f =>
            {
                try { return f.Length; } catch { return 0L; }
            });
        }
        catch { return 0; }
    }
}
