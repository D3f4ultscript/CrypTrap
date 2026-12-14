using System.Text.Json;
using System.Text.RegularExpressions;

namespace CrypTrap.Services;

public class GameDetails
{
    public long PlaceId { get; set; }
    public long UniverseId { get; set; }
    public long RootPlaceId { get; set; }
    public string Name { get; set; } = "";
    public string Creator { get; set; } = "";
    public string IconUrl { get; set; } = "";
    public long Playing { get; set; }
    public long Visits { get; set; }
    public int MaxPlayers { get; set; }

    public string PlayingText => Playing > 0 ? $"{Playing:N0} playing" : "";
}

public class ServerLocation
{
    public string City { get; set; } = "";
    public string Region { get; set; } = "";
    public string Country { get; set; } = "";
    public override string ToString() =>
        string.Join(", ", new[] { City, Region, Country }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
}

public class ServerInfo
{
    public string Id { get; set; } = "";
    public int Playing { get; set; }
    public int MaxPlayers { get; set; }
    public double Fps { get; set; }
    public int Ping { get; set; }

    public double Fill => MaxPlayers <= 0 ? 0 : Math.Clamp((double)Playing / MaxPlayers, 0, 1);
    public string PlayersText => $"{Playing} / {MaxPlayers}";
    public string FpsText => Fps > 0 ? $"{Fps:0} FPS" : "– FPS";
    public string PingText => Ping > 0 ? $"{Ping} ms" : "– ms";
    public string ShortId => Id.Length > 8 ? Id[..8] : Id;
    public bool Full => Playing >= MaxPlayers;
}

public class GameTile
{
    public long PlaceId { get; set; }
    public long UniverseId { get; set; }
    public string Name { get; set; } = "";
    public long Playing { get; set; }
    public long UpVotes { get; set; }
    public long DownVotes { get; set; }
    public string? IconUrl { get; set; }

    public string Creator
    {
        get
        {
            var parts = new List<string>();
            if (Playing > 0) parts.Add(Format.Count(Playing) + " playing");
            if (UpVotes + DownVotes > 0) parts.Add($"{UpVotes * 100 / (UpVotes + DownVotes)}% liked");
            return parts.Count == 0 ? "Roblox game" : string.Join("  ·  ", parts);
        }
    }
}

public class ServerPage
{
    public List<ServerInfo> Servers { get; set; } = new();
    public string? NextCursor { get; set; }
}

public static class GameInfo
{
    private static readonly Dictionary<long, GameDetails> Cache = new();

    public static long? ParsePlaceId(string input)
    {
        input = input.Trim();
        if (long.TryParse(input, out var id) && id > 0) return id;
        var m = Regex.Match(input, @"roblox\.com/(?:[a-z]{2}/)?games/(\d+)", RegexOptions.IgnoreCase);
        if (m.Success && long.TryParse(m.Groups[1].Value, out id)) return id;
        m = Regex.Match(input, @"placeId=(\d+)", RegexOptions.IgnoreCase);
        return m.Success && long.TryParse(m.Groups[1].Value, out id) ? id : null;
    }

