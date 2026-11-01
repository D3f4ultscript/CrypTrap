using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Web;

namespace CrypTrap.Services;

public class Account
{
    public long UserId { get; set; }
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
    public string Token { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTime Added { get; set; } = DateTime.Now;
    public DateTime? LastUsed { get; set; }
    public bool Expired { get; set; }

    public Account Clone() => (Account)MemberwiseClone();

    [JsonIgnore] public string Title => string.IsNullOrWhiteSpace(Note) ? (string.IsNullOrWhiteSpace(DisplayName) ? Name : DisplayName) : Note;
    [JsonIgnore] public string Sub => (Name != Title ? "@" + Name : "") + (Expired ? "   ·   Login expired" : "");
    [JsonIgnore] public string Status => Expired ? "EXPIRED" : "READY";
    [JsonIgnore] public bool IsRunning => Launcher.Sessions.Any(s => s.Account?.UserId == UserId);
    [JsonIgnore] public string LastUsedText => LastUsed == null ? "Never used" : "Last used " + LastUsed.Value.ToString("MMM d  ·  HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}

public class AccountGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public List<long> Members { get; set; } = new();
    // "same" = everyone joins one server, "separate" = every account gets its own server
    public string Mode { get; set; } = "same";
    public int DelaySeconds { get; set; } = 6;

    public AccountGroup Clone() => new() { Id = Id, Name = Name, Members = Members.ToList(), Mode = Mode, DelaySeconds = DelaySeconds };

    [JsonIgnore] public string ModeText => Mode == "separate" ? "Own server each" : "Same server";
}

public class AccountStore
{
    public List<Account> Accounts { get; set; } = new();
    public List<AccountGroup> Groups { get; set; } = new();
}

public static class Accounts
{
    private static readonly object Gate = new();
    private static AccountStore? _store;
    private static bool _readFailed;
    public static event Action? Changed;

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var handler = new HttpClientHandler { UseCookies = false };
        var c = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) CrypTrap/1.0");
        return c;
    }

    private static string AccountsFile => System.IO.Path.Combine(Paths.Base, "accounts.json");

    private static AccountStore Store()
    {
        if (_store != null) return _store;
        try { _store = Json.LoadStrict<AccountStore>(AccountsFile); }
        catch (Exception e)
        {
            Log.Write("Could not read accounts.json: " + e.Message);
            try { System.IO.File.Copy(AccountsFile, AccountsFile + ".bak", true); } catch { }
            _readFailed = true;
            return new AccountStore();
        }
        _store.Accounts ??= new();
        _store.Groups ??= new();
        foreach (var g in _store.Groups) g.Members ??= new();
        _readFailed = false;
        return _store;
    }

