using System.IO;
using System.Text.Json;

namespace CrypTrap.Services;

public class PlayRecord
{
    public long PlaceId { get; set; }
    public string JobId { get; set; } = "";
    public DateTime Joined { get; set; }
    public DateTime? Left { get; set; }
    public string Location { get; set; } = "";
}

public class PlayedGame
{
    public string Name { get; set; } = "";
    public string Creator { get; set; } = "";
    public string IconUrl { get; set; } = "";
}

public class PlayData
{
    public List<PlayRecord> Sessions { get; set; } = new();
    public Dictionary<long, PlayedGame> Games { get; set; } = new();

    public PlayedGame Game(long placeId) =>
        Games.TryGetValue(placeId, out var game) && game.Name.Length > 0 ? game : new PlayedGame { Name = "Game " + placeId };
}

// The stats keep every session. history.json only holds the newest 500, so it cannot be the source for totals.
public static class PlayStats
{
    private static readonly object Gate = new();

    public static PlayData Load()
    {
        lock (Gate)
        {
            try { return Read(); }
            catch (Exception e)
            {
                Log.Write("Could not read stats.json: " + e.Message);
                return new PlayData();
            }
        }
    }

    public static void Add(HistoryEntry entry) => Mutate(data =>
    {
        Append(data, entry);
        return true;
    });

    // Two accounts can sit on one server, so the join time tells their sessions apart.
    public static void Update(string jobId, DateTime? joined, Action<HistoryEntry> change) => Mutate(data =>
    {
        var record = data.Sessions.LastOrDefault(x => x.JobId == jobId && (joined == null || x.Joined == joined));
        if (record == null) return false;
        var entry = new HistoryEntry
        {
            PlaceId = record.PlaceId,
            JobId = record.JobId,
            Joined = record.Joined,
            Left = record.Left,
            Location = record.Location,
        };
        change(entry);
        record.Left = entry.Left;
        record.Location = entry.Location;
        return true;
    });

    public static void Clear()
    {
        lock (Gate) Json.Save(Paths.StatsFile, new PlayData());
    }

    private static void Mutate(Func<PlayData, bool> change)
    {
        if (!Settings.Current.SaveHistory) return;
        lock (Gate)
        {
            PlayData data;
            try { data = Read(); }
            catch (Exception e)
            {
                Log.Write("Stats not saved, could not read stats.json: " + e.Message);
                return;
            }
            if (change(data)) Json.Save(Paths.StatsFile, data);
        }
    }

    // A missing, empty or damaged file is built from the history. A file that only cannot be opened
    // throws, so it is never overwritten.
    private static PlayData Read()
    {
        if (File.Exists(Paths.StatsFile))
        {
            var text = File.ReadAllText(Paths.StatsFile);
            if (text.Trim('\0', ' ', '\r', '\n', '\t').Length > 0)
            {
                try { return JsonSerializer.Deserialize<PlayData>(text, Json.Options) ?? new PlayData(); }
                catch (JsonException e)
                {
                    File.Copy(Paths.StatsFile, Paths.StatsFile + ".bad", true);
                    Log.Write("stats.json was damaged, kept a copy as stats.json.bad: " + e.Message);
                }
            }
        }
        var data = new PlayData();
        foreach (var entry in Enumerable.Reverse(Json.LoadStrict<List<HistoryEntry>>(Paths.HistoryFile))) Append(data, entry);
        if (data.Sessions.Count > 0) Json.Save(Paths.StatsFile, data);
        return data;
    }

    private static void Append(PlayData data, HistoryEntry entry)
    {
        // "Place 123" is the stand-in name when Roblox did not answer; it must not replace a real one.
        if (!string.IsNullOrEmpty(entry.Name) && entry.Name != $"Place {entry.PlaceId}")
        {
            var icon = !string.IsNullOrEmpty(entry.IconUrl) ? entry.IconUrl
                : data.Games.TryGetValue(entry.PlaceId, out var known) ? known.IconUrl : "";
            data.Games[entry.PlaceId] = new PlayedGame { Name = entry.Name, Creator = entry.Creator, IconUrl = icon };
        }
        data.Sessions.Add(new PlayRecord
        {
            PlaceId = entry.PlaceId,
            JobId = entry.JobId,
            Joined = entry.Joined,
            Left = entry.Left,
            Location = entry.Location,
        });
    }
}
