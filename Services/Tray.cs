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
            BackColor = System.Drawing.Color.FromArgb(18, 18, 28),
            ForeColor = System.Drawing.Color.FromArgb(235, 235, 245),
            Renderer = new WinForms.ToolStripProfessionalRenderer(new DarkColors()),
        };
        menu.Items.Add("Open CrypTrap", null, (_, _) => open());
        menu.Items.Add("Launch Roblox", null, (_, _) => launch());
        var favMenu = new WinForms.ToolStripMenuItem("Favorites");
        favMenu.DropDown.BackColor = menu.BackColor;
        favMenu.DropDown.ForeColor = menu.ForeColor;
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

    private class DarkColors : WinForms.ProfessionalColorTable
    {
        private static readonly System.Drawing.Color Bg = System.Drawing.Color.FromArgb(18, 18, 28);
        private static readonly System.Drawing.Color Hover = System.Drawing.Color.FromArgb(40, 36, 64);
        public override System.Drawing.Color ToolStripDropDownBackground => Bg;
        public override System.Drawing.Color MenuItemSelected => Hover;
        public override System.Drawing.Color MenuItemBorder => Hover;
        public override System.Drawing.Color MenuBorder => System.Drawing.Color.FromArgb(50, 50, 70);
        public override System.Drawing.Color SeparatorDark => System.Drawing.Color.FromArgb(50, 50, 70);
        public override System.Drawing.Color SeparatorLight => Bg;
        public override System.Drawing.Color ImageMarginGradientBegin => Bg;
        public override System.Drawing.Color ImageMarginGradientMiddle => Bg;
        public override System.Drawing.Color ImageMarginGradientEnd => Bg;
    }
}
