using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed partial class ElementalProcEffect : Node3D
{
    private enum Mode { Meteor, SkyBolt, StoneSpire }

    private Player _owner = null!;
    private PlayerBalanceConfig _config = null!;
    private ElementalProcSkillDefinition _def = null!;
    private Mode _mode;
    private Enemy? _targetEnemy;
    private Vector3 _targetPos;
    private float _effectiveRadius;
    private float _fallSpeed;
    private float _heightY;
    private float _elapsed;
    private bool _impactApplied;

    private Node3D? _fallingNode;
    private MeshInstance3D? _groundFlash;
    private StandardMaterial3D? _groundFlashMat;
    private Node3D? _spireRoot;

    public static void Spawn(
        Node parent,
        Player owner,
        PlayerBalanceConfig config,
        ElementalProcSkillDefinition def,
        Vector3 targetPos)
    {
        float radius = owner.GetEffectiveSkillRadius(def.Radius);
        AggregatedPlayerStats agg = owner.Inventory.GetAggregatedStats(config);
        float castMult = def.ScaleFallSpeedWithAttackSpeed
            ? MathF.Max(0.25f, agg.Weapon.AttackSpeed * (def.TriggerElement == WeaponElement.Fire ? MathF.Max(0.15f, config.FireCastSpeedMultiplier) : 1.0f))
            : 1.0f;

        Mode mode = def.TriggerElement switch
        {
            WeaponElement.Lightning => Mode.SkyBolt,
            WeaponElement.Earth => Mode.StoneSpire,
            _ => Mode.Meteor
        };

        var effect = new ElementalProcEffect
        {
            Name = $"Proc_{def.Id}",
            _owner = owner,
            _config = config,
            _def = def,
            _mode = mode,
            _targetPos = new Vector3(targetPos.X, 0.0f, targetPos.Z),
            _effectiveRadius = radius,
            _fallSpeed = MathF.Max(1.0f, def.FallSpeed * castMult),
            _heightY = MathF.Max(0.5f, def.DropHeight)
        };

        parent.AddChild(effect);
        effect.GlobalPosition = effect._targetPos;
        effect.InitializeVisuals();
    }

    public static void SpawnTargetedSkyBolt(
        Node parent,
        Player owner,
        PlayerBalanceConfig config,
        ElementalProcSkillDefinition def,
        Enemy target)
    {
        Vector3 pos = new(target.GlobalPosition.X, 0.0f, target.GlobalPosition.Z);
        var effect = new ElementalProcEffect
        {
            Name = $"Proc_{def.Id}",
            _owner = owner,
            _config = config,
            _def = def,
            _mode = Mode.SkyBolt,
            _targetEnemy = target,
            _targetPos = pos,
            _effectiveRadius = 0.75f,
            _fallSpeed = MathF.Max(1.0f, def.FallSpeed),
            _heightY = MathF.Max(0.5f, def.DropHeight)
        };

        parent.AddChild(effect);
        effect.GlobalPosition = pos;
        effect.InitializeVisuals();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;

        switch (_mode)
        {
            case Mode.Meteor:
                TickMeteor(dt);
                break;
            case Mode.SkyBolt:
                TickSkyBolt(dt);
                break;
            case Mode.StoneSpire:
                TickStoneSpire();
                break;
        }
    }

    private void InitializeVisuals()
    {
        if (_mode == Mode.Meteor)
        {
            AttachGroundRing(new Color(1.0f, 0.42f, 0.14f, 0.28f), _effectiveRadius);
            var meteorMat = new StandardMaterial3D
            {
                AlbedoColor = Color.FromHtml("#FF5A1F"),
                EmissionEnabled = true,
                Emission = Color.FromHtml("#FF4500"),
                EmissionEnergyMultiplier = 2.4f,
                Roughness = 0.35f
            };
            _fallingNode = new MeshInstance3D
            {
                Position = new Vector3(0.0f, _heightY, 0.0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = new SphereMesh { Radius = 0.68f, Height = 1.36f, RadialSegments = 10, Rings = 6, Material = meteorMat }
            };
            AddChild(_fallingNode);
            return;
        }

        if (_mode == Mode.SkyBolt)
        {
            var boltMat = CreateUnshadedMat(new Color(0.65f, 0.96f, 1.0f, 0.95f));
            _fallingNode = new MeshInstance3D
            {
                Position = new Vector3(0.0f, _heightY, 0.0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = new BoxMesh { Size = new Vector3(0.18f, 1.4f, 0.18f), Material = boltMat }
            };
            AddChild(_fallingNode);
            return;
        }

        BuildStoneSpire();
        _impactApplied = true;
        ApplyAreaHit();
        ElementalVfx.SpawnEarthImpact(GetParent(), _targetPos);
    }

    private void TickMeteor(float dt)
    {
        _heightY -= _fallSpeed * dt;
        if (_fallingNode != null)
        {
            _fallingNode.Position = new Vector3(0.0f, MathF.Max(0.4f, _heightY), 0.0f);
            _fallingNode.Rotation += new Vector3(4.5f * dt, 3.0f * dt, 0.0f);
        }

        if (_groundFlash != null && _groundFlashMat != null)
        {
            float pulse = 0.24f + 0.12f * MathF.Sin(_elapsed * 10.0f);
            Color c = _groundFlashMat.AlbedoColor;
            c.A = pulse;
            _groundFlashMat.AlbedoColor = c;
        }

        if (_heightY <= 0.4f)
        {
            ApplyAreaHit();
            ElementalVfx.SpawnFireSplash(GetParent(), _targetPos, _effectiveRadius);
            QueueFree();
        }
    }

    private void TickSkyBolt(float dt)
    {
        if (!_impactApplied)
        {
            if (_targetEnemy != null && IsInstanceValid(_targetEnemy) && _targetEnemy.IsAlive)
            {
                _targetPos = new Vector3(_targetEnemy.GlobalPosition.X, 0.0f, _targetEnemy.GlobalPosition.Z);
                GlobalPosition = _targetPos;
            }

            _heightY -= _fallSpeed * dt;
            if (_fallingNode != null)
            {
                _fallingNode.Position = new Vector3(0.0f, MathF.Max(0.4f, _heightY), 0.0f);
            }

            if (_heightY > 0.4f)
            {
                return;
            }

            _impactApplied = true;
            _elapsed = 0.0f;
            if (_fallingNode != null)
            {
                _fallingNode.QueueFree();
                _fallingNode = null;
            }

            Node parent = GetParent();
            var strandA = new List<Vector3> { _targetPos + new Vector3(-0.12f, 0.0f, 0.08f), _targetPos };
            var strandB = new List<Vector3> { _targetPos + new Vector3(0.14f, 0.0f, -0.10f), _targetPos };
            SpawnVerticalBolt(parent, _targetPos, height: 12.0f);
            ElementalVfx.SpawnLightningChain(parent, strandA);
            ElementalVfx.SpawnLightningChain(parent, strandB);
            AttachGroundRing(new Color(0.55f, 0.96f, 1.0f, 0.55f), _effectiveRadius);

            if (_targetEnemy != null)
            {
                ApplySingleTargetHit(_targetEnemy);
            }
            else
            {
                ApplyAreaHit();
            }
            return;
        }

        float t = Mathf.Clamp(_elapsed / 0.24f, 0.0f, 1.0f);
        if (_groundFlashMat != null)
        {
            Color c = _groundFlashMat.AlbedoColor;
            c.A = 0.55f * (1.0f - t);
            _groundFlashMat.AlbedoColor = c;
        }
        if (t >= 1.0f)
        {
            QueueFree();
        }
    }

    private void TickStoneSpire()
    {
        if (_spireRoot == null)
        {
            QueueFree();
            return;
        }

        const float riseDur = 0.16f;
        const float lingerDur = 1.00f;
        const float sinkDur = 0.35f;

        if (_elapsed < riseDur)
        {
            float t = _elapsed / riseDur;
            _spireRoot.Scale = new Vector3(1.0f, Mathf.Lerp(0.05f, 1.0f, t), 1.0f);
            return;
        }

        if (_elapsed < riseDur + lingerDur)
        {
            _spireRoot.Scale = Vector3.One;
            return;
        }

        float sinkT = (_elapsed - riseDur - lingerDur) / sinkDur;
        if (sinkT >= 1.0f)
        {
            QueueFree();
            return;
        }

        _spireRoot.Scale = new Vector3(1.0f, Mathf.Lerp(1.0f, 0.02f, sinkT), 1.0f);
    }

    private void BuildStoneSpire()
    {
        AttachGroundRing(new Color(0.78f, 0.60f, 0.30f, 0.26f), _effectiveRadius);
        _spireRoot = new Node3D { Name = "StoneSpires", Scale = new Vector3(1.0f, 0.05f, 1.0f) };
        var mat = new StandardMaterial3D { AlbedoColor = Color.FromHtml("#8B6E46"), Roughness = 0.88f };

        (Vector3 Offset, Vector3 Size, Vector3 RotDeg)[] pillars =
        {
            (new Vector3(0.0f, 0.95f, 0.0f), new Vector3(0.85f, 2.1f, 0.85f), new Vector3(6.0f, 15.0f, -5.0f)),
            (new Vector3(0.55f, 0.65f, 0.35f), new Vector3(0.60f, 1.45f, 0.60f), new Vector3(14.0f, 40.0f, -18.0f)),
            (new Vector3(-0.55f, 0.60f, 0.30f), new Vector3(0.55f, 1.35f, 0.55f), new Vector3(12.0f, -25.0f, 20.0f)),
            (new Vector3(0.05f, 0.55f, -0.60f), new Vector3(0.62f, 1.25f, 0.62f), new Vector3(-18.0f, 10.0f, 8.0f))
        };

        for (int i = 0; i < pillars.Length; i++)
        {
            _spireRoot.AddChild(new MeshInstance3D
            {
                Position = pillars[i].Offset,
                RotationDegrees = pillars[i].RotDeg,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = new BoxMesh { Size = pillars[i].Size, Material = mat }
            });
        }

        AddChild(_spireRoot);
    }

    private void ApplyAreaHit()
    {
        if (!IsInstanceValid(_owner) || _owner.IsDead)
        {
            return;
        }

        SkillAreaHelper.ApplyAreaDamage(
            _owner,
            _config,
            _def,
            _targetPos,
            Vector3.Forward,
            coneAngleDeg: 360.0f,
            damageTypeOverride: DamageType.Magical,
            stunDurationSeconds: _def.StunDurationSeconds);
    }

    private void ApplySingleTargetHit(Enemy target)
    {
        if (!IsInstanceValid(_owner) || _owner.IsDead || !IsInstanceValid(target) || !target.IsAlive)
        {
            return;
        }

        float dmgMult = _def.DamageMultiplier;
        AggregatedPlayerStats agg = _owner.Inventory.GetAggregatedStats(_config);
        if (agg.SingleTargetAoeToMoreDmgPercent > 0.0f && agg.AreaOfEffectPercent > 0.0f)
        {
            dmgMult *= 1.0f + (agg.AreaOfEffectPercent * (agg.SingleTargetAoeToMoreDmgPercent / 100.0f)) / 100.0f;
        }

        bool isBackAttack = target.IsBackAttackFrom(_owner.GlobalPosition);
        int damage = _owner.Inventory.RollPhysicalDamage(_config, dmgMult, out bool isCrit, isBackAttack, DamageType.Magical, isSkill: true);
        string source = isBackAttack ? $"{_def.DisplayName} Back" : _def.DisplayName;
        _owner.DealDamageToEnemy(target, damage, isCrit, source, DamageType.Magical);
    }

    private void AttachGroundRing(Color color, float radius)
    {
        _groundFlashMat = CreateUnshadedMat(color);
        _groundFlash = new MeshInstance3D
        {
            Position = new Vector3(0.0f, 0.06f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new CylinderMesh
            {
                TopRadius = radius,
                BottomRadius = radius,
                Height = 0.02f,
                RadialSegments = 28,
                Material = _groundFlashMat
            }
        };
        AddChild(_groundFlash);
    }

    private static void SpawnVerticalBolt(Node parent, Vector3 pos, float height)
    {
        var vfx = new ElementalProcSkyBolt { Name = "SkyBoltBeam" };
        vfx.Initialize(pos, height);
        parent.AddChild(vfx);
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

internal sealed partial class ElementalProcSkyBolt : Node3D
{
    private float _elapsed;
    private StandardMaterial3D _mat = null!;

    public void Initialize(Vector3 targetPos, float height)
    {
        _mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.75f, 0.98f, 1.0f, 0.95f)
        };

        var mesh = new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        Vector3 prev = new(0.0f, height, 0.0f);
        for (int i = 1; i <= 8; i++)
        {
            float y = Mathf.Lerp(height, 0.2f, i / 8.0f);
            float jitter = i < 8 ? 0.28f : 0.0f;
            Vector3 next = new((float)GD.RandRange(-jitter, jitter), y, (float)GD.RandRange(-jitter, jitter));
            mesh.SurfaceAddVertex(prev);
            mesh.SurfaceAddVertex(next);
            prev = next;
        }
        mesh.SurfaceEnd();

        AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = _mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        GlobalPosition = new Vector3(targetPos.X, 0.0f, targetPos.Z);
    }

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;
        float t = Mathf.Clamp(_elapsed / 0.22f, 0.0f, 1.0f);
        Color c = _mat.AlbedoColor;
        c.A = 0.95f * (1.0f - t);
        _mat.AlbedoColor = c;
        if (t >= 1.0f)
        {
            QueueFree();
        }
    }
}
