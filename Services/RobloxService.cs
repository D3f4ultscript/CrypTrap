using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CrypTrap.Services;

public record PackageInfo(string Name, string Md5, long CompressedSize, long Size);

public class RobloxVersion
{
    public string Guid { get; set; } = "";
    public string FileVersion { get; set; } = "";
    public DateTime Date { get; set; }
    public string Source { get; set; } = "";
    public bool Installed { get; set; }

    public string DateText => Date == default ? "" : Date.ToString("MMM d, yyyy  HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    public string Display => string.IsNullOrEmpty(FileVersion) ? Guid : $"{Guid}   ·   {FileVersion}";
}

public static class RobloxService
{
    public static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("CrypTrap/1.0");
        return c;
    }

    private static readonly Dictionary<string, string> PackageDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RobloxApp.zip"] = "",
        ["WebView2.zip"] = "",
        ["WebView2RuntimeInstaller.zip"] = "WebView2RuntimeInstaller\\",
        ["shaders.zip"] = "shaders\\",
        ["ssl.zip"] = "ssl\\",
        ["content-avatar.zip"] = "content\\avatar\\",
        ["content-configs.zip"] = "content\\configs\\",
        ["content-fonts.zip"] = "content\\fonts\\",
        ["content-sky.zip"] = "content\\sky\\",
        ["content-sounds.zip"] = "content\\sounds\\",
        ["content-textures2.zip"] = "content\\textures\\",
        ["content-models.zip"] = "content\\models\\",
        ["content-textures3.zip"] = "PlatformContent\\pc\\textures\\",
        ["content-terrain.zip"] = "PlatformContent\\pc\\terrain\\",
        ["content-platform-fonts.zip"] = "PlatformContent\\pc\\fonts\\",
        ["content-platform-dictionaries.zip"] = "PlatformContent\\pc\\shared_compression_dictionaries\\",
        ["extracontent-luapackages.zip"] = "ExtraContent\\LuaPackages\\",
        ["extracontent-translations.zip"] = "ExtraContent\\translations\\",
        ["extracontent-models.zip"] = "ExtraContent\\models\\",
        ["extracontent-textures.zip"] = "ExtraContent\\textures\\",
        ["extracontent-places.zip"] = "ExtraContent\\places\\",
    };

    public static string VersionDir(string guid) => Path.Combine(Paths.Versions, guid);
    public static string ExePath(string guid) => Path.Combine(VersionDir(guid), "RobloxPlayerBeta.exe");
    private static string Marker(string guid) => Path.Combine(VersionDir(guid), ".cryptrap-complete");

    public static bool IsInstalled(string guid) => File.Exists(Marker(guid)) && File.Exists(ExePath(guid));

    public static List<string> InstalledVersions()
    {
        if (!Directory.Exists(Paths.Versions)) return new();
        return Directory.GetDirectories(Paths.Versions)
            .Where(d => File.Exists(Path.Combine(d, ".cryptrap-complete")))
            .OrderByDescending(Directory.GetCreationTime)
            .Select(d => Path.GetFileName(d)!)
            .ToList();
    }

    public static string NormalizeVersion(string input)
    {
        input = input.Trim().ToLowerInvariant();
        return input.StartsWith("version-") ? input : "version-" + input;
    }

    public static bool LooksValid(string guid) => Regex.IsMatch(guid, "^version-[0-9a-f]{16}$");

    private static string? _latestCache;
    private static DateTime _latestAt;

    public static async Task<string> GetLatestVersionAsync()
    {
        if (_latestCache != null && DateTime.UtcNow - _latestAt < TimeSpan.FromSeconds(30)) return _latestCache;
        var json = await Http.GetStringAsync("https://clientsettingscdn.roblox.com/v2/client-version/WindowsPlayer");
        using var doc = JsonDocument.Parse(json);
        var guid = doc.RootElement.GetProperty("clientVersionUpload").GetString()
            ?? throw new Exception("Roblox did not return a version");
        var ver = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
        RememberVersion(guid, ver);
        _latestCache = guid;
        _latestAt = DateTime.UtcNow;
        return guid;
    }

    private static void RememberVersion(string guid, string fileVersion)
    {
        var known = Json.Load<List<RobloxVersion>>(Paths.KnownVersionsFile);
        if (known.Any(k => k.Guid == guid)) return;
        known.Add(new RobloxVersion { Guid = guid, FileVersion = fileVersion, Date = DateTime.Now, Source = "CrypTrap" });
        Json.Save(Paths.KnownVersionsFile, known);
    }

    public static async Task<List<RobloxVersion>> GetVersionHistoryAsync()
    {
        var result = new Dictionary<string, RobloxVersion>();
        try
        {
            var text = await Http.GetStringAsync("https://setup.rbxcdn.com/DeployHistory.txt");
            var rx = new Regex(@"New WindowsPlayer (version-[0-9a-f]{16}) at (.+?), file version: (\d+), (\d+), (\d+), (\d+)");
            foreach (Match m in rx.Matches(text))
            {
                DateTime.TryParse(m.Groups[2].Value, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out var date);
                var g = m.Groups[1].Value;
                result[g] = new RobloxVersion
                {
                    Guid = g,
                    Date = date,
                    FileVersion = $"{m.Groups[3].Value}.{m.Groups[4].Value}.{m.Groups[5].Value}.{m.Groups[6].Value}",
                    Source = "Roblox",
                };
            }
        }
        catch (Exception e) { Log.Write("Could not reach Roblox version list: " + e.Message); }

        foreach (var k in Json.Load<List<RobloxVersion>>(Paths.KnownVersionsFile))
            result.TryAdd(k.Guid, k);

        var installed = InstalledVersions().ToHashSet();
        foreach (var g in installed)
            result.TryAdd(g, new RobloxVersion { Guid = g, Date = Directory.GetCreationTime(VersionDir(g)), Source = "Installed" });
        foreach (var v in result.Values) v.Installed = installed.Contains(v.Guid);

        return result.Values.OrderByDescending(v => v.Date).Take(300).ToList();
    }

    public static async Task<List<PackageInfo>> GetManifestAsync(string guid)
    {
        if (!LooksValid(guid)) throw new Exception($"'{guid}' is not a valid version");
        string text;
        try { text = await Http.GetStringAsync($"https://setup.rbxcdn.com/{guid}-rbxPkgManifest.txt"); }
        catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden)
        {
            throw new Exception($"Version {guid} does not exist on Roblox (typo?)");
        }
        catch (HttpRequestException e)
        {
            throw new Exception("Cannot reach Roblox: " + e.Message);
        }
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var list = new List<PackageInfo>();
        for (int i = 1; i + 3 < lines.Count; i += 4)
            list.Add(new PackageInfo(lines[i], lines[i + 1], long.Parse(lines[i + 2]), long.Parse(lines[i + 3])));
        return list;
    }

    private static async Task<FileStream> AcquireInstallLockAsync(string guid, IProgress<(string Text, double Percent)> progress)
    {
        var path = Path.Combine(Paths.Versions, guid + ".lock");
        for (int i = 0; ; i++)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (IOException)
            {
                if (i == 0) progress.Report(("Waiting for another install...", 0));
                await Task.Delay(500);
            }
        }
    }

    public static bool IsInstallRunning(string guid)
    {
        var path = Path.Combine(Paths.Versions, guid + ".lock");
        if (!File.Exists(path)) return false;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException) { return true; }
        catch { return false; }
    }

    public static async Task InstallAsync(string guid, IProgress<(string Text, double Percent)> progress)
    {
        if (!LooksValid(guid)) throw new Exception($"'{guid}' is not a valid version");
        if (IsInstalled(guid)) return;
        await using var installLock = await AcquireInstallLockAsync(guid, progress);
        if (IsInstalled(guid)) return;
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        Log.Write("Installing " + guid);
        progress.Report(("Fetching package list...", 0));
        var packages = await GetManifestAsync(guid);
        var dir = VersionDir(guid);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);

        long total = Math.Max(1, packages.Sum(p => p.CompressedSize));
        long done = 0;
        var gate = new SemaphoreSlim(8);
        var tasks = packages.Select(async pkg =>
        {
            await gate.WaitAsync(ct);
            try
            {
                if (!PackageDirs.TryGetValue(pkg.Name, out var sub))
                {
                    Log.Write("Skipped unknown package: " + pkg.Name);
                    Interlocked.Add(ref done, pkg.CompressedSize);
                    return;
                }
                var zip = Path.Combine(Paths.Downloads, guid + "-" + pkg.Name);
                for (int attempt = 1; ; attempt++)
                {
                    long got = 0;
                    try
                    {
                        using (var resp = await Http.GetAsync($"https://setup.rbxcdn.com/{guid}-{pkg.Name}", HttpCompletionOption.ResponseHeadersRead, ct))
                        {
                            resp.EnsureSuccessStatusCode();
                            await using var src = await resp.Content.ReadAsStreamAsync(ct);
                            await using var dst = File.Create(zip);
                            var buf = new byte[81920];
                            int n;
                            while ((n = await src.ReadAsync(buf, ct)) > 0)
                            {
                                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                                got += n;
                                var d = Interlocked.Add(ref done, n);
                                progress.Report(($"Downloading {pkg.Name}", Math.Min(99, d * 100.0 / total)));
                            }
                        }
                        await using (var fs = File.OpenRead(zip))
                        {
                            var hash = Convert.ToHexString(await MD5.HashDataAsync(fs, ct));
                            if (!hash.Equals(pkg.Md5, StringComparison.OrdinalIgnoreCase))
                                throw new IOException("Checksum mismatch for " + pkg.Name);
                        }
                        break;
                    }
                    catch (Exception e) when (attempt < 3 && e is not OperationCanceledException)
                    {
                        Interlocked.Add(ref done, -got);
                        Log.Write($"{pkg.Name}: attempt {attempt} failed ({e.Message}), retrying");
                    }
                }
                Extract(zip, Path.Combine(dir, sub));
                File.Delete(zip);
            }
            catch
            {
                cts.Cancel();
                throw;
            }
            finally { gate.Release(); }
        }).ToList();

        try { await Task.WhenAll(tasks); }
        catch
        {
            var real = tasks.Where(t => t.IsFaulted).Select(t => t.Exception!.InnerException!)
                .FirstOrDefault(e => e is not OperationCanceledException);
            try { Directory.Delete(dir, true); } catch { }
            foreach (var f in Directory.GetFiles(Paths.Downloads, guid + "-*")) { try { File.Delete(f); } catch { } }
            if (real != null) throw real;
            throw;
        }

        File.WriteAllText(Path.Combine(dir, "AppSettings.xml"),
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<Settings>\r\n\t<ContentFolder>content</ContentFolder>\r\n\t<BaseUrl>http://www.roblox.com</BaseUrl>\r\n</Settings>\r\n");
        File.WriteAllText(Marker(guid), DateTime.Now.ToString("o"));
        progress.Report(("Installed", 100));
        Log.Write("Installed: " + guid);
    }

    private static void Extract(string zipPath, string targetDir)
    {
        var root = Path.GetFullPath(targetDir);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            var rel = entry.FullName.Replace('\\', '/');
            if (rel.Length == 0 || rel.EndsWith('/')) continue;
            var dest = Path.GetFullPath(Path.Combine(root, rel));
            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, true);
        }
    }

    public static void DeleteVersion(string guid)
    {
        if (!LooksValid(guid)) throw new Exception($"'{guid}' is not a valid version");
        if (AnyRunningFrom(VersionDir(guid)))
            throw new Exception("This version is running right now. Close Roblox first.");
        var dir = VersionDir(guid);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Log.Write("Deleted: " + guid);
    }

    public static async Task<string> ResolveVersionAsync()
    {
        var s = Settings.Current;
        if (!s.UseLatest && !string.IsNullOrWhiteSpace(s.PinnedVersion))
        {
            var pinned = NormalizeVersion(s.PinnedVersion);
            if (!LooksValid(pinned)) throw new Exception($"The pinned version '{s.PinnedVersion}' is invalid. Fix it in the Versions tab.");
            return pinned;
        }
        try { return await GetLatestVersionAsync(); }
        catch (Exception e)
        {
            var fallback = InstalledVersions().FirstOrDefault();
            if (fallback == null) throw new Exception("Roblox is unreachable and no version is installed: " + e.Message);
            Log.Write("Offline, using installed version " + fallback);
            return fallback;
        }
    }

    private static readonly Regex SafeArg = new(@"^[\w\-\.:=,%/+]+$");
    private static readonly Regex SafeUrl = new(@"^https://[\w\-\.]+\.roblox\.com/[^\s""\\]*$");
    private static readonly Regex SafeDeeplink = new(@"^roblox:[^\s""\\]*$", RegexOptions.IgnoreCase);

    public static string BuildArgs(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return "--app";
        if (!uri.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase))
        {
            if (!SafeDeeplink.IsMatch(uri)) throw new Exception("Invalid Roblox link");
            return $"--app --deeplink \"{uri}\"";
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in uri["roblox-player:".Length..].Split('+'))
        {
            var i = part.IndexOf(':');
            if (i <= 0) continue;
            var key = part[..i];
            var value = Uri.UnescapeDataString(part[(i + 1)..]);
            var ok = key.Equals("placelauncherurl", StringComparison.OrdinalIgnoreCase) ? SafeUrl.IsMatch(value) : SafeArg.IsMatch(value);
            if (ok) map[key] = value;
            else if (value.Length > 0) Log.Write($"Ignored unsafe value in Roblox link: {key}");
        }
        string G(string k) => map.TryGetValue(k, out var v) ? v : "";
        var args = "--app";
        if (G("gameinfo").Length > 0) args += $" -t {G("gameinfo")}";
        if (G("placelauncherurl").Length > 0) args += $" -j \"{G("placelauncherurl")}\"";
        if (G("browsertrackerid").Length > 0) args += $" -b {G("browsertrackerid")}";
        if (G("launchtime").Length > 0) args += $" --launchtime={G("launchtime")}";
        if (G("robloxLocale").Length > 0) args += $" --rloc {G("robloxLocale")}";
        if (G("gameLocale").Length > 0) args += $" --gloc {G("gameLocale")}";
        if (G("channel").Length > 0) args += $" -channel {G("channel")}";
        return args;
    }

    public static Process Launch(string guid, string? uri)
    {
        var exe = ExePath(guid);
        if (!File.Exists(exe)) throw new Exception("RobloxPlayerBeta.exe is missing in " + VersionDir(guid));
        Log.Write("Launching " + guid);
        return Process.Start(new ProcessStartInfo(exe, BuildArgs(uri)) { WorkingDirectory = VersionDir(guid), UseShellExecute = false })
            ?? throw new Exception("Roblox could not be started");
    }

    public static Process[] RunningProcesses() => Process.GetProcessesByName("RobloxPlayerBeta");

    public static string DeeplinkFor(long placeId, string? jobId = null) =>
        string.IsNullOrEmpty(jobId)
            ? $"roblox://experiences/start?placeId={placeId}"
            : $"roblox://experiences/start?placeId={placeId}&gameInstanceId={jobId}";

    public static void SetPriority(Process p, string level)
    {
        var cls = level switch
        {
            "above" => ProcessPriorityClass.AboveNormal,
            "high" => ProcessPriorityClass.High,
            _ => ProcessPriorityClass.Normal,
        };
        if (cls == ProcessPriorityClass.Normal) return;
        try
        {
            p.PriorityClass = cls;
            Log.Write($"Roblox priority set to {cls}");
        }
        catch (Exception e) { Log.Write("Could not set priority: " + e.Message); }
    }

    public static int RunningCount()
    {
        var list = RunningProcesses();
        foreach (var p in list) p.Dispose();
        return list.Length;
    }

    private static bool AnyRunningFrom(string dir)
    {
        var hit = false;
        foreach (var p in RunningProcesses())
        {
            using (p)
            {
                try { hit |= p.MainModule?.FileName.StartsWith(dir, StringComparison.OrdinalIgnoreCase) == true; } catch { }
            }
        }
        return hit;
    }

    public static int KillAll()
    {
        int n = 0;
        foreach (var p in RunningProcesses())
        {
            using (p)
            {
                try { p.Kill(); n++; } catch { }
            }
        }
        Log.Write($"Closed {n} Roblox window(s)");
        return n;
    }

    private static readonly string[] Protocols = { "roblox-player", "roblox" };

    public static bool IsDefaultLauncher()
    {
        var exe = Environment.ProcessPath ?? "";
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\roblox-player\shell\open\command");
        return (key?.GetValue("") as string)?.Contains(exe, StringComparison.OrdinalIgnoreCase) == true;
    }

    public static void RegisterProtocols()
    {
        var exe = Environment.ProcessPath ?? throw new Exception("No program path");
        var s = Settings.Current;
        foreach (var name in Protocols)
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{name}");
            using var cmd = key.CreateSubKey(@"shell\open\command");
            var old = cmd.GetValue("") as string;
            if (old != null && !old.Contains("CrypTrap", StringComparison.OrdinalIgnoreCase))
            {
                if (name == "roblox-player") s.SavedProtocolCommand = old;
                else s.SavedRobloxProtocolCommand = old;
            }
            key.SetValue("", "URL: Roblox Protocol");
            key.SetValue("URL Protocol", "");
            cmd.SetValue("", $"\"{exe}\" \"%1\"");
        }
        Settings.Save();
        Log.Write("CrypTrap is now the default Roblox launcher");
    }

    public static void UnregisterProtocols()
    {
        var s = Settings.Current;
        foreach (var name in Protocols)
        {
            var saved = name == "roblox-player" ? s.SavedProtocolCommand : s.SavedRobloxProtocolCommand;
            if (!string.IsNullOrEmpty(saved))
            {
                using var cmd = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{name}\shell\open\command");
                cmd.SetValue("", saved);
            }
            else Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{name}", false);
        }
        Log.Write("Default launcher restored to Roblox");
    }
}
