using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.SaveIO;

namespace TerrariaMod.Player
{
    public enum ShopPurchaseResult { Purchased, OfferChanged, InsufficientCoins, InventoryFull }

    public partial class InventoryModel
    {
        public void ExportToSave(PlayerSaveData save)
        {
            if (save == null) return;
            if (save.Inventory == null || save.Inventory.Length < PlayerSaveData.InventorySlotCount)
                save.Inventory = new SavedItemSlot[PlayerSaveData.InventorySlotCount];

            for (int i = 0; i < TotalSlotCount; i++)
            {
                save.Inventory[i] = new SavedItemSlot
                {
                    ItemId = _slots[i].itemId,
                    Stack = _slots[i].stack,
                    Prefix = _slots[i].prefix,
                    Favorited = _slots[i].favorited
                };
            }
            if (save.Armor == null || save.Armor.Length < PlayerSaveData.EquipSlotCount)
                save.Armor = new SavedItemSlot[PlayerSaveData.EquipSlotCount];
            if (save.Dye == null || save.Dye.Length < PlayerSaveData.DyeSlotCount)
                save.Dye = new SavedItemSlot[PlayerSaveData.DyeSlotCount];
            for (int i = 0; i < EquipSlotCount; i++)
            {
                save.Armor[i] = new SavedItemSlot
                {
                    ItemId = _equips[i].itemId,
                    Stack = _equips[i].stack,
                    Prefix = _equips[i].prefix,
                    Favorited = _equips[i].favorited
                };
                save.Armor[10 + i] = new SavedItemSlot
                {
                    ItemId = _vanity[i].itemId,
                    Stack = _vanity[i].stack,
                    Prefix = _vanity[i].prefix
                };
                save.Dye[i] = new SavedItemSlot
                {
                    ItemId = _dyes[i].itemId,
                    Stack = _dyes[i].stack,
                    Prefix = _dyes[i].prefix
                };
            }
        }

        internal bool TryCraft(RecipeDatabase recipes, RecipeDefinition recipe)
        {
            if (recipe.stack <= 0 || GetItemDef(recipe.result) == null) return false;
            // A craft can free a slot, split the result, or roll a different prefix.
            // Evaluate all changes together before notifying inventory observers.
            var draft = new InventoryModel(_db);
            Array.Copy(_slots, draft._slots, _slots.Length);
            foreach (var ingredient in recipe.ingredients)
            {
                var group = recipes.GetGroupIdsForIngredient(recipe, ingredient.id);
                bool consumed = group == null
                    ? draft.ConsumeItem(ingredient.id, ingredient.stack)
                    : draft.ConsumeAny(group, ingredient.stack);
                if (!consumed) return false;
            }
            byte prefix = PrefixUtility.RollRandomPrefix(GetItemDef(recipe.result));
            if (draft.AddItem(recipe.result, recipe.stack, prefix) != 0) return false;
            Array.Copy(draft._slots, _slots, _slots.Length);
            Changed?.Invoke();
            return true;
        }

        public void PopulateCounts(Dictionary<int, int> counts)
        {
            counts.Clear();
            for (int i = 0; i < MainSlotCount; i++)
            {
                if (_slots[i].IsEmpty) continue;
                int id = _slots[i].itemId;
                counts[id] = counts.TryGetValue(id, out int cur) ? cur + _slots[i].stack : _slots[i].stack;
            }
        }

        public int CountItem(int itemId)
        {
            if (itemId <= 0) return 0;
            int total = 0;
            for (int i = 0; i < TotalSlotCount; i++)
            {
                if (!_slots[i].IsEmpty && _slots[i].itemId == itemId)
                    total += _slots[i].stack;
            }
            return total;
        }

        public bool HasItemInInventory(int itemId) => CountItem(itemId) > 0;

