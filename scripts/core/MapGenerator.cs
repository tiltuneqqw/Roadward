using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Entities;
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

    public MapRunContext RunContext { get; private set; } = new();
    public IReadOnlyList<MobPack> Packs => _packs;

    private readonly List<MobPack> _packs = new();

    public override void _Ready()
    {
        GD.Randomize();
        GenerateDefaultMap();
    }

    private void GenerateDefaultMap()
    {
        MapDatabase db = MapDataLoader.Get();
        MapDefinition mapDef = db.DefaultMap;

        ArenaNavigationBaker? navBaker = GetNodeOrNull<ArenaNavigationBaker>(NavigationRegionPath);
        Player? player = GetNodeOrNull<Player>(PlayerPath);
        IsoCameraRig? cameraRig = GetNodeOrNull<IsoCameraRig>(CameraRigPath);
        MapRunHud? hud = GetNodeOrNull<MapRunHud>(HudPath);

        if (navBaker == null)
        {
            GD.PushError("MapGenerator: NavigationRegion3D not found.");
            return;
        }

        RunContext = new MapRunContext
        {
            MapId = mapDef.Id,
            MapName = mapDef.DisplayName,
            MapLevel = mapDef.MapLevel,
            Difficulty = mapDef.Difficulty,
            TotalNormalPacks = mapDef.PackCount,
            PlayerNode = player
        };

        if (hud != null)
        {
            hud.BindRun(RunContext);
            RunContext.OnLootPickedUp = hud.RecordLootPickedUp;
        }

        List<Vector3> waypoints = GenerateEastNorthWaypoints(mapDef);

        var visualsRoot = new Node3D { Name = "EnvironmentVisuals" };
        AddChild(visualsRoot);

        var geometryBuilder = new MapGeometryBuilder();
        geometryBuilder.BuildMapGeometry(navBaker, visualsRoot, waypoints, mapDef.CorridorWidth, mapDef.BossArenaRadius);

        FoliageScatter? foliage = GetNodeOrNull<FoliageScatter>(FoliageScatterPath);
        foliage?.ScatterAlongMap(waypoints, mapDef.CorridorWidth, mapDef.BossArenaRadius, geometryBuilder.ObstacleZones);

        SpawnPacks(db, mapDef, waypoints);
        navBaker.BakeNow();

        Vector3 startPosition = waypoints[0];
        if (player != null)
        {
            player.GlobalPosition = startPosition;
            player.StartMapRun(_packs, hud);
        }

        if (cameraRig != null)
        {
            cameraRig.GlobalPosition = startPosition;
        }
    }

    private static List<Vector3> GenerateEastNorthWaypoints(MapDefinition mapDef)
    {
        // Index 0: start; 1..PackCount: normal packs; PackCount+1: boss arena.
        int totalPoints = mapDef.PackCount + 2;
        var points = new List<Vector3>(totalPoints) { Vector3.Zero };

        bool favorEast = GD.Randf() < 0.5f;
        Vector3 current = Vector3.Zero;

        for (int i = 1; i < totalPoints; i++)
        {
            bool isBossStep = i == totalPoints - 1;
            float spacing = isBossStep
                ? mapDef.MaxPackSpacing * 1.15f
                : (float)GD.RandRange(mapDef.MinPackSpacing, mapDef.MaxPackSpacing);

            // Overall direction is East (+X) / North (-Z), periodically shifting between East-heavy and North-heavy.
            float angleDeg = favorEast
                ? (float)GD.RandRange(12.0, 38.0)
                : (float)GD.RandRange(52.0, 78.0);

            if (GD.Randf() < 0.65f)
            {
                favorEast = !favorEast;
            }

            float angleRad = Mathf.DegToRad(angleDeg);
            Vector3 step = new(MathF.Cos(angleRad) * spacing, 0.0f, -MathF.Sin(angleRad) * spacing);
            current += step;
            points.Add(current);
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

        // Boss pack at the end of the map.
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
