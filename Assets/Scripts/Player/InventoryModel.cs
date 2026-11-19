using System;
using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.SaveIO;

namespace TerrariaMod.Player
{
    [Serializable]
    public struct InventorySlot
    {
        public int itemId;
        public int stack;
        public byte prefix;
        public bool favorited;

        public bool IsEmpty => itemId <= 0 || stack <= 0;

        public void Clear()
        {
            itemId = 0;
            stack = 0;
            prefix = 0;
            favorited = false;
        }
    }

    /// <summary>
    /// 50-slot main inventory (slots 0..9 = Hotbar), synced with Items.json maxStack
    /// and PlayerSaveData (.plr AES-128-CBC).
    /// </summary>
    public class InventoryModel
    {
        public const int MainSlotCount = 50;
        public const int HotbarCount = 10;
        public const int EquipSlotCount = 8; // 0:Head, 1:Body, 2:Legs, 3..7:Accessories

        private readonly InventorySlot[] _slots = new InventorySlot[MainSlotCount];
        private readonly InventorySlot[] _equips = new InventorySlot[EquipSlotCount];
        private InventorySlot _trashSlot;
        private readonly ItemDatabase _db;
        private int _selectedIndex;

        public int SelectedIndex
        {
            get => _selectedIndex;
            set
            {
                int clamped = ((value % HotbarCount) + HotbarCount) % HotbarCount;
                if (_selectedIndex != clamped)
                {
                    _selectedIndex = clamped;
                    Changed?.Invoke();
                }
            }
        }

        public event Action Changed;

        public InventoryModel(ItemDatabase db)
        {
            _db = db;
        }

        public InventorySlot GetEquipSlot(int index)
        {
            if (index < 0 || index >= EquipSlotCount) return default(InventorySlot);
            return _equips[index];
        }

        public void SetEquipSlot(int index, InventorySlot slot)
        {
            if (index < 0 || index >= EquipSlotCount) return;
            _equips[index] = slot;
            Changed?.Invoke();
        }

        public InventorySlot TrashSlot => _trashSlot;

        public void SetTrashSlot(InventorySlot slot)
        {
            _trashSlot = slot;
            Changed?.Invoke();
        }

        public void ToggleFavorite(int index)
        {
            if (index < 0 || index >= MainSlotCount || _slots[index].IsEmpty) return;
            _slots[index].favorited = !_slots[index].favorited;
            Changed?.Invoke();
        }

        public bool TryAutoEquipFromMainSlot(int mainIdx, out int targetEquipIdx)
        {
            targetEquipIdx = -1;
            if (mainIdx < 0 || mainIdx >= MainSlotCount || _slots[mainIdx].IsEmpty) return false;
            var def = GetItemDef(_slots[mainIdx].itemId);
            if (def == null) return false;

            if (def.headSlot >= 0 && !def.vanity) targetEquipIdx = 0;
            else if (def.bodySlot >= 0 && !def.vanity) targetEquipIdx = 1;
            else if (def.legSlot >= 0 && !def.vanity) targetEquipIdx = 2;
            else if (def.accessory)
            {
                for (int i = 3; i < EquipSlotCount; i++)
                {
                    if (_equips[i].IsEmpty) { targetEquipIdx = i; break; }
                }
                if (targetEquipIdx < 0) targetEquipIdx = 3;
            }

            if (targetEquipIdx < 0) return false;
            return TrySwapMainAndEquip(mainIdx, targetEquipIdx);
        }

        public void SortMainInventory()
        {
            // Merge non-favorited stacks in bag slots 10..49 first
            for (int i = HotbarCount; i < MainSlotCount; i++)
            {
                if (_slots[i].IsEmpty || _slots[i].favorited) continue;
                var def = GetItemDef(_slots[i].itemId);
                int maxS = def != null && def.maxStack > 0 ? def.maxStack : 9999;
                for (int j = i + 1; j < MainSlotCount && _slots[i].stack < maxS; j++)
                {
                    if (_slots[j].IsEmpty || _slots[j].favorited) continue;
                    if (_slots[j].itemId == _slots[i].itemId && _slots[j].prefix == _slots[i].prefix)
                    {
                        int move = Math.Min(maxS - _slots[i].stack, _slots[j].stack);
                        _slots[i].stack += move;
                        _slots[j].stack -= move;
                        if (_slots[j].stack <= 0) _slots[j].Clear();
                    }
                }
            }

            var freeIndices = new System.Collections.Generic.List<int>(40);
            var items = new System.Collections.Generic.List<InventorySlot>(40);
            for (int i = HotbarCount; i < MainSlotCount; i++)
            {
                if (_slots[i].favorited) continue;
                freeIndices.Add(i);
                if (!_slots[i].IsEmpty)
                    items.Add(_slots[i]);
            }

            items.Sort((a, b) =>
            {
                int catA = GetSortCategory(GetItemDef(a.itemId));
                int catB = GetSortCategory(GetItemDef(b.itemId));
                if (catA != catB) return catA.CompareTo(catB);
                if (a.itemId != b.itemId) return a.itemId.CompareTo(b.itemId);
                return b.stack.CompareTo(a.stack);
            });

            for (int k = 0; k < freeIndices.Count; k++)
            {
                int slotIdx = freeIndices[k];
                if (k < items.Count) _slots[slotIdx] = items[k];
                else _slots[slotIdx].Clear();
            }
            Changed?.Invoke();
        }

