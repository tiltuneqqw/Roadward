using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public partial class ExpeditionHexBoard : Node3D
{
	public const uint ControlCollisionLayer = 1u << 5;

	private const int HiveRadius = 2; // 1 + 6 + 12 = 19 biome tiles.
	private const float HexStep = 0.222f;
	private const float HiveScale = 0.70f;
	private static readonly Color BiomeLabelColor = Color.FromHtml("#F5D88B");
	private static readonly Color BiomeLabelOutline = new(0.05f, 0.04f, 0.03f, 0.96f);

	// Remember last selected biome within the game session across Hideout <-> Map transitions.
	private static string? _lastSelectedBiomeId;

	private readonly List<ExpeditionHexTile> _tiles = new(19);
	private ExpeditionBoardContentGenerator _contentGen = null!;
	private HexTileFlipAnimator _flipAnimator = null!;
	private Label3D _biomeLabel = null!;
	private StandardMaterial3D _biomePlateMat = null!;
	private string _pendingBiomeDisplayName = string.Empty;
	private Color _pendingBiomePlateColor;
	private int _queuedDirection;

	public ExpeditionDifficultyHex? DifficultyHex { get; set; }
	public ExpeditionLevelHex? LevelHex { get; set; }
	public ExpeditionRegionHex? RegionHex { get; set; }
	public ExpeditionStartHexGroup? StartHexGroup { get; set; }
	public ExpeditionArrowHex? PrevArrowHex { get; private set; }
	public ExpeditionArrowHex? NextArrowHex { get; private set; }

	public int SelectedBiomeIndex { get; private set; }
	public string SelectedBiomeId => CurrentBiome?.Id ?? "meadow";
	public string SelectedBiomeDisplayName => CurrentBiome?.DisplayName ?? "Sunlit Meadow";
	public int SelectedBiomeMinLevel => CurrentBiome?.MinLevel ?? 1;
	public int SelectedBiomeMaxLevel => CurrentBiome?.MaxLevel ?? 5;
	public bool IsAnimating => _flipAnimator.IsAnimating;

	public event Action<string>? BiomeChanged;

	private ExpeditionBoardBiomeConfig? CurrentBiome =>
		_contentGen.EnabledBiomes.Count > 0 ? _contentGen.EnabledBiomes[SelectedBiomeIndex] : null;

	public static ExpeditionHexBoard Create(Vector3 localPosition)
	{
		var board = new ExpeditionHexBoard
		{
			Name = "ExpeditionHexBoard",
			Position = localPosition,
			Scale = Vector3.One * HiveScale
		};
		board.InitializeBoard();
		return board;
	}

	public void CycleBiome(int direction)
	{
		int count = _contentGen.EnabledBiomes.Count;
		if (count <= 1)
		{
			return;
		}

		int dir = direction < 0 ? -1 : 1;
		if (dir < 0)
		{
			PrevArrowHex?.PlayClickBounce();
		}
		else
		{
			NextArrowHex?.PlayClickBounce();
		}

		if (_flipAnimator.IsAnimating)
		{
			_queuedDirection = dir;
			return;
		}

		StartBiomeTransition(dir);
	}

	public override void _Process(double delta)
	{
		if (!_flipAnimator.IsAnimating)
		{
			return;
		}

		// Smooth fade out -> swap at wave midpoint -> fade back in for the biome title.
		float p = _flipAnimator.WaveProgress;
		float alpha = MathF.Abs(p - 0.5f) * 2.0f;
		SetBiomeLabelAlpha(Mathf.Clamp(alpha, 0.0f, 1.0f));
	}

	private void InitializeBoard()
	{
		_contentGen = new ExpeditionBoardContentGenerator();
		SelectedBiomeIndex = ResolveInitialBiomeIndex();

		_flipAnimator = new HexTileFlipAnimator { Name = "HexTileFlipAnimator" };
		_flipAnimator.MidpointReached += OnWaveMidpointReached;
		_flipAnimator.WaveCompleted += OnWaveCompleted;
		AddChild(_flipAnimator);

		BuildHive();
		BuildSideArrows();
		BuildBiomeNameplate();
	}

	private int ResolveInitialBiomeIndex()
	{
		IReadOnlyList<ExpeditionBoardBiomeConfig> biomes = _contentGen.EnabledBiomes;
		if (biomes.Count == 0)
		{
			return 0;
		}

		if (!string.IsNullOrWhiteSpace(_lastSelectedBiomeId))
		{
			for (int i = 0; i < biomes.Count; i++)
			{
				if (string.Equals(biomes[i].Id, _lastSelectedBiomeId, StringComparison.OrdinalIgnoreCase))
				{
					return i;
				}
			}
		}

		_lastSelectedBiomeId = biomes[0].Id;
		return 0;
	}

	private void StartBiomeTransition(int dir)
	{
		int count = _contentGen.EnabledBiomes.Count;
		SelectedBiomeIndex = (SelectedBiomeIndex + dir + count) % count;

		ExpeditionBoardBiomeConfig nextBiome = _contentGen.EnabledBiomes[SelectedBiomeIndex];
		_lastSelectedBiomeId = nextBiome.Id;
		_pendingBiomeDisplayName = nextBiome.DisplayName.ToUpperInvariant();
		_pendingBiomePlateColor = Color.FromHtml(nextBiome.TopColorHex);

		var transitions = new List<(ExpeditionHexTile Tile, HexTileContent NextContent)>(_tiles.Count);
		for (int i = 0; i < _tiles.Count; i++)
		{
			ExpeditionHexTile tile = _tiles[i];
			HexTileContent content = _contentGen.GenerateTileContent(nextBiome, tile.Q, tile.R);
			transitions.Add((tile, content));
		}

		_flipAnimator.StartWave(transitions, dir);
		LevelHex?.ConfigureForBiome(nextBiome.MinLevel, nextBiome.MaxLevel, resetToHighestUnlocked: true);
		BiomeChanged?.Invoke(nextBiome.Id);
	}

	private void OnWaveMidpointReached()
	{
		if (!string.IsNullOrEmpty(_pendingBiomeDisplayName))
		{
			_biomeLabel.Text = _pendingBiomeDisplayName;
			_biomePlateMat.AlbedoColor = _pendingBiomePlateColor;
		}
	}

	private void OnWaveCompleted()
	{
		SetBiomeLabelAlpha(1.0f);
		if (_queuedDirection != 0)
		{
			int nextDir = _queuedDirection;
			_queuedDirection = 0;
			StartBiomeTransition(nextDir);
		}
	}

	private void BuildHive()
	{
		ExpeditionBoardBiomeConfig? initialBiome = CurrentBiome;
		float sqrt3 = MathF.Sqrt(3.0f);

		for (int q = -HiveRadius; q <= HiveRadius; q++)
		{
			int rMin = Math.Max(-HiveRadius, -q - HiveRadius);
			int rMax = Math.Min(HiveRadius, -q + HiveRadius);
			for (int r = rMin; r <= rMax; r++)
			{
				float x = HexStep * sqrt3 * (q + r * 0.5f);
				float z = HexStep * 1.5f * r;

				HexTileContent content = initialBiome != null
					? _contentGen.GenerateTileContent(initialBiome, q, r)
					: new HexTileContent(Color.FromHtml("#47852A"), null, 0.18f, 0.0f, false, 30.0f, null, 0.12f);

				ExpeditionHexTile tile = ExpeditionHexTile.Create(q, r, new Vector3(x, 0.0f, z), content);
				AddChild(tile);
				_tiles.Add(tile);
			}
		}
	}

	// One arrow hex left/right of the middle row; edge gap = 2x the gap between hive tiles.
	private void BuildSideArrows()
	{
		float apothem = ExpeditionHexTile.TileRadius * MathF.Sqrt(3.0f) * 0.5f;
		float neighborStep = HexStep * MathF.Sqrt(3.0f);
		float tileGap = neighborStep - apothem * 2.0f;
		float hiveEdgeX = HiveRadius * neighborStep + apothem;
		float arrowX = hiveEdgeX + tileGap * 2.0f + apothem;

		PrevArrowHex = ExpeditionArrowHex.Create(new Vector3(-arrowX, 0.0f, 0.0f), -1);
		NextArrowHex = ExpeditionArrowHex.Create(new Vector3(arrowX, 0.0f, 0.0f), 1);
		AddChild(PrevArrowHex);
		AddChild(NextArrowHex);
	}

	// 4 non-flipping half-height hexes in a row directly below the 19-tile hive, carrying the biome title.
	private void BuildBiomeNameplate()
	{
		const int plateCount = 4;
		float radius = ExpeditionHexTile.TileRadius;
		float halfHeight = ExpeditionHexTile.TileHeight * 0.5f;
		float neighborStep = HexStep * MathF.Sqrt(3.0f);
		float rowZ = HexStep * 1.5f * (HiveRadius + 1);

		var plateRoot = new Node3D
		{
			Name = "BiomeNameplateHexes",
			Position = new Vector3(0.0f, 0.0f, rowZ)
		};

		Color initialColor = Color.FromHtml(CurrentBiome?.TopColorHex ?? "#47852A");
		_biomePlateMat = new StandardMaterial3D
		{
			AlbedoColor = initialColor,
			Roughness = 0.84f
		};

		for (int i = 0; i < plateCount; i++)
		{
			float x = (i - (plateCount - 1) * 0.5f) * neighborStep;
			plateRoot.AddChild(new MeshInstance3D
			{
				Name = $"BiomePlateHex_{i}",
				Position = new Vector3(x, halfHeight * 0.5f, 0.0f),
				Mesh = new CylinderMesh
				{
					TopRadius = radius,
					BottomRadius = radius * 1.03f,
					Height = halfHeight,
					RadialSegments = 6,
					Rings = 1,
					Material = _biomePlateMat
				}
			});
		}

		_biomeLabel = new Label3D
		{
			Name = "SelectedBiomeLabel",
			Text = SelectedBiomeDisplayName.ToUpperInvariant(),
			Position = new Vector3(0.0f, halfHeight + 0.008f, 0.0f),
			RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
			Shaded = false,
			FontSize = 46,
			OutlineSize = 10,
			Modulate = BiomeLabelColor,
			OutlineModulate = BiomeLabelOutline,
			PixelSize = 0.0026f
		};
		plateRoot.AddChild(_biomeLabel);
		AddChild(plateRoot);
	}

	private void SetBiomeLabelAlpha(float alpha)
	{
		_biomeLabel.Modulate = new Color(BiomeLabelColor.R, BiomeLabelColor.G, BiomeLabelColor.B, alpha);
		_biomeLabel.OutlineModulate = new Color(
			BiomeLabelOutline.R,
			BiomeLabelOutline.G,
			BiomeLabelOutline.B,
			BiomeLabelOutline.A * alpha);
	}
}
