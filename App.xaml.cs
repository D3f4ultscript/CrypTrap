using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CrypTrap.Services;

namespace CrypTrap;

public record ThemeDef(string Key, string Name, Color C1, Color C2, Color C3, bool Flat = false);

public partial class App : Application
{
    public static MainWindow? Shell { get; private set; }
    private static bool _exiting;

    public static readonly ThemeDef[] Themes =
    {
        new("default", "Default", C("#EC4899"), C("#EC4899"), C("#EC4899"), true),
        new("neon", "Neon", C("#22D3EE"), C("#EC4899"), C("#8B5CF6")),
        new("sunset", "Sunset", C("#FB923C"), C("#F43F5E"), C("#EC4899")),
        new("toxic", "Toxic", C("#A3E635"), C("#22D3EE"), C("#10B981")),
        new("blood", "Blood", C("#F43F5E"), C("#A855F7"), C("#DC2626")),
        new("ice", "Ice", C("#7DD3FC"), C("#818CF8"), C("#38BDF8")),
        new("gold", "Gold", C("#FCD34D"), C("#F472B6"), C("#F59E0B")),
        new("matrix", "Matrix", C("#4ADE80"), C("#16A34A"), C("#22C55E")),
        new("mint", "Mint", C("#6EE7B7"), C("#A78BFA"), C("#34D399")),
        new("royal", "Royal", C("#A78BFA"), C("#F472B6"), C("#6366F1")),
    };

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private void OnStartup(object sender, StartupEventArgs e)
    {
        try
        {
            if (!SingleInstance.TryAcquire())
            {
                SingleInstance.Forward(e.Args.Length == 0 ? new[] { "--show" } : e.Args);
                Shutdown();
                return;
            }

            Paths.Ensure();
            Settings.Load();
            ApplyTheme(Settings.Current.Theme);
            Launcher.SessionsChanged += () => Dispatcher.BeginInvoke(OnSessionsChanged);
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (_exiting) return;
                Tray.Create(
                    open: () => Dispatcher.BeginInvoke(ShowMain),
                    launch: () => Dispatcher.BeginInvoke(() => LaunchFromTray(null)),
                    kill: () => RobloxService.KillAll(),
                    exit: () => Dispatcher.BeginInvoke(ExitApp),
                    favorites: () => Favorites.Load().Take(12)
                        .Select(f => (f.Name, (Action)(() => Dispatcher.BeginInvoke(() => LaunchFromTray(RobloxService.DeeplinkFor(f.PlaceId))))))
                        .ToList(),
                    last: () =>
                    {
                        var h = History.Load().FirstOrDefault();
                        if (h == null) return null;
                        return (h.Name, () => Dispatcher.BeginInvoke(() => LaunchFromTray(RobloxService.DeeplinkFor(h.PlaceId, h.JobId))));
                    });
                UpdateTrayText();
            });
            _breakTimer.Tick += (_, _) => CheckBreak();
            _breakTimer.Start();
            SingleInstance.Listen(args => Dispatcher.BeginInvoke(() => HandleArgs(args, false)));
            HandleArgs(e.Args, true);
        }
        catch (Exception ex)
        {
            try { Log.Write("Startup error: " + ex); } catch { }
            MessageBox.Show(ex.Message, "CrypTrap", MessageBoxButton.OK, MessageBoxImage.Error);
            ExitApp();
        }
    }

    private static void LaunchFromTray(string? uri)
    {
        ShowMain();
        Shell?.LaunchGame(uri);
    }

    private readonly DispatcherTimer _breakTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly HashSet<string> _reminded = new();

    private void CheckBreak()
    {
        var every = Settings.Current.BreakReminder;
        if (every <= 0) return;
        foreach (var s in Launcher.Sessions)
        {
            var played = DateTime.Now - s.Started;
            var n = (int)(played.TotalMinutes / every);
            if (n < 1 || !_reminded.Add($"{s.Id}:{n}")) continue;
            var what = s.Game?.Name is { } name ? name : "Roblox";
            ToastWindow.Show("Time for a break?", $"You've been playing {what} for {Format.Duration(played)}. Stand up, drink some water.", "");
        }
    }

    private string _lastLink = "";
    private DateTime _lastLinkAt;

    private async void HandleArgs(string[] args, bool first)
    {
        var uri = args.FirstOrDefault(a => a.StartsWith("roblox", StringComparison.OrdinalIgnoreCase));
        if (uri == null)
        {
            if (first && args.Contains("--tray"))
            {
                EnsureShell();
                return;
            }
            ShowMain();
            var page = Array.IndexOf(args, "--page");
            if (page >= 0 && page + 1 < args.Length) Shell?.Navigate(args[page + 1], skipSplash: true);
            return;
        }

        // The website sometimes fires its start link twice. Ignore a second link for the same game right after the first.
        var (linkPlace, linkJob) = Accounts.ParseJoin(uri);
        var key = linkPlace != 0 ? $"{linkPlace}|{linkJob}" : uri;
        if (key == _lastLink && DateTime.Now - _lastLinkAt < TimeSpan.FromSeconds(12))
        {
            Log.Write("Ignored a duplicate start link");
            return;
        }
        _lastLink = key;
        _lastLinkAt = DateTime.Now;

        if (Shell != null)
        {
            ShowMain();
            Shell.LaunchGame(uri);
            return;
        }

        await LaunchWindow.RunAsync(uri);
        TryShutdown();
    }

    private static void EnsureShell()
    {
        if (Shell != null) return;
        Shell = new MainWindow();
        Shell.Closed += (_, _) =>
        {
            Shell = null;
            ((App)Current).TryShutdown();
        };
    }

    public static void ShowMain()
    {
        EnsureShell();
        Shell!.Show();
        if (Shell.WindowState == WindowState.Minimized) Shell.WindowState = WindowState.Normal;
        Shell.Activate();
    }

    private static void UpdateTrayText()
    {
        var n = Launcher.ActiveSessions;
        Tray.SetText(n == 0 ? "CrypTrap" : $"CrypTrap · Roblox running ({n})");
    }

    private void OnSessionsChanged()
    {
        UpdateTrayText();
        TryShutdown();
    }

    public void TryShutdown()
    {
        if (_exiting) return;
        if (Launcher.ActiveSessions > 0) return;
        if (LaunchWindow.Launching > 0) return;
        if (Shell != null) return;
        if (Windows.OfType<LaunchWindow>().Any(w => w.IsVisible)) return;
        ExitApp();
    }

    public static bool IsExiting => _exiting;

    private static bool _keepRoblox;

    // An update restarts CrypTrap only, so "close Roblox on exit" must not apply.
    public static void ExitForUpdate()
    {
        _keepRoblox = true;
        ExitApp();
    }

    public static void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        try { Launcher.CloseOpenHistory(); } catch { }
        if (!_keepRoblox && Settings.Current.KillRobloxOnExit) try { RobloxService.KillAll(); } catch { }
        Tray.Dispose();
        Current.Shutdown();
    }

    public static void ApplyTheme(string key)
    {
        var t = Themes.FirstOrDefault(x => x.Key == key) ?? Themes[0];
        var r = Current.Resources;
        r["AccentColor1"] = t.C1;
        r["AccentColor2"] = t.C2;
        r["AccentColor3"] = t.C3;
        r["Accent1"] = Frozen(new SolidColorBrush(t.C1));
        r["Accent2"] = Frozen(new SolidColorBrush(t.C2));
        r["Accent3"] = Frozen(new SolidColorBrush(t.C3));
        r["AccentSoft"] = Frozen(new SolidColorBrush(Color.FromArgb(0x24, t.C1.R, t.C1.G, t.C1.B)));
        var line = Frozen(Gradient(t, new Point(0, 0.5), new Point(1, 0.5)));
        var diag = Frozen(Gradient(t, new Point(0, 0), new Point(1, 1)));
        r["AccentGradient"] = line;
        r["AccentGradientDiag"] = diag;
        if (t.Flat)
        {
            r["Glow"] = Brushes.Transparent;
            r["GlowDiag"] = Brushes.Transparent;
            r["GlowColor"] = Colors.Transparent;
            r["Blob1"] = Brushes.Transparent;
            r["Blob2"] = Brushes.Transparent;
            r["Blob3"] = Brushes.Transparent;
            return;
        }
        r["Glow"] = line;
        r["GlowDiag"] = diag;
        r["GlowColor"] = t.C3;
        r["Blob1"] = Frozen(Blob(t.C1, 0x70));
        r["Blob2"] = Frozen(Blob(t.C2, 0x60));
        r["Blob3"] = Frozen(Blob(t.C3, 0x68));
    }

    public static Brush ThemePreview(ThemeDef t) => Frozen(Gradient(t, new Point(0, 0), new Point(1, 1)));

    private static LinearGradientBrush Gradient(ThemeDef t, Point a, Point b) => new(new GradientStopCollection
    {
        new GradientStop(t.C1, 0),
        new GradientStop(t.C3, 0.5),
        new GradientStop(t.C2, 1),
    }, a, b);

    private static RadialGradientBrush Blob(Color c, byte alpha) => new(new GradientStopCollection
    {
        new GradientStop(Color.FromArgb(alpha, c.R, c.G, c.B), 0),
        new GradientStop(Color.FromArgb((byte)(alpha / 3), c.R, c.G, c.B), 0.45),
        new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
    });

    private static T Frozen<T>(T b) where T : Freezable
    {
        b.Freeze();
        return b;
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("Unexpected error: " + e.Exception);
        e.Handled = true;
        try { Dialog.Info(Shell, "Something went wrong", e.Exception.Message); } catch { }
        TryShutdown();
    }
}
