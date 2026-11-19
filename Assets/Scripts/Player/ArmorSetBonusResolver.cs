using TerrariaMod.Data;

namespace TerrariaMod.Player
{
    public struct ArmorSetBonusStats
    {
        public bool HasActiveSet;
        public string BenefitKey;
        public string DescriptionZh;
        public int BonusDefense;
        public float BonusDamageMult;
        public int BonusCrit;
        public float BonusMoveSpeed;
        public float BonusMeleeSpeed;
        public float ManaCostMult;
        public float MiningSpeedMult;
        public float BonusLifeRegen;
        public bool KnockbackImmune;
        public bool FireImmune;
        public bool Thorns;
        public bool EmitsLight;
    }

    /// <summary>
    /// 1:1 vanilla armor set bonus evaluator backed by Assets/Data/ArmorSets.json (100 vanilla sets).
    /// </summary>
    public static class ArmorSetBonusResolver
    {
        public static ArmorSetBonusStats Evaluate(int headItemId, int bodyItemId, int legItemId)
        {
            var stats = new ArmorSetBonusStats { ManaCostMult = 1f, MiningSpeedMult = 1f };
            if (!GameDataRegistry.IsInitialized) return stats;

            var sets = GameDataRegistry.ArmorSets;
            for (int i = 0; i < sets.Count; i++)
            {
                var s = sets[i];
                if (s == null) continue;
                bool headOk = s.headIds == null || s.headIds.Count == 0 || s.headIds.Contains(headItemId);
                bool bodyOk = s.bodyIds == null || s.bodyIds.Count == 0 || s.bodyIds.Contains(bodyItemId);
                bool legOk = s.legIds == null || s.legIds.Count == 0 || s.legIds.Contains(legItemId);
                if (!headOk || !bodyOk || !legOk) continue;

                stats.HasActiveSet = true;
                stats.BenefitKey = s.ShortBenefitName;
                stats.DescriptionZh = !string.IsNullOrEmpty(s.descriptionZh) ? s.descriptionZh : s.descriptionEn;
                ApplyBenefitStats(ref stats, stats.BenefitKey);
                break;
            }
            return stats;
        }

        private static void ApplyBenefitStats(ref ArmorSetBonusStats st, string key)
        {
            switch (key)
            {
                case "Wood": st.BonusDefense += 1; break;
                case "AshWood": st.BonusDefense += 1; st.FireImmune = true; break;
                case "Cactus": st.BonusDefense += 1; st.Thorns = true; break;
                case "MetalTier1": st.BonusDefense += 2; break;
                case "MetalTier2": st.BonusDefense += 3; break;
                case "Platinum": st.BonusDefense += 4; break;
                case "Pumpkin": st.BonusDamageMult += 0.10f; break;
                case "Gladiator": st.KnockbackImmune = true; break;
                case "Ninja": st.BonusMoveSpeed += 0.20f; break;
                case "Mining": st.MiningSpeedMult += 0.30f; st.EmitsLight = true; break;
                case "ShadowScale": st.BonusMoveSpeed += 0.15f; st.BonusMeleeSpeed += 0.15f; break;
                case "Crimson": st.BonusLifeRegen += 2.0f; break;
                case "Molten": st.BonusDamageMult += 0.10f; st.FireImmune = true; break;
                case "Jungle": st.ManaCostMult *= 0.84f; break;
                case "Meteor": st.ManaCostMult *= 0.50f; break;
                case "Necro": st.BonusCrit += 10; break;
                case "Fossil": st.BonusCrit += 8; break;
                case "Bee": st.BonusDamageMult += 0.10f; break;
                case "ObsidianOutlaw": st.BonusDamageMult += 0.15f; st.BonusMeleeSpeed += 0.15f; break;
                case "Spider": st.BonusDamageMult += 0.12f; break;
                case "CobaltMelee": st.BonusMeleeSpeed += 0.15f; break;
                case "CobaltCaster": st.ManaCostMult *= 0.86f; break;
                case "CobaltRanged": st.BonusCrit += 10; break;
                case "MythrilMelee": st.BonusCrit += 10; break;
                case "MythrilCaster": st.ManaCostMult *= 0.83f; break;
                case "MythrilRanged": st.BonusDamageMult += 0.10f; break;
                case "AdamantiteMelee": st.BonusMeleeSpeed += 0.20f; st.BonusMoveSpeed += 0.20f; break;
                case "AdamantiteCaster": st.ManaCostMult *= 0.81f; break;
                case "AdamantiteRanged": st.BonusCrit += 12; break;
                case "Palladium": st.BonusLifeRegen += 2.5f; break;
                case "Orichalcum": st.BonusDamageMult += 0.12f; break;
                case "Titanium": st.BonusDefense += 4; break;
                case "Frost": st.BonusDamageMult += 0.10f; break;
                case "Forbidden": st.BonusDamageMult += 0.15f; break;
                case "Hallowed": st.BonusDefense += 4; st.BonusDamageMult += 0.10f; break;
                case "HallowedSummoner": st.BonusDamageMult += 0.15f; break;
                case "Chlorophyte": st.BonusDamageMult += 0.12f; break;
                case "ChlorophyteMelee": st.BonusDamageMult += 0.10f; st.BonusDefense += 5; break;
                case "ChlorophyteSummon": st.BonusDamageMult += 0.15f; break;
                case "Turtle": st.Thorns = true; st.BonusDefense += 6; break;
                case "BeetleDefense": st.BonusDefense += 12; break;
                case "BeetleDamage": st.BonusDamageMult += 0.20f; st.BonusMeleeSpeed += 0.20f; break;
                case "Shroomite": st.BonusDamageMult += 0.20f; st.BonusCrit += 10; break;
                case "SpectreHealing": st.BonusLifeRegen += 2.0f; break;
                case "SpectreDamage": st.BonusDamageMult += 0.18f; break;
                case "Tiki": st.BonusDamageMult += 0.15f; break;
                case "Spooky": st.BonusDamageMult += 0.25f; break;
                case "Solar": st.BonusDefense += 10; st.BonusDamageMult += 0.20f; st.KnockbackImmune = true; break;
                case "Vortex": st.BonusDamageMult += 0.25f; st.BonusCrit += 15; break;
                case "Nebula": st.BonusDamageMult += 0.22f; st.BonusLifeRegen += 2.5f; break;
                case "Stardust": st.BonusDamageMult += 0.25f; break;
                case "CrystalAssassin": st.BonusDamageMult += 0.10f; st.BonusCrit += 10; break;
                case "Wizard": st.BonusCrit += 10; break;
                case "MagicHat": st.BonusDamageMult += 0.08f; break;
            }
        }
    }
}
