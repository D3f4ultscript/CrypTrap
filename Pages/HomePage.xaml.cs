using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CrypTrap.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public class SessionView : INotifyPropertyChanged
{
    public Session Session { get; }
    public SessionView(Session s)
    {
        Session = s;
        Refresh();
    }

    public string Title => _title;
    public string Sub => _sub;
    public string IconUrl => _icon;
    public string Clock => _clock;
    public string Badge => _badge;
    public bool InGame => _inGame;
    public bool CanRejoin => _canRejoin;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private string _title = "", _sub = "", _icon = "", _clock = "", _badge = "";
    private bool _inGame, _canRejoin;

    public void Refresh()
    {
        var s = Session;
        var game = s.Game;
        var job = s.JobId;
        var location = s.Location;
        var inGame = game != null && job != null;
        var parts = new List<string>();
        if (inGame)
        {
            if (!string.IsNullOrEmpty(game!.Creator)) parts.Add("by " + game.Creator);
            if (!string.IsNullOrEmpty(location)) parts.Add("📍 " + location);
            parts.Add("Server " + job![..Math.Min(8, job.Length)]);
        }
        else parts.Add("In the menu. Join a game and it shows up here.");
        var since = (inGame ? s.Joined : null) ?? s.Started;

        Set(ref _title, inGame ? game!.Name : "Roblox is open", nameof(Title));
        Set(ref _sub, string.Join("   ·   ", parts), nameof(Sub));
        Set(ref _icon, game?.IconUrl ?? "", nameof(IconUrl));
        Set(ref _clock, Format.Clock(DateTime.Now - since), nameof(Clock));
        Set(ref _badge, inGame ? "NOW PLAYING" : "ROBLOX OPEN", nameof(Badge));
        Set(ref _inGame, inGame, nameof(InGame));
        Set(ref _canRejoin, inGame, nameof(CanRejoin));
    }
}

