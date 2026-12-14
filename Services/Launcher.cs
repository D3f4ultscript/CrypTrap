using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;

namespace CrypTrap.Services;

public class LaunchCancelled : Exception
{
    public LaunchCancelled() : base("Launch cancelled") { }
}

public class Session
{
    private static int _next;
    public int Id { get; } = Interlocked.Increment(ref _next);
    public Process Process { get; init; } = null!;
    public DateTime Started { get; init; } = DateTime.Now;
    public GameDetails? Game { get; set; }
    public Account? Account { get; init; }
    public long PlaceId { get; set; }
    public string? JobId { get; set; }
    public DateTime? Joined { get; set; }
    public string Location { get; set; } = "";
    public bool InGame => JobId != null && Game != null;
}

public static class Launcher
{
    private static Mutex? _singletonMutex;
    private static EventWaitHandle? _singletonEvent;
    private static readonly List<Session> _sessions = new();

    public static event Action? SessionsChanged;

    public static int ActiveSessions
    {
        get { lock (_sessions) return _sessions.Count; }
    }

    public static List<Session> Sessions
    {
        get { lock (_sessions) return _sessions.ToList(); }
    }

    internal static void RaiseChanged() => SessionsChanged?.Invoke();

    public static async Task<string> PrepareAsync(IProgress<(string Text, double Percent)> progress)
    {
        progress.Report(("Checking version...", 0));
        var guid = await RobloxService.ResolveVersionAsync();
        await RobloxService.InstallAsync(guid, progress);
        progress.Report(("Applying FastFlags and mods...", 100));
        try { FastFlags.Apply(guid); } catch (Exception e) { Log.Write("FastFlags error: " + e.Message); }
        try { Mods.Apply(guid); } catch (Exception e) { Log.Write("Mods error: " + e.Message); }
        try { GameSettings.ApplyWindowMode(); } catch (Exception e) { Log.Write("Window mode error: " + e.Message); }
        return guid;
    }

    private static readonly SemaphoreSlim LaunchGate = new(1, 1);

    public static bool IsLaunching => LaunchGate.CurrentCount == 0;

    public static async Task<Session> LaunchAsync(string? uri, IProgress<(string Text, double Percent)> progress, Account? account = null)
    {
        if (!await LaunchGate.WaitAsync(0))
        {
            progress.Report(("Waiting for the other launch to finish...", 0));
            await LaunchGate.WaitAsync();
        }
        try
        {
            Settings.Save();
            Task<string>? ticketTask = null;
            var ticketAt = DateTime.UtcNow;
            if (account != null && !string.IsNullOrWhiteSpace(uri))
            {
                ticketTask = Accounts.BuildUriAsync(account, uri);
                _ = ticketTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            }
            var guid = await PrepareAsync(progress);
            if (Settings.Current.MultiInstance || account != null) HoldSingleton();
            else ReleaseSingleton();
            if (account != null)
            {
                progress.Report(("Logging in as " + account.Title + "...", 100));
                // A login ticket expires quickly, so after a longer wait ask for a fresh one.
                uri = ticketTask != null && DateTime.UtcNow - ticketAt < TimeSpan.FromSeconds(20)
                    ? await ticketTask
                    : await Accounts.BuildUriAsync(account, uri);
            }
            var started = DateTime.Now;
            progress.Report(("Launching Roblox...", 100));
            var proc = RobloxService.Launch(guid, uri);
            RobloxService.SetPriority(proc, Settings.Current.Priority);
            if (account != null) { try { Accounts.MarkUsed(account.UserId); } catch { } }

            var session = new Session { Process = proc, Started = started, Account = account };
            lock (_sessions) _sessions.Add(session);
            RaiseChanged();

            _ = Task.Run(async () =>
            {
                try { await new ActivityWatcher(session).RunAsync(); }
                catch (Exception e) { Log.Write("Watcher error: " + e.Message); }
                finally
                {
                    lock (_sessions) _sessions.Remove(session);
                    try { session.Process.Dispose(); } catch { }
                    RaiseChanged();
                }
            });
            return session;
        }
        finally { LaunchGate.Release(); }
    }

    // Called when CrypTrap exits while games are still running, so their play time is not lost.
    public static void CloseOpenHistory()
    {
        foreach (var s in Sessions)
        {
            var job = s.JobId;
            if (job != null) History.Update(job, s.Joined, e => e.Left ??= DateTime.Now);
        }
    }

