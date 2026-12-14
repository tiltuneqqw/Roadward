using System;
using Godot;

namespace LetTheDeadManTalk.Hideout;

// Region selector hex (aligned with Level/Difficulty hexes). Currently locked to Wildlands.
public partial class ExpeditionRegionHex : Node3D
{
    public const string MetaKey = "region_hex";

    private const float HexRadius = 0.245f;
    private const float HexHeight = 0.090f;
    private const string ForestModelPath = "res://assets/nature/trees_A_medium.gltf";
    private const string RockModelPath = "res://assets/nature/rock_single_A.gltf";

    public string CurrentRegionId { get; private set; } = "wildlands";
    public string CurrentRegionName { get; private set; } = "WILDLANDS";

    private float _baseY;
    private float _liftCurrent;
    private float _clickBounce;
    private bool _isHovered;
    private float _time;

    private MeshInstance3D _highlightRim = null!;
    private StandardMaterial3D _highlightMat = null!;

    public static ExpeditionRegionHex Create(Vector3 localPos)
    {
        var node = new ExpeditionRegionHex
        {
            Name = "ExpeditionRegionHex",
            Position = localPos,
            _baseY = localPos.Y
        };
        node.BuildVisuals();
        node.BuildHitbox();
        return node;
    }

    public void OnClicked()
    {
        // Locked to Wildlands for now; keep subtle tactile feedback on click.
        _clickBounce = 0.030f;
    }

    public void SetHovered(bool hovered)
    {
        _isHovered = hovered;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;

        _clickBounce = Mathf.MoveToward(_clickBounce, 0.0f, dt * 0.22f);
        float targetLift = (_isHovered ? 0.042f : 0.0f) + _clickBounce;
        _liftCurrent = Mathf.Lerp(_liftCurrent, targetLift, 1.0f - MathF.Exp(-14.0f * dt));
        Position = new Vector3(Position.X, _baseY + _liftCurrent, Position.Z);

        _highlightRim.Visible = _isHovered;
        if (_isHovered)
        {
            float pulse = 0.85f + 0.15f * MathF.Sin(_time * 5.0f);
            _highlightMat.EmissionEnergyMultiplier = 1.9f * pulse;
        }
    }

    private void BuildVisuals()
    {
        var baseMat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml("#436B2D"),
            Roughness = 0.82f,
            Metallic = 0.08f
        };
        AddChild(new MeshInstance3D
        {
            Name = "RegionHexPrism",
            Position = new Vector3(0.0f, HexHeight * 0.5f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = HexRadius,
                BottomRadius = HexRadius * 1.05f,
                Height = HexHeight,
                RadialSegments = 6,
                Rings = 1,
                Material = baseMat
            }
        });

        Color accent = Color.FromHtml("#8BE07E");
        _highlightMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(accent.R, accent.G, accent.B, 0.88f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = accent
        };
        _highlightRim = new MeshInstance3D
        {
            Name = "RegionHighlightRim",
            Position = new Vector3(0.0f, HexHeight * 0.45f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = HexRadius * 1.10f,
                BottomRadius = HexRadius * 1.12f,
                Height = HexHeight * 0.75f,
                RadialSegments = 6,
                Rings = 1,
                Material = _highlightMat
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_highlightRim);

        // Mini river strip across the tile.
        var waterMat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml("#3CC4DA"),
            EmissionEnabled = true,
            Emission = Color.FromHtml("#269BB5"),
            EmissionEnergyMultiplier = 0.65f,
            Roughness = 0.18f,
            Metallic = 0.10f
        };
        AddChild(new MeshInstance3D
        {
            Name = "RegionMiniRiver",
            Position = new Vector3(0.0f, HexHeight + 0.002f, -0.02f),
            RotationDegrees = new Vector3(0.0f, 32.0f, 0.0f),
            Mesh = new BoxMesh
            {
                Size = new Vector3(0.068f, 0.006f, HexRadius * 1.62f),
                Material = waterMat
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Mini forest + rock diorama on top of the Wildlands tile.
        SpawnMiniProp(ForestModelPath, "RegionMiniForest", new Vector3(-0.082f, HexHeight, -0.055f), 0.145f, 20.0f);
        SpawnMiniProp(RockModelPath, "RegionMiniRock", new Vector3(0.088f, HexHeight, -0.030f), 0.27f, -35.0f);

        AddChild(new Label3D
        {
            Name = "RegionTitleOnHex",
            Text = CurrentRegionName,
            Position = new Vector3(0.0f, HexHeight + 0.016f, 0.118f),
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            Shaded = false,
            FontSize = 32,
            OutlineSize = 8,
            Modulate = Color.FromHtml("#FFF2C8"),
            OutlineModulate = new Color(0.05f, 0.05f, 0.06f, 0.96f),
            PixelSize = 0.0018f
        });
    }

    private void SpawnMiniProp(string path, string name, Vector3 localPos, float scale, float yawDeg)
    {
        PackedScene? scene = ResourceLoader.Load<PackedScene>(path);
        if (scene?.Instantiate() is not Node3D prop)
        {
            return;
        }

        prop.Name = name;
        prop.Position = localPos;
        prop.RotationDegrees = new Vector3(0.0f, yawDeg, 0.0f);
        prop.Scale = Vector3.One * scale;
        AddChild(prop);
    }

    private void BuildHitbox()
    {
        var area = new Area3D
        {
            Name = "RegionClickArea",
            CollisionLayer = ExpeditionHexBoard.ControlCollisionLayer,
            CollisionMask = 0,
            InputRayPickable = true
        };
        area.SetMeta(MetaKey, this);
        area.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0.0f, 0.16f, 0.0f),
            Shape = new CylinderShape3D
            {
                Radius = HexRadius * 1.12f,
                Height = 0.36f
            }
        });
        AddChild(area);
    }
}
