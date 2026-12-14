using System;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public partial class HideoutCampfire : Node3D
{
    private const string SoftParticleShaderPath = "res://assets/shaders/soft_particle.gdshader";

    private OmniLight3D _fireLight = null!;
    private MeshInstance3D _outerFlame = null!;
    private MeshInstance3D _midFlame = null!;
    private MeshInstance3D _coreFlame = null!;
    private float _time;

    public static HideoutCampfire Create(Node3D navParent, Vector3 position)
    {
        var fire = new HideoutCampfire
        {
            Name = "Campfire",
            Position = position
        };
        fire.BuildVisuals();
        fire.BuildCollider(navParent, position);
        return fire;
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;

        float flicker = MathF.Sin(_time * 8.3f) * 0.14f
                      + MathF.Sin(_time * 14.7f + 1.2f) * 0.08f
                      + MathF.Cos(_time * 5.1f) * 0.07f;

        _fireLight.LightEnergy = 2.65f + flicker * 1.35f;
        _fireLight.Position = new Vector3(
            MathF.Sin(_time * 6.4f) * 0.06f,
            1.35f + MathF.Sin(_time * 9.2f) * 0.05f,
            MathF.Cos(_time * 5.8f) * 0.06f);

        AnimateFlame(_outerFlame, 1.0f, 1.0f + flicker * 0.35f, _time * 4.5f, 0.06f);
        AnimateFlame(_midFlame, 0.72f, 0.86f - flicker * 0.28f, -_time * 5.8f + 1.1f, 0.05f);
        AnimateFlame(_coreFlame, 0.44f, 0.62f + flicker * 0.22f, _time * 7.2f + 2.4f, 0.03f);
    }

    private static void AnimateFlame(MeshInstance3D flame, float baseXZ, float scaleY, float phase, float tilt)
    {
        float breath = 1.0f + MathF.Sin(phase * 1.7f) * 0.10f;
        flame.Scale = new Vector3(baseXZ * breath, MathF.Max(0.25f, scaleY), baseXZ / breath);
        flame.Rotation = new Vector3(MathF.Sin(phase) * tilt, phase * 0.35f, MathF.Cos(phase * 1.3f) * tilt);
    }

    private void BuildCollider(Node3D navParent, Vector3 position)
    {
        var body = new StaticBody3D
        {
            Name = "CampfireCollider",
            Position = position
        };
        body.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0.0f, 0.9f, 0.0f),
            Shape = new CylinderShape3D
            {
                Radius = HideoutLayout.CampfireColliderRadius,
                Height = 1.8f
            }
        });
        navParent.AddChild(body);
    }

    private void BuildVisuals()
    {
        BuildStoneRing();
        BuildLogsAndEmbers();
        BuildFlames();
        BuildParticles();
        BuildLight();
        BuildSitMat();
    }

    private void BuildStoneRing()
    {
        var stoneMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.40f, 0.38f),
            Roughness = 0.92f
        };

        var ashMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.14f, 0.11f, 0.10f),
            Roughness = 0.98f
        };

        AddChild(new MeshInstance3D
        {
            Name = "AshBed",
            Position = new Vector3(0.0f, 0.03f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = 0.86f,
                BottomRadius = 0.96f,
                Height = 0.06f,
                RadialSegments = 12,
                Material = ashMat
            }
        });

        const int stoneCount = 10;
        for (int i = 0; i < stoneCount; i++)
        {
            float angle = (i / (float)stoneCount) * MathF.Tau + (i % 2 == 0 ? 0.07f : -0.05f);
            float radius = 0.96f + (i % 3) * 0.05f;
            float sx = 0.34f + (i % 2) * 0.07f;
            float sy = 0.24f + ((i + 1) % 3) * 0.05f;
            float sz = 0.28f + (i % 3) * 0.04f;

            AddChild(new MeshInstance3D
            {
                Name = $"FireStone_{i}",
                Position = new Vector3(MathF.Cos(angle) * radius, sy * 0.42f, MathF.Sin(angle) * radius),
                Rotation = new Vector3(0.08f * (i % 2 == 0 ? 1 : -1), -angle, 0.06f),
                Scale = new Vector3(sx, sy, sz),
                Mesh = new SphereMesh { Radius = 0.5f, Height = 1.0f, RadialSegments = 7, Rings = 4, Material = stoneMat }
            });
        }
    }

    private void BuildLogsAndEmbers()
    {
        var logMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.32f, 0.20f, 0.12f),
            Roughness = 0.90f
        };

        const int logCount = 5;
        for (int i = 0; i < logCount; i++)
        {
            float angle = (i / (float)logCount) * MathF.Tau + 0.25f;
            AddChild(new MeshInstance3D
            {
                Name = $"FireLog_{i}",
                Position = new Vector3(MathF.Cos(angle) * 0.26f, 0.24f, MathF.Sin(angle) * 0.26f),
                Rotation = new Vector3(Mathf.DegToRad(56.0f), -angle + MathF.PI * 0.5f, 0.0f),
                Mesh = new CylinderMesh
                {
                    TopRadius = 0.085f,
                    BottomRadius = 0.115f,
                    Height = 0.98f,
                    RadialSegments = 7,
                    Material = logMat
                }
            });
        }

        var emberMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.32f, 0.06f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.38f, 0.08f),
            EmissionEnergyMultiplier = 2.8f,
            Roughness = 0.7f
        };

        AddChild(new MeshInstance3D
        {
            Name = "GlowingEmbers",
            Position = new Vector3(0.0f, 0.09f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = 0.42f,
                BottomRadius = 0.56f,
                Height = 0.14f,
                RadialSegments = 9,
                Material = emberMat
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void BuildFlames()
    {
        _outerFlame = CreateFlameCone("OuterFlame", 0.38f, 1.05f, new Color(1.0f, 0.34f, 0.05f, 0.86f), 2.4f, 0.46f);
        _midFlame = CreateFlameCone("MidFlame", 0.28f, 0.82f, new Color(1.0f, 0.68f, 0.12f, 0.92f), 3.0f, 0.40f);
        _coreFlame = CreateFlameCone("CoreFlame", 0.18f, 0.52f, new Color(1.0f, 0.95f, 0.62f, 0.96f), 3.6f, 0.32f);

        AddChild(_outerFlame);
        AddChild(_midFlame);
        AddChild(_coreFlame);
    }

    private static MeshInstance3D CreateFlameCone(string name, float radius, float height, Color color, float emissionEnergy, float yPos)
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = new Color(color.R, color.G, color.B),
            EmissionEnergyMultiplier = emissionEnergy
        };

        return new MeshInstance3D
        {
            Name = name,
            Position = new Vector3(0.0f, yPos, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = 0.01f,
                BottomRadius = radius,
                Height = height,
                RadialSegments = 7,
                Material = mat
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    private void BuildParticles()
    {
        AddChild(CreateEmitter(
            "FireSparks",
            amount: 26,
            lifetime: 1.9f,
            color: new Color(1.0f, 0.68f, 0.20f, 0.92f),
            emissionBoost: 2.8f,
            size: 0.085f,
            gravity: new Vector3(0.0f, 1.35f, 0.0f),
            boxExtents: new Vector3(0.28f, 0.10f, 0.28f),
            yPos: 0.45f));

        AddChild(CreateEmitter(
            "FireSmoke",
            amount: 14,
            lifetime: 3.1f,
            color: new Color(0.55f, 0.50f, 0.48f, 0.22f),
            emissionBoost: 0.75f,
            size: 0.52f,
            gravity: new Vector3(0.18f, 0.85f, -0.10f),
            boxExtents: new Vector3(0.22f, 0.12f, 0.22f),
            yPos: 1.05f));
    }

    private static GpuParticles3D CreateEmitter(
        string name,
        int amount,
        float lifetime,
        Color color,
        float emissionBoost,
        float size,
        Vector3 gravity,
        Vector3 boxExtents,
        float yPos)
    {
        var proc = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = boxExtents,
            Gravity = gravity,
            InitialVelocityMin = 0.25f,
            InitialVelocityMax = 0.85f,
            Direction = Vector3.Up,
            Spread = 32.0f,
            ScaleMin = 0.55f,
            ScaleMax = 1.25f,
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = 0.45f,
            TurbulenceNoiseScale = 2.6f,
            Color = Colors.White
        };

        var grad = new Gradient();
        grad.SetColor(0, new Color(1.0f, 1.0f, 1.0f, 0.0f));
        grad.AddPoint(0.18f, Colors.White);
        grad.AddPoint(0.70f, Colors.White);
        grad.SetColor(grad.GetPointCount() - 1, new Color(1.0f, 1.0f, 1.0f, 0.0f));
        proc.ColorRamp = new GradientTexture1D { Gradient = grad };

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
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                AlbedoColor = color
            };
        }

        return new GpuParticles3D
        {
            Name = name,
            Position = new Vector3(0.0f, yPos, 0.0f),
            Amount = amount,
            Lifetime = lifetime,
            Preprocess = 2.0,
            Emitting = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ProcessMaterial = proc,
            DrawPass1 = new QuadMesh { Size = new Vector2(size, size), Material = drawMat }
        };
    }

    private void BuildLight()
    {
        _fireLight = new OmniLight3D
        {
            Name = "CampfireLight",
            Position = new Vector3(0.0f, 1.35f, 0.0f),
            LightColor = Color.FromHtml("#FF9A44"),
            LightEnergy = 2.65f,
            OmniRange = 14.5f,
            OmniAttenuation = 1.25f,
            ShadowEnabled = false
        };
        AddChild(_fireLight);
    }

    private void BuildSitMat()
    {
        // Warm woven traveler rug under the hero's sitting spot beside the fire.
        Vector3 localSit = HideoutLayout.HeroSitPosition - Position;
        float yaw = MathF.Atan2(-localSit.X, -localSit.Z);
        var rugMat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml("#7C3A2D"),
            Roughness = 0.94f
        };

        AddChild(new MeshInstance3D
        {
            Name = "CampSitRug",
            Position = new Vector3(localSit.X, 0.025f, localSit.Z),
            Rotation = new Vector3(0.0f, yaw, 0.0f),
            Mesh = new BoxMesh { Size = new Vector3(1.25f, 0.04f, 1.65f), Material = rugMat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
