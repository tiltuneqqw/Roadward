using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Entities;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Core;

public partial class MapGenerator : Node3D
{
    [Export]
    public NodePath NavigationRegionPath { get; set; } = new("../NavigationRegion3D");

    [Export]
    public NodePath PlayerPath { get; set; } = new("../Player");

    [Export]
    public NodePath CameraRigPath { get; set; } = new("../IsoCameraRig");

    [Export]
    public NodePath HudPath { get; set; } = new("../MapRunHud");

    [Export]
    public NodePath FoliageScatterPath { get; set; } = new("../FoliageScatter");

    [Export]
    public NodePath LightingControllerPath { get; set; } = new("../LightingController");

    // 0 = random seed each run; non-zero = reproducible map layout.
    [Export]
    public ulong MapSeed { get; set; }

    // Empty = random enabled biome from data/biomes.json ("forest", "meadow", "mountain").
    [Export]
    public string BiomeOverride { get; set; } = string.Empty;

    // -1 = random by biome riverChance, 0 = force no river, 1 = force river.
    [Export]
    public int RiverOverride { get; set; } = -1;

    public MapRunContext RunContext { get; private set; } = new();
    public IReadOnlyList<MobPack> Packs => _packs;

    private const float EntryCorridorLength = 13.5f;
    private const float EntryRunDistance = 8.0f;
    private const float ExitCorridorLength = 34.0f;
    private const float EntryCameraZoomScale = 0.68f;

    private readonly List<MobPack> _packs = new();

    public override void _Ready()
    {
        ExpeditionLaunchData? expedition = ExpeditionLaunchConfig.PendingExpedition;
        if (expedition != null)
        {
            // Randomize seed and river fresh on every expedition launch; respect chosen biome.
            MapSeed = 0;
            BiomeOverride = expedition.BiomeId;
            RiverOverride = -1;
        }

        ulong activeSeed = ResolveSeed();
        GD.Seed(activeSeed);
        GenerateDefaultMap(activeSeed, expedition);
    }

    private ulong ResolveSeed()
    {
        if (MapSeed != 0)
        {
            return MapSeed;
        }

        GD.Randomize();
        return GD.Randi();
    }

