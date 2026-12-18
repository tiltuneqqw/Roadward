using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;

namespace LetTheDeadManTalk.Entities;

public static class HeroWeaponVisuals
{
    private readonly record struct WeaponAttachmentSpec(
        string BoneName,
        string ModelPath,
        Vector3? LocalPos = null,
        Vector3? LocalRotDeg = null
    );

    public static void ApplyEquippedWeapons(Node3D? modelRoot)
    {
        if (modelRoot == null || !GodotObject.IsInstanceValid(modelRoot))
        {
            return;
        }

        RigAnimationLoader.ClearAttachedWeapons(modelRoot);

        PlayerProfile profile = PlayerProfileService.Profile;
        WeaponDefinition? mainDef = profile.GetEquipped(EquipmentSlotType.MainHand)?.GetWeaponDef();
        WeaponDefinition? offDef = profile.GetEquipped(EquipmentSlotType.OffHand)?.GetWeaponDef();

        if (mainDef != null && TryResolveSpec(mainDef.Type, isOffHand: false, out WeaponAttachmentSpec mainSpec))
        {
            Node3D? mainNode = RigAnimationLoader.AttachWeaponToBone(
                modelRoot,
                mainSpec.BoneName,
                mainSpec.ModelPath,
                mainSpec.LocalPos,
                mainSpec.LocalRotDeg);
            TryAttachElementCrystal(mainNode, mainDef);
        }

        if (offDef != null && TryResolveSpec(offDef.Type, isOffHand: true, out WeaponAttachmentSpec offSpec))
        {
            Node3D? offNode = RigAnimationLoader.AttachWeaponToBone(
                modelRoot,
                offSpec.BoneName,
                offSpec.ModelPath,
                offSpec.LocalPos,
                offSpec.LocalRotDeg);
            TryAttachElementCrystal(offNode, offDef);
        }
    }

    private static void TryAttachElementCrystal(Node3D? weaponNode, WeaponDefinition def)
    {
        if (weaponNode == null)
        {
            return;
        }

        if (def.Type == WeaponType.TwoHandTotem)
        {
            AttachTotemHalo(weaponNode, def.DamageType);
            return;
        }

        if (def.Element == WeaponElement.None || def.Type is not (WeaponType.OneHandStaff or WeaponType.TwoHandStaff))
        {
            return;
        }

        Color color = GetElementColor(def.Element);
        bool isTwoHand = def.Type == WeaponType.TwoHandStaff;
        float radius = isTwoHand ? 0.11f : 0.075f;
        float tipY = isTwoHand ? 1.22f : 0.68f;

        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 2.1f,
            Roughness = 0.2f
        };

        weaponNode.AddChild(new MeshInstance3D
        {
            Name = "ElementTipCrystal",
            Position = new Vector3(0.0f, tipY, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh
            {
                Radius = radius,
                Height = radius * 2.0f,
                RadialSegments = 10,
                Rings = 6,
                Material = mat
            }
        });
    }

    private static void AttachTotemHalo(Node3D weaponNode, DamageType damageType)
    {
        Color color = GetTotemColor(damageType);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 2.2f,
            Roughness = 0.2f
        };

        weaponNode.AddChild(new MeshInstance3D
        {
            Name = "TotemHaloRing",
            Position = new Vector3(0.0f, 1.18f, 0.0f),
            RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new TorusMesh
            {
                InnerRadius = 0.16f,
                OuterRadius = 0.23f,
                Rings = 14,
                RingSegments = 8,
                Material = mat
            }
        });

        weaponNode.AddChild(new MeshInstance3D
        {
            Name = "TotemCoreOrb",
            Position = new Vector3(0.0f, 1.18f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh
            {
                Radius = 0.085f,
                Height = 0.17f,
                RadialSegments = 10,
                Rings = 6,
                Material = mat
            }
        });
    }

    public static Color GetTotemColor(DamageType damageType) => damageType == DamageType.Physical
        ? Color.FromHtml("#E87A42")
        : Color.FromHtml("#7CE8FF");

    public static Color GetElementColor(WeaponElement element) => element switch
    {
        WeaponElement.Fire => Color.FromHtml("#FF6A2B"),
        WeaponElement.Lightning => Color.FromHtml("#5CE6FF"),
        WeaponElement.Earth => Color.FromHtml("#C89B4B"),
        _ => Color.FromHtml("#C88CFF")
    };

    private static bool TryResolveSpec(WeaponType weaponType, bool isOffHand, out WeaponAttachmentSpec spec)
    {
        string handBone = isOffHand ? "handslot.l" : "handslot.r";
        float axeYaw = isOffHand ? 90.0f : -90.0f;

        switch (weaponType)
        {
            case WeaponType.OneHandSword:
                spec = new WeaponAttachmentSpec(handBone, "res://assets/weapons/sword_1handed.gltf");
                return true;

            case WeaponType.TwoHandSword:
                spec = new WeaponAttachmentSpec("handslot.r", "res://assets/weapons/sword_2handed_color.gltf");
                return true;

            case WeaponType.OneHandAxe:
                spec = new WeaponAttachmentSpec(handBone, "res://assets/weapons/axe_1handed.gltf", LocalRotDeg: new Vector3(0.0f, axeYaw, 0.0f));
                return true;

            case WeaponType.TwoHandAxe:
                spec = new WeaponAttachmentSpec("handslot.r", "res://assets/weapons/axe_2handed.gltf", LocalRotDeg: new Vector3(0.0f, -90.0f, 0.0f));
                return true;

            case WeaponType.Shield:
                spec = new WeaponAttachmentSpec("handslot.l", "res://assets/weapons/shield_round_color.gltf");
                return true;

            case WeaponType.Spellbook:
                spec = new WeaponAttachmentSpec("handslot.l", "res://assets/weapons/spellbook_open.gltf");
                return true;

            case WeaponType.Bow:
                // KayKit bow animations hold the bow vertically in the left hand while the right hand draws the string.
                spec = new WeaponAttachmentSpec(
                    "handslot.l",
                    "res://assets/weapons/bow_withString.gltf",
                    LocalRotDeg: new Vector3(0.0f, 0.0f, 180.0f));
                return true;

            case WeaponType.Quiver:
                spec = new WeaponAttachmentSpec(
                    "chest",
                    "res://assets/weapons/quiver.gltf",
                    LocalPos: new Vector3(0.0f, 0.12f, -0.40f),
                    LocalRotDeg: new Vector3(0.0f, 0.0f, -18.0f));
                return true;

            case WeaponType.OneHandStaff:
                spec = new WeaponAttachmentSpec(handBone, "res://assets/weapons/wand.gltf");
                return true;

            case WeaponType.TwoHandStaff:
                spec = new WeaponAttachmentSpec("handslot.r", "res://assets/weapons/staff.gltf");
                return true;

            case WeaponType.TwoHandQuarterstaff:
                spec = new WeaponAttachmentSpec("handslot.r", "res://assets/weapons/staff_worn.gltf");
                return true;

            case WeaponType.TwoHandTotem:
                spec = new WeaponAttachmentSpec("handslot.r", "res://assets/weapons/staff_worn.gltf");
                return true;

            case WeaponType.OneHandDagger:
                spec = new WeaponAttachmentSpec(handBone, "res://assets/weapons/dagger.gltf");
                return true;

            default:
                spec = default;
                return false;
        }
    }
}
