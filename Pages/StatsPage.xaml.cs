using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CrypTrap.Controls;
using CrypTrap.Services;

namespace CrypTrap.Pages;

public record GameRow(long PlaceId, string Name, string IconUrl, string Time, string Share, string Sessions, string Average, string Last,
    GridLength Filled, GridLength Rest);

public record RecordRow(string Title, string Value, string Detail);

public record PlaceRow(string Name, string Value);

public record SessionRow(string Name, string IconUrl, string When, string Location, string Time);

public partial class StatsPage : UserControl
{
    private const int Weeks = 26;
    private static int _range = 30;

    private PlayData _data = new();

    public StatsPage()
    {
        InitializeComponent();
        (_range == 7 ? Range7 : _range == 0 ? RangeAll : Range30).IsChecked = true;
        Loaded += (_, _) =>
        {
            History.Changed += OnChanged;
            Build(true);
        };
        Unloaded += (_, _) => History.Changed -= OnChanged;
    }

    private void OnChanged() => Dispatcher.BeginInvoke(() => Build(false));

    private void Range_Checked(object sender, RoutedEventArgs e)
    {
        _range = int.Parse((string)((RadioButton)sender).Tag);
        if (IsLoaded) Build(true);
    }

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: long id }) App.Shell?.LaunchGame(RobloxService.DeeplinkFor(await MainPlaceAsync(id)));
    }

    private async void Servers_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: long id }) App.Shell?.OpenServers(await MainPlaceAsync(id));
    }

    // A row stands for a whole game, so its buttons go to the game's start place.
    private static async Task<long> MainPlaceAsync(long placeId)
    {
        var game = await GameInfo.GetAsync(placeId);
        return game.RootPlaceId != 0 ? game.RootPlaceId : placeId;
    }

    private static string Time(double minutes) => minutes < 1 ? "0m" : Format.Duration(TimeSpan.FromMinutes(minutes));

    private string Day(DateTime day, StatsReport r) =>
        day.Date == r.Today ? "Today" : day.Date == r.Today.AddDays(-1) ? "Yesterday" : StatsReport.Date(day, day.Year == r.Today.Year ? "d MMM" : "d MMM yyyy");

    private void Build(bool animate)
    {
        _data = PlayStats.Load();
        var running = Launcher.Sessions.Where(s => s.JobId != null).Select(s => s.JobId!).ToHashSet();
        var report = StatsReport.Build(_data, _range, DateTime.Now, x => running.Contains(x.JobId));

        Paused.Visibility = Settings.Current.SaveHistory ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = report.HasData ? Visibility.Collapsed : Visibility.Visible;
        Body.Visibility = report.HasData ? Visibility.Visible : Visibility.Collapsed;
        if (!report.HasData) return;

        BuildSummary(report, animate);
        BuildChart(report, animate);
        BuildHabits(report, animate);
        BuildCalendar(report);
        BuildTop(report);
        BuildRecords(report);
        BuildRecent(report);
    }

    private void BuildSummary(StatsReport r, bool animate)
    {
        RangeTitle.Text = _range == 0 ? "Playtime, all time" : $"Playtime, last {_range} days";
        if (animate) Anim.CountUp(BigTime, r.Minutes, Time);
        else
        {
            BigTime.BeginAnimation(Anim.NumberProperty, null);
            BigTime.Text = Time(r.Minutes);
        }

        var since = StatsReport.Date(r.First, "d MMM yyyy");
        AllTime.Text = _range == 0 ? $"Since {since}" : $"{Time(r.AllMinutes)} all time, since {since}";
        Trend.Visibility = _range == 0 ? Visibility.Collapsed : Visibility.Visible;
        // A comparison is only fair when the records reach back over the whole period before.
        var complete = r.First <= r.Start.AddDays(-_range);
        if (!complete || r.PreviousMinutes < 1)
        {
            Trend.Text = complete ? $"Nothing played in the {_range} days before" : "Not enough history yet to compare";
            Trend.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        }
        else
        {
            var change = (r.Minutes - r.PreviousMinutes) / r.PreviousMinutes * 100;
            Trend.Text = Math.Abs(change) < 1
                ? $"About the same as the {_range} days before"
                : $"{(change > 0 ? "Up" : "Down")} {Math.Abs(change):N0}% on the {_range} days before";
            Trend.SetResourceReference(TextBlock.ForegroundProperty, change >= 1 ? "Success" : "Muted");
        }

        Sessions.Text = r.SessionCount.ToString("N0");
        Average.Text = Time(r.AverageSession);
        Longest.Text = Time(r.LongestInRange);
        Games.Text = r.GameCount.ToString("N0");
        TodayTime.Text = Time(r.TodayMinutes);
        Streak.Text = r.CurrentStreak == 1 ? "1 day" : $"{r.CurrentStreak} days";
        StreakSub.Text = $"Current streak, best {r.BestStreak}";
    }

    // One bar that grows from the bottom of its column, with the whole column as hover area.
    private static Grid Bar(double height, string tooltip, Brush? fill, double gap, double width, bool animate, int delay)
    {
        var column = new Grid { Background = Brushes.Transparent, ToolTip = tooltip };
        ToolTipService.SetInitialShowDelay(column, 100);
        var bar = new Border
        {
            CornerRadius = new CornerRadius(Math.Min(4, width / 2)),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(gap, 0, gap, 0),
        };
        if (fill != null) bar.Background = fill;
        else bar.SetResourceReference(Border.BackgroundProperty, "Accent1");
        column.Children.Add(bar);
        if (animate) Anim.AnimateHeight(bar, height, delay);
        else bar.Height = height;
        return column;
    }

    private static readonly Brush GridLine = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255));
    private static readonly Brush BaseLine = new SolidColorBrush(Color.FromArgb(0x48, 255, 255, 255));

    // Minute steps that give round numbers on the left side of a chart.
    private static readonly double[] Steps = { 1, 2, 5, 10, 15, 30, 60, 120, 180, 240, 360, 480, 720, 1440, 2880, 4320, 7200, 14400 };

    private static string Mark(double minutes) =>
        minutes == 0 ? "0" : minutes < 60 ? $"{minutes:0}m" : minutes % 60 == 0 ? $"{minutes / 60:0}h" : Time(minutes);

    // Draws the horizontal lines with their numbers and returns the value of the top line.
    private double Scale(Grid labels, Grid lines, double max, double height, int most)
    {
        labels.Children.Clear();
        lines.Children.Clear();
        var step = Steps.FirstOrDefault(s => max / s <= most);
        if (step == 0) step = Math.Ceiling(max / most / 1440) * 1440;
        var count = Math.Max(1, (int)Math.Ceiling(max / step));
        for (var i = 0; i <= count; i++)
        {
            var y = height * i / count;
            lines.Children.Add(new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, y + 8),
                Background = i == 0 ? BaseLine : GridLine,
                SnapsToDevicePixels = true,
            });
            var text = AxisText(Mark(step * i), HorizontalAlignment.Right);
            text.VerticalAlignment = VerticalAlignment.Bottom;
            text.Margin = new Thickness(0, 0, 8, y);
            labels.Children.Add(text);
        }
        return step * count;
    }

    private static double BarHeight(double minutes, double top, double height) => minutes <= 0 ? 0 : Math.Max(3, height * minutes / top);

    private void BuildChart(StatsReport r, bool animate)
    {
        ChartTitle.Text = r.Size switch
        {
            BucketSize.Week => "Playtime per week",
            BucketSize.Month => "Playtime per month",
            _ => "Playtime per day",
        };
        Chart.Children.Clear();
        var top = Scale(ChartScale, ChartLines, Math.Max(1, r.Buckets.Max(b => b.Minutes)), 240, 5);
        var gap = r.Buckets.Count <= 10 ? 8 : r.Buckets.Count <= 32 ? 2.5 : 1.5;
        for (var i = 0; i < r.Buckets.Count; i++)
        {
            var b = r.Buckets[i];
            var when = r.Size switch
            {
                BucketSize.Week => $"Week of {StatsReport.Date(b.From)}",
                BucketSize.Month => StatsReport.Date(b.From, "MMMM yyyy"),
                _ => StatsReport.Date(b.From, "ddd, d MMM"),
            };
            var tip = string.Join("\n", new[] { $"{when}: {Time(b.Minutes)}" }
                .Concat(b.Games.Select(g => $"{_data.Game(g.PlaceId).Name}  {Time(g.Minutes)}")));
            Chart.Children.Add(Bar(BarHeight(b.Minutes, top, 240), tip, null, gap, 8, animate, 120 + i * 12));
        }
        BuildAxis(r);
    }

    private void BuildAxis(StatsReport r)
    {
        ChartAxis.Children.Clear();
        ChartAxis.ColumnDefinitions.Clear();
        string Label(ChartBucket b) =>
            r.Size == BucketSize.Month ? StatsReport.Date(b.From, "MMM yy")
            : r.Size == BucketSize.Day && b.From == r.Today ? "Today"
            : r.Size == BucketSize.Day && r.Buckets.Count <= 7 ? StatsReport.Date(b.From, "ddd")
            : StatsReport.Date(b.From < r.Start ? r.Start : b.From);

        if (r.Buckets.Count <= 7)
        {
            for (var i = 0; i < r.Buckets.Count; i++)
            {
                ChartAxis.ColumnDefinitions.Add(new ColumnDefinition());
                var text = AxisText(Label(r.Buckets[i]), HorizontalAlignment.Center);
                Grid.SetColumn(text, i);
                ChartAxis.Children.Add(text);
            }
            return;
        }
        ChartAxis.Children.Add(AxisText(Label(r.Buckets[0]), HorizontalAlignment.Left));
        ChartAxis.Children.Add(AxisText(Label(r.Buckets[r.Buckets.Count / 2]), HorizontalAlignment.Center));
        ChartAxis.Children.Add(AxisText(Label(r.Buckets[^1]), HorizontalAlignment.Right));
    }

    private TextBlock AxisText(string text, HorizontalAlignment align) =>
        new() { Text = text, Style = (Style)FindResource("Axis"), HorizontalAlignment = align };

    private void BuildHabits(StatsReport r, bool animate)
    {
        var peak = r.PeakHour();
        PeakText.Text = r.Minutes < 1 ? "Nothing played in this time." : $"Most often between {peak}:00 and {(peak + 3) % 24}:00";

        HourChart.Children.Clear();
        var soft = new SolidColorBrush((Color)FindResource("AccentColor1")) { Opacity = 0.55 };
        var hourTop = Scale(HourScale, HourLines, Math.Max(1, r.Hours.Max()), 110, 4);
        for (var h = 0; h < 24; h++)
        {
            var minutes = r.Hours[h];
            var inPeak = r.Minutes >= 1 && (h - peak + 24) % 24 < 3;
            HourChart.Children.Add(Bar(BarHeight(minutes, hourTop, 110), $"{h}:00 to {(h + 1) % 24}:00: {Time(minutes)}",
                inPeak ? null : soft, 1.2, 5, animate, 200 + h * 10));
        }

        DayChart.Children.Clear();
        DayNames.Children.Clear();
        string[] names = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        var dayTop = Scale(DayScale, DayLines, Math.Max(1, r.Weekdays.Max()), 70, 3);
        for (var d = 0; d < 7; d++)
        {
            var minutes = r.Weekdays[d];
            DayChart.Children.Add(Bar(BarHeight(minutes, dayTop, 70), $"{names[d]}: {Time(minutes)}", null, 4, 8, animate, 300 + d * 30));
            DayNames.Children.Add(AxisText(names[d], HorizontalAlignment.Center));
        }
    }

    private void BuildCalendar(StatsReport r)
    {
        var accent = (Color)FindResource("AccentColor1");
        var levels = new[] { Color.FromArgb(0x14, 255, 255, 255) }
            .Concat(new byte[] { 0x45, 0x78, 0xB4, 0xFF }.Select(a => Color.FromArgb(a, accent.R, accent.G, accent.B)))
            .Select(c => (Brush)new SolidColorBrush(c)).ToArray();

        Legend.Children.Clear();
        Legend.Children.Add(AxisText("Less", HorizontalAlignment.Left));
        foreach (var brush in levels)
            Legend.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = brush, Margin = new Thickness(4, 2, 0, 0), VerticalAlignment = VerticalAlignment.Top });
        var more = AxisText("More", HorizontalAlignment.Left);
        more.Margin = new Thickness(6, 0, 0, 0);
        Legend.Children.Add(more);

        Calendar.Children.Clear();
        Calendar.ColumnDefinitions.Clear();
        Calendar.RowDefinitions.Clear();
        Calendar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        for (var w = 0; w < Weeks; w++) Calendar.ColumnDefinitions.Add(new ColumnDefinition());
        for (var d = 0; d < 7; d++) Calendar.RowDefinitions.Add(new RowDefinition { Height = new GridLength(17) });
        Calendar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        void Place(UIElement element, int column, int row, int span = 1)
        {
            Grid.SetColumn(element, column);
            Grid.SetRow(element, row);
            Grid.SetColumnSpan(element, span);
            Calendar.Children.Add(element);
        }

        foreach (var (name, row) in new[] { ("Mon", 0), ("Wed", 2), ("Fri", 4) }) Place(AxisText(name, HorizontalAlignment.Left), 0, row);

        var start = StatsReport.Monday(r.Today).AddDays(-7 * (Weeks - 1));
        var labelled = -3;
        for (var w = 0; w < Weeks; w++)
        {
            var monday = start.AddDays(7 * w);
            for (var d = 0; d < 7; d++)
            {
                var day = monday.AddDays(d);
                if (day > r.Today) break;
                var minutes = r.Days.GetValueOrDefault(day);
                var level = minutes <= 0 ? 0 : minutes < 30 ? 1 : minutes < 90 ? 2 : minutes < 180 ? 3 : 4;
                var cell = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    Margin = new Thickness(1.5),
                    Background = levels[level],
                    ToolTip = $"{StatsReport.Date(day, "ddd, d MMM")}: {Time(minutes)}",
                };
                ToolTipService.SetInitialShowDelay(cell, 100);
                Place(cell, w + 1, d);
            }
            var newMonth = w == 0 ? monday.Day <= 14 : monday.Month != monday.AddDays(-7).Month;
            if (!newMonth || w - labelled < 3 || w > Weeks - 2) continue;
            labelled = w;
            var label = AxisText(StatsReport.Date(monday, "MMM"), HorizontalAlignment.Left);
            label.Margin = new Thickness(2, 6, 0, 0);
            Place(label, w + 1, 7, 2);
        }
    }

    private void BuildTop(StatsReport r)
    {
        TopSub.Text = _range == 0 ? "By time played, all time" : $"By time played in the last {_range} days";
        var max = r.TopGames.Count > 0 ? Math.Max(1, r.TopGames[0].Minutes) : 1;
        TopList.ItemsSource = r.TopGames.Select(g =>
        {
            var game = _data.Game(g.PlaceId);
            var fill = Math.Clamp(g.Minutes / max, 0.02, 1);
            return new GameRow(g.PlaceId, game.Name, game.IconUrl, Time(g.Minutes), $"{g.Share * 100:N0}%", g.Sessions.ToString("N0"),
                Time(g.Average), Day(g.LastPlayed, r), new GridLength(fill, GridUnitType.Star), new GridLength(1 - fill, GridUnitType.Star));
        }).ToList();
        TopEmpty.Visibility = r.TopGames.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TopHead.Visibility = r.TopGames.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void BuildRecords(StatsReport r)
    {
        var records = new List<RecordRow>();
        if (r.LongestEver is { } longest)
            records.Add(new RecordRow("Longest session", Time(longest.Minutes),
                $"{_data.Game(longest.Record.PlaceId).Name}, {Day(longest.Record.Joined, r)}"));
        if (r.BusiestMinutes > 0)
            records.Add(new RecordRow("Busiest day", Time(r.BusiestMinutes), Day(r.BusiestDay, r)));
        if (r.BestStreak > 0)
            records.Add(new RecordRow("Longest streak", r.BestStreak == 1 ? "1 day" : $"{r.BestStreak} days",
                r.BestStreak == 1 ? Day(r.BestStreakStart, r) : $"{StatsReport.Date(r.BestStreakStart)} to {StatsReport.Date(r.BestStreakEnd)}"));
        if (r.FavoriteMinutes > 0)
            records.Add(new RecordRow("Most played game", _data.Game(r.FavoritePlace).Name, $"{Time(r.FavoriteMinutes)} in total"));
        RecordList.ItemsSource = records;

        PlaceList.ItemsSource = r.Places.Select(p => new PlaceRow(p.Name, $"{p.Share * 100:N0}%")).ToList();
        PlacesSub.Text = r.PlacedSessions == 0
            ? "No server locations saved yet. Turn on Server location in Settings."
            : $"Known for {r.PlacedSessions:N0} of {r.TotalSessions:N0} sessions";
    }

    private void BuildRecent(StatsReport r)
    {
        RecentList.ItemsSource = r.Recent.Select(s =>
        {
            var game = _data.Game(s.Record.PlaceId);
            return new SessionRow(game.Name, game.IconUrl, $"{Day(s.Record.Joined, r)}, {s.Record.Joined:HH:mm}", s.Record.Location,
                s.Running ? "Playing now" : s.Record.Left == null ? "" : Time(s.Minutes));
        }).ToList();
    }
}
