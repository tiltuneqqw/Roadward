using System;
using Godot;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Hideout;

public partial class ExpeditionLevelHex : Node3D
{
    private const float HexRadius = 0.245f;
    private const float HexHeight = 0.090f;
    private const string KeyModelPath = "res://assets/inner/key.gltf";

    public int BiomeMinLevel { get; private set; } = 1;
    public int BiomeMaxLevel { get; private set; } = 5;
    public int CurrentLevel { get; private set; } = 1;
    public int MaxUnlockedLevel => Math.Max(1, PlayerProfileService.Profile.MaxUnlockedLevel);
    public bool IsUnlocked => CurrentLevel <= MaxUnlockedLevel;

    private float _baseY;
    private float _liftCurrent;
    private float _clickBounce;
    private bool _isHovered;
    private float _time;

    private StandardMaterial3D _baseMat = null!;
    private MeshInstance3D _highlightRim = null!;
    private StandardMaterial3D _highlightMat = null!;
    private Label3D _levelLabel = null!;
    private Label3D _statusLabel = null!;
    private Node3D? _lockedKeyModel;

    public static ExpeditionLevelHex Create(Vector3 localPos)
    {
        var node = new ExpeditionLevelHex
        {
            Name = "ExpeditionLevelHex",
            Position = localPos,
            _baseY = localPos.Y
        };
        node.BuildVisuals();
        node.BuildHitbox();
        node.ApplyLevelVisuals();
        return node;
    }

    public void ConfigureForBiome(int minLevel, int maxLevel, bool resetToHighestUnlocked = true)
    {
        BiomeMinLevel = Math.Max(1, minLevel);
        BiomeMaxLevel = Math.Max(BiomeMinLevel, maxLevel);

        if (resetToHighestUnlocked)
        {
            int unlocked = MaxUnlockedLevel;
            CurrentLevel = unlocked >= BiomeMinLevel
                ? Math.Clamp(unlocked, BiomeMinLevel, BiomeMaxLevel)
                : BiomeMinLevel;
        }
        else
        {
            CurrentLevel = Math.Clamp(CurrentLevel, BiomeMinLevel, BiomeMaxLevel);
        }

        ApplyLevelVisuals();
    }

    public void AdjustLevel(int delta)
    {
        int next = Mathf.Clamp(CurrentLevel + delta, BiomeMinLevel, BiomeMaxLevel);
        if (next == CurrentLevel)
        {
            return;
        }

        CurrentLevel = next;
        _clickBounce = 0.042f;
        ApplyLevelVisuals();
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

        bool showRim = _isHovered || !IsUnlocked;
        _highlightRim.Visible = showRim;
        if (showRim)
        {
            float pulse = 0.85f + 0.15f * MathF.Sin(_time * 5.0f);
            _highlightMat.EmissionEnergyMultiplier = (_isHovered ? 2.0f : 1.35f) * pulse;
        }

        if (_lockedKeyModel != null && _lockedKeyModel.Visible)
        {
            _lockedKeyModel.Rotation = new Vector3(Mathf.DegToRad(20.0f), _time * 1.5f, 0.0f);
        }
    }

    private void ApplyLevelVisuals()
    {
        bool unlocked = IsUnlocked;
        Color accent = unlocked ? Color.FromHtml("#F5CB64") : Color.FromHtml("#F04E4E");

        _baseMat.AlbedoColor = unlocked ? Color.FromHtml("#4A4438") : Color.FromHtml("#572222");
        _highlightMat.AlbedoColor = new Color(accent.R, accent.G, accent.B, 0.88f);
        _highlightMat.Emission = accent;

        _levelLabel.Text = $"LV. {CurrentLevel}";
        _levelLabel.Modulate = unlocked ? Color.FromHtml("#FFF2C8") : Color.FromHtml("#FF7A7A");

        _statusLabel.Text = unlocked ? "OPEN" : "LOCKED";
        _statusLabel.Modulate = unlocked ? Color.FromHtml("#9CE49A") : Color.FromHtml("#FF6868");

        if (_lockedKeyModel != null)
        {
            _lockedKeyModel.Visible = !unlocked;
        }
    }

    private void BuildVisuals()
    {
        _baseMat = new StandardMaterial3D { Roughness = 0.78f, Metallic = 0.15f };
        AddChild(new MeshInstance3D
        {
            Name = "LevelHexPrism",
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
            Name = "LevelHighlightRim",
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

        PackedScene? keyScene = ResourceLoader.Load<PackedScene>(KeyModelPath);
        if (keyScene?.Instantiate() is Node3D keyNode)
        {
            keyNode.Name = "LockedKeyIcon";
            keyNode.Position = new Vector3(0.0f, HexHeight + 0.045f, -0.125f);
            keyNode.Scale = Vector3.One * 0.18f;
            keyNode.Visible = false;
            AddChild(keyNode);
            _lockedKeyModel = keyNode;
        }

        _levelLabel = new Label3D
        {
            Name = "LevelNumberOnHex",
            Position = new Vector3(0.0f, HexHeight + 0.008f, 0.005f),
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            Shaded = false,
            FontSize = 54,
            OutlineSize = 10,
            OutlineModulate = new Color(0.05f, 0.05f, 0.06f, 0.96f),
            PixelSize = 0.0022f
        };
        AddChild(_levelLabel);

        _statusLabel = new Label3D
        {
            Name = "LevelStatusOnHex",
            Position = new Vector3(0.0f, HexHeight + 0.008f, 0.112f),
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            Shaded = false,
            FontSize = 26,
            OutlineSize = 7,
            OutlineModulate = new Color(0.05f, 0.05f, 0.06f, 0.96f),
            PixelSize = 0.0019f
        };
        AddChild(_statusLabel);
    }

    private void BuildHitbox()
    {
        var area = new Area3D
        {
            Name = "LevelClickArea",
            CollisionLayer = ExpeditionHexBoard.ControlCollisionLayer,
            CollisionMask = 0,
            InputRayPickable = true
        };
        area.SetMeta("level_hex", this);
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
