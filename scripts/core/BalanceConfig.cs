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

    [JsonPropertyName("bowAttackRange")]
    public float BowAttackRange { get; set; } = 8.0f;

    [JsonPropertyName("totemAttackRange")]
    public float TotemAttackRange { get; set; } = 2.5f;

    [JsonPropertyName("projectileRange")]
    public float ProjectileRange { get; set; } = 8.5f;

    [JsonPropertyName("projectileSpeed")]
    public float ProjectileSpeed { get; set; } = 18.0f;

    [JsonPropertyName("bowArrowHitRadius")]
    public float BowArrowHitRadius { get; set; } = 0.65f;

    [JsonPropertyName("bowArrowChainRadius")]
    public float BowArrowChainRadius { get; set; } = 6.5f;

    [JsonPropertyName("bowArrowMaxLifetime")]
    public float BowArrowMaxLifetime { get; set; } = 2.5f;

    [JsonPropertyName("bowMultishotSpreadDegrees")]
    public float BowMultishotSpreadDegrees { get; set; } = 14.0f;

    [JsonPropertyName("lightningBaseChains")]
    public int LightningBaseChains { get; set; } = 2;

    [JsonPropertyName("lightningChainRadius")]
    public float LightningChainRadius { get; set; } = 6.5f;

    [JsonPropertyName("fireCastSpeedMultiplier")]
    public float FireCastSpeedMultiplier { get; set; } = 0.78f;

    [JsonPropertyName("fireProjectileSpeedMultiplier")]
    public float FireProjectileSpeedMultiplier { get; set; } = 0.62f;

    [JsonPropertyName("fireSplashRadius")]
    public float FireSplashRadius { get; set; } = 1.5f;

    [JsonPropertyName("fireSplashDamagePercent")]
    public float FireSplashDamagePercent { get; set; } = 75.0f;

    [JsonPropertyName("earthMicroStunSeconds")]
    public float EarthMicroStunSeconds { get; set; } = 0.25f;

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
