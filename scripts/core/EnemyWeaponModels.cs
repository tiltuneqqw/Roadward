using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

public sealed class EnemyWeaponDatabase
{
    [JsonPropertyName("weapons")]
    public List<EnemyWeaponDefinition> Weapons { get; set; } = new();

    public EnemyWeaponDefinition? FindById(string id)
    {
        return Weapons.Find(w => string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public EnemyWeaponDefinition? FindByModelPath(string modelPath)
    {
        return Weapons.Find(w => w.HasModelPath(modelPath));
    }
}

public sealed class EnemyWeaponDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("hands")]
    public int Hands { get; set; } = 1;

    [JsonPropertyName("isOffHandOnly")]
    public bool IsOffHandOnly { get; set; }

    [JsonPropertyName("damageType")]
    public DamageType DamageType { get; set; } = DamageType.Physical;

    [JsonPropertyName("modelPaths")]
    public List<string> ModelPaths { get; set; } = new();

    [JsonPropertyName("baseDamage")]
    public int BaseDamage { get; set; }

    [JsonPropertyName("attackSpeedBase")]
    public float AttackSpeedBase { get; set; }

    [JsonPropertyName("blockChancePercent")]
    public float BlockChancePercent { get; set; }

    [JsonPropertyName("rotationDeg")]
    public float[] RotationDeg { get; set; } = { 0.0f, 0.0f, 0.0f };

    public bool IsTwoHanded => Hands >= 2;
    public bool IsBow => string.Equals(Category, "Bow", StringComparison.OrdinalIgnoreCase);
    public bool IsQuiver => string.Equals(Category, "Quiver", StringComparison.OrdinalIgnoreCase);
    public bool CanEquipInMainHand => !IsOffHandOnly;
    public bool CanEquipInOffHand => !IsTwoHanded && !IsBow;

    public bool CanPairWithOffHand(EnemyWeaponDefinition offHand, bool allowTwoHandOffHand = false)
    {
        if (!offHand.CanEquipInOffHand) return false;
        if (IsTwoHanded && !allowTwoHandOffHand) return false;
        if (IsBow) return offHand.IsQuiver;
        if (offHand.IsQuiver) return false;
        return true;
    }

    public bool HasModelPath(string modelPath)
    {
        for (int i = 0; i < ModelPaths.Count; i++)
        {
            if (string.Equals(ModelPaths[i], modelPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public string PickRandomModelPath()
    {
        if (ModelPaths.Count == 0)
        {
            return string.Empty;
        }
        return ModelPaths[GD.RandRange(0, ModelPaths.Count - 1)];
    }

    public Vector3 GetRotationDegrees()
    {
        if (RotationDeg.Length >= 3)
        {
            return new Vector3(RotationDeg[0], RotationDeg[1], RotationDeg[2]);
        }
        return Vector3.Zero;
    }
}

public static class EnemyWeaponDataLoader
{
    private const string ConfigPath = "res://data/enemy_weapons.json";
    private static EnemyWeaponDatabase? _cached;

    public static EnemyWeaponDatabase Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Enemy weapons config not found at '{ConfigPath}'.");
            _cached = new EnemyWeaponDatabase();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'.");
            _cached = new EnemyWeaponDatabase();
            return _cached;
        }

        try
        {
            _cached = JsonSerializer.Deserialize<EnemyWeaponDatabase>(file.GetAsText()) ?? new EnemyWeaponDatabase();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new EnemyWeaponDatabase();
        }

        return _cached;
    }
}
