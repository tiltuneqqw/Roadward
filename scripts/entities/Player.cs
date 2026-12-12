using System;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Entities;

public partial class Player : CharacterBody3D
{
    private PlayerBalanceConfig _config = new();
    private NavigationAgent3D _navAgent = null!;
    private Node3D? _visualRoot;

    private Enemy? _currentTarget;
    private float _attackTimer;
    private float _retargetTimer;
    private float _attackPulseTimer;

    public override void _Ready()
    {
        _config = BalanceLoader.Get().Player;
        _navAgent = GetNode<NavigationAgent3D>("NavigationAgent3D");
        _visualRoot = GetNodeOrNull<Node3D>("VisualRoot");

        _navAgent.PathDesiredDistance = 0.45f;
        _navAgent.TargetDesiredDistance = Mathf.Max(0.5f, _config.AttackRange * 0.85f);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        UpdateTimers(dt);
        UpdateAttackPulse(dt);

        // Wait until NavigationServer3D has synced the baked arena NavMesh.
        if (NavigationServer3D.MapGetIterationId(_navAgent.GetNavigationMap()) == 0)
        {
            return;
        }

        RefreshTargetIfNeeded();

        if (!IsValidTarget(_currentTarget))
        {
            Velocity = Vector3.Zero;
            MoveAndSlide();
            return;
        }

        float distanceToTarget = HorizontalDistance(GlobalPosition, _currentTarget!.GlobalPosition);
        if (distanceToTarget <= _config.AttackRange)
        {
            Velocity = Vector3.Zero;
            MoveAndSlide();
            FacePoint(_currentTarget.GlobalPosition, dt);
            TryAttack(_currentTarget);
            return;
        }

        MoveTowardTarget(_currentTarget, dt);
    }

    private void UpdateTimers(float dt)
    {
        if (_attackTimer > 0.0f)
        {
            _attackTimer = Mathf.Max(0.0f, _attackTimer - dt);
        }

        if (_retargetTimer > 0.0f)
        {
            _retargetTimer = Mathf.Max(0.0f, _retargetTimer - dt);
        }
    }

    private void RefreshTargetIfNeeded()
    {
        if (IsValidTarget(_currentTarget) && _retargetTimer > 0.0f)
        {
            return;
        }

        _currentTarget = FindNearestEnemy();
        _retargetTimer = _config.RetargetInterval;
    }

    private Enemy? FindNearestEnemy()
    {
        Enemy? nearest = null;
        float nearestDistSq = float.MaxValue;

        foreach (Node node in GetTree().GetNodesInGroup(Enemy.GroupName))
        {
            if (node is not Enemy enemy || !IsValidTarget(enemy))
            {
                continue;
            }

            float distSq = GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition);
            if (distSq < nearestDistSq)
            {
                nearestDistSq = distSq;
                nearest = enemy;
            }
        }

        return nearest;
    }

    private void MoveTowardTarget(Enemy target, float dt)
    {
        _navAgent.TargetPosition = target.GlobalPosition;
        Vector3 nextPoint = _navAgent.GetNextPathPosition();

        Vector3 direction = nextPoint - GlobalPosition;
        direction.Y = 0.0f;

        if (direction.LengthSquared() < 0.001f)
        {
            Velocity = Vector3.Zero;
            MoveAndSlide();
            return;
        }

        direction = direction.Normalized();
        Velocity = direction * _config.MoveSpeed;
        MoveAndSlide();
        FacePoint(GlobalPosition + direction, dt);
    }

    private void TryAttack(Enemy target)
    {
        if (_attackTimer > 0.0f)
        {
            return;
        }

        target.TakeDamage(_config.AttackDamage);
        _attackTimer = _config.AttackCooldown;
        _attackPulseTimer = 0.14f;
    }

    private void UpdateAttackPulse(float dt)
    {
        if (_visualRoot == null)
        {
            return;
        }

        if (_attackPulseTimer > 0.0f)
        {
            _attackPulseTimer = Mathf.Max(0.0f, _attackPulseTimer - dt);
            float t = _attackPulseTimer / 0.14f;
            float lungeZ = -0.22f * Mathf.Sin(t * Mathf.Pi);
            _visualRoot.Position = new Vector3(0.0f, 0.0f, lungeZ);
        }
        else if (_visualRoot.Position != Vector3.Zero)
        {
            _visualRoot.Position = Vector3.Zero;
        }
    }

    private void FacePoint(Vector3 worldPoint, float dt)
    {
        Vector3 flatDir = worldPoint - GlobalPosition;
        flatDir.Y = 0.0f;
        if (flatDir.LengthSquared() < 0.0001f)
        {
            return;
        }

        float targetYaw = MathF.Atan2(-flatDir.X, -flatDir.Z);
        float weight = 1.0f - MathF.Exp(-_config.TurnSpeed * dt);
        float newYaw = Mathf.LerpAngle(Rotation.Y, targetYaw, weight);
        Rotation = new Vector3(0.0f, newYaw, 0.0f);
    }

    private static bool IsValidTarget(Enemy? enemy)
    {
        return enemy != null && IsInstanceValid(enemy) && enemy.IsAlive;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
