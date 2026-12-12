using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities;

public partial class Enemy : CharacterBody3D
{
    public const string GroupName = "enemies";

    [Export]
    public int MaxHpOverride { get; set; }

    public int MaxHp { get; private set; }
    public int CurrentHp { get; private set; }
    public bool IsAlive { get; private set; } = true;

    private MeshInstance3D? _bodyMesh;
    private StandardMaterial3D? _runtimeMaterial;
    private Color _baseColor = new(0.88f, 0.29f, 0.29f);
    private float _hitFlashTimer;

    public override void _Ready()
    {
        MaxHp = MaxHpOverride > 0 ? MaxHpOverride : BalanceLoader.Get().Enemy.MaxHp;
        CurrentHp = MaxHp;
        AddToGroup(GroupName);

        _bodyMesh = GetNodeOrNull<MeshInstance3D>("BodyMesh");
        if (_bodyMesh?.GetActiveMaterial(0) is StandardMaterial3D sourceMat)
        {
            _runtimeMaterial = (StandardMaterial3D)sourceMat.Duplicate();
            _baseColor = _runtimeMaterial.AlbedoColor;
            _bodyMesh.SetSurfaceOverrideMaterial(0, _runtimeMaterial);
        }
    }

    public override void _Process(double delta)
    {
        if (_hitFlashTimer <= 0.0f || _runtimeMaterial == null)
        {
            return;
        }

        _hitFlashTimer -= (float)delta;
        if (_hitFlashTimer <= 0.0f)
        {
            _runtimeMaterial.AlbedoColor = _baseColor;
        }
    }

    public void TakeDamage(int amount)
    {
        if (!IsAlive || amount <= 0)
        {
            return;
        }

        CurrentHp = Mathf.Max(0, CurrentHp - amount);

        Node spawnParent = GetTree().CurrentScene ?? GetParent();
        Vector3 popupPos = GlobalPosition + new Vector3(0.0f, 2.2f, 0.0f);
        FloatingDamageNumber.Spawn(spawnParent, popupPos, amount);

        if (CurrentHp <= 0)
        {
            Die();
            return;
        }

        TriggerHitFlash();
    }

    private void TriggerHitFlash()
    {
        if (_runtimeMaterial == null)
        {
            return;
        }

        _runtimeMaterial.AlbedoColor = Colors.White;
        _hitFlashTimer = 0.10f;
    }

    private void Die()
    {
        IsAlive = false;
        RemoveFromGroup(GroupName);
        QueueFree();
    }
}
