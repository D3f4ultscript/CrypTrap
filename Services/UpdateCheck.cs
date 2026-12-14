using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace CrypTrap.Services;

public static class UpdateCheck
{
    public const string Website = "https://crypticbio.lol/#cryptrap";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly string AppDir = Path.Combine(Paths.Base, "App");
    private static bool _started;

    public static event Action? Found;

    public static Version Current { get; } = Short(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0));
    public static Version? Newer { get; private set; }

    private static string LoaderExe => Path.Combine(AppDir, "CrypTrap-loader.exe");

    // Only the installed copy can be replaced by the loader. A copy started from somewhere else is sent to the website.
    public static bool CanUseLoader =>
        File.Exists(LoaderExe) && string.Equals(Environment.ProcessPath, Path.Combine(AppDir, "CrypTrap.exe"), StringComparison.OrdinalIgnoreCase);

    public static void StartLoader() => Process.Start(new ProcessStartInfo(LoaderExe) { UseShellExecute = false, WorkingDirectory = AppDir })?.Dispose();

    public static void Start()
    {
        if (_started) return;
        _started = true;
        _ = Task.Run(LoopAsync);
    }

    private static async Task LoopAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        while (true)
        {
            await CheckAsync();
            await Task.Delay(TimeSpan.FromHours(3));
        }
    }

    private static async Task CheckAsync()
    {
        try
        {
            var json = await Http.GetStringAsync($"{BaseUrl}version.json?t={DateTime.UtcNow.Ticks}");
            using var doc = JsonDocument.Parse(json);
            if (!Version.TryParse(doc.RootElement.GetProperty("version").GetString(), out var latest) || Short(latest) <= Current) return;
            Newer = Short(latest);
            Found?.Invoke();
        }
        catch { }
    }

    private static Version Short(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    // Same test override as the loader: https or this PC only.
    private static string BaseUrl =>
        Environment.GetEnvironmentVariable("CRYPTRAP_UPDATE_URL") is { Length: > 0 } custom &&
        Uri.TryCreate(custom, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback)
            ? custom.TrimEnd('/') + "/"
            : "https://cryptrap.crypticbio.lol/";
}
