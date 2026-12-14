using System.Globalization;

namespace CrypTrap.Services;

public record PlayedSession(PlayRecord Record, double Minutes, bool Running);

public record ChartBucket(DateTime From, DateTime To, double Minutes, List<(long PlaceId, double Minutes)> Games);

public record GameTotal(long PlaceId, double Minutes, int Sessions, double Share, double Average, DateTime LastPlayed);

public enum BucketSize { Day, Week, Month }

// All numbers of the Stats page for one time range. A range of 0 days means all time.
public class StatsReport
{
    public DateTime Today { get; private set; }
    public DateTime First { get; private set; }
    public DateTime Start { get; private set; }
    public bool HasData { get; private set; }

    public double Minutes { get; private set; }
    public double PreviousMinutes { get; private set; }
    public double AllMinutes { get; private set; }
    public double TodayMinutes { get; private set; }
    public int SessionCount { get; private set; }
    public int GameCount { get; private set; }
    public double AverageSession { get; private set; }
    public double LongestInRange { get; private set; }

    public int CurrentStreak { get; private set; }
    public int BestStreak { get; private set; }
    public DateTime BestStreakStart { get; private set; }
    public DateTime BestStreakEnd { get; private set; }

    public Dictionary<DateTime, double> Days { get; } = new();
    public double[] Hours { get; } = new double[24];
    public double[] Weekdays { get; } = new double[7];
    public BucketSize Size { get; private set; }
    public List<ChartBucket> Buckets { get; } = new();
    public List<GameTotal> TopGames { get; private set; } = new();

    public PlayedSession? LongestEver { get; private set; }
    public DateTime BusiestDay { get; private set; }
    public double BusiestMinutes { get; private set; }
    public long FavoritePlace { get; private set; }
    public double FavoriteMinutes { get; private set; }

    public List<(string Name, double Share)> Places { get; private set; } = new();
    public int PlacedSessions { get; private set; }
    public int TotalSessions { get; private set; }
    public List<PlayedSession> Recent { get; private set; } = new();

    public static StatsReport Build(PlayData data, int rangeDays, DateTime now, Func<PlayRecord, bool> isRunning)
    {
        var report = new StatsReport { Today = now.Date };
        var sessions = data.Sessions.Select(r =>
        {
            var running = r.Left == null && isRunning(r);
            var end = r.Left ?? (running ? now : r.Joined);
            return new PlayedSession(r, Math.Max(0, (end - r.Joined).TotalMinutes), running);
        }).OrderBy(s => s.Record.Joined).ToList();

        report.TotalSessions = sessions.Count;
        report.HasData = sessions.Count > 0;
        // A clock that was set back can leave sessions "after today".
        report.First = sessions.Count > 0 && sessions[0].Record.Joined.Date < report.Today ? sessions[0].Record.Joined.Date : report.Today;
        report.Start = rangeDays > 0 ? report.Today.AddDays(1 - rangeDays) : report.First;
        report.Fill(sessions, rangeDays, SameGames(data));
        return report;
    }

    // One game can have several places (lobby, match and so on). They count as one game.
    private static Func<long, long> SameGames(PlayData data)
    {
        var map = new Dictionary<long, long>();
        foreach (var group in data.Games.Where(g => g.Value.Name.Length > 0).GroupBy(g => (g.Value.Name, g.Value.Creator)))
        {
            var first = group.Min(g => g.Key);
            foreach (var game in group) map[game.Key] = first;
        }
        return place => map.GetValueOrDefault(place, place);
    }

