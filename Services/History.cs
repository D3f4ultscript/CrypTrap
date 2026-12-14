namespace CrypTrap.Services;

public class HistoryEntry
{
    public long PlaceId { get; set; }
    public string JobId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Creator { get; set; } = "";
    public string IconUrl { get; set; } = "";
    public string Location { get; set; } = "";
    public DateTime Joined { get; set; }
    public DateTime? Left { get; set; }

    public TimeSpan Played => (Left ?? Joined) - Joined;
    public string When => Joined.ToString("MMM d  ·  HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    public string Duration => Left == null ? "" : Format.Duration(Played);
    public string Sub => string.Join("  ·  ", new[] { Creator, When, Duration, Location }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public bool IsFavorite => Favorites.Contains(PlaceId);
}

public static class History
{
    private static readonly object Gate = new();
    public static event Action? Changed;

    public static List<HistoryEntry> Load()
    {
        lock (Gate) return Json.Load<List<HistoryEntry>>(Paths.HistoryFile);
    }

    private static void Mutate(Func<List<HistoryEntry>, bool> change)
    {
        if (!Settings.Current.SaveHistory) return;
        lock (Gate)
        {
            List<HistoryEntry> list;
            try { list = Json.LoadStrict<List<HistoryEntry>>(Paths.HistoryFile); }
            catch (Exception e)
            {
                Log.Write("History not saved, could not read history.json: " + e.Message);
                return;
            }
            if (!change(list)) return;
            Json.Save(Paths.HistoryFile, list);
        }
        Changed?.Invoke();
    }

    // The stats are written first: their first write copies the history before old entries fall out of it.
    public static void Add(HistoryEntry e)
    {
        PlayStats.Add(e);
        Mutate(list =>
        {
            list.Insert(0, e);
            if (list.Count > 500) list.RemoveRange(500, list.Count - 500);
            return true;
        });
    }

    public static void Update(string jobId, DateTime? joined, Action<HistoryEntry> change)
    {
        PlayStats.Update(jobId, joined, change);
        Mutate(list =>
        {
            var e = list.FirstOrDefault(x => x.JobId == jobId && (joined == null || x.Joined == joined));
            if (e == null) return false;
            change(e);
            return true;
        });
    }

    public static void Clear()
    {
        PlayStats.Load();
        lock (Gate) Json.Save(Paths.HistoryFile, new List<HistoryEntry>());
        Changed?.Invoke();
    }
}

public class FavoriteEntry
{
    public long PlaceId { get; set; }
    public string Name { get; set; } = "";
    public string Creator { get; set; } = "";
    public string IconUrl { get; set; } = "";
    public DateTime Added { get; set; }
}

public static class Favorites
{
    private static readonly object Gate = new();
    private static List<FavoriteEntry>? _cache;
    private static bool _readFailed;
    public static event Action? Changed;

    private static List<FavoriteEntry> Cache()
    {
        if (_cache != null) return _cache;
        try { _cache = Json.LoadStrict<List<FavoriteEntry>>(Paths.FavoritesFile); }
        catch (Exception e)
        {
            Log.Write("Could not read favorites.json: " + e.Message);
            _readFailed = true;
            return new List<FavoriteEntry>();
        }
        _readFailed = false;
        return _cache;
    }

    public static List<FavoriteEntry> Load()
    {
        lock (Gate) return Cache().ToList();
    }

    public static bool Contains(long placeId)
    {
        lock (Gate) return Cache().Any(f => f.PlaceId == placeId);
    }

    private static void Mutate(Func<List<FavoriteEntry>, bool> change)
    {
        lock (Gate)
        {
            var list = Cache();
            if (_readFailed) throw new Exception("Favorites file could not be read, so nothing was changed. Try again.");
            if (!change(list)) return;
            Json.Save(Paths.FavoritesFile, list);
        }
        Changed?.Invoke();
    }

    public static void Add(GameDetails g) => Mutate(list =>
    {
        if (list.Any(f => f.PlaceId == g.PlaceId)) return false;
        list.Insert(0, new FavoriteEntry { PlaceId = g.PlaceId, Name = g.Name, Creator = g.Creator, IconUrl = g.IconUrl, Added = DateTime.Now });
        return true;
    });

    public static void Remove(long placeId) => Mutate(list => list.RemoveAll(f => f.PlaceId == placeId) > 0);

    public static void Toggle(GameDetails g)
    {
        if (Contains(g.PlaceId)) Remove(g.PlaceId);
        else Add(g);
    }
}
