using System;
using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.SaveIO;

namespace TerrariaMod.Player
{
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

        public bool FindAndConsumeAmmo(int ammoType, out ItemDefinition ammoDef)
        {
            return FindAndConsumeAmmo(ammoType, null, out ammoDef);
        }

        public bool FindAndConsumeAmmo(int ammoType, ItemDefinition weaponDef, out ItemDefinition ammoDef)
        {
            ammoDef = null;
            if (ammoType <= 0 || _db == null) return false;
            int weaponKind = ClassifyWeaponAmmoFamily(ammoType, weaponDef);
            // Vanilla checks Ammo slots (54..57) first, then main inventory (0..49)
            for (int pass = 0; pass < 2; pass++)
            {
                int start = pass == 0 ? AmmoSlotStart : 0;
                int end = pass == 0 ? AmmoSlotStart + AmmoSlotCount : MainSlotCount;
                for (int i = start; i < end; i++)
                {
                    if (_slots[i].IsEmpty) continue;
                    if (_db.TryGet(_slots[i].itemId, out var def) && IsCompatibleAmmo(ammoType, weaponKind, def))
                    {
                        ammoDef = def;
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

        private static int ClassifyWeaponAmmoFamily(int ammoType, ItemDefinition weaponDef)
        {
            string name = weaponDef != null ? (weaponDef.internalName ?? string.Empty) : string.Empty;
            if (name.IndexOf("Bow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Repeater", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Tsunami", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Phantasm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (weaponDef != null && weaponDef.shoot == 1))
                return 1; // Arrows
            if (name.IndexOf("Musket", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Pistol", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Handgun", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Shark", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Rifle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Shotgun", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Revolver", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Blaster", StringComparison.OrdinalIgnoreCase) >= 0 ||
                ammoType == 14)
                return 2; // Bullets
            if (ammoType == 5)
                return 1; // Items.json dumps useAmmo=5 for early bows
            return 0;
        }

        private static bool IsCompatibleAmmo(int ammoType, int weaponKind, ItemDefinition ammoDef)
        {
            if (ammoDef == null || ammoDef.ammo <= 0) return false;
            if (ammoDef.ammo == ammoType) return true;
            string n = ammoDef.internalName ?? string.Empty;
            if (weaponKind == 1)
                return n.EndsWith("Arrow", StringComparison.OrdinalIgnoreCase) || ammoDef.id == ItemID.WoodenArrow;
            if (weaponKind == 2)
                return n.EndsWith("Bullet", StringComparison.OrdinalIgnoreCase) || n == "MusketBall" || n == "MeteorShot" || ammoDef.id == 97;
            return false;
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
