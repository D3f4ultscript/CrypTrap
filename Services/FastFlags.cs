using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CrypTrap.Services;

public record FlagProfile(string Key, string Name, string Icon, string Description, Action<Settings> Apply);

public static class FastFlags
{
    public static readonly FlagProfile[] Profiles =
    {
        new("default", "Default", "", "Roblox as it ships. Resets all presets.", s =>
        {
            s.FpsUnlock = false; s.GraphicsApi = "auto"; s.Msaa = -1; s.TextureQuality = -1;
            s.QualityLevel = 0; s.NoGrass = false; s.GraySky = false;
            s.LowDetailMeshes = false; s.PauseVoxelizer = false; s.StillGrass = false;
        }),
        new("performance", "Performance", "", "High FPS, clean visuals. Best for most players.", s =>
        {
            s.FpsUnlock = true; s.FpsCap = 240; s.GraphicsApi = "d3d11"; s.Msaa = 0; s.TextureQuality = 2;
            s.QualityLevel = 0; s.NoGrass = true; s.GraySky = false;
            s.LowDetailMeshes = false; s.PauseVoxelizer = false; s.StillGrass = true;
        }),
        new("quality", "Quality", "", "Max textures, 8x MSAA, ultra graphics.", s =>
        {
            s.FpsUnlock = true; s.FpsCap = 144; s.GraphicsApi = "auto"; s.Msaa = 8; s.TextureQuality = 3;
            s.QualityLevel = 21; s.NoGrass = false; s.GraySky = false;
            s.LowDetailMeshes = false; s.PauseVoxelizer = false; s.StillGrass = false;
        }),
        new("maxfps", "Max FPS", "", "Unlimited FPS, no grass, simple meshes, no MSAA. Looks normal, runs fastest.", s =>
        {
            s.FpsUnlock = true; s.FpsCap = 1000; s.GraphicsApi = "d3d11"; s.Msaa = 0; s.TextureQuality = 1;
            s.QualityLevel = 1; s.NoGrass = true; s.GraySky = false;
            s.LowDetailMeshes = true; s.PauseVoxelizer = true; s.StillGrass = true;
        }),
        new("potato", "Potato", "", "Everything off. For very weak PCs.", s =>
        {
            s.FpsUnlock = true; s.FpsCap = 1000; s.GraphicsApi = "d3d11"; s.Msaa = 0; s.TextureQuality = 0;
            s.QualityLevel = 1; s.NoGrass = true; s.GraySky = true;
            s.LowDetailMeshes = true; s.PauseVoxelizer = true; s.StillGrass = true;
        }),
    };

    public static Dictionary<string, string> BuildPresetFlags(Settings s)
    {
        var f = new Dictionary<string, string>();
        if (s.FpsUnlock) f["DFIntTaskSchedulerTargetFps"] = (s.FpsCap >= 1000 || s.FpsCap <= 0 ? 9999 : s.FpsCap).ToString();

        switch (s.GraphicsApi)
        {
            case "d3d11": f["FFlagDebugGraphicsPreferD3D11"] = "True"; break;
            case "vulkan": f["FFlagDebugGraphicsPreferVulkan"] = "True"; break;
            case "opengl": f["FFlagDebugGraphicsPreferOpenGL"] = "True"; break;
        }

        if (s.Msaa >= 0) f["FIntDebugForceMSAASamples"] = s.Msaa.ToString();

        if (s.TextureQuality >= 0)
        {
            f["DFFlagTextureQualityOverrideEnabled"] = "True";
            f["DFIntTextureQualityOverride"] = s.TextureQuality.ToString();
        }

        if (s.QualityLevel > 0) f["DFIntDebugFRMQualityLevelOverride"] = s.QualityLevel.ToString();

        if (s.NoGrass)
        {
            f["FIntFRMMinGrassDistance"] = "0";
            f["FIntFRMMaxGrassDistance"] = "0";
            f["FIntRenderGrassDetailStrands"] = "0";
        }

        if (s.GraySky) f["FFlagDebugSkyGray"] = "True";
        if (s.AltEnterFix) f["FFlagHandleAltEnterFullscreenManually"] = "False";
        if (s.LowDetailMeshes)
        {
            f["DFIntCSGLevelOfDetailSwitchingDistance"] = "0";
            f["DFIntCSGLevelOfDetailSwitchingDistanceL12"] = "0";
            f["DFIntCSGLevelOfDetailSwitchingDistanceL23"] = "0";
            f["DFIntCSGLevelOfDetailSwitchingDistanceL34"] = "0";
        }
        if (s.PauseVoxelizer) f["DFFlagDebugPauseVoxelizer"] = "True";
        if (s.StillGrass) f["FIntGrassMovementReducedMotionFactor"] = "0";
        if (s.NoDpiScale) f["DFFlagDisableDPIScale"] = "True";
        return f;
    }

    public static Dictionary<string, string> BuildAll(Settings s)
    {
        var all = new Dictionary<string, string>(s.CustomFlags);
        foreach (var kv in BuildPresetFlags(s)) all[kv.Key] = kv.Value;
        return all;
    }

    public static void Apply(string guid)
    {
        var dir = Path.Combine(RobloxService.VersionDir(guid), "ClientSettings");
        Directory.CreateDirectory(dir);
        var flags = BuildAll(Settings.Current);
        var obj = new JsonObject();
        foreach (var kv in flags) obj[kv.Key] = JsonValue.Create(kv.Value);
        File.WriteAllText(Path.Combine(dir, "ClientAppSettings.json"), obj.ToJsonString(Json.Options));
        Log.Write($"Wrote {flags.Count} FastFlags");
    }

    public static Dictionary<string, string> ParseJson(string text)
    {
        var result = new Dictionary<string, string>();
        var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })
            as JsonObject ?? throw new Exception("That is not a JSON object { ... }");
        foreach (var kv in node)
        {
            var v = kv.Value;
            result[kv.Key] = v switch
            {
                null => "",
                JsonValue jv when jv.TryGetValue<string>(out var str) => str,
                _ => v.ToJsonString(),
            };
        }
        return result;
    }

    public static string ToJson(Dictionary<string, string> flags)
    {
        var obj = new JsonObject();
        foreach (var kv in flags) obj[kv.Key] = JsonValue.Create(kv.Value);
        return obj.ToJsonString(Json.Options);
    }
}
