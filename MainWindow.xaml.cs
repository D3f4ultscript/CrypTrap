using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using CrypTrap.Controls;
using CrypTrap.Pages;
using CrypTrap.Services;

namespace CrypTrap;

public partial class MainWindow : Window
{
    private HomePage? _home;
    private bool _forceClose;
    private bool _splashDone;
    private bool _trayHintShown;
    private bool _hasUserCount;

    public MainWindow()
    {
        InitializeComponent();
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        AppVersion.Text = $"v{v?.Major}.{v?.Minor}.{v?.Build}";
        foreach (var rb in NavButtons)
        {
            _navNames[rb] = rb.Content as string ?? "";
            rb.ToolTip = $"{_navNames[rb]}  (Ctrl+{NavButtons.IndexOf(rb) + 1})";
        }
        SourceInitialized += (_, _) => RoundCorners();
        Launcher.SessionsChanged += OnSessions;
        Accounts.Changed += OnAccountsChanged;
        Closed += (_, _) =>
        {
            Launcher.SessionsChanged -= OnSessions;
            Accounts.Changed -= OnAccountsChanged;
        };
        Loaded += (_, _) =>
        {
            StartBackground();
            if (!_splashDone) PlaySplash();
            FitNav();
            MoveIndicator(false);
        };
        // Queued, because layout cannot be updated from inside a layout event.
        TopBar.SizeChanged += (_, _) => Dispatcher.BeginInvoke(FitNav, System.Windows.Threading.DispatcherPriority.Loaded);
        NavPanel.SizeChanged += (_, _) => MoveIndicator(false);
        PreviewKeyDown += OnKey;
        UpdateStatus();
        UpdateAccountChip();
        NavHome.IsChecked = true;
        UsageStats.Changed += OnUsageStats;
        Closed += (_, _) => UsageStats.Changed -= OnUsageStats;
        UsageStats.Start();
        UpdateCheck.Found += OnUpdateFound;
        Closed += (_, _) => UpdateCheck.Found -= OnUpdateFound;
        ShowUpdate();
        UpdateCheck.Start();
    }

    private void OnUpdateFound() => Dispatcher.BeginInvoke(ShowUpdate);

    private void ShowUpdate()
    {
        if (UpdateCheck.Newer == null) return;
        UpdateBtn.Visibility = Visibility.Visible;
        FitNav();
    }

    private void Update_Click(object sender, RoutedEventArgs e)
    {
        var text = $"CrypTrap {UpdateCheck.Newer} is out, you have {UpdateCheck.Current}.";
        try
        {
            if (!UpdateCheck.CanUseLoader)
            {
                if (Dialog.Confirm(this, "Update available", text + " Download it from the website.", "Open website"))
                    WinShell.OpenUrl(UpdateCheck.Website);
                return;
            }
            if (Launcher.IsLaunching)
            {
                Dialog.Info(this, "Roblox is still starting", "Try the update again once Roblox is open.");
                return;
            }
            var playing = Launcher.ActiveSessions > 0 ? " Roblox keeps running, but the playtime of this session stops counting now." : "";
            if (!Dialog.Confirm(this, "Update available", text + " CrypTrap closes and the loader installs it." + playing, "Update now")) return;
            UpdateCheck.StartLoader();
            App.ExitForUpdate();
        }
        catch (Exception ex) { Dialog.Info(this, "Couldn't start the update", ex.Message); }
    }

    private void OnUsageStats(int online, int total) => Dispatcher.BeginInvoke(() =>
    {
        UserCountText.Text = $"{online:N0} online  ·  {total:N0} users";
        _hasUserCount = true;
        UserCount.Visibility = Visibility.Visible;
        FitNav();
    });

    private void OnAccountsChanged() => Dispatcher.BeginInvoke(UpdateAccountChip);

    private void UpdateAccountChip()
    {
        AccountChipText.Text = Accounts.ActiveLabel();
        FitNav();
    }

