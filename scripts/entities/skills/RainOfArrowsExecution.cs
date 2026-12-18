using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities.Skills;

public sealed class RainOfArrowsExecution : ISkillExecution
{
    private readonly RainOfArrowsSkillDefinition _def;
    private readonly Enemy _target;
    private Vector3 _targetPos;
    private float _windupRemaining;
    private readonly bool _allowMove;

    public bool AllowsPlayerMovement => _allowMove;

    public RainOfArrowsExecution(
        RainOfArrowsSkillDefinition def,
        Player player,
        PlayerBalanceConfig balanceConfig,
        Enemy target)
    {
        _def = def;
        _target = target;
        _targetPos = target.GlobalPosition;

        AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
        _allowMove = agg.NoWindupAndCastWhileMoving;
        float attackSpeed = MathF.Max(0.25f, agg.Weapon.AttackSpeed);
        _windupRemaining = _allowMove ? 0.0f : MathF.Max(0.05f, def.WindupSeconds / attackSpeed);

        FacePoint(player, _targetPos);
        if (!_allowMove)
        {
            player.PlayActionAnimation("Ranged_Bow_Draw_Up", Mathf.Clamp(attackSpeed * 1.35f, 0.9f, 2.8f), restart: true);
        }
    }

    public bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller)
    {
        if (GodotObject.IsInstanceValid(_target) && _target.IsAlive)
        {
            _targetPos = _target.GlobalPosition;
        }
        FacePoint(player, _targetPos);

        _windupRemaining -= dt;
        if (_windupRemaining > 0.0f)
        {
            return true;
        }

        AggregatedPlayerStats agg = player.Inventory.GetAggregatedStats(balanceConfig);
        float attackSpeed = MathF.Max(0.25f, agg.Weapon.AttackSpeed);
        player.PlayActionAnimation("Ranged_Bow_Release_Up", Mathf.Clamp(attackSpeed * 1.6f, 1.1f, 3.2f), restart: true);

        Node scene = player.GetTree().CurrentScene ?? player.GetParent();
        RainOfArrowsVolley.Spawn(scene, player, balanceConfig, _def, _targetPos, agg);

        controller.TriggerGlobalDelay(attackSpeed);
        player.TriggerAttackRecovery(attackSpeed);
        return false;
    }

    public void Cancel(Player player)
    {
    }

    private static void FacePoint(Player player, Vector3 worldPos)
    {
        Vector3 dir = worldPos - player.GlobalPosition;
        dir.Y = 0.0f;
        if (dir.LengthSquared() > 0.0001f)
        {
            player.Rotation = new Vector3(0.0f, MathF.Atan2(-dir.X, -dir.Z), 0.0f);
        }
    }
}

internal sealed partial class RainOfArrowsVolley : Node3D
{
    private const string ArrowModelPath = "res://assets/weapons/arrow_bow.gltf";

    private sealed class FallingArrow
    {
        public Node3D Visual = null!;
        public Vector3 LandingPos;
        public float Y;
    }

    private sealed class ImpactRing
    {
        public MeshInstance3D Mesh = null!;
        public StandardMaterial3D Mat = null!;
        public float Elapsed;
    }

        private Player _owner = null!;
        private PlayerBalanceConfig _config = null!;
        private RainOfArrowsSkillDefinition _def = null!;
        private Vector3 _center;
        private float _zoneRadius;
        private float _impactRadius;
        private float _fallSpeed;
        private float _spawnInterval;
        private float _spawnTimer;
        private int _remainingToSpawn;

        private readonly List<FallingArrow> _arrows = new();
        private readonly List<ImpactRing> _rings = new();

