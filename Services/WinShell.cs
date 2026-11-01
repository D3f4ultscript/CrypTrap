using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace CrypTrap.Services;

public static class WinShell
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static string Exe => Environment.ProcessPath ?? throw new Exception("No program path");

    public static string GameUrl(long placeId) => $"https://www.roblox.com/games/{placeId}";

    public static string InviteUrl(long placeId, string jobId) =>
        $"https://www.roblox.com/games/start?placeId={placeId}&gameInstanceId={jobId}";

    public static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    public static void OpenFolder(string dir)
    {
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    public static string Screenshots => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Roblox");

    public static bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return (key?.GetValue("CrypTrap") as string)?.Contains(Exe, StringComparison.OrdinalIgnoreCase) == true;
        }
    }

    public static void SetStartWithWindows(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue("CrypTrap", $"\"{Exe}\" --tray");
        else key.DeleteValue("CrypTrap", false);
        Log.Write(on ? "CrypTrap starts with Windows" : "CrypTrap no longer starts with Windows");
    }

    public static async Task<string> CreateGameShortcutAsync(long placeId, string name, string iconUrl)
    {
        var safe = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();
        if (safe.Length == 0) safe = "Roblox game " + placeId;
        var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), safe + ".lnk");
        var icon = await SaveIconAsync(placeId, iconUrl);

        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new Exception("Windows shortcuts are not available");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic link = shell.CreateShortcut(lnk);
            link.TargetPath = Exe;
            link.Arguments = RobloxService.DeeplinkFor(placeId);
            link.WorkingDirectory = Path.GetDirectoryName(Exe);
            link.Description = "Play " + name + " with CrypTrap";
            link.IconLocation = (icon ?? Exe) + ",0";
            link.Save();
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        Log.Write("Desktop shortcut created: " + Path.GetFileName(lnk));
        return lnk;
    }

    // Downloads the game icon and wraps it as a 256px PNG inside an .ico file.
    private static async Task<string?> SaveIconAsync(long placeId, string iconUrl)
    {
        if (string.IsNullOrEmpty(iconUrl)) return null;
        try
        {
            var bytes = await RobloxService.Http.GetByteArrayAsync(iconUrl);
            var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            BitmapSource img = frame;
            if (frame.PixelWidth != 256)
                img = new TransformedBitmap(frame, new ScaleTransform(256.0 / frame.PixelWidth, 256.0 / frame.PixelHeight));
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            using var png = new MemoryStream();
            enc.Save(png);

            var dir = Path.Combine(Paths.Base, "Icons");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, placeId + ".ico");
            using var fs = File.Create(path);
            using var w = new BinaryWriter(fs);
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)1);
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((ushort)1);
            w.Write((ushort)32);
            w.Write((uint)png.Length);
            w.Write((uint)22);
            w.Write(png.ToArray());
            return path;
        }
        catch (Exception e)
        {
            Log.Write("Could not save game icon: " + e.Message);
            return null;
        }
    }
}
