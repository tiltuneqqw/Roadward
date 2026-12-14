using System;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public readonly record struct ExpeditionDifficultyTier(
    string DisplayName,
    float Difficulty,
    float RewardMultiplier,
    string ModelPath,
    Color AccentColor
);

public partial class ExpeditionDifficultyHex : Node3D
{
    private const float HexRadius = 0.245f;
    private const float HexHeight = 0.090f;

    private static readonly ExpeditionDifficultyTier[] Tiers =
    {
        new("EASY",   1.0f, 1.0f, "res://assets/inner/sword_shield_broken.gltf", Color.FromHtml("#7CE07E")),
        new("MEDIUM", 2.5f, 1.5f, "res://assets/inner/sword_shield.gltf",        Color.FromHtml("#6EC8F8")),
        new("HARD",   5.0f, 2.0f, "res://assets/inner/sword_shield_gold.gltf",   Color.FromHtml("#FFD254"))
    };

    public ExpeditionDifficultyTier CurrentTier => Tiers[_tierIndex];

    private int _tierIndex;
    private float _baseY;
    private float _liftCurrent;
    private float _clickBounce;
    private bool _isHovered;
    private float _time;

    private Node3D[] _tierModels = Array.Empty<Node3D>();
    private StandardMaterial3D _baseMat = null!;
    private MeshInstance3D _highlightRim = null!;
    private StandardMaterial3D _highlightMat = null!;
    private Label3D _statsLabel = null!;

    public static ExpeditionDifficultyHex Create(Vector3 localPos)
    {
        var node = new ExpeditionDifficultyHex
        {
            Name = "ExpeditionDifficultyHex",
            Position = localPos,
            _baseY = localPos.Y
        };
        node.BuildVisuals();
        node.BuildHitbox();
        node.ApplyTierVisuals();
        return node;
    }

    public void Cycle(int step)
    {
        int count = Tiers.Length;
        _tierIndex = ((_tierIndex + step) % count + count) % count;
        _clickBounce = 0.042f;
        ApplyTierVisuals();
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

    private void ApplyTierVisuals()
    {
        ExpeditionDifficultyTier tier = CurrentTier;
        for (int i = 0; i < _tierModels.Length; i++)
        {
            if (_tierModels[i] != null)
            {
                _tierModels[i].Visible = i == _tierIndex;
            }
        }

        _baseMat.AlbedoColor = tier.AccentColor.Darkened(0.62f);
        _highlightMat.AlbedoColor = new Color(tier.AccentColor.R, tier.AccentColor.G, tier.AccentColor.B, 0.88f);
        _highlightMat.Emission = tier.AccentColor;

        _statsLabel.Text = $"x{tier.Difficulty:0.#} | Loot x{tier.RewardMultiplier:0.#}";
        _statsLabel.Modulate = tier.AccentColor;
    }

    private void BuildVisuals()
    {
        _baseMat = new StandardMaterial3D { Roughness = 0.74f, Metallic = 0.18f };
        AddChild(new MeshInstance3D
        {
            Name = "DiffHexPrism",
            Position = new Vector3(0.0f, HexHeight * 0.5f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = HexRadius,
                BottomRadius = HexRadius * 1.05f,
                Height = HexHeight,
                RadialSegments = 6,
                Rings = 1,
                Material = _baseMat
            }
        });

        _highlightMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true
        };
        _highlightRim = new MeshInstance3D
        {
            Name = "DiffHighlightRim",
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

        _tierModels = new Node3D[Tiers.Length];
        for (int i = 0; i < Tiers.Length; i++)
        {
            PackedScene? scene = ResourceLoader.Load<PackedScene>(Tiers[i].ModelPath);
            if (scene?.Instantiate() is not Node3D model)
            {
                continue;
            }

            model.Name = $"DiffModel_{Tiers[i].DisplayName}";
            // Lay flat on top of the hex (half thickness ~0.17 * 0.145 = 0.025) so it never clips into the tile.
            model.Position = new Vector3(0.0f, HexHeight + 0.032f, -0.025f);
            model.RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f);
            model.Scale = Vector3.One * 0.145f;
            AddChild(model);
            _tierModels[i] = model;
        }

        _statsLabel = new Label3D
        {
            Name = "DiffStatsOnHex",
            Position = new Vector3(0.0f, HexHeight + 0.008f, 0.135f),
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            Shaded = false,
            FontSize = 26,
            OutlineSize = 7,
            OutlineModulate = new Color(0.05f, 0.05f, 0.06f, 0.96f),
            PixelSize = 0.0018f
        };
        AddChild(_statsLabel);
    }

    private void BuildHitbox()
    {
        var area = new Area3D
        {
            Name = "DiffClickArea",
            CollisionLayer = ExpeditionHexBoard.ControlCollisionLayer,
            CollisionMask = 0,
            InputRayPickable = true
        };
        area.SetMeta("difficulty_hex", this);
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
