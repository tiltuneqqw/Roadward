using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace LetTheDeadManTalk.Core;

public sealed class CombatBalanceConfig
{
    [JsonPropertyName("player")]
    public PlayerBalanceConfig Player { get; set; } = new();

    [JsonPropertyName("enemy")]
    public EnemyBalanceConfig Enemy { get; set; } = new();

    [JsonPropertyName("camera")]
    public CameraBalanceConfig Camera { get; set; } = new();
}

public sealed class PlayerBalanceConfig
{
    [JsonPropertyName("maxHp")]
    public int MaxHp { get; set; } = 100;

    [JsonPropertyName("hpRegenPerSecond")]
    public float HpRegenPerSecond { get; set; } = 3.0f;

    [JsonPropertyName("moveSpeed")]
    public float MoveSpeed { get; set; } = 5.8f;

    [JsonPropertyName("turnSpeed")]
    public float TurnSpeed { get; set; } = 12.0f;

    [JsonPropertyName("attackRange")]
    public float AttackRange { get; set; } = 2.2f;

    [JsonPropertyName("attackDamage")]
    public int AttackDamage { get; set; } = 8;

    [JsonPropertyName("attackSpeed")]
    public float AttackSpeed { get; set; } = 1.0f;

    [JsonPropertyName("attackWindupSeconds")]
    public float AttackWindupSeconds { get; set; } = 0.5f;

    [JsonPropertyName("attackRecoverySeconds")]
    public float AttackRecoverySeconds { get; set; } = 0.3f;

    [JsonPropertyName("retargetInterval")]
    public float RetargetInterval { get; set; } = 0.25f;

    [JsonPropertyName("oneShotStub")]
    public bool OneShotStub { get; set; } = true;
}

public sealed class EnemyBalanceConfig
{
    [JsonPropertyName("maxHp")]
    public int MaxHp { get; set; } = 100;
}

public sealed class CameraBalanceConfig
{
    [JsonPropertyName("followSmoothness")]
    public float FollowSmoothness { get; set; } = 7.5f;
}

public static class BalanceLoader
{
    private const string ConfigPath = "res://data/combat_balance.json";
    private static CombatBalanceConfig? _cached;

    public static CombatBalanceConfig Get()
    {
        if (_cached != null)
        {
            return _cached;
        }

        if (!FileAccess.FileExists(ConfigPath))
        {
            GD.PushWarning($"Balance config not found at '{ConfigPath}'. Using defaults.");
            _cached = new CombatBalanceConfig();
            return _cached;
        }

        using FileAccess? file = FileAccess.Open(ConfigPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"Failed to open '{ConfigPath}'. Using defaults.");
            _cached = new CombatBalanceConfig();
            return _cached;
        }

        try
        {
            string json = file.GetAsText();
            _cached = JsonSerializer.Deserialize<CombatBalanceConfig>(json) ?? new CombatBalanceConfig();
        }
        catch (JsonException ex)
        {
            GD.PushError($"Failed to parse '{ConfigPath}': {ex.Message}");
            _cached = new CombatBalanceConfig();
        }

        return _cached;
    }
}
