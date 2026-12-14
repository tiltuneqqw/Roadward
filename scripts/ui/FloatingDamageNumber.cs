using Godot;

namespace LetTheDeadManTalk.UI;

public partial class FloatingDamageNumber : Label3D
{
    private const float LifetimeSeconds = 0.75f;
    private const float RiseSpeed = 1.6f;

    private float _elapsed;
    private Vector3 _driftVelocity;

    public static FloatingDamageNumber Spawn(
        Node parent,
        Vector3 worldPosition,
        int damage,
        bool isCrit = false,
        string? source = null)
    {
        string valueText = isCrit ? $"-{damage}!" : $"-{damage}";
        string displayText = string.IsNullOrEmpty(source) ? valueText : $"{valueText} ({source})";

        var label = new FloatingDamageNumber
        {
            Text = displayText,
            FontSize = isCrit ? 62 : 48,
            OutlineSize = isCrit ? 14 : 12,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Modulate = isCrit
                ? new Color(1.0f, 0.55f, 0.15f, 1.0f)
                : new Color(1.0f, 0.90f, 0.30f, 1.0f),
            OutlineModulate = new Color(0.10f, 0.05f, 0.05f, 1.0f),
            PixelSize = 0.012f
        };

        parent.AddChild(label);
        label.GlobalPosition = worldPosition;
        return label;
    }

    public static FloatingDamageNumber SpawnText(
        Node parent,
        Vector3 worldPosition,
        string text,
        Color color,
        int fontSize = 42)
    {
        var label = new FloatingDamageNumber
        {
            Text = text,
            FontSize = fontSize,
            OutlineSize = 11,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Modulate = color,
            OutlineModulate = new Color(0.08f, 0.05f, 0.06f, 1.0f),
            PixelSize = 0.0115f
        };

        parent.AddChild(label);
        label.GlobalPosition = worldPosition;
        return label;
    }

    public override void _Ready()
    {
        float xJitter = (float)GD.RandRange(-0.45, 0.45);
        float zJitter = (float)GD.RandRange(-0.45, 0.45);
        _driftVelocity = new Vector3(xJitter, RiseSpeed, zJitter);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;

        GlobalPosition += _driftVelocity * dt;
        _driftVelocity.Y = Mathf.Max(0.35f, _driftVelocity.Y - 1.4f * dt);

        float alpha = Mathf.Clamp(1.0f - (_elapsed / LifetimeSeconds), 0.0f, 1.0f);
        Color color = Modulate;
        color.A = alpha;
        Modulate = color;

        Color outline = OutlineModulate;
        outline.A = alpha;
        OutlineModulate = outline;

        if (_elapsed >= LifetimeSeconds)
        {
            QueueFree();
        }
    }
}
