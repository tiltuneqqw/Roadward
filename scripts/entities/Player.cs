using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities;

public partial class Player : CharacterBody3D
{
    private PlayerBalanceConfig _config = new();
    private NavigationAgent3D _navAgent = null!;

    private IReadOnlyList<MobPack> _packs = Array.Empty<MobPack>();
    private MapRunHud? _hud;
    private int _currentPackIndex;
    private bool _runCompleted;

    private Enemy? _currentTarget;
    private float _attackTimer;
    private float _retargetTimer;

    public override void _Ready()
    {
        _config = BalanceLoader.Get().Player;
        _navAgent = GetNode<NavigationAgent3D>("NavigationAgent3D");

        _navAgent.PathDesiredDistance = 0.55f;
        _navAgent.TargetDesiredDistance = Mathf.Max(0.5f, _config.AttackRange * 0.85f);
    }

    public void StartMapRun(IReadOnlyList<MobPack> packs, MapRunHud? hud)
    {
        _packs = packs;
        _hud = hud;
        _currentPackIndex = 0;
        _runCompleted = packs.Count == 0;
        _currentTarget = null;

        NotifyCurrentPack();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        UpdateTimers(dt);

        if (_runCompleted || _packs.Count == 0)
        {
            StopMovement();
            return;
        }

        // Wait until NavigationServer3D has synced the baked map NavMesh.
        if (NavigationServer3D.MapGetIterationId(_navAgent.GetNavigationMap()) == 0)
        {
            return;
        }

        AdvancePackIfCleared();
        if (_runCompleted)
        {
            StopMovement();
            return;
        }

        MobPack activePack = _packs[_currentPackIndex];
        RefreshTargetInPack(activePack);

        if (!IsValidTarget(_currentTarget))
        {
            StopMovement();
            return;
        }

        float distanceToTarget = HorizontalDistance(GlobalPosition, _currentTarget!.GlobalPosition);
        if (distanceToTarget <= _config.AttackRange)
        {
            StopMovement();
            FacePoint(_currentTarget.GlobalPosition, dt);
            TryAttack(_currentTarget);
            return;
        }

        MoveTowardPoint(_currentTarget.GlobalPosition, dt);
    }

    private void AdvancePackIfCleared()
    {
        while (_currentPackIndex < _packs.Count && _packs[_currentPackIndex].IsCleared)
        {
            _currentPackIndex++;
            _currentTarget = null;

            if (_currentPackIndex >= _packs.Count)
            {
                _runCompleted = true;
                _hud?.SetMapCleared();
                return;
            }

            NotifyCurrentPack();
        }
    }

    private void NotifyCurrentPack()
    {
        if (_hud == null || _currentPackIndex >= _packs.Count)
        {
            return;
        }

        _hud.SetActivePack(_packs[_currentPackIndex]);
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

    private void RefreshTargetInPack(MobPack pack)
    {
        if (IsValidTarget(_currentTarget) && _retargetTimer > 0.0f)
        {
            return;
        }

        _currentTarget = pack.FindNearestAliveMember(GlobalPosition);
        _retargetTimer = _config.RetargetInterval;
    }

    private void MoveTowardPoint(Vector3 destination, float dt)
    {
        _navAgent.TargetPosition = destination;
        Vector3 nextPoint = _navAgent.GetNextPathPosition();

        Vector3 direction = nextPoint - GlobalPosition;
        direction.Y = 0.0f;

        if (direction.LengthSquared() < 0.001f)
        {
            StopMovement();
            return;
        }

        direction = direction.Normalized();
        Velocity = direction * _config.MoveSpeed;
        MoveAndSlide();
        FacePoint(GlobalPosition + direction, dt);
    }

    private void StopMovement()
    {
        Velocity = Vector3.Zero;
        MoveAndSlide();
    }

    private void TryAttack(Enemy target)
    {
        if (_attackTimer > 0.0f)
        {
            return;
        }

        target.TakeDamage(_config.AttackDamage, _config.OneShotStub);
        _attackTimer = _config.AttackCooldown;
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
