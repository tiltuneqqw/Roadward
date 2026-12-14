using System;
using Godot;

namespace LetTheDeadManTalk.Hideout;

public partial class ExpeditionHexTile : Node3D
{
    public const float TileRadius = 0.204f;
    public const float TileHeight = 0.082f;

    public int Q { get; private set; }
    public int R { get; private set; }
    public Vector3 BasePosition { get; private set; }

    private StandardMaterial3D _topMat = null!;
    private MeshInstance3D _miniRiver = null!;
    private Node3D _propHolder = null!;
    private Node3D? _propInstance;
    private Node3D? _waterPropInstance;

    public static ExpeditionHexTile Create(int q, int r, Vector3 localPos, HexTileContent initialContent)
    {
        var tile = new ExpeditionHexTile
        {
            Name = $"HexTile_{q}_{r}",
            Position = localPos,
            Q = q,
            R = r,
            BasePosition = localPos
        };

        tile.BuildHexBase();
        tile.BuildMiniRiverMesh();
        tile._propHolder = new Node3D
        {
            Name = "PropHolder",
            Position = new Vector3(0.0f, TileHeight, 0.0f)
        };
        tile.AddChild(tile._propHolder);

        tile.ApplyContent(initialContent);
        return tile;
    }

    public void ApplyContent(HexTileContent content)
    {
        _topMat.AlbedoColor = content.TopColor;

        ReplaceNode(ref _propInstance, content.PropScene, "MiniTerrain", Vector3.Zero, content.PropScale, content.PropYawDeg);

        _miniRiver.Visible = content.HasRiver;
        _miniRiver.RotationDegrees = new Vector3(0.0f, content.RiverAngleDeg, 0.0f);

        if (content.HasRiver && content.WaterPropScene != null)
        {
            float rad = Mathf.DegToRad(content.RiverAngleDeg);
            Vector3 waterOffset = new(MathF.Sin(rad) * 0.045f, 0.008f, MathF.Cos(rad) * 0.045f);
            ReplaceNode(
                ref _waterPropInstance,
                content.WaterPropScene,
                "MiniWaterProp",
                waterOffset,
                content.WaterPropScale,
                content.RiverAngleDeg + 35.0f);
        }
        else
        {
            ClearNode(ref _waterPropInstance);
        }
    }

    public void SetPropVisualScaleMultiplier(float multiplier)
    {
        float clamped = MathF.Max(0.001f, multiplier);
        _propHolder.Scale = new Vector3(clamped, clamped, clamped);
    }

    private void ReplaceNode(
        ref Node3D? slot,
        PackedScene? scene,
        string name,
        Vector3 localOffset,
        float scale,
        float yawDeg)
    {
        ClearNode(ref slot);

        if (scene?.Instantiate() is not Node3D instance)
        {
            return;
        }

        instance.Name = name;
        instance.Position = localOffset;
        instance.RotationDegrees = new Vector3(0.0f, yawDeg, 0.0f);
        instance.Scale = Vector3.One * scale;
        _propHolder.AddChild(instance);
        slot = instance;
    }

    private static void ClearNode(ref Node3D? slot)
    {
        if (slot != null && IsInstanceValid(slot))
        {
            slot.QueueFree();
        }
        slot = null;
    }

    private void BuildHexBase()
    {
        _topMat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml("#47852A"),
            Roughness = 0.84f
        };

        AddChild(new MeshInstance3D
        {
            Name = "HexPrism",
            Position = new Vector3(0.0f, TileHeight * 0.5f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = TileRadius,
                BottomRadius = TileRadius * 1.03f,
                Height = TileHeight,
                RadialSegments = 6,
                Rings = 1,
                Material = _topMat
            }
        });

        var skirtMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.24f, 0.19f, 0.14f),
            Roughness = 0.92f
        };
        AddChild(new MeshInstance3D
        {
            Name = "HexSkirt",
            Position = new Vector3(0.0f, 0.015f, 0.0f),
            Mesh = new CylinderMesh
            {
                TopRadius = TileRadius * 1.02f,
                BottomRadius = TileRadius * 1.05f,
                Height = 0.03f,
                RadialSegments = 6,
                Rings = 1,
                Material = skirtMat
            }
        });
    }

    private void BuildMiniRiverMesh()
    {
        var waterMat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml("#3CC4DA"),
            EmissionEnabled = true,
            Emission = Color.FromHtml("#269BB5"),
            EmissionEnergyMultiplier = 0.65f,
            Roughness = 0.18f,
            Metallic = 0.10f
        };

        _miniRiver = new MeshInstance3D
        {
            Name = "MiniRiver",
            Position = new Vector3(0.0f, TileHeight + 0.006f, 0.0f),
            Mesh = new BoxMesh
            {
                Size = new Vector3(0.072f, 0.012f, TileRadius * 1.72f),
                Material = waterMat
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_miniRiver);
    }
}