        public bool ConsumeItem(int itemId, int amount)
        {
            if (amount <= 0) return true;
            int remaining = amount;
            for (int i = 0; i < MainSlotCount && remaining > 0; i++)
            {
                if (_slots[i].IsEmpty || _slots[i].itemId != itemId) continue;
                int take = Math.Min(remaining, _slots[i].stack);
                _slots[i].stack -= take;
                remaining -= take;
                if (_slots[i].stack <= 0)
                    _slots[i].Clear();
            }
            if (remaining != amount)
                Changed?.Invoke();
            return remaining == 0;
        }

        public bool ConsumeAny(int[] validIds, int amount)
        {
            if (amount <= 0) return true;
            if (validIds == null || validIds.Length == 0) return false;
            int remaining = amount;
            for (int i = 0; i < MainSlotCount && remaining > 0; i++)
            {
                if (_slots[i].IsEmpty) continue;
                bool match = false;
                for (int k = 0; k < validIds.Length; k++)
                {
                    if (_slots[i].itemId == validIds[k]) { match = true; break; }
                }
                if (!match) continue;
                int take = Math.Min(remaining, _slots[i].stack);
                _slots[i].stack -= take;
                remaining -= take;
                if (_slots[i].stack <= 0)
                    _slots[i].Clear();
            }
            if (remaining != amount)
                Changed?.Invoke();
            return remaining == 0;
        }

        public bool FindAndConsumeAmmo(int ammoType, ItemDefinition weaponDef, out ItemDefinition ammoDef)
        {
            return FindAndConsumeAmmo(ammoType, out ammoDef, conserveAmmo: false);
        }

        public bool FindAndConsumeAmmo(int ammoType, out ItemDefinition ammoDef, bool conserveAmmo = false)
        {
            ammoDef = null;
            if (ammoType <= 0 || _db == null) return false;
            // 1:1 Vanilla Player.PickAmmo (@ 0x14065e8..0x14066d8):
            // CoinGun (ammoType == 71) checks Coin slots (50..53) first, then Ammo slots (54..57), then Main (0..49).
            // All other weapons check Ammo slots (54..57) first, then Main inventory (0..49).
            int passes = ammoType == ItemID.CopperCoin ? 3 : 2;
            for (int pass = 0; pass < passes; pass++)
            {
                int start, end;
                if (ammoType == ItemID.CopperCoin)
                {
                    if (pass == 0) { start = CoinSlotStart; end = CoinSlotStart + CoinSlotCount; }
                    else if (pass == 1) { start = AmmoSlotStart; end = TotalSlotCount; }
                    else { start = 0; end = MainSlotCount; }
                }
                else
                {
                    start = pass == 0 ? AmmoSlotStart : 0;
                    end = pass == 0 ? TotalSlotCount : MainSlotCount;
                }
                for (int i = start; i < end; i++)
                {
                    if (_slots[i].IsEmpty) continue;
                    if (_db.TryGet(_slots[i].itemId, out var def) && def.ammo == ammoType)
                    {
                        ammoDef = def;
                        if (!def.consumable || conserveAmmo) return true;
                        _slots[i].stack -= 1;
                        if (_slots[i].stack <= 0)
                            _slots[i].Clear();
                        Changed?.Invoke();
                        return true;
                    }
                }
            }
            return false;
        }

        public int CountCompatibleAmmo(ItemDefinition weaponDef, out bool hasEndlessAmmo)
        {
            hasEndlessAmmo = false;
            if (weaponDef == null || weaponDef.useAmmo <= 0 || _db == null) return 0;
            int ammoType = weaponDef.useAmmo;
            int total = 0;
            for (int i = 0; i < TotalSlotCount; i++)
            {
                if (_slots[i].IsEmpty) continue;
                if (_db.TryGet(_slots[i].itemId, out var def) && def.ammo == ammoType)
                {
                    if (!def.consumable)
                        hasEndlessAmmo = true;
                    else
                        total += _slots[i].stack;
                }
            }
            return total;
        }

        public static long GetCoinValue(int itemId)
        {
            switch (itemId)
            {
                case ItemID.CopperCoin: return 1;
                case ItemID.SilverCoin: return 100;
                case ItemID.GoldCoin: return 10000;
                case ItemID.PlatinumCoin: return 1000000;
                default: return 0;
            }
        }

