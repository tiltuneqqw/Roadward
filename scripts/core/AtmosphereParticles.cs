using Godot;

namespace LetTheDeadManTalk.Core;

public partial class AtmosphereParticles : Node3D
{
    private const string SoftParticleShaderPath = "res://assets/shaders/soft_particle.gdshader";

    private GpuParticles3D _primaryParticles = null!;
    private GpuParticles3D _secondaryParticles = null!;

    public static AtmosphereParticles AttachTo(Node3D parent)
    {
        var existing = parent.GetNodeOrNull<AtmosphereParticles>("AtmosphereParticles");
        if (existing != null)
        {
            return existing;
        }

        var node = new AtmosphereParticles
        {
            Name = "AtmosphereParticles",
            Position = new Vector3(0.0f, 3.2f, 0.0f)
        };
        node.BuildNodes();
        parent.AddChild(node);
        return node;
    }

    public void ApplyPreset(string presetId)
    {
        switch (presetId.ToLowerInvariant())
        {
            case "morning":
                ConfigureLayer(_primaryParticles, 125, 7.5f, new Color(1.0f, 0.96f, 0.86f, 0.34f),
                    emissionBoost: 1.05f, size: 0.042f, gravity: new Vector3(0.35f, 0.06f, -0.15f), spread: 2.0f);
                ConfigureLayer(_secondaryParticles, 65, 6.5f, new Color(0.84f, 0.96f, 0.80f, 0.28f),
                    emissionBoost: 0.95f, size: 0.052f, gravity: new Vector3(0.55f, -0.20f, 0.25f), spread: 1.5f);
                break;

            case "evening":
                ConfigureLayer(_primaryParticles, 135, 7.0f, new Color(1.0f, 0.78f, 0.42f, 0.40f),
                    emissionBoost: 1.35f, size: 0.045f, gravity: new Vector3(0.45f, 0.10f, -0.20f), spread: 2.2f);
                ConfigureLayer(_secondaryParticles, 75, 6.0f, new Color(1.0f, 0.58f, 0.26f, 0.36f),
                    emissionBoost: 1.20f, size: 0.055f, gravity: new Vector3(0.65f, -0.24f, 0.15f), spread: 1.8f);
                break;

            case "night":
                // Delicate glowing gold & cyan fireflies.
                ConfigureLayer(_primaryParticles, 110, 6.0f, new Color(0.98f, 0.92f, 0.48f, 0.58f),
                    emissionBoost: 2.1f, size: 0.052f, gravity: new Vector3(0.08f, 0.15f, -0.08f), spread: 3.0f);
                ConfigureLayer(_secondaryParticles, 70, 6.5f, new Color(0.44f, 0.88f, 1.0f, 0.52f),
                    emissionBoost: 1.9f, size: 0.046f, gravity: new Vector3(-0.10f, 0.12f, 0.10f), spread: 2.8f);
                break;

            default: // "day" — fine sunlit pollen + soft drifting leaf specks.
                ConfigureLayer(_primaryParticles, 130, 7.5f, new Color(1.0f, 0.95f, 0.74f, 0.34f),
                    emissionBoost: 1.10f, size: 0.038f, gravity: new Vector3(0.45f, 0.05f, -0.20f), spread: 2.0f);
                ConfigureLayer(_secondaryParticles, 65, 6.8f, new Color(0.58f, 0.80f, 0.36f, 0.36f),
                    emissionBoost: 0.95f, size: 0.058f, gravity: new Vector3(0.75f, -0.32f, 0.30f), spread: 1.6f);
                break;
        }
    }

    private void BuildNodes()
    {
        _primaryParticles = CreateEmitter("PrimaryMotes");
        _secondaryParticles = CreateEmitter("SecondaryAccents");
        AddChild(_primaryParticles);
        AddChild(_secondaryParticles);
    }

    private static GpuParticles3D CreateEmitter(string name)
    {
        return new GpuParticles3D
        {
            Name = name,
            Emitting = true,
            Preprocess = 4.0,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-24, -6, -24), new Vector3(48, 14, 48))
        };
    }

    private static void ConfigureLayer(
        GpuParticles3D emitter,
        int amount,
        float lifetime,
        Color color,
        float emissionBoost,
        float size,
        Vector3 gravity,
        float spread)
    {
        var procMat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(17.5f, 3.4f, 17.5f),
            Gravity = gravity,
            InitialVelocityMin = 0.12f,
            InitialVelocityMax = 0.48f,
            Direction = new Vector3(1.0f, 0.2f, -0.5f),
            Spread = 180.0f,
            DampingMin = 0.25f,
            DampingMax = 0.6f,
            ScaleMin = 0.60f,
            ScaleMax = 1.35f,
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = spread * 0.22f,
            TurbulenceNoiseScale = 2.8f,
            Color = Colors.White
        };

        var alphaCurve = new Gradient();
        alphaCurve.SetColor(0, new Color(1.0f, 1.0f, 1.0f, 0.0f));
        alphaCurve.AddPoint(0.22f, Colors.White);
        alphaCurve.AddPoint(0.76f, Colors.White);
        alphaCurve.SetColor(alphaCurve.GetPointCount() - 1, new Color(1.0f, 1.0f, 1.0f, 0.0f));
        procMat.ColorRamp = new GradientTexture1D { Gradient = alphaCurve };

        Material drawMat;
        Shader? softShader = ResourceLoader.Load<Shader>(SoftParticleShaderPath);
        if (softShader != null)
        {
            var shaderMat = new ShaderMaterial { Shader = softShader };
            shaderMat.SetShaderParameter("tint_color", color);
            shaderMat.SetShaderParameter("emission_boost", emissionBoost);
            drawMat = shaderMat;
        }
        else
        {
            drawMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                VertexColorUseAsAlbedo = true,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                AlbedoColor = color
            };
        }

        emitter.Amount = amount;
        emitter.Lifetime = lifetime;
        emitter.ProcessMaterial = procMat;
        emitter.DrawPass1 = new QuadMesh { Size = new Vector2(size, size), Material = drawMat };
        emitter.Emitting = true;
    }
}
