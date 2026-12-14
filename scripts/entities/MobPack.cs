using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Entities;

public partial class MobPack : Node3D
{
    public int PackIndex { get; private set; }
    public string PackName { get; private set; } = string.Empty;
    public bool IsBossPack { get; private set; }
    public bool IsAggroed { get; private set; }
    public Vector3 CenterPosition => GlobalPosition;
    public IReadOnlyList<Enemy> Members => _members;

    private readonly List<Enemy> _members = new();

    public void TriggerPackAggro()
    {
        if (IsAggroed)
        {
            return;
        }

        IsAggroed = true;
        for (int i = 0; i < _members.Count; i++)
        {
            Enemy member = _members[i];
            if (IsInstanceValid(member) && member.IsAlive)
            {
                member.OnPackAggroed();
            }
        }
    }

    public bool IsCleared
    {
        get
        {
            for (int i = 0; i < _members.Count; i++)
            {
                Enemy member = _members[i];
                if (IsInstanceValid(member) && member.IsAlive)
                {
                    return false;
                }
            }

            return true;
        }
    }

    public int AliveCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _members.Count; i++)
            {
                Enemy member = _members[i];
                if (IsInstanceValid(member) && member.IsAlive)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public void Initialize(
        int packIndex,
        PackTemplate template,
        MapDatabase db,
        MapRunContext runContext,
        bool isBossPack)
    {
        PackIndex = packIndex;
        PackName = template.DisplayName;
        IsBossPack = isBossPack;

        var spawnList = new List<MobTemplate>();
        foreach (PackEntry entry in template.Entries)
        {
            MobTemplate? mobTemplate = db.FindMobTemplate(entry.MobTemplateId);
            if (mobTemplate == null)
            {
                GD.PushWarning($"Unknown mobTemplateId '{entry.MobTemplateId}' in pack '{template.Id}'.");
                continue;
            }

            for (int c = 0; c < entry.Count; c++)
            {
                spawnList.Add(mobTemplate);
            }
        }

        // Put highest rarity mob (Rare/Boss) first so it stands at the center of the pack.
        spawnList.Sort((a, b) => b.Rarity.CompareTo(a.Rarity));

        for (int i = 0; i < spawnList.Count; i++)
        {
            MobTemplate mobTemplate = spawnList[i];
            Vector3 localOffset = ComputeSpawnOffset(i, spawnList.Count);
            int mobLevel = ComputeMobLevel(runContext.MapLevel, mobTemplate.Rarity);

            Enemy enemy = Enemy.CreatePlaceholder(mobTemplate, mobLevel, runContext, this);
            enemy.Name = $"{mobTemplate.Id}_{i + 1}";
            enemy.Position = localOffset;
            AddChild(enemy);
            _members.Add(enemy);
        }
    }

    public Enemy? FindNearestAliveMember(Vector3 worldPosition)
    {
        Enemy? nearest = null;
        float nearestDistSq = float.MaxValue;

        for (int i = 0; i < _members.Count; i++)
        {
            Enemy member = _members[i];
            if (!IsInstanceValid(member) || !member.IsAlive)
            {
                continue;
            }

            float distSq = worldPosition.DistanceSquaredTo(member.GlobalPosition);
            if (distSq < nearestDistSq)
            {
                nearestDistSq = distSq;
                nearest = member;
            }
        }

        return nearest;
    }

    private static Vector3 ComputeSpawnOffset(int index, int totalCount)
    {
        if (totalCount <= 1 || index == 0)
        {
            return Vector3.Zero;
        }

        int ringCount = totalCount - 1;
        float angle = ((index - 1) / (float)ringCount) * MathF.Tau + (float)GD.RandRange(-0.25, 0.25);
        float radius = (float)GD.RandRange(1.7, 2.6);
        return new Vector3(MathF.Cos(angle) * radius, 0.0f, MathF.Sin(angle) * radius);
    }

    private static int ComputeMobLevel(int mapLevel, MobRarity rarity)
    {
        return rarity switch
        {
            MobRarity.Rare => mapLevel + 1,
            MobRarity.Boss => mapLevel + 2,
            _ => mapLevel
        };
    }
}
