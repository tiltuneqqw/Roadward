using System.Text;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;

namespace LetTheDeadManTalk.UI;

public static class InventoryUiTheme
{
    public static readonly Color PanelBg = new(0.07f, 0.08f, 0.11f, 0.94f);
    public static readonly Color PanelBorder = new(0.76f, 0.62f, 0.36f, 0.85f);
    public static readonly Color SlotBg = new(0.11f, 0.12f, 0.16f, 0.92f);
    public static readonly Color SlotHoverBg = new(0.18f, 0.19f, 0.25f, 0.96f);
    public static readonly Color SlotSelectedBorder = Color.FromHtml("#FFE17D");
    public static readonly Color SlotEmptyBorder = new(0.32f, 0.35f, 0.42f, 0.70f);
    public static readonly Color MutedText = new(0.74f, 0.76f, 0.80f);
    public static readonly Color GoldText = Color.FromHtml("#F5C542");

    public static StyleBoxFlat MakePanel(Color? bg = null, Color? border = null, int borderWidth = 2, int margin = 12)
    {
        return new StyleBoxFlat
        {
            BgColor = bg ?? PanelBg,
            BorderColor = border ?? PanelBorder,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = margin,
            ContentMarginRight = margin,
            ContentMarginTop = margin,
            ContentMarginBottom = margin
        };
    }

    public static StyleBoxFlat MakeSlot(Color borderColor, bool selected = false, bool hovered = false)
    {
        int bw = selected ? 3 : 2;
        return new StyleBoxFlat
        {
            BgColor = hovered ? SlotHoverBg : SlotBg,
            BorderColor = selected ? SlotSelectedBorder : borderColor,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 4,
            ContentMarginRight = 4,
            ContentMarginTop = 4,
            ContentMarginBottom = 4
        };
    }

    public static string FormatCurrency(CurrencyWallet wallet)
    {
        return $"Gold: {wallet.Gold}";
    }

    public static string BuildEquipmentTooltip(EquipmentInstance item)
    {
        MaterialTierDefinition tier = item.GetMaterialTier();
        var sb = new StringBuilder();
        sb.AppendLine(item.GetDisplayName());
        sb.AppendLine($"Material: {tier.DisplayName}");

        if (item.Kind == EquipmentKind.Weapon)
        {
            EffectiveWeaponStats w = item.ComputeScaledWeaponStats();
            if (w.BlockChancePercent > 0.0f) sb.AppendLine($"Block Chance: {w.BlockChancePercent:0.#}%");
            if (w.MaxDamage > 0) sb.AppendLine($"Physical Damage: {w.MinDamage}-{w.MaxDamage}");
            if (w.ElementalMaxDamage > 0) sb.AppendLine($"Elemental Damage: {w.ElementalMinDamage}-{w.ElementalMaxDamage}");
            if (w.AttackSpeed > 0.0f || w.CritChancePercent > 0.0f)
                sb.AppendLine($"Attack Speed: {w.AttackSpeed:0.00} | Crit Chance: {w.CritChancePercent:0.#}% | Crit Damage: {w.CritDamagePercent:0.#}%");
        }
        else
        {
            (int arm, int eva, int veil) = item.ComputeScaledArmorStats();
            (int hp, float flatMove, float flatTurn, float veilRegen) = item.ComputeScaledArmorBonusStats();
            if (arm > 0) sb.AppendLine($"Armor: +{arm}");
            if (eva > 0) sb.AppendLine($"Evasion: +{eva}");
            if (veil > 0) sb.AppendLine($"Phantom Veil: +{veil}");
            if (hp > 0) sb.AppendLine($"Max HP: +{hp}");
            if (flatMove > 0.001f) sb.AppendLine($"Move Speed: +{flatMove:0.##}");
            if (flatTurn > 0.001f) sb.AppendLine($"Turn Speed: +{flatTurn:0.##}");
            if (veilRegen > 0.001f) sb.AppendLine($"Veil Regen: +{veilRegen:0.#}/s");
        }

        if (item.UpgradeStrikes > 0)
        {
            UpgradePreview preview = ForgeService.GetUpgradePreview(item);
            if (preview.CanUpgrade)
            {
                sb.AppendLine($"Forge Progress: {preview.CurrentStrikes}/{preview.MaxStrikes} ({preview.ProgressPercent:0}%)");
            }
        }

        AffixRollService.SyncUnlockedSlots(item);
        sb.AppendLine($"Affixes ({item.Affixes.Count}/{item.UnlockedAffixSlots}):");
        for (int i = 0; i < item.UnlockedAffixSlots; i++)
        {
            string line = i < item.Affixes.Count
                ? $"  • {item.Affixes[i].FormatDisplay()}"
                : "  • [Empty Affix Slot]";
            sb.AppendLine(line);
        }

        return sb.ToString().TrimEnd();
    }

    public static string BuildCraftStoneTooltip(CraftStoneDefinition? def, int quantity)
    {
        if (def == null)
        {
            return $"Unknown Stone x{quantity}";
        }

        return $"{def.DisplayName} ({def.Rarity}) x{quantity}\n{def.Description}";
    }

    public static string BuildUpgradeCurrencyTooltip(UpgradeCurrencyDefinition? def, int quantity)
    {
        if (def == null)
        {
            return $"Unknown Upgrade Currency x{quantity}";
        }

        return $"{def.DisplayName} x{quantity}\n{def.Description}";
    }

    public static string BuildPassiveOrbTooltip(PassiveOrbConfig orb, int quantity)
    {
        return $"{orb.DisplayName} x{quantity}\n{orb.Description}";
    }
}
