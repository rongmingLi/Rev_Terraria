using System.Text;
using TerrariaMod.Combat;
using UnityEngine;

namespace TerrariaMod.Data
{
    /// <summary>
    /// Data-driven prefix/modifier calculations backed by Assets/Data/Prefixes.json (97 vanilla prefixes).
    /// </summary>
    public static class PrefixUtility
    {
        private static readonly int[] AccessoryPrefixPool =
        {
            62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80
        };

        private static readonly int[] MeleePrefixPool =
        {
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 36, 37, 38, 39, 40, 41,
            42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 53, 54, 55, 56, 57, 59, 60, 61, 81
        };

        private static readonly int[] RangedPrefixPool =
        {
            16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 36, 37, 38, 39, 40, 41,
            53, 54, 55, 56, 57, 58, 59, 60, 61, 82
        };

        private static readonly int[] MagicPrefixPool =
        {
            26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41,
            52, 53, 54, 55, 56, 57, 59, 60, 61, 83
        };

        private static readonly int[] SummonStaffPrefixPool =
        {
            26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41,
            52, 53, 54, 55, 56, 57, 59, 60, 61, 83, 85, 86, 87, 88, 89
        };

        private static readonly int[] WhipPrefixPool =
        {
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 36, 37, 38, 39, 40, 41,
            53, 54, 55, 56, 57, 59, 60, 61, 81, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97
        };

        public static PrefixDefinition GetPrefix(byte prefixId)
        {
            if (prefixId == 0 || !GameDataRegistry.IsInitialized)
                return null;
            return GameDataRegistry.Prefixes.GetById(prefixId);
        }

        public static string FormatItemName(ItemDefinition def, byte prefixId)
        {
            if (def == null) return string.Empty;
            string baseName = !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : def.internalName;
            var pref = GetPrefix(prefixId);
            if (pref == null) return baseName;
            string pName = !string.IsNullOrEmpty(pref.nameZh) ? pref.nameZh : pref.nameEn;
            return string.IsNullOrEmpty(pName) ? baseName : $"{pName} {baseName}";
        }

        public static int GetEffectiveDamage(ItemDefinition def, byte prefixId)
        {
            if (def == null || def.damage <= 0) return 0;
            var pref = GetPrefix(prefixId);
            if (pref == null || Mathf.Approximately(pref.damageMult, 1f)) return def.damage;
            return Mathf.Max(1, Mathf.RoundToInt(def.damage * pref.damageMult));
        }

        public static float GetEffectiveKnockBack(ItemDefinition def, byte prefixId)
        {
            if (def == null) return 0f;
            var pref = GetPrefix(prefixId);
            return pref != null ? def.knockBack * pref.knockBackMult : def.knockBack;
        }

        public static int GetEffectiveUseTime(int baseTicks, byte prefixId)
        {
            if (baseTicks <= 0) return baseTicks;
            var pref = GetPrefix(prefixId);
            if (pref == null || Mathf.Approximately(pref.useTimeMult, 1f)) return baseTicks;
            return Mathf.Max(2, Mathf.RoundToInt(baseTicks * pref.useTimeMult));
        }

        public static float GetEffectiveScale(ItemDefinition def, byte prefixId)
        {
            float s = def != null && def.scale > 0f ? def.scale : 1f;
            var pref = GetPrefix(prefixId);
            return pref != null ? s * pref.scaleMult : s;
        }

        public static float GetEffectiveShootSpeed(ItemDefinition def, byte prefixId)
        {
            if (def == null) return 0f;
            var pref = GetPrefix(prefixId);
            return pref != null ? def.shootSpeed * pref.shootSpeedMult : def.shootSpeed;
        }

        public static int GetEffectiveMana(ItemDefinition def, byte prefixId)
        {
            if (def == null || def.mana <= 0) return 0;
            var pref = GetPrefix(prefixId);
            if (pref == null || Mathf.Approximately(pref.manaMult, 1f)) return def.mana;
            return Mathf.Max(1, Mathf.RoundToInt(def.mana * pref.manaMult));
        }

        public static int GetEffectiveCrit(ItemDefinition def, byte prefixId)
        {
            int c = 4 + (def != null ? def.crit : 0);
            var pref = GetPrefix(prefixId);
            if (pref != null) c += pref.critBonus;
            return Mathf.Max(0, c);
        }

        public static bool CanHavePrefix(ItemDefinition def)
        {
            return GetPoolForItem(def) != null;
        }

        private static int[] GetPoolForItem(ItemDefinition def)
        {
            if (def == null || def.maxStack > 1 || def.consumable)
                return null;
            if (def.accessory)
                return AccessoryPrefixPool;
            if (def.damage > 0)
            {
                if (WhipTagCatalog.IsWhipItem(def.id))
                    return WhipPrefixPool;
                if (def.summon || def.sentry)
                    return SummonStaffPrefixPool;
                if (def.ranged || def.useAmmo > 0)
                    return RangedPrefixPool;
                if (def.magic || def.mana > 0)
                    return MagicPrefixPool;
                return MeleePrefixPool;
            }
            if (def.pick > 0 || def.axe > 0 || def.hammer > 0)
                return MeleePrefixPool;
            return null;
        }

        private static readonly System.Random PrefixRng = new System.Random();

        public static byte RollRandomPrefix(ItemDefinition def)
        {
            int[] pool = GetPoolForItem(def);
            if (pool == null || pool.Length == 0) return 0;
            if (PrefixRng.NextDouble() > 0.75) return 0; // Vanilla ~75% chance to roll a prefix
            return (byte)pool[PrefixRng.Next(0, pool.Length)];
        }

