using System.IO;
using System.Text.RegularExpressions;

namespace CrypTrap.Services;

// Roblox keeps its own in-game settings in a small XML file. CrypTrap sets the window mode there before each start.
public static class GameSettings
{
    private static readonly string File13 = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "GlobalBasicSettings_13.xml");

    private static readonly Regex FullscreenRx = new(@"(<bool name=""Fullscreen"">)(true|false)(</bool>)", RegexOptions.IgnoreCase);

    public static void ApplyWindowMode()
    {
        var mode = Settings.Current.WindowMode;
        if (mode != "fullscreen" && mode != "windowed") return;
        if (!File.Exists(File13)) return;
        var text = File.ReadAllText(File13);
        var want = mode == "fullscreen" ? "true" : "false";
        if (!FullscreenRx.IsMatch(text)) return;
        var changed = FullscreenRx.Replace(text, "$1" + want + "$3", 1);
        if (changed == text) return;
        File.WriteAllText(File13, changed);
        Log.Write("Window mode set to " + mode);
    }
}