public partial class HomePage : UserControl
{
    private static bool _busy;
    private readonly ObservableCollection<SessionView> _sessions = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };

    public HomePage()
    {
        InitializeComponent();
        DataContext = Settings.Current;
        NowList.ItemsSource = _sessions;
        JoinBox.SelectedItem = JoinBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == Settings.Current.JoinMode) ?? JoinBox.Items[0];
        PlayBtn.IsEnabled = !_busy;
        Greeting.Text = DateTime.Now.Hour switch
        {
            < 5 => "LATE NIGHT GAMING",
            < 12 => "GOOD MORNING",
            < 18 => "GOOD AFTERNOON",
            _ => "GOOD EVENING",
        };

        _tick.Tick += (_, _) =>
        {
            foreach (var v in _sessions) v.Refresh();
            RefreshCloseAll();
        };
        Loaded += async (_, _) =>
        {
            Launcher.SessionsChanged += OnSessions;
            History.Changed += OnLists;
            Favorites.Changed += OnLists;
            _tick.Start();
            SyncSessions();
            RefreshCloseAll();
            RefreshChips();
            LoadLists();
            await RefreshVersionAsync();
        };
        Unloaded += (_, _) =>
        {
            Launcher.SessionsChanged -= OnSessions;
            History.Changed -= OnLists;
            Favorites.Changed -= OnLists;
            _tick.Stop();
        };
    }

    private void Join_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (JoinBox.SelectedItem is not ComboBoxItem { Tag: string tag } || Settings.Current.JoinMode == tag) return;
        Settings.Current.JoinMode = tag;
        Settings.Save();
    }

    private void OnSessions() => Dispatcher.BeginInvoke(SyncSessions);

    private void RefreshCloseAll()
    {
        var n = RobloxService.RunningCount();
        CloseAllBtn.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        CloseAllText.Text = n > 1 ? $"Close all Roblox ({n})" : "Close Roblox";
    }

    private void CloseAll_Click(object sender, RoutedEventArgs e)
    {
        RobloxService.KillAll();
        RefreshCloseAll();
    }
    private void OnLists() => Dispatcher.BeginInvoke(LoadLists);

    private void SyncSessions()
    {
        var live = Launcher.Sessions;
        foreach (var gone in _sessions.Where(v => !live.Contains(v.Session)).ToList()) _sessions.Remove(gone);
        foreach (var s in live.Where(s => _sessions.All(v => v.Session != s)))
        {
            var view = new SessionView(s);
            _sessions.Add(view);
            Dispatcher.BeginInvoke(() =>
            {
                if (NowList.ItemContainerGenerator.ContainerFromItem(view) is UIElement c) Anim.FadeUp(c, 0, 20);
            }, DispatcherPriority.Loaded);
        }
        foreach (var v in _sessions) v.Refresh();
    }

    private void RefreshChips()
    {
        var s = Settings.Current;
        ChipFlags.Text = $"{FastFlags.BuildAll(s).Count} FastFlags";
        ChipMods.Text = s.ModsEnabled ? $"{Mods.CountModFiles()} mod files" : "Mods off";
        ChipFps.Text = s.FpsUnlock ? (s.FpsCap >= 1000 ? "Unlimited FPS" : $"{s.FpsCap} FPS cap") : "Default FPS";
    }

    private async Task RefreshVersionAsync()
    {
        var s = Settings.Current;
        if (!s.UseLatest && !string.IsNullOrWhiteSpace(s.PinnedVersion))
        {
            var g = RobloxService.NormalizeVersion(s.PinnedVersion);
            ChipVersion.Text = g;
            HeroSub.Text = RobloxService.IsInstalled(g) ? "Pinned version is installed and ready." : "Pinned version will be downloaded on launch.";
            return;
        }
        try
        {
            var latest = await RobloxService.GetLatestVersionAsync();
            ChipVersion.Text = latest;
            HeroSub.Text = RobloxService.IsInstalled(latest)
                ? "Latest Roblox is installed. Your tweaks and mods are applied on launch."
                : "A Roblox update is available. It downloads automatically when you hit play.";
        }
        catch
        {
            ChipVersion.Text = "offline";
            HeroSub.Text = "Can't reach Roblox right now.";
        }
    }

    private void LoadLists()
    {
        var favs = Favorites.Load().Take(6).ToList();
        FavList.ItemsSource = favs;
        FavEmpty.Visibility = favs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var recent = History.Load().GroupBy(h => h.PlaceId).Select(g => g.First()).Take(6).ToList();
        RecentList.ItemsSource = recent;
        RecentEmpty.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private IProgress<(string Text, double Percent)> MakeProgress() => new Progress<(string Text, double Percent)>(p =>
    {
        ProgressText.Text = p.Text;
        Progress.Value = p.Percent;
        if (p.Percent > 0 && p.Percent < 100)
        {
            Ring.IsIndeterminate = false;
            Ring.AnimateTo(p.Percent);
        }
    });

    private async Task RunBusy(string title, Func<IProgress<(string Text, double Percent)>, Task> work)
    {
        if (_busy) return;
        _busy = true;
        PlayBtn.IsEnabled = false;
        ProgressArea.Visibility = Visibility.Visible;
        Ring.Visibility = Visibility.Visible;
        Ring.IsIndeterminate = true;
        Anim.FadeUp(ProgressArea, 0, 8);
        HeroTitle.Text = title;
        try
        {
            await work(MakeProgress());
            Ring.IsIndeterminate = false;
            Ring.AnimateTo(100);
            HeroTitle.Text = "Have fun!";
            ProgressText.Text = "Roblox is starting.";
            await Task.Delay(1400);
            if (Settings.Current.MinimizeOnLaunch && Window.GetWindow(this) is Window w) w.WindowState = WindowState.Minimized;
        }
        catch (LaunchCancelled) { }
        catch (Exception ex)
        {
            Log.Write("Launch failed: " + ex.Message);
            Dialog.Info(Window.GetWindow(this), "Launch failed", ex.Message);
        }
        finally
        {
            _busy = false;
            PlayBtn.IsEnabled = true;
            ProgressArea.Visibility = Visibility.Collapsed;
            Ring.Visibility = Visibility.Collapsed;
            Ring.IsIndeterminate = false;
            Ring.Reset();
            HeroTitle.Text = "Ready to play";
            RefreshChips();
            await RefreshVersionAsync();
        }
    }

    public async void Launch(string? uri) => await RunBusy("Launching...", p => Launcher.LaunchActiveAsync(uri, p));

    private void Play_Click(object sender, RoutedEventArgs e) => Launch(null);

    // Card click opens the game in the server browser, the round play icon on the card starts it right away.
    private void Game_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: long id }) App.Shell?.OpenServers(id);
    }

    private void GamePlay_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: long id }) Launch(RobloxService.DeeplinkFor(id));
    }

    private async void Rejoin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SessionView v }) await RunBusy("Rejoining...", p => Launcher.RejoinAsync(v.Session, p));
    }

    private async void Hop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SessionView v }) await RunBusy("Server hopping...", p => Launcher.ServerHopAsync(v.Session, p));
    }

    private void Invite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SessionView v } || v.Session.JobId == null) return;
        try
        {
            Clipboard.SetText($"https://www.roblox.com/games/start?placeId={v.Session.PlaceId}&gameInstanceId={v.Session.JobId}");
            ToastWindow.Show("Copied", "Invite link copied. Friends can paste it into their browser.", "");
        }
        catch { }
    }

    private void CloseSession_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SessionView v }) return;
        try { v.Session.Process.Kill(); } catch { }
    }

    private void Quick_Click(object sender, RoutedEventArgs e) => RefreshChips();
    private void Library_Click(object sender, RoutedEventArgs e) => App.Shell?.Navigate("library");
    private void ChipVersion_Click(object sender, RoutedEventArgs e) => App.Shell?.Navigate("versions");
    private void ChipFlags_Click(object sender, RoutedEventArgs e) => App.Shell?.Navigate("tweaks");
    private void ChipMods_Click(object sender, RoutedEventArgs e) => App.Shell?.Navigate("mods");
}
