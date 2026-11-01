using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using CrypTrap.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public partial class ServersPage : UserControl
{
    private static string _sort = GameInfo.DiscoverSorts[0].Id;

    private GameDetails? _game;
    private readonly List<ServerInfo> _servers = new();
    private string? _cursor;
    private bool _loadingMore;
    private bool _fewest = true;
    private int _view;

    public ServersPage()
    {
        InitializeComponent();
        JoinBox.SelectedItem = JoinBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == Settings.Current.JoinMode) ?? JoinBox.Items[0];
        BuildSorts();
        Loaded += async (_, _) =>
        {
            if (GameInfo.ParsePlaceId(Settings.Current.LastServerPlace) is long id) await OpenGameAsync(id);
            else await ShowDiscoverAsync();
        };
    }

    private Window? Owner => Window.GetWindow(this);

    private void BuildSorts()
    {
        foreach (var (id, name) in GameInfo.DiscoverSorts)
        {
            var rb = new RadioButton
            {
                Style = (Style)FindResource("Segment"),
                GroupName = "discover",
                Content = name,
                Tag = id,
                IsChecked = id == _sort,
            };
            rb.Checked += async (_, _) =>
            {
                if (!IsLoaded) return;
                _sort = id;
                await ShowDiscoverAsync();
            };
            SortPanel.Children.Add(rb);
        }
    }

    private void ShowEmpty(string title, string sub, bool loading)
    {
        Empty.Visibility = Visibility.Visible;
        ListArea.Visibility = Visibility.Collapsed;
        DiscoverScroll.Visibility = Visibility.Collapsed;
        EmptyTitle.Text = title;
        EmptySub.Text = sub;
        Loading.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
    }

    // Discover and search results

    private int EnterDiscover(string title, bool sorts)
    {
        _game = null;
        GameCard.Visibility = Visibility.Collapsed;
        ListArea.Visibility = Visibility.Collapsed;
        DiscoverArea.Visibility = Visibility.Visible;
        DiscoverTitle.Text = title;
        SortHost.Visibility = sorts ? Visibility.Visible : Visibility.Collapsed;
        return ++_view;
    }

    private void ShowTiles(List<GameTile> list, string emptyTitle, string emptySub)
    {
        if (list.Count == 0)
        {
            ShowEmpty(emptyTitle, emptySub, false);
            return;
        }
        DiscoverList.ItemsSource = list;
        Empty.Visibility = Visibility.Collapsed;
        DiscoverScroll.Visibility = Visibility.Visible;
        DiscoverScroll.ScrollToTop();
        Anim.FadeUp(DiscoverScroll, 0, 14);
    }

    private async Task ShowDiscoverAsync()
    {
        var view = EnterDiscover("DISCOVER", true);
        ShowEmpty("Loading games...", "", true);
        try
        {
            var list = await GameInfo.DiscoverAsync(_sort);
            if (view == _view) ShowTiles(list, "Nothing here", "Roblox returned no games for this list.");
        }
        catch (Exception ex)
        {
            if (view == _view) ShowEmpty("Couldn't load games", ex.Message, false);
        }
    }

    private async Task SearchAsync()
    {
        var text = PlaceBox.Text.Trim();
        if (text.Length == 0)
        {
            await ShowDiscoverAsync();
            return;
        }
        if (GameInfo.ParsePlaceId(text) is long id)
        {
            await OpenGameAsync(id);
            return;
        }
        var view = EnterDiscover($"RESULTS FOR \"{text.ToUpperInvariant()}\"", false);
        ShowEmpty("Searching...", "", true);
        try
        {
            var list = await GameInfo.SearchAsync(text);
            if (view == _view) ShowTiles(list, "No games found", "Check the spelling or try a shorter name.");
        }
        catch (Exception ex)
        {
            if (view == _view) ShowEmpty("Search failed", ex.Message, false);
        }
    }

    // One game and its servers

    private async Task OpenGameAsync(long id)
    {
        var view = ++_view;
        _game = null;
        DiscoverArea.Visibility = Visibility.Collapsed;
        Settings.Current.LastServerPlace = id.ToString();
        ShowEmpty("Loading...", "Fetching game info and servers.", true);
        var game = await GameInfo.GetAsync(id, fresh: true);
        if (view != _view) return;
        _game = game;
        GameName.Text = game.Name;
        var bits = new List<string>();
        if (!string.IsNullOrEmpty(game.Creator)) bits.Add("by " + game.Creator);
        if (game.Playing > 0) bits.Add($"{game.Playing:N0} playing now");
        if (game.Visits > 0) bits.Add($"{game.Visits:N0} visits");
        GameSub.Text = string.Join("   ·   ", bits);
        try { GameIcon.ImageSource = string.IsNullOrEmpty(game.IconUrl) ? null : new BitmapImage(new Uri(game.IconUrl)); } catch { }
        UpdateFav();
        if (GameCard.Visibility != Visibility.Visible)
        {
            GameCard.Visibility = Visibility.Visible;
            Anim.FadeUp(GameCard);
        }
        await LoadServersAsync(reset: true);
    }

    private void UpdateFav()
    {
        if (_game == null) return;
        var fav = Favorites.Contains(_game.PlaceId);
        FavIcon.Text = fav ? "" : "";
        FavIcon.Foreground = fav ? (System.Windows.Media.Brush)FindResource("Warn") : (System.Windows.Media.Brush)FindResource("Muted");
        FavBtn.ToolTip = fav ? "Remove from favorites" : "Add to favorites";
    }

    private async Task LoadServersAsync(bool reset)
    {
        var game = _game;
        if (game == null) return;
        if (!reset && (_loadingMore || _cursor == null)) return;
        var view = reset ? ++_view : _view;
        _loadingMore = !reset;
        try
        {
            if (reset)
            {
                _fewest = SortMany.IsChecked != true;
                _servers.Clear();
                _cursor = null;
                ShowEmpty("Loading servers...", "", true);
            }
            var page = await GameInfo.GetServersAsync(game.PlaceId, _fewest, _cursor);
            if (view != _view || _game != game) return;
            _servers.AddRange(page.Servers);
            _cursor = page.NextCursor;
            Render();
        }
        catch (Exception ex)
        {
            Log.Write("Server list failed: " + ex.Message);
            if (view != _view || _game != game) return;
            if (_servers.Count == 0) ShowEmpty("Couldn't load servers", ex.Message, false);
            else Dialog.Info(Owner, "Couldn't load more", ex.Message);
        }
        finally
        {
            if (!reset && view == _view) _loadingMore = false;
        }
    }

    private void Render()
    {
        if (_servers.Count == 0)
        {
            ShowEmpty("No public servers", "Nobody is playing right now, or the game only has private servers.", false);
            return;
        }
        IEnumerable<ServerInfo> items = _servers;
        if (HideFull.IsChecked == true) items = items.Where(s => !s.Full);
        if (SortPing.IsChecked == true) items = items.OrderBy(s => s.Ping <= 0 ? int.MaxValue : s.Ping);
        List.ItemsSource = items.ToList();
        Empty.Visibility = Visibility.Collapsed;
        ListArea.Visibility = Visibility.Visible;
        var open = _servers.Count(s => !s.Full);
        CountText.Text = $"{_servers.Count} servers  ·  {open} with free slots  ·  {_servers.Sum(s => s.Playing):N0} players";
        MoreBtn.IsEnabled = _cursor != null;
    }

    private void Launch(string? jobId)
    {
        if (_game == null) return;
        App.Shell?.LaunchGame(RobloxService.DeeplinkFor(_game.PlaceId, jobId));
    }

    private static void Copy(string text, string message)
    {
        try
        {
            Clipboard.SetText(text);
            ToastWindow.Show("Copied", message, "");
        }
        catch { }
    }

    private async void Search_Click(object sender, RoutedEventArgs e) => await SearchAsync();

    private async void PlaceBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await SearchAsync();
    }

    private async void Tile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GameTile t }) await OpenGameAsync(t.PlaceId);
    }

    private void TilePlay_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GameTile t }) App.Shell?.LaunchGame(RobloxService.DeeplinkFor(t.PlaceId));
    }

    private async void Back_Click(object sender, RoutedEventArgs e)
    {
        Settings.Current.LastServerPlace = "";
        if (PlaceBox.Text.Trim().Length > 0 && GameInfo.ParsePlaceId(PlaceBox.Text) == null) await SearchAsync();
        else
        {
            PlaceBox.Text = "";
            await ShowDiscoverAsync();
        }
    }

    private async void Sort_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _game == null) return;
        if (sender != SortPing) await LoadServersAsync(reset: true);
        else if (_servers.Count > 0) Render();
    }

    private void Join_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (JoinBox.SelectedItem is not ComboBoxItem { Tag: string tag } || Settings.Current.JoinMode == tag) return;
        Settings.Current.JoinMode = tag;
        Settings.Save();
    }

    private void QuickJoin_Click(object sender, RoutedEventArgs e) => Launch(null);

    private void HideFull_Click(object sender, RoutedEventArgs e)
    {
        if (_game != null && _servers.Count > 0) Render();
    }

    private async void More_Click(object sender, RoutedEventArgs e) => await LoadServersAsync(reset: false);
    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadServersAsync(reset: true);

    private void Join_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ServerInfo s }) return;
        if (s.Full && !Dialog.Confirm(Owner, "Server is full", "This server is full right now. Try anyway?", "Try anyway")) return;
        Launch(s.Id);
    }

    private void CopyJob_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) Copy(id, "Job ID copied to clipboard.");
    }

    private void CopyInvite_Click(object sender, RoutedEventArgs e)
    {
        if (_game != null && sender is Button { Tag: string id })
            Copy(WinShell.InviteUrl(_game.PlaceId, id), "Invite link copied. Friends open it in their browser to join this server.");
    }

    private void JobJoin_Click(object sender, RoutedEventArgs e)
    {
        var job = JobBox.Text.Trim();
        if (!Regex.IsMatch(job, "^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$"))
        {
            Dialog.Info(Owner, "Invalid Job ID", "A Job ID looks like 39222501-3e3f-4b37-861a-78bee59f4834.");
            return;
        }
        Launch(job);
    }

    private void Random_Click(object sender, RoutedEventArgs e)
    {
        var open = _servers.Where(s => !s.Full).ToList();
        if (open.Count == 0) { Launch(null); return; }
        Launch(open[Random.Shared.Next(open.Count)].Id);
    }

    private void Smallest_Click(object sender, RoutedEventArgs e)
    {
        var pick = _servers.Where(s => !s.Full && s.Playing > 0).OrderBy(s => s.Playing).FirstOrDefault()
                   ?? _servers.Where(s => !s.Full).OrderBy(s => s.Playing).FirstOrDefault();
        Launch(pick?.Id);
    }

    private void PlayGame_Click(object sender, RoutedEventArgs e) => Launch(null);

    private void OpenPage_Click(object sender, RoutedEventArgs e)
    {
        if (_game != null) WinShell.OpenUrl(WinShell.GameUrl(_game.PlaceId));
    }

    private async void Shortcut_Click(object sender, RoutedEventArgs e)
    {
        var game = _game;
        if (game == null) return;
        try
        {
            await WinShell.CreateGameShortcutAsync(game.PlaceId, game.Name, game.IconUrl);
            ToastWindow.Show("Shortcut created", $"{game.Name} is on your desktop now.", "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Couldn't create shortcut", ex.Message); }
    }

    private void Fav_Click(object sender, RoutedEventArgs e)
    {
        if (_game == null) return;
        try { Favorites.Toggle(_game); }
        catch (Exception ex)
        {
            Dialog.Info(Owner, "Favorites", ex.Message);
            return;
        }
        UpdateFav();
        ToastWindow.Show("Favorites", Favorites.Contains(_game.PlaceId) ? $"Added {_game.Name}" : $"Removed {_game.Name}", "");
    }
}
