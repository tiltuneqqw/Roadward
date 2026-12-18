using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities;

public partial class PlayerProjectile : Node3D
{
    private const string ArrowModelPath = "res://assets/weapons/arrow_bow.gltf";
    private const float ArrowHeight = 1.15f;
    private const float ArrowScale = 1.25f;

    private Player _owner = null!;
    private PlayerBalanceConfig _config = null!;
    private Enemy? _homingTarget;
    private Vector3 _direction = Vector3.Forward;
    private Vector3 _impactOrigin;
    private float _speed = 18.0f;
    private float _hitRadius = 0.65f;
    private float _chainRadius = 6.5f;
    private float _maxLifetime = 2.5f;
    private float _maxRange = 10.0f;
    private float _distanceTraveled;
    private float _chainChancePercent;
    private int _chainBonusJumps;
    private bool _isPrimaryShot;
    private bool _pierceAll;
    private bool _isSkill;
    private float _damageMultiplier = 1.0f;
    private string _skillSourceName = string.Empty;
    private DamageType _damageType = DamageType.Physical;
    private WeaponElement _element = WeaponElement.None;
    private string _hitLabel = "Bow";
    private float _fireSplashRadius;
    private float _fireSplashDamagePercent;
    private float _earthStunSeconds;
    private Node3D? _spinningMesh;
    private bool _hasRolledChain;
    private bool _isChained;
    private int _remainingChainJumps;
    private float _elapsed;
    private readonly HashSet<Enemy> _hitEnemies = new();

    public static void SpawnVolley(
        Node parent,
        Player owner,
        PlayerBalanceConfig config,
        Vector3 spawnOrigin,
        Enemy primaryTarget,
        AggregatedPlayerStats stats)
    {
        SpawnVolleyInternal(parent, owner, config, spawnOrigin, primaryTarget, stats, DamageType.Physical, "Bow", WeaponElement.None, useOrbVisual: false);
    }

    public static void SpawnMagicVolley(
        Node parent,
        Player owner,
        PlayerBalanceConfig config,
        Vector3 spawnOrigin,
        Enemy primaryTarget,
        AggregatedPlayerStats stats,
        WeaponElement element)
    {
        string hitLabel = element == WeaponElement.None ? "Magic" : element.ToString();
        SpawnVolleyInternal(parent, owner, config, spawnOrigin, primaryTarget, stats, DamageType.Magical, hitLabel, element, useOrbVisual: true);
    }

    private static void SpawnVolleyInternal(
        Node parent,
        Player owner,
        PlayerBalanceConfig config,
        Vector3 spawnOrigin,
        Enemy primaryTarget,
        AggregatedPlayerStats stats,
        DamageType damageType,
        string hitLabel,
        WeaponElement element,
        bool useOrbVisual)
    {
        Vector3 toTarget = primaryTarget.GlobalPosition - spawnOrigin;
        toTarget.Y = 0.0f;
        Vector3 baseDir = toTarget.LengthSquared() > 0.0001f
            ? toTarget.Normalized()
            : -owner.GlobalTransform.Basis.Z.Normalized();
        baseDir.Y = 0.0f;
        if (baseDir.LengthSquared() < 0.0001f)
        {
            baseDir = Vector3.Forward;
        }
        baseDir = baseDir.Normalized();

        int count = 1 + Math.Max(0, stats.AdditionalProjectiles);
        float spreadRad = Mathf.DegToRad(MathF.Max(1.0f, config.BowMultishotSpreadDegrees));
        float maxRange = owner.GetEffectiveProjectileRange();
        Vector3 launchPos = new(spawnOrigin.X, ArrowHeight, spawnOrigin.Z);

        for (int i = 0; i < count; i++)
        {
            float offsetSteps = i - (count - 1) * 0.5f;
            float angle = offsetSteps * spreadRad;
            Vector3 dir = MathF.Abs(angle) < 0.0001f ? baseDir : baseDir.Rotated(Vector3.Up, angle).Normalized();
            bool isCenter = MathF.Abs(offsetSteps) < 0.001f;
            bool isPrimary = isCenter || (count % 2 == 0 && i == count / 2);
            Enemy? homing = isCenter ? primaryTarget : null;

            SpawnSingle(parent, owner, config, launchPos, dir, homing, stats, maxRange, isPrimary, damageType, hitLabel, element, useOrbVisual);
        }
    }

