using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using CrypTrap.Controls;
using CrypTrap.Pages;
using CrypTrap.Services;

namespace CrypTrap;

public partial class MainWindow : Window
{
    private HomePage? _home;
    private bool _forceClose;
    private bool _trayHintShown;

    public MainWindow()
    {
        InitializeComponent();
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        AppVersion.Text = $"Version {v?.Major}.{v?.Minor}.{v?.Build}";
        foreach (var rb in NavButtons) rb.ToolTip = $"Ctrl+{NavButtons.IndexOf(rb) + 1}";
        SourceInitialized += (_, _) => RoundCorners();
        Launcher.SessionsChanged += OnSessions;
        Accounts.Changed += OnAccountsChanged;
        Closed += (_, _) =>
        {
            Launcher.SessionsChanged -= OnSessions;
            Accounts.Changed -= OnAccountsChanged;
        };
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
        UserCountText.Text = $"{online:N0} of {total:N0} users online";
        UserCountText.Visibility = Visibility.Visible;
    });

    private void OnAccountsChanged() => Dispatcher.BeginInvoke(UpdateAccountChip);

    private void UpdateAccountChip() => AccountChipText.Text = Accounts.ActiveLabel();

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

    private List<RadioButton> NavButtons => NavPanel.Children.OfType<RadioButton>().ToList();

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
            int smallRound = 3, dark = 1;
            DwmSetWindowAttribute(hwnd, 33, ref smallRound, sizeof(int));
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        }
        catch { }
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
        StatusText.Text = running == 0 ? "Roblox is closed" : inGame != null ? "In game" : running > 1 ? $"{running} Roblox windows" : "Roblox is open";
        // "Success" is made for panels and would be hard to see on the colored sidebars, so the dot takes the text color there.
        StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, running > 0 ? "SideText" : "SideMuted");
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
        Anim.FadeIn(page);
    }

    public void Navigate(string key)
    {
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