    private void AccountChip_Click(object sender, RoutedEventArgs e)
    {
        if (Accounts.All().Count == 0 && Accounts.Groups().Count == 0)
        {
            Dialog.Info(this, "No accounts yet", "Add accounts on the Accounts tab first.");
            Navigate("accounts");
            return;
        }
        var s = Settings.Current;
        var r = Dialog.PickTarget(this, "Launch as", "Every launch (Play button, Library, Servers, tray) uses this.", s.ActiveAccount, s.ActiveGroup);
        if (!r.Ok) return;
        if (r.Group != null) Accounts.SetActive(0, r.Group.Id);
        else if (r.Account != null) Accounts.SetActive(r.Account.UserId, "");
        else Accounts.SetActive(0, "");
    }

    private readonly Dictionary<RadioButton, string> _navNames = new();
    private List<RadioButton> NavButtons => NavPanel.Children.OfType<RadioButton>().ToList();

    // Shows only icons for the tabs that are not selected when the bar would run into the side panels.
    // If that is not enough, the update button loses its label and then the user counter makes room.
    private void FitNav()
    {
        if (!IsLoaded) return;
        var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
        // Without UpdateLayout a changed tab label or button text is not yet part of the measured widths.
        bool Fits()
        {
            TopBar.UpdateLayout();
            NavHost.Measure(any);
            return NavHost.DesiredSize.Width - 28 <= TopBar.ActualWidth - LeftBar.ActualWidth - RightBar.ActualWidth - 28;
        }

        UpdateText.Visibility = Visibility.Visible;
        if (_hasUserCount) UserCount.Visibility = Visibility.Visible;
        SetCompact(false);
        if (Fits()) return;
        SetCompact(true);
        if (Fits()) return;
        UpdateText.Visibility = Visibility.Collapsed;
        if (Fits()) return;
        UserCount.Visibility = Visibility.Collapsed;
    }

    private void SetCompact(bool compact)
    {
        foreach (var rb in NavButtons)
            rb.Content = compact && rb.IsChecked != true ? null : _navNames[rb];
    }

