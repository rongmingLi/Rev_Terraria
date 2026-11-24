using System;
using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.Combat;
using TerrariaMod.ID;
using TerrariaMod.World;

namespace TerrariaMod.Player
{
    public partial class InventoryModel
    {
        private Random _lootRandom;

        public bool TryOpenContainer(int slotIndex, Action<int, int> dropOverflow, Random random = null)
        {
            return TryOpenContainer(slotIndex, null,
                dropOverflow == null ? null : reward => dropOverflow(reward.itemId, reward.stack), random);
        }

        public bool TryOpenContainer(int slotIndex, WorldMap world, Action<InventorySlot> dropOverflow, Random random = null)
        {
            if (slotIndex < 0 || slotIndex >= MainSlotCount || _slots[slotIndex].IsEmpty) return false;
            var container = GetItemDef(_slots[slotIndex].itemId);
            var rules = container?.openRewards;
            if (rules == null || rules.Length == 0) return false;
            float coinBase = 0f;
            if (container.openCoinNpcId > 0)
            {
                var npc = GameDataRegistry.NPCs.GetById(container.openCoinNpcId);
                if (world == null || npc == null || npc.value <= 0) return false;
                float difficulty = GameDifficultyLevel.FromWorldGameMode(world.GameMode);
                coinBase = npc.value * GameDifficultyData.EnemyMoneyDropMultiplier.Sample(difficulty);
            }
            foreach (var rule in rules)
            {
                if (rule?.items == null || rule.items.Length == 0 || rule.maxStack < rule.minStack ||
                    rule.bonusStackRolls < 0 || rule.bonusStackMax < 0 ||
                    rule.minStack <= 0 || rule.minRolls <= 0 || rule.maxRolls < rule.minRolls ||
                    rule.chanceNumerator < 1 || rule.chanceDenominator < rule.chanceNumerator ||
                    (rule.extraStackChance > 0 && rule.extraStackMax < 1)) return false;
                if (rule.crimsonItemId != 0 && (world == null || GetItemDef(rule.crimsonItemId) == null)) return false;
                if (rule.weights != null && (rule.weights.Length != rule.items.Length ||
                    Array.Exists(rule.weights, weight => weight <= 0))) return false;
                foreach (int id in rule.items)
                    if (GetItemDef(id) == null) return false;
            }

            random ??= _lootRandom ??= new Random();
            var draft = new InventoryModel(_db);
            Array.Copy(_slots, draft._slots, _slots.Length);
            if (--draft._slots[slotIndex].stack <= 0) draft._slots[slotIndex].Clear();
            var overflow = new List<InventorySlot>();
            foreach (var rule in rules)
            {
                if (rule.chanceDenominator > 1 && random.Next(rule.chanceDenominator) >= rule.chanceNumerator) continue;
                int rolls = rule.minRolls == rule.maxRolls ? rule.minRolls : random.Next(rule.minRolls, rule.maxRolls + 1);
                if (rule.extraRollChance > 0 && random.Next(rule.extraRollChance) == 0) rolls++;
                for (int i = 0; i < rolls; i++)
                {
                    int id = rule.crimsonItemId > 0 && world.IsCrimson ? rule.crimsonItemId : ChooseReward(rule, random);
                    int stack = rule.minStack == rule.maxStack ? rule.minStack : random.Next(rule.minStack, rule.maxStack + 1);
                    if (rule.extraStackChance > 0 && random.Next(rule.extraStackChance) == 0)
                        stack += random.Next(1, rule.extraStackMax + 1);
                    for (int j = 0; j < rule.bonusStackRolls; j++) stack += random.Next(rule.bonusStackMax + 1);
                    byte prefix = PrefixUtility.RollRandomPrefix(GetItemDef(id));
                    AddReward(id, stack, prefix);
                }
            }
            if (coinBase > 0)
            {
                float coins = RollBagCoins(coinBase, random);
                for (int id = ItemID.PlatinumCoin; id >= ItemID.CopperCoin; id--)
                {
                    int unit = (int)GetCoinValue(id);
                    if (unit > 1 && coins <= unit) continue;
                    int stack = (int)(coins / unit);
                    if (stack > 0) AddReward(id, stack, 0);
                    coins -= stack * unit;
                }
            }
            if (overflow.Count > 0 && dropOverflow == null) return false;
            Array.Copy(draft._slots, _slots, _slots.Length);
            foreach (var rest in overflow) dropOverflow(rest);
            Changed?.Invoke();
            return true;

            void AddReward(int id, int stack, byte prefix)
            {
                int left = draft.AddItem(id, stack, prefix);
                if (left > 0) overflow.Add(new InventorySlot { itemId = id, stack = left, prefix = prefix });
            }
        }

        private static float RollBagCoins(float baseValue, Random random)
        {
            float value = baseValue * (1f + random.Next(-20, 21) * 0.01f);
            for (int chance = 5; chance <= 20; chance += 5)
            {
                if (random.Next(chance) == 0)
                    value *= 1f + random.Next(chance, 2 * chance + 1) * 0.01f;
            }
            return value;
        }

        private static int ChooseReward(OpenItemReward rule, Random random)
        {
            if (rule.items.Length == 1) return rule.items[0];
            if (rule.weights == null) return rule.items[random.Next(rule.items.Length)];
            int total = 0;
            foreach (int weight in rule.weights) total += weight;
            int pick = random.Next(total);
            for (int i = 0; i < rule.weights.Length; i++)
            {
                pick -= rule.weights[i];
                if (pick < 0) return rule.items[i];
            }
            throw new InvalidOperationException("Invalid item reward weights.");
        }
    }
}
