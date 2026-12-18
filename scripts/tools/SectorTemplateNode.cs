#nullable enable
using Godot;
using Godot.Collections;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk;

[Tool]
public partial class SectorTemplateNode : Node2D
{
	private PassiveNodeTier _tier = PassiveNodeTier.Minor;
	private Array<SectorTemplateNode> _links = new();

	[Export]
	public PassiveNodeTier Tier
	{
		get => _tier;
		set { _tier = value; QueueRedraw(); NotifyParent(); }
	}

	// Опційно: "l1" / "r1", "l2" / "r2" для мостів між сусідніми секторами
	[Export] public string BridgeTag { get; set; } = string.Empty;

	[Export]
	public Array<SectorTemplateNode> Links
	{
		get => _links;
		set { _links = value ?? new(); NotifyParent(); }
	}
	
	private bool _isSnapping;

	public override void _Notification(int what)
	{
		if (what == NotificationTransformChanged)
		{
			if (Engine.IsEditorHint() && !_isSnapping)
				ApplyPolarSnap();
			NotifyParent();
		}
	}

	public void ApplyPolarSnap()
	{
		if (_tier == PassiveNodeTier.Origin) return;
		var editor = GetParent<SectorTemplateEditor>();
		if (editor == null || !editor.PolarSnap) return;

		float radius = Position.Length();
		float angleDeg = Mathf.RadToDeg(Mathf.Atan2(Position.X, -Position.Y));

		float snappedR = Mathf.Max(editor.RingStep, Mathf.Round(radius / editor.RingStep) * editor.RingStep);
		float snappedDeg = Mathf.Clamp(
			Mathf.Round(angleDeg / editor.RayStepDeg) * editor.RayStepDeg,
			-60f, 60f);

		float rad = Mathf.DegToRad(snappedDeg - 90f);
		Vector2 snappedPos = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * snappedR;

		if (Position.DistanceSquaredTo(snappedPos) > 0.01f)
		{
			_isSnapping = true;
			Position = snappedPos;
			_isSnapping = false;
		}
	}

	public override void _EnterTree() => SetNotifyTransform(true);

	public override void _Draw()
	{
		float r = _tier switch
		{
			PassiveNodeTier.Origin => 28f,
			PassiveNodeTier.Core => 24f,
			PassiveNodeTier.Crucial => 20f,
			PassiveNodeTier.Major => 16f,
			_ => 12f
		};

		Color col = _tier switch
		{
			PassiveNodeTier.Origin => Colors.White,
			PassiveNodeTier.Core => new Color("#FFD166"),
			PassiveNodeTier.Crucial => new Color("#C77DFF"),
			PassiveNodeTier.Major => new Color("#4EA8DE"),
			_ => new Color("#ADB5BD")
		};

		DrawCircle(Vector2.Zero, r, col);
		DrawArc(Vector2.Zero, r, 0, Mathf.Tau, 24, Colors.Black, 2f, true);
	}

	private void NotifyParent() => GetParent<SectorTemplateEditor>()?.QueueRedraw();
}
