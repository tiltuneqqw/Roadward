using System;
using System.Collections.Generic;

namespace LetTheDeadManTalk.Core;

public static class DebugTestState
{
    private static bool _ignoreWeaponRequirements;
    private static bool _showSkillHitboxes;
    private static bool _noCooldown;
    private static bool _totemAuraEnabled;
    private static bool _allowedSkillsInitialized;

    private static readonly HashSet<string> AllowedSkillsWhenIgnoringWeapons = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> ObservedHitboxSkills = new(StringComparer.OrdinalIgnoreCase);

    public static event Action? Changed;

    public static bool IgnoreWeaponRequirements
    {
        get => _ignoreWeaponRequirements;
        set
        {
            if (_ignoreWeaponRequirements == value) return;
            _ignoreWeaponRequirements = value;
            if (value && !_allowedSkillsInitialized)
            {
                SelectAllAllowedSkills();
            }
            Changed?.Invoke();
        }
    }

    public static bool ShowSkillHitboxes
    {
        get => _showSkillHitboxes;
        set
        {
            if (_showSkillHitboxes == value) return;
            _showSkillHitboxes = value;
            Changed?.Invoke();
        }
    }

    public static bool NoCooldown
    {
        get => _noCooldown;
        set
        {
            if (_noCooldown == value) return;
            _noCooldown = value;
            Changed?.Invoke();
        }
    }

    public static bool TotemAuraEnabled
    {
        get => _totemAuraEnabled;
        set
        {
            if (_totemAuraEnabled == value) return;
            _totemAuraEnabled = value;
            Changed?.Invoke();
        }
    }

    public static bool IsSkillAllowedWhenIgnoringWeapons(string skillId)
    {
        if (!_allowedSkillsInitialized)
        {
            SelectAllAllowedSkills();
        }
        return AllowedSkillsWhenIgnoringWeapons.Contains(skillId);
    }

    public static void SetSkillAllowedWhenIgnoringWeapons(string skillId, bool allowed)
    {
        if (!_allowedSkillsInitialized)
        {
            SelectAllAllowedSkills();
        }

        bool changed = allowed
            ? AllowedSkillsWhenIgnoringWeapons.Add(skillId)
            : AllowedSkillsWhenIgnoringWeapons.Remove(skillId);
        if (changed)
        {
            Changed?.Invoke();
        }
    }

    public static bool HasAnyObservedHitboxSkill => _showSkillHitboxes && ObservedHitboxSkills.Count > 0;

    public static bool IsHitboxObservedForSkill(string skillId)
    {
        return _showSkillHitboxes && ObservedHitboxSkills.Contains(skillId);
    }

    public static bool IsHitboxSkillChecked(string skillId) => ObservedHitboxSkills.Contains(skillId);

    public static void SetHitboxSkillObserved(string skillId, bool observed)
    {
        bool changed = observed
            ? ObservedHitboxSkills.Add(skillId)
            : ObservedHitboxSkills.Remove(skillId);
        if (changed)
        {
            Changed?.Invoke();
        }
    }

    private static void SelectAllAllowedSkills()
    {
        _allowedSkillsInitialized = true;
        AllowedSkillsWhenIgnoringWeapons.Clear();
        foreach (SkillDefinition skill in SkillDataLoader.Get().Skills)
        {
            AllowedSkillsWhenIgnoringWeapons.Add(skill.Id);
        }
    }
}
