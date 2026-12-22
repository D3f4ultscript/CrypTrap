using WinForms = System.Windows.Forms;

namespace CrypTrap.Services;

public static class Tray
{
    private static WinForms.NotifyIcon? _icon;

    public static void Create(Action open, Action launch, Action kill, Action exit,
        Func<List<(string Name, Action Play)>> favorites, Func<(string Name, Action Rejoin)?> last)
    {
        if (_icon != null) return;
        var menu = new WinForms.ContextMenuStrip
        {
            ShowImageMargin = false,
        };
        menu.Items.Add("Open CrypTrap", null, (_, _) => open());
        menu.Items.Add("Launch Roblox", null, (_, _) => launch());
        var favMenu = new WinForms.ToolStripMenuItem("Favorites");
        menu.Items.Add(favMenu);
        var lastItem = new WinForms.ToolStripMenuItem("Rejoin last server");
        menu.Items.Add(lastItem);
        menu.Items.Add("Close Roblox", null, (_, _) => kill());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());

        Action? rejoin = null;
        lastItem.Click += (_, _) => rejoin?.Invoke();
        menu.Opening += (_, _) =>
        {
            favMenu.DropDownItems.Clear();
            foreach (var (name, play) in favorites())
                favMenu.DropDownItems.Add((name.Length > 40 ? name[..40] + "..." : name).Replace("&", "&&"), null, (_, _) => play());
            favMenu.Enabled = favMenu.DropDownItems.Count > 0;
            var l = last();
            rejoin = l?.Rejoin;
            lastItem.Enabled = l != null;
            ApplyTheme(menu, favMenu);
            lastItem.Text = l == null ? "Rejoin last server" : "Rejoin " + (l.Value.Name.Length > 30 ? l.Value.Name[..30] + "..." : l.Value.Name).Replace("&", "&&");
        };

        System.Drawing.Icon? ico = null;
        try { ico = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
        _icon = new WinForms.NotifyIcon
        {
            Icon = ico ?? System.Drawing.SystemIcons.Application,
            Text = "CrypTrap",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _icon.DoubleClick += (_, _) => open();
    }

    public static void SetText(string text)
    {
        if (_icon != null) _icon.Text = text.Length > 60 ? text[..60] : text;
    }

    public static void Dispose()
    {
        if (_icon == null) return;
        _icon.Visible = false;
        _icon.Dispose();
        _icon = null;
    }

    // The menu is colored each time it opens, so it always matches the current theme.
    private static void ApplyTheme(WinForms.ContextMenuStrip menu, WinForms.ToolStripMenuItem favorites)
    {
        var colors = Palette.Build(Palette.Find(Settings.Current.Theme));
        System.Drawing.Color Get(string key) => System.Drawing.Color.FromArgb(colors[key].R, colors[key].G, colors[key].B);
        var renderer = new WinForms.ToolStripProfessionalRenderer(new MenuColors(Get("Panel"), Get("RaisedHover"), Get("Edge"))) { RoundedEdges = false };
        foreach (var strip in new WinForms.ToolStripDropDown[] { menu, favorites.DropDown })
        {
            strip.Renderer = renderer;
            strip.BackColor = Get("Panel");
            strip.ForeColor = Get("Text");
            foreach (WinForms.ToolStripItem item in strip.Items) item.ForeColor = Get("Text");
        }
    }

    private class MenuColors(System.Drawing.Color back, System.Drawing.Color hover, System.Drawing.Color line) : WinForms.ProfessionalColorTable
    {
        public override System.Drawing.Color ToolStripDropDownBackground => back;
        public override System.Drawing.Color MenuItemSelected => hover;
        public override System.Drawing.Color MenuItemBorder => hover;
        public override System.Drawing.Color MenuBorder => line;
        public override System.Drawing.Color SeparatorDark => line;
        public override System.Drawing.Color SeparatorLight => back;
        public override System.Drawing.Color ImageMarginGradientBegin => back;
        public override System.Drawing.Color ImageMarginGradientMiddle => back;
        public override System.Drawing.Color ImageMarginGradientEnd => back;
    }
}
