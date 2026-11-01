using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public partial class ModsPage : UserControl
{
    public ModsPage()
    {
        InitializeComponent();
        DataContext = Settings.Current;
        CursorSizeSlider.Value = Math.Clamp(Settings.Current.CursorSize, 8, 64);
        CursorSizeText.Text = $"Size: {(int)CursorSizeSlider.Value} px";
        _sizeTimer.Tick += (_, _) =>
        {
            _sizeTimer.Stop();
            Run(Mods.RenderCursors);
        };
        Refresh();
    }

    // Redraw only after the slider rests for a moment, not on every step.
    private readonly System.Windows.Threading.DispatcherTimer _sizeTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    private void CursorSize_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (CursorSizeText == null) return;
        var v = (int)e.NewValue;
        CursorSizeText.Text = $"Size: {v} px";
        if (v == Settings.Current.CursorSize) return;
        Settings.Current.CursorSize = v;
        Settings.Save();
        _sizeTimer.Stop();
        _sizeTimer.Start();
    }

    private Window? Owner => Window.GetWindow(this);

    private void Refresh()
    {
        var cn = Mods.HasMod(Mods.CursorNormal);
        var cf = Mods.HasMod(Mods.CursorClick);
        CursorState.Text = cn && cf ? "Your image is active" : cn ? "Your normal cursor is active" : cf ? "Your click cursor is active" : "Default Roblox cursor";
        SoundState.Text = Mods.HasMod(Mods.DeathSound) ? "Your sound is active" : "Default Roblox sound";
        FontState.Text = Settings.Current.CustomFont && Mods.HasMod(Mods.FontFile) ? "Your font is active in every game" : "Default Roblox fonts";
        var n = Mods.CountModFiles();
        ModCount.Text = n == 1 ? "1 file in your mods folder" : $"{n} files in your mods folder";
    }

    private string? Pick(string filter)
    {
        var dlg = new OpenFileDialog { Filter = filter };
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    private void Run(Action a, string? toast = null)
    {
        try
        {
            a();
            if (toast != null) ToastWindow.Show("Mods", toast, "");
        }
        catch (Exception ex) { Dialog.Info(Owner, "Error", ex.Message); }
        Refresh();
    }

    private static void Open(string path) => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });

    private void Cursor_Click(object sender, RoutedEventArgs e)
    {
        PickCursor(true, true, "Cursor set (normal and click). Active on next launch.");
    }

    private void CursorNormal_Click(object sender, RoutedEventArgs e) =>
        PickCursor(true, false, "Normal cursor set. Active on next launch.");

    private void CursorClick_Click(object sender, RoutedEventArgs e) =>
        PickCursor(false, true, "Click cursor set. Active on next launch.");

    private void PickCursor(bool normal, bool far, string toast)
    {
        var f = Pick("Cursor image|*.png;*.cur|PNG image|*.png|Cursor file|*.cur");
        if (f != null) Run(() => Mods.SetCursor(f, normal, far), toast);
    }

    private void CursorReset_Click(object sender, RoutedEventArgs e) => Run(() => Mods.SetCursor(null));

    private void Sound_Click(object sender, RoutedEventArgs e)
    {
        var f = Pick("Sound|*.ogg;*.mp3|OGG sound|*.ogg|MP3 sound|*.mp3");
        if (f != null) Run(() => Mods.SetDeathSound(f), "Death sound set. Active on next launch.");
    }

    private void SoundReset_Click(object sender, RoutedEventArgs e) => Run(() => Mods.SetDeathSound(null));

    private void Font_Click(object sender, RoutedEventArgs e)
    {
        var f = Pick("Font|*.ttf;*.otf");
        if (f == null) return;
        Run(() =>
        {
            Mods.SetModFile(Mods.FontFile, f);
            Settings.Current.CustomFont = true;
            Settings.Save();
        }, "Font set. Active on next launch.");
    }

    private void FontReset_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        Mods.SetModFile(Mods.FontFile, null);
        Settings.Current.CustomFont = false;
        Settings.Save();
    });

    private void OpenMods_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Paths.Mods);
        Open(Paths.Mods);
    }

    private void OpenRoblox_Click(object sender, RoutedEventArgs e)
    {
        var g = RobloxService.InstalledVersions().FirstOrDefault();
        Open(g != null ? RobloxService.VersionDir(g) : Paths.Versions);
    }

    private void ImportOther_Click(object sender, RoutedEventArgs e)
    {
        var dir = Mods.FindOtherLauncher();
        if (dir == null)
        {
            Dialog.Info(Owner, "Nothing found", "Bloxstrap, Fishstrap or Voidstrap is not installed on this PC.");
            return;
        }
        if (!Dialog.Confirm(Owner, "Import mods", "Copy mod files and FastFlags from " + dir + " into CrypTrap?", "Import")) return;
        Run(() =>
        {
            var (files, flags) = Mods.ImportFrom(dir);
            ToastWindow.Show("Imported", $"{files} mod files and {flags} FastFlags.", "");
        });
    }

    private void ClearMods_Click(object sender, RoutedEventArgs e)
    {
        if (!Dialog.Confirm(Owner, "Delete all mods", "Delete every file in your mods folder? Roblox goes back to original on the next launch.", "Delete", true)) return;
        Run(() =>
        {
            if (Directory.Exists(Paths.Mods)) Directory.Delete(Paths.Mods, true);
            Directory.CreateDirectory(Paths.Mods);
            Settings.Current.CustomFont = false;
            Settings.Save();
        }, "All mods removed.");
    }
}
