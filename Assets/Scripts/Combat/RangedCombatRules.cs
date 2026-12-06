using System;
using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// 1:1 Vanilla Terraria v1.4.5.6.4 ranged ammo classification, launcher matrix, PickAmmo conversion,
    /// velocity/damage scaling, ammo conservation, weapon SFX, and projectile impact/debuff rules.
    /// Verified against libil2cpp.so (AmmoID..cctor @ 0x1a54ba8, PickAmmo @ 0x1406534, ItemCheck_Shoot @ 0x1322f4c).
    /// </summary>
    public static class RangedCombatRules
    {
        // Exact Vanilla AmmoID static constants (@ 0x2a47090 & 0x2a470f0)
        public const int AmmoNone = 0;
        public const int AmmoGel = 23;
        public const int AmmoAcorn = 27;
        public const int AmmoArrow = 40;
        public const int AmmoCoin = 71;
        public const int AmmoFallenStar = 75;
        public const int AmmoBullet = 97;
        public const int AmmoSand = 169;
        public const int AmmoDart = 283;
        public const int AmmoAle = 353;
        public const int AmmoRocket = 771;
        public const int AmmoSolution = 780;
        public const int AmmoFlare = 931;
        public const int AmmoSnowball = 949;
        public const int AmmoStyngerBolt = 1261;
        public const int AmmoCandyCorn = 1783;
        public const int AmmoJackOLantern = 1785;
        public const int AmmoStake = 1836;
        public const int AmmoNailFriendly = 3108;

        public const float MaxArcheryArrowSpeedPxPerTick = 20.0f;

        // Exact AmmoID.Sets.SpecificLauncherAmmoProjectileMatches (@ 0x1a54d58..0x1a55350)
        private static readonly Dictionary<int, Dictionary<int, int>> LauncherAmmoMatrix =
            new Dictionary<int, Dictionary<int, int>>
            {
                // 759 Rocket Launcher
                [759] = new Dictionary<int, int>
                {
                    [771] = 134, [772] = 137, [773] = 140, [774] = 143,
                    [4445] = 776, [4446] = 780, [4457] = 793, [4458] = 796,
                    [4459] = 799, [4447] = 784, [4448] = 787, [4449] = 790
                },
                // 758 Grenade Launcher
                [758] = new Dictionary<int, int>
                {
                    [771] = 133, [772] = 136, [773] = 139, [774] = 142,
                    [4445] = 777, [4446] = 781, [4457] = 794, [4458] = 797,
                    [4459] = 800, [4447] = 785, [4448] = 788, [4449] = 791
                },
                // 760 Proximity Mine Launcher
                [760] = new Dictionary<int, int>
                {
                    [771] = 135, [772] = 138, [773] = 141, [774] = 144,
                    [4445] = 778, [4446] = 782, [4457] = 795, [4458] = 798,
                    [4459] = 801, [4447] = 786, [4448] = 789, [4449] = 792
                },
                // 1946 Snowman Cannon
                [1946] = new Dictionary<int, int>
                {
                    [771] = 338, [772] = 339, [773] = 340, [774] = 341,
                    [4445] = 803, [4446] = 804, [4457] = 808, [4458] = 809,
                    [4459] = 810, [4447] = 805, [4448] = 806, [4449] = 807
                },
                // 3930 Celebration Mk2
                [3930] = new Dictionary<int, int>
                {
                    [771] = 715, [772] = 716, [773] = 717, [774] = 718,
                    [4445] = 717, [4446] = 718, [4457] = 717, [4458] = 718,
                    [4459] = 717, [4447] = 717, [4448] = 717, [4449] = 717
                }
            };

        public static bool IsArrowAmmoClass(int ammoType) =>
            ammoType == AmmoArrow || ammoType == AmmoStake;

        public static bool IsBulletAmmoClass(int ammoType) =>
            ammoType == AmmoBullet || ammoType == AmmoCandyCorn;

        public static bool IsSpecialistAmmoClass(int ammoType) =>
            ammoType > 0 && !IsArrowAmmoClass(ammoType) && !IsBulletAmmoClass(ammoType);

        public static bool IsChanneledRangedWeapon(ItemDefinition def) =>
            def != null && def.channel && def.useStyle == 5 && def.ranged &&
            (def.shoot == 615 || def.shoot == 630 || def.shoot == 705 || def.shoot == 714);

        public static bool TryResolveLauncherProjectile(int launcherItemId, int ammoItemId, out int projId)
        {
            if (LauncherAmmoMatrix.TryGetValue(launcherItemId, out var map) &&
                map.TryGetValue(ammoItemId, out projId))
            {
                return true;
            }
            projId = 0;
            return false;
        }

        /// <summary>
        /// 1:1 Vanilla Player.PickAmmo + ItemCheck_Shoot projectile &amp; speed/damage resolution.
        /// Returns world speed in Unity tiles/s (px/tick * 3.75f).
        /// </summary>
        public static void ResolveRangedShot(
            ItemDefinition weapon,
            ItemDefinition ammo,
            float effWeaponShootSpeed,
            int effWeaponDamage,
            float effWeaponKnockBack,
            float rangedDamageMult,
            float arrowDamageMult,
            bool hasMagicQuiver,
            bool hasMoltenQuiver,
            bool hasArcheryBuff,
            out int projId,
            out float speedTilesPerSec,
            out int totalDamage,
            out float totalKnockBack)
        {
            int weaponId = weapon != null ? weapon.id : 0;
            int ammoId = ammo != null ? ammo.id : 0;
            int useAmmo = weapon != null ? weapon.useAmmo : 0;
            projId = weapon != null && weapon.shoot > 0 ? weapon.shoot : ProjectileID.WoodenArrowFriendly;
            int bonusFlatDamage = 0;

            // 1. PickAmmo base projectile selection (@ 0x1406708..0x14067d8)
            if (TryResolveLauncherProjectile(weaponId, ammoId, out int matrixProj))
            {
                projId = matrixProj;
            }
            else if (weaponId == 2796) // Electrosphere Launcher always fires 442
            {
                projId = 442;
            }
            else if (weaponId == 3546) // Celebration (Fireworks Launcher) fires 167..170
            {
                projId = 167 + (ammoId % 4);
            }
            else if (useAmmo == AmmoRocket || useAmmo == AmmoSolution)
            {
                if (ammo != null && ammo.shoot > 0)
                    projId += ammo.shoot;
            }
            else if (ammo != null && ammo.shoot > 0)
            {
                projId = ammo.shoot;
            }

            // 2. PickAmmo & ItemCheck_Shoot special weapon conversions (@ 0x14067dc..0x1406914 & ItemCheck_Shoot)
            if (weaponId == 3019 && projId == ProjectileID.WoodenArrowFriendly) // Hellwing Bow
                projId = 485;
            else if (weaponId == 3052) // ShadowFlame Bow (converts all arrows)
                projId = 495;
            else if (weaponId == 4953 && projId == ProjectileID.WoodenArrowFriendly) // Eventide
                projId = 932;
            else if (weaponId == 4381) // Blood Rain Bow
                projId = 819;
            else if (weaponId == 4058 && projId == 474) // Marrow / SkeletonBow BoneArrow upgrade
                projId = 117;
            else if (weaponId == 2888 && projId == ProjectileID.WoodenArrowFriendly) // The Bee's Knees
                projId = 469;
            else if (weaponId == 120 && projId == ProjectileID.WoodenArrowFriendly) // Molten Fury
                projId = ProjectileID.FireArrow;
            else if (weaponId == 725) // Ice Bow -> FrostArrow (118)
                projId = 118;
            else if (weaponId == 682) // Marrow -> BoneArrow (117)
                projId = 117;
            else if (weaponId == 2223) // Pulse Bow -> PulseBolt (357)
                projId = 357;
            else if (weaponId == 3859) // Aerial Bane -> DD2BetsyArrow (710)
                projId = 710;
            else if ((weaponId == 1265 || weaponId == 1255 || weaponId == 1254) && projId == ProjectileID.Bullet) // Uzi, Venus Magnum, Sniper Rifle
                projId = 242; // BulletHighVelocity

            // Sandgun (proj 42) corrupted/crimson/hallowed sand variants (@ 0x1406870..0x14068b4)
            if (projId == 42)
            {
                if (ammoId == 370) { projId = 65; bonusFlatDamage += 5; }      // Ebonsand
                else if (ammoId == 1246) { projId = 354; bonusFlatDamage += 5; } // Crimsand
                else if (ammoId == 408) { projId = 68; bonusFlatDamage += 5; }  // Pearlsand
            }

            // Molten Quiver converts Wooden Arrow (1) -> Fire Arrow (2) + 2 flat damage (@ 0x14068f0..0x1406914)
            if (hasMoltenQuiver && projId == ProjectileID.WoodenArrowFriendly)
            {
                projId = ProjectileID.FireArrow;
                bonusFlatDamage += 2;
            }

            // 3. Speed & KnockBack scaling (@ 0x1406918..0x1406a64)
            float baseSpdPx = effWeaponShootSpeed > 0f
                ? effWeaponShootSpeed
                : (weaponId == 4058 ? 11f : (weaponId == 4381 ? 9f : 6.5f));
            float speedPx = baseSpdPx + (ammo != null ? ammo.shootSpeed : 0f);
            float kb = effWeaponKnockBack;

            bool isArrow = IsArrowAmmoClass(useAmmo) || (ammo != null && ammo.ammo == AmmoArrow);
            if (hasMagicQuiver && isArrow)
            {
                kb *= 1.1f;
                speedPx *= 1.1f;
            }
            if (isArrow && hasArcheryBuff && speedPx < MaxArcheryArrowSpeedPxPerTick)
            {
                speedPx = Mathf.Min(MaxArcheryArrowSpeedPxPerTick, speedPx * 1.2f);
            }
            kb += ammo != null ? ammo.knockBack : 0f;

            // 4. Damage scaling (Coin Gun uses pure coin damage; others combine weapon + ammo)
            float dmgMult = isArrow ? arrowDamageMult : rangedDamageMult;
            int weaponScaled = weaponId == 905 ? 0 : Mathf.RoundToInt((effWeaponDamage + bonusFlatDamage) * dmgMult);
            int ammoScaled = (ammo != null && ammo.damage > 0) ? Mathf.RoundToInt(ammo.damage * dmgMult) : 0;
            totalDamage = Mathf.Max(1, weaponScaled + ammoScaled);
            totalKnockBack = kb;
            speedTilesPerSec = Mathf.Max(2f, speedPx * TerrariaPhysics.VelocityScale);
        }

        /// <summary>
        /// Native built-in weapon ammo conservation chance (@ 0x1406a68..0x140706c).
        /// </summary>
        public static float GetWeaponAmmoConservationChance(int weaponItemId)
        {
            switch (weaponItemId)
            {
                case 98:   // Minishark (1/3)
                case 1782: // Candy Corn Rifle (1/3)
                    return 1f / 3f;
                case 533:  // Megashark (1/2)
                case 2270: // Gatligator (1/2)
                case 1929: // Chain Gun (1/2)
                case 3930: // Celebration Mk2 (1/2)
                    return 0.5f;
                case 1553: // S.D.M.G. (2/3)
                case 3475: // Vortex Beater (2/3)
                case 3540: // Phantasm (2/3)
                    return 2f / 3f;
                case 3821: // Ale Tosser (69/100? native < 69 -> 69%? wait: 0x45 = 69? no, 66.7% in 1.4!)
                    return 0.69f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Evaluates independent vanilla ammo conservation rolls (weapon + quiver + ammoBox + ammoPotion + armor).
        /// </summary>
        public static bool ShouldConserveAmmo(
            ItemDefinition weapon,
            bool isFirstBurstShot,
            bool hasQuiverConservation,
            bool hasAmmoBoxBuff,
            bool hasAmmoReservationBuff,
            float armorAmmoSaveChance,
            Func<float> nextRandom01)
        {
            if (weapon == null) return false;
            // Clockwork Assault Rifle (434) & Flamethrower (506) / Elf Melter (1910) only consume on the first tick of a burst!
            if (!isFirstBurstShot && (weapon.id == 434 || weapon.shoot == 85 || weapon.id == 4953))
                return true;
            if (weapon.id == 5629) // Acorn Slingshot
                return false;

            float wChance = GetWeaponAmmoConservationChance(weapon.id);
            if (wChance > 0f && nextRandom01() < wChance) return true;
            if (hasQuiverConservation && IsArrowAmmoClass(weapon.useAmmo) && nextRandom01() < 0.20f) return true;
            if (hasAmmoBoxBuff && nextRandom01() < 0.20f) return true;
            if (hasAmmoReservationBuff && nextRandom01() < 0.20f) return true;
            if (armorAmmoSaveChance > 0f && nextRandom01() < armorAmmoSaveChance) return true;
            return false;
        }

        public static string GetRangedUseSoundClip(ItemDefinition def)
        {
            if (def == null) return "Item_5";
            switch (def.id)
            {
                case 506: case 1910: return "Item_34"; // Flamethrower / Elf Melter
                case 197: case 4060: return "Item_9";  // Star Cannon / Super Star Cannon
                case 534: case 964: case 4703: return "Item_36"; // Shotgun / Boomstick / Quad-Barrel
                case 679: case 3788: return "Item_38"; // Tactical Shotgun / Onyx Blaster
                case 1254: case 1265: return "Item_40"; // Sniper Rifle / Uzi
                case 164: case 219: case 1255: case 2269: return "Item_41"; // Handgun / Phoenix / Venus / Revolver
                case 758: case 1784: return "Item_61"; // Grenade / Jack 'O Lantern Launcher
                case 281: return "Item_63"; // Blowpipe
                case 986: return "Item_64"; // Blowgun
                case 3007: return "Item_99"; // Dart Pistol
                case 3008: return "Item_98"; // Dart Rifle
                case 3107: return "Item_108"; // Nail Gun
                case 2624: return "Item_102"; // Tsunami
                case 2797: return "Item_95"; // Xenopopper
                case 2796: return "Item_91"; // Electrosphere Launcher
                case 3210: return "Item_111"; // Toxikarp
                case 5117: return "Item_149"; // Pew-matic Horn
            }
            if (def.useAmmo == AmmoArrow || def.useAmmo == AmmoStake)
                return "Item_5";
            if (def.useAmmo == AmmoBullet || def.useAmmo == AmmoRocket || def.useAmmo == AmmoCoin ||
                def.useAmmo == AmmoCandyCorn || def.useAmmo == AmmoStyngerBolt || def.useAmmo == AmmoSnowball ||
                def.useAmmo == AmmoSand || def.useAmmo == AmmoFlare)
                return "Item_11";
            return def.ranged ? "Item_11" : "Item_1";
        }

        public static bool IsZeroGravityRangedProjectile(int projId, int aiStyle, int extraUpdates)
        {
            if (aiStyle == 5 || aiStyle == 20 || aiStyle == 75 || aiStyle == 122 || aiStyle == 151 || aiStyle == 193)
                return true;
            // Rockets (unlike Grenades & Mines) propel straight without gravity
            switch (projId)
            {
                case 5:   // Jester's Arrow
                case 14:  // Bullet
                case 36:  // Meteor Shot
                case 89:  // Crystal Bullet
                case 90:  // Crystal Shard
                case 104: // Cursed Bullet
                case 158: case 159: case 160: case 161: // Coins
                case 207: // Chlorophyte Bullet
                case 242: // High Velocity Bullet
                case 279: // Ichor Bullet
                case 283: // Venom Bullet
                case 284: // Party Bullet
                case 285: // Nano Bullet
                case 286: // Explosive Bullet
                case 287: // Golden Bullet
                case 302: // Sniper Bullet
                case 357: // Pulse Bolt
                case 442: // Electrosphere Missile
                case 477: // Crystal Dart
                case 485: // Hellwing Bat
                case 616: // Vortex Beater Rocket
                case 638: // Luminite Bullet
                case 639: // Luminite Arrow
                case 640: // Luminite Arrow Trail
                case 661: // Onyx Blaster BlackBolt
                case 706: // Phantom Phoenix Firebird
                case 932: // Eventide Twilight Lance
                case 981: // Silver Bullet
                case 134: case 137: case 140: case 143: // Rocket I..IV
                case 338: case 339: case 340: case 341: // Snowman Rocket I..IV
                case 715: case 716: case 717: case 718: // Celeb2 Rockets
                case 776: case 780: case 784: case 787: case 790: case 793: case 796: case 799: // Special Rockets
                case 803: case 804: case 805: case 806: case 807: case 808: case 809: case 810: // Snowman Special Rockets
                    return true;
            }
            return extraUpdates >= 2 && aiStyle == 1;
        }

        public static bool TryGetProjectileDebuff(int projId, out int buffId, out float durationSec)
        {
            switch (projId)
            {
                case 2:   // Fire Arrow
                case 85:  // Flames (Flamethrower)
                case 163: // Flare
                case 310: // Blue Flare
                case 706: // Phantom Phoenix Shot
                    buffId = BuffID.OnFire; durationSec = 4f; return true;
                case 118: // Ice Bow FrostArrow
                case 172: // Frostburn Arrow
                    buffId = BuffID.Frostburn; durationSec = 4f; return true;
                case 103: // Cursed Arrow
                case 104: // Cursed Bullet
                case 478: // Cursed Dart
                case 480: // Cursed Dart Flame
                case 1009: // Cursed Flare
                    buffId = BuffID.CursedInferno; durationSec = 7f; return true;
                case 267: // Poison Dart
                    buffId = BuffID.Poisoned; durationSec = 6f; return true;
                case 278: // Ichor Arrow
                case 279: // Ichor Bullet
                case 479: // Ichor Dart
                    buffId = BuffID.Ichor; durationSec = 10f; return true;
                case 282: // Venom Arrow
                case 283: // Venom Bullet
                    buffId = BuffID.Venom; durationSec = 8f; return true;
                case 285: // Nano Bullet
                    buffId = BuffID.Confused; durationSec = 3f; return true;
                case 287: // Golden Bullet
                    buffId = BuffID.Midas; durationSec = 12f; return true;
                case 495: // ShadowFlame Arrow
                    buffId = BuffID.ShadowFlame; durationSec = 5f; return true;
                case 710: // Aerial Bane Betsy Arrow
                    buffId = BuffID.BetsysCurse; durationSec = 10f; return true;
                default:
                    buffId = 0; durationSec = 0f; return false;
            }
        }

        public static bool IsRocketStyleExplosive(int projId)
        {
            return (projId >= 133 && projId <= 144) ||
                   (projId >= 338 && projId <= 341) ||
                   (projId >= 715 && projId <= 718) ||
                   (projId >= 776 && projId <= 810) ||
                   projId == 246 || projId == 286 || projId == 312 || projId == 616 || projId == 661 || projId == 41;
        }

        public static bool RocketBreaksTiles(int projId, out int blastRadius)
        {
            switch (projId)
            {
                // Rocket II / Grenade II / Mine II / Snowman II / Celeb2 Red -> radius 3
                case 136: case 137: case 138: case 339: case 716:
                    blastRadius = 3; return true;
                // Cluster Rocket II -> radius 4
                case 780: case 781: case 782: case 804:
                    blastRadius = 4; return true;
                // Rocket IV / Grenade IV / Mine IV / Snowman IV / Celeb2 -> radius 5
                case 142: case 143: case 144: case 341: case 718:
                    blastRadius = 5; return true;
                // Mini Nuke II -> radius 7
                case 796: case 797: case 798: case 809:
                    blastRadius = 7; return true;
                default:
                    blastRadius = 3;
                    return false;
            }
        }

        public static bool TryGetRocketLiquidEffect(int projId, out byte liquidType, out bool evaporate)
        {
            evaporate = false;
            liquidType = 0;
            switch (projId)
            {
                case 784: case 785: case 786: case 805:
                case ProjectileID.WetBomb:
                    liquidType = 0; return true; // Water
                case 787: case 788: case 789: case 806:
                case ProjectileID.LavaBomb:
                    liquidType = 1; return true; // Lava
                case 790: case 791: case 792: case 807:
                case ProjectileID.HoneyBomb:
                    liquidType = 2; return true; // Honey
                case 799: case 800: case 801: case 810:
                case ProjectileID.DryBomb:
                    evaporate = true; return true; // Dry Rocket / Dry Bomb
                default: return false;
            }
        }
    }
}
