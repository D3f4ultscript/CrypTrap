using System.Windows;
using System.Windows.Media;

namespace CrypTrap;

// A theme is a whole palette. Only these colors are picked by hand, App.ApplyTheme mixes lines, hover states and quiet text from them.
// SideText is only needed when the sidebar is dark on a light theme (or the other way round).
public record ThemeDef(string Key, string Name, string Bg, string Side, string Panel, string Text, string Accent, string? SideText = null)
{
    public bool IsLight => Palette.Luminance(Palette.Hex(Bg)) > 0.4;
}

public static class Palette
{
    public static readonly ThemeDef[] Themes =
    {
        // Dark
        new("default", "Default", "#1D1D20", "#141416", "#26262A", "#EFEFF1", "#EC4899"),
        new("neon", "Neon", "#17142B", "#0F0D1E", "#211D3B", "#EDEBFA", "#2BD9F0"),
        new("sunset", "Sunset", "#2B1A22", "#1E1118", "#38232D", "#FBECE6", "#FF8A4C"),
        new("toxic", "Toxic", "#1A1E12", "#11140B", "#252B1A", "#EEF3E0", "#B4E03A"),
        new("blood", "Blood", "#1E1112", "#140A0B", "#2B191B", "#F6E9E9", "#E5484D"),
        new("ice", "Ice", "#1B2530", "#131B24", "#25323F", "#E8F1F8", "#86CDF5"),
        new("gold", "Gold", "#201C12", "#15120B", "#2D281B", "#F6F0DF", "#E3B02F"),
        new("matrix", "Matrix", "#060B07", "#000000", "#0E1810", "#C3F5CC", "#2FCB5B"),
        new("mint", "Mint", "#15231F", "#0D1815", "#1E312B", "#E5F5EF", "#74E3BB"),
        new("royal", "Royal", "#201A3A", "#161129", "#2C254D", "#F0ECFC", "#AE8FFB"),
        new("black", "Black", "#000000", "#000000", "#111111", "#F2F2F2", "#F2F2F2"),
        new("midnight", "Midnight", "#101A2E", "#0A1120", "#19263F", "#E6ECF8", "#6B9BFA"),
        new("ocean", "Ocean", "#0C262C", "#071A1F", "#14343B", "#E0F3F4", "#33CFC0"),
        new("forest", "Forest", "#1A251C", "#111A13", "#253428", "#ECF2E6", "#E2AE4A"),
        new("coffee", "Coffee", "#251D18", "#1A1410", "#332822", "#F5ECE3", "#D9A877"),
        new("cherry", "Cherry", "#2A1323", "#1D0B18", "#3A1C31", "#FBE8F2", "#FF6FA5"),
        new("dusk", "Dusk", "#2D2C40", "#222133", "#3A3951", "#EEEDF7", "#F4B8A4"),
        new("concrete", "Concrete", "#34373C", "#282A2E", "#404449", "#F1F2F3", "#FF9F43"),
        new("blueprint", "Blueprint", "#143A66", "#0E2C50", "#1C4879", "#EAF3FC", "#FFD75A"),
        new("arcade", "Arcade", "#281350", "#1A0A38", "#371D69", "#F5EEFF", "#FFE14D"),
        // Light
        new("light", "Light", "#F3F3F5", "#E4E4E8", "#FFFFFF", "#1B1B1F", "#C41E6E"),
        new("classic", "Classic", "#E6E8EB", "#1A5794", "#FFFFFF", "#1E2329", "#1C5C9C", "#FFFFFF"),
        new("glacier", "Glacier", "#E6EEF4", "#1D3A50", "#F8FBFD", "#14242F", "#0B6AA8", "#EAF3F9"),
        new("meadow", "Meadow", "#E9F0E4", "#2A5539", "#FAFCF8", "#18261C", "#2C7445", "#EFF6EC"),
        new("sakura", "Sakura", "#FAEBF0", "#F1D3DD", "#FFFAFC", "#3A1B27", "#B8265A"),
        new("sand", "Sand", "#E9DFCB", "#D9CBB0", "#F7F1E4", "#2C2519", "#0C6A62"),
    };

    public static ThemeDef Find(string key) => Themes.FirstOrDefault(t => t.Key == key) ?? Themes[0];

    public static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    // amount 0 = a, 1 = b
    public static Color Mix(Color a, Color b, double amount)
    {
        byte Part(byte x, byte y) => (byte)Math.Round(x + (y - x) * amount);
        return Color.FromRgb(Part(a.R, b.R), Part(a.G, b.G), Part(a.B, b.B));
    }

    public static double Luminance(Color c)
    {
        static double Part(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }

    public static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static Dictionary<string, Color> Build(ThemeDef t)
    {
        Color bg = Hex(t.Bg), side = Hex(t.Side), panel = Hex(t.Panel), text = Hex(t.Text), accent = Hex(t.Accent);
        var sideText = t.SideText == null ? text : Hex(t.SideText);
        var ink = Mix(accent, Colors.Black, 0.88);
        var raised = Mix(panel, text, 0.07);
        // Red gets lighter (or darker) until it can be read on buttons, also on the mid-tone themes.
        var danger = Hex(t.IsLight ? "#B3202E" : "#FF8088");
        for (var i = 0; i < 12 && Math.Min(Contrast(danger, raised), Contrast(danger, Mix(panel, danger, 0.14))) < 4.6; i++)
            danger = Mix(danger, t.IsLight ? Colors.Black : Colors.White, 0.1);
        return new()
        {
            ["Bg"] = bg,
            ["Side"] = side,
            ["SideText"] = sideText,
            ["SideMuted"] = Mix(side, sideText, 0.74),
            ["SideHover"] = Mix(side, sideText, 0.09),
            ["SideLine"] = Mix(side, sideText, 0.16),
            ["Panel"] = panel,
            ["Raised"] = raised,
            ["RaisedHover"] = Mix(panel, text, 0.14),
            ["Input"] = Mix(bg, panel, 0.15),
            ["Line"] = Mix(panel, text, 0.1),
            ["Edge"] = Mix(panel, text, 0.2),
            ["Text"] = text,
            ["Muted"] = Mix(panel, text, 0.75),
            ["Faint"] = Mix(panel, text, 0.6),
            ["Accent"] = accent,
            ["AccentHover"] = Mix(accent, t.IsLight ? Colors.Black : Colors.White, 0.14),
            ["AccentQuiet"] = Mix(panel, accent, 0.5),
            ["AccentSoft"] = Mix(panel, accent, 0.16),
            ["OnAccent"] = Contrast(accent, Colors.White) >= 4.5 ? Colors.White : ink,
            ["Success"] = Hex(t.IsLight ? "#1B6E43" : "#5CCB95"),
            ["Warn"] = Hex(t.IsLight ? "#855800" : "#F2BE4A"),
            ["DangerBrush"] = danger,
            ["DangerSoft"] = Mix(panel, danger, 0.14),
        };
    }
}