    private static async Task CloseAsync(Session s)
    {
        try
        {
            if (!s.Process.HasExited)
            {
                s.Process.Kill();
                await s.Process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
            }
        }
        catch { }
        await Task.Delay(800);
    }

    public static async Task RejoinAsync(Session s, IProgress<(string Text, double Percent)> progress)
    {
        if (s.PlaceId == 0) throw new Exception("You are not in a game right now.");
        var uri = RobloxService.DeeplinkFor(s.PlaceId, s.JobId);
        progress.Report(("Rejoining the same server...", 0));
        await CloseAsync(s);
        await LaunchAsync(uri, progress, s.Account);
    }

    public static async Task ServerHopAsync(Session s, IProgress<(string Text, double Percent)> progress)
    {
        if (s.PlaceId == 0) throw new Exception("You are not in a game right now.");
        progress.Report(("Looking for another server...", 0));
        var page = await GameInfo.GetServersAsync(s.PlaceId, false, null);
        var options = page.Servers.Where(x => x.Id != s.JobId && x.Playing < x.MaxPlayers).ToList();
        if (options.Count == 0) throw new Exception("No other server with free slots found.");
        var pick = options[Random.Shared.Next(options.Count)];
        await CloseAsync(s);
        await LaunchAsync(RobloxService.DeeplinkFor(s.PlaceId, pick.Id), progress, s.Account);
    }

    // Launches with whatever account or group is selected in the top bar (or plain Roblox when none is).
    public static async Task LaunchActiveAsync(string? uri, IProgress<(string Text, double Percent)> progress)
    {
        var s = Settings.Current;
        Account? account = s.ActiveAccount != 0 ? Accounts.Find(s.ActiveAccount) : null;
        AccountGroup? group = string.IsNullOrEmpty(s.ActiveGroup) ? null : Accounts.FindGroup(s.ActiveGroup);
        if (group != null) account = null;

        if (s.AskAccount && Accounts.All().Count > 0)
            (account, group) = AskTarget(account, group);
        else if (group == null && account == null && s.ActiveAccount != 0)
            throw new Exception("The selected account was removed. Pick another one in the top bar.");

        if ((group != null || account != null) && string.IsNullOrWhiteSpace(uri))
        {
            // The Play button without a game: continue with the game played last.
            var last = History.Load().FirstOrDefault();
            if (last != null) uri = RobloxService.DeeplinkFor(last.PlaceId);
        }
        if (group != null) await LaunchGroupAsync(uri, group, progress);
        else
        {
            uri = await ApplyJoinModeAsync(uri, progress);
            await LaunchAsync(uri, progress, account);
        }
    }

    // Orders servers by the join preference from Settings (best ping, fewest players, ...).
    internal static IEnumerable<ServerInfo> Rank(IEnumerable<ServerInfo> servers, string mode) => mode switch
    {
        "ping" => servers.OrderBy(x => x.Ping <= 0 ? int.MaxValue : x.Ping),
        "fewest" => servers.OrderBy(x => x.Playing == 0).ThenBy(x => x.Playing),
        "most" => servers.OrderByDescending(x => x.Playing),
        _ => servers.OrderBy(_ => Random.Shared.Next()),
    };

    // A plain "join this game" link: no fixed server, no private server.
    private static bool IsPlainJoin(string? uri, out long place)
    {
        place = 0;
        if (string.IsNullOrWhiteSpace(uri)) return false;
        var plain = Uri.UnescapeDataString(uri);
        if (plain.Contains("linkCode", StringComparison.OrdinalIgnoreCase) || plain.Contains("accessCode", StringComparison.OrdinalIgnoreCase)
            || plain.Contains("RequestPrivateGame", StringComparison.OrdinalIgnoreCase) || plain.Contains("RequestFollowUser", StringComparison.OrdinalIgnoreCase))
            return false;
        var (p, job) = Accounts.ParseJoin(uri);
        place = p;
        return p != 0 && string.IsNullOrEmpty(job);
    }