    public static void SpawnPiercingShot(
        Node parent,
        Player owner,
        PlayerBalanceConfig config,
        Vector3 launchOrigin,
        Vector3 direction,
        float speed,
        float hitRadius,
        float maxRange,
        float damageMultiplier,
        string sourceName)
    {
        Vector3 dir = direction;
        dir.Y = 0.0f;
        dir = dir.LengthSquared() > 0.0001f ? dir.Normalized() : Vector3.Forward;

        float effectiveSpeed = MathF.Max(2.0f, speed);
        float effectiveRange = MathF.Max(0.5f, maxRange);
        var proj = new PlayerProjectile
        {
            Name = "ChargedArrow",
            _owner = owner,
            _config = config,
            _direction = dir,
            _impactOrigin = owner.GlobalPosition,
            _speed = effectiveSpeed,
            _hitRadius = MathF.Max(0.15f, hitRadius),
            _maxRange = effectiveRange,
            _maxLifetime = MathF.Max(1.0f, effectiveRange / effectiveSpeed + 0.5f),
            _pierceAll = true,
            _isSkill = true,
            _damageMultiplier = MathF.Max(0.1f, damageMultiplier),
            _skillSourceName = sourceName
        };

        AttachVisual(proj, isCharged: true);
        parent.AddChild(proj);
        proj.GlobalPosition = new Vector3(launchOrigin.X, ArrowHeight, launchOrigin.Z);
        proj.OrientAlong(dir);
    }

    private static void SpawnSingle(
        Node parent,
        Player owner,
        PlayerBalanceConfig config,
        Vector3 launchPos,
        Vector3 direction,
        Enemy? homingTarget,
        AggregatedPlayerStats stats,
        float maxRange,
        bool isPrimaryShot,
        DamageType damageType,
        string hitLabel,
        WeaponElement element,
        bool useOrbVisual)
    {
        float speed = MathF.Max(2.0f, stats.ProjectileSpeed);
        float fireSplashRadius = 0.0f;
        float fireSplashPct = 0.0f;
        float earthStun = 0.0f;

        if (element == WeaponElement.Fire)
        {
            speed = MathF.Max(2.0f, speed * MathF.Max(0.15f, config.FireProjectileSpeedMultiplier));
            fireSplashRadius = owner.GetEffectiveSkillRadius(config.FireSplashRadius);
            fireSplashPct = MathF.Max(0.0f, config.FireSplashDamagePercent);
        }
        else if (element == WeaponElement.Earth)
        {
            earthStun = MathF.Max(0.0f, config.EarthMicroStunSeconds);
        }

        var proj = new PlayerProjectile
        {
            Name = useOrbVisual ? "PlayerMagicOrb" : "PlayerArrow",
            _owner = owner,
            _config = config,
            _homingTarget = homingTarget,
            _direction = direction,
            _impactOrigin = owner.GlobalPosition,
            _speed = speed,
            _hitRadius = MathF.Max(0.15f, config.BowArrowHitRadius),
            _chainRadius = MathF.Max(0.5f, config.BowArrowChainRadius),
            _maxLifetime = MathF.Max(0.25f, config.BowArrowMaxLifetime),
            _maxRange = MathF.Max(0.5f, maxRange),
            _chainChancePercent = stats.ProjectileChainChancePercent,
            _chainBonusJumps = Math.Max(0, stats.ProjectileChainBonusJumps),
            _isPrimaryShot = isPrimaryShot,
            _damageType = damageType,
            _element = element,
            _hitLabel = hitLabel,
            _fireSplashRadius = fireSplashRadius,
            _fireSplashDamagePercent = fireSplashPct,
            _earthStunSeconds = earthStun
        };

        if (useOrbVisual && element == WeaponElement.Earth)
        {
            proj._spinningMesh = AttachEarthBoulderVisual(proj);
        }
        else if (useOrbVisual)
        {
            AttachMagicOrbVisual(proj, HeroWeaponVisuals.GetElementColor(element), isFire: element == WeaponElement.Fire);
        }
        else
        {
            AttachVisual(proj, isCharged: false);
        }
        parent.AddChild(proj);
        proj.GlobalPosition = launchPos;
        proj.OrientAlong(direction);
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(_owner) || _owner.IsDead)
        {
            QueueFree();
            return;
        }

