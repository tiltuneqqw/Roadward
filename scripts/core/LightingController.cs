using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

public sealed class LightingPresetDatabase
{
    [JsonPropertyName("presets")]
    public List<LightingPreset> Presets { get; set; } = new();
}

public sealed class LightingPreset
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "day";

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Day";

    [JsonPropertyName("sunPitchDeg")]
    public float SunPitchDeg { get; set; } = -48.0f;

    [JsonPropertyName("sunYawDeg")]
    public float SunYawDeg { get; set; } = 36.0f;

    [JsonPropertyName("sunColorHex")]
    public string SunColorHex { get; set; } = "#FFF3D6";

    [JsonPropertyName("sunEnergy")]
    public float SunEnergy { get; set; } = 1.05f;

    [JsonPropertyName("shadowOpacity")]
    public float ShadowOpacity { get; set; } = 0.52f;

    [JsonPropertyName("shadowBlur")]
    public float ShadowBlur { get; set; } = 3.2f;

    [JsonPropertyName("skyTopHex")]
    public string SkyTopHex { get; set; } = "#54A0EC";

    [JsonPropertyName("skyHorizonHex")]
    public string SkyHorizonHex { get; set; } = "#F2ECD8";

    [JsonPropertyName("groundBottomHex")]
    public string GroundBottomHex { get; set; } = "#3E6B30";

    [JsonPropertyName("groundHorizonHex")]
    public string GroundHorizonHex { get; set; } = "#BFD1A3";

    [JsonPropertyName("ambientColorHex")]
    public string AmbientColorHex { get; set; } = "#EFF3E6";

    [JsonPropertyName("ambientEnergy")]
    public float AmbientEnergy { get; set; } = 1.10f;

    [JsonPropertyName("fogColorHex")]
    public string FogColorHex { get; set; } = "#D6E3C8";

    [JsonPropertyName("fogDensity")]
    public float FogDensity { get; set; } = 0.25f;

    [JsonPropertyName("fogBegin")]
    public float FogBegin { get; set; } = 60.0f;

    [JsonPropertyName("fogEnd")]
    public float FogEnd { get; set; } = 150.0f;

    [JsonPropertyName("exposure")]
    public float Exposure { get; set; } = 1.03f;

    [JsonPropertyName("contrast")]
    public float Contrast { get; set; } = 1.02f;

    [JsonPropertyName("saturation")]
    public float Saturation { get; set; } = 1.08f;

    [JsonPropertyName("shadowTintHex")]
    public string ShadowTintHex { get; set; } = "#0B1220";

    [JsonPropertyName("highlightTintHex")]
    public string HighlightTintHex { get; set; } = "#FFF8EB";

    [JsonPropertyName("glowIntensity")]
    public float GlowIntensity { get; set; } = 0.26f;

    [JsonPropertyName("heroLightEnergy")]
    public float HeroLightEnergy { get; set; }

    [JsonPropertyName("heroLightColorHex")]
    public string HeroLightColorHex { get; set; } = "#FFD394";

    [JsonPropertyName("heroLightRange")]
    public float HeroLightRange { get; set; } = 12.0f;
}

public partial class LightingController : Node
{
    private const string PresetsPath = "res://data/lighting_presets.json";

    [Export]
    public NodePath SunLightPath { get; set; } = new("../SunLight");

    [Export]
    public NodePath WorldEnvironmentPath { get; set; } = new("../WorldEnvironment");

    // Leave empty for random time-of-day each run, or set to "morning" / "day" / "evening" / "night".
    [Export]
    public string PresetOverride { get; set; } = string.Empty;

    public string ActivePresetName { get; private set; } = "Day";

    public string ApplyRandomPreset(Node3D? playerNode)
    {
        LightingPreset preset = PickPreset();
        ActivePresetName = preset.DisplayName;

        ApplySun(preset);
        ApplyEnvironment(preset);
        ApplyHeroLight(preset, playerNode);

        if (playerNode != null)
        {
            AtmosphereParticles particles = AtmosphereParticles.AttachTo(playerNode);
            particles.ApplyPreset(preset.Id);
        }

        return ActivePresetName;
    }