        public static byte RollReforgePrefix(ItemDefinition def, byte currentPrefix)
        {
            int[] pool = GetPoolForItem(def);
            if (pool == null || pool.Length == 0) return 0;
            if (pool.Length == 1) return (byte)pool[0];

            for (int attempt = 0; attempt < 16; attempt++)
            {
                byte candidate = (byte)pool[PrefixRng.Next(0, pool.Length)];
                if (candidate != currentPrefix)
                    return candidate;
            }
            for (int i = 0; i < pool.Length; i++)
            {
                if ((byte)pool[i] != currentPrefix)
                    return (byte)pool[i];
            }
            return (byte)pool[0];
        }

        public static float GetPrefixValueMultiplier(byte prefixId)
        {
            var pref = GetPrefix(prefixId);
            if (pref == null) return 1f;

            if (pref.category == "Accessory")
            {
                float tier = pref.defenseBonus * 0.1f +
                             (pref.manaBonus / 20f) * 0.15f +
                             pref.critBonus * 0.05f +
                             pref.damageBonus * 5f +
                             pref.moveSpeedBonus * 5f +
                             pref.meleeSpeedBonus * 5f;
                return Mathf.Clamp(1f + Mathf.Max(0.05f, tier * 0.15f), 1.05f, 1.55f);
            }

            float mult = 1f;
            if (pref.damageMult > 0f) mult *= pref.damageMult;
            if (pref.useTimeMult > 0f) mult *= (2f - pref.useTimeMult);
            if (pref.scaleMult > 0f) mult *= (1f + (pref.scaleMult - 1f) * 0.5f);
            if (pref.shootSpeedMult > 0f) mult *= (1f + (pref.shootSpeedMult - 1f) * 0.5f);
            if (pref.knockBackMult > 0f) mult *= (1f + (pref.knockBackMult - 1f) * 0.4f);
            if (pref.manaMult > 0f) mult *= (1f + (1f - pref.manaMult) * 0.5f);
            mult += pref.critBonus * 0.02f;
            mult += pref.tagDamageBonus * 0.03f;
            mult += pref.armorPenetrationBonus * 0.025f;
            return Mathf.Clamp(mult * mult, 0.35f, 3.1f);
        }

        public static long GetReforgeCost(ItemDefinition def, byte prefixId, float happinessMult = 1f)
        {
            if (def == null) return 0;
            long baseVal = def.value > 0 ? def.value : 300;
            double modifiedVal = baseVal * GetPrefixValueMultiplier(prefixId);
            double cost = (modifiedVal / 3.0) * Mathf.Clamp(happinessMult, 0.70f, 1.40f);
            return System.Math.Max(100L, (long)System.Math.Round(cost));
        }

        public static void AppendPrefixTooltipLines(StringBuilder sb, byte prefixId)
        {
            var pref = GetPrefix(prefixId);
            if (pref == null) return;

            if (pref.category == "Accessory")
            {
                if (pref.defenseBonus != 0) AppendSignedLine(sb, $"+{pref.defenseBonus} 防御", true);
                if (pref.manaBonus != 0) AppendSignedLine(sb, $"+{pref.manaBonus} 最大魔力", true);
                if (pref.critBonus != 0) AppendSignedLine(sb, $"+{pref.critBonus}% 暴击率", true);
                if (pref.damageBonus > 0f) AppendSignedLine(sb, $"+{Mathf.RoundToInt(pref.damageBonus * 100f)}% 伤害", true);
                if (pref.moveSpeedBonus > 0f) AppendSignedLine(sb, $"+{Mathf.RoundToInt(pref.moveSpeedBonus * 100f)}% 移动速度", true);
                if (pref.meleeSpeedBonus > 0f) AppendSignedLine(sb, $"+{Mathf.RoundToInt(pref.meleeSpeedBonus * 100f)}% 近战速度", true);
                return;
            }

            AppendPercentDelta(sb, pref.damageMult - 1f, "伤害", true);
            AppendPercentDelta(sb, 1f - pref.useTimeMult, "速度", true);
            if (pref.critBonus != 0) AppendSignedLine(sb, $"{(pref.critBonus > 0 ? "+" : "")}{pref.critBonus}% 暴击率", pref.critBonus > 0);
            AppendPercentDelta(sb, pref.scaleMult - 1f, "大小", true);
            AppendPercentDelta(sb, pref.shootSpeedMult - 1f, "射速", true);
            AppendPercentDelta(sb, pref.knockBackMult - 1f, "击退", true);
            AppendPercentDelta(sb, pref.manaMult - 1f, "魔力消耗", false);
            if (pref.tagDamageBonus != 0) AppendSignedLine(sb, $"+{pref.tagDamageBonus} 召唤标记伤害", pref.tagDamageBonus > 0);
            if (pref.armorPenetrationBonus != 0) AppendSignedLine(sb, $"+{pref.armorPenetrationBonus} 护甲穿透", pref.armorPenetrationBonus > 0);
        }

        private static void AppendPercentDelta(StringBuilder sb, float delta, string label, bool positiveIsGood)
        {
            int pct = Mathf.RoundToInt(delta * 100f);
            if (pct == 0) return;
            bool good = positiveIsGood ? pct > 0 : pct < 0;
            string sign = pct > 0 ? "+" : "";
            AppendSignedLine(sb, $"{sign}{pct}% {label}", good);
        }

        private static void AppendSignedLine(StringBuilder sb, string text, bool isGood)
        {
            if (sb.Length > 0 && sb[sb.Length - 1] != '\n')
                sb.Append('\n');
            string hex = isGood ? "#7FF088" : "#F57E7E";
            sb.Append($"<color={hex}>{text}</color>");
        }
    }
}