        private static int GetSortCategory(ItemDefinition d)
        {
            if (d == null) return 99;
            if (d.pick > 0 || d.axe > 0 || d.hammer > 0) return 1;
            if (d.damage > 0 && d.ammo <= 0) return 2;
            if (d.headSlot >= 0 || d.bodySlot >= 0 || d.legSlot >= 0 || d.accessory) return 3;
            if (d.healLife > 0 || d.healMana > 0 || d.potion) return 4;
            if (d.ammo > 0) return 5;
            if (d.createTile >= 0 || d.createWall > 0) return 6;
            return 7;
        }

        public bool CanEquipAt(int equipIdx, ItemDefinition def)
        {
            if (def == null) return false;
            switch (equipIdx)
            {
                case 0: return def.headSlot >= 0 && !def.vanity;
                case 1: return def.bodySlot >= 0 && !def.vanity;
                case 2: return def.legSlot >= 0 && !def.vanity;
                default: return equipIdx >= 3 && equipIdx < EquipSlotCount && def.accessory;
            }
        }

        public bool TrySwapMainAndEquip(int mainIdx, int equipIdx)
        {
            if (mainIdx < 0 || mainIdx >= MainSlotCount || equipIdx < 0 || equipIdx >= EquipSlotCount) return false;
            var mainSlot = _slots[mainIdx];
            if (!mainSlot.IsEmpty)
            {
                var def = GetItemDef(mainSlot.itemId);
                if (!CanEquipAt(equipIdx, def)) return false;
            }
            _slots[mainIdx] = _equips[equipIdx];
            _equips[equipIdx] = mainSlot;
            Changed?.Invoke();
            return true;
        }

        public InventorySlot GetSlot(int index)
        {
            if (index < 0 || index >= MainSlotCount) return default(InventorySlot);
            return _slots[index];
        }

        public InventorySlot SelectedSlot => GetSlot(_selectedIndex);

        public ItemDefinition GetItemDef(int itemId)
        {
            if (itemId <= 0 || _db == null) return null;
            return _db.TryGet(itemId, out var def) ? def : null;
        }

        public ItemDefinition GetSelectedItemDef()
        {
            return GetItemDef(SelectedSlot.itemId);
        }

        public void SetSlot(int index, InventorySlot slot)
        {
            if (index < 0 || index >= MainSlotCount) return;
            _slots[index] = slot;
            Changed?.Invoke();
        }

        public bool CanAcceptAny(int itemId)
        {
            if (itemId <= 0) return false;
            int maxStack = 9999;
            if (_db != null && _db.TryGet(itemId, out var def) && def.maxStack > 0)
                maxStack = def.maxStack;

            for (int i = 0; i < MainSlotCount; i++)
            {
                if (_slots[i].IsEmpty) return true;
                if (_slots[i].itemId == itemId && _slots[i].stack < maxStack) return true;
            }
            return false;
        }

        public int AddItem(int itemId, int amount, byte prefix = 0)
        {
            if (itemId <= 0 || amount <= 0) return amount;

            int maxStack = 9999;
            if (_db != null && _db.TryGet(itemId, out var def) && def.maxStack > 0)
                maxStack = def.maxStack;

            int remaining = amount;

            // Pass 1: merge with existing stacks
            for (int i = 0; i < MainSlotCount && remaining > 0; i++)
            {
                if (_slots[i].itemId == itemId && _slots[i].prefix == prefix && _slots[i].stack < maxStack)
                {
                    int add = Math.Min(remaining, maxStack - _slots[i].stack);
                    _slots[i].stack += add;
                    remaining -= add;
                }
            }

            // Pass 2: occupy empty slots
            for (int i = 0; i < MainSlotCount && remaining > 0; i++)
            {
                if (_slots[i].IsEmpty)
                {
                    int add = Math.Min(remaining, maxStack);
                    _slots[i] = new InventorySlot { itemId = itemId, stack = add, prefix = prefix };
                    remaining -= add;
                }
            }

            if (remaining != amount)
                Changed?.Invoke();

            return remaining;
        }

        public bool ConsumeSelected(int amount = 1)
        {
            if (_slots[_selectedIndex].IsEmpty || _slots[_selectedIndex].stack < amount)
                return false;

            _slots[_selectedIndex].stack -= amount;
            if (_slots[_selectedIndex].stack <= 0)
                _slots[_selectedIndex].Clear();
            Changed?.Invoke();
            return true;
        }

