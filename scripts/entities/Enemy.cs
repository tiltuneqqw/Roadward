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
    public bool IsAlive { get; private set; } = true;

    private MapRunContext? _runContext;

    public static Enemy CreatePlaceholder(MobTemplate template, int mobLevel, MapRunContext runContext)
    {
        var enemy = new Enemy
        {
            TemplateId = template.Id,
            DisplayName = template.DisplayName,
            Rarity = template.Rarity,
            Level = mobLevel,
            MaxHp = template.BaseHp,
            CurrentHp = template.BaseHp,
            _runContext = runContext
        };

        float scale = Mathf.Max(0.6f, template.Scale);
        float radius = 0.42f * scale;
        float height = 1.75f * scale;

        var bodyMat = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml(template.ColorHex),
            Roughness = 0.48f
        };

        var bodyMesh = new MeshInstance3D
        {
            Name = "BodyMesh",
            Position = new Vector3(0.0f, height * 0.5f, 0.0f),
            Mesh = new CapsuleMesh
            {
                Radius = radius,
                Height = height,
                Material = bodyMat
            }
        };

        var collider = new CollisionShape3D
        {
            Name = "CollisionShape3D",
            Position = new Vector3(0.0f, height * 0.5f, 0.0f),
            Shape = new CapsuleShape3D
            {
                Radius = radius,
                Height = height
            }
        };

        enemy.AddChild(bodyMesh);
        enemy.AddChild(collider);

        if (template.Rarity >= MobRarity.Rare)
        {
            var tag = new Label3D
            {
                Text = template.Rarity == MobRarity.Boss
                    ? $"[BOSS Lv.{mobLevel}] {template.DisplayName}"
                    : $"[RARE Lv.{mobLevel}]",
                Position = new Vector3(0.0f, height + 0.55f, 0.0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                FontSize = template.Rarity == MobRarity.Boss ? 40 : 32,
                OutlineSize = 8,
                Modulate = Color.FromHtml(template.ColorHex),
                PixelSize = 0.01f
            };
            enemy.AddChild(tag);
        }

        return enemy;
    }

    public override void _Ready()
    {
        AddToGroup(GroupName);
    }

    public void TakeDamage(int amount, bool oneShot = false)
    {
        if (!IsAlive)
        {
            return;
        }

        int appliedDamage = oneShot ? CurrentHp : Mathf.Max(0, amount);
        if (appliedDamage <= 0)
        {
            return;
        }

        CurrentHp = Mathf.Max(0, CurrentHp - appliedDamage);

        Node spawnParent = GetTree().CurrentScene ?? GetParent();
        Vector3 popupPos = GlobalPosition + new Vector3(0.0f, 2.2f, 0.0f);
        FloatingDamageNumber.Spawn(spawnParent, popupPos, appliedDamage);

        if (CurrentHp <= 0)
        {
            Die(spawnParent);
        }
    }

    private void Die(Node spawnParent)
    {
        IsAlive = false;
        RemoveFromGroup(GroupName);

        if (_runContext != null)
        {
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

        QueueFree();
    }
}