        float dt = (float)delta;
        _elapsed += dt;
        if (_elapsed >= _maxLifetime)
        {
            QueueFree();
            return;
        }

        if (_homingTarget != null && IsInstanceValid(_homingTarget) && _homingTarget.IsAlive)
        {
            Vector3 toTarget = _homingTarget.GlobalPosition - GlobalPosition;
            toTarget.Y = 0.0f;
            if (toTarget.LengthSquared() > 0.0001f)
            {
                _direction = toTarget.Normalized();
            }
        }
        else
        {
            _homingTarget = null;
        }

        Vector3 prevPos = GlobalPosition;
        float stepDistance = _speed * dt;
        Vector3 nextPos = prevPos + _direction * stepDistance;
        nextPos.Y = ArrowHeight;

        if (_pierceAll)
        {
            DealPiercingHits(prevPos, nextPos);
        }
        else
        {
            Enemy? hitEnemy = FindFirstHitEnemy(prevPos, nextPos);
            if (hitEnemy != null)
            {
                HandleImpact(hitEnemy);
                return;
            }
        }

        _distanceTraveled += stepDistance;
        if (_distanceTraveled >= _maxRange)
        {
            QueueFree();
            return;
        }

        GlobalPosition = nextPos;
        OrientAlong(_direction);
        if (_spinningMesh != null && IsInstanceValid(_spinningMesh))
        {
            _spinningMesh.Rotation += new Vector3(8.5f * dt, 6.2f * dt, 0.0f);
        }
    }

    private void DealPiercingHits(Vector3 segStart, Vector3 segEnd)
    {
        var hits = new List<(Enemy Enemy, float T)>();
        foreach (Node node in GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy enemy || !IsInstanceValid(enemy) || !enemy.IsAlive || _hitEnemies.Contains(enemy))
            {
                continue;
            }

            float maxDist = _hitRadius + enemy.CollisionRadius;
            if (SegmentHitsPointXZ(segStart, segEnd, enemy.GlobalPosition, maxDist, out float t))
            {
                hits.Add((enemy, t));
            }
        }

        if (hits.Count == 0)
        {
            return;
        }

        hits.Sort((a, b) => a.T.CompareTo(b.T));
        for (int i = 0; i < hits.Count; i++)
        {
            Enemy enemy = hits[i].Enemy;
            if (!IsInstanceValid(enemy) || !enemy.IsAlive)
            {
                continue;
            }

            _hitEnemies.Add(enemy);
            bool isBackAttack = enemy.IsBackAttackFrom(_impactOrigin);
            int damage = _owner.Inventory.RollPhysicalDamage(_config, _damageMultiplier, out bool isCrit, isBackAttack, DamageType.Physical, isSkill: _isSkill);
            string baseLabel = string.IsNullOrEmpty(_skillSourceName) ? "Bow" : _skillSourceName;
            string source = isBackAttack ? $"{baseLabel} Back" : baseLabel;
            _owner.DealDamageToEnemy(enemy, damage, isCrit, source, DamageType.Physical, isBasicAttack: false);
        }
    }

    private Enemy? FindFirstHitEnemy(Vector3 segStart, Vector3 segEnd)
    {
        Enemy? best = null;
        float bestT = float.MaxValue;

        foreach (Node node in GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy enemy || !IsInstanceValid(enemy) || !enemy.IsAlive || _hitEnemies.Contains(enemy))
            {
                continue;
            }

            float maxDist = _hitRadius + enemy.CollisionRadius;
            if (SegmentHitsPointXZ(segStart, segEnd, enemy.GlobalPosition, maxDist, out float t) && t < bestT)
            {
                bestT = t;
                best = enemy;
            }
        }

        return best;
    }

    private void HandleImpact(Enemy hitEnemy)
    {
        _hitEnemies.Add(hitEnemy);

        bool isBackAttack = hitEnemy.IsBackAttackFrom(_impactOrigin);
        int damage = _owner.Inventory.RollPhysicalDamage(_config, 1.0f, out bool isCrit, isBackAttack, _damageType, isSkill: false);
        string source = _isChained
            ? (isBackAttack ? "Chain Back" : "Chain")
            : (isBackAttack ? $"{_hitLabel} Back" : _hitLabel);

        _owner.DealDamageToEnemy(
            hitEnemy,
            damage,
            isCrit,
            source,
            _damageType,
            isBasicAttack: _isPrimaryShot && !_isChained);

        Node scene = GetTree().CurrentScene ?? GetParent();
        if (_fireSplashRadius > 0.0f && _fireSplashDamagePercent > 0.0f)
        {
            ElementalVfx.SpawnFireSplash(scene, hitEnemy.GlobalPosition, _fireSplashRadius);
            int splashDmg = Math.Max(1, Mathf.RoundToInt(damage * (_fireSplashDamagePercent / 100.0f)));
            ApplyFireSplash(scene, hitEnemy, splashDmg);
        }

        if (_earthStunSeconds > 0.0f)
        {
            hitEnemy.ApplyStun(_earthStunSeconds);
            ElementalVfx.SpawnEarthImpact(scene, hitEnemy.GlobalPosition);
        }

        if (_element is WeaponElement.Fire or WeaponElement.Earth)
        {
            _owner.Skills.TryTriggerElementalProc(_owner, _config, _element, hitEnemy.GlobalPosition);
        }

        // Chain roll happens only once on the initial hit from the player; chained hits never re-trigger Chain.
        if (!_hasRolledChain)
        {
            _hasRolledChain = true;
            if (_chainChancePercent > 0.0f && GD.Randf() * 100.0f < _chainChancePercent)
            {
                _remainingChainJumps = 1 + _chainBonusJumps;
            }
        }

        if (_remainingChainJumps > 0)
        {
            Enemy? nextTarget = FindNearestChainTarget(hitEnemy.GlobalPosition);
            if (nextTarget != null)
            {
                _remainingChainJumps--;
                _isChained = true;
                _homingTarget = nextTarget;
                _impactOrigin = hitEnemy.GlobalPosition;
                _elapsed = 0.0f;
                _distanceTraveled = 0.0f;
                _maxRange = MathF.Max(_maxRange, _chainRadius + 1.5f);

                GlobalPosition = new Vector3(hitEnemy.GlobalPosition.X, ArrowHeight, hitEnemy.GlobalPosition.Z);
                Vector3 toNext = nextTarget.GlobalPosition - GlobalPosition;
                toNext.Y = 0.0f;
                if (toNext.LengthSquared() > 0.0001f)
                {
                    _direction = toNext.Normalized();
                    OrientAlong(_direction);
                }
                return;
            }
        }

        QueueFree();
    }

    private Enemy? FindNearestChainTarget(Vector3 fromPos)
    {
        Enemy? nearest = null;
        float bestDistSq = _chainRadius * _chainRadius;

        foreach (Node node in GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy candidate || !IsInstanceValid(candidate) || !candidate.IsAlive || _hitEnemies.Contains(candidate))
            {
                continue;
            }

            float dx = candidate.GlobalPosition.X - fromPos.X;
            float dz = candidate.GlobalPosition.Z - fromPos.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                nearest = candidate;
            }
        }

        return nearest;
    }

    private void OrientAlong(Vector3 direction)
    {
        if (direction.LengthSquared() < 0.0001f)
        {
            return;
        }

        float yaw = MathF.Atan2(direction.X, direction.Z);
        Rotation = new Vector3(0.0f, yaw, 0.0f);
    }

    private static bool SegmentHitsPointXZ(Vector3 a, Vector3 b, Vector3 p, float radius, out float t)
    {
        float abx = b.X - a.X;
        float abz = b.Z - a.Z;
        float lenSq = abx * abx + abz * abz;
        if (lenSq < 0.000001f)
        {
            t = 0.0f;
            float dx0 = p.X - a.X;
            float dz0 = p.Z - a.Z;
            return dx0 * dx0 + dz0 * dz0 <= radius * radius;
        }

        float apx = p.X - a.X;
        float apz = p.Z - a.Z;
        t = Math.Clamp((apx * abx + apz * abz) / lenSq, 0.0f, 1.0f);
        float cx = a.X + abx * t - p.X;
        float cz = a.Z + abz * t - p.Z;
        return cx * cx + cz * cz <= radius * radius;
    }

    private void ApplyFireSplash(Node scene, Enemy primaryHit, int splashDamage)
    {
        Vector3 origin = primaryHit.GlobalPosition;
        foreach (Node node in scene.GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy other || other == primaryHit || !IsInstanceValid(other) || !other.IsAlive)
            {
                continue;
            }

            float dx = other.GlobalPosition.X - origin.X;
            float dz = other.GlobalPosition.Z - origin.Z;
            float maxDist = _fireSplashRadius + other.CollisionRadius;
            if (dx * dx + dz * dz <= maxDist * maxDist)
            {
                _owner.DealDamageToEnemy(other, splashDamage, isCrit: false, "Fire Splash", DamageType.Magical, isBasicAttack: false);
            }
        }
    }

    private static MeshInstance3D AttachEarthBoulderVisual(PlayerProjectile proj)
    {
        var rockMat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml("#9E7B4F"),
            Roughness = 0.85f
        };

        var boulder = new MeshInstance3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh { Radius = 0.25f, Height = 0.46f, RadialSegments = 6, Rings = 4, Material = rockMat }
        };
        proj.AddChild(boulder);

        var trailMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.76f, 0.58f, 0.32f, 0.52f)
        };
        proj.AddChild(new MeshInstance3D
        {
            Position = new Vector3(0.0f, 0.0f, -0.35f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.12f, 0.58f), Material = trailMat }
        });

        return boulder;
    }

    private static void AttachMagicOrbVisual(PlayerProjectile proj, Color color, bool isFire)
    {
        var orbMat = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 2.1f,
            Roughness = 0.2f
        };

        float radius = isFire ? 0.28f : 0.20f;
        proj.AddChild(new MeshInstance3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2.0f, RadialSegments = 10, Rings = 6, Material = orbMat }
        });

        Color streakColor = color;
        streakColor.A = 0.72f;
        var streakMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = streakColor
        };

        proj.AddChild(new MeshInstance3D
        {
            Position = new Vector3(0.0f, 0.0f, -0.38f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new BoxMesh { Size = new Vector3(isFire ? 0.16f : 0.11f, isFire ? 0.16f : 0.11f, 0.68f), Material = streakMat }
        });
    }

    private static void AttachVisual(PlayerProjectile proj, bool isCharged)
    {
        PackedScene? scene = ResourceLoader.Load<PackedScene>(ArrowModelPath);
        if (scene?.Instantiate() is Node3D model)
        {
            model.Scale = Vector3.One * (isCharged ? 2.0f : ArrowScale);
            proj.AddChild(model);
        }

        Color streakColor = isCharged
            ? new Color(0.55f, 0.96f, 1.0f, 0.85f)
            : new Color(1.0f, 0.94f, 0.72f, 0.62f);

        var streakMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = streakColor
        };

        proj.AddChild(new MeshInstance3D
        {
            Position = new Vector3(0.0f, 0.0f, isCharged ? -0.95f : -0.52f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new BoxMesh
            {
                Size = isCharged ? new Vector3(0.14f, 0.14f, 1.6f) : new Vector3(0.045f, 0.045f, 0.78f),
                Material = streakMat
            }
        });
    }
}
