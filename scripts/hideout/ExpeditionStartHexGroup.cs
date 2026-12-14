using System;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public partial class ExpeditionStartHexGroup : Node3D
{
    private const float HexRadius = 0.155f;
    private const float HexHeight = 0.092f;
    private const float HexSpacingX = 0.278f;

    private float _baseY;
    private float _liftCurrent;
    private bool _isHovered;
    private bool _isEnabled = true;
    private float _time;

    private StandardMaterial3D _baseMat = null!;
    private StandardMaterial3D _highlightMat = null!;
    private readonly MeshInstance3D[] _rims = new MeshInstance3D[3];
    private Label3D _label = null!;

    public static ExpeditionStartHexGroup Create(Vector3 localPos)
    {
        var node = new ExpeditionStartHexGroup
        {
            Name = "ExpeditionStartHexGroup",
            Position = localPos,
            _baseY = localPos.Y
        };
        node.BuildVisuals();
        node.BuildHitbox();
        node.ApplyStateVisuals();
        return node;
    }

    public void SetEnabled(bool enabled)
    {
        if (_isEnabled == enabled)
        {
            return;
        }

        _isEnabled = enabled;
        ApplyStateVisuals();
    }

    public void SetHovered(bool hovered)
    {
        _isHovered = hovered;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;

        float targetLift = _isEnabled && _isHovered ? 0.046f : 0.0f;
        _liftCurrent = Mathf.Lerp(_liftCurrent, targetLift, 1.0f - MathF.Exp(-14.0f * dt));
        Position = new Vector3(Position.X, _baseY + _liftCurrent, Position.Z);

        bool showRim = _isEnabled && _isHovered;
        float pulse = 0.85f + 0.15f * MathF.Sin(_time * 5.2f);
        _highlightMat.EmissionEnergyMultiplier = 2.2f * pulse;
        for (int i = 0; i < _rims.Length; i++)
        {
            _rims[i].Visible = showRim;
        }
    }

    private void ApplyStateVisuals()
    {
        if (_isEnabled)
        {
            _baseMat.AlbedoColor = Color.FromHtml("#1B5A6E");
            _highlightMat.AlbedoColor = new Color(0.32f, 0.92f, 1.0f, 0.92f);
            _highlightMat.Emission = Color.FromHtml("#52EAFF");
            _label.Text = "START";
            _label.Modulate = Color.FromHtml("#FFF7DF");
        }
        else
        {
            _baseMat.AlbedoColor = Color.FromHtml("#4A2626");
            _label.Text = "LOCKED";
            _label.Modulate = Color.FromHtml("#FF7676");
        }
    }

    private void BuildVisuals()
    {
        _baseMat = new StandardMaterial3D { Roughness = 0.68f, Metallic = 0.20f };
        _highlightMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true
        };

        for (int i = 0; i < 3; i++)
        {
            float x = (i - 1) * HexSpacingX;

            AddChild(new MeshInstance3D
            {
                Name = $"StartHex_{i}",
                Position = new Vector3(x, HexHeight * 0.5f, 0.0f),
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

            var rim = new MeshInstance3D
            {
                Name = $"StartRim_{i}",
                Position = new Vector3(x, HexHeight * 0.45f, 0.0f),
                Mesh = new CylinderMesh
                {
                    TopRadius = HexRadius * 1.11f,
                    BottomRadius = HexRadius * 1.13f,
                    Height = HexHeight * 0.75f,
                    RadialSegments = 6,
                    Rings = 1,
                    Material = _highlightMat
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            AddChild(rim);
            _rims[i] = rim;
        }

        _label = new Label3D
        {
            Name = "StartLabelOnHex",
            Position = new Vector3(0.0f, HexHeight + 0.010f, 0.0f),
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            Shaded = false,
            FontSize = 60,
            OutlineSize = 11,
            OutlineModulate = new Color(0.04f, 0.06f, 0.08f, 0.96f),
            PixelSize = 0.0024f
        };
        AddChild(_label);
    }

    private void BuildHitbox()
    {
        var area = new Area3D
        {
            Name = "StartClickArea",
            CollisionLayer = ExpeditionHexBoard.ControlCollisionLayer,
            CollisionMask = 0,
            InputRayPickable = true
        };
        area.SetMeta("start_hex", this);

        for (int i = 0; i < 3; i++)
        {
            float x = (i - 1) * HexSpacingX;
            area.AddChild(new CollisionShape3D
            {
                Position = new Vector3(x, 0.14f, 0.0f),
                Shape = new CylinderShape3D
                {
                    Radius = HexRadius * 1.08f,
                    Height = 0.30f
                }
            });
        }

        AddChild(area);
    }
}
