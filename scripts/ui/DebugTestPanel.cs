using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.UI;

public partial class DebugTestPanel : PanelContainer
{
	private VBoxContainer _togglesBox = null!;
	private VBoxContainer _ignoreWeaponSkillsBox = null!;
	private VBoxContainer _hitboxSkillsBox = null!;
	private Button _collapseButton = null!;
	private bool _collapsed;

	public static DebugTestPanel Create()
	{
		var panel = new DebugTestPanel
		{
			Name = "DebugTestPanel",
			AnchorLeft = 1.0f,
			AnchorRight = 1.0f,
			AnchorTop = 0.0f,
			AnchorBottom = 0.0f,
			GrowHorizontal = Control.GrowDirection.Begin,
			OffsetLeft = -304.0f,
			OffsetRight = -16.0f,
			OffsetTop = 16.0f,
			CustomMinimumSize = new Vector2(288.0f, 0.0f)
		};
		panel.BuildUi();
		return panel;
	}

	private void BuildUi()
	{
		var style = new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.09f, 0.11f, 0.5f),
			BorderColor = new Color(0.95f, 0.72f, 0.28f, 0.55f),
			BorderWidthLeft = 1,
			BorderWidthRight = 1,
			BorderWidthTop = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 6,
			CornerRadiusTopRight = 6,
			CornerRadiusBottomLeft = 6,
			CornerRadiusBottomRight = 6,
			ContentMarginLeft = 12,
			ContentMarginRight = 12,
			ContentMarginTop = 10,
			ContentMarginBottom = 10
		};
		AddThemeStyleboxOverride("panel", style);

		var rootBox = new VBoxContainer();
		rootBox.AddThemeConstantOverride("separation", 6);

		var headerRow = new HBoxContainer();
		var title = new Label
		{
			Text = "[DEBUG TEST MODE]",
			Modulate = new Color(1.0f, 0.82f, 0.35f),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		_collapseButton = new Button
		{
			Text = "-",
			CustomMinimumSize = new Vector2(26.0f, 24.0f),
			FocusMode = Control.FocusModeEnum.None
		};
		_collapseButton.Pressed += ToggleCollapsed;
		headerRow.AddChild(title);
		headerRow.AddChild(_collapseButton);

		_togglesBox = new VBoxContainer();
		_togglesBox.AddThemeConstantOverride("separation", 4);

		IReadOnlyList<SkillDefinition> skills = SkillDataLoader.Get().Skills;

		// Section 0: No CD & Totem Aura toggles.
		AddToggle(
			_togglesBox,
			"No CD",
			DebugTestState.NoCooldown,
			val => DebugTestState.NoCooldown = val);

		AddToggle(
			_togglesBox,
			"Totem Aura",
			DebugTestState.TotemAuraEnabled,
			val => DebugTestState.TotemAuraEnabled = val);

		// Section 1: Ignore Weapon Requirements + nested skill enable/disable checkboxes (all checked by default).
		AddToggle(
			_togglesBox,
			"Ignore Weapon Requirements",
			DebugTestState.IgnoreWeaponRequirements,
			val =>
			{
				DebugTestState.IgnoreWeaponRequirements = val;
				_ignoreWeaponSkillsBox.Visible = val;
			});

		_ignoreWeaponSkillsBox = CreateIndentedBox(DebugTestState.IgnoreWeaponRequirements);
		for (int i = 0; i < skills.Count; i++)
		{
			SkillDefinition skill = skills[i];
			string skillId = skill.Id;
			AddToggle(
				_ignoreWeaponSkillsBox,
				skill.DisplayName,
				DebugTestState.IsSkillAllowedWhenIgnoringWeapons(skillId),
				val => DebugTestState.SetSkillAllowedWhenIgnoringWeapons(skillId, val));
		}
		_togglesBox.AddChild(_ignoreWeaponSkillsBox);

		_togglesBox.AddChild(new HSeparator());

		// Section 2: Show Skill Hitboxes + nested per-skill observation checkboxes.
		AddToggle(
			_togglesBox,
			"Show Skill Hitboxes",
			DebugTestState.ShowSkillHitboxes,
			val =>
			{
				DebugTestState.ShowSkillHitboxes = val;
				_hitboxSkillsBox.Visible = val;
			});

		_hitboxSkillsBox = CreateIndentedBox(DebugTestState.ShowSkillHitboxes);
		for (int i = 0; i < skills.Count; i++)
		{
			SkillDefinition skill = skills[i];
			string skillId = skill.Id;
			Color color = ActiveSkillScanDebug.PickSkillColor(skill);
			AddToggle(
				_hitboxSkillsBox,
				skill.DisplayName,
				DebugTestState.IsHitboxSkillChecked(skillId),
				val => DebugTestState.SetHitboxSkillObserved(skillId, val),
				color);
		}
		_togglesBox.AddChild(_hitboxSkillsBox);
		_togglesBox.AddChild(new HSeparator());

		var grantGoldBtn = new Button
		{
			Text = "+50 Gold",
			FocusMode = Control.FocusModeEnum.None
		};
		grantGoldBtn.Pressed += () => PlayerProfileService.GrantCurrency("gold", 50);
		_togglesBox.AddChild(grantGoldBtn);

		var grantForgeItemsBtn = new Button
		{
			Text = "+Upgrade Currencies & Stones",
			FocusMode = Control.FocusModeEnum.None
		};
		grantForgeItemsBtn.Pressed += () =>
		{
			PlayerProfileService.GrantUpgradeCurrency("upgrade_currency_copper", 10);
			PlayerProfileService.GrantUpgradeCurrency("upgrade_currency_bronze", 10);
			PlayerProfileService.GrantUpgradeCurrency("upgrade_currency_iron", 10);
			PlayerProfileService.GrantUpgradeCurrency("upgrade_currency_steel", 10);
			PlayerProfileService.GrantCraftStone("common_reroll_stone", 3);
			PlayerProfileService.GrantCraftStone("magic_reroll_stone", 3);
			PlayerProfileService.GrantCraftStone("rare_reroll_stone", 3);
			PlayerProfileService.GrantCraftStone("mythic_reroll_stone", 3);
		};
		_togglesBox.AddChild(grantForgeItemsBtn);

		var grantOrbsBtn = new Button
		{
			Text = "+5 Passive Points",
			FocusMode = Control.FocusModeEnum.None
		};
		grantOrbsBtn.Pressed += () => PlayerProfileService.GrantPassivePoints(5);
		_togglesBox.AddChild(grantOrbsBtn);

		var grantLevelBtn = new Button
		{
			Text = "+1 Character Level",
			FocusMode = Control.FocusModeEnum.None
		};
		grantLevelBtn.Pressed += () => PlayerProfileService.DebugGrantLevels(1);
		_togglesBox.AddChild(grantLevelBtn);

		var grantTenLevelsBtn = new Button
		{
			Text = "+10 Character Levels",
			FocusMode = Control.FocusModeEnum.None
		};
		grantTenLevelsBtn.Pressed += () => PlayerProfileService.DebugGrantLevels(10);
		_togglesBox.AddChild(grantTenLevelsBtn);

		var grantBowLoadoutBtn = new Button
		{
			Text = "+Shortbow & Quiver",
			FocusMode = Control.FocusModeEnum.None
		};
		grantBowLoadoutBtn.Pressed += () =>
		{
			PlayerProfileService.GrantWeapon("shortbow");
			PlayerProfileService.GrantWeapon("quiver");
		};
		_togglesBox.AddChild(grantBowLoadoutBtn);

		var grantMagicLoadoutBtn = new Button
		{
			Text = "+Staves, Wands & Book",
			FocusMode = Control.FocusModeEnum.None
		};
		grantMagicLoadoutBtn.Pressed += () =>
		{
			PlayerProfileService.GrantWeapon("fire_staff");
			PlayerProfileService.GrantWeapon("lightning_staff");
			PlayerProfileService.GrantWeapon("earth_staff");
			PlayerProfileService.GrantWeapon("fire_wand");
			PlayerProfileService.GrantWeapon("lightning_wand");
			PlayerProfileService.GrantWeapon("earth_wand");
			PlayerProfileService.GrantWeapon("spellbook");
		};
		_togglesBox.AddChild(grantMagicLoadoutBtn);

		var grantTotemsBtn = new Button
		{
			Text = "+Phys & Ele Totems",
			FocusMode = Control.FocusModeEnum.None
		};
		grantTotemsBtn.Pressed += () =>
		{
			PlayerProfileService.GrantWeapon("phys_totem");
			PlayerProfileService.GrantWeapon("ele_totem");
		};
		_togglesBox.AddChild(grantTotemsBtn);

		var unlockLevelBtn = new Button
		{
			Text = "+1 Unlocked Map Level",
			FocusMode = Control.FocusModeEnum.None
		};
		unlockLevelBtn.Pressed += () =>
		{
			PlayerProfileService.UnlockUpToLevel(PlayerProfileService.Profile.MaxUnlockedLevel + 1);
		};
		_togglesBox.AddChild(unlockLevelBtn);

		var resetProfileBtn = new Button
		{
			Text = "Reset Profile (Starter)",
			FocusMode = Control.FocusModeEnum.None
		};
		resetProfileBtn.Pressed += PlayerProfileService.ResetToStarterProfile;
		_togglesBox.AddChild(resetProfileBtn);

		rootBox.AddChild(headerRow);
		rootBox.AddChild(new HSeparator());
		rootBox.AddChild(_togglesBox);
		AddChild(rootBox);
	}

	private static VBoxContainer CreateIndentedBox(bool visible)
	{
		var box = new VBoxContainer { Visible = visible };
		box.AddThemeConstantOverride("separation", 2);
		return box;
	}

	private static void AddToggle(
		VBoxContainer parent,
		string label,
		bool initialValue,
		Action<bool> onToggled,
		Color? textColor = null)
	{
		var check = new CheckBox
		{
			Text = parent.Name == string.Empty && textColor.HasValue ? $"  {label}" : label,
			ButtonPressed = initialValue,
			FocusMode = Control.FocusModeEnum.None
		};
		if (parent != null && label != "No CD" && label != "Totem Aura" && label != "Ignore Weapon Requirements" && label != "Show Skill Hitboxes")
		{
			check.Text = $"  {label}";
		}

		if (textColor.HasValue)
		{
			check.AddThemeColorOverride("font_color", textColor.Value);
			check.AddThemeColorOverride("font_hover_color", textColor.Value);
			check.AddThemeColorOverride("font_pressed_color", textColor.Value);
		}
		check.Toggled += pressed => onToggled(pressed);
		parent?.AddChild(check);
	}

	private void ToggleCollapsed()
	{
		_collapsed = !_collapsed;
		_togglesBox.Visible = !_collapsed;
		_collapseButton.Text = _collapsed ? "+" : "-";
		Size = new Vector2(CustomMinimumSize.X, 0.0f);
	}
}