    private static void Mutate(Func<AccountStore, bool> change)
    {
        lock (Gate)
        {
            var s = Store();
            if (_readFailed) throw new Exception("The accounts file could not be read, so nothing was changed. Try again.");
            var before = JsonSerializer.Serialize(s, Json.Options);
            if (!change(s)) return;
            try
            {
                var tmp = AccountsFile + ".tmp";
                System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json.Options));
                System.IO.File.Move(tmp, AccountsFile, true);
            }
            catch (Exception e)
            {
                _store = JsonSerializer.Deserialize<AccountStore>(before) ?? new AccountStore();
                Log.Write("Could not save accounts.json: " + e.Message);
                throw new Exception("The accounts could not be saved: " + e.Message);
            }
        }
        RaiseChanged();
    }

    private static void RaiseChanged()
    {
        var handler = Changed;
        if (handler == null) return;
        foreach (var d in handler.GetInvocationList())
        {
            try { ((Action)d)(); }
            catch (Exception e) { Log.Write("Accounts event handler failed: " + e.Message); }
        }
    }

    public static List<Account> All()
    {
        lock (Gate) return Store().Accounts.Select(a => a.Clone()).ToList();
    }

    public static List<AccountGroup> Groups()
    {
        lock (Gate) return Store().Groups.Select(g => g.Clone()).ToList();
    }

    public static Account? Find(long userId)
    {
        lock (Gate) return Store().Accounts.FirstOrDefault(a => a.UserId == userId)?.Clone();
    }

    public static AccountGroup? FindGroup(string id)
    {
        lock (Gate) return Store().Groups.FirstOrDefault(g => g.Id == id)?.Clone();
    }

    public static List<Account> MembersOf(AccountGroup g)
    {
        lock (Gate)
        {
            var all = Store().Accounts;
            return g.Members.Select(id => all.FirstOrDefault(a => a.UserId == id)).Where(a => a != null).Select(a => a!.Clone()).ToList();
        }
    }

    // ---- Tokens (encrypted for the current Windows user) ----

    private static string Protect(string token) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));

    public static string Reveal(Account a)
    {
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(a.Token), null, DataProtectionScope.CurrentUser)); }
        catch { throw new Exception($"The saved login of {a.Title} cannot be read on this PC. Add the account again."); }
    }

    // Accepts the raw value, the whole ".ROBLOSECURITY=..." cookie or the value with quotes around it.
    public static string CleanToken(string raw)
    {
        var t = (raw ?? "").Trim().Trim('"', '\'');
        var i = t.IndexOf(".ROBLOSECURITY=", StringComparison.OrdinalIgnoreCase);
        if (i >= 0) t = t[(i + ".ROBLOSECURITY=".Length)..];
        var semi = t.IndexOf(';');
        if (semi >= 0) t = t[..semi];
        return t.Trim().Trim('"', '\'');
    }

    private static HttpRequestMessage Req(HttpMethod method, string url, string token)
    {
        var r = new HttpRequestMessage(method, url);
        r.Headers.TryAddWithoutValidation("Cookie", ".ROBLOSECURITY=" + token);
        return r;
    }

    private record Profile(long Id, string Name, string DisplayName);

    private static async Task<Profile?> FetchProfileAsync(string token)
    {
        using var res = await Http.SendAsync(Req(HttpMethod.Get, "https://users.roblox.com/v1/users/authenticated", token));
        if (res.StatusCode == System.Net.HttpStatusCode.Unauthorized || res.StatusCode == System.Net.HttpStatusCode.Forbidden) return null;
        res.EnsureSuccessStatusCode();
        var json = JsonNode.Parse(await res.Content.ReadAsStringAsync());
        var id = json?["id"]?.GetValue<long>() ?? 0;
        if (id == 0) return null;
        return new Profile(id, json?["name"]?.GetValue<string>() ?? "", json?["displayName"]?.GetValue<string>() ?? "");
    }

    private static async Task<string> FetchAvatarAsync(long userId)
    {
        try
        {
            var text = await Http.GetStringAsync($"https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds={userId}&size=150x150&format=Png&isCircular=false");
            return JsonNode.Parse(text)?["data"]?[0]?["imageUrl"]?.GetValue<string>() ?? "";
        }
        catch { return ""; }
    }

    // Checks the token against Roblox, then adds the account or updates the existing one.
    public static async Task<Account> AddFromTokenAsync(string raw)
    {
        var token = CleanToken(raw);
        if (token.Length < 50) throw new Exception("That doesn't look like a Roblox login token.");
        var p = await FetchProfileAsync(token) ?? throw new Exception("Roblox rejected this token. It is wrong or already expired.");
        var avatar = await FetchAvatarAsync(p.Id);
        var enc = Protect(token);
        Account result = null!;
        Mutate(s =>
        {
            var a = s.Accounts.FirstOrDefault(x => x.UserId == p.Id);
            if (a == null) s.Accounts.Add(a = new Account { UserId = p.Id, Added = DateTime.Now });
            a.Name = p.Name;
            a.DisplayName = p.DisplayName;
            a.AvatarUrl = avatar;
            a.Token = enc;
            a.Expired = false;
            result = a;
            return true;
        });
        Log.Write("Account added: " + p.Name);
        return result.Clone();
    }

    // Re-checks every account so expired logins show up in the list.
    public static async Task RefreshAllAsync()
    {
        foreach (var a in All())
        {
            try
            {
                var p = await FetchProfileAsync(Reveal(a));
                var avatar = p == null ? "" : await FetchAvatarAsync(a.UserId);
                Mutate(s =>
                {
                    var x = s.Accounts.FirstOrDefault(y => y.UserId == a.UserId);
                    if (x == null) return false;
                    var changed = x.Expired != (p == null);
                    x.Expired = p == null;
                    if (p != null)
                    {
                        changed |= x.Name != p.Name || x.DisplayName != p.DisplayName || (avatar != "" && x.AvatarUrl != avatar);
                        x.Name = p.Name;
                        x.DisplayName = p.DisplayName;
                        if (avatar != "") x.AvatarUrl = avatar;
                    }
                    return changed;
                });
            }
            catch (Exception e) { Log.Write($"Could not check {a.Name}: {e.Message}"); }
        }
    }

    public static void Remove(long userId)
    {
        Mutate(s =>
        {
            foreach (var g in s.Groups) g.Members.Remove(userId);
            return s.Accounts.RemoveAll(a => a.UserId == userId) > 0;
        });
        if (Settings.Current.ActiveAccount == userId) SetActive(0, Settings.Current.ActiveGroup);
    }

    public static void SetNote(long userId, string note) => Mutate(s =>
    {
        var a = s.Accounts.FirstOrDefault(x => x.UserId == userId);
        if (a == null) return false;
        a.Note = note.Trim();
        return true;
    });

    public static void MarkUsed(long userId) => Mutate(s =>
    {
        var a = s.Accounts.FirstOrDefault(x => x.UserId == userId);
        if (a == null) return false;
        a.LastUsed = DateTime.Now;
        return true;
    });

    // ---- What the top bar launches as ----

    public static void SetActive(long account, string group)
    {
        Settings.Current.ActiveAccount = account;
        Settings.Current.ActiveGroup = group;
        Settings.Save();
        RaiseChanged();
    }

    public static string ActiveLabel()
    {
        var s = Settings.Current;
        if (!string.IsNullOrEmpty(s.ActiveGroup) && FindGroup(s.ActiveGroup) is { } g) return "Group: " + g.Name;
        if (s.ActiveAccount != 0 && Find(s.ActiveAccount) is { } a) return a.Title;
        return "No account";
    }

    // ---- Groups ----

    public static AccountGroup CreateGroup(string name, IEnumerable<long>? members = null)
    {
        var g = new AccountGroup { Name = name.Trim(), Members = members?.Distinct().ToList() ?? new() };
        Mutate(s => { s.Groups.Add(g); return true; });
        return g;
    }

    public static void ChangeGroup(string id, Action<AccountGroup> change) => Mutate(s =>
    {
        var g = s.Groups.FirstOrDefault(x => x.Id == id);
        if (g == null) return false;
        change(g);
        return true;
    });

    public static void DeleteGroup(string id)
    {
        Mutate(s => s.Groups.RemoveAll(g => g.Id == id) > 0);
        if (Settings.Current.ActiveGroup == id) SetActive(Settings.Current.ActiveAccount, "");
    }

    public static void AddToGroup(string id, long userId) => ChangeGroup(id, g => { if (!g.Members.Contains(userId)) g.Members.Add(userId); });
    public static void RemoveFromGroup(string id, long userId) => ChangeGroup(id, g => g.Members.Remove(userId));

    // ---- Launching as an account ----

    private static async Task<string> GetTicketAsync(Account a)
    {
        var token = Reveal(a);
        string? csrf = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using var req = Req(HttpMethod.Post, "https://auth.roblox.com/v1/authentication-ticket", token);
            req.Headers.TryAddWithoutValidation("Referer", "https://www.roblox.com/games/");
            req.Headers.TryAddWithoutValidation("Origin", "https://www.roblox.com");
            if (csrf != null) req.Headers.TryAddWithoutValidation("x-csrf-token", csrf);
            req.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var res = await Http.SendAsync(req);
            if (res.Headers.TryGetValues("rbx-authentication-ticket", out var t) && t.FirstOrDefault() is { Length: > 0 } ticket) return ticket;
            if (res.StatusCode == System.Net.HttpStatusCode.Forbidden && res.Headers.TryGetValues("x-csrf-token", out var c))
            {
                csrf = c.FirstOrDefault();
                continue;
            }
            if (res.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                Mutate(s =>
                {
                    var x = s.Accounts.FirstOrDefault(y => y.UserId == a.UserId);
                    if (x == null || x.Expired) return false;
                    x.Expired = true;
                    return true;
                });
                throw new Exception($"{a.Title} is logged out. Add the account again (Accounts, Add account).");
            }
            break;
        }
        throw new Exception($"Roblox did not give a login ticket for {a.Title}. Try again in a moment.");
    }

    // Turns any join link into a roblox-player link that carries a fresh login ticket for the account.
    public static async Task<string> BuildUriAsync(Account a, string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
            throw new Exception("Pick a game first. Launching with an account needs a game to join (Library, Servers or the game box in Accounts).");
        var ticket = await GetTicketAsync(a);

        if (uri.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = uri["roblox-player:".Length..].Split('+').ToList();
            var i = parts.FindIndex(p => p.StartsWith("gameinfo:", StringComparison.OrdinalIgnoreCase));
            if (i >= 0) parts[i] = "gameinfo:" + Uri.EscapeDataString(ticket);
            else parts.Add("gameinfo:" + Uri.EscapeDataString(ticket));
            return "roblox-player:" + string.Join("+", parts);
        }

        var q = uri.IndexOf('?');
        var query = HttpUtility.ParseQueryString(q >= 0 ? uri[(q + 1)..] : "");
        var placeText = query["placeId"] ?? query["placeid"];
        if (!long.TryParse(placeText, out var place))
            throw new Exception("This link has no game in it.");
        var job = query["gameInstanceId"] ?? query["gameinstanceid"];
        var linkCode = query["linkCode"] ?? query["linkcode"];

        var tracker = Random.Shared.NextInt64(100_000_000_000, 999_999_999_999);
        string request, extra = "";
        if (!string.IsNullOrEmpty(job) && Guid.TryParse(job, out _)) { request = "RequestGameJob"; extra = "&gameId=" + job; }
        else if (!string.IsNullOrEmpty(linkCode) && linkCode.All(char.IsLetterOrDigit)) { request = "RequestPrivateGame"; extra = "&linkCode=" + linkCode; }
        else request = "RequestGame";

        var launcher = $"https://assetgame.roblox.com/game/PlaceLauncher.ashx?request={request}&browserTrackerId={tracker}&placeId={place}{extra}&isPlayTogetherGame=false";
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return $"roblox-player:1+launchmode:play+gameinfo:{Uri.EscapeDataString(ticket)}+launchtime:{now}+placelauncherurl:{Uri.EscapeDataString(launcher)}+browsertrackerid:{tracker}+robloxLocale:en_us+gameLocale:en_us";
    }

    // Reads the place and server out of a deeplink so the group launcher can plan servers.
    public static (long Place, string? Job) ParseJoin(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return (0, null);
        if (uri.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase))
        {
            var plu = uri["roblox-player:".Length..].Split('+').FirstOrDefault(p => p.StartsWith("placelauncherurl:", StringComparison.OrdinalIgnoreCase));
            if (plu == null) return (0, null);
            var url = Uri.UnescapeDataString(plu["placelauncherurl:".Length..]);
            var q2 = HttpUtility.ParseQueryString(url[(url.IndexOf('?') + 1)..]);
            long.TryParse(q2["placeId"], out var p2);
            return (p2, q2["gameId"]);
        }
        var q = uri.IndexOf('?');
        var query = HttpUtility.ParseQueryString(q >= 0 ? uri[(q + 1)..] : "");
        long.TryParse(query["placeId"], out var place);
        return (place, query["gameInstanceId"]);
    }
}