    private void GenerateDefaultMap(ulong activeSeed, ExpeditionLaunchData? expedition = null)
    {
        MapDatabase db = MapDataLoader.Get();
        MapDefinition mapDef = db.DefaultMap;
        BiomeDefinition biome = PickBiome();
        bool hasRiver = ResolveHasRiver(biome);

        ArenaNavigationBaker? navBaker = GetNodeOrNull<ArenaNavigationBaker>(NavigationRegionPath);
        Player? player = GetNodeOrNull<Player>(PlayerPath);
        IsoCameraRig? cameraRig = GetNodeOrNull<IsoCameraRig>(CameraRigPath);
        MapRunHud? hud = GetNodeOrNull<MapRunHud>(HudPath);

        if (navBaker == null)
        {
            GD.PushError("MapGenerator: NavigationRegion3D not found.");
            return;
        }

        LightingController? lighting = GetNodeOrNull<LightingController>(LightingControllerPath);
        string timeOfDay = lighting?.ApplyRandomPreset(player) ?? "Day";

        RunContext = new MapRunContext
        {
            MapId = mapDef.Id,
            MapName = mapDef.DisplayName,
            BiomeName = biome.DisplayName,
            HasRiver = hasRiver,
            MapLevel = expedition?.MapLevel ?? mapDef.MapLevel,
            Difficulty = expedition?.Difficulty ?? mapDef.Difficulty,
            RewardMultiplier = expedition?.RewardMultiplier ?? 1.0f,
            LevelHpGrowthFactor = mapDef.LevelHpGrowthFactor,
            LevelDamageGrowthFactor = mapDef.LevelDamageGrowthFactor,
            TotalNormalPacks = mapDef.PackCount,
            Seed = activeSeed,
            TimeOfDay = timeOfDay,
            PlayerNode = player
        };

        if (hud != null)
        {
            hud.BindRun(RunContext);
        }

        RunContext.OnEnemyKilled = (deathPos, mobLevel, rarity) =>
        {
            long xp = ProgressionService.ComputeMobKillXp(Math.Max(RunContext.MapLevel, mobLevel), rarity, RunContext.RewardMultiplier);
            ExperienceGainResult res = PlayerProfileService.GrantExperience(xp);
            Node spawnParent = GetTree().CurrentScene ?? this;

            if (res.XpAdded > 0L)
            {
                FloatingDamageNumber.SpawnText(
                    spawnParent,
                    deathPos + new Vector3(0.0f, 1.85f, 0.0f),
                    $"+{ProgressionService.FormatXp(res.XpAdded)} XP",
                    Color.FromHtml("#7CE8FF"),
                    fontSize: 32);
            }

            if (res.LevelsGained > 0 && player != null && GodotObject.IsInstanceValid(player))
            {
                FloatingDamageNumber.SpawnText(
                    spawnParent,
                    player.GlobalPosition + new Vector3(0.0f, 2.8f, 0.0f),
                    $"LEVEL UP! Lv.{res.NewLevel}",
                    Color.FromHtml("#FFD85A"),
                    fontSize: 56);
            }
        };

        RunContext.OnLootPickedUp = drop =>
        {
            if (drop.Kind == LootDropKind.CraftStone)
            {
                PlayerProfileService.GrantCraftStone(drop.ItemId, drop.Quantity);
            }
            else if (drop.Kind == LootDropKind.UpgradeCurrency)
            {
                PlayerProfileService.GrantUpgradeCurrency(drop.ItemId, drop.Quantity);
            }
            else if (drop.Kind == LootDropKind.PassiveOrb)
            {
                PlayerProfileService.ClaimBossPassiveReward(RunContext.MapLevel, drop.Quantity);
            }
            else
            {
                PlayerProfileService.GrantCurrency(drop.ItemId, drop.Quantity);
            }

            hud?.RecordLootPickedUp(drop);
        };

        HashSet<int> riverSegments = hasRiver ? PickRiverSegments(mapDef.PackCount) : new HashSet<int>();
        List<Vector3> waypoints = GenerateDiagonalWaypoints(mapDef, riverSegments);
        float corridorWidth = mapDef.CorridorWidth * MathF.Max(0.75f, biome.CorridorWidthMultiplier);
        List<RiverCrossing> rivers = BuildRiverCrossings(waypoints, riverSegments, biome.River);
        if (!hasRiver && biome.AlwaysHasSideRiver)
        {
            AddAmbientSideRivers(rivers, waypoints, riverSegments, corridorWidth, mapDef.BossArenaRadius, biome.River);
        }

        Vector3 startPosition = waypoints[0];
        Vector3 initialForward = waypoints.Count > 1
            ? waypoints[1] - startPosition
            : new Vector3(0.0f, 0.0f, -1.0f);
        initialForward.Y = 0.0f;
        initialForward = initialForward.LengthSquared() > 0.0001f
            ? initialForward.Normalized()
            : new Vector3(0.0f, 0.0f, -1.0f);

        Vector3 bossCenter = waypoints[waypoints.Count - 1];
        Vector3 bossForward = waypoints.Count > 1
            ? bossCenter - waypoints[waypoints.Count - 2]
            : initialForward;
        bossForward.Y = 0.0f;
        bossForward = bossForward.LengthSquared() > 0.0001f
            ? bossForward.Normalized()
            : initialForward;
        Vector3 exitCorridorEnd = bossCenter + bossForward * ExitCorridorLength;

        Vector3 entryCorridorEnd = startPosition - initialForward * EntryCorridorLength;
        Vector3 entrySpawnPos = startPosition - initialForward * EntryRunDistance;
        var geometryWaypoints = new List<Vector3>(waypoints.Count + 2) { entryCorridorEnd };
        geometryWaypoints.AddRange(waypoints);
        geometryWaypoints.Add(exitCorridorEnd);

        var visualsRoot = new Node3D { Name = "EnvironmentVisuals" };
        AddChild(visualsRoot);

        var geometryBuilder = new MapGeometryBuilder(biome);
        geometryBuilder.BuildMapGeometry(navBaker, visualsRoot, geometryWaypoints, corridorWidth, mapDef.BossArenaRadius, rivers, bossCenter);
        cameraRig?.SetOccluderMaterials(geometryBuilder.OccluderMaterials);

        FoliageScatter? foliage = GetNodeOrNull<FoliageScatter>(FoliageScatterPath);
        foliage?.ScatterAlongMap(geometryWaypoints, corridorWidth, mapDef.BossArenaRadius, geometryBuilder.ObstacleZones, biome.Foliage, rivers, bossCenter);

        SpawnPacks(db, mapDef, waypoints);
        navBaker.BakeNow();

        if (player != null)
        {
            player.GlobalPosition = entrySpawnPos;
            player.Rotation = new Vector3(0.0f, MathF.Atan2(-initialForward.X, -initialForward.Z), 0.0f);
            player.ResetPhysicsInterpolation();
            player.StartMapRun(_packs, hud, entrySpawnPos, startPosition, cameraRig, entryCorridorEnd, exitCorridorEnd);
        }

        if (cameraRig != null)
        {
            cameraRig.GlobalPosition = startPosition;
            cameraRig.SetFollowLocked(true);
            cameraRig.SetEntryZoom(EntryCameraZoomScale);
            cameraRig.ResetPhysicsInterpolation();
        }
    }

