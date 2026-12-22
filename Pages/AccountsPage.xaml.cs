using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public class AccountView
{
    public AccountView(Account a) => Account = a;
    public Account Account { get; }
    public string Sub => Account.Sub;
    public bool IsRunning => Account.IsRunning;
    public bool IsActive => Settings.Current.ActiveAccount == Account.UserId && string.IsNullOrEmpty(Settings.Current.ActiveGroup);
}

public class GroupView
{
    public GroupView(AccountGroup g)
    {
        Group = g;
        Members = Accounts.MembersOf(g);
    }
    public AccountGroup Group { get; }
    public List<Account> Members { get; }
    public bool IsActive => Settings.Current.ActiveGroup == Group.Id;
    public string Info
    {
        get
        {
            var n = Members.Count;
            var delay = Group.DelaySeconds > 0 ? $"{Group.DelaySeconds}s between accounts" : "no delay";
            return $"{(n == 1 ? "1 account" : n + " accounts")}, {Group.ModeText.ToLowerInvariant()}, {delay}";
        }
    }
}

public partial class AccountsPage : UserControl
{
    private static bool _busy;

    public AccountsPage()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            Accounts.Changed += OnChanged;
            Launcher.SessionsChanged += OnChanged;
            Reload();
            try { await Accounts.RefreshAllAsync(); } catch (Exception e) { Log.Write("Account check failed: " + e.Message); }
        };
        Unloaded += (_, _) =>
        {
            Accounts.Changed -= OnChanged;
            Launcher.SessionsChanged -= OnChanged;
        };
    }

    private Window? Owner => Window.GetWindow(this);
    private void OnChanged() => Dispatcher.BeginInvoke(Reload);

    private void Reload()
    {
        var accounts = Accounts.All();
        var groups = Accounts.Groups();
        AccountList.ItemsSource = accounts.Select(a => new AccountView(a)).ToList();
        GroupList.ItemsSource = groups.Select(g => new GroupView(g)).ToList();
        NoAccounts.Visibility = accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoGroups.Visibility = groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ActiveText.Text = Settings.Current.ActiveAccount == 0 && string.IsNullOrEmpty(Settings.Current.ActiveGroup)
            ? "Play starts plain Roblox without an account. Pick one with the check mark button, or at the bottom of the sidebar."
            : "Play starts Roblox as: " + Accounts.ActiveLabel();
    }

    // ---- Game box ----

    private string? ResolveUri()
    {
        var text = GameBox.Text.Trim();
        var job = JobBox.Text.Trim();
        long place;
        if (text.Length == 0)
        {
            var last = History.Load().FirstOrDefault();
            if (last == null) return null;
            place = last.PlaceId;
        }
        else
        {
            place = GameInfo.ParsePlaceId(text) ?? throw new Exception("That is not a game link. Paste something like roblox.com/games/123456 or just the number.");
            if (job.Length == 0)
            {
                var m = Regex.Match(text, @"gameInstanceId=([0-9a-fA-F\-]{36})");
                if (m.Success) job = m.Groups[1].Value;
            }
        }
        if (job.Length > 0 && !Guid.TryParse(job, out _)) throw new Exception("The Job ID must look like 3f2a1c9e-1234-5678-9abc-def012345678.");
        return RobloxService.DeeplinkFor(place, job.Length > 0 ? job : null);
    }

    private async Task RunAsync(Func<string?, IProgress<(string Text, double Percent)>, Task> work)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var uri = ResolveUri();
            StatusArea.Visibility = Visibility.Visible;
            Bar.IsIndeterminate = true;
            StatusText.Text = "Starting...";
            var progress = new Progress<(string Text, double Percent)>(p => StatusText.Text = p.Text);
            await work(uri, progress);
            Bar.IsIndeterminate = false;
            Bar.AnimateTo(100);
            StatusText.Text = "Roblox is starting.";
            await Task.Delay(1400);
        }
        catch (Exception ex)
        {
            Log.Write("Account launch failed: " + ex.Message);
            Dialog.Info(Owner, "Launch failed", ex.Message);
        }
        finally
        {
            _busy = false;
            Bar.IsIndeterminate = false;
            Bar.Reset();
            StatusArea.Visibility = Visibility.Collapsed;
        }
    }

    // ---- Adding accounts ----

    private async Task AddViaBrowserAsync(string? groupId)
    {
        try
        {
            var token = await LoginWindow.GetTokenAsync(Owner);
            if (token == null) return;
            var a = await Accounts.AddFromTokenAsync(token);
            if (groupId != null) Accounts.AddToGroup(groupId, a.UserId);
            ToastWindow.Show("Account added", a.Name, "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Couldn't add the account", ex.Message); }
    }

    private async void AddBrowser_Click(object sender, RoutedEventArgs e) => await AddViaBrowserAsync(null);

    private async void AddToken_Click(object sender, RoutedEventArgs e)
    {
        var text = Dialog.Prompt(Owner, "Add token", "Paste the .ROBLOSECURITY value of an account. One per line to add several at once.", "", true, "_|WARNING:-DO-NOT-SHARE-THIS...");
        if (string.IsNullOrWhiteSpace(text)) return;
        var added = new List<string>();
        var failed = new List<string>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try { added.Add((await Accounts.AddFromTokenAsync(line)).Name); }
            catch (Exception ex) { failed.Add(ex.Message); }
        }
        if (added.Count > 0) ToastWindow.Show("Accounts added", string.Join(", ", added), "");
        if (failed.Count > 0) Dialog.Info(Owner, $"{failed.Count} token(s) failed", string.Join("\n", failed.Distinct()));
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await Accounts.RefreshAllAsync();
            var bad = Accounts.All().Count(a => a.Expired);
            ToastWindow.Show("Logins checked", bad == 0 ? "All accounts are still logged in." : $"{bad} account(s) need a new login.", "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Check failed", ex.Message); }
    }

    // ---- Accounts ----

    private async void AccPlay_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AccountView v }) await RunAsync((uri, p) => Launcher.LaunchAsync(uri, p, v.Account));
    }

    private void AccUse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AccountView v }) return;
        if (v.IsActive) Accounts.SetActive(0, "");
        else Accounts.SetActive(v.Account.UserId, "");
    }

    private void AccStop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AccountView v }) return;
        foreach (var s in Launcher.Sessions.Where(s => s.Account?.UserId == v.Account.UserId))
        {
            try { s.Process.Kill(); } catch { }
        }
    }

    private void AccGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AccountView v }) return;
        var groups = Accounts.Groups();
        if (groups.Count == 0)
        {
            Dialog.Info(Owner, "No groups yet", "Create a group first with \"New group\", then add accounts to it.");
            return;
        }
        var result = Dialog.Checklist(Owner, v.Account.Title, "Groups this account belongs to", groups.Select(g => g.Name).ToList(),
            groups.Select(g => g.Members.Contains(v.Account.UserId)).ToList());
        if (result == null) return;
        try
        {
            for (int i = 0; i < groups.Count; i++)
            {
                if (result[i]) Accounts.AddToGroup(groups[i].Id, v.Account.UserId);
                else Accounts.RemoveFromGroup(groups[i].Id, v.Account.UserId);
            }
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }

    private void AccNote_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AccountView v }) return;
        var text = Dialog.Prompt(Owner, "Nickname", $"Shown instead of the Roblox name. Leave empty to reset ({v.Account.Name}).", v.Account.Note);
        if (text == null) return;
        try { Accounts.SetNote(v.Account.UserId, text); }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }

    private void AccRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AccountView v }) return;
        if (!Dialog.Confirm(Owner, "Remove account", $"Remove {v.Account.Title} from CrypTrap? The saved login is deleted. Your Roblox account itself is not touched.", "Remove", true)) return;
        try { Accounts.Remove(v.Account.UserId); }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }

    // ---- Groups ----

    private void NewGroup_Click(object sender, RoutedEventArgs e)
    {
        var name = Dialog.Prompt(Owner, "New group", "Name of the group, e.g. Main or Farm.", "", false, "Group name");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            var g = Accounts.CreateGroup(name);
            if (Accounts.All().Count > 0) EditMembers(g);
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }

    private void EditMembers(AccountGroup g)
    {
        var all = Accounts.All();
        if (all.Count == 0)
        {
            Dialog.Info(Owner, "No accounts yet", "Add an account first, then put it into a group.");
            return;
        }
        var current = Accounts.FindGroup(g.Id) ?? g;
        var result = Dialog.Checklist(Owner, current.Name, "Accounts in this group", all.Select(a => a.Title).ToList(), all.Select(a => current.Members.Contains(a.UserId)).ToList(), "Save",
            all.Select(a => string.Join(", ", new[] { a.DisplayName, "@" + a.Name, "ID " + a.UserId }.Where(x => x.Length > 1 && x != a.Title))).ToList(),
            all.Select(a => a.AvatarUrl).ToList());
        if (result == null) return;
        try
        {
            Accounts.ChangeGroup(g.Id, x =>
            {
                x.Members.Clear();
                for (int i = 0; i < all.Count; i++) if (result[i]) x.Members.Add(all[i].UserId);
            });
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }

    private async void GrpLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GroupView v }) await RunAsync((uri, p) => Launcher.LaunchGroupAsync(uri, v.Group, p));
    }

    private void GrpUse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GroupView v }) return;
        if (v.IsActive) Accounts.SetActive(0, "");
        else Accounts.SetActive(0, v.Group.Id);
    }

    private void GrpMembers_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GroupView v }) EditMembers(v.Group);
    }

    private async void GrpNew_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GroupView v }) await AddViaBrowserAsync(v.Group.Id);
    }

    private void GrpSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GroupView v }) return;
        var same = new RadioButton { Content = "Same server", Style = (Style)FindResource("Segment"), GroupName = "gmode", IsChecked = v.Group.Mode != "separate" };
        var apart = new RadioButton { Content = "Own server each", Style = (Style)FindResource("Segment"), GroupName = "gmode", IsChecked = v.Group.Mode == "separate" };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(same);
        panel.Children.Add(apart);
        var host = new Border { Style = (Style)FindResource("SegmentHost"), HorizontalAlignment = HorizontalAlignment.Left, Child = panel };
        var hint = new TextBlock
        {
            Style = (Style)FindResource("Sub"),
            Margin = new Thickness(0, 8, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            Text = "Same server: everyone joins one server (a Job ID or invite link in the game box is used, otherwise one with enough room is picked). Own server each: every account gets a different server.",
        };
        var delay = new TextBox { Text = v.Group.DelaySeconds.ToString(), Width = 90, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        var body = new StackPanel();
        body.Children.Add(host);
        body.Children.Add(hint);
        body.Children.Add(new TextBlock { Text = "Seconds between accounts", Margin = new Thickness(0, 16, 0, 0), FontWeight = FontWeights.SemiBold });
        body.Children.Add(delay);
        if (!Dialog.Form(Owner, v.Group.Name, "Group settings", body, "Save", 500)) return;
        var seconds = int.TryParse(delay.Text, out var n) ? Math.Clamp(n, 0, 120) : v.Group.DelaySeconds;
        try
        {
            Accounts.ChangeGroup(v.Group.Id, g =>
            {
                g.Mode = apart.IsChecked == true ? "separate" : "same";
                g.DelaySeconds = seconds;
            });
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }

    private void GrpRename_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GroupView v }) return;
        var name = Dialog.Prompt(Owner, "Rename group", "", v.Group.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        try { Accounts.ChangeGroup(v.Group.Id, g => g.Name = name.Trim()); }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }

    private void GrpDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GroupView v }) return;
        if (!Dialog.Confirm(Owner, "Delete group", $"Delete the group \"{v.Group.Name}\"? The accounts stay.", "Delete", true)) return;
        try { Accounts.DeleteGroup(v.Group.Id); }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }
}
