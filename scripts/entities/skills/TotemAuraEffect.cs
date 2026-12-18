using System;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed partial class TotemAuraEffect : Node3D
{
    private const string NodeName = "ActiveTotemAura";
    private const int RingSegments = 40;

    private Player _player = null!;
    private PlayerBalanceConfig _config = null!;
    private TotemAuraSkillDefinition _def = null!;
    private float _tickTimer;
    private float _pulseElapsed = 1.0f;

    private MeshInstance3D _fillDisc = null!;
    private MeshInstance3D _ringOutline = null!;
    private MeshInstance3D _pulseRing = null!;
    private StandardMaterial3D _fillMat = null!;
    private StandardMaterial3D _ringMat = null!;
    private StandardMaterial3D _pulseMat = null!;
    private DamageType _lastColorType = (DamageType)(-1);

    public static void SyncForPlayer(Player player, PlayerBalanceConfig config)
    {
        TotemAuraSkillDefinition? def = FindDefinition();
        bool shouldBeActive = DebugTestState.TotemAuraEnabled
            && !player.IsDead
            && player.HasAuraEligibleWeapon
            && def != null;

        TotemAuraEffect? existing = player.GetNodeOrNull<TotemAuraEffect>(NodeName);
        if (!shouldBeActive)
        {
            if (existing != null && IsInstanceValid(existing))
            {
                existing.QueueFree();
            }
            return;
        }

        if (existing != null && IsInstanceValid(existing))
        {
            existing._def = def!;
            existing._config = config;
            return;
        }

        var aura = new TotemAuraEffect
        {
            Name = NodeName,
            _player = player,
            _config = config,
            _def = def!
        };
        aura.BuildVisuals();
        player.AddChild(aura);
        aura.TriggerPulse();
    }

    public static void ActivateOrRefresh(Player player, PlayerBalanceConfig config, TotemAuraSkillDefinition def)
    {
        SyncForPlayer(player, config);
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(_player)
            || _player.IsDead
            || !DebugTestState.TotemAuraEnabled
            || !_player.HasAuraEligibleWeapon)
        {
            QueueFree();
            return;
        }

        float dt = (float)delta;
        AggregatedPlayerStats agg = _player.Inventory.GetAggregatedStats(_config);
        DamageType primaryType = agg.Weapon.PrimaryDamageType;
        SyncColors(primaryType);

        float radius = _player.GetEffectiveSkillRadius(_def.Radius);
        _fillDisc.Scale = new Vector3(radius, 1.0f, radius);
        _ringOutline.Scale = new Vector3(radius, 1.0f, radius);

        float pulseDuration = 0.35f;
        if (_pulseElapsed < pulseDuration)
        {
            _pulseElapsed += dt;
            float t = Mathf.Clamp(_pulseElapsed / pulseDuration, 0.0f, 1.0f);
            float pulseScale = Mathf.Lerp(radius * 0.25f, radius, t);
            _pulseRing.Visible = true;
            _pulseRing.Scale = new Vector3(pulseScale, 1.0f, pulseScale);
            Color pc = _pulseMat.AlbedoColor;
            pc.A = 0.72f * (1.0f - t);
            _pulseMat.AlbedoColor = pc;
        }
        else
        {
            _pulseRing.Visible = false;
        }

        float rateScale = primaryType == DamageType.Physical
            ? MathF.Max(0.25f, agg.Weapon.AttackSpeed)
            : MathF.Max(0.25f, 1.0f + agg.CooldownRecoveryPercent / 100.0f);
        float interval = MathF.Max(0.15f, _def.TickIntervalSeconds / rateScale);

        _tickTimer -= dt;
        if (_tickTimer <= 0.0f)
        {
            _tickTimer = interval;
            TriggerPulse(agg);
        }
    }

    private void TriggerPulse(AggregatedPlayerStats? cachedStats = null)
    {
        if (!IsInstanceValid(_player) || _player.IsDead)
        {
            return;
        }

        AggregatedPlayerStats agg = cachedStats ?? _player.Inventory.GetAggregatedStats(_config);
        DamageType primaryType = agg.Weapon.PrimaryDamageType;
        float rateScale = primaryType == DamageType.Physical
            ? MathF.Max(0.25f, agg.Weapon.AttackSpeed)
            : MathF.Max(0.25f, 1.0f + agg.CooldownRecoveryPercent / 100.0f);
        _tickTimer = MathF.Max(0.15f, _def.TickIntervalSeconds / rateScale);
        _pulseElapsed = 0.0f;

        SkillAreaHelper.ApplyAreaDamage(
            _player,
            _config,
            _def,
            _player.GlobalPosition,
            Vector3.Forward,
            coneAngleDeg: 360.0f,
            damageTypeOverride: primaryType);
    }

    private static TotemAuraSkillDefinition? FindDefinition()
    {
        foreach (SkillDefinition skill in SkillDataLoader.Get().Skills)
        {
            if (skill is TotemAuraSkillDefinition totemDef)
            {
                return totemDef;
            }
        }
        return null;
    }

    private void SyncColors(DamageType primaryType)
    {
        if (_lastColorType == primaryType)
        {
            return;
        }

        _lastColorType = primaryType;
        Color baseColor = primaryType == DamageType.Physical
            ? Color.FromHtml("#E87A42")
            : Color.FromHtml("#7CE8FF");

        _fillMat.AlbedoColor = new Color(baseColor.R, baseColor.G, baseColor.B, 0.14f);
        _ringMat.AlbedoColor = new Color(baseColor.R, baseColor.G, baseColor.B, 0.72f);
        _pulseMat.AlbedoColor = new Color(baseColor.R, baseColor.G, baseColor.B, 0.72f);
    }

    private void BuildVisuals()
    {
        Position = new Vector3(0.0f, 0.06f, 0.0f);

        _fillMat = CreateUnshadedMat(new Color(0.5f, 0.9f, 1.0f, 0.14f));
        _ringMat = CreateUnshadedMat(new Color(0.5f, 0.9f, 1.0f, 0.72f));
        _pulseMat = CreateUnshadedMat(new Color(0.5f, 0.9f, 1.0f, 0.72f));

        _fillDisc = new MeshInstance3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new CylinderMesh
            {
                TopRadius = 1.0f,
                BottomRadius = 1.0f,
                Height = 0.01f,
                RadialSegments = RingSegments,
                Material = _fillMat
            }
        };

        Mesh unitRing = BuildUnitRingOutline();
        _ringOutline = new MeshInstance3D
        {
            Position = new Vector3(0.0f, 0.01f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = unitRing,
            MaterialOverride = _ringMat
        };

        _pulseRing = new MeshInstance3D
        {
            Position = new Vector3(0.0f, 0.02f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = unitRing,
            MaterialOverride = _pulseMat,
            Visible = false
        };

        AddChild(_fillDisc);
        AddChild(_ringOutline);
        AddChild(_pulseRing);
    }

    private static ImmediateMesh BuildUnitRingOutline()
    {
        var mesh = new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
        for (int i = 0; i <= RingSegments; i++)
        {
            float a = MathF.Tau * (i / (float)RingSegments);
            mesh.SurfaceAddVertex(new Vector3(MathF.Cos(a), 0.0f, MathF.Sin(a)));
        }
        mesh.SurfaceEnd();
        return mesh;
    }

    private static StandardMaterial3D CreateUnshadedMat(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        NoDepthTest = true,
        AlbedoColor = color
    };
}