    private BiomeDefinition PickBiome()
    {
        BiomeDatabase db = BiomeDataLoader.Get();
        if (!string.IsNullOrWhiteSpace(BiomeOverride))
        {
            BiomeDefinition? forced = db.FindById(BiomeOverride.Trim());
            if (forced != null && forced.Enabled)
            {
                return forced;
            }
        }

        List<BiomeDefinition> enabled = db.GetEnabledBiomes();
        if (enabled.Count == 0)
        {
            return new BiomeDefinition();
        }

        return enabled[GD.RandRange(0, enabled.Count - 1)];
    }

    private bool ResolveHasRiver(BiomeDefinition biome)
    {
        if (!biome.SupportsRiver)
        {
            return false;
        }

        if (RiverOverride == 0) return false;
        if (RiverOverride > 0) return true;
        return GD.Randf() < biome.RiverChance;
    }

    private static HashSet<int> PickRiverSegments(int packCount)
    {
        var result = new HashSet<int>();
        // Segment i connects waypoints[i] -> waypoints[i + 1].
        // Keep away from start segment (0) and boss approach (packCount).
        if (packCount < 3)
        {
            return result;
        }

        int first = GD.RandRange(2, Math.Min(3, packCount - 1));
        result.Add(first);

        if (packCount >= 7)
        {
            int secondMin = first + 4;
            int secondMax = packCount - 2;
            if (secondMin <= secondMax)
            {
                result.Add(GD.RandRange(secondMin, secondMax));
            }
        }

        return result;
    }

    private static List<RiverCrossing> BuildRiverCrossings(
        IReadOnlyList<Vector3> waypoints,
        HashSet<int> riverSegments,
        BiomeRiverConfig riverCfg)
    {
        var rivers = new List<RiverCrossing>(riverSegments.Count);
        foreach (int segIdx in riverSegments)
        {
            if (segIdx < 0 || segIdx >= waypoints.Count - 1)
            {
                continue;
            }

            Vector3 a = waypoints[segIdx];
            Vector3 b = waypoints[segIdx + 1];
            Vector3 delta = b - a;
            delta.Y = 0.0f;
            if (delta.LengthSquared() < 1.0f)
            {
                continue;
            }

            Vector3 roadDir = delta.Normalized();
            float flowSign = GD.Randf() < 0.5f ? 1.0f : -1.0f;
            Vector3 flowDir = new Vector3(-roadDir.Z, 0.0f, roadDir.X) * flowSign;

            rivers.Add(new RiverCrossing(
                Center: (a + b) * 0.5f,
                RoadDir: roadDir,
                FlowDir: flowDir,
                HalfWidth: riverCfg.HalfWidth,
                BankWidth: riverCfg.BankWidth,
                BridgeWidth: 3.72f,
                BridgeLength: 7.44f,
                MeanderPhase: (float)GD.RandRange(0.0, MathF.Tau),
                MeanderAmp: 2.4f,
                IsCrossing: true,
                ArcAway: 0.0f
            ));
        }

        return rivers;
    }

