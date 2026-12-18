using System;
using System.Collections.Generic;
using Godot;

namespace LetTheDeadManTalk.Core;

public static class RigAnimationLoader
{
    private const string MediumAnimRoot = "res://assets/animations/medium/";

    private static readonly string[] MediumPackFiles =
    {
        "Rig_Medium_General.glb",
        "Rig_Medium_MovementBasic.glb",
        "Rig_Medium_MovementAdvanced.glb",
        "Rig_Medium_CombatMelee.glb",
        "Rig_Medium_CombatRanged.glb",
        "Rig_Medium_Special.glb",
        "Rig_Medium_Simulation.glb"
    };

    private static readonly HashSet<string> LoopingAnimations = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle_A", "Idle_B",
        "Running_A", "Running_B",
        "Walking_A", "Walking_B", "Walking_C",
        "Skeletons_Idle", "Skeletons_Walking",
        "Sit_Floor_Idle",
        "Crouching",
        "Ranged_2H_Aiming", "Ranged_1H_Aiming", "Ranged_Bow_Aiming_Idle", "Ranged_Bow_Idle",
        "Jump_Idle", "Melee_Blocking"
    };

    private static Dictionary<string, Animation>? _rawClips;
    private static readonly Dictionary<string, AnimationLibrary> CachedLibraries = new();

    public static AnimationPlayer? AttachMediumAnimations(Node3D modelRoot)
    {
        Skeleton3D? skeleton = FindChildOfType<Skeleton3D>(modelRoot);
        if (skeleton == null)
        {
            return null;
        }

        EnsureClipsLoaded();
        if (_rawClips == null || _rawClips.Count == 0)
        {
            return null;
        }

        string targetSkeletonPath = modelRoot.GetPathTo(skeleton).ToString();
        if (!CachedLibraries.TryGetValue(targetSkeletonPath, out AnimationLibrary? library))
        {
            library = new AnimationLibrary();
            foreach (KeyValuePair<string, Animation> kvp in _rawClips)
            {
                Animation cloned = CloneAndRetarget(kvp.Value, targetSkeletonPath, LoopingAnimations.Contains(kvp.Key));
                library.AddAnimation(kvp.Key, cloned);
            }
            CachedLibraries[targetSkeletonPath] = library;
        }

        AnimationPlayer? player = FindChildOfType<AnimationPlayer>(modelRoot);
        if (player == null)
        {
            player = new AnimationPlayer { Name = "RigAnimationPlayer" };
            modelRoot.AddChild(player);
        }

        player.RootNode = player.GetPathTo(modelRoot);
        if (player.HasAnimationLibrary(string.Empty))
        {
            player.RemoveAnimationLibrary(string.Empty);
        }
        player.AddAnimationLibrary(string.Empty, library);

        return player;
    }

    public static Node3D? AttachWeaponToBone(
        Node3D modelRoot,
        string boneName,
        string weaponPath,
        Vector3? localPos = null,
        Vector3? localRotDeg = null)
    {
        if (string.IsNullOrWhiteSpace(weaponPath))
        {
            return null;
        }

        Skeleton3D? skeleton = FindChildOfType<Skeleton3D>(modelRoot);
        if (skeleton == null || skeleton.FindBone(boneName) < 0)
        {
            return null;
        }

        PackedScene? scene = ResourceLoader.Load<PackedScene>(weaponPath);
        if (scene?.Instantiate() is not Node3D weaponNode)
        {
            return null;
        }

        if (localPos.HasValue)
        {
            weaponNode.Position = localPos.Value;
        }

        if (localRotDeg.HasValue)
        {
            weaponNode.RotationDegrees = localRotDeg.Value;
        }

        var attachment = new BoneAttachment3D
        {
            Name = $"Attach_{boneName}",
            BoneName = boneName
        };
        attachment.AddChild(weaponNode);
        skeleton.AddChild(attachment);
        return weaponNode;
    }

    public static void ClearAttachedWeapons(Node3D modelRoot)
    {
        Skeleton3D? skeleton = FindChildOfType<Skeleton3D>(modelRoot);
        if (skeleton == null)
        {
            return;
        }

        for (int i = skeleton.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = skeleton.GetChild(i);
            if (child is BoneAttachment3D && child.Name.ToString().StartsWith("Attach_", StringComparison.Ordinal))
            {
                skeleton.RemoveChild(child);
                child.QueueFree();
            }
        }
    }

    private static void EnsureClipsLoaded()
    {
        if (_rawClips != null)
        {
            return;
        }

        _rawClips = new Dictionary<string, Animation>(StringComparer.OrdinalIgnoreCase);

        foreach (string fileName in MediumPackFiles)
        {
            PackedScene? scene = ResourceLoader.Load<PackedScene>(MediumAnimRoot + fileName);
            if (scene == null)
            {
                continue;
            }

            Node instance = scene.Instantiate();
            AnimationPlayer? animPlayer = FindChildOfType<AnimationPlayer>(instance);
            if (animPlayer != null)
            {
                foreach (string animName in animPlayer.GetAnimationList())
                {
                    if (string.Equals(animName, "T-Pose", StringComparison.OrdinalIgnoreCase) || _rawClips.ContainsKey(animName))
                    {
                        continue;
                    }

                    Animation? anim = animPlayer.GetAnimation(animName);
                    if (anim != null)
                    {
                        _rawClips[animName] = (Animation)anim.Duplicate(true);
                    }
                }
            }

            instance.QueueFree();
        }
    }

    private static Animation CloneAndRetarget(Animation source, string targetSkeletonPath, bool loop)
    {
        var copy = (Animation)source.Duplicate(true);
        copy.LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;

        int trackCount = copy.GetTrackCount();
        for (int i = 0; i < trackCount; i++)
        {
            NodePath trackPath = copy.TrackGetPath(i);
            string subNames = trackPath.GetConcatenatedSubNames().ToString();
            if (!string.IsNullOrEmpty(subNames))
            {
                copy.TrackSetPath(i, new NodePath($"{targetSkeletonPath}:{subNames}"));
            }
        }

        return copy;
    }

    private static T? FindChildOfType<T>(Node root) where T : Node
    {
        if (root is T match)
        {
            return match;
        }

        foreach (Node child in root.GetChildren())
        {
            T? found = FindChildOfType<T>(child);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