        public long GetTotalCopper()
        {
            long total = 0;
            for (int i = 0; i < TotalSlotCount; i++)
            {
                if (_slots[i].IsEmpty) continue;
                long val = GetCoinValue(_slots[i].itemId);
                if (val > 0)
                    total += val * _slots[i].stack;
            }
            return total;
        }

        /// <summary>
        /// Adds an arbitrary copper amount split cleanly across Platinum/Gold/Silver/Copper coins
        /// without truncating large shop sales or quest rewards.
        /// </summary>
        public void AddCoins(long totalCopper)
        {
            if (totalCopper <= 0) return;

            long plat = totalCopper / 1000000; totalCopper %= 1000000;
            int gold = (int)(totalCopper / 10000); totalCopper %= 10000;
            int silv = (int)(totalCopper / 100); totalCopper %= 100;
            int copp = (int)totalCopper;

            while (plat > 0)
            {
                int chunk = (int)Math.Min(plat, 9999);
                AddItem(ItemID.PlatinumCoin, chunk);
                plat -= chunk;
            }
            if (gold > 0) AddItem(ItemID.GoldCoin, gold);
            if (silv > 0) AddItem(ItemID.SilverCoin, silv);
            if (copp > 0) AddItem(ItemID.CopperCoin, copp);
            Changed?.Invoke();
        }

        public ShopPurchaseResult BuyShopItem(ShopEntry offer, List<ShopEntry> currentStock)
        {
            if (offer.PriceCopper <= 0 || currentStock == null ||
                !currentStock.Exists(item => item.ItemId == offer.ItemId && item.PriceCopper == offer.PriceCopper))
                return ShopPurchaseResult.OfferChanged;
            long balance = GetTotalCopper();
            if (balance < offer.PriceCopper) return ShopPurchaseResult.InsufficientCoins;

            // Payment can free a slot. Commit only when both the change and the item fit.
            var draft = new InventoryModel(_db);
            Array.Copy(_slots, draft._slots, _slots.Length);
            draft.TrySpendCopper(offer.PriceCopper);
            byte prefix = PrefixUtility.RollRandomPrefix(GetItemDef(offer.ItemId));
            if (draft.GetTotalCopper() != balance - offer.PriceCopper || draft.AddItem(offer.ItemId, 1, prefix) != 0)
                return ShopPurchaseResult.InventoryFull;
            Array.Copy(draft._slots, _slots, _slots.Length);
            Changed?.Invoke();
            return ShopPurchaseResult.Purchased;
        }

        public bool TrySpendCopper(long cost)
        {
            if (cost <= 0) return true;
            long total = GetTotalCopper();
            if (total < cost) return false;

            for (int i = 0; i < TotalSlotCount; i++)
            {
                if (!_slots[i].IsEmpty && GetCoinValue(_slots[i].itemId) > 0)
                    _slots[i].Clear();
            }

            long change = total - cost;
            int plat = (int)(change / 1000000); change %= 1000000;
            int gold = (int)(change / 10000); change %= 10000;
            int silv = (int)(change / 100); change %= 100;
            int copp = (int)change;

            if (plat > 0) AddItem(ItemID.PlatinumCoin, plat);
            if (gold > 0) AddItem(ItemID.GoldCoin, gold);
            if (silv > 0) AddItem(ItemID.SilverCoin, silv);
            if (copp > 0) AddItem(ItemID.CopperCoin, copp);
            Changed?.Invoke();
            return true;
        }

        public static string FormatCoins(long copper)
        {
            if (copper <= 0) return "0铜";
            long p = copper / 1000000; copper %= 1000000;
            long g = copper / 10000; copper %= 10000;
            long s = copper / 100; copper %= 100;
            long c = copper;
            var parts = new List<string>(4);
            if (p > 0) parts.Add($"{p}白金");
            if (g > 0) parts.Add($"{g}金");
            if (s > 0) parts.Add($"{s}银");
            if (c > 0) parts.Add($"{c}铜");
            return string.Join(" ", parts);
        }
    }
}