    private static void AddAmbientSideRivers(
        List<RiverCrossing> rivers,
        IReadOnlyList<Vector3> waypoints,
        HashSet<int> crossingSegments,
        float corridorWidth,
        float bossArenaRadius,
        BiomeRiverConfig riverCfg)
    {
        int segmentCount = waypoints.Count - 1;
        if (segmentCount < 4)
        {
            return;
        }

        int segIdx = PickNonCrossingSegment(2, Math.Max(2, segmentCount - 3), crossingSegments);
        if (segIdx < 0)
        {
            return;
        }

        Vector3 a = waypoints[segIdx];
        Vector3 b = waypoints[segIdx + 1];
        Vector3 delta = b - a;
        delta.Y = 0.0f;
        if (delta.LengthSquared() < 1.0f)
        {
            return;
        }

        Vector3 farFromCameraDir = new Vector3(-1.0f, 0.0f, -1.0f).Normalized();
        Vector3 flowDir = delta.Normalized();
        Vector3 baseOutward = new(-flowDir.Z, 0.0f, flowDir.X);
        // Single continuous ambient side river strictly on the far (background) side from the isometric camera.
        Vector3 outwardDir = baseOutward.Dot(farFromCameraDir) >= 0.0f ? baseOutward : -baseOutward;

        foreach (float offsetFactor in new[] { 0.96f, 1.22f, 1.48f })
        {
            float sideOffset = corridorWidth * offsetFactor + riverCfg.HalfWidth;
            Vector3 center = (a + b) * 0.5f + outwardDir * sideOffset;

            var candidate = new RiverCrossing(
                Center: center,
                RoadDir: outwardDir,
                FlowDir: flowDir * (GD.Randf() < 0.5f ? 1.0f : -1.0f),
                HalfWidth: riverCfg.HalfWidth * 0.92f,
                BankWidth: riverCfg.BankWidth,
                BridgeWidth: 0.0f,
                BridgeLength: 0.0f,
                MeanderPhase: (float)GD.RandRange(0.0, MathF.Tau),
                MeanderAmp: 1.6f,
                IsCrossing: false,
                ArcAway: 0.016f
            );

            if (IsSideRiverClearOfRoad(candidate, waypoints, corridorWidth * 0.62f, bossArenaRadius + 2.2f))
            {
                rivers.Add(candidate);
                return;
            }
        }
    }

    private static int PickNonCrossingSegment(int minSeg, int maxSeg, HashSet<int> crossingSegments)
    {
        var choices = new List<int>();
        for (int i = minSeg; i <= maxSeg; i++)
        {
            if (!crossingSegments.Contains(i))
            {
                choices.Add(i);
            }
        }

        return choices.Count == 0 ? -1 : choices[GD.RandRange(0, choices.Count - 1)];
    }

