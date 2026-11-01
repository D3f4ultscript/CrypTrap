using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace CrypTrap.Services;

public static class SingleInstance
{
    private static readonly string UserTag = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
    private static readonly string MutexName = "CrypTrap_SingleInstance_v2_" + UserTag;
    private static readonly string PipeName = "CrypTrap_Pipe_v2_" + UserTag;
    private const int MaxBytes = 16 * 1024;
    private static Mutex? _mutex;

    public static bool TryAcquire()
    {
        _mutex = new Mutex(true, MutexName, out var created);
        return created;
    }

    public static bool Forward(string[] args)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            var bytes = Encoding.UTF8.GetBytes(string.Join("\n", args));
            if (bytes.Length > MaxBytes) return false;
            pipe.Write(bytes);
            pipe.Flush();
            return true;
        }
        catch { return false; }
    }

    public static void Listen(Action<string[]> onArgs)
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync();
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    var buffer = new byte[MaxBytes];
                    int total = 0, n;
                    while (total < MaxBytes && (n = await pipe.ReadAsync(buffer.AsMemory(total), cts.Token)) > 0) total += n;
                    var args = Encoding.UTF8.GetString(buffer, 0, total).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    if (args.Length > 0) onArgs(args);
                }
                catch (OperationCanceledException) { }
                catch (Exception e)
                {
                    Log.Write("Instance pipe error: " + e.Message);
                    await Task.Delay(1000);
                }
            }
        });
    }
}
