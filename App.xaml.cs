using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CrypTrap.Services;

namespace CrypTrap;

public partial class App : Application
{
    public static MainWindow? Shell { get; private set; }
    private static bool _exiting;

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
            if (page >= 0 && page + 1 < args.Length) Shell?.Navigate(args[page + 1]);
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
        Tray.SetText(n == 0 ? "CrypTrap" : $"CrypTrap, Roblox running ({n})");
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
        var colors = Palette.Build(Palette.Find(key));
        foreach (var (name, color) in colors)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            Current.Resources[name] = brush;
        }
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("Unexpected error: " + e.Exception);
        e.Handled = true;
        try { Dialog.Info(Shell, "Something went wrong", e.Exception.Message); } catch { }
        TryShutdown();
    }
}