        public static void Spawn(
            Node parent,
            Player owner,
            PlayerBalanceConfig config,
            RainOfArrowsSkillDefinition def,
            Vector3 center,
            AggregatedPlayerStats agg)
        {
            float zoneRadius = owner.GetEffectiveSkillRadius(def.Radius);
            float impactRadius = owner.GetEffectiveSkillRadius(def.ArrowImpactRadius);
            int totalArrows = Math.Max(1, def.ArrowCount + Math.Max(0, agg.AdditionalProjectiles));

            if (DebugTestState.IsHitboxObservedForSkill(def.Id))
            {
                SkillHitboxDebugVisual.SpawnSector(
                    parent,
                    center,
                    Vector3.Forward,
                    zoneRadius,
                    360.0f,
                    ActiveSkillScanDebug.PickSkillColor(def));
            }

            var volley = new RainOfArrowsVolley
            {
                Name = "RainOfArrowsVolley",
                _owner = owner,
                _config = config,
                _def = def,
                _center = new Vector3(center.X, 0.0f, center.Z),
                _zoneRadius = zoneRadius,
                _impactRadius = impactRadius,
                _fallSpeed = MathF.Max(10.0f, agg.ProjectileSpeed),
                _spawnInterval = totalArrows > 1 ? MathF.Max(0.01f, def.RainDuration / (totalArrows - 1)) : 0.0f,
                _remainingToSpawn = totalArrows
            };

            parent.AddChild(volley);
            volley.SpawnNextArrow();
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;

            if (_remainingToSpawn > 0)
            {
                _spawnTimer -= dt;
                while (_remainingToSpawn > 0 && _spawnTimer <= 0.0f)
                {
                    SpawnNextArrow();
                    _spawnTimer += _spawnInterval;
                }
            }

            for (int i = _arrows.Count - 1; i >= 0; i--)
            {
                FallingArrow arrow = _arrows[i];
                arrow.Y -= _fallSpeed * dt;
                if (arrow.Y <= 0.1f)
                {
                    ApplyArrowImpact(arrow.LandingPos);
                    arrow.Visual.QueueFree();
                    _arrows.RemoveAt(i);
                }
                else
                {
                    arrow.Visual.GlobalPosition = new Vector3(arrow.LandingPos.X, arrow.Y, arrow.LandingPos.Z);
                }
            }

            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                ImpactRing ring = _rings[i];
                ring.Elapsed += dt;
                float t = Mathf.Clamp(ring.Elapsed / 0.25f, 0.0f, 1.0f);
                ring.Mesh.Scale = Vector3.One * Mathf.Lerp(0.45f, 1.15f, t);
                Color c = ring.Mat.AlbedoColor;
                c.A = 0.65f * (1.0f - t);
                ring.Mat.AlbedoColor = c;
                if (t >= 1.0f)
                {
                    ring.Mesh.QueueFree();
                    _rings.RemoveAt(i);
                }
            }

            if (_remainingToSpawn <= 0 && _arrows.Count == 0 && _rings.Count == 0)
            {
                QueueFree();
            }
        }

        private void SpawnNextArrow()
        {
            _remainingToSpawn--;
            float angle = GD.Randf() * MathF.Tau;
            float dist = MathF.Sqrt(GD.Randf()) * _zoneRadius;
            Vector3 landing = _center + new Vector3(MathF.Cos(angle) * dist, 0.0f, MathF.Sin(angle) * dist);
            float startY = MathF.Max(2.0f, _def.DropHeight);

            var holder = new Node3D { Name = "RainArrow" };
            PackedScene? scene = ResourceLoader.Load<PackedScene>(ArrowModelPath);
            if (scene?.Instantiate() is Node3D model)
            {
                // arrow_bow.gltf tip points +Z; rotate +90 deg X so tip points straight down (-Y).
                model.RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f);
                model.Scale = Vector3.One * 1.3f;
                holder.AddChild(model);
            }

            AddChild(holder);
            holder.GlobalPosition = new Vector3(landing.X, startY, landing.Z);
            _arrows.Add(new FallingArrow { Visual = holder, LandingPos = landing, Y = startY });
        }

        private void ApplyArrowImpact(Vector3 landingPos)
        {
            SpawnImpactRing(landingPos);
            if (!IsInstanceValid(_owner) || _owner.IsDead)
            {
                return;
            }

            foreach (Node node in GetTree().GetNodesInGroup(Enemy.GroupName))
            {
                if (node is not Enemy enemy || !IsInstanceValid(enemy) || !enemy.IsAlive)
                {
                    continue;
                }

                float dx = enemy.GlobalPosition.X - landingPos.X;
                float dz = enemy.GlobalPosition.Z - landingPos.Z;
                float hitR = _impactRadius + enemy.CollisionRadius;
                if (dx * dx + dz * dz > hitR * hitR)
                {
                    continue;
                }

                bool isBackAttack = enemy.IsBackAttackFrom(_owner.GlobalPosition);
                int dmg = _owner.Inventory.RollPhysicalDamage(_config, _def.DamageMultiplier, out bool isCrit, isBackAttack, DamageType.Physical, isSkill: true);
                string source = isBackAttack ? $"{_def.DisplayName} Back" : _def.DisplayName;
                _owner.DealDamageToEnemy(enemy, dmg, isCrit, source, DamageType.Physical);
            }
        }

        private void SpawnImpactRing(Vector3 pos)
        {
            var mat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(0.55f, 0.96f, 0.72f, 0.65f)
            };
            var ringMesh = new CylinderMesh
            {
                TopRadius = _impactRadius,
                BottomRadius = _impactRadius,
                Height = 0.03f,
                RadialSegments = 18,
                Material = mat
            };
            var inst = new MeshInstance3D
            {
                Mesh = ringMesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(pos.X, 0.06f, pos.Z)
            };
            AddChild(inst);
            _rings.Add(new ImpactRing { Mesh = inst, Mat = mat });
        }
}
