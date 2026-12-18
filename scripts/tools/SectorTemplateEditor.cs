#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Godot;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk;

[Tool]
public partial class SectorTemplateEditor : Node2D
{
	private int _sectorCount = 9;
	private bool _previewAll = true;
	private float _maxRadius = 2000f;
	private float _ringStep = 50f;
	private float _rayStepDeg = 8f;
	
	[Export]
	public string[] BranchIds { get; set; } =
	{
		"physical_damage",
		"critical_hit",
		"attack_speed",
		"cooldown_recovery",
		"elemental_damage",
		"area_coverage",
		"movement_speed",
		"defense_global",
		"defense_hp"
	};

	private string GetBranchId(int index) =>
		index < BranchIds.Length && !string.IsNullOrWhiteSpace(BranchIds[index])
			? BranchIds[index].Trim().ToLowerInvariant()
			: $"branch_{index + 1}";

	[Export]
	public int SectorCount
	{
		get => _sectorCount;
		set { _sectorCount = Mathf.Clamp(value, 1, 24); QueueRedraw(); }
	}

	[Export]
	public bool PreviewAll
	{
		get => _previewAll;
		set { _previewAll = value; QueueRedraw(); }
	}

	[Export]
	public float MaxRadius
	{
		get => _maxRadius;
		set { _maxRadius = Mathf.Max(200f, value); QueueRedraw(); }
	}

	[Export]
	public float RingStep
	{
		get => _ringStep;
		set { _ringStep = Mathf.Max(10f, value); QueueRedraw(); }
	}

	[Export]
	public float RayStepDeg
	{
		get => _rayStepDeg;
		set { _rayStepDeg = Mathf.Clamp(value, 1f, 60f); QueueRedraw(); }
	}

	[Export] public bool PolarSnap { get; set; } = true;
	[Export] public float LinkSnapDistance { get; set; } = 30f;
	[Export] public string LayoutOutputPath { get; set; } = "res://data/passive_tree_layout.json";

	[Export]
	public bool SnapAllNow
	{
		get => false;
		set
		{
			if (value && Engine.IsEditorHint())
			{
				foreach (var n in GetTemplateNodes()) n.ApplyPolarSnap();
				QueueRedraw();
			}
		}
	}

