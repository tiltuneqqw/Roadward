using System;
using Godot;

namespace LetTheDeadManTalk.Hideout;

// Side "<" / ">" hex button next to the 19-tile hive to cycle expedition biomes.
public partial class ExpeditionArrowHex : Node3D
{
    public const string MetaKey = "arrow_hex";

    private static readonly Color BaseColor = Color.FromHtml("#37302A");
    private static readonly Color HoverBaseColor = Color.FromHtml("#4B4138");
    private static readonly Color GlyphIdleColor = Color.FromHtml("#F5D88B");
    private static readonly Color GlyphHoverColor = Color.FromHtml("#FFF4C6");
    private static readonly Color AccentColor = Color.FromHtml("#F5CB64");

    // -1 = previous ("<"), +1 = next (">").
    public int Direction { get; private set; }

    private float _baseY;
    private float _liftCurrent;
    private float _clickBounce;
    private bool _isHovered;
    private float _time;

    private StandardMaterial3D _baseMat = null!;
    private MeshInstance3D _highlightRim = null!;
    private StandardMaterial3D _highlightMat = null!;
    private Label3D _glyphLabel = null!;

    public static ExpeditionArrowHex Create(Vector3 localPos, int direction)
    {
        var node = new ExpeditionArrowHex
        {
            Name = direction < 0 ? "ExpeditionArrowHexPrev" : "ExpeditionArrowHexNext",
            Position = localPos,
            _baseY = localPos.Y,
            Direction = direction < 0 ? -1 : 1
        };
        node.BuildVisuals();
        node.BuildHitbox();
        return node;
    }

    public void SetHovered(bool hovered)
    {
        if (_isHovered == hovered)
        {
            return;
        }

        _isHovered = hovered;
        _baseMat.AlbedoColor = hovered ? HoverBaseColor : BaseColor;
        _glyphLabel.Modulate = hovered ? GlyphHoverColor : GlyphIdleColor;
        _highlightRim.Visible = hovered;
    }

    public void PlayClickBounce()
    {
        _clickBounce = 0.048f;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;

        _clickBounce = Mathf.MoveToward(_clickBounce, 0.0f, dt * 0.24f);
        float targetLift = (_isHovered ? 0.048f : 0.0f) + _clickBounce;
        _liftCurrent = Mathf.Lerp(_liftCurrent, targetLift, 1.0f - MathF.Exp(-14.0f * dt));
        Position = new Vector3(Position.X, _baseY + _liftCurrent, Position.Z);

        if (_highlightRim.Visible)
        {
            float pulse = 0.85f + 0.15f * MathF.Sin(_time * 5.0f);
            _highlightMat.EmissionEnergyMultiplier = 2.0f * pulse;
        }
    }

    private void BuildVisuals()
    {
        float radius = ExpeditionHexTile.TileRadius;
        float height = ExpeditionHexTile.TileHeight;

        _baseMat = new StandardMaterial3D
        {
            AlbedoColor = BaseColor,
            Roughness = 0.80f,
            Metallic = 0.15f
        };

        AddChild(new MeshInstance3D
        {
            Name = "ArrowHexPrism",
            Position = new Vector3(0.0f, height * 0.5f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = radius,
                BottomRadius = radius * 1.03f,
                Height = height,
                RadialSegments = 6,
                Rings = 1,
                Material = _baseMat
            }
        });

        _highlightMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.88f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = AccentColor
        };
        _highlightRim = new MeshInstance3D
        {
            Name = "ArrowHighlightRim",
            Position = new Vector3(0.0f, height * 0.45f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = radius * 1.10f,
                BottomRadius = radius * 1.12f,
                Height = height * 0.75f,
                RadialSegments = 6,
                Rings = 1,
                Material = _highlightMat
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_highlightRim);

        _glyphLabel = new Label3D
        {
            Name = "ArrowGlyph",
            Text = Direction < 0 ? "<" : ">",
            Position = new Vector3(0.0f, height + 0.008f, 0.0f),
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            Shaded = false,
            FontSize = 96,
            OutlineSize = 14,
            Modulate = GlyphIdleColor,
            OutlineModulate = new Color(0.05f, 0.04f, 0.03f, 0.96f),
            PixelSize = 0.0030f
        };
        AddChild(_glyphLabel);
    }

    private void BuildHitbox()
    {
        var area = new Area3D
        {
            Name = "ArrowClickArea",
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
                Radius = ExpeditionHexTile.TileRadius * 1.12f,
                Height = 0.36f
            }
        });
        AddChild(area);
    }
}