    private static async Task<string?> ApplyJoinModeAsync(string? uri, IProgress<(string Text, double Percent)> progress)
    {
        var mode = Settings.Current.JoinMode;
        if (mode == "default" || !IsPlainJoin(uri, out var place)) return uri;
        try
        {
            progress.Report(("Looking for the best server...", 0));
            var page = await GameInfo.GetServersAsync(place, mode == "fewest", null);
            var pick = Rank(page.Servers.Where(x => x.Playing < x.MaxPlayers), mode).FirstOrDefault();
            if (pick == null) return uri;
            Log.Write($"Join mode {mode}: server {pick.ShortId} ({pick.Playing}/{pick.MaxPlayers}, {pick.Ping} ms)");
            return RobloxService.DeeplinkFor(place, pick.Id);
        }
        catch (Exception e)
        {
            Log.Write("Could not pick a server, joining normally: " + e.Message);
            return uri;
        }
    }

    // Asks which account or group to start with. Throws LaunchCancelled when the user closes the dialog.
    private static (Account?, AccountGroup?) AskTarget(Account? current, AccountGroup? currentGroup)
    {
        (bool Ok, Account? Account, AccountGroup? Group) result = default;
        Application.Current.Dispatcher.Invoke(() =>
        {
            var owner = Application.Current.MainWindow is { IsVisible: true } w ? w : null;
            result = Dialog.PickTarget(owner, "Start Roblox as", "Choose the account or group for this start.", current?.UserId ?? 0, currentGroup?.Id ?? "");
        });
        if (!result.Ok) throw new LaunchCancelled();
        return (result.Account, result.Group);
    }

    public static async Task LaunchGroupAsync(string? uri, AccountGroup group, IProgress<(string Text, double Percent)> progress)
    {
        var members = Accounts.MembersOf(group);
        if (members.Count == 0) throw new Exception($"The group \"{group.Name}\" has no accounts yet.");
        var (place, job) = Accounts.ParseJoin(uri);
        if (place == 0) throw new Exception("Pick a game first. A group needs a game to join (Library, Servers or the game box in Accounts).");

        var running = Sessions.Where(x => x.Account != null).Select(x => x.Account!.UserId).ToHashSet();
        var todo = members.Where(m => !running.Contains(m.UserId)).ToList();
        if (todo.Count == 0) throw new Exception("All accounts of this group are already running.");

        // Plan the servers so the accounts end up together or apart as the group wants.
        var jobs = new List<string?>();
        try
        {
            if (group.Mode == "separate" && todo.Count > 1)
            {
                progress.Report(("Looking for servers...", 0));
                var page = await GameInfo.GetServersAsync(place, false, null);
                jobs.AddRange(Rank(page.Servers.Where(x => x.Playing < x.MaxPlayers), Settings.Current.JoinMode).Select(x => (string?)x.Id));
            }
            else if (group.Mode != "separate" && string.IsNullOrEmpty(job) && todo.Count > 1)
            {
                progress.Report(("Looking for a server with room...", 0));
                var page = await GameInfo.GetServersAsync(place, false, null);
                var fit = Rank(page.Servers.Where(x => x.Playing + todo.Count <= x.MaxPlayers), Settings.Current.JoinMode).FirstOrDefault();
                if (fit != null) job = fit.Id;
                else Log.Write("No server has room for the whole group, accounts will join separately.");
            }
        }
        catch (Exception e) { Log.Write("Server planning failed, joining without a fixed server: " + e.Message); }

        var errors = new List<string>();
        for (int i = 0; i < todo.Count; i++)
        {
            var a = todo[i];
            var target = group.Mode == "separate" ? (i < jobs.Count ? jobs[i] : null) : job;
            progress.Report(($"Starting {a.Title} ({i + 1}/{todo.Count})...", 0));
            try { await LaunchAsync(RobloxService.DeeplinkFor(place, target), progress, a); }
            catch (Exception e)
            {
                Log.Write($"Group launch failed for {a.Name}: {e.Message}");
                errors.Add(e.Message);
            }
            if (i < todo.Count - 1 && group.DelaySeconds > 0)
            {
                for (int s = group.DelaySeconds; s > 0; s--)
                {
                    progress.Report(($"Next account in {s}s...", 0));
                    await Task.Delay(1000);
                }
            }
        }
        if (errors.Count > 0) throw new Exception(string.Join("\n", errors.Distinct()));
    }

