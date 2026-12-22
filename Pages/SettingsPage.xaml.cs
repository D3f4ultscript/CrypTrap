using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using CrypTrap.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public class CleanItem
{
    public string Icon { get; set; } = "";
    public string Title { get; set; } = "";
    public string Desc { get; set; } = "";
    public long Size { get; set; }
    public string SizeText => Format.Size(Size);
    public Action Clean { get; set; } = () => { };
}

// The colors of one theme for its preview tile.
public class ThemeCard
{
    private readonly Dictionary<string, Color> _colors;

    public ThemeCard(ThemeDef theme)
    {
        Name = theme.Name;
        _colors = Palette.Build(theme);
    }

    public string Name { get; }
    public Brush Bg => Get("Bg");
    public Brush Side => Get("Side");
    public Brush SideText => Get("SideText");
    public Brush Panel => Get("Panel");
    public Brush Text => Get("Text");
    public Brush Muted => Get("Muted");
    public Brush Accent => Get("Accent");

    private SolidColorBrush Get(string key) => new(_colors[key]);
}

public partial class SettingsPage : UserControl
{
    private bool _loading = true;
    private List<CleanItem> _clean = new();

    public SettingsPage()
    {
        InitializeComponent();
        DataContext = Settings.Current;
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        AboutVersion.Text = $"Version {v?.Major}.{v?.Minor}.{v?.Build}";
        BuildThemes();
        AutoStart.IsChecked = WinShell.StartsWithWindows;
        BreakBox.SelectedItem = BreakBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == Settings.Current.BreakReminder.ToString()) ?? BreakBox.Items[0];
        JoinBox.SelectedItem = JoinBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == Settings.Current.JoinMode) ?? JoinBox.Items[0];
        _loading = false;
        UpdateDefault();
        Unloaded += (_, _) => Log.Line -= OnLogLine;
    }

    private Window? Owner => Window.GetWindow(this);

    private void BuildThemes()
    {
        foreach (var t in Palette.Themes)
        {
            var tile = new RadioButton
            {
                Style = (Style)FindResource("ThemeTile"),
                DataContext = new ThemeCard(t),
                Tag = t.Key,
                IsChecked = t == Palette.Find(Settings.Current.Theme),
            };
            System.Windows.Automation.AutomationProperties.SetName(tile, t.Name);
            tile.Checked += Theme_Checked;
            (t.IsLight ? LightThemes : DarkThemes).Children.Add(tile);
        }
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string key }) return;
        Settings.Current.Theme = key;
        App.ApplyTheme(key);
        Settings.Save();
    }

    private void AutoStart_Click(object sender, RoutedEventArgs e)
    {
        try { WinShell.SetStartWithWindows(AutoStart.IsChecked == true); }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
        AutoStart.IsChecked = WinShell.StartsWithWindows;
    }

    private void Break_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || BreakBox.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        Settings.Current.BreakReminder = int.Parse(tag);
        Settings.Save();
    }

    private void Join_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || JoinBox.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        Settings.Current.JoinMode = tag;
        Settings.Save();
    }

    private void Motion_Click(object sender, RoutedEventArgs e) => Settings.Save();

    private void Tab_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        GeneralView.Visibility = TabGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        StorageView.Visibility = TabStorage.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        LogsView.Visibility = TabLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AboutView.Visibility = TabAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        Log.Line -= OnLogLine;
        if (TabStorage.IsChecked == true) _ = RefreshCleanAsync();
        if (TabLogs.IsChecked == true) LoadLog();

        UIElement shown = TabGeneral.IsChecked == true ? GeneralView : TabStorage.IsChecked == true ? StorageView : TabLogs.IsChecked == true ? LogsView : AboutView;
        Anim.FadeIn(shown);
    }

    private void UpdateDefault()
    {
        var on = RobloxService.IsDefaultLauncher();
        DefaultDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, on ? "Success" : "Faint");
        DefaultText.Text = on ? "CrypTrap is your default launcher" : "Roblox uses its own launcher right now";
    }

    private void Register_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            RobloxService.RegisterProtocols();
            ToastWindow.Show("Default launcher", "Website joins now go through CrypTrap.", "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
        UpdateDefault();
    }

    private void Unregister_Click(object sender, RoutedEventArgs e)
    {
        try { RobloxService.UnregisterProtocols(); }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
        UpdateDefault();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "CrypTrap backup|*.json", FileName = $"CrypTrap-Backup-{DateTime.Now:yyyy-MM-dd}.json" };
        if (dlg.ShowDialog(Owner) != true) return;
        try
        {
            Settings.Save();
            File.Copy(Paths.SettingsFile, dlg.FileName, true);
            ToastWindow.Show("Backup saved", Path.GetFileName(dlg.FileName), "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Couldn't save backup", ex.Message); }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "CrypTrap backup|*.json" };
        if (dlg.ShowDialog(Owner) != true) return;
        try
        {
            var s = System.Text.Json.JsonSerializer.Deserialize<Settings>(File.ReadAllText(dlg.FileName), Json.Options)
                    ?? throw new Exception("The file is empty");
            s.SavedProtocolCommand = Settings.Current.SavedProtocolCommand;
            s.SavedRobloxProtocolCommand = Settings.Current.SavedRobloxProtocolCommand;
            Settings.Replace(s);
            App.ApplyTheme(Settings.Current.Theme);
            ToastWindow.Show("Backup loaded", "All settings were restored.", "");
            App.Shell?.Navigate("settings");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", "Couldn't read that file: " + ex.Message); }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (!Dialog.Confirm(Owner, "Reset everything", "Set all settings and custom FastFlags back to default? Installed versions, mods and history stay.", "Reset", true)) return;
        Settings.Replace(new Settings
        {
            SavedProtocolCommand = Settings.Current.SavedProtocolCommand,
            SavedRobloxProtocolCommand = Settings.Current.SavedRobloxProtocolCommand,
        });
        App.ApplyTheme(Settings.Current.Theme);
        App.Shell?.Navigate("home");
    }

    // Storage

    private static List<string> OldVersions()
    {
        var installed = RobloxService.InstalledVersions();
        var keep = new HashSet<string>();
        if (installed.Count > 0) keep.Add(installed[0]);
        var s = Settings.Current;
        if (!string.IsNullOrWhiteSpace(s.PinnedVersion)) keep.Add(RobloxService.NormalizeVersion(s.PinnedVersion));
        return installed.Where(g => !keep.Contains(g)).ToList();
    }

    private static List<string> BrokenVersions() =>
        Directory.Exists(Paths.Versions)
            ? Directory.GetDirectories(Paths.Versions)
                .Where(d => !File.Exists(Path.Combine(d, ".cryptrap-complete")) && !RobloxService.IsInstallRunning(Path.GetFileName(d)))
                .ToList()
            : new();

    private static bool AnyInstallRunning() =>
        Directory.Exists(Paths.Versions) && Directory.GetFiles(Paths.Versions, "*.lock")
            .Any(f => RobloxService.IsInstallRunning(Path.GetFileNameWithoutExtension(f)));

    private static void DeleteFiles(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
        {
            try { File.Delete(f); } catch { }
        }
    }

    private async Task RefreshCleanAsync()
    {
        CleanTotal.Text = "...";
        _clean = await Task.Run(() =>
        {
            var old = OldVersions();
            var broken = BrokenVersions();
            return new List<CleanItem>
            {
                new()
                {
                    Icon = "", Title = "Old Roblox versions",
                    Desc = old.Count == 1 ? "1 old version (latest and pinned stay)" : $"{old.Count} old versions (latest and pinned stay)",
                    Size = old.Sum(g => Format.DirSize(RobloxService.VersionDir(g))),
                    Clean = () => old.ForEach(g => { try { RobloxService.DeleteVersion(g); } catch (Exception e) { Log.Write(e.Message); } }),
                },
                new()
                {
                    Icon = "", Title = "Broken downloads",
                    Desc = $"{broken.Count} cancelled installs and leftover downloads",
                    Size = broken.Sum(Format.DirSize) + Format.DirSize(Paths.Downloads),
                    Clean = () =>
                    {
                        foreach (var d in broken) { try { Directory.Delete(d, true); } catch { } }
                        if (!AnyInstallRunning()) DeleteFiles(Paths.Downloads);
                    },
                },
                new()
                {
                    Icon = "", Title = "Roblox logs",
                    Desc = "Log files Roblox writes every time it starts",
                    Size = Format.DirSize(Paths.RobloxLogs),
                    Clean = () => DeleteFiles(Paths.RobloxLogs),
                },
                new()
                {
                    Icon = "", Title = "CrypTrap log",
                    Desc = "CrypTrap's own log file",
                    Size = File.Exists(Paths.LogFile) ? new FileInfo(Paths.LogFile).Length : 0,
                    Clean = () => { try { File.Delete(Paths.LogFile); } catch { } },
                },
            };
        });
        CleanList.ItemsSource = _clean;
        var total = _clean.Sum(i => i.Size);
        Anim.CountUp(CleanTotal, total / 1024.0 / 1024.0, mb => Format.Size((long)(mb * 1024 * 1024)));
    }

    private async void CleanOne_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CleanItem item }) return;
        await Task.Run(item.Clean);
        Log.Write($"Cleaned: {item.Title} ({item.SizeText})");
        ToastWindow.Show("Cleaned", $"{item.Title}: {item.SizeText} freed", "");
        await RefreshCleanAsync();
    }

    private async void CleanAll_Click(object sender, RoutedEventArgs e)
    {
        var total = Format.Size(_clean.Sum(i => i.Size));
        if (!Dialog.Confirm(Owner, "Clean everything", $"Free up {total}?", "Clean")) return;
        CleanAllBtn.IsEnabled = false;
        foreach (var item in _clean) await Task.Run(item.Clean);
        Log.Write($"Cleaned everything ({total})");
        ToastWindow.Show("Cleaned", $"{total} freed", "");
        CleanAllBtn.IsEnabled = true;
        await RefreshCleanAsync();
    }

    // Logs

    private void LoadLog()
    {
        var lines = Log.Lines;
        if (lines.Count == 0 && File.Exists(Paths.LogFile))
        {
            try { lines = File.ReadLines(Paths.LogFile).TakeLast(400).ToList(); } catch { }
        }
        LogBox.Text = lines.Count == 0 ? "Nothing logged yet." : string.Join(Environment.NewLine, lines) + Environment.NewLine;
        LogBox.ScrollToEnd();
        Log.Line += OnLogLine;
    }

    private void OnLogLine(string line) => Dispatcher.BeginInvoke(() =>
    {
        LogBox.AppendText(line + Environment.NewLine);
        LogBox.ScrollToEnd();
    });

    private void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(LogBox.Text);
            ToastWindow.Show("Copied", "Log copied to clipboard.", "");
        }
        catch { }
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Paths.LogFile)) Process.Start(new ProcessStartInfo(Paths.LogFile) { UseShellExecute = true });
    }

    private static void Open(string dir)
    {
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    private void Repo_Click(object sender, RoutedEventArgs e) => WinShell.OpenUrl("https://github.com/D3f4ultscript/CrypTrap");
    private void Data_Click(object sender, RoutedEventArgs e) => Open(Paths.Base);
    private void RobloxLogs_Click(object sender, RoutedEventArgs e) => Open(Paths.RobloxLogs);
    private void Screenshots_Click(object sender, RoutedEventArgs e) => Open(WinShell.Screenshots);
}
