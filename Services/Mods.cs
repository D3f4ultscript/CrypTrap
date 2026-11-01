using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text.Json.Nodes;

namespace CrypTrap.Services;

public static class Mods
{
    // Roblox names are misleading: ArrowFarCursor.png is the normal arrow, ArrowCursor.png is the hand over clickable things.
    public const string CursorNormal = @"content\textures\Cursors\KeyboardMouse\ArrowFarCursor.png";
    public const string CursorClick = @"content\textures\Cursors\KeyboardMouse\ArrowCursor.png";
    public const string DeathSound = @"content\sounds\oof.ogg";
    public const string DeathSoundOld = @"content\sounds\ouch.ogg";
    public const string FontFile = @"content\fonts\CustomFont.ttf";
    private const string FontAsset = "rbxasset://fonts/CustomFont.ttf";

    private static string StateFile(string guid) => Path.Combine(RobloxService.VersionDir(guid), ".cryptrap-mods.json");
    private static string BackupDir(string guid) => Path.Combine(RobloxService.VersionDir(guid), ".cryptrap-backup");

    public static string ModPath(string rel) => Path.Combine(Paths.Mods, rel);
    public static bool HasMod(string rel) => File.Exists(ModPath(rel));

    public static void SetModFile(string rel, string? source)
    {
        var dest = ModPath(rel);
        if (source == null)
        {
            if (File.Exists(dest)) File.Delete(dest);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(source, dest, true);
    }

    public static void SetDeathSound(string? source)
    {
        SetModFile(DeathSound, source);
        SetModFile(DeathSoundOld, source);
    }

    // Roblox draws a cursor image centered on the mouse position, so the canvas is 2x the cursor size
    // and the click point (hotspot) of the picture is placed in the exact middle of it.
    public static void SetCursor(string? source, bool normal = true, bool click = true)
    {
        foreach (var (use, slot) in new[] { (normal, 0), (click, 1) })
        {
            if (!use) continue;
            if (source == null)
            {
                SetModFile(slot == 0 ? CursorNormal : CursorClick, null);
                if (File.Exists(CursorSrc(slot))) File.Delete(CursorSrc(slot));
                continue;
            }
            using var bmp = LoadCursorImage(source, out var hx, out var hy);
            Directory.CreateDirectory(Path.GetDirectoryName(CursorSrc(slot))!);
            bmp.Save(CursorSrc(slot), ImageFormat.Png);
            Settings.Current.CursorHot[slot] = new[] { hx, hy };
            RenderCursor(slot);
        }
        Settings.Save();
    }

    // Redraws the cursors from the saved originals, e.g. after the size slider moved.
    public static void RenderCursors()
    {
        for (int slot = 0; slot < 2; slot++)
            if (File.Exists(CursorSrc(slot))) RenderCursor(slot);
    }

    private static string CursorSrc(int slot) => Path.Combine(Paths.Base, "CursorSrc", slot == 0 ? "normal.png" : "far.png");

    private static void RenderCursor(int slot)
    {
        var s = Settings.Current;
        var size = Math.Clamp(s.CursorSize, 8, 64);
        var canvas = size * 2;
        var hot = s.CursorHot[slot];
        using var src = Image.FromFile(CursorSrc(slot));
        using var fitted = new Bitmap(canvas, canvas, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(fitted))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            var scale = (double)size / Math.Max(src.Width, src.Height);
            var w = Math.Max(1, src.Width * scale);
            var h = Math.Max(1, src.Height * scale);
            g.DrawImage(src, new RectangleF((float)(size - hot[0] * w), (float)(size - hot[1] * h), (float)w, (float)h));
        }
        var dest = ModPath(slot == 0 ? CursorNormal : CursorClick);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        fitted.Save(dest, ImageFormat.Png);
    }

    // hx/hy: click point as a fraction of the picture (0..1).
    private static Bitmap LoadCursorImage(string path, out double hx, out double hy)
    {
        if (!path.EndsWith(".cur", StringComparison.OrdinalIgnoreCase))
        {
            using var img = Image.FromFile(path);
            var bmp = new Bitmap(img);
            // No hotspot in a PNG: the tip is the top-left corner of the visible part.
            int minX = bmp.Width, minY = bmp.Height;
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                    if (bmp.GetPixel(x, y).A > 40) { if (x < minX) minX = x; if (y < minY) minY = y; }
            if (minX == bmp.Width) { minX = 0; minY = 0; }
            hx = (double)minX / bmp.Width;
            hy = (double)minY / bmp.Height;
            return bmp;
        }
        // A .cur is an .ico with type 2 in the header; flipping it to 1 lets System.Drawing read it.
        var data = File.ReadAllBytes(path);
        if (data.Length < 22) throw new Exception("This .cur file is damaged.");
        data[2] = 1;
        int best = 0, bestAt = 0, count = data[4] | (data[5] << 8);
        for (int i = 0; i < count && 6 + i * 16 + 16 <= data.Length; i++)
        {
            int w = data[6 + i * 16]; if (w == 0) w = 256;
            if (w > best) { best = w; bestAt = i; }
        }
        var e = 6 + bestAt * 16;
        int eh = data[e + 1]; if (eh == 0) eh = 256;
        hx = Math.Clamp((double)(data[e + 4] | (data[e + 5] << 8)) / best, 0, 1);
        hy = Math.Clamp((double)(data[e + 6] | (data[e + 7] << 8)) / eh, 0, 1);
        using var ms = new MemoryStream(data);
        using var icon = new Icon(ms, new Size(best, best));
        return icon.ToBitmap();
    }

