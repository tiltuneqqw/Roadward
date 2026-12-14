using Godot;

namespace LetTheDeadManTalk.UI;

public partial class WorldHealthBar : Node3D
{
    private const string ShaderPath = "res://assets/shaders/health_bar_3d.gdshader";
    private const float AspectRatio = 6.0f;

    private ShaderMaterial? _hpMaterial;
    private ShaderMaterial? _veilMaterial;
    private MeshInstance3D? _veilQuad;
    private Label3D _hpLabel = null!;
    private float _barHeight;

    private int _currentHp;
    private int _maxHp;
    private int _currentVeil;
    private int _maxVeil;

    public static WorldHealthBar Create(Vector3 localOffset, float width, Color fillColor, bool includeVeilBar = false)
    {
        float height = width / AspectRatio;
        var root = new WorldHealthBar
        {
            Name = "HealthBar",
            Position = localOffset,
            _barHeight = height
        };

        MeshInstance3D hpQuad = CreateBarQuad("HpQuad", width, height, fillColor, out root._hpMaterial);
        root.AddChild(hpQuad);

        if (includeVeilBar)
        {
            Color veilColor = new(0.42f, 0.84f, 1.0f);
            root._veilQuad = CreateBarQuad("VeilQuad", width, height * 0.78f, veilColor, out root._veilMaterial);
            root._veilQuad.Position = new Vector3(0.0f, height * 0.98f, 0.0f);
            root._veilQuad.Visible = false;
            root.AddChild(root._veilQuad);
        }

        root._hpLabel = new Label3D
        {
            Name = "HpText",
            Position = new Vector3(0.0f, height * 0.5f + 0.18f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 24,
            OutlineSize = 7,
            Modulate = Colors.White,
            OutlineModulate = new Color(0.05f, 0.05f, 0.06f, 0.95f),
            PixelSize = 0.0085f
        };

        root.AddChild(root._hpLabel);
        return root;
    }

    public void SetHealth(int currentHp, int maxHp)
    {
        _currentHp = currentHp;
        _maxHp = maxHp;

        if (_hpMaterial != null)
        {
            float ratio = maxHp > 0 ? Mathf.Clamp((float)currentHp / maxHp, 0.0f, 1.0f) : 0.0f;
            _hpMaterial.SetShaderParameter("fill_ratio", ratio);
        }

        RefreshLabel();
    }

    public void SetPhantomVeil(int currentVeil, int maxVeil)
    {
        _currentVeil = currentVeil;
        _maxVeil = maxVeil;

        bool hasVeil = maxVeil > 0;
        if (_veilQuad != null)
        {
            _veilQuad.Visible = hasVeil;
        }

        if (_veilMaterial != null && hasVeil)
        {
            float ratio = Mathf.Clamp((float)currentVeil / maxVeil, 0.0f, 1.0f);
            _veilMaterial.SetShaderParameter("fill_ratio", ratio);
        }

        float labelY = hasVeil ? _barHeight * 1.45f + 0.18f : _barHeight * 0.5f + 0.18f;
        _hpLabel.Position = new Vector3(0.0f, labelY, 0.0f);
        RefreshLabel();
    }

    private void RefreshLabel()
    {
        _hpLabel.Text = _maxVeil > 0
            ? $"{_currentHp} / {_maxHp} (+{_currentVeil})"
            : $"{_currentHp} / {_maxHp}";
    }

    private static MeshInstance3D CreateBarQuad(
        string name,
        float width,
        float height,
        Color fillColor,
        out ShaderMaterial? material)
    {
        var quad = new MeshInstance3D
        {
            Name = name,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new QuadMesh { Size = new Vector2(width, height) }
        };

        material = null;
        Shader? shader = ResourceLoader.Load<Shader>(ShaderPath);
        if (shader != null)
        {
            material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("fill_color", fillColor);
            material.SetShaderParameter("fill_ratio", 1.0f);
            material.SetShaderParameter("aspect", width / height);
            material.SetShaderParameter("corner_radius", 0.42f);
            material.SetShaderParameter("border_thickness", 0.14f);
            quad.MaterialOverride = material;
        }

        return quad;
    }
}
