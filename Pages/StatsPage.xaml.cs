using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using CrypTrap.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public partial class StatsPage : UserControl
{
    public StatsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Build();
    }

    private static TimeSpan PlayedOf(HistoryEntry h) => h.Left == null ? TimeSpan.Zero : h.Played;

    private void Build()
    {
        var all = History.Load();
        var total = all.Aggregate(TimeSpan.Zero, (t, h) => t + PlayedOf(h));
        var longest = all.Select(PlayedOf).DefaultIfEmpty(TimeSpan.Zero).Max();

        Anim.CountUp(TotalTime, total.TotalMinutes, m => Format.Duration(TimeSpan.FromMinutes(m)), 200);
        Anim.CountUp(Sessions, all.Count, v => ((int)v).ToString("N0"), 260);
        Anim.CountUp(Games, all.Select(h => h.PlaceId).Distinct().Count(), v => ((int)v).ToString("N0"), 320);
        Anim.CountUp(Longest, longest.TotalMinutes, m => Format.Duration(TimeSpan.FromMinutes(m)), 380);

        BuildTop(all);
        BuildWeek(all);
    }

    private Brush Res(string key) => (Brush)FindResource(key);

    private void BuildTop(List<HistoryEntry> all)
    {
        TopList.Children.Clear();
        var top = all.GroupBy(h => h.PlaceId)
            .Select(g => (Entry: g.First(), Time: g.Aggregate(TimeSpan.Zero, (t, h) => t + PlayedOf(h)), Count: g.Count()))
            .Where(x => x.Time > TimeSpan.Zero || x.Count > 0)
            .OrderByDescending(x => x.Time).ThenByDescending(x => x.Count)
            .Take(6).ToList();
        TopEmpty.Visibility = top.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var max = Math.Max(1, top.Select(x => x.Time.TotalMinutes).DefaultIfEmpty(1).Max());

        for (int i = 0; i < top.Count; i++)
        {
            var (e, time, count) = top[i];
            var row = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition());

            var icon = new Grid { Width = 40, Height = 40 };
            icon.Children.Add(new Rectangle { RadiusX = 10, RadiusY = 10, Fill = new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)) });
            if (!string.IsNullOrEmpty(e.IconUrl))
            {
                try
                {
                    icon.Children.Add(new Rectangle
                    {
                        RadiusX = 10,
                        RadiusY = 10,
                        Fill = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri(e.IconUrl))) { Stretch = Stretch.UniformToFill },
                    });
                }
                catch { }
            }
            row.Children.Add(icon);

            var right = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(right, 1);
            var head = new DockPanel();
            var timeText = new TextBlock { Text = time > TimeSpan.Zero ? Format.Duration(time) : $"{count}x", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Res("Muted") };
            DockPanel.SetDock(timeText, Dock.Right);
            head.Children.Add(timeText);
            head.Children.Add(new TextBlock { Text = $"{i + 1}.  {e.Name}", FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            right.Children.Add(head);

            var track = new Grid { Height = 6, Margin = new Thickness(0, 7, 0, 0) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)) });
            var bar = new Border { CornerRadius = new CornerRadius(3), Background = Res("AccentGradient"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            track.Children.Add(bar);
            right.Children.Add(track);
            row.Children.Add(right);
            TopList.Children.Add(row);

            var fraction = time.TotalMinutes / max;
            var delay = 250 + i * 90;
            track.Loaded += (_, _) => Anim.AnimateWidth(bar, Math.Max(6, track.ActualWidth * fraction), delay);
        }
    }

    private void BuildWeek(List<HistoryEntry> all)
    {
        Week.Children.Clear();
        Week.ColumnDefinitions.Clear();
        Week.RowDefinitions.Clear();
        Week.RowDefinitions.Add(new RowDefinition());
        Week.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var today = DateTime.Today;
        var days = Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).ToList();
        var minutes = days.Select(d => all.Where(h => h.Joined.Date == d).Sum(h => PlayedOf(h).TotalMinutes)).ToList();
        var max = Math.Max(1, minutes.Max());
        WeekTotal.Text = Format.Duration(TimeSpan.FromMinutes(minutes.Sum())) + " this week";

        for (int i = 0; i < 7; i++)
        {
            Week.ColumnDefinitions.Add(new ColumnDefinition());
            var column = new Grid { Margin = new Thickness(7, 0, 7, 0) };
            column.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255)) });
            var bar = new Border
            {
                CornerRadius = new CornerRadius(10),
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = 0,
                Background = new LinearGradientBrush(
                    (Color)FindResource("AccentColor2"), (Color)FindResource("AccentColor1"), 90),
                ToolTip = $"{days[i]:dddd}: {Format.Duration(TimeSpan.FromMinutes(minutes[i]))}",
            };
            column.Children.Add(bar);
            Grid.SetColumn(column, i);
            Week.Children.Add(column);

            var label = new TextBlock
            {
                Text = days[i] == today ? "Today" : days[i].ToString("ddd", CultureInfo.InvariantCulture),
                FontSize = 11.5,
                Foreground = days[i] == today ? Res("Text") : Res("Muted"),
                FontWeight = days[i] == today ? FontWeights.Bold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0),
            };
            Grid.SetColumn(label, i);
            Grid.SetRow(label, 1);
            Week.Children.Add(label);

            var mins = minutes[i];
            var fraction = mins / max;
            var delay = 300 + i * 70;
            column.Loaded += (_, _) => Anim.AnimateHeight(bar, mins <= 0 ? 4 : Math.Max(10, column.ActualHeight * fraction), delay);
        }
    }
}
