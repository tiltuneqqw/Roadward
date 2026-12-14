using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.UI;

public partial class LootDropVisual : Node3D
{
    private enum Phase { Dropping, Settling, FlyingToPlayer }

    private const string CoinModelPath = "res://assets/inner/coin.gltf";
    private const float DropDuration = 0.48f;
    private const float SettleDuration = 0.22f;
    private const float PickupDuration = 0.72f;
    private const float DropArcHeight = 1.35f;
    private const float PickupArcHeight = 0.65f;
    private const int MaxTrailPoints = 16;
    private const float TrailHalfWidth = 0.14f;
    private const float VisualScale = 1.30f;

    private static PackedScene? _coinScene;

    private Phase _phase = Phase.Dropping;
    private float _elapsed;
    private Vector3 _startPos;
    private Vector3 _landPos;
    private float _spinSpeed;

    private LootDropResult _drop;
    private Node3D? _player;
    private Action<LootDropResult>? _onPickedUp;
    private bool _pickedUp;

    private Node3D _mesh = null!;
    private Label3D _label = null!;
    private ImmediateMesh _trailMesh = null!;
    private readonly List<Vector3> _trailPoints = new(MaxTrailPoints);

    public static LootDropVisual Spawn(
        Node parent,
        Vector3 originWorldPosition,
        Vector3 landingWorldPosition,
        LootDropResult drop,
        Node3D? player,
        Action<LootDropResult>? onPickedUp)
    {
        var root = new LootDropVisual
        {
            Name = $"Loot_{drop.ItemId}",
            _startPos = new Vector3(originWorldPosition.X, 0.85f, originWorldPosition.Z),
            _landPos = new Vector3(landingWorldPosition.X, 0.0f, landingWorldPosition.Z),
            _spinSpeed = (float)GD.RandRange(4.0, 7.0),
            _drop = drop,
            _player = player,
            _onPickedUp = onPickedUp
        };

        var itemMat = new StandardMaterial3D
        {
            AlbedoColor = drop.Color,
            EmissionEnabled = true,
            Emission = drop.Color,
            EmissionEnergyMultiplier = 0.35f,
            Metallic = 0.78f,
            Roughness = 0.24f
        };

        root._mesh = drop.Kind switch
        {
            LootDropKind.CraftStone => CreateStoneVisual(itemMat),
            LootDropKind.UpgradeCurrency => CreateIngotVisual(itemMat),
            LootDropKind.PassiveOrb => CreateOrbVisual(itemMat),
            _ => CreateCoinVisual(itemMat)
        };
        root._mesh.Position = new Vector3(0.0f, 0.30f, 0.0f);
        root._mesh.Rotation = new Vector3(0.0f, (float)GD.RandRange(0.0, Mathf.Tau), 0.0f);
        root._mesh.Scale = Vector3.One * (0.25f * VisualScale);

        Color labelColor = drop.Color;
        labelColor.A = 0.0f;

        root._label = new Label3D
        {
            Text = $"{drop.DisplayName} x{drop.Quantity}",
            Position = new Vector3(0.0f, 0.85f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 30,
            OutlineSize = 8,
            Modulate = labelColor,
            OutlineModulate = new Color(0.06f, 0.06f, 0.06f, 0.0f),
            PixelSize = 0.009f
        };

        root._trailMesh = new ImmediateMesh();
        var trailMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        var trailInstance = new MeshInstance3D
        {
            Name = "PickupTrail",
            TopLevel = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = root._trailMesh,
            MaterialOverride = trailMat
        };

        root.AddChild(root._mesh);
        root.AddChild(root._label);
        root.AddChild(trailInstance);

        parent.AddChild(root);
        root.GlobalPosition = root._startPos;
        return root;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;

        switch (_phase)
        {
            case Phase.Dropping:
                ProcessDropping(dt);
                break;
            case Phase.Settling:
                if (_elapsed >= SettleDuration)
                {
                    StartPickupFlight();
                }
                break;
            case Phase.FlyingToPlayer:
                ProcessPickupFlight(dt);
                break;
        }
    }

    private void ProcessDropping(float dt)
    {
        float t = Mathf.Clamp(_elapsed / DropDuration, 0.0f, 1.0f);
        float easeOut = 1.0f - (1.0f - t) * (1.0f - t);

        Vector3 pos = _startPos.Lerp(_landPos, easeOut);
        pos.Y += Mathf.Sin(t * Mathf.Pi) * DropArcHeight;
        GlobalPosition = pos;

        float scale = Mathf.Lerp(0.25f, 1.0f, Mathf.Min(1.0f, t * 2.5f)) * VisualScale;
        _mesh.Scale = Vector3.One * scale;
        _mesh.RotateY(_spinSpeed * dt * (1.0f - t));
        SetLabelAlpha(Mathf.Clamp((t - 0.55f) / 0.45f, 0.0f, 1.0f));

        if (t >= 1.0f)
        {
            GlobalPosition = _landPos;
            _mesh.Scale = Vector3.One * VisualScale;
            SetLabelAlpha(1.0f);
            _elapsed = 0.0f;
            _phase = Phase.Settling;
        }
    }

    private void StartPickupFlight()
    {
        if (_player == null || !IsInstanceValid(_player))
        {
            SetProcess(false);
            return;
        }

        _elapsed = 0.0f;
        _phase = Phase.FlyingToPlayer;
        _trailPoints.Clear();
        _trailPoints.Add(GlobalPosition + new Vector3(0.0f, 0.25f, 0.0f));
    }

    private void ProcessPickupFlight(float dt)
    {
        if (_player == null || !IsInstanceValid(_player))
        {
            QueueFree();
            return;
        }

        float t = Mathf.Clamp(_elapsed / PickupDuration, 0.0f, 1.0f);
        // Accelerate smoothly into the moving player.
        float easeIn = t * t;

        Vector3 targetPos = _player.GlobalPosition + new Vector3(0.0f, 1.0f, 0.0f);
        Vector3 pos = _landPos.Lerp(targetPos, easeIn);
        pos.Y += Mathf.Sin(t * Mathf.Pi) * PickupArcHeight;
        GlobalPosition = pos;

        _mesh.RotateY(_spinSpeed * 1.4f * dt);
        _mesh.Scale = Vector3.One * (Mathf.Lerp(1.0f, 0.35f, t * t) * VisualScale);
        SetLabelAlpha(Mathf.Clamp(1.0f - t * 2.2f, 0.0f, 1.0f));

        UpdateTrail(pos + new Vector3(0.0f, 0.20f, 0.0f));

        if (t >= 1.0f)
        {
            CompletePickup();
            QueueFree();
        }
    }

    public override void _ExitTree()
    {
        if (!_pickedUp && _drop.Kind == LootDropKind.PassiveOrb)
        {
            CompletePickup();
        }
    }

    private void CompletePickup()
    {
        if (_pickedUp) return;
        _pickedUp = true;
        _onPickedUp?.Invoke(_drop);
    }

    private void UpdateTrail(Vector3 headPoint)
    {
        if (_trailPoints.Count == 0 || _trailPoints[_trailPoints.Count - 1].DistanceSquaredTo(headPoint) > 0.005f)
        {
            _trailPoints.Add(headPoint);
            if (_trailPoints.Count > MaxTrailPoints)
            {
                _trailPoints.RemoveAt(0);
            }
        }

        _trailMesh.ClearSurfaces();
        if (_trailPoints.Count < 2)
        {
            return;
        }

        _trailMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        int count = _trailPoints.Count;
        for (int i = 0; i < count; i++)
        {
            float ratio = i / (float)(count - 1);
            Vector3 current = _trailPoints[i];
            Vector3 tangent = i < count - 1
                ? _trailPoints[i + 1] - current
                : current - _trailPoints[i - 1];

            Vector3 side = tangent.Cross(Vector3.Up);
            if (side.LengthSquared() < 0.0001f)
            {
                side = Vector3.Right;
            }
            side = side.Normalized() * (TrailHalfWidth * ratio);

            Color c = _drop.Color;
            c.A = ratio * 0.72f;

            _trailMesh.SurfaceSetColor(c);
            _trailMesh.SurfaceAddVertex(current - side);
            _trailMesh.SurfaceSetColor(c);
            _trailMesh.SurfaceAddVertex(current + side);
        }

        _trailMesh.SurfaceEnd();
    }

    private static Node3D CreateIngotVisual(Material ingotMaterial)
    {
        var pivot = new Node3D { Name = "IngotPivot" };
        var bar = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.36f, 0.16f, 0.22f), Material = ingotMaterial },
            RotationDegrees = new Vector3(18.0f, 25.0f, 0.0f)
        };
        pivot.AddChild(bar);
        return pivot;
    }

    private static Node3D CreateOrbVisual(Material orbMaterial)
    {
        var pivot = new Node3D { Name = "PassiveOrbPivot" };
        var sphere = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 16, Rings = 10, Material = orbMaterial }
        };
        pivot.AddChild(sphere);
        return pivot;
    }

    private static Node3D CreateStoneVisual(Material stoneMaterial)
    {
        var pivot = new Node3D { Name = "StonePivot" };
        var crystal = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.24f, 0.34f, 0.24f), Material = stoneMaterial },
            RotationDegrees = new Vector3(35.0f, 45.0f, 35.0f)
        };
        pivot.AddChild(crystal);
        return pivot;
    }

    private static Node3D CreateCoinVisual(Material coinMaterial)
    {
        var pivot = new Node3D { Name = "CoinPivot" };
        _coinScene ??= ResourceLoader.Load<PackedScene>(CoinModelPath);
        if (_coinScene?.Instantiate() is Node3D coinInstance)
        {
            // Stand the coin upright at a slight tilt so it spins cleanly in the air and on pickup.
            coinInstance.RotationDegrees = new Vector3(82.0f, 0.0f, 0.0f);
            coinInstance.Scale = Vector3.One * 1.15f;
            ApplyMaterialRecursive(coinInstance, coinMaterial);
            pivot.AddChild(coinInstance);
            return pivot;
        }

        pivot.AddChild(new MeshInstance3D
        {
            RotationDegrees = new Vector3(82.0f, 0.0f, 0.0f),
            Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.06f, RadialSegments = 12, Material = coinMaterial }
        });
        return pivot;
    }

    private static void ApplyMaterialRecursive(Node node, Material material)
    {
        if (node is MeshInstance3D meshInstance)
        {
            meshInstance.MaterialOverride = material;
        }

        foreach (Node child in node.GetChildren())
        {
            ApplyMaterialRecursive(child, material);
        }
    }

    private void SetLabelAlpha(float alpha)
    {
        Color mod = _label.Modulate;
        mod.A = alpha;
        _label.Modulate = mod;

        Color outline = _label.OutlineModulate;
        outline.A = alpha;
        _label.OutlineModulate = outline;
    }
}