    private void Fill(List<PlayedSession> sessions, int rangeDays, Func<long, long> gameOf)
    {
        var previousStart = Start.AddDays(-rangeDays);
        var allGames = new Dictionary<long, double>();
        var rangeGames = new Dictionary<long, double>();
        var dayGames = new Dictionary<DateTime, Dictionary<long, double>>();

        foreach (var s in sessions)
        {
            foreach (var (at, minutes) in Split(s.Record.Joined, s.Record.Joined.AddMinutes(s.Minutes)))
            {
                var day = at.Date;
                var place = gameOf(s.Record.PlaceId);
                AllMinutes += minutes;
                Days[day] = Days.GetValueOrDefault(day) + minutes;
                allGames[place] = allGames.GetValueOrDefault(place) + minutes;

                if (day >= Start)
                {
                    Minutes += minutes;
                    Hours[at.Hour] += minutes;
                    Weekdays[((int)at.DayOfWeek + 6) % 7] += minutes;
                    rangeGames[place] = rangeGames.GetValueOrDefault(place) + minutes;
                    if (!dayGames.TryGetValue(day, out var games)) dayGames[day] = games = new();
                    games[place] = games.GetValueOrDefault(place) + minutes;
                }
                else if (rangeDays > 0 && day >= previousStart) PreviousMinutes += minutes;
            }
        }
        TodayMinutes = Days.GetValueOrDefault(Today);

        var inRange = sessions.Where(s => s.Record.Joined.Date >= Start).ToList();
        var finished = inRange.Where(s => s.Minutes > 0).ToList();
        SessionCount = inRange.Count;
        AverageSession = finished.Count > 0 ? finished.Average(s => s.Minutes) : 0;
        LongestInRange = finished.Count > 0 ? finished.Max(s => s.Minutes) : 0;

        var byGame = inRange.GroupBy(s => gameOf(s.Record.PlaceId)).ToDictionary(g => g.Key, g => g.ToList());
        var lastPlayed = sessions.GroupBy(s => gameOf(s.Record.PlaceId)).ToDictionary(g => g.Key, g => g.Last().Record.Joined);
        var places = byGame.Keys.Union(rangeGames.Keys).ToList();
        GameCount = places.Count;
        TopGames = places.Select(place =>
        {
            var minutes = rangeGames.GetValueOrDefault(place);
            var own = byGame.GetValueOrDefault(place) ?? new();
            var done = own.Where(s => s.Minutes > 0).ToList();
            return new GameTotal(place, minutes, own.Count, Minutes > 0 ? minutes / Minutes : 0,
                done.Count > 0 ? done.Average(s => s.Minutes) : 0, lastPlayed[place]);
        }).OrderByDescending(g => g.Minutes).ThenByDescending(g => g.Sessions).Take(8).ToList();

        FillBuckets(dayGames);
        FillStreaks(sessions.Select(s => s.Record.Joined.Date).Distinct().OrderBy(d => d).ToList());

        LongestEver = sessions.Where(s => s.Minutes > 0).MaxBy(s => s.Minutes);
        if (Days.Count > 0) (BusiestDay, BusiestMinutes) = Days.MaxBy(d => d.Value);
        if (allGames.Count > 0) (FavoritePlace, FavoriteMinutes) = allGames.MaxBy(g => g.Value);

        var placed = sessions.Where(s => s.Record.Location.Length > 0).ToList();
        PlacedSessions = placed.Count;
        Places = placed.GroupBy(s => s.Record.Location)
            .OrderByDescending(g => g.Count()).Take(4)
            .Select(g => (g.Key, (double)g.Count() / placed.Count)).ToList();

        Recent = Enumerable.Reverse(sessions).Take(8).ToList();
    }

    private void FillBuckets(Dictionary<DateTime, Dictionary<long, double>> dayGames)
    {
        var span = (Today - Start).Days + 1;
        Size = span <= 45 ? BucketSize.Day : span <= 315 ? BucketSize.Week : BucketSize.Month;
        var from = Size switch
        {
            BucketSize.Week => Monday(Start),
            BucketSize.Month => new DateTime(Start.Year, Start.Month, 1),
            _ => Start,
        };
        while (from <= Today)
        {
            var next = Size switch
            {
                BucketSize.Week => from.AddDays(7),
                BucketSize.Month => from.AddMonths(1),
                _ => from.AddDays(1),
            };
            var games = new Dictionary<long, double>();
            for (var day = from; day < next; day = day.AddDays(1))
            {
                if (!dayGames.TryGetValue(day, out var played)) continue;
                foreach (var (place, minutes) in played) games[place] = games.GetValueOrDefault(place) + minutes;
            }
            Buckets.Add(new ChartBucket(from, next.AddDays(-1), games.Values.Sum(),
                games.OrderByDescending(g => g.Value).Take(3).Select(g => (g.Key, g.Value)).ToList()));
            from = next;
        }
    }

    private void FillStreaks(List<DateTime> days)
    {
        var run = 0;
        for (var i = 0; i < days.Count; i++)
        {
            run = i > 0 && days[i] == days[i - 1].AddDays(1) ? run + 1 : 1;
            if (run <= BestStreak) continue;
            BestStreak = run;
            BestStreakEnd = days[i];
            BestStreakStart = days[i].AddDays(1 - run);
        }

        var set = days.ToHashSet();
        var day = set.Contains(Today) ? Today : Today.AddDays(-1);
        while (set.Contains(day))
        {
            CurrentStreak++;
            day = day.AddDays(-1);
        }
    }

    public static DateTime Monday(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    // The three hours in a row with the most playtime, as the start hour.
    public int PeakHour() => Enumerable.Range(0, 24).MaxBy(h => Hours[h] + Hours[(h + 1) % 24] + Hours[(h + 2) % 24]);

    private static IEnumerable<(DateTime At, double Minutes)> Split(DateTime from, DateTime to)
    {
        while (from < to)
        {
            var next = from.Date.AddHours(from.Hour + 1);
            var end = next < to ? next : to;
            yield return (from, (end - from).TotalMinutes);
            from = end;
        }
    }

    public static string Date(DateTime day, string format = "d MMM") => day.ToString(format, CultureInfo.InvariantCulture);
}