	[Export]
	public bool ExportNow
	{
		get => false;
		set { if (value && Engine.IsEditorHint()) ExportTree(); }
	}

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint()) QueueRedraw();
	}

	public override void _Draw()
	{
		float stepAngle = 360f / _sectorCount;

		for (float r = _ringStep; r <= _maxRadius; r += _ringStep)
		{
			bool major = Mathf.IsZeroApprox(r % 100f);
			DrawArc(Vector2.Zero, r, 0, Mathf.Tau, 96,
				new Color(1, 1, 1, major ? 0.16f : 0.07f), major ? 1.5f : 1f, true);
		}

		// Промені кратні RayStepDeg відносно 0°, щоб точно збігатися з ApplyPolarSnap().
		int raySteps = Mathf.FloorToInt(60f / _rayStepDeg);
		for (int k = -raySteps; k <= raySteps; k++)
		{
			float deg = k * _rayStepDeg;
			float rad = Mathf.DegToRad(deg - 90f);
			bool isCenter = k == 0;
			DrawLine(Vector2.Zero, new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * _maxRadius,
				isCenter ? new Color(0.4f, 0.9f, 1f, 0.25f) : new Color(1, 1, 1, 0.09f), 1f, true);
		}

		for (int i = 0; i < _sectorCount; i++)
		{
			float rad = Mathf.DegToRad(-60f + i * stepAngle - 90f);
			DrawLine(Vector2.Zero, new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * _maxRadius,
				new Color(1, 0.8f, 0.3f, i <= 1 ? 0.45f : 0.18f), i <= 1 ? 2f : 1f, true);
		}

		var nodes = GetTemplateNodes();
		var edges = CollectEdges(nodes);

		foreach (var (a, b) in edges)
			DrawLine(a.Position, b.Position, new Color(1, 1, 1, 0.85f), 2.5f, true);

		if (!_previewAll) return;

		for (int s = 1; s < _sectorCount; s++)
		{
			float rot = Mathf.DegToRad(s * stepAngle);
			foreach (var n in nodes)
			{
				if (n.Tier == PassiveNodeTier.Origin) continue;
				DrawCircle(n.Position.Rotated(rot), 9f, new Color(0.6f, 0.85f, 1f, 0.25f));
			}
			foreach (var (a, b) in edges)
			{
				Vector2 pa = a.Tier == PassiveNodeTier.Origin ? Vector2.Zero : a.Position.Rotated(rot);
				Vector2 pb = b.Tier == PassiveNodeTier.Origin ? Vector2.Zero : b.Position.Rotated(rot);
				DrawLine(pa, pb, new Color(0.6f, 0.85f, 1f, 0.22f), 1.5f, true);
			}
		}

		// Прев'ю мостів між сусідніми гілками (r1 -> l1)
		foreach (var (rNode, lNode) in CollectBridgePairs(nodes))
		{
			for (int s = 0; s < _sectorCount; s++)
			{
				Vector2 p1 = rNode.Position.Rotated(Mathf.DegToRad(s * stepAngle));
				Vector2 p2 = lNode.Position.Rotated(Mathf.DegToRad(((s + 1) % _sectorCount) * stepAngle));
				DrawLine(p1, p2, new Color(0.35f, 1f, 0.6f, 0.45f), 2f, true);
			}
		}
	}

	private void ExportTree()
	{
		var nodes = GetTemplateNodes();
		var edges = CollectEdges(nodes);
		var origin = nodes.FirstOrDefault(n => n.Tier == PassiveNodeTier.Origin);
		Vector2 originPos = origin?.Position ?? Vector2.Zero;
		float stepAngle = 360f / _sectorCount;

		var exported = new Dictionary<string, ExportNode>
		{
			["origin"] = new ExportNode("origin", "origin", "Origin", 0f, 0f)
		};

		for (int s = 0; s < _sectorCount; s++)
		{
			string sector = GetBranchId(s);
			float baseAngle = s * stepAngle;

			foreach (var n in nodes)
			{
				if (n.Tier == PassiveNodeTier.Origin) continue;
				Vector2 rel = n.Position - originPos;
				float radius = MathF.Round(rel.Length(), 1);
				float angle = MathF.Round(baseAngle + Mathf.RadToDeg(Mathf.Atan2(rel.X, -rel.Y)), 2);
				string id = $"{sector}_{n.Name.ToString().ToLowerInvariant()}";
				exported[id] = new ExportNode(id, sector, n.Tier.ToString(), angle, radius);
			}

			foreach (var (a, b) in edges)
			{
				string idA = a.Tier == PassiveNodeTier.Origin ? "origin" : $"{sector}_{a.Name.ToString().ToLowerInvariant()}";
				string idB = b.Tier == PassiveNodeTier.Origin ? "origin" : $"{sector}_{b.Name.ToString().ToLowerInvariant()}";
				Link(exported, idA, idB);
			}
		}

		foreach (var (rNode, lNode) in CollectBridgePairs(nodes))
		{
			for (int s = 0; s < _sectorCount; s++)
			{
				string cur = GetBranchId(s);
				string next = GetBranchId((s + 1) % _sectorCount);
				Link(exported, $"{cur}_{rNode.Name.ToString().ToLowerInvariant()}",
							   $"{next}_{lNode.Name.ToString().ToLowerInvariant()}");
			}
		}

		var json = JsonSerializer.Serialize(new { schemaVersion = 3, nodes = exported.Values },
			new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
		File.WriteAllText(ProjectSettings.GlobalizePath(LayoutOutputPath), json, Encoding.UTF8);

		GD.Print($"[SectorTemplateEditor] Exported {exported.Count} nodes ({_sectorCount} branches) -> {LayoutOutputPath}");
	}

	private HashSet<(SectorTemplateNode A, SectorTemplateNode B)> CollectEdges(List<SectorTemplateNode> nodes)
	{
		var set = new HashSet<(SectorTemplateNode, SectorTemplateNode)>();
		void Add(SectorTemplateNode a, SectorTemplateNode b)
		{
			if (a == b) return;
			var pair = a.GetInstanceId() < b.GetInstanceId() ? (a, b) : (b, a);
			set.Add(pair);
		}

		foreach (var n in nodes)
			foreach (var t in n.Links)
				if (t != null && IsInstanceValid(t)) Add(n, t);

		foreach (var line in GetChildren().OfType<Line2D>())
		{
			var pts = line.Points;
			for (int i = 0; i < pts.Length - 1; i++)
			{
				var a = FindNearest(nodes, line.Transform * pts[i]);
				var b = FindNearest(nodes, line.Transform * pts[i + 1]);
				if (a != null && b != null) Add(a, b);
			}
		}
		return set;
	}

	private SectorTemplateNode? FindNearest(List<SectorTemplateNode> nodes, Vector2 pos)
	{
		float bestSq = LinkSnapDistance * LinkSnapDistance;
		SectorTemplateNode? best = null;
		foreach (var n in nodes)
		{
			float d = n.Position.DistanceSquaredTo(pos);
			if (d <= bestSq) { bestSq = d; best = n; }
		}
		return best;
	}

	private static List<(SectorTemplateNode R, SectorTemplateNode L)> CollectBridgePairs(List<SectorTemplateNode> nodes)
	{
		var pairs = new List<(SectorTemplateNode, SectorTemplateNode)>();
		foreach (var r in nodes.Where(n => n.BridgeTag.StartsWith("r", StringComparison.OrdinalIgnoreCase)))
		{
			string match = "l" + r.BridgeTag[1..];
			var l = nodes.FirstOrDefault(n => n.BridgeTag.Equals(match, StringComparison.OrdinalIgnoreCase));
			if (l != null) pairs.Add((r, l));
		}
		return pairs;
	}

	private List<SectorTemplateNode> GetTemplateNodes() =>
		GetChildren().OfType<SectorTemplateNode>().ToList();

	private static void Link(Dictionary<string, ExportNode> map, string a, string b)
	{
		if (a == b || !map.ContainsKey(a) || !map.ContainsKey(b)) return;
		if (!map[a].Neighbors.Contains(b)) map[a].Neighbors.Add(b);
		if (!map[b].Neighbors.Contains(a)) map[b].Neighbors.Add(a);
	}

	private sealed record ExportNode(string Id, string Sector, string Tier, float AngleDeg, float Radius)
	{
		public List<string> Neighbors { get; } = new();
	}
}