    public static async Task<GameDetails> GetAsync(long placeId, bool fresh = false)
    {
        if (!fresh)
            lock (Cache)
                if (Cache.TryGetValue(placeId, out var c)) return c;

        var d = new GameDetails { PlaceId = placeId, Name = $"Place {placeId}" };
        var ok = false;
        try
        {
            var http = RobloxService.Http;
            using (var u = JsonDocument.Parse(await http.GetStringAsync($"https://apis.roblox.com/universes/v1/places/{placeId}/universe")))
                d.UniverseId = u.RootElement.GetProperty("universeId").GetInt64();

            using (var g = JsonDocument.Parse(await http.GetStringAsync($"https://games.roblox.com/v1/games?universeIds={d.UniverseId}")))
            {
                var game = g.RootElement.GetProperty("data")[0];
                d.Name = game.GetProperty("name").GetString() ?? d.Name;
                d.Creator = game.GetProperty("creator").GetProperty("name").GetString() ?? "";
                if (game.TryGetProperty("rootPlaceId", out var root) && root.ValueKind == JsonValueKind.Number) d.RootPlaceId = root.GetInt64();
                if (game.TryGetProperty("playing", out var p) && p.ValueKind == JsonValueKind.Number) d.Playing = p.GetInt64();
                if (game.TryGetProperty("visits", out var v) && v.ValueKind == JsonValueKind.Number) d.Visits = v.GetInt64();
                if (game.TryGetProperty("maxPlayers", out var mp) && mp.ValueKind == JsonValueKind.Number) d.MaxPlayers = mp.GetInt32();
            }

            using (var t = JsonDocument.Parse(await http.GetStringAsync(
                $"https://thumbnails.roblox.com/v1/games/icons?universeIds={d.UniverseId}&size=512x512&format=Png&isCircular=false")))
                d.IconUrl = t.RootElement.GetProperty("data")[0].GetProperty("imageUrl").GetString() ?? "";
            ok = true;
        }
        catch (Exception e) { Log.Write($"Could not load game info for {placeId}: {e.Message}"); }

        if (ok) lock (Cache) Cache[placeId] = d;
        return d;
    }

