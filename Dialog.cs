using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace CrypTrap;

public static class Dialog
{
    private static object R(string key) => Application.Current.Resources[key];

    private static Window Shell(Window? owner, string title, string text, FrameworkElement? extra, out StackPanel buttons, double width = 460)
    {
        var win = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Foreground = (Brush)R("Text"),
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.Height,
            Width = width,
            ShowInTaskbar = owner == null,
            Title = title,
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        if (owner != null && owner.IsVisible) win.Owner = owner;

        var stack = new StackPanel { Margin = new Thickness(26, 24, 26, 22) };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.Bold });
        if (!string.IsNullOrEmpty(text))
            stack.Children.Add(new TextBlock
            {
                Text = text,
                Margin = new Thickness(0, 8, 0, 0),
                Style = (Style)R("Sub"),
                FontSize = 13,
            });
        if (extra != null)
        {
            extra.Margin = new Thickness(0, 16, 0, 0);
            stack.Children.Add(extra);
        }
        buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        stack.Children.Add(buttons);

        var root = new Grid { Margin = new Thickness(16) };
        root.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(20),
            Background = (Brush)R("AccentGradientDiag"),
            Opacity = 0.3,
            Margin = new Thickness(12),
            Effect = new BlurEffect { Radius = 26 },
        });
        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF4, 0x0B, 0x0B, 0x13)),
            BorderBrush = (Brush)R("GlassEdge"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Child = stack,
        };
        root.Children.Add(card);
        root.Children.Add(new Border
        {
            Height = 2,
            Margin = new Thickness(40, 0, 40, 0),
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(1),
            Background = (Brush)R("AccentGradient"),
        });
        root.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) win.DragMove(); };
        win.Content = root;
        win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); };

        var scale = new ScaleTransform(0.94, 0.94);
        root.RenderTransformOrigin = new Point(0.5, 0.5);
        root.RenderTransform = scale;
        win.Loaded += (_, _) =>
        {
            var d = TimeSpan.FromMilliseconds(220);
            var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 };
            root.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, d));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, d) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, d) { EasingFunction = ease });
        };
        return win;
    }

    private static Button Btn(string text, string style, Action click)
    {
        var b = new Button { Content = text, Style = (Style)R(style), Margin = new Thickness(10, 0, 0, 0) };
        b.Click += (_, _) => click();
        return b;
    }

    public static void Info(Window? owner, string title, string text)
    {
        var win = Shell(owner, title, text, null, out var buttons);
        buttons.Children.Add(Btn("OK", "Neon", win.Close));
        win.ShowDialog();
    }

    public static bool Confirm(Window? owner, string title, string text, string yes = "Yes", bool danger = false)
    {
        var result = false;
        var win = Shell(owner, title, text, null, out var buttons);
        buttons.Children.Add(Btn("Cancel", "GlassBtn", win.Close));
        buttons.Children.Add(Btn(yes, danger ? "Danger" : "Neon", () => { result = true; win.Close(); }));
        win.ShowDialog();
        return result;
    }

    // A dialog around any content. Returns true when the user pressed the main button.
    public static bool Form(Window? owner, string title, string text, FrameworkElement body, string yes = "Save", double width = 460)
    {
        var result = false;
        var win = Shell(owner, title, text, body, out var buttons, width);
        buttons.Children.Add(Btn("Cancel", "GlassBtn", win.Close));
        buttons.Children.Add(Btn(yes, "Neon", () => { result = true; win.Close(); }));
        win.ShowDialog();
        return result;
    }

    // One switch per item, optionally with an avatar and a second line. Returns the new state of every item, or null when cancelled.
    public static bool[]? Checklist(Window? owner, string title, string text, IList<string> labels, IList<bool> initial, string yes = "Save",
        IList<string>? subs = null, IList<string>? avatars = null)
    {
        var boxes = new List<CheckBox>();
        var list = new StackPanel();
        for (int i = 0; i < labels.Count; i++)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var box = new CheckBox { Style = (Style)R("Switch"), IsChecked = initial[i], VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(box, Dock.Right);
            boxes.Add(box);
            row.Children.Add(box);
            if (avatars != null)
            {
                var pic = new Grid { Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0) };
                pic.Children.Add(new System.Windows.Shapes.Ellipse { Fill = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)) });
                var brush = new ImageBrush { Stretch = Stretch.UniformToFill };
                if (!string.IsNullOrEmpty(avatars[i]))
                    try { brush.ImageSource = new System.Windows.Media.Imaging.BitmapImage(new Uri(avatars[i])); } catch { }
                pic.Children.Add(new System.Windows.Shapes.Ellipse { Fill = brush });
                DockPanel.SetDock(pic, Dock.Left);
                row.Children.Add(pic);
            }
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(new TextBlock { Text = labels[i], FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (subs != null && !string.IsNullOrEmpty(subs[i]))
                names.Children.Add(new TextBlock { Text = subs[i], FontSize = 11.5, Foreground = (Brush)R("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(names);
            list.Children.Add(row);
        }
        var body = new ScrollViewer { MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list };
        return Form(owner, title, text, body, yes, subs != null ? 520 : 460) ? boxes.Select(b => b.IsChecked == true).ToArray() : null;
    }

    // Account and group picker: "No account" on top, then two searchable lists side by side.
    public static (bool Ok, Services.Account? Account, Services.AccountGroup? Group) PickTarget(Window? owner, string title, string text, long currentAccount, string currentGroup)
    {
        var accounts = Services.Accounts.All();
        var groups = Services.Accounts.Groups();
        var ok = false;
        Services.Account? pickedAccount = null;
        Services.AccountGroup? pickedGroup = null;
        Window? win = null;
        var noneSelected = currentAccount == 0 && string.IsNullOrEmpty(currentGroup);

        var none = new Button
        {
            Content = new TextBlock { Text = "No account (plain Roblox)" },
            Style = (Style)R(noneSelected ? "Neon" : "GlassBtn"),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 16),
        };
        none.Click += (_, _) => { ok = true; win!.Close(); };

        FrameworkElement Column(string header, string hint, int count, IList<(string Title, string Sub, string Avatar, bool Selected, Action Pick)> items)
        {
            var panel = new StackPanel();
            var list = new StackPanel();
            var search = new TextBox { Tag = hint, Margin = new Thickness(0, 6, 0, 10) };
            void Fill()
            {
                list.Children.Clear();
                var q = search.Text.Trim();
                var shown = items.Where(i => q.Length == 0 || i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Sub.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
                if (shown.Count == 0)
                    list.Children.Add(new TextBlock { Text = items.Count == 0 ? "Nothing here yet." : "No match.", Style = (Style)R("Sub"), Margin = new Thickness(2, 4, 0, 0) });
                foreach (var item in shown)
                {
                    var row = new DockPanel();
                    if (item.Avatar != "")
                    {
                        var pic = new Grid { Width = 30, Height = 30, Margin = new Thickness(0, 0, 10, 0) };
                        pic.Children.Add(new System.Windows.Shapes.Ellipse { Fill = new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)) });
                        var brush = new ImageBrush { Stretch = Stretch.UniformToFill };
                        try { brush.ImageSource = new System.Windows.Media.Imaging.BitmapImage(new Uri(item.Avatar)); } catch { }
                        pic.Children.Add(new System.Windows.Shapes.Ellipse { Fill = brush });
                        DockPanel.SetDock(pic, Dock.Left);
                        row.Children.Add(pic);
                    }
                    var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    names.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                    if (item.Sub != "") names.Children.Add(new TextBlock { Text = item.Sub, FontSize = 11, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis });
                    row.Children.Add(names);
                    var b = new Button
                    {
                        Content = row,
                        Style = (Style)R(item.Selected ? "Neon" : "GlassBtn"),
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Padding = new Thickness(12, 8, 12, 8),
                        Margin = new Thickness(0, 0, 6, 8),
                    };
                    var pick = item.Pick;
                    b.Click += (_, _) => { pick(); ok = true; win!.Close(); };
                    list.Children.Add(b);
                }
            }
            search.TextChanged += (_, _) => Fill();
            Fill();
            panel.Children.Add(new TextBlock { Text = $"{header} ({count})", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = (Brush)R("Faint") });
            panel.Children.Add(search);
            panel.Children.Add(new ScrollViewer { Height = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
            return panel;
        }

        var accountItems = accounts.Select(a => (
            Title: a.Title,
            Sub: string.Join("  ·  ", new[] { a.DisplayName != a.Title ? a.DisplayName : "", "@" + a.Name, a.Expired ? "login expired" : "" }.Where(x => x != "")),
            Avatar: a.AvatarUrl ?? "",
            Selected: currentAccount == a.UserId && string.IsNullOrEmpty(currentGroup),
            Pick: (Action)(() => pickedAccount = a))).ToList();
        var groupItems = groups.Select(g => (
            Title: g.Name,
            Sub: $"{Services.Accounts.MembersOf(g).Count} accounts  ·  {g.ModeText}",
            Avatar: "",
            Selected: currentGroup == g.Id,
            Pick: (Action)(() => pickedGroup = g))).ToList();

        var left = Column("ACCOUNTS", "Search accounts", accounts.Count, accountItems);
        var right = Column("GROUPS", "Search groups", groups.Count, groupItems);
        left.Margin = new Thickness(0, 0, 8, 0);
        right.Margin = new Thickness(8, 0, 0, 0);
        var cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition());
        cols.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 1);
        cols.Children.Add(left);
        cols.Children.Add(right);

        var body = new StackPanel();
        body.Children.Add(none);
        body.Children.Add(cols);
        win = Shell(owner, title, text, body, out var buttons, 780);
        buttons.Children.Add(Btn("Cancel", "GlassBtn", win.Close));
        win.ShowDialog();
        return (ok, pickedAccount, pickedGroup);
    }

    // A list of choices, one click picks. Returns the index or null when cancelled.
    public static int? Pick(Window? owner, string title, string text, IList<string> labels, int selected)
    {
        int? result = null;
        Window? win = null;
        var list = new StackPanel();
        for (int i = 0; i < labels.Count; i++)
        {
            var index = i;
            var b = new Button
            {
                Content = new TextBlock { Text = labels[i], TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left },
                Style = (Style)R(i == selected ? "Neon" : "GlassBtn"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 8),
            };
            b.Click += (_, _) => { result = index; win!.Close(); };
            list.Children.Add(b);
        }
        var body = new ScrollViewer { MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list };
        win = Shell(owner, title, text, body, out var buttons);
        buttons.Children.Add(Btn("Cancel", "GlassBtn", win.Close));
        win.ShowDialog();
        return result;
    }

    public static string? Prompt(Window? owner, string title, string text, string initial = "", bool multiline = false, string hint = "")
    {
        string? result = null;
        var box = new TextBox
        {
            Text = initial,
            Tag = hint,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Height = multiline ? 260 : double.NaN,
            VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = multiline ? new FontFamily("Cascadia Mono, Consolas") : (FontFamily)R("UiFont"),
        };
        var win = Shell(owner, title, text, box, out var buttons, multiline ? 600 : 460);
        buttons.Children.Add(Btn("Cancel", "GlassBtn", win.Close));
        buttons.Children.Add(Btn("OK", "Neon", () => { result = box.Text; win.Close(); }));
        if (!multiline) box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { result = box.Text; win.Close(); } };
        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        win.ShowDialog();
        return result;
    }
}

