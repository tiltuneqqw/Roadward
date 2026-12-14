using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public static class HideoutStationBuilder
{
	public static List<HideoutStation> BuildStationsAndCampProps(
		Node3D navParent,
		Node3D visualParent,
		List<(Vector3 Position, float Radius)> obstacleZones,
		out ExpeditionHexBoard? hexBoard)
	{
		IReadOnlyList<HideoutStationSpec> specs = HideoutLayout.CreateStationSpecs();
		var stations = new List<HideoutStation>(specs.Count);
		hexBoard = null;

		foreach (HideoutStationSpec spec in specs)
		{
			HideoutStation station = HideoutStation.Create(spec);
			visualParent.AddChild(station);

			Vector3 toHub = HideoutLayout.CampfirePosition - spec.Position;
			toHub.Y = 0.0f;
			float faceHubYaw = MathF.Atan2(toHub.X, toHub.Z);

			var propsRoot = new Node3D
			{
				Name = "StationProps",
				Rotation = new Vector3(0.0f, faceHubYaw, 0.0f)
			};
			station.AddChild(propsRoot);

			switch (spec.Type)
			{
				case HideoutStationType.TradeBoard:
					BuildTradeBoardVisual(propsRoot);
					AddSolidCollider(navParent, "Col_TradeBoard", spec.Position, 1.30f, obstacleZones);
					break;

				case HideoutStationType.Forge:
					BuildForgeVisual(propsRoot);
					AddSolidCollider(navParent, "Col_Forge", spec.Position, 1.55f, obstacleZones);
					break;

				case HideoutStationType.Stash:
					BuildStashVisual(propsRoot);
					AddSolidCollider(navParent, "Col_Stash", spec.Position, 1.30f, obstacleZones);
					break;

				case HideoutStationType.Expedition:
					hexBoard = BuildExpeditionTableVisual(station);
					AddSolidCollider(navParent, "Col_Expedition", spec.Position, 1.78f, obstacleZones);
					break;
			}

			stations.Add(station);
		}

		BuildCampStoryProps(navParent, visualParent, obstacleZones);
		return stations;
	}

	private static void BuildTradeBoardVisual(Node3D root)
	{
		var darkWood = MakeMat("#4A301D", 0.88f);
		var plankWood = MakeMat("#6B4628", 0.85f);
		var roofWood = MakeMat("#3A2416", 0.90f);

		// Two sturdy timber posts + backing board + small pitched shingle roof.
		foreach (float x in new[] { -0.92f, 0.92f })
		{
			root.AddChild(MakeBox(new Vector3(x, 1.05f, 0.0f), new Vector3(0.18f, 2.1f, 0.18f), darkWood));
		}

		root.AddChild(MakeBox(new Vector3(0.0f, 1.48f, 0.0f), new Vector3(1.88f, 1.18f, 0.12f), plankWood));
		root.AddChild(MakeBox(new Vector3(0.0f, 2.16f, 0.0f), new Vector3(2.26f, 0.16f, 0.56f), roofWood, rotDeg: new Vector3(12.0f, 0.0f, 0.0f)));

		// Pinned parchment notices with colorful wax seals.
		var notices = new (Vector3 pos, Vector2 size, float rotZ, string paperHex, string sealHex)[]
		{
			(new(-0.56f, 1.68f, 0.08f), new(0.38f, 0.44f),  4.0f, "#EFE0B8", "#C8382C"),
			(new(-0.04f, 1.72f, 0.08f), new(0.42f, 0.48f), -3.5f, "#F4E8C6", "#D9A438"),
			(new( 0.52f, 1.66f, 0.08f), new(0.36f, 0.42f),  5.5f, "#E7D4A6", "#3E7CC2"),
			(new(-0.34f, 1.18f, 0.08f), new(0.46f, 0.34f), -2.0f, "#EDE0BC", "#C8382C"),
			(new( 0.34f, 1.20f, 0.08f), new(0.38f, 0.36f),  3.0f, "#F3E6C4", "#D9A438")
		};

		foreach (var n in notices)
		{
			root.AddChild(MakeBox(n.pos, new Vector3(n.size.X, n.size.Y, 0.025f), MakeMat(n.paperHex, 0.86f), rotDeg: new Vector3(0.0f, 0.0f, n.rotZ)));
			root.AddChild(MakeBox(n.pos + new Vector3(0.0f, n.size.Y * 0.36f, 0.02f), new Vector3(0.07f, 0.07f, 0.03f), MakeMat(n.sealHex, 0.55f)));
		}

		SpawnModel(root, "res://assets/inner/crates_stacked.gltf", new Vector3(-1.42f, 0.0f, -0.35f), 0.56f, 22.0f);
		SpawnModel(root, "res://assets/inner/coin_stack_large.gltf", new Vector3(1.18f, 0.0f, 0.28f), 0.34f, -15.0f);
		SpawnModel(root, "res://assets/inner/torch_lit.gltf", new Vector3(1.32f, 0.52f, -0.15f), 1.15f, 0.0f);
		AddStationGlow(root, new Vector3(1.32f, 1.45f, 0.10f), "#FFB356", 1.15f, 6.2f);
	}

	private static void BuildForgeVisual(Node3D root)
	{
		// Oak stump + iconic low-poly blacksmith anvil.
		SpawnModel(root, "res://assets/inner/trunk_medium_A.gltf", new Vector3(0.0f, 0.0f, 0.15f), 0.88f, 12.0f);

		var anvilRoot = new Node3D { Position = new Vector3(0.0f, 0.62f, 0.15f), RotationDegrees = new Vector3(0.0f, 18.0f, 0.0f) };
		var ironMat = MakeMat("#3A3F47", 0.42f, metallic: 0.72f);
		var topSteelMat = MakeMat("#5A626D", 0.30f, metallic: 0.82f);

		anvilRoot.AddChild(MakeBox(new Vector3(0.0f, 0.08f, 0.0f), new Vector3(0.86f, 0.16f, 0.50f), ironMat));
		anvilRoot.AddChild(MakeBox(new Vector3(0.0f, 0.28f, 0.0f), new Vector3(0.46f, 0.28f, 0.34f), ironMat));
		anvilRoot.AddChild(MakeBox(new Vector3(-0.04f, 0.50f, 0.0f), new Vector3(0.96f, 0.20f, 0.46f), topSteelMat));
		anvilRoot.AddChild(new MeshInstance3D
		{
			Position = new Vector3(0.64f, 0.50f, 0.0f),
			RotationDegrees = new Vector3(0.0f, 0.0f, -90.0f),
			Mesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.17f, Height = 0.54f, RadialSegments = 7, Material = topSteelMat }
		});
		root.AddChild(anvilRoot);

		// Glowing stone forge hearth right behind/beside the anvil.
		var stoneMat = MakeMat("#504D4A", 0.90f);
		root.AddChild(MakeBox(new Vector3(-1.05f, 0.55f, -0.78f), new Vector3(1.18f, 1.10f, 0.96f), stoneMat));
		root.AddChild(MakeBox(new Vector3(-1.05f, 1.25f, -1.02f), new Vector3(0.96f, 0.65f, 0.42f), stoneMat));

		var coalMat = new StandardMaterial3D
		{
			AlbedoColor = new Color(1.0f, 0.36f, 0.08f),
			EmissionEnabled = true,
			Emission = new Color(1.0f, 0.42f, 0.08f),
			EmissionEnergyMultiplier = 3.0f,
			Roughness = 0.65f
		};
		root.AddChild(MakeBox(new Vector3(-1.05f, 1.10f, -0.66f), new Vector3(0.76f, 0.14f, 0.52f), coalMat));

		SpawnModel(root, "res://assets/decoration/props/weaponrack.gltf", new Vector3(1.22f, 0.0f, -0.65f), 6.8f, -24.0f);
		SpawnModel(root, "res://assets/decoration/props/bucket_water.gltf", new Vector3(0.96f, 0.0f, 0.48f), 5.2f, 0.0f);
		SpawnModel(root, "res://assets/decoration/props/resource_stone.gltf", new Vector3(-1.58f, 0.0f, 0.25f), 3.1f, 40.0f);
		AddStationGlow(root, new Vector3(-0.95f, 1.48f, -0.45f), "#FF6A2B", 1.85f, 7.8f);
	}

	private static void BuildStashVisual(Node3D root)
	{
		SpawnModel(root, "res://assets/decoration/props/pallet.gltf", new Vector3(0.0f, 0.02f, 0.0f), 6.2f, 0.0f);
		SpawnModel(root, "res://assets/inner/chest_gold.gltf", new Vector3(0.0f, 0.20f, 0.0f), 0.96f, 0.0f);
		SpawnModel(root, "res://assets/inner/crates_stacked.gltf", new Vector3(-1.35f, 0.0f, -0.42f), 0.54f, 28.0f);
		SpawnModel(root, "res://assets/decoration/props/barrel.gltf", new Vector3(1.22f, 0.0f, -0.30f), 4.5f, 15.0f);
		SpawnModel(root, "res://assets/inner/candle_lit.gltf", new Vector3(1.22f, 0.94f, -0.30f), 0.44f, 0.0f);
		SpawnModel(root, "res://assets/decoration/props/sack.gltf", new Vector3(0.88f, 0.0f, 0.52f), 6.5f, -32.0f);
		SpawnModel(root, "res://assets/inner/coin_stack_large.gltf", new Vector3(-0.82f, 0.0f, 0.58f), 0.36f, 18.0f);
		AddStationGlow(root, new Vector3(0.45f, 1.45f, 0.15f), "#FFD066", 1.20f, 6.2f);
	}

	private static ExpeditionHexBoard BuildExpeditionTableVisual(Node3D stationRoot)
	{
		// Orient the whole Expedition table facing between the player/campfire and the camera.
		var tableFrame = new Node3D
		{
			Name = "ExpeditionTableAligned",
			Rotation = new Vector3(0.0f, HideoutLayout.ExpeditionTableYaw, 0.0f)
		};
		stationRoot.AddChild(tableFrame);

		// Table is extended by one plank toward local -Z (away from the campfire); hex controls stay put.
		const float extension = 0.46f;
		const float extCenterZ = -extension * 0.5f;
		SpawnModel(tableFrame, "res://assets/inner/table_long.gltf", new Vector3(0.0f, 0.0f, extCenterZ), 0.94f, 90.0f);
		if (tableFrame.GetChild(tableFrame.GetChildCount() - 1) is Node3D tableModel)
		{
			// Model X axis maps to frame Z after the 90 deg yaw: stretch it to cover the extra plank.
			tableModel.Scale = new Vector3(0.94f * (1.88f + extension) / 1.88f, 0.94f, 0.94f);
		}

		// Wide oak tabletop & sunken dark map tray supporting the beehive + 3D hex controls.
		var oakRimMat = MakeMat("#4A2E1B", 0.86f);
		var trayMat = MakeMat("#231D18", 0.92f);
		tableFrame.AddChild(MakeBox(new Vector3(0.0f, 0.92f, extCenterZ), new Vector3(3.14f, 0.09f, 2.30f + extension), oakRimMat));
		tableFrame.AddChild(MakeBox(new Vector3(0.0f, 0.968f, extCenterZ), new Vector3(2.92f, 0.02f, 2.10f + extension), trayMat));

		// Top non-clickable 3-hex banner reading "EXPEDITION".
		BuildExpeditionHeaderBanner(tableFrame, new Vector3(0.0f, 0.98f, -1.2f));

		// Purely decorative 19-tile miniature world beehive in the center (scaled -30%).
		ExpeditionHexBoard hexBoard = ExpeditionHexBoard.Create(new Vector3(0.0f, 0.98f, -0.25f));
		tableFrame.AddChild(hexBoard);

		// Top-right Difficulty hex, bottom-left Level hex, and bottom-center 3-hex START button.
		ExpeditionDifficultyHex diffHex = ExpeditionDifficultyHex.Create(new Vector3(1f, 0.98f, -0.95f));
		tableFrame.AddChild(diffHex);
		hexBoard.DifficultyHex = diffHex;

		ExpeditionLevelHex levelHex = ExpeditionLevelHex.Create(new Vector3(-1.05f, 0.98f, 0.65f));
		tableFrame.AddChild(levelHex);
		hexBoard.LevelHex = levelHex;

		// Bottom-right Region hex aligned with Difficulty (X) and Level (Z), currently locked to Wildlands.
		ExpeditionRegionHex regionHex = ExpeditionRegionHex.Create(new Vector3(1.0f, 0.98f, 0.65f));
		tableFrame.AddChild(regionHex);
		hexBoard.RegionHex = regionHex;

		ExpeditionStartHexGroup startGroup = ExpeditionStartHexGroup.Create(new Vector3(0.0f, 0.98f, 0.84f));
		tableFrame.AddChild(startGroup);
		hexBoard.StartHexGroup = startGroup;

		// Candle clusters pushed out to the far table corners.
		SpawnCandleCluster(tableFrame, new Vector3(-1.36f, 0.96f, -1.42f), mainScale: 0.36f, seed: 3101UL);
		SpawnCandleCluster(tableFrame, new Vector3(1.36f, 0.96f, 0.96f), mainScale: 0.34f, seed: 3102UL);

		// Three small candles in the top-right corner of the map tray.
		SpawnModel(tableFrame, "res://assets/inner/candle_thin_lit.gltf", new Vector3(1.32f, 0.97f, -1.44f), 0.20f, 12.0f);
		SpawnModel(tableFrame, "res://assets/inner/candle_lit.gltf", new Vector3(1.17f, 0.97f, -1.49f), 0.17f, 75.0f);
		SpawnModel(tableFrame, "res://assets/inner/candle_melted.gltf", new Vector3(1.33f, 0.97f, -1.29f), 0.18f, 140.0f);
		SpawnModel(tableFrame, "res://assets/inner/stool.gltf", new Vector3(1.05f, 0.0f, 1.48f), 0.86f, 16.0f);
		SpawnModel(tableFrame, "res://assets/decoration/props/flag_blue.gltf", new Vector3(-1.98f, 0.0f, -1.50f), 5.6f, 15.0f);
		SpawnModel(tableFrame, "res://assets/inner/torch_lit.gltf", new Vector3(1.98f, 0.52f, -1.48f), 1.15f, 0.0f);
		AddStationGlow(tableFrame, new Vector3(0.0f, 2.15f, 0.0f), "#FFE2AE", 1.35f, 7.2f);
		return hexBoard;
	}

	private static void BuildExpeditionHeaderBanner(Node3D parent, Vector3 localPos)
	{
		var root = new Node3D { Name = "ExpeditionHeaderHexes", Position = localPos };
		var stoneMat = MakeMat("#37302A", 0.82f, metallic: 0.14f);
		const float radius = 0.2f;
		const float height = 0.072f;
		const float spacing = 0.35f;

		for (int i = -1; i <= 1; i++)
		{
			root.AddChild(new MeshInstance3D
			{
				Name = $"HeaderHex_{i + 1}",
				Position = new Vector3(i * spacing, height * 0.5f, 0.0f),
				Mesh = new CylinderMesh
				{
					TopRadius = radius,
					BottomRadius = radius * 1.04f,
					Height = height,
					RadialSegments = 6,
					Rings = 1,
					Material = stoneMat
				}
			});
		}

		root.AddChild(new Label3D
		{
			Name = "ExpeditionTitleOnHex",
			Text = "EXPEDITION",
			Position = new Vector3(0.0f, height + 0.008f, 0.0f),
			RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
			Shaded = false,
			FontSize = 72,
			OutlineSize = 14,
			Modulate = Color.FromHtml("#F5D88B"),
			OutlineModulate = new Color(0.05f, 0.04f, 0.03f, 0.96f),
			PixelSize = 0.0021f
		});

		parent.AddChild(root);
	}

	private static void SpawnCandleCluster(Node3D parent, Vector3 mainPos, float mainScale, ulong seed)
	{
		SpawnModel(parent, "res://assets/inner/candle_lit.gltf", mainPos, mainScale, (seed % 7) * 28.0f);

		string[] smallCandles =
		{
			"res://assets/inner/candle_thin_lit.gltf",
			"res://assets/inner/candle_lit.gltf",
            "res://assets/inner/candle_melted.gltf"
		};

		var rng = new RandomNumberGenerator { Seed = seed };
		int extraCount = rng.RandiRange(1, 2);
		float baseAngle = rng.RandfRange(0.0f, MathF.Tau);

		for (int i = 0; i < extraCount; i++)
		{
			float angle = baseAngle + i * rng.RandfRange(1.3f, 2.3f);
			float dist = rng.RandfRange(0.11f, 0.19f);
			Vector3 offset = new(MathF.Cos(angle) * dist, 0.0f, MathF.Sin(angle) * dist);
			float scale = mainScale * rng.RandfRange(0.50f, 0.78f);
			string path = smallCandles[rng.RandiRange(0, smallCandles.Length - 1)];
			SpawnModel(parent, path, mainPos + offset, scale, rng.RandfRange(0.0f, 360.0f));
		}
	}

	private static void BuildCampStoryProps(
		Node3D navParent,
		Node3D visualParent,
		List<(Vector3 Position, float Radius)> obstacleZones)
	{
		// Cozy traveler's tent on the upper-right clearing rim (clear of paths & stations).
		Vector3 tentPos = HideoutLayout.TentPosition;
		Vector3 toFire = HideoutLayout.CampfirePosition - tentPos;
		float tentYaw = MathF.Atan2(toFire.X, toFire.Z);
		SpawnModel(visualParent, "res://assets/decoration/props/tent.gltf", tentPos, 5.4f, Mathf.RadToDeg(tentYaw));
		AddSolidCollider(navParent, "Col_CampTent", tentPos, 1.65f, obstacleZones);

		// Stacked firewood & barrel near camp edge.
		Vector3 woodPos = HideoutLayout.WoodpilePosition;
		SpawnModel(visualParent, "res://assets/decoration/props/resource_lumber.gltf", woodPos, 3.3f, 35.0f);
		AddSolidCollider(navParent, "Col_Woodpile", woodPos, 0.95f, obstacleZones);
	}

	private static void AddSolidCollider(
		Node3D navParent,
		string name,
		Vector3 position,
		float radius,
		List<(Vector3 Position, float Radius)> obstacleZones)
	{
		var body = new StaticBody3D { Name = name, Position = position };
		body.AddChild(new CollisionShape3D
		{
			Position = new Vector3(0.0f, 1.0f, 0.0f),
			Shape = new CylinderShape3D { Radius = radius, Height = 2.0f }
		});
		navParent.AddChild(body);
		obstacleZones.Add((position, radius + 0.55f));
	}

	private static void AddStationGlow(Node3D parent, Vector3 pos, string hex, float energy, float range)
	{
		parent.AddChild(new OmniLight3D
		{
			Position = pos,
			LightColor = Color.FromHtml(hex),
			LightEnergy = energy,
			OmniRange = range,
			OmniAttenuation = 1.4f,
			ShadowEnabled = false
		});
	}

	private static void SpawnModel(Node3D parent, string path, Vector3 pos, float scale, float yawDeg)
	{
		PackedScene? scene = ResourceLoader.Load<PackedScene>(path);
		if (scene?.Instantiate() is not Node3D node)
		{
			return;
		}

		node.Position = pos;
		node.RotationDegrees = new Vector3(0.0f, yawDeg, 0.0f);
		node.Scale = Vector3.One * scale;
		parent.AddChild(node);
	}

	private static MeshInstance3D MakeBox(Vector3 pos, Vector3 size, Material mat, Vector3? rotDeg = null)
	{
		return new MeshInstance3D
		{
			Position = pos,
			RotationDegrees = rotDeg ?? Vector3.Zero,
			Mesh = new BoxMesh { Size = size, Material = mat }
		};
	}

	private static StandardMaterial3D MakeMat(string hex, float roughness, float metallic = 0.0f)
	{
		return new StandardMaterial3D
		{
			AlbedoColor = Color.FromHtml(hex),
			Roughness = roughness,
			Metallic = metallic
		};
	}
}
