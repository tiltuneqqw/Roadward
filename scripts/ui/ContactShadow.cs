using Godot;

namespace LetTheDeadManTalk.UI;

public partial class ContactShadow : MeshInstance3D
{
    private const string ShaderPath = "res://assets/shaders/contact_shadow.gdshader";
    private const float GroundY = 0.025f;

    private ShaderMaterial? _material;
    private float _baseDiameter = 1.35f;

    public static ContactShadow Create(float diameter)
    {
        var shadow = new ContactShadow
        {
            Name = "ContactShadow",
            Position = new Vector3(0.0f, GroundY, 0.0f),
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            CastShadow = ShadowCastingSetting.Off,
            _baseDiameter = diameter,
            Mesh = new QuadMesh { Size = new Vector2(diameter, diameter) }
        };

        Shader? shader = ResourceLoader.Load<Shader>(ShaderPath);
        if (shader != null)
        {
            shadow._material = new ShaderMaterial { Shader = shader };
            shadow.MaterialOverride = shadow._material;
        }

        return shadow;
    }

    public override void _Process(double delta)
    {
        if (GetParent() is not Node3D parent)
        {
            return;
        }

        float height = Mathf.Max(0.0f, parent.GlobalPosition.Y);
        // Keep shadow grounded on the floor even when the hero jumps during Leap.
        Position = new Vector3(0.0f, GroundY - height, 0.0f);

        float factor = 1.0f / (1.0f + height * 0.45f);
        Scale = Vector3.One * Mathf.Lerp(0.65f, 1.0f, factor);
        _material?.SetShaderParameter("opacity_scale", factor);
    }
}