    public static int CountModFiles() =>
        Directory.Exists(Paths.Mods) ? Directory.GetFiles(Paths.Mods, "*", SearchOption.AllDirectories).Length : 0;

    private static bool IsReserved(string rel) =>
        rel.StartsWith("ClientSettings" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static void Apply(string guid)
    {
        var root = RobloxService.VersionDir(guid);
        var backup = BackupDir(guid);
        Restore(guid);

        var plan = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var s = Settings.Current;
        if (s.ModsEnabled && Directory.Exists(Paths.Mods))
        {
            foreach (var file in Directory.GetFiles(Paths.Mods, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(Paths.Mods, file);
                if (!IsReserved(rel)) plan[rel] = File.ReadAllBytes(file);
            }
        }

        if (s.ModsEnabled && s.CustomFont && HasMod(FontFile))
        {
            var famDir = Path.Combine(root, "content", "fonts", "families");
            if (Directory.Exists(famDir))
            {
                foreach (var fam in Directory.GetFiles(famDir, "*.json"))
                {
                    try
                    {
                        var node = JsonNode.Parse(File.ReadAllText(fam));
                        if (node?["faces"] is JsonArray faces)
                            foreach (var face in faces)
                                if (face is JsonObject o) o["assetId"] = FontAsset;
                        plan[Path.GetRelativePath(root, fam)] = System.Text.Encoding.UTF8.GetBytes(node!.ToJsonString());
                    }
                    catch (Exception e) { Log.Write($"Skipped font file {Path.GetFileName(fam)}: {e.Message}"); }
                }
            }
        }

        // Phase 1: back up every original, then record the state once.
        var rootFull = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var ready = new List<string>();
        foreach (var rel in plan.Keys)
        {
            var dest = Path.GetFullPath(Path.Combine(root, rel));
            if (!dest.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                if (File.Exists(dest))
                {
                    var b = Path.Combine(backup, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(b)!);
                    File.Copy(dest, b, true);
                }
                ready.Add(rel);
            }
            catch (Exception e) { Log.Write($"Mod {rel} skipped, original could not be backed up: {e.Message}"); }
        }
        if (ready.Count > 0) Json.Save(StateFile(guid), ready);

        // Phase 2: write the mod files.
        var applied = 0;
        foreach (var rel in ready)
        {
            try
            {
                var dest = Path.Combine(root, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.WriteAllBytes(dest, plan[rel]);
                applied++;
            }
            catch (Exception e) { Log.Write($"Mod {rel} not applied: {e.Message}"); }
        }

        if (applied > 0) Log.Write($"Applied {applied} mod file(s)");
    }

    private static void Restore(string guid)
    {
        var root = RobloxService.VersionDir(guid);
        var backup = BackupDir(guid);
        var failed = new List<string>();
        foreach (var rel in Json.Load<List<string>>(StateFile(guid)))
        {
            try
            {
                var dest = Path.Combine(root, rel);
                var b = Path.Combine(backup, rel);
                if (File.Exists(b)) File.Copy(b, dest, true);
                else if (File.Exists(dest)) File.Delete(dest);
            }
            catch (Exception e)
            {
                failed.Add(rel);
                Log.Write($"Could not restore original {rel}: {e.Message}");
            }
        }
        if (failed.Count > 0)
        {
            Json.Save(StateFile(guid), failed);
            throw new Exception("Original files are locked (is Roblox still running?). Mods were not changed this time.");
        }
        try { if (Directory.Exists(backup)) Directory.Delete(backup, true); } catch { }
        try { File.Delete(StateFile(guid)); } catch { }
    }

    public static string? FindOtherLauncher()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var name in new[] { "Bloxstrap", "Fishstrap", "Voidstrap" })
        {
            var dir = Path.Combine(local, name, "Modifications");
            if (Directory.Exists(dir)) return dir;
        }
        return null;
    }

    public static (int Files, int Flags) ImportFrom(string modsDir)
    {
        int files = 0;
        foreach (var file in Directory.GetFiles(modsDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(modsDir, file);
            if (IsReserved(rel)) continue;
            var dest = Path.Combine(Paths.Mods, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, true);
            files++;
        }

        int flags = 0;
        var flagFile = Path.Combine(modsDir, "ClientSettings", "ClientAppSettings.json");
        if (File.Exists(flagFile))
        {
            var parsed = FastFlags.ParseJson(File.ReadAllText(flagFile));
            foreach (var kv in parsed) Settings.Current.CustomFlags[kv.Key] = kv.Value;
            flags = parsed.Count;
            Settings.Save();
        }
        Log.Write($"Imported {files} mod files and {flags} FastFlags from {modsDir}");
        return (files, flags);
    }
}
