using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;

namespace CrypTrap.Services;

public sealed class DiscordRpc : IDisposable
{
    private readonly string _clientId;
    private NamedPipeClientStream? _pipe;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DiscordRpc(string clientId) => _clientId = clientId;

    private async Task<bool> EnsureConnectedAsync()
    {
        if (_pipe is { IsConnected: true }) return true;
        _pipe?.Dispose();
        _pipe = null;
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(300);
                _pipe = pipe;
                await SendAsync(0, new JsonObject { ["v"] = 1, ["client_id"] = _clientId });
                await ReadAsync();
                Log.Write("Connected to Discord");
                return true;
            }
            catch
            {
                pipe.Dispose();
                _pipe = null;
            }
        }
        return false;
    }

    private async Task SendAsync(int op, JsonObject payload)
    {
        var body = Encoding.UTF8.GetBytes(payload.ToJsonString());
        var frame = new byte[8 + body.Length];
        BitConverter.GetBytes(op).CopyTo(frame, 0);
        BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
        body.CopyTo(frame, 8);
        await _pipe!.WriteAsync(frame);
        await _pipe.FlushAsync();
    }

    private async Task ReadAsync()
    {
        var header = new byte[8];
        using var cts = new CancellationTokenSource(3000);
        await _pipe!.ReadExactlyAsync(header, cts.Token);
        var len = BitConverter.ToInt32(header, 4);
        if (len is < 0 or > 1_000_000) throw new IOException("Invalid Discord response");
        var body = new byte[len];
        await _pipe.ReadExactlyAsync(body, cts.Token);
    }

    public async Task SetActivityAsync(JsonObject? activity)
    {
        await _gate.WaitAsync();
        try
        {
            if (!await EnsureConnectedAsync()) return;
            var payload = new JsonObject
            {
                ["cmd"] = "SET_ACTIVITY",
                ["args"] = new JsonObject { ["pid"] = Environment.ProcessId, ["activity"] = activity?.DeepClone() },
                ["nonce"] = Guid.NewGuid().ToString(),
            };
            await SendAsync(1, payload);
            await ReadAsync();
        }
        catch (Exception e)
        {
            Log.Write("Discord status error: " + e.Message);
            _pipe?.Dispose();
            _pipe = null;
        }
        finally { _gate.Release(); }
    }

    public void Dispose()
    {
        _pipe?.Dispose();
        _pipe = null;
    }
}