    private void OnKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
        var key = e.Key;
        int n = key switch
        {
            >= System.Windows.Input.Key.D1 and <= System.Windows.Input.Key.D9 => key - System.Windows.Input.Key.D1,
            >= System.Windows.Input.Key.NumPad1 and <= System.Windows.Input.Key.NumPad9 => key - System.Windows.Input.Key.NumPad1,
            _ => -1,
        };
        if (n >= 0 && n < NavButtons.Count)
        {
            NavButtons[n].IsChecked = true;
            e.Handled = true;
        }
        else if (key == System.Windows.Input.Key.Enter)
        {
            LaunchGame(null);
            e.Handled = true;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private void RoundCorners()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int round = 2, dark = 1;
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        }
        catch { }
    }

    private void StartBackground()
    {
        if (!Anim.On) return;
        void Drift(Ellipse e, double dx, double dy, double seconds)
        {
            var t = (TranslateTransform)e.RenderTransform;
            var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-dx, dx, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-dy, dy, TimeSpan.FromSeconds(seconds * 1.3)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        }
        Drift(Blob1, 160, 90, 13);
        Drift(Blob2, 140, 120, 17);
        Drift(Blob3, 200, 110, 21);
    }

    private void PlaySplash()
    {
        _splashDone = true;
        if (!Anim.On) return;
        Splash.Visibility = Visibility.Visible;
        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 };
        var cubic = new CubicEase { EasingMode = EasingMode.EaseOut };
        SplashLogo.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
        SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(650)) { EasingFunction = back });
        SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(650)) { EasingFunction = back });
        SplashGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.8, TimeSpan.FromMilliseconds(700)) { BeginTime = TimeSpan.FromMilliseconds(150) });
        SplashRing.BeginAnimation(OpacityProperty, new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(300) });
        SplashRingScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.7, 1.6, TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(300), EasingFunction = cubic });
        SplashRingScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.7, 1.6, TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(300), EasingFunction = cubic });
        Anim.FadeUp(SplashTitle, 380, 14, 450);
        Anim.FadeUp(SplashSub, 520, 10, 450);

        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(420)) { BeginTime = TimeSpan.FromMilliseconds(1450) };
        fade.Completed += (_, _) =>
        {
            Splash.Visibility = Visibility.Collapsed;
            if (Host.Content is UIElement page) Anim.SlideIn(page, 0);
        };
        Splash.BeginAnimation(OpacityProperty, fade);
    }

    private void OnSessions() => Dispatcher.BeginInvoke(() =>
    {
        UpdateStatus();
        if (!IsVisible && !_forceClose && Launcher.ActiveSessions == 0 && !Settings.Current.CloseToTray)
            ForceClose();
    });

    private void UpdateStatus()
    {
        var sessions = Launcher.Sessions;
        int running = Math.Max(sessions.Count, RobloxService.RunningCount());
        var inGame = sessions.FirstOrDefault(s => s.InGame);
        StatusText.Text = running == 0 ? "Roblox idle" : inGame != null ? "In game" : running > 1 ? $"{running} running" : "Roblox open";
        StatusDot.Fill = (Brush)FindResource(running > 0 ? "Success" : "Faint");
        if (running > 0 && Anim.On)
        {
            var d = TimeSpan.FromSeconds(1.6);
            StatusPulse.BeginAnimation(OpacityProperty, new DoubleAnimation(0.7, 0, d) { RepeatBehavior = RepeatBehavior.Forever });
            PulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.6, 1.8, d) { RepeatBehavior = RepeatBehavior.Forever });
            PulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.6, 1.8, d) { RepeatBehavior = RepeatBehavior.Forever });
        }
        else StatusPulse.BeginAnimation(OpacityProperty, null);
        Dispatcher.BeginInvoke(FitNav, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private RadioButton? Checked => NavPanel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true);

    private void MoveIndicator(bool animate)
    {
        var rb = Checked;
        if (rb == null || rb.ActualWidth == 0) return;
        var x = rb.TranslatePoint(new Point(0, 0), NavPanel).X;
        if (!animate || !Anim.On)
        {
            IndicatorX.BeginAnimation(TranslateTransform.XProperty, null);
            Indicator.BeginAnimation(WidthProperty, null);
            IndicatorX.X = x;
            Indicator.Width = rb.ActualWidth;
            return;
        }
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(420);
        IndicatorX.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, dur) { EasingFunction = ease });
        Indicator.BeginAnimation(WidthProperty, new DoubleAnimation(rb.ActualWidth, dur) { EasingFunction = ease });
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        UserControl page = sender switch
        {
            _ when sender == NavHome => _home = new HomePage(),
            _ when sender == NavServers => new ServersPage(),
            _ when sender == NavLibrary => new LibraryPage(),
            _ when sender == NavStats => new StatsPage(),
            _ when sender == NavTweaks => new TweaksPage(),
            _ when sender == NavMods => new ModsPage(),
            _ when sender == NavVersions => new VersionsPage(),
            _ when sender == NavAccounts => new AccountsPage(),
            _ => new SettingsPage(),
        };
        if (sender != NavHome) _home = null;
        Settings.Save();
        Host.Content = page;
        FitNav();
        if (IsLoaded) Dispatcher.BeginInvoke(() => MoveIndicator(true), System.Windows.Threading.DispatcherPriority.Loaded);
        Anim.SlideIn(page);
    }

    public void Navigate(string key, bool skipSplash = false)
    {
        if (skipSplash)
        {
            _splashDone = true;
            Splash.Visibility = Visibility.Collapsed;
        }
        RadioButton target = key switch
        {
            "servers" => NavServers,
            "library" => NavLibrary,
            "stats" => NavStats,
            "tweaks" => NavTweaks,
            "mods" => NavMods,
            "versions" => NavVersions,
            "accounts" => NavAccounts,
            "settings" => NavSettings,
            _ => NavHome,
        };
        if (target.IsChecked == true) Nav_Checked(target, new RoutedEventArgs());
        else target.IsChecked = true;
    }

    public void OpenServers(long placeId)
    {
        Settings.Current.LastServerPlace = placeId.ToString();
        Navigate("servers");
    }

    public void LaunchGame(string? uri)
    {
        if (_home == null) Navigate("home");
        _home?.Launch(uri);
    }

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        MaxIcon.Text = WindowState == WindowState.Maximized ? "" : "";
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        Settings.Save();
        if (_forceClose || App.IsExiting) return;
        if (Settings.Current.CloseToTray || Launcher.ActiveSessions > 0)
        {
            e.Cancel = true;
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                ToastWindow.Show("Still running", Launcher.ActiveSessions > 0
                    ? "CrypTrap keeps tracking your game in the tray."
                    : "CrypTrap is in the tray. Right-click the icon to exit.", "");
            }
        }
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
