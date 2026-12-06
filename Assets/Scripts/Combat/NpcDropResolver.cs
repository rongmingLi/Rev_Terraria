using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// Data-driven NPC loot resolver backed by Assets/Data/NPCDrops.json and NPCs.json (value):
    /// - Splits NPC.value into Platinum / Gold / Silver / Copper coins with vanilla +/-10% variance
    /// - Evaluates Common, OneFromOptions, NormalvsExpert, BossBag, MasterModeCommonDrop, Food, Gel rules
    /// - Provides vanilla baseline drops for slimes / demon eyes / bosses where static-array pools apply.
    /// </summary>
    public static class NpcDropResolver
    {
        public static void ResolveAndSpawnDrops(
            int npcId,
            int aiStyle,
            bool isBoss,
            float coinValue,
            Vector2 pos,
            TerrariaWorldController worldCtrl,
            bool isExpert = false,
            bool isMaster = false,
            bool spawnedFromStatue = false)
        {
            if (worldCtrl == null) return;

            // Resolve the bag before settling coins. Some bags pay the NPC value on opening.
            var rules = GameDataRegistry.IsInitialized ? GameDataRegistry.NpcDrops.GetDropsForNpc(npcId) : null;
            bool hasGelRule = false;
            bool hasLensRule = false;
            if (rules != null)
            {
                for (int i = 0; i < rules.Count; i++)
                {
                    var rule = rules[i];
                    if (rule == null) continue;
                    hasGelRule |= rule.itemId == ItemID.Gel;
                    hasLensRule |= rule.itemId == ItemID.Lens;
                    bool dropped = EvaluateRule(rule, pos, worldCtrl, isExpert, isMaster, isBoss, spawnedFromStatue);
                    if (dropped && rule.rule == "BossBag" && GameDataRegistry.Items.TryGet(rule.itemId, out var bag)
                        && bag.openCoinNpcId == npcId)
                        coinValue = 0;
                }
            }

            if (GameDataRegistry.IsInitialized)
                foreach (var rule in GameDataRegistry.NpcDrops.GlobalDrops)
                    EvaluateRule(rule, pos, worldCtrl, isExpert, isMaster, isBoss, spawnedFromStatue);

            SpawnCoinsFromValue(coinValue, pos, worldCtrl);

            // Baseline drops for static-array pools (e.g. Slimes -> Gel, Demon Eye -> Lens, Boss -> Healing Potions)
            if (aiStyle == 1 && npcId != NPCID.KingSlime && !hasGelRule)
            {
                SpawnWithScatter(worldCtrl, ItemID.Gel, Random.Range(1, 3), pos);
            }
            else if (npcId == NPCID.DemonEye && !hasLensRule)
            {
                if (Random.value < 0.35f)
                    SpawnWithScatter(worldCtrl, ItemID.Lens, 1, pos);
            }
            else if (npcId == NPCID.EyeofCthulhu && !isExpert && (rules == null || rules.Count == 0))
            {
                SpawnWithScatter(worldCtrl, ItemID.DemoniteOre, Random.Range(30, 56), pos);
                SpawnWithScatter(worldCtrl, ItemID.UnholyArrow, Random.Range(20, 41), pos);
                SpawnWithScatter(worldCtrl, ItemID.CorruptSeeds, Random.Range(1, 4), pos);
            }
            else if (npcId == NPCID.KingSlime && !isExpert)
            {
                SpawnWithScatter(worldCtrl, ItemID.Solidifier, 1, pos);
                int[] ninjaSet = { ItemID.NinjaHood, ItemID.NinjaShirt, ItemID.NinjaPants };
                SpawnWithScatter(worldCtrl, ninjaSet[Random.Range(0, ninjaSet.Length)], 1, pos);
                if (Random.value < 0.25f)
                    SpawnWithScatter(worldCtrl, ItemID.SlimySaddle, 1, pos);
            }

            if (isBoss)
                SpawnWithScatter(worldCtrl, ItemID.LesserHealingPotion, Random.Range(5, 16), pos);
        }

        private static bool EvaluateRule(
            NpcDropRuleDefinition rule,
            Vector2 pos,
            TerrariaWorldController worldCtrl,
            bool isExpert,
            bool isMaster,
            bool isBoss,
            bool spawnedFromStatue)
        {
            if (rule == null || string.IsNullOrEmpty(rule.rule)) return false;

            if (rule.rule == "ByCondition" && !MeetsCondition(rule.condition, isExpert, isBoss, worldCtrl.World,
                WorldEventManager.Instance, spawnedFromStatue))
                return false;

            switch (rule.rule)
            {
                case "BossBag":
                    if (isExpert && rule.itemId > 0)
                    {
                        SpawnWithScatter(worldCtrl, rule.itemId, 1, pos);
                        return true;
                    }
                    return false;

                case "MasterModeCommonDrop":
                case "MasterModeDropOnAllPlayers":
                    if (isMaster && rule.itemId > 0)
                    {
                        int denom = Mathf.Max(1, rule.chanceDenominator);
                        if (Random.Range(0, denom) == 0)
                        {
                            SpawnWithScatter(worldCtrl, rule.itemId, 1, pos);
                            return true;
                        }
                    }
                    return false;

                case "NormalvsExpert":
                case "NormalvsExpertNotScalingWithLuck":
                {
                    int denom = Mathf.Max(1, isExpert ? rule.chanceDenominatorExpert : rule.chanceDenominatorNormal);
                    int numerator = isExpert ? Mathf.Max(1, rule.chanceNumeratorExpert) : 1;
                    if (rule.itemId > 0 && Random.Range(0, denom) < numerator)
                    {
                        int stack = RollStack(rule.minStack, rule.maxStack);
                        SpawnWithScatter(worldCtrl, rule.itemId, stack, pos);
                        return true;
                    }
                    return false;
                }

                case "OneFromOptions":
                case "OneFromOptionsNotScalingWithLuck":
                case "OneFromOptionsWithNumerator":
                case "OneFromOptionsNotScalingWithLuckWithX":
                case "NormalvsExpertOneFromOptions":
                case "NormalvsExpertOneFromOptionsNotScalingWithLuck":
                {
                    if (rule.itemOptions == null || rule.itemOptions.Count == 0) return false;
                    int denom = Mathf.Max(1, rule.chanceDenominator);
                    if (Random.Range(0, denom) == 0)
                    {
                        int chosen = rule.itemOptions[Random.Range(0, rule.itemOptions.Count)];
                        if (chosen > 0)
                        {
                            SpawnWithScatter(worldCtrl, chosen, 1, pos);
                            return true;
                        }
                    }
                    return false;
                }

                default:
                {
                    // Common / ScalingWithOnlyBadLuck / NotScalingWithLuck / Food / Gel / StatusImmunityItem / ByCondition
                    if (rule.itemId <= 0) return false;
                    int denom = Mathf.Max(1, rule.chanceDenominator);
                    if (Random.Range(0, denom) == 0)
                    {
                        int stack = RollStack(rule.minStack, rule.maxStack);
                        SpawnWithScatter(worldCtrl, rule.itemId, stack, pos);
                        return true;
                    }
                    return false;
                }
            }
        }

        public static bool MeetsCondition(string condition, bool expert, bool boss, WorldMap world, WorldEventManager events, bool spawnedFromStatue = false)
        {
            switch (condition)
            {
                case "NotExpert": return !expert;
                case "IsExpert": return expert;
                case "LegacyHack_IsABoss": return boss;
                case "LegacyHack_IsBossAndNotExpert": return boss && !expert;
                case "LegacyHack_IsBossAndExpert": return boss && expert;
                case "IsCrimsonAndNotExpert": return !expert && world != null && world.IsCrimson;
                case "IsCorruptionAndNotExpert": return !expert && world != null && !world.IsCrimson;
                case "WindyEnoughForKiteDrops": return events != null && System.Math.Abs(events.WindSpeed) >= 0.4f;
                case "IsBloodMoonAndNotFromStatue": return world != null && !world.DayTime && !spawnedFromStatue &&
                    events != null && events.IsBloodMoon;
                case "IsHardmode": return TownNpcManager.IsHardmode;
                case "BeatAnyMechBoss": return world != null && world.MechanicalBosses.Any;
                default: return false;
            }
        }

        private static void SpawnCoinsFromValue(float baseValue, Vector2 pos, TerrariaWorldController worldCtrl)
        {
            if (baseValue <= 0f) return;
            int totalCopper = Mathf.Max(1, Mathf.RoundToInt(baseValue * Random.Range(0.90f, 1.10f)));

            int plat = totalCopper / 1000000;
            totalCopper %= 1000000;
            int gold = totalCopper / 10000;
            totalCopper %= 10000;
            int silver = totalCopper / 100;
            int copper = totalCopper % 100;

            if (plat > 0) SpawnWithScatter(worldCtrl, ItemID.PlatinumCoin, plat, pos);
            if (gold > 0) SpawnWithScatter(worldCtrl, ItemID.GoldCoin, gold, pos);
            if (silver > 0) SpawnWithScatter(worldCtrl, ItemID.SilverCoin, silver, pos);
            if (copper > 0) SpawnWithScatter(worldCtrl, ItemID.CopperCoin, copper, pos);
        }

        private static int RollStack(int minStack, int maxStack)
        {
            int lo = Mathf.Max(1, minStack);
            int hi = Mathf.Max(lo, maxStack);
            return lo == hi ? lo : Random.Range(lo, hi + 1);
        }

        private static void SpawnWithScatter(TerrariaWorldController worldCtrl, int itemId, int stack, Vector2 pos)
        {
            Vector2 offset = new Vector2(Random.Range(-0.7f, 0.7f), Random.Range(0.1f, 0.7f));
            worldCtrl.SpawnDrop(itemId, stack, pos + offset);
        }
    }
}