public class ToastWindow : Window
{
    private static readonly List<ToastWindow> Open = new();

    public static void Show(string title, string text, string icon = "")
    {
        if (!Services.Settings.Current.ShowToasts) return;
        new ToastWindow(title, text, icon).Show();
    }

    private readonly TranslateTransform _slide = new(60, 0);
    private bool _closing;

    private ToastWindow(string title, string text, string icon)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        var res = Application.Current.Resources;
        Foreground = (Brush)res["Text"];

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var iconBox = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(12),
            Background = (Brush)res["AccentGradientDiag"],
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = icon,
                FontFamily = (FontFamily)res["Icons"],
                FontSize = 16,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        grid.Children.Add(iconBox);
        var stack = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(stack, 1);
        stack.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = (Brush)res["Muted"] });
        stack.Children.Add(new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        grid.Children.Add(stack);

        var root = new Grid { Margin = new Thickness(12), RenderTransform = _slide };
        root.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(16),
            Background = (Brush)res["AccentGradientDiag"],
            Opacity = 0.35,
            Margin = new Thickness(8),
            Effect = new BlurEffect { Radius = 20 },
        });
        root.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0C, 0x0C, 0x15)),
            BorderBrush = (Brush)res["GlassEdge"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(14, 12, 16, 12),
            Child = grid,
        });
        Content = root;
        MouseLeftButtonUp += (_, _) => FadeOut();

        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            var offset = Open.Sum(o => o.ActualHeight);
            Open.Add(this);
            Left = area.Right - ActualWidth - 4;
            Top = area.Bottom - ActualHeight - 4 - offset;
            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
            _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(60, 0, TimeSpan.FromMilliseconds(450)) { EasingFunction = ease });
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.5) };
            timer.Tick += (_, _) => { timer.Stop(); FadeOut(); };
            timer.Start();
        };
        Closed += (_, _) => Open.Remove(this);
    }

    private void FadeOut()
    {
        if (_closing) return;
        _closing = true;
        var a = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(260));
        a.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, a);
        _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 60, TimeSpan.FromMilliseconds(260)));
    }
}
