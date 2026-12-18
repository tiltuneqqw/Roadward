using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Entities;

public partial class Enemy : CharacterBody3D
{
    public const string GroupName = "enemies";

    public string TemplateId { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = "Mob";
    public MobRarity Rarity { get; private set; } = MobRarity.Normal;
    public int Level { get; private set; } = 1;
    public int MaxHp { get; private set; } = 100;
    public int CurrentHp { get; private set; } = 100;
    public int EffectiveAttackDamage { get; private set; } = 3;
    public float EffectiveAttackSpeed { get; private set; } = 1.0f;
    public float BlockChancePercent { get; private set; }
    public float CollisionRadius { get; private set; } = 0.42f;
    public bool IsAlive { get; private set; } = true;

    private MapRunContext? _runContext;
    private MobPack? _pack;
    private WorldHealthBar? _healthBar;
    private Label3D? _nameTag;
    private ContactShadow? _contactShadow;
    private CollisionShape3D? _collider;
    private EnemyCombatBrain? _brain;

    public static Enemy CreatePlaceholder(MobTemplate template, int mobLevel, MapRunContext runContext, MobPack? pack = null)
    {
        var enemy = new Enemy
        {
            TemplateId = template.Id,
            DisplayName = template.DisplayName,
            Rarity = template.Rarity,
            Level = mobLevel,
            MaxHp = template.BaseHp,
            CurrentHp = template.BaseHp,
            EffectiveAttackDamage = template.AttackDamage,
            EffectiveAttackSpeed = template.AttackSpeed,
            _runContext = runContext,
            _pack = pack
        };

        float scale = Mathf.Max(0.6f, template.Scale);
        float radius = 0.42f * scale;
        float visualHeight = 2.15f * scale;
        enemy.CollisionRadius = radius;

        bool modelAttached = TryAttachModel(enemy, template, scale, out AnimationPlayer? animPlayer, out string initialIdle);
        if (!modelAttached)
        {
            visualHeight = 1.75f * scale;
            AttachFallbackCapsule(enemy, template, radius, visualHeight);
        }

        // Scale enemy HP & damage by both area level (~2.5x HP / ~2.1x DMG from Lv.1 to Lv.5) and difficulty multiplier.
        int levelDelta = System.Math.Max(0, mobLevel - 1);
        float hpLevelMult = MathF.Pow(MathF.Max(1.0f, runContext.LevelHpGrowthFactor), levelDelta);
        float dmgLevelMult = MathF.Pow(MathF.Max(1.0f, runContext.LevelDamageGrowthFactor), levelDelta);
        float difficultyMult = Mathf.Max(0.1f, runContext.Difficulty);

        enemy.MaxHp = Mathf.Max(1, Mathf.RoundToInt(enemy.MaxHp * hpLevelMult * difficultyMult));
        enemy.CurrentHp = enemy.MaxHp;
        enemy.EffectiveAttackDamage = Mathf.Max(1, Mathf.RoundToInt(enemy.EffectiveAttackDamage * dmgLevelMult * difficultyMult));

        enemy._collider = new CollisionShape3D
        {
            Name = "CollisionShape3D",
            Position = new Vector3(0.0f, visualHeight * 0.5f, 0.0f),
            Shape = new CapsuleShape3D { Radius = radius, Height = visualHeight }
        };
        enemy.AddChild(enemy._collider);

        enemy._contactShadow = ContactShadow.Create(1.30f * scale);
        enemy.AddChild(enemy._contactShadow);

        float barWidth = template.Rarity switch
        {
            MobRarity.Boss => 1.85f,
            MobRarity.Rare => 1.45f,
            MobRarity.Magic => 1.25f,
            _ => 1.10f
        };
        Color barColor = template.Rarity == MobRarity.Boss
            ? new Color(0.88f, 0.22f, 0.48f)
            : new Color(0.90f, 0.25f, 0.25f);

        float barY = visualHeight + 0.35f;
        enemy._healthBar = WorldHealthBar.Create(new Vector3(0.0f, barY, 0.0f), barWidth, barColor);
        enemy._healthBar.SetHealth(enemy.CurrentHp, enemy.MaxHp);
        enemy.AddChild(enemy._healthBar);

        enemy._nameTag = new Label3D
        {
            Name = "NameTag",
            Text = template.DisplayName,
            Position = new Vector3(0.0f, barY + 0.56f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = template.Rarity == MobRarity.Boss ? 36 : 28,
            OutlineSize = 8,
            Modulate = Color.FromHtml(template.ColorHex),
            OutlineModulate = new Color(0.05f, 0.05f, 0.06f, 0.95f),
            PixelSize = 0.009f
        };
        enemy.AddChild(enemy._nameTag);

        enemy._brain = new EnemyCombatBrain(enemy, template, runContext, pack, animPlayer, initialIdle);
        return enemy;
    }

    public override void _Ready()
    {
        AddToGroup(GroupName);
    }

    public override void _PhysicsProcess(double delta)
    {
        _brain?.PhysicsTick((float)delta);
    }

    public void OnPackAggroed()
    {
        _brain?.OnPackAggroed();
    }

    public void ApplyStun(float durationSeconds)
    {
        if (IsAlive && durationSeconds > 0.0f)
        {
            _brain?.ApplyStun(durationSeconds);
        }
    }

    // KayKit enemies face +Z; hitting from the rear ~150-deg sector counts as a Back Attack.
    public bool IsBackAttackFrom(Vector3 attackerWorldPos)
    {
        Vector3 enemyForward = GlobalTransform.Basis.Z;
        enemyForward.Y = 0.0f;
        if (enemyForward.LengthSquared() < 0.0001f)
        {
            return false;
        }

        Vector3 toAttacker = attackerWorldPos - GlobalPosition;
        toAttacker.Y = 0.0f;
        if (toAttacker.LengthSquared() < 0.0001f)
        {
            return false;
        }

        return enemyForward.Normalized().Dot(toAttacker.Normalized()) < -0.25f;
    }

    public void TakeDamage(
        int amount,
        bool oneShot = false,
        bool isCrit = false,
        string? source = null,
        DamageType damageType = DamageType.Physical,
        bool bypassBlock = false)
    {
        if (!IsAlive)
        {
            return;
        }

        // Taking a hit immediately aggros the whole pack.
        if (_pack != null)
        {
            _pack.TriggerPackAggro();
        }
        else
        {
            OnPackAggroed();
        }

        Node spawnParent = GetTree().CurrentScene ?? GetParent();
        Vector3 popupPos = GlobalPosition + new Vector3(0.0f, 2.3f, 0.0f);

        // Shield block: blocks Physical attacks & skills, never Magical (unless bypassed by crit passive).
        if (!oneShot && !bypassBlock && damageType == DamageType.Physical && BlockChancePercent > 0.0f && GD.Randf() * 100.0f < BlockChancePercent)
        {
            FloatingDamageNumber.SpawnText(spawnParent, popupPos, "Blocked!", new Color(0.86f, 0.90f, 0.98f), 40);
            _brain?.OnBlockedHit();
            return;
        }

        int appliedDamage = oneShot ? CurrentHp : Mathf.Max(0, amount);
        if (appliedDamage <= 0)
        {
            return;
        }

        CurrentHp = Mathf.Max(0, CurrentHp - appliedDamage);
        _healthBar?.SetHealth(CurrentHp, MaxHp);

        FloatingDamageNumber.Spawn(spawnParent, popupPos, appliedDamage, isCrit, source);

        if (CurrentHp <= 0)
        {
            Die(spawnParent);
        }
    }

    private void Die(Node spawnParent)
    {
        IsAlive = false;
        RemoveFromGroup(GroupName);

        if (_healthBar != null) _healthBar.Visible = false;
        if (_nameTag != null) _nameTag.Visible = false;
        if (_contactShadow != null) _contactShadow.Visible = false;
        if (_collider != null) _collider.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);

        if (_runContext != null)
        {
            _runContext.OnEnemyKilled?.Invoke(GlobalPosition, Level, Rarity);

            List<LootDropResult> drops = LootResolver.RollDrops(_runContext, Level, Rarity);
            for (int i = 0; i < drops.Count; i++)
            {
                LootDropResult drop = drops[i];
                Vector3 scatter = new(
                    (float)GD.RandRange(-1.1, 1.1),
                    0.0f,
                    (float)GD.RandRange(-1.1, 1.1)
                );
                LootDropVisual.Spawn(
                    spawnParent,
                    GlobalPosition,
                    GlobalPosition + scatter,
                    drop,
                    _runContext.PlayerNode,
                    _runContext.OnLootPickedUp
                );
            }
        }

        if (_brain != null)
        {
            _brain.OnDied();
        }
        else
        {
            QueueFree();
        }
    }

    private static bool TryAttachModel(
        Enemy enemy,
        MobTemplate template,
        float scale,
        out AnimationPlayer? animPlayer,
        out string initialIdle)
    {
        animPlayer = null;
        initialIdle = "Skeletons_Idle";

        if (string.IsNullOrWhiteSpace(template.ModelPath))
        {
            return false;
        }

        PackedScene? scene = ResourceLoader.Load<PackedScene>(template.ModelPath);
        if (scene?.Instantiate() is not Node3D modelRoot)
        {
            return false;
        }

        modelRoot.Name = "VisualModel";
        modelRoot.Scale = Vector3.One * scale;
        enemy.AddChild(modelRoot);

        EnemyWeaponDefinition? mainHandDef = EquipWeaponWithStats(
            enemy,
            modelRoot,
            "handslot.r",
            PickRandomPath(template.RightHandWeaponPaths),
            isOffHandSlot: false,
            mainHandDef: null);
        EquipWeaponWithStats(
            enemy,
            modelRoot,
            "handslot.l",
            PickRandomPath(template.LeftHandWeaponPaths),
            isOffHandSlot: true,
            mainHandDef: mainHandDef);
        if (!string.IsNullOrWhiteSpace(template.BackPropPath))
        {
            RigAnimationLoader.AttachWeaponToBone(
                modelRoot,
                "chest",
                template.BackPropPath,
                localPos: new Vector3(0.0f, 0.05f, -0.26f),
                localRotDeg: new Vector3(0.0f, 0.0f, -18.0f)
            );
        }

        animPlayer = RigAnimationLoader.AttachMediumAnimations(modelRoot);
        if (animPlayer != null)
        {
            initialIdle = PickIdleAnimation(animPlayer, template.IdleAnimations);
            if (animPlayer.HasAnimation(initialIdle))
            {
                animPlayer.Play(initialIdle);
                Animation? anim = animPlayer.GetAnimation(initialIdle);
                if (anim != null && anim.Length > 0.1f)
                {
                    animPlayer.Seek((float)GD.RandRange(0.0, anim.Length), true);
                }
            }
        }

        return true;
    }

    private static EnemyWeaponDefinition? EquipWeaponWithStats(
        Enemy enemy,
        Node3D modelRoot,
        string boneName,
        string weaponRef,
        bool isOffHandSlot,
        EnemyWeaponDefinition? mainHandDef)
    {
        if (string.IsNullOrWhiteSpace(weaponRef))
        {
            return null;
        }

        EnemyWeaponDatabase db = EnemyWeaponDataLoader.Get();
        EnemyWeaponDefinition? weaponDef;
        string resolvedPath;
        if (weaponRef.StartsWith("res://", System.StringComparison.OrdinalIgnoreCase))
        {
            resolvedPath = weaponRef;
            weaponDef = db.FindByModelPath(resolvedPath);
        }
        else
        {
            weaponDef = db.FindById(weaponRef);
            resolvedPath = weaponDef?.PickRandomModelPath() ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(resolvedPath))
        {
            return null;
        }

        if (weaponDef != null)
        {
            if (!isOffHandSlot && !weaponDef.CanEquipInMainHand)
            {
                GD.PushWarning($"Enemy weapon '{weaponDef.Id}' is off-hand only and cannot be equipped in main hand.");
                return null;
            }

            if (isOffHandSlot)
            {
                bool allowTwoHandOffHand = enemy.Rarity == MobRarity.Boss;
                bool validOffHand = mainHandDef != null
                    ? mainHandDef.CanPairWithOffHand(weaponDef, allowTwoHandOffHand)
                    : weaponDef.CanEquipInOffHand && !weaponDef.IsQuiver;

                if (!validOffHand)
                {
                    GD.PushWarning($"Enemy weapon '{weaponDef.Id}' cannot be paired in off-hand with '{mainHandDef?.Id ?? "none"}'.");
                    return null;
                }
            }
        }

        Vector3? rotDeg = weaponDef != null ? weaponDef.GetRotationDegrees() : null;
        RigAnimationLoader.AttachWeaponToBone(modelRoot, boneName, resolvedPath, localRotDeg: rotDeg);

        if (weaponDef == null)
        {
            return null;
        }

        if (weaponDef.BaseDamage > 0)
        {
            enemy.EffectiveAttackDamage = weaponDef.BaseDamage;
        }

        if (weaponDef.AttackSpeedBase > 0.0f)
        {
            enemy.EffectiveAttackSpeed = Mathf.Max(0.15f, weaponDef.AttackSpeedBase);
        }

        if (weaponDef.BlockChancePercent > 0.0f)
        {
            enemy.BlockChancePercent += weaponDef.BlockChancePercent;
        }

        return weaponDef;
    }

    private static string PickRandomPath(List<string> paths)
    {
        if (paths == null || paths.Count == 0)
        {
            return string.Empty;
        }

        return paths[GD.RandRange(0, paths.Count - 1)];
    }

    private static string PickIdleAnimation(AnimationPlayer animPlayer, List<string> candidates)
    {
        if (candidates != null && candidates.Count > 0)
        {
            int start = GD.RandRange(0, candidates.Count - 1);
            for (int i = 0; i < candidates.Count; i++)
            {
                string name = candidates[(start + i) % candidates.Count];
                if (!string.IsNullOrWhiteSpace(name) && animPlayer.HasAnimation(name))
                {
                    return name;
                }
            }
        }

        return animPlayer.HasAnimation("Skeletons_Idle") ? "Skeletons_Idle" : "Idle_A";
    }

    private static void AttachFallbackCapsule(Enemy enemy, MobTemplate template, float radius, float height)
    {
        var bodyMat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml(template.ColorHex),
            Roughness = 0.48f
        };

        enemy.AddChild(new MeshInstance3D
        {
            Name = "BodyMesh",
            Position = new Vector3(0.0f, height * 0.5f, 0.0f),
            Mesh = new CapsuleMesh { Radius = radius, Height = height, Material = bodyMat }
        });
    }
}
