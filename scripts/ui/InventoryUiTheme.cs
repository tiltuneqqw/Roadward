using System.Text;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;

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
        sb.AppendLine($"Material: {tier.DisplayName}  |  Max Affix Tier: T{tier.MaxAffixTier}");

        if (item.Kind == EquipmentKind.Weapon)
        {
            EffectiveWeaponStats w = item.ComputeScaledWeaponStats();
            if (w.BlockChancePercent > 0.0f) sb.AppendLine($"Block Chance: {w.BlockChancePercent:0.#}%");
            if (w.MaxDamage > 0) sb.AppendLine($"Damage: {w.MinDamage}-{w.MaxDamage} | AS: {w.AttackSpeed:0.00} | Crit: {w.CritChancePercent:0.#}%");
        }
        else
        {
            ArmorDefinition? armorDef = item.GetArmorDef();
            (int arm, int eva, int veil) = item.ComputeScaledArmorStats();
            if (arm > 0) sb.AppendLine($"Armor: +{arm}");
            if (eva > 0) sb.AppendLine($"Evasion: +{eva}");
            if (veil > 0) sb.AppendLine($"Phantom Veil: +{veil}");
            if (armorDef?.Slot == ArmorSlot.Boots)
            {
                (float moveSpeedMult, _) = item.ComputeScaledMobilityStats();
                sb.AppendLine($"Move Speed: x{moveSpeedMult:0.##}");
            }
        }

        if (item.UpgradeStrikes > 0)
        {
            UpgradePreview preview = ForgeService.GetUpgradePreview(item);
            if (preview.CanUpgrade)
            {
                sb.AppendLine($"Forge Progress: {preview.CurrentStrikes}/{preview.MaxStrikes} ({preview.ProgressPercent:0}%)");
            }
        }

        sb.AppendLine($"Affix Slots: {item.Affixes.Count}/{item.UnlockedAffixSlots} unlocked");
        for (int i = 0; i < item.UnlockedAffixSlots; i++)
        {
            string line = i < item.Affixes.Count
                ? $"  • {item.Affixes[i].FormatDisplay()}"
                : "  • [Empty Affix Slot - Placeholder]";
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
}
