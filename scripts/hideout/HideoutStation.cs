using System;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public partial class HideoutStation : Node3D
{
    public const uint ClickCollisionLayer = 1u << 3;
    private const string RingShaderPath = "res://assets/shaders/station_ring.gdshader";

    public HideoutStationSpec Spec { get; private set; }
    public Vector3 WorldLabelAnchor => GlobalPosition + new Vector3(0.0f, Spec.LabelHeight, 0.0f);

    private MeshInstance3D _ringMesh = null!;
    private ShaderMaterial? _ringMaterial;
    private MeshInstance3D _beaconDiamond = null!;
    private float _hoverWeight;
    private float _activeWeight;
    private float _visibilityAlpha;
    private bool _isHovered;
    private bool _isActive;
    private bool _interactiveVisible;
    private float _time;

    public static HideoutStation Create(HideoutStationSpec spec)
    {
        var station = new HideoutStation
        {
            Name = $"Station_{spec.Type}",
            Position = spec.Position,
            Spec = spec
        };
        station.BuildInteractionVisuals();
        station.BuildClickHitbox();
        return station;
    }

    public void SetInteractiveVisible(bool visible)
    {
        _interactiveVisible = visible;
    }

    public void SetHovered(bool hovered)
    {
        _isHovered = hovered;
    }

    public void SetActive(bool active)
    {
        _isActive = active;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;

        float targetAlpha = _interactiveVisible ? 1.0f : 0.0f;
        _visibilityAlpha = Mathf.MoveToward(_visibilityAlpha, targetAlpha, dt * 2.4f);

        float targetHover = _interactiveVisible && _isHovered ? 1.0f : 0.0f;
        float targetActive = _interactiveVisible && _isActive ? 1.0f : 0.0f;
        float speed = 1.0f - MathF.Exp(-10.0f * dt);
        _hoverWeight = Mathf.Lerp(_hoverWeight, targetHover, speed);
        _activeWeight = Mathf.Lerp(_activeWeight, targetActive, speed);

        float scaleBoost = 1.0f + _hoverWeight * 0.09f + _activeWeight * 0.06f;
        _ringMesh.Scale = new Vector3(scaleBoost, 1.0f, scaleBoost);
        _ringMesh.Visible = _visibilityAlpha > 0.01f;

        if (_ringMaterial != null)
        {
            _ringMaterial.SetShaderParameter("hover_amount", _hoverWeight);
            _ringMaterial.SetShaderParameter("active_amount", _activeWeight);
            _ringMaterial.SetShaderParameter("visibility_alpha", _visibilityAlpha);
        }

        float highlight = MathF.Max(_hoverWeight, _activeWeight);
        _beaconDiamond.Visible = _visibilityAlpha > 0.05f && highlight > 0.04f;
        if (_beaconDiamond.Visible)
        {
            float bob = MathF.Sin(_time * 4.2f) * 0.14f;
            _beaconDiamond.Position = new Vector3(0.0f, Spec.LabelHeight - 0.55f + bob, 0.0f);
            _beaconDiamond.Rotation = new Vector3(Mathf.DegToRad(45.0f), _time * 2.2f, Mathf.DegToRad(45.0f));
            _beaconDiamond.Scale = Vector3.One * (0.20f + highlight * 0.10f) * _visibilityAlpha;
        }
    }

    private void BuildInteractionVisuals()
    {
        float diameter = Spec.RingRadius * 2.0f;
        Material ringMat;
        Shader? shader = ResourceLoader.Load<Shader>(RingShaderPath);
        if (shader != null)
        {
            _ringMaterial = new ShaderMaterial { Shader = shader };
            _ringMaterial.SetShaderParameter("ring_color", new Color(Spec.AccentColor.R, Spec.AccentColor.G, Spec.AccentColor.B, 0.74f));
            _ringMaterial.SetShaderParameter("hover_amount", 0.0f);
            _ringMaterial.SetShaderParameter("active_amount", 0.0f);
            _ringMaterial.SetShaderParameter("visibility_alpha", 0.0f);
            ringMat = _ringMaterial;
        }
        else
        {
            ringMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(Spec.AccentColor.R, Spec.AccentColor.G, Spec.AccentColor.B, 0.35f)
            };
        }

        _ringMesh = new MeshInstance3D
        {
            Name = "InteractionRing",
            Position = new Vector3(0.0f, 0.045f, 0.0f),
            Mesh = new PlaneMesh { Size = new Vector2(diameter, diameter), Material = ringMat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_ringMesh);

        var beaconMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = Spec.AccentColor,
            EmissionEnabled = true,
            Emission = Spec.AccentColor,
            EmissionEnergyMultiplier = 1.9f
        };

        _beaconDiamond = new MeshInstance3D
        {
            Name = "HoverBeacon",
            Position = new Vector3(0.0f, Spec.LabelHeight - 0.55f, 0.0f),
            Mesh = new BoxMesh { Size = Vector3.One, Material = beaconMat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_beaconDiamond);
    }

    private void BuildClickHitbox()
    {
        var area = new Area3D
        {
            Name = "ClickArea",
            CollisionLayer = ClickCollisionLayer,
            CollisionMask = 0,
            InputRayPickable = true
        };
        area.SetMeta("station", this);
        area.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0.0f, 1.35f, 0.0f),
            Shape = new CylinderShape3D
            {
                Radius = Spec.ClickRadius,
                Height = 2.7f
            }
        });
        AddChild(area);
    }
}
