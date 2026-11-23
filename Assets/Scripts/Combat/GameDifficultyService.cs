using System;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// Vanilla Terraria v1.4.5.6.4 continuous difficulty level constants (GameDifficultyLevel..cctor @ RVA 0x1AC5330).
    /// </summary>
    public static class GameDifficultyLevel
    {
        public const float Journey = 0.5f;
        public const float Classic = 1.0f;
        public const float Expert = 2.0f;
        public const float Master = 3.0f;
        public const float Legendary = 4.0f;

        /// <summary>
        /// Maps WorldMap.GameMode (0=Classic, 1=Expert, 2=Master, 3=Journey) to continuous difficulty level.
        /// </summary>
        public static float FromWorldGameMode(int gameMode, bool getGoodWorld = false)
        {
            float baseDiff;
            switch (gameMode)
            {
                case 1: baseDiff = Expert; break;
                case 2: baseDiff = Master; break;
                case 3: baseDiff = Journey; break;
                case 4: baseDiff = Legendary; break;
                default: baseDiff = Classic; break;
            }
            if (getGoodWorld)
                baseDiff = Mathf.Min(Legendary, baseDiff + 1.0f);
            return baseDiff;
        }
    }

    /// <summary>
    /// Piecewise linear curve sampler (GameDifficultyData.LinearCurve @ RVA 0x1AC51A4).
    /// </summary>
    public readonly struct LinearCurve
    {
        public readonly struct Key
        {
            public readonly float Input;
            public readonly float Output;

            public Key(float input, float output)
            {
                Input = input;
                Output = output;
            }
        }

        private readonly Key[] _keys;

        public LinearCurve(params Key[] keys)
        {
            _keys = keys ?? Array.Empty<Key>();
        }

        public float Sample(float value)
        {
            if (_keys == null || _keys.Length == 0)
                return 1.0f;
            if (value <= _keys[0].Input || _keys.Length == 1)
                return _keys[0].Output;

            for (int i = 0; i < _keys.Length - 1; i++)
            {
                Key k0 = _keys[i];
                Key k1 = _keys[i + 1];
                if (value <= k1.Input)
                {
                    float span = k1.Input - k0.Input;
                    if (span <= 1e-6f) return k1.Output;
                    float t = (value - k0.Input) / span;
                    return k0.Output + (k1.Output - k0.Output) * t;
                }
            }
            return _keys[_keys.Length - 1].Output;
        }
    }

    /// <summary>
    /// Vanilla Terraria v1.4.5.6.4 8 core difficulty curves (GameDifficultyData..cctor @ RVA 0x1AC4E40).
    /// </summary>
    public static class GameDifficultyData
    {
        // +0x00: (0.5 -> 0.5), (4.0 -> 4.0)
        public static readonly LinearCurve EnemyMaxLifeMultiplier = new LinearCurve(
            new LinearCurve.Key(0.5f, 0.5f),
            new LinearCurve.Key(4.0f, 4.0f));

        // +0x08: (0.5 -> 0.5), (3.0 -> 3.0), (4.0 -> 16/3 = 5.3333335f)
        public static readonly LinearCurve EnemyDamageMultiplier = new LinearCurve(
            new LinearCurve.Key(0.5f, 0.5f),
            new LinearCurve.Key(3.0f, 3.0f),
            new LinearCurve.Key(4.0f, 16.0f / 3.0f));

        // +0x10: (0.5 -> 0.5), (3.0 -> 3.0)
        public static readonly LinearCurve HostileProjectileDamageMultiplier = new LinearCurve(
            new LinearCurve.Key(0.5f, 0.5f),
            new LinearCurve.Key(3.0f, 3.0f));

        // +0x18: (1.0 -> 1.0), (3.0 -> 0.8)
        public static readonly LinearCurve KnockbackToEnemiesMultiplier = new LinearCurve(
            new LinearCurve.Key(1.0f, 1.0f),
            new LinearCurve.Key(3.0f, 0.8f));

        // +0x20: (1.0 -> 1.0), (2.0 -> 2.5), (3.0 -> 2.5), (4.0 -> 3.5)
        public static readonly LinearCurve EnemyMoneyDropMultiplier = new LinearCurve(
            new LinearCurve.Key(1.0f, 1.0f),
            new LinearCurve.Key(2.0f, 2.5f),
            new LinearCurve.Key(3.0f, 2.5f),
            new LinearCurve.Key(4.0f, 3.5f));

        // +0x28: (0.5 -> 2.0), (1.0 -> 1.0), (2.0 -> 1.5), (3.0 -> 2.0)
        public static readonly LinearCurve TownNPCDamageMultiplier = new LinearCurve(
            new LinearCurve.Key(0.5f, 2.0f),
            new LinearCurve.Key(1.0f, 1.0f),
            new LinearCurve.Key(2.0f, 1.5f),
            new LinearCurve.Key(3.0f, 2.0f));

        // +0x30: (1.0 -> 1.0), (2.0 -> 2.0), (3.0 -> 2.5)
        public static readonly LinearCurve DebuffTimeMultiplier = new LinearCurve(
            new LinearCurve.Key(1.0f, 1.0f),
            new LinearCurve.Key(2.0f, 2.0f),
            new LinearCurve.Key(3.0f, 2.5f));

        // +0x38: (0.5 -> 0.04), (1.0 -> 0.08), (3.0 -> 0.24), (4.0 -> 0.40)
        public static readonly LinearCurve LightningPlayerDamageScaling = new LinearCurve(
            new LinearCurve.Key(0.5f, 0.04f),
            new LinearCurve.Key(1.0f, 0.08f),
            new LinearCurve.Key(3.0f, 0.24f),
            new LinearCurve.Key(4.0f, 0.40f));
    }

    public struct NpcScaledStats
    {
        public int MaxHp;
        public int Damage;
        public int Defense;
        public float KnockBackResist;
        public float CoinValue;
        public float ScaleMultiplier;
        public float Difficulty;
        public int ScaledPlayerCount;
    }

    /// <summary>
    /// Implements vanilla Terraria v1.4.5.6.4 NPC.ScaleStats 5-stage pipeline (RVA 0x120FF00):
    /// 1. Gate check -> 2. ScaleStats_ForExpertHardmode -> 3. ScaleStats_ByDifficulty ->
    /// 4. ScaleStats_ByDifficulty_Tweaks -> 5. ScaleStats_ByPlayerCount.
    /// </summary>
    public static class GameDifficultyService
    {
        // NPC.CommonMasterBossLifeReduction = 0.85 (0x3FEB333333333333 @ NPC..cctor 0x12FD534)
        public const double CommonMasterBossLifeReduction = 0.85;

        public static double Remap(double fromValue, double fromMin, double fromMax, double toMin, double toMax, bool clamped = true)
        {
            double span = fromMax - fromMin;
            if (Math.Abs(span) < 1e-9) return toMax;
            double t = (fromValue - fromMin) / span;
            if (clamped)
            {
                if (t < 0.0) t = 0.0;
                else if (t > 1.0) t = 1.0;
            }
            return toMin + (toMax - toMin) * t;
        }

        public static float Remap(float fromValue, float fromMin, float fromMax, float toMin, float toMax, bool clamped = true)
        {
            return (float)Remap((double)fromValue, fromMin, fromMax, toMin, toMax, clamped);
        }

        // NPC.GetKnockbackMultiplier_ScaledByDifficulty (RVA 0x120BB74)
        public static float GetKnockbackMultiplier_ScaledByDifficulty(float difficulty)
        {
            return GameDifficultyData.KnockbackToEnemiesMultiplier.Sample(difficulty);
        }

        // NPC.GetAttackDamage_ScaledByDifficulty (RVA 0x120BBF8)
        public static int GetAttackDamage_ScaledByDifficulty(float baseDmg, float difficulty)
        {
            return (int)(baseDmg * GameDifficultyData.EnemyDamageMultiplier.Sample(difficulty));
        }

        // NPC.GetAttackDamage_CappedAtMaster (RVA 0x120BC94)
        public static int GetAttackDamage_CappedAtMaster(float baseDmg, float difficulty)
        {
            float capped = Mathf.Min(difficulty, GameDifficultyLevel.Master);
            return (int)(baseDmg * GameDifficultyData.EnemyDamageMultiplier.Sample(capped));
        }

        // NPC.GetAttackDamage_LerpBetweenFinalValues (RVA 0x120BDA8)
        public static float GetAttackDamage_LerpBetweenFinalValues(float normalVal, float expertVal, float difficulty)
        {
            return Remap(difficulty, GameDifficultyLevel.Classic, GameDifficultyLevel.Expert, normalVal, expertVal, clamped: true);
        }

        // NPC.GetAttackDamage_ForProjectiles
        public static int GetAttackDamage_ForProjectiles(float normalDmg, float expertDmg, float difficulty)
        {
            float baseVal = GetAttackDamage_LerpBetweenFinalValues(normalDmg, expertDmg, difficulty);
            return (int)(baseVal * GameDifficultyData.HostileProjectileDamageMultiplier.Sample(difficulty));
        }

        public static bool NeedsExpertScaling(int npcId)
        {
            switch (npcId)
            {
                case NPCID.EyeofCthulhu:
                case NPCID.ServantofCthulhu:
                case NPCID.EaterofWorldsHead:
                case NPCID.EaterofWorldsBody:
                case NPCID.EaterofWorldsTail:
                case NPCID.SkeletronHead:
                case NPCID.SkeletronHand:
                case NPCID.KingSlime:
                case NPCID.SlimeSpiked:
                case NPCID.WallofFlesh:
                case NPCID.WallofFleshEye:
                case NPCID.TheHungry:
                case NPCID.TheHungryII:
                case NPCID.Retinazer:
                case NPCID.Spazmatism:
                case NPCID.SkeletronPrime:
                case NPCID.PrimeCannon:
                case NPCID.PrimeSaw:
                case NPCID.PrimeVice:
                case NPCID.PrimeLaser:
                case NPCID.TheDestroyer:
                case NPCID.TheDestroyerBody:
                case NPCID.TheDestroyerTail:
                case NPCID.Probe:
                case NPCID.QueenBee:
                case NPCID.BrainofCthulhu:
                case NPCID.Creeper:
                case NPCID.VileSpitEaterOfWorlds:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsProjectileNpc(int npcId)
        {
            return npcId == NPCID.VileSpit || npcId == NPCID.VileSpitEaterOfWorlds;
        }

        /// <summary>
        /// Full 5-stage NPC.ScaleStats pipeline (RVA 0x120FF00).
        /// </summary>
        public static NpcScaledStats ScaleStats(
            int npcId,
            int baseMaxHp,
            int baseDamage,
            int baseDefense,
            float baseKbResist,
            float baseCoinValue,
            float difficulty,
            int activePlayersCount = 1,
            bool isHardMode = false)
        {
            int players = Mathf.Max(1, activePlayersCount);
            var stats = new NpcScaledStats
            {
                MaxHp = Mathf.Max(1, baseMaxHp),
                Damage = Mathf.Max(0, baseDamage),
                Defense = baseDefense,
                KnockBackResist = baseKbResist,
                CoinValue = baseCoinValue,
                ScaleMultiplier = 1.0f,
                Difficulty = difficulty,
                ScaledPlayerCount = players
            };

            // Stage 1: Gate check (0x120FF00..0x12101A0)
            bool gatePass = NeedsExpertScaling(npcId) || (stats.MaxHp > 5 && stats.Damage > 0);
            if (!gatePass)
                return stats;

            // Stage 2: ScaleStats_ForExpertHardmode (RVA 0x1210A98)
            if (difficulty >= GameDifficultyLevel.Expert && isHardMode && !IsBossOrPart(npcId))
            {
                if (stats.MaxHp < 200) stats.MaxHp = Mathf.Max(stats.MaxHp, (int)(stats.MaxHp * 1.35f));
                if (stats.Damage > 0 && stats.Damage < 45) stats.Damage = Mathf.Max(stats.Damage, (int)(stats.Damage * 1.25f));
            }

            // Stage 3: ScaleStats_ByDifficulty (RVA 0x1210D7C)
            bool isProjNpc = IsProjectileNpc(npcId);
            if (!isProjNpc)
            {
                stats.MaxHp = (int)(stats.MaxHp * GameDifficultyData.EnemyMaxLifeMultiplier.Sample(difficulty));
                stats.CoinValue *= GameDifficultyData.EnemyMoneyDropMultiplier.Sample(difficulty);
            }
            stats.Damage = GetAttackDamage_ScaledByDifficulty(stats.Damage, difficulty);
            stats.KnockBackResist *= GetKnockbackMultiplier_ScaledByDifficulty(difficulty);

            // Stage 4: ScaleStats_ByDifficulty_Tweaks (RVA 0x121151C)
            ScaleStats_ByDifficulty_Tweaks(npcId, difficulty, ref stats);

            // Stage 5: ScaleStats_ByPlayerCount (RVA 0x1210FB8)
            if (difficulty >= GameDifficultyLevel.Expert)
                ScaleStats_ByPlayerCount(npcId, players, ref stats);

            if (!isProjNpc && stats.MaxHp < 6 && baseMaxHp >= 6)
                stats.MaxHp = 6;

            return stats;
        }

        private static void ScaleStats_ByDifficulty_Tweaks(int npcId, float diff, ref NpcScaledStats stats)
        {
            double d11 = 1.0; // Expert life tweak
            double d12 = 1.0; // Master life tweak
            double d13 = 1.0; // Expert damage tweak
            bool hasTweak = true;

            switch (npcId)
            {
                case NPCID.EyeofCthulhu: // 4: 2800 / 15 / 12 -> 3640 / 4641
                    d11 = 0.65; d12 = CommonMasterBossLifeReduction; d13 = 1.0;
                    break;
                case NPCID.KingSlime: // 50: 2000 / 40 / 10 -> 2800 / 3570
                    d11 = 0.70; d12 = CommonMasterBossLifeReduction; d13 = 0.8;
                    break;
                case NPCID.EaterofWorldsHead: // 13: 150 / 22 / 2 -> 210 / 268
                    d11 = 0.70; d12 = CommonMasterBossLifeReduction; d13 = 1.1;
                    if (diff >= GameDifficultyLevel.Expert) { stats.ScaleMultiplier *= 1.2f; stats.Defense += 2; }
                    break;
                case NPCID.EaterofWorldsBody: // 14: 150 / 13 / 4 -> 210 / 268
                case NPCID.EaterofWorldsTail: // 15: 150 / 11 / 8 -> 210 / 268
                    d11 = 0.70; d12 = CommonMasterBossLifeReduction; d13 = 0.8;
                    if (diff >= GameDifficultyLevel.Expert) { stats.ScaleMultiplier *= 1.2f; stats.Defense += 2; }
                    break;
                case NPCID.BrainofCthulhu: // 266: 1250 / 30 / 14 -> 2125 / 2709
                case NPCID.Creeper:        // 267: 100 / 20 / 10 -> 170 / 216
                    d11 = 0.85; d12 = CommonMasterBossLifeReduction; d13 = 0.9;
                    if (diff >= GameDifficultyLevel.Expert) stats.ScaleMultiplier *= 1.05f;
                    break;
                case NPCID.SkeletronHead: // 35: 4400 / 32 / 10 -> 8800 / 11220
                    d11 = 1.0; d12 = CommonMasterBossLifeReduction; d13 = 1.1;
                    break;
                case NPCID.SkeletronHand: // 36: 600 / 20 / 14 -> 1560 / 1989
                    d11 = 1.3; d12 = CommonMasterBossLifeReduction; d13 = 1.1;
                    break;
                case NPCID.QueenBee: // 222: 3400 / 30 / 8 -> 4760 / 6069
                    d11 = 0.70; d12 = CommonMasterBossLifeReduction; d13 = 0.9;
                    break;
                case NPCID.WallofFlesh:    // 113: 8000 / 50 / 12 -> 11200 / 14280
                case NPCID.WallofFleshEye: // 114: 8000 / 50 / 0  -> 11200 / 14280
                    d11 = 0.70; d12 = CommonMasterBossLifeReduction; d13 = 1.5;
                    if (diff >= GameDifficultyLevel.Expert) stats.Defense += 6;
                    break;
                case NPCID.TheHungry:   // 115: 240 / 30 / 10 -> 336 / 504
                    d11 = 0.70; d12 = 1.0; d13 = 1.0;
                    if (diff >= GameDifficultyLevel.Expert) stats.Defense += 6;
                    break;
                case NPCID.TheHungryII: // 116: 80 / 30 / 6 -> 112 / 168
                    d11 = 0.70; d12 = 1.0; d13 = 1.0;
                    break;
                case NPCID.Retinazer:      // 125
                case NPCID.Spazmatism:     // 126
                case NPCID.SkeletronPrime: // 127
                case NPCID.PrimeCannon:    // 128
                case NPCID.PrimeSaw:       // 129
                case NPCID.PrimeVice:      // 130
                case NPCID.PrimeLaser:     // 131
                    d11 = 0.75; d12 = CommonMasterBossLifeReduction; d13 = 0.85;
                    break;
                case NPCID.TheDestroyer:     // 134: 80000 / 70 / 0 -> 120000 / 153000
                    d11 = 0.75; d12 = CommonMasterBossLifeReduction; d13 = 2.0;
                    if (diff >= GameDifficultyLevel.Expert) stats.ScaleMultiplier *= 1.05f;
                    break;
                case NPCID.TheDestroyerBody: // 135: 80000 / 55 / 30
                case NPCID.TheDestroyerTail: // 136: 80000 / 40 / 35
                    d11 = 0.75; d12 = CommonMasterBossLifeReduction; d13 = 0.85;
                    if (diff >= GameDifficultyLevel.Expert) stats.ScaleMultiplier *= 1.05f;
                    break;
                case NPCID.Probe: // 139: 200 / 50 / 20 -> 300 / 450
                    d11 = 0.75; d12 = 1.0; d13 = 0.8;
                    if (diff >= GameDifficultyLevel.Expert) stats.ScaleMultiplier *= 1.05f;
                    break;
                default:
                    hasTweak = false;
                    break;
            }

            if (!hasTweak)
                return;

            double lifeMult = Remap(diff, 1.0, 2.0, 1.0, d11, clamped: true)
                            * Remap(diff, 2.0, 3.0, 1.0, d12, clamped: true);
            stats.MaxHp = (int)Math.Round(stats.MaxHp * lifeMult);
            stats.Damage = (int)Math.Round(stats.Damage * Remap(diff, 1.0, 2.0, 1.0, d13, clamped: true));
        }

        private static void ScaleStats_ByPlayerCount(int npcId, int numPlayers, ref NpcScaledStats stats)
        {
            if (numPlayers <= 1 || !IsBossOrPart(npcId))
                return;

            // RVA 0x1210FB8 empirical multiplayer life recurrence
            float mult = 1.0f;
            float step = 0.35f;
            for (int i = 1; i < numPlayers; i++)
            {
                mult += step;
                step += (1.0f - step) / 3.0f;
            }
            if (mult > 8.0f)
                mult = (mult * 2.0f + 8.0f) / 3.0f;
            if (mult > 1000.0f)
                mult = 1000.0f;

            if (npcId == NPCID.Probe)
            {
                float probeMult = Mathf.Lerp(1.0f, mult, 0.66666667f);
                stats.MaxHp = (int)Math.Round(stats.MaxHp * probeMult);
            }
            else
            {
                stats.MaxHp = (int)Math.Round(stats.MaxHp * mult);
            }

            // Multiplayer knockback resistance decay for Brain/Creeper & Hungry
            if (npcId == NPCID.BrainofCthulhu || npcId == NPCID.Creeper)
            {
                float extra = mult - 1.0f;
                while (extra >= 0.34f)
                {
                    stats.KnockBackResist *= 0.8f;
                    extra -= 0.34f;
                }
                if (stats.KnockBackResist < 0.1f)
                    stats.KnockBackResist = 0f;
            }
            else if (npcId == NPCID.TheHungry || npcId == NPCID.TheHungryII)
            {
                if (numPlayers >= 5)
                    stats.KnockBackResist = 0f;
                else if (numPlayers >= 2)
                    stats.KnockBackResist *= Mathf.Max(0f, 1.0f - step);
            }
        }

        private static bool IsBossOrPart(int npcId)
        {
            switch (npcId)
            {
                case NPCID.EyeofCthulhu:
                case NPCID.EaterofWorldsHead:
                case NPCID.EaterofWorldsBody:
                case NPCID.EaterofWorldsTail:
                case NPCID.SkeletronHead:
                case NPCID.SkeletronHand:
                case NPCID.KingSlime:
                case NPCID.WallofFlesh:
                case NPCID.WallofFleshEye:
                case NPCID.TheHungry:
                case NPCID.TheHungryII:
                case NPCID.Retinazer:
                case NPCID.Spazmatism:
                case NPCID.SkeletronPrime:
                case NPCID.PrimeCannon:
                case NPCID.PrimeSaw:
                case NPCID.PrimeVice:
                case NPCID.PrimeLaser:
                case NPCID.TheDestroyer:
                case NPCID.TheDestroyerBody:
                case NPCID.TheDestroyerTail:
                case NPCID.Probe:
                case NPCID.QueenBee:
                case NPCID.BrainofCthulhu:
                case NPCID.Creeper:
                    return true;
                default:
                    return false;
            }
        }
    }
}