    private static void HoldSingleton()
    {
        if (_singletonMutex != null) return;
        try
        {
            var mutex = new Mutex(true, "ROBLOX_singletonMutex", out var created);
            if (!created)
            {
                mutex.Dispose();
                Log.Write("Multi-instance not active: Roblox was already running. Close all Roblox windows, then launch again.");
                return;
            }
            _singletonMutex = mutex;
            _singletonEvent = new EventWaitHandle(false, EventResetMode.ManualReset, "ROBLOX_singletonEvent");
            Log.Write("Multi-instance active");
        }
        catch (Exception e) { Log.Write("Multi-instance not possible: " + e.Message); }
    }

    private static void ReleaseSingleton()
    {
        if (_singletonMutex == null) return;
        try { _singletonMutex.ReleaseMutex(); } catch { }
        _singletonMutex.Dispose();
        _singletonEvent?.Dispose();
        _singletonMutex = null;
        _singletonEvent = null;
        Log.Write("Multi-instance released");
    }
}

public class ActivityWatcher
{
    private static readonly Regex JoinRx = new(@"! Joining game '([0-9a-f\-]+)' place (\d+) at ([0-9\.]+)");
    private static readonly Regex UdmuxRx = new(@"UDMUX Address = ([0-9\.]+), Port = \d+ \| RCC Server Address = ([0-9\.]+)");
    private static readonly Regex ServerIdRx = new(@"\[FLog::Network\] serverId: ([0-9\.]+)\|\d+");
    private static readonly Regex LeaveRx = new(@"Time to disconnect replication data|Disconnection Notification|\[FLog::SingleSurfaceApp\] leaveUGCGameInternal");
    private static readonly HashSet<string> ClaimedLogs = new(StringComparer.OrdinalIgnoreCase);

    private readonly Session _session;
    private DiscordRpc? _rpc;

    private string? _pendingJob;
    private long _pendingPlace;
    private string? _pendingIp;

    public ActivityWatcher(Session session) => _session = session;

    private bool Exited
    {
        get { try { return _session.Process.HasExited; } catch { return true; } }
    }