    private LightingPreset PickPreset()
    {
        List<LightingPreset> presets = LoadPresets();
        if (presets.Count == 0)
        {
            return new LightingPreset();
        }

        if (!string.IsNullOrWhiteSpace(PresetOverride))
        {
            LightingPreset? match = presets.Find(p =>
                string.Equals(p.Id, PresetOverride.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                return match;
            }
        }

        int index = GD.RandRange(0, presets.Count - 1);
        return presets[index];
    }

    private void ApplySun(LightingPreset preset)
    {
        DirectionalLight3D? sun = GetNodeOrNull<DirectionalLight3D>(SunLightPath);
        if (sun == null)
        {
            return;
        }

        sun.Rotation = new Vector3(
            Mathf.DegToRad(preset.SunPitchDeg),
            Mathf.DegToRad(preset.SunYawDeg),
            0.0f
        );
        sun.LightColor = Color.FromHtml(preset.SunColorHex);
        sun.LightEnergy = preset.SunEnergy;
        sun.ShadowEnabled = true;
        sun.ShadowOpacity = preset.ShadowOpacity;
        sun.ShadowBlur = preset.ShadowBlur;
        sun.DirectionalShadowBlendSplits = true;
        sun.DirectionalShadowMaxDistance = 65.0f;
    }

    private void ApplyEnvironment(LightingPreset preset)
    {
        WorldEnvironment? worldEnv = GetNodeOrNull<WorldEnvironment>(WorldEnvironmentPath);
        Godot.Environment? env = worldEnv?.Environment;
        if (env == null)
        {
            return;
        }

        if (env.Sky?.SkyMaterial is ProceduralSkyMaterial skyMat)
        {
            skyMat.SkyTopColor = Color.FromHtml(preset.SkyTopHex);
            skyMat.SkyHorizonColor = Color.FromHtml(preset.SkyHorizonHex);
            skyMat.GroundBottomColor = Color.FromHtml(preset.GroundBottomHex);
            skyMat.GroundHorizonColor = Color.FromHtml(preset.GroundHorizonHex);
        }

        env.AmbientLightColor = Color.FromHtml(preset.AmbientColorHex);
        env.AmbientLightEnergy = preset.AmbientEnergy;

        env.FogEnabled = true;
        env.FogLightColor = Color.FromHtml(preset.FogColorHex);
        env.FogDensity = preset.FogDensity;
        env.FogDepthBegin = preset.FogBegin;
        env.FogDepthEnd = preset.FogEnd;

        // Soft painterly AgX tonemapping + subtle bloom for loot & trails.
        env.TonemapMode = Godot.Environment.ToneMapper.Agx;
        env.TonemapExposure = preset.Exposure;

        env.AdjustmentEnabled = true;
        env.AdjustmentContrast = preset.Contrast;
        env.AdjustmentSaturation = preset.Saturation;
        env.AdjustmentColorCorrection = BuildSubtleGradingLut(preset);

        env.GlowEnabled = true;
        env.GlowIntensity = preset.GlowIntensity;
        env.GlowStrength = 0.85f;
        env.GlowBloom = 0.16f;
        env.GlowHdrThreshold = 0.88f;
        env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight;
    }

    private static void ApplyHeroLight(LightingPreset preset, Node3D? playerNode)
    {
        if (playerNode == null)
        {
            return;
        }

        OmniLight3D? heroLight = playerNode.GetNodeOrNull<OmniLight3D>("HeroLanternLight");
        if (preset.HeroLightEnergy <= 0.01f)
        {
            if (heroLight != null)
            {
                heroLight.Visible = false;
            }
            return;
        }

        if (heroLight == null)
        {
            heroLight = new OmniLight3D
            {
                Name = "HeroLanternLight",
                Position = new Vector3(0.0f, 2.6f, 0.0f),
                ShadowEnabled = false,
                OmniAttenuation = 1.4f
            };
            playerNode.AddChild(heroLight);
        }

        heroLight.Visible = true;
        heroLight.LightColor = Color.FromHtml(preset.HeroLightColorHex);
        heroLight.LightEnergy = preset.HeroLightEnergy;
        heroLight.OmniRange = preset.HeroLightRange;
    }

    private static GradientTexture1D BuildSubtleGradingLut(LightingPreset preset)
    {
        // Gentle split-tone 1D LUT (no vignette): cool shadow hint, clean neutral midtones, warm highlight hint.
        Color shadowTint = Color.FromHtml(preset.ShadowTintHex);
        Color highlightTint = Color.FromHtml(preset.HighlightTintHex);

        var gradient = new Gradient();
        gradient.SetColor(0, Colors.Black.Lerp(shadowTint, 0.14f));
        gradient.AddPoint(0.45f, new Color(0.45f, 0.45f, 0.45f));
        gradient.SetColor(gradient.GetPointCount() - 1, Colors.White.Lerp(highlightTint, 0.12f));

        return new GradientTexture1D
        {
            Width = 256,
            Gradient = gradient
        };
    }

    private static List<LightingPreset> LoadPresets()
    {
        if (!FileAccess.FileExists(PresetsPath))
        {
            return new List<LightingPreset>();
        }

        using FileAccess? file = FileAccess.Open(PresetsPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            return new List<LightingPreset>();
        }

        try
        {
            var db = JsonSerializer.Deserialize<LightingPresetDatabase>(file.GetAsText());
            return db?.Presets ?? new List<LightingPreset>();
        }
        catch (JsonException ex)
        {
            GD.PushError($"LightingController: failed to parse '{PresetsPath}': {ex.Message}");
            return new List<LightingPreset>();
        }
    }
}
