using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public class FlagRow
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

public partial class TweaksPage : UserControl
{
    private readonly ObservableCollection<FlagRow> _rows = new();
    private bool _loading = true;

    public TweaksPage()
    {
        InitializeComponent();
        ProfileList.ItemsSource = FastFlags.Profiles;
        LoadFromSettings();
        FlagList.ItemsSource = _rows;
    }

    private Window? Owner => Window.GetWindow(this);

    private void Window_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || WindowBox.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        Settings.Current.WindowMode = tag;
        Settings.Save();
    }

    private void LoadFromSettings()
    {
        _loading = true;
        var s = Settings.Current;
        DataContext = null;
        DataContext = s;
        FpsSlider.Value = Math.Clamp(s.FpsCap, 30, 1000);
        SelectByTag(ApiBox, s.GraphicsApi);
        SelectByTag(WindowBox, s.WindowMode);
        SelectByTag(MsaaBox, s.Msaa.ToString());
        SelectByTag(TexBox, s.TextureQuality.ToString());
        QualitySlider.Value = Math.Clamp(s.QualityLevel, 0, 21);
        PrioNormal.IsChecked = s.Priority == "normal";
        PrioAbove.IsChecked = s.Priority == "above";
        PrioHigh.IsChecked = s.Priority == "high";
        _rows.Clear();
        foreach (var kv in s.CustomFlags) _rows.Add(new FlagRow { Name = kv.Key, Value = kv.Value });
        _loading = false;
        UpdateFpsUi();
        UpdateQualityLabel();
        UpdateEmpty();
    }

    private static void SelectByTag(ComboBox box, string tag) =>
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag) ?? box.Items[0];

    private void UpdateFpsUi()
    {
        var v = (int)FpsSlider.Value;
        FpsLabel.Text = v >= 1000 ? "Unlimited" : $"{v} FPS";
        var on = Settings.Current.FpsUnlock;
        FpsArea.IsEnabled = FpsPresets.IsEnabled = on;
        FpsArea.Opacity = FpsPresets.Opacity = on ? 1 : 0.4;
    }

    private void UpdateQualityLabel()
    {
        var v = (int)QualitySlider.Value;
        QualityLabel.Text = v == 0 ? "Off" : $"Level {v}";
    }

    private void UpdateEmpty() => FlagsEmpty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void Profile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: FlagProfile p }) return;
        p.Apply(Settings.Current);
        Settings.Save();
        LoadFromSettings();
        ToastWindow.Show("Profile applied", $"{p.Name} is active. It's used on your next launch.", p.Icon);
    }

    private void FpsSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.Current.FpsUnlock = FpsSwitch.IsChecked == true;
        UpdateFpsUi();
    }

    private void FpsSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        Settings.Current.FpsCap = (int)FpsSlider.Value;
        UpdateFpsUi();
    }

    private void FpsPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string t } && int.TryParse(t, out var v)) FpsSlider.Value = v;
    }

    private void Quality_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        Settings.Current.QualityLevel = (int)QualitySlider.Value;
        UpdateQualityLabel();
    }

    private void Prio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag }) return;
        Settings.Current.Priority = tag;
        if (tag == "high") ToastWindow.Show("CPU boost", "High priority can make other apps slower while you play.", "");
    }

    private void Combo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || sender is not ComboBox { SelectedItem: ComboBoxItem { Tag: string tag } } box) return;
        var s = Settings.Current;
        if (box == ApiBox) s.GraphicsApi = tag;
        else if (box == MsaaBox) s.Msaa = int.Parse(tag);
        else if (box == TexBox) s.TextureQuality = int.Parse(tag);
    }

    private void Commit()
    {
        var dict = new Dictionary<string, string>();
        foreach (var r in _rows)
        {
            var name = r.Name.Trim();
            if (name.Length > 0) dict[name] = r.Value.Trim();
        }
        Settings.Current.CustomFlags = dict;
        UpdateEmpty();
    }

    private void Flag_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_loading) Commit();
    }

    private void AddFlag_Click(object sender, RoutedEventArgs e)
    {
        _rows.Add(new FlagRow());
        UpdateEmpty();
    }

    private void RemoveFlag_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FlagRow row })
        {
            _rows.Remove(row);
            Commit();
        }
    }

    private void MergeFlags(Dictionary<string, string> parsed)
    {
        foreach (var kv in parsed)
        {
            var existing = _rows.FirstOrDefault(r => r.Name == kv.Key);
            if (existing != null) _rows.Remove(existing);
            _rows.Add(new FlagRow { Name = kv.Key, Value = kv.Value });
        }
        Commit();
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var text = Dialog.Prompt(Owner, "Import FastFlags", "Paste JSON here, e.g. { \"DFIntTaskSchedulerTargetFps\": 240 }", "", true);
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            var parsed = FastFlags.ParseJson(text);
            MergeFlags(parsed);
            ToastWindow.Show("Imported", $"{parsed.Count} FastFlags added.", "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Invalid JSON", ex.Message); }
    }

    private void ImportOther_Click(object sender, RoutedEventArgs e)
    {
        var dir = Mods.FindOtherLauncher();
        if (dir == null)
        {
            Dialog.Info(Owner, "Nothing found", "Bloxstrap, Fishstrap or Voidstrap is not installed on this PC.");
            return;
        }
        if (!Dialog.Confirm(Owner, "Import from " + System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(dir)),
                "Copy its FastFlags and mod files into CrypTrap? Existing flags with the same name are replaced.", "Import")) return;
        try
        {
            var (files, flags) = Mods.ImportFrom(dir);
            LoadFromSettings();
            ToastWindow.Show("Imported", $"{flags} FastFlags and {files} mod files.", "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Import failed", ex.Message); }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        Commit();
        try
        {
            Clipboard.SetText(FastFlags.ToJson(FastFlags.BuildAll(Settings.Current)));
            ToastWindow.Show("Copied", "All active FastFlags are in your clipboard as JSON.", "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
    }

    private void ClearFlags_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0) return;
        if (!Dialog.Confirm(Owner, "Clear custom flags", "Remove all custom FastFlags? Profiles and the settings above stay.", "Clear", true)) return;
        _rows.Clear();
        Commit();
    }
}