    public static async Task<ServerPage> GetServersAsync(long placeId, bool fewestFirst, string? cursor)
    {
        var url = $"https://games.roblox.com/v1/games/{placeId}/servers/Public?sortOrder={(fewestFirst ? "Asc" : "Desc")}&limit=100&excludeFullGames=false";
        if (!string.IsNullOrEmpty(cursor)) url += "&cursor=" + Uri.EscapeDataString(cursor);
        string json;
        try { json = await RobloxService.Http.GetStringAsync(url); }
        catch (System.Net.Http.HttpRequestException e) when ((int?)e.StatusCode == 429)
        {
            throw new Exception("Roblox says: too many requests. Wait a few seconds and try again.");
        }
        using var doc = JsonDocument.Parse(json);
        var page = new ServerPage();
        if (doc.RootElement.TryGetProperty("nextPageCursor", out var c) && c.ValueKind == JsonValueKind.String) page.NextCursor = c.GetString();
        foreach (var s in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            page.Servers.Add(new ServerInfo
            {
                Id = s.GetProperty("id").GetString() ?? "",
                Playing = s.TryGetProperty("playing", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0,
                MaxPlayers = s.TryGetProperty("maxPlayers", out var m) && m.ValueKind == JsonValueKind.Number ? m.GetInt32() : 0,
                Fps = s.TryGetProperty("fps", out var f) && f.ValueKind == JsonValueKind.Number ? f.GetDouble() : 0,
                Ping = s.TryGetProperty("ping", out var pi) && pi.ValueKind == JsonValueKind.Number ? pi.GetInt32() : 0,
            });
        }
        return page;
    }

    private static readonly string SessionId = Guid.NewGuid().ToString();

    private static long Num(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;

    private static GameTile? ReadTile(JsonElement g)
    {
        var place = Num(g, "rootPlaceId");
        if (place <= 0) return null;
        return new GameTile
        {
            PlaceId = place,
            UniverseId = Num(g, "universeId"),
            Name = g.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            Playing = Num(g, "playerCount"),
            UpVotes = Num(g, "totalUpVotes"),
            DownVotes = Num(g, "totalDownVotes"),
        };
    }

    private static string Throttled(System.Net.Http.HttpRequestException e) =>
        (int?)e.StatusCode == 429 ? "Roblox says: too many requests. Wait a few seconds and try again." : "Can't reach Roblox: " + e.Message;

    public static async Task<List<GameTile>> SearchAsync(string query)
    {
        var url = $"https://apis.roblox.com/search-api/omni-search?searchQuery={Uri.EscapeDataString(query)}&sessionId={SessionId}&pageType=all";
        string json;
        try { json = await RobloxService.Http.GetStringAsync(url); }
        catch (System.Net.Http.HttpRequestException e) { throw new Exception(Throttled(e)); }
        var list = new List<GameTile>();
        using (var doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.TryGetProperty("searchResults", out var groups))
                foreach (var group in groups.EnumerateArray())
                {
                    if (group.TryGetProperty("contentGroupType", out var t) && t.GetString() != "Game") continue;
                    if (!group.TryGetProperty("contents", out var contents)) continue;
                    foreach (var g in contents.EnumerateArray())
                        if (ReadTile(g) is { } tile && list.All(x => x.PlaceId != tile.PlaceId)) list.Add(tile);
                }
        }
        await FillIconsAsync(list);
        return list;
    }

    public static readonly (string Id, string Name)[] DiscoverSorts =
    {
        ("top-trending", "Trending"),
        ("top-playing-now", "Most played"),
        ("up-and-coming", "Up and coming"),
        ("fun-with-friends", "With friends"),
        ("top-revisited", "Fan favorites"),
    };

    private static Dictionary<string, List<GameTile>>? _discover;
    private static DateTime _discoverLoaded;

    public static async Task<List<GameTile>> DiscoverAsync(string sortId)
    {
        var all = _discover;
        if (all == null || DateTime.Now - _discoverLoaded > TimeSpan.FromMinutes(10))
        {
            string json;
            try { json = await RobloxService.Http.GetStringAsync($"https://apis.roblox.com/explore-api/v1/get-sorts?sessionId={SessionId}&device=computer&country=all"); }
            catch (System.Net.Http.HttpRequestException e)
            {
                if (_discover?.TryGetValue(sortId, out var old) == true) return old;
                throw new Exception(Throttled(e));
            }
            all = new Dictionary<string, List<GameTile>>();
            using (var doc = JsonDocument.Parse(json))
            {
                foreach (var sort in doc.RootElement.GetProperty("sorts").EnumerateArray())
                {
                    if (!sort.TryGetProperty("sortId", out var id) || !sort.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array) continue;
                    all[id.GetString() ?? ""] = games.EnumerateArray().Select(ReadTile).OfType<GameTile>().Take(60).ToList();
                }
            }
            _discover = all;
            _discoverLoaded = DateTime.Now;
        }
        var result = all.TryGetValue(sortId, out var list) ? list : new List<GameTile>();
        await FillIconsAsync(result);
        return result;
    }

    private static async Task FillIconsAsync(List<GameTile> tiles)
    {
        var missing = tiles.Where(t => t.UniverseId > 0 && string.IsNullOrEmpty(t.IconUrl)).ToList();
        foreach (var chunk in missing.Chunk(50))
        {
            try
            {
                var ids = string.Join(",", chunk.Select(t => t.UniverseId));
                using var doc = JsonDocument.Parse(await RobloxService.Http.GetStringAsync(
                    $"https://thumbnails.roblox.com/v1/games/icons?universeIds={ids}&size=256x256&format=Png&isCircular=false"));
                var urls = doc.RootElement.GetProperty("data").EnumerateArray()
                    .Where(d => d.TryGetProperty("imageUrl", out var u) && u.ValueKind == JsonValueKind.String)
                    .ToDictionary(d => Num(d, "targetId"), d => d.GetProperty("imageUrl").GetString() ?? "");
                foreach (var t in chunk)
                    if (urls.TryGetValue(t.UniverseId, out var url)) t.IconUrl = url;
            }
            catch (Exception e) { Log.Write("Could not load game icons: " + e.Message); }
        }
    }

    public static async Task<ServerLocation?> GetLocationAsync(string ip)
    {
        try
        {
            using var doc = JsonDocument.Parse(await RobloxService.Http.GetStringAsync($"https://ipinfo.io/{ip}/json"));
            string P(string k) => doc.RootElement.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
            return new ServerLocation { City = P("city"), Region = P("region"), Country = P("country") };
        }
        catch (Exception e)
        {
            Log.Write("Could not find server location: " + e.Message);
            return null;
        }
    }
}
