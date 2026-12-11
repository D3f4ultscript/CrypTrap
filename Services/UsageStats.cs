using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace CrypTrap.Services;

public static class UsageStats
{
    private const string Endpoint = "https://cryptrap.crypticbio.lol/api";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static bool _started;

    public static event Action<int, int>? Changed;

    public static void Start()
    {
        if (_started) return;
        _started = true;
        _ = Task.Run(LoopAsync);
    }

    private static async Task LoopAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(5));
        while (true)
        {
            await TickAsync();
            await Task.Delay(TimeSpan.FromMinutes(2));
        }
    }

    private static async Task TickAsync()
    {
        try
        {
            var s = Settings.Current;
            if (s.ShareUsage)
            {
                if (s.UsageId.Length == 0)
                {
                    s.UsageId = Guid.NewGuid().ToString("N");
                    Settings.Save();
                }
                using var body = new StringContent(JsonSerializer.Serialize(new { id = s.UsageId }), Encoding.UTF8, "application/json");
                using var posted = await Http.PostAsync($"{Endpoint}/ping", body);
            }
            var json = await Http.GetStringAsync($"{Endpoint}/stats");
            using var doc = JsonDocument.Parse(json);
            Changed?.Invoke(doc.RootElement.GetProperty("online").GetInt32(), doc.RootElement.GetProperty("total").GetInt32());
        }
        catch { }
    }
}
