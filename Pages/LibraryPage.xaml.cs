using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CrypTrap.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public partial class LibraryPage : UserControl
{
    private List<HistoryEntry> _history = new();

    public LibraryPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Favorites.Changed += OnChanged;
            History.Changed += OnChanged;
            Reload();
        };
        Unloaded += (_, _) =>
        {
            Favorites.Changed -= OnChanged;
            History.Changed -= OnChanged;
        };
    }

    private Window? Owner => Window.GetWindow(this);
    private bool ShowingFav => TabFav.IsChecked == true;

    private void OnChanged() => Dispatcher.BeginInvoke(Reload);

    private void Reload()
    {
        var favs = Favorites.Load();
        FavList.ItemsSource = favs;
        _history = History.Load();
        FilterHistory();
        UpdateView();
    }

    private void FilterHistory()
    {
        var q = Search.Text.Trim();
        HistList.ItemsSource = q.Length == 0 ? _history : _history.Where(h =>
            h.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            h.Creator.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            h.PlaceId.ToString().Contains(q)).ToList();
    }

    private void UpdateView()
    {
        var fav = ShowingFav;
        FavTools.Visibility = fav ? Visibility.Visible : Visibility.Collapsed;
        HistTools.Visibility = fav ? Visibility.Collapsed : Visibility.Visible;
        var count = fav ? FavList.Items.Count : HistList.Items.Count;
        FavArea.Visibility = fav && count > 0 ? Visibility.Visible : Visibility.Collapsed;
        HistList.Visibility = !fav && count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyIcon.Text = fav ? "" : "";
        EmptyTitle.Text = fav ? "No favorites yet" : "No history yet";
        EmptySub.Text = fav ? "Paste a game link above, or star games in your history and the server browser."
                            : "Play something through CrypTrap and it lands here.";
    }

    private void Tab_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateView();
        UIElement target = ShowingFav ? FavArea : HistList;
        if (target.Visibility == Visibility.Visible) Anim.SlideIn(target, ShowingFav ? -30 : 30);
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        FilterHistory();
        UpdateView();
    }

    private async Task AddAsync()
    {
        var id = GameInfo.ParsePlaceId(AddBox.Text);
        if (id == null)
        {
            Dialog.Info(Owner, "Not a game link", "Paste a link like roblox.com/games/123456 or just the number.");
            return;
        }
        var g = await GameInfo.GetAsync(id.Value);
        Favorites.Add(g);
        AddBox.Text = "";
        ToastWindow.Show("Favorites", $"Added {g.Name}", "");
    }

    private async void Add_Click(object sender, RoutedEventArgs e) => await AddAsync();

    private async void AddBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await AddAsync();
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: long id }) App.Shell?.LaunchGame(RobloxService.DeeplinkFor(id));
    }

    private void Servers_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: long id }) App.Shell?.OpenServers(id);
    }

    private void RejoinServer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HistoryEntry h }) App.Shell?.LaunchGame(RobloxService.DeeplinkFor(h.PlaceId, h.JobId));
    }

    private void CopyHistJob_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HistoryEntry h }) return;
        try
        {
            Clipboard.SetText(h.JobId);
            ToastWindow.Show("Copied", "Job ID copied to clipboard.", "");
        }
        catch { }
    }

    private async void FavShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: FavoriteEntry f }) return;
        try
        {
            await WinShell.CreateGameShortcutAsync(f.PlaceId, f.Name, f.IconUrl);
            ToastWindow.Show("Shortcut created", $"{f.Name} is on your desktop now.", "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Couldn't create shortcut", ex.Message); }
    }

    private void Unfav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: long id }) Favorites.Remove(id);
    }

    private void ToggleFav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HistoryEntry h }) return;
        var g = new GameDetails { PlaceId = h.PlaceId, Name = h.Name, Creator = h.Creator, IconUrl = h.IconUrl };
        var adding = !Favorites.Contains(h.PlaceId);
        Favorites.Toggle(g);
        ToastWindow.Show("Favorites", adding ? $"Added {h.Name}" : $"Removed {h.Name}", "");
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        var pick = Dialog.Checklist(Owner, "Clear history", "Deletes your play history list. Your Stats tab keeps its numbers unless you turn this on.",
            new[] { "Delete my stats too" }, new[] { false }, "Clear");
        if (pick == null) return;
        if (pick[0]) PlayStats.Clear();
        History.Clear();
    }
}