    public async Task RunAsync()
    {
        var s = Settings.Current;
        if (s.DiscordRpc)
        {
            _rpc = new DiscordRpc("1563951121381326858");
        }

        try
        {
            var file = await FindLogAsync();
            if (file == null)
            {
                Log.Write("Roblox log not found, Discord status and history are off for this session");
                while (!Exited) await Task.Delay(1000);
                return;
            }
            Log.Write("Reading Roblox log: " + Path.GetFileName(file));

            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs);
            var buffer = new char[8192];
            var pending = new System.Text.StringBuilder();
            while (true)
            {
                var n = await reader.ReadAsync(buffer);
                if (n > 0)
                {
                    pending.Append(buffer, 0, n);
                    var text = pending.ToString();
                    var last = text.LastIndexOf('\n');
                    if (last < 0) continue;
                    pending.Clear().Append(text, last + 1, text.Length - last - 1);
                    foreach (var line in text[..last].Split('\n'))
                    {
                        try { await HandleLineAsync(line.TrimEnd('\r')); }
                        catch (Exception e) { Log.Write("Skipped log line: " + e.Message); }
                    }
                    continue;
                }
                if (Exited) break;
                await Task.Delay(300);
            }
        }
        finally
        {
            await LeaveAsync();
            _rpc?.Dispose();
            Log.Write("Roblox closed");
        }
    }

    private async Task<string?> FindLogAsync()
    {
        var since = _session.Started.AddSeconds(-3);
        for (int i = 0; i < 120 && !Exited; i++)
        {
            if (Directory.Exists(Paths.RobloxLogs))
            {
                var candidates = new DirectoryInfo(Paths.RobloxLogs).GetFiles("*.log")
                    .Where(f => f.CreationTime >= since
                                && f.Name.Contains("_Player_", StringComparison.OrdinalIgnoreCase)
                                && !f.Name.Contains("CrashHandler", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f.CreationTime);
                lock (ClaimedLogs)
                {
                    var file = candidates.FirstOrDefault(f => !ClaimedLogs.Contains(f.FullName));
                    if (file != null)
                    {
                        ClaimedLogs.Add(file.FullName);
                        return file.FullName;
                    }
                }
            }
            await Task.Delay(500);
        }
        return null;
    }

    private async Task HandleLineAsync(string line)
    {
        var m = JoinRx.Match(line);
        if (m.Success)
        {
            if (_session.JobId != null) await LeaveAsync();
            _pendingJob = m.Groups[1].Value;
            _pendingPlace = long.Parse(m.Groups[2].Value);
            _pendingIp = null;
            return;
        }

        m = UdmuxRx.Match(line);
        if (m.Success)
        {
            _pendingIp = m.Groups[1].Value;
            await JoinAsync();
            return;
        }

        m = ServerIdRx.Match(line);
        if (m.Success)
        {
            _pendingIp ??= m.Groups[1].Value;
            await JoinAsync();
            return;
        }

        if (_session.JobId != null && LeaveRx.IsMatch(line)) await LeaveAsync();
    }

    private async Task JoinAsync()
    {
        if (_pendingJob == null || _pendingJob == _session.JobId) return;
        var job = _pendingJob;
        var place = _pendingPlace;
        var ip = _pendingIp;
        var joined = DateTime.Now;
        var s = Settings.Current;

        var game = await GameInfo.GetAsync(place);
        _session.JobId = job;
        _session.PlaceId = place;
        _session.Game = game;
        _session.Joined = joined;
        _session.Location = "";
        Launcher.RaiseChanged();
        Log.Write($"Joined game: {game.Name} ({place})");

        History.Add(new HistoryEntry
        {
            PlaceId = place,
            JobId = job,
            Name = game.Name,
            Creator = game.Creator,
            IconUrl = game.IconUrl,
            Joined = joined,
        });

        JsonObject? activity = null;
        if (_rpc != null)
        {
            var assets = new JsonObject();
            if (s.DiscordShowGame)
            {
                assets["large_image"] = string.IsNullOrEmpty(game.IconUrl) ? "cryptrap" : game.IconUrl;
                assets["large_text"] = Trim(game.Name);
                assets["small_image"] = s.DiscordShowRoblox ? "roblox" : "cryptrap";
                assets["small_text"] = s.DiscordShowRoblox ? "Roblox" : "CrypTrap";
            }
            else
            {
                assets["large_image"] = "cryptrap";
                assets["large_text"] = "CrypTrap";
                if (s.DiscordShowRoblox)
                {
                    assets["small_image"] = "roblox";
                    assets["small_text"] = "Roblox";
                }
            }
            activity = new JsonObject
            {
                ["details"] = s.DiscordShowGame ? Trim("Playing " + game.Name) : "Using CrypTrap",
                ["state"] = s.DiscordShowGame && !string.IsNullOrEmpty(game.Creator) ? Trim("by " + game.Creator) : "Custom launcher",
                ["timestamps"] = new JsonObject { ["start"] = new DateTimeOffset(joined).ToUnixTimeSeconds() },
                ["assets"] = assets,
            };
            // "View game" would reveal the game, so it needs Show game. "Join server" works on its own.
            var buttons = new JsonArray();
            if (s.DiscordShowGame && s.DiscordShowButtons) buttons.Add(new JsonObject { ["label"] = "View game", ["url"] = WinShell.GameUrl(place) });
            if (s.DiscordJoinButton) buttons.Add(new JsonObject { ["label"] = "Join server", ["url"] = WinShell.InviteUrl(place, job) });
            if (buttons.Count > 0) activity["buttons"] = buttons;
            await _rpc.SetActivityAsync(activity);
        }

        if (s.ServerLocation && ip != null)
        {
            var loc = await GameInfo.GetLocationAsync(ip);
            if (loc != null && _session.JobId == job)
            {
                var text = loc.ToString();
                _session.Location = text;
                Launcher.RaiseChanged();
                History.Update(job, joined, e => e.Location = text);
                Log.Write("Server location: " + text);
                if (_rpc != null && activity != null && s.DiscordShowLocation)
                {
                    activity["state"] = Trim("Server in " + text);
                    await _rpc.SetActivityAsync(activity);
                }
                if (s.ShowToasts)
                    Application.Current?.Dispatcher.BeginInvoke(() => ToastWindow.Show("Server location", text, ""));
            }
        }
    }

    private async Task LeaveAsync()
    {
        if (_session.JobId == null) return;
        var job = _session.JobId;
        var joined = _session.Joined;
        _session.JobId = null;
        _session.Game = null;
        _session.Joined = null;
        _session.Location = "";
        _pendingJob = null;
        Launcher.RaiseChanged();
        History.Update(job, joined, e => e.Left = DateTime.Now);
        if (_rpc != null) await _rpc.SetActivityAsync(null);
    }

    private static string Trim(string s) => s.Length <= 120 ? s : s[..117] + "...";
}