        public void SwapSlots(int a, int b)
        {
            if (a < 0 || a >= MainSlotCount || b < 0 || b >= MainSlotCount || a == b)
                return;
            var tmp = _slots[a];
            _slots[a] = _slots[b];
            _slots[b] = tmp;
            Changed?.Invoke();
        }

        public void ClearAll()
        {
            for (int i = 0; i < MainSlotCount; i++)
                _slots[i].Clear();
            Changed?.Invoke();
        }

        public void GrantStarterKit()
        {
            AddItem(ItemID.IronPickaxe, 1);
            AddItem(ItemID.IronAxe, 1);
            AddItem(ItemID.IronHammer, 1);
            AddItem(ItemID.IronBroadsword, 1);
            AddItem(ItemID.Torch, 99);
            AddItem(ItemID.Wood, 200);
            AddItem(ItemID.DirtBlock, 200);
            AddItem(ItemID.StoneBlock, 150);
            AddItem(ItemID.WoodPlatform, 50);
            AddItem(ItemID.WoodWall, 100);
        }

        public bool HasAnyItems()
        {
            for (int i = 0; i < MainSlotCount; i++)
                if (!_slots[i].IsEmpty) return true;
            return false;
        }

        public void ImportFromSave(PlayerSaveData save)
        {
            for (int i = 0; i < MainSlotCount; i++)
            {
                if (save != null && save.Inventory != null && i < save.Inventory.Length && save.Inventory[i].ItemId > 0 && save.Inventory[i].Stack > 0)
                {
                    _slots[i] = new InventorySlot
                    {
                        itemId = save.Inventory[i].ItemId,
                        stack = save.Inventory[i].Stack,
                        prefix = save.Inventory[i].Prefix,
                        favorited = save.Inventory[i].Favorited
                    };
                }
                else
                {
                    _slots[i].Clear();
                }
            }
            for (int i = 0; i < EquipSlotCount; i++)
            {
                if (save != null && save.Armor != null && i < save.Armor.Length && save.Armor[i].ItemId > 0 && save.Armor[i].Stack > 0)
                {
                    _equips[i] = new InventorySlot
                    {
                        itemId = save.Armor[i].ItemId,
                        stack = save.Armor[i].Stack,
                        prefix = save.Armor[i].Prefix,
                        favorited = save.Armor[i].Favorited
                    };
                }
                else
                {
                    _equips[i].Clear();
                }
            }
            Changed?.Invoke();
        }

        public void ExportToSave(PlayerSaveData save)
        {
            if (save == null) return;
            if (save.Inventory == null || save.Inventory.Length < PlayerSaveData.InventorySlotCount)
                save.Inventory = new SavedItemSlot[PlayerSaveData.InventorySlotCount];

            for (int i = 0; i < MainSlotCount; i++)
            {
                save.Inventory[i] = new SavedItemSlot
                {
                    ItemId = _slots[i].itemId,
                    Stack = _slots[i].stack,
                    Prefix = _slots[i].prefix,
                    Favorited = _slots[i].favorited
                };
            }
            if (save.Armor == null || save.Armor.Length < EquipSlotCount)
                save.Armor = new SavedItemSlot[EquipSlotCount];
            for (int i = 0; i < EquipSlotCount; i++)
            {
                save.Armor[i] = new SavedItemSlot
                {
                    ItemId = _equips[i].itemId,
                    Stack = _equips[i].stack,
                    Prefix = _equips[i].prefix,
                    Favorited = _equips[i].favorited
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
            ammoDef = null;
            if (ammoType <= 0 || _db == null) return false;
            for (int i = 0; i < MainSlotCount; i++)
            {
                if (_slots[i].IsEmpty) continue;
                if (_db.TryGet(_slots[i].itemId, out var def) && def.ammo == ammoType)
                {
                    ammoDef = def;
                    _slots[i].stack -= 1;
                    if (_slots[i].stack <= 0)
                        _slots[i].Clear();
                    Changed?.Invoke();
                    return true;
                }
            }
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
            for (int i = 0; i < MainSlotCount; i++)
            {
                if (_slots[i].IsEmpty) continue;
                long val = GetCoinValue(_slots[i].itemId);
                if (val > 0)
                    total += val * _slots[i].stack;
            }
            return total;
        }

        public bool TrySpendCopper(long cost)
        {
            if (cost <= 0) return true;
            long total = GetTotalCopper();
            if (total < cost) return false;

            for (int i = 0; i < MainSlotCount; i++)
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
            var parts = new System.Collections.Generic.List<string>(4);
            if (p > 0) parts.Add($"{p}白金");
            if (g > 0) parts.Add($"{g}金");
            if (s > 0) parts.Add($"{s}银");
            if (c > 0) parts.Add($"{c}铜");
            return string.Join(" ", parts);
        }
    }
}
