using System.Windows;
using System.Windows.Controls;
using CrypTrap.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public class InstalledItem
{
    public string Guid { get; set; } = "";
    public string Info { get; set; } = "";
    public bool Active { get; set; }
}

public partial class VersionsPage : UserControl
{
    private List<RobloxVersion> _all = new();
    private string? _latest;
    private bool _loading = true;
    private static bool _busy;

    public VersionsPage()
    {
        InitializeComponent();
        var s = Settings.Current;
        ModeLatest.IsChecked = s.UseLatest;
        ModePinned.IsChecked = !s.UseLatest;
        VersionBox.Text = s.PinnedVersion;
        DownloadBtn.IsEnabled = !_busy;
        _loading = false;
        UpdateActive();
        RefreshInstalled();
        Loaded += async (_, _) => await LoadAsync();
    }

    private Window? Owner => Window.GetWindow(this);

    private async Task LoadAsync()
    {
        try
        {
            _latest = await RobloxService.GetLatestVersionAsync();
            LatestText.Text = "Latest on Roblox: " + _latest;
        }
        catch { LatestText.Text = "Can't reach Roblox"; }
        _all = await RobloxService.GetVersionHistoryAsync();
        Filter();
        RefreshInstalled();
    }

    private void Filter()
    {
        var q = Search.Text.Trim();
        var items = q.Length == 0 ? _all : _all.Where(v =>
            v.Guid.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            v.FileVersion.Contains(q) || v.DateText.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        AllList.ItemsSource = items;
        AllCount.Text = $"{items.Count} versions  ·  click one to select it";
    }

    private string? ActiveGuid
    {
        get
        {
            var s = Settings.Current;
            return s.UseLatest || string.IsNullOrWhiteSpace(s.PinnedVersion) ? _latest : RobloxService.NormalizeVersion(s.PinnedVersion);
        }
    }

    private void UpdateActive()
    {
        var s = Settings.Current;
        ActiveText.Text = s.UseLatest || string.IsNullOrWhiteSpace(s.PinnedVersion)
            ? "Active: always the latest version"
            : "Active: " + RobloxService.NormalizeVersion(s.PinnedVersion);
    }

    private static readonly Dictionary<string, long> SizeCache = new();
    private bool _sizing;

    private async void FillSizes(List<string> guids)
    {
        var missing = guids.Where(g => !SizeCache.ContainsKey(g)).ToList();
        if (missing.Count == 0 || _sizing) return;
        _sizing = true;
        var sizes = await Task.Run(() => missing.ToDictionary(g => g, g => Format.DirSize(RobloxService.VersionDir(g))));
        foreach (var kv in sizes) SizeCache[kv.Key] = kv.Value;
        _sizing = false;
        if (IsLoaded) RefreshInstalled();
    }

    private void RefreshInstalled()
    {
        var active = ActiveGuid;
        var guids = RobloxService.InstalledVersions();
        foreach (var gone in SizeCache.Keys.Except(guids).ToList()) SizeCache.Remove(gone);
        var list = guids.Select(g => new InstalledItem
        {
            Guid = g,
            Active = g == active,
            Info = (SizeCache.TryGetValue(g, out var size) ? Format.Size(size) : "measuring...")
                   + (g == _latest ? "  ·  latest" : "") + (g == active ? "  ·  in use" : ""),
        }).ToList();
        FillSizes(guids);
        InstalledList.ItemsSource = list;
        InstalledCount.Text = list.Count == 1 ? "1 version on your PC" : $"{list.Count} versions on your PC";
        InstalledEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var v in _all) v.Installed = list.Any(i => i.Guid == v.Guid);
        AllList.Items.Refresh();
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = Settings.Current;
        s.UseLatest = ModeLatest.IsChecked == true;
        if (!s.UseLatest && string.IsNullOrWhiteSpace(s.PinnedVersion) && RobloxService.LooksValid(RobloxService.NormalizeVersion(VersionBox.Text)))
            s.PinnedVersion = RobloxService.NormalizeVersion(VersionBox.Text);
        if (!s.UseLatest && string.IsNullOrWhiteSpace(s.PinnedVersion))
        {
            Dialog.Info(Owner, "Pick a version first", "Type a version or click one in the list, then hit Pin.");
            _loading = true;
            ModeLatest.IsChecked = true;
            s.UseLatest = true;
            _loading = false;
        }
        Settings.Save();
        UpdateActive();
        RefreshInstalled();
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) Filter();
    }

    private void All_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (AllList.SelectedItem is RobloxVersion v) VersionBox.Text = v.Guid;
    }

    private string? ReadInput()
    {
        var text = VersionBox.Text.Trim();
        if (text.Length == 0)
        {
            Dialog.Info(Owner, "No version", "Type a version or pick one from the list.");
            return null;
        }
        var g = RobloxService.NormalizeVersion(text);
        if (!RobloxService.LooksValid(g))
        {
            Dialog.Info(Owner, "Invalid version", "A version looks like version- followed by 16 characters (0-9, a-f).");
            return null;
        }
        return g;
    }

    private void Pin(string guid)
    {
        var s = Settings.Current;
        s.PinnedVersion = guid;
        s.UseLatest = false;
        Settings.Save();
        _loading = true;
        VersionBox.Text = guid;
        ModePinned.IsChecked = true;
        _loading = false;
        UpdateActive();
        RefreshInstalled();
        ToastWindow.Show("Version pinned", guid, "");
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (ReadInput() is { } g) Pin(g);
    }

    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || ReadInput() is not { } g) return;
        if (RobloxService.IsInstalled(g))
        {
            Dialog.Info(Owner, "Already installed", "This version is already on your PC.");
            return;
        }
        _busy = true;
        DownloadBtn.IsEnabled = false;
        ProgressArea.Visibility = Visibility.Visible;
        Ring.IsIndeterminate = true;
        Anim.FadeUp(ProgressArea, 0, 8);
        try
        {
            var progress = new Progress<(string Text, double Percent)>(p =>
            {
                ProgressText.Text = p.Text;
                PercentText.Text = p.Percent > 0 ? $"{p.Percent:0}%" : "";
                if (p.Percent > 0)
                {
                    Ring.IsIndeterminate = false;
                    Ring.AnimateTo(p.Percent);
                }
            });
            await RobloxService.InstallAsync(g, progress);
            RefreshInstalled();
            if (Dialog.Confirm(Owner, "Installed", $"{g} is ready. Pin it now so Roblox launches with this version?", "Pin it"))
                Pin(g);
        }
        catch (Exception ex)
        {
            Log.Write("Download failed: " + ex.Message);
            Dialog.Info(Owner, "Download failed", ex.Message);
        }
        finally
        {
            _busy = false;
            DownloadBtn.IsEnabled = true;
            ProgressArea.Visibility = Visibility.Collapsed;
            Ring.IsIndeterminate = false;
            Ring.Reset();
        }
    }

    private void UseInstalled_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string g }) Pin(g);
    }

    private void DeleteInstalled_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string g }) return;
        if (!Dialog.Confirm(Owner, "Delete version", $"Remove {g} from your PC?", "Delete", true)) return;
        try
        {
            RobloxService.DeleteVersion(g);
            var s = Settings.Current;
            if (!s.UseLatest && RobloxService.NormalizeVersion(s.PinnedVersion) == g)
                Dialog.Info(Owner, "Heads up", "That was your pinned version. It downloads again on the next launch.");
            RefreshInstalled();
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }
}