    private static bool IsSideRiverClearOfRoad(
        in RiverCrossing candidate,
        IReadOnlyList<Vector3> waypoints,
        float minRoadClearance,
        float minBossClearance)
    {
        float roadClear = minRoadClearance + candidate.HalfWidth;
        float roadClearSq = roadClear * roadClear;
        float bossClearSq = (minBossClearance + candidate.HalfWidth) * (minBossClearance + candidate.HalfWidth);
        Vector3 boss = waypoints[waypoints.Count - 1];

        for (float along = -36.0f; along <= 36.0f; along += 3.0f)
        {
            float curve = RiverBuilder.EvaluateCurveOffset(candidate, along);
            Vector3 p = candidate.Center + candidate.FlowDir * along + candidate.RoadDir * curve;
            Vector2 p2 = new(p.X, p.Z);

            if (p2.DistanceSquaredTo(new Vector2(boss.X, boss.Z)) < bossClearSq)
            {
                return false;
            }

            for (int i = 0; i < waypoints.Count - 1; i++)
            {
                Vector2 a = new(waypoints[i].X, waypoints[i].Z);
                Vector2 b = new(waypoints[i + 1].X, waypoints[i + 1].Z);
                Vector2 ab = b - a;
                float lenSq = ab.LengthSquared();
                float t = lenSq < 0.0001f ? 0.0f : Mathf.Clamp((p2 - a).Dot(ab) / lenSq, 0.0f, 1.0f);
                if (p2.DistanceSquaredTo(a + ab * t) < roadClearSq)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static readonly Vector3[] ScreenDiagonalDirections =
    {
        new(0.0f, 0.0f, -1.0f), // Screen Up-Right (NE)
        new(-1.0f, 0.0f, 0.0f), // Screen Up-Left (NW)
        new(1.0f, 0.0f, 0.0f),  // Screen Down-Right (SE)
        new(0.0f, 0.0f, 1.0f)   // Screen Down-Left (SW)
    };

    private static List<Vector3> GenerateDiagonalWaypoints(MapDefinition mapDef, HashSet<int> riverSegments)
    {
        // Index 0: start; 1..PackCount: normal packs; PackCount+1: boss arena.
        int totalPoints = mapDef.PackCount + 2;
        var points = new List<Vector3>(totalPoints) { Vector3.Zero };

        Vector3 mainForward = ScreenDiagonalDirections[GD.RandRange(0, ScreenDiagonalDirections.Length - 1)];
        Vector3 mainRight = new(-mainForward.Z, 0.0f, mainForward.X);

        float forwardProgress = 0.0f;
        float lateralOffset = 0.0f;
        float wanderDirection = GD.Randf() < 0.5f ? -1.0f : 1.0f;

        for (int i = 1; i < totalPoints; i++)
        {
            bool isBossStep = i == totalPoints - 1;
            bool isRiverSegment = riverSegments.Contains(i - 1);

            float spacing;
            if (isBossStep)
            {
                spacing = mapDef.MaxPackSpacing * 1.15f;
            }
            else if (isRiverSegment)
            {
                // Extra dry-bank clearance so packs on both sides never spawn in the water.
                spacing = (float)GD.RandRange(16.0, 18.0);
            }
            else
            {
                spacing = (float)GD.RandRange(mapDef.MinPackSpacing, mapDef.MaxPackSpacing);
            }

            forwardProgress += spacing;

            if (isBossStep)
            {
                lateralOffset *= 0.25f;
            }
            else if (isRiverSegment)
            {
                // Keep river crossing segments relatively straight for a clean perpendicular bridge.
                lateralOffset += wanderDirection * (float)GD.RandRange(0.5, 2.0);
                lateralOffset = Mathf.Clamp(lateralOffset, -9.5f, 9.5f);
            }
            else
            {
                float lateralStep = wanderDirection * (float)GD.RandRange(2.8, 6.8);
                lateralOffset = Mathf.Clamp(lateralOffset + lateralStep, -9.5f, 9.5f);

                if (MathF.Abs(lateralOffset) > 6.5f || GD.Randf() < 0.55f)
                {
                    wanderDirection = -wanderDirection;
                }
            }

            Vector3 point = mainForward * forwardProgress + mainRight * lateralOffset;
            points.Add(point);
        }

        return points;
    }

    private void SpawnPacks(MapDatabase db, MapDefinition mapDef, IReadOnlyList<Vector3> waypoints)
    {
        var packsRoot = new Node3D { Name = "MobPacks" };
        AddChild(packsRoot);

        for (int i = 0; i < mapDef.PackCount; i++)
        {
            PackTemplate template = PickRandomPackTemplate(db.PackTemplates);
            var pack = new MobPack
            {
                Name = $"Pack_{i + 1}_{template.Id}",
                Position = waypoints[i + 1]
            };
            packsRoot.AddChild(pack);
            pack.Initialize(i + 1, template, db, RunContext, isBossPack: false);
            _packs.Add(pack);
        }

        var bossPack = new MobPack
        {
            Name = "Pack_Boss",
            Position = waypoints[waypoints.Count - 1]
        };
        packsRoot.AddChild(bossPack);
        bossPack.Initialize(mapDef.PackCount + 1, db.BossPackTemplate, db, RunContext, isBossPack: true);
        _packs.Add(bossPack);
    }

    private static PackTemplate PickRandomPackTemplate(IReadOnlyList<PackTemplate> templates)
    {
        if (templates.Count == 0)
        {
            return new PackTemplate();
        }

        int index = GD.RandRange(0, templates.Count - 1);
        return templates[index];
    }
}
