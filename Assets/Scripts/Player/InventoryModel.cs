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
        public const int CoinSlotStart = 50;
        public const int CoinSlotCount = 4;
        public const int AmmoSlotStart = 54;
        public const int AmmoSlotCount = 4;
        public const int TotalSlotCount = 58;
        public const int HotbarCount = 10;
        public const int EquipSlotCount = 8; // 0:Head, 1:Body, 2:Legs, 3..7:Accessories

        private readonly InventorySlot[] _slots = new InventorySlot[TotalSlotCount];
        private readonly InventorySlot[] _equips = new InventorySlot[EquipSlotCount];
        private readonly InventorySlot[] _vanity = new InventorySlot[EquipSlotCount];
        private readonly InventorySlot[] _dyes = new InventorySlot[EquipSlotCount];
        private InventorySlot _trashSlot;
        private InventorySlot _mouseItem;
        private readonly ItemDatabase _db;
        private int _selectedIndex;
        private bool _autoSelectActive;
        private int _autoSelectSlotIndex = -1;
        private bool _hotbarLocked;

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

        public bool HotbarLocked
        {
            get => _hotbarLocked;
            set
            {
                if (_hotbarLocked != value)
                {
                    _hotbarLocked = value;
                    Changed?.Invoke();
                }
            }
        }

        public bool IsAutoSelectActive => _autoSelectActive && _autoSelectSlotIndex >= 0 && _autoSelectSlotIndex < MainSlotCount;
        public int EffectiveSelectedIndex => IsAutoSelectActive ? _autoSelectSlotIndex : _selectedIndex;

        public InventorySlot MouseItem => _mouseItem;
        public bool HasMouseItem => !_mouseItem.IsEmpty;

        public void SetMouseItem(InventorySlot slot)
        {
            _mouseItem = slot.IsEmpty ? default : slot;
            Changed?.Invoke();
        }

        public void ClearMouseItem()
        {
            if (!_mouseItem.IsEmpty)
            {
                _mouseItem.Clear();
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// Returns Main.mouseItem back into the player's inventory (e.g. when closing bag via Esc).
        /// Any item that cannot fit is returned in overflow so the caller can drop it into the world.
        /// </summary>
        public bool ReturnMouseItemToInventory(out InventorySlot overflow)
        {
            overflow = default;
            if (_mouseItem.IsEmpty) return true;
            var item = _mouseItem;
            _mouseItem.Clear();
            int rem = AddItem(item.itemId, item.stack, item.prefix);
            if (rem > 0)
            {
                overflow = new InventorySlot { itemId = item.itemId, stack = rem, prefix = item.prefix };
                Changed?.Invoke();
                return false;
            }
            Changed?.Invoke();
            return true;
        }

        public void BeginAutoSelect(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MainSlotCount || _slots[slotIndex].IsEmpty)
                return;
            if (_autoSelectActive && _autoSelectSlotIndex == slotIndex)
                return;
            _autoSelectActive = true;
            _autoSelectSlotIndex = slotIndex;
            Changed?.Invoke();
        }

        public void EndAutoSelect()
        {
            if (!_autoSelectActive) return;
            _autoSelectActive = false;
            _autoSelectSlotIndex = -1;
            Changed?.Invoke();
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

        public InventorySlot GetVanitySlot(int index) =>
            (index >= 0 && index < EquipSlotCount) ? _vanity[index] : default;

        public void SetVanitySlot(int index, InventorySlot slot)
        {
            if (index < 0 || index >= EquipSlotCount) return;
            _vanity[index] = slot;
            Changed?.Invoke();
        }

        public InventorySlot GetDyeSlot(int index) =>
            (index >= 0 && index < EquipSlotCount) ? _dyes[index] : default;

        public void SetDyeSlot(int index, InventorySlot slot)
        {
            if (index < 0 || index >= EquipSlotCount) return;
            _dyes[index] = slot;
            Changed?.Invoke();
        }

        public void ToggleFavorite(int index)
        {
            if (index < 0 || index >= TotalSlotCount || _slots[index].IsEmpty) return;
            _slots[index].favorited = !_slots[index].favorited;
            Changed?.Invoke();
        }

        public bool TryAutoEquipFromMainSlot(int mainIdx, out int targetEquipIdx)
        {
            return TryAutoEquipFromMainSlot(mainIdx, out targetEquipIdx, out _);
        }

        public bool TryAutoEquipFromMainSlot(int mainIdx, out int targetEquipIdx, out int targetColumn)
        {
            targetEquipIdx = -1;
            targetColumn = 0;
            if (mainIdx < 0 || mainIdx >= MainSlotCount || _slots[mainIdx].IsEmpty) return false;
            var def = GetItemDef(_slots[mainIdx].itemId);
            if (def == null) return false;

            if (CanEquipAtColumn(2, 0, def))
            {
                targetColumn = 2;
                for (int i = 0; i < EquipSlotCount; i++)
                    if (_dyes[i].IsEmpty) { targetEquipIdx = i; break; }
                if (targetEquipIdx < 0) targetEquipIdx = 0;
                return TrySwapMainAndEquip(mainIdx, targetEquipIdx, 2);
            }

            if (def.vanity)
            {
                targetColumn = 1;
                if (def.headSlot >= 0) targetEquipIdx = 0;
                else if (def.bodySlot >= 0) targetEquipIdx = 1;
                else if (def.legSlot >= 0) targetEquipIdx = 2;
                else if (def.accessory)
                {
                    for (int i = 3; i < EquipSlotCount; i++)
                        if (_vanity[i].IsEmpty) { targetEquipIdx = i; break; }
                    if (targetEquipIdx < 0) targetEquipIdx = 3;
                }
                if (targetEquipIdx >= 0)
                    return TrySwapMainAndEquip(mainIdx, targetEquipIdx, 1);
                return false;
            }

            if (def.headSlot >= 0) targetEquipIdx = 0;
            else if (def.bodySlot >= 0) targetEquipIdx = 1;
            else if (def.legSlot >= 0) targetEquipIdx = 2;
            else if (def.accessory)
            {
                if (HasEquippedItemInColumn(0, _slots[mainIdx].itemId))
                    return false;
                for (int i = 3; i < EquipSlotCount; i++)
                {
                    if (_equips[i].IsEmpty) { targetEquipIdx = i; break; }
                }
                if (targetEquipIdx < 0) targetEquipIdx = 3;
            }

            if (targetEquipIdx < 0) return false;
            return TrySwapMainAndEquip(mainIdx, targetEquipIdx, 0);
        }

        public bool TryUnequipToMainSlot(int equipIdx, int column = 0)
        {
            var cur = GetEquipGridSlot(column, equipIdx);
            if (cur.IsEmpty) return false;
            for (int i = 0; i < MainSlotCount; i++)
            {
                if (_slots[i].IsEmpty)
                {
                    _slots[i] = cur;
                    SetEquipGridSlot(column, equipIdx, default);
                    Changed?.Invoke();
                    return true;
                }
            }
            return false;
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

        public bool CanEquipAtColumn(int column, int equipIdx, ItemDefinition def)
        {
            if (def == null || equipIdx < 0 || equipIdx >= EquipSlotCount) return false;
            if (column == 0) return CanEquipAt(equipIdx, def);
            if (column == 1)
            {
                switch (equipIdx)
                {
                    case 0: return def.headSlot >= 0;
                    case 1: return def.bodySlot >= 0;
                    case 2: return def.legSlot >= 0;
                    default: return def.accessory || def.vanity;
                }
            }
            if (column == 2)
                return !string.IsNullOrEmpty(def.internalName) &&
                       def.internalName.IndexOf("Dye", StringComparison.OrdinalIgnoreCase) >= 0;
            return false;
        }

        public InventorySlot GetEquipGridSlot(int column, int equipIdx)
        {
            if (equipIdx < 0 || equipIdx >= EquipSlotCount) return default;
            switch (column)
            {
                case 0: return _equips[equipIdx];
                case 1: return _vanity[equipIdx];
                case 2: return _dyes[equipIdx];
                default: return default;
            }
        }

        public void SetEquipGridSlot(int column, int equipIdx, InventorySlot slot)
        {
            if (equipIdx < 0 || equipIdx >= EquipSlotCount) return;
            switch (column)
            {
                case 0: _equips[equipIdx] = slot; break;
                case 1: _vanity[equipIdx] = slot; break;
                case 2: _dyes[equipIdx] = slot; break;
            }
            Changed?.Invoke();
        }

        public bool HasEquippedItemInColumn(int column, int itemId, int excludeEquipIdx = -1)
        {
            if (itemId <= 0) return false;
            InventorySlot[] arr = column == 1 ? _vanity : (column == 2 ? _dyes : _equips);
            for (int i = 0; i < EquipSlotCount; i++)
            {
                if (i == excludeEquipIdx) continue;
                if (!arr[i].IsEmpty && arr[i].itemId == itemId)
                    return true;
            }
            return false;
        }

        public bool TrySwapMainAndEquip(int mainIdx, int equipIdx, int column = 0)
        {
            if (mainIdx < 0 || mainIdx >= TotalSlotCount || equipIdx < 0 || equipIdx >= EquipSlotCount) return false;
            var mainSlot = _slots[mainIdx];
            if (!mainSlot.IsEmpty)
            {
                var def = GetItemDef(mainSlot.itemId);
                if (!CanEquipAtColumn(column, equipIdx, def)) return false;
                if (equipIdx >= 3 && column != 2 && HasEquippedItemInColumn(column, mainSlot.itemId, equipIdx))
                    return false;
            }
            InventorySlot[] targetArr = column == 1 ? _vanity : (column == 2 ? _dyes : _equips);
            _slots[mainIdx] = targetArr[equipIdx];
            targetArr[equipIdx] = mainSlot;
            Changed?.Invoke();
            return true;
        }

        public InventorySlot GetSlot(int index)
        {
            if (index < 0 || index >= TotalSlotCount) return default(InventorySlot);
            return _slots[index];
        }

        public InventorySlot SelectedSlot => GetSlot(EffectiveSelectedIndex);

        public InventorySlot GetActiveUseSlot()
        {
            if (!_mouseItem.IsEmpty) return _mouseItem;
            return SelectedSlot;
        }

        public ItemDefinition GetItemDef(int itemId)
        {
            if (itemId <= 0 || _db == null) return null;
            return _db.TryGet(itemId, out var def) ? def : null;
        }

        public ItemDefinition GetSelectedItemDef()
        {
            return GetItemDef(SelectedSlot.itemId);
        }

        public ItemDefinition GetActiveUseItemDef()
        {
            return GetItemDef(GetActiveUseSlot().itemId);
        }

        public bool ConsumeActiveUseItem(int amount = 1)
        {
            if (amount <= 0) return false;
            if (!_mouseItem.IsEmpty)
            {
                if (_mouseItem.stack < amount) return false;
                _mouseItem.stack -= amount;
                if (_mouseItem.stack <= 0) _mouseItem.Clear();
                Changed?.Invoke();
                return true;
            }
            int idx = EffectiveSelectedIndex;
            if (idx < 0 || idx >= TotalSlotCount || _slots[idx].IsEmpty || _slots[idx].stack < amount)
                return false;
            _slots[idx].stack -= amount;
            if (_slots[idx].stack <= 0) _slots[idx].Clear();
            Changed?.Invoke();
            return true;
        }

        public void SetSlot(int index, InventorySlot slot)
        {
            if (index < 0 || index >= TotalSlotCount) return;
            _slots[index] = slot;
            Changed?.Invoke();
        }

        public bool CanAcceptAny(int itemId)
        {
            if (itemId <= 0) return false;
            int maxStack = 9999;
            ItemDefinition def = null;
            if (_db != null && _db.TryGet(itemId, out def) && def.maxStack > 0)
                maxStack = def.maxStack;

            if (GetCoinValue(itemId) > 0)
            {
                for (int i = CoinSlotStart; i < CoinSlotStart + CoinSlotCount; i++)
                    if (_slots[i].IsEmpty || (_slots[i].itemId == itemId && _slots[i].stack < maxStack)) return true;
            }
            if (IsAmmoItem(def))
            {
                for (int i = AmmoSlotStart; i < AmmoSlotStart + AmmoSlotCount; i++)
                    if (_slots[i].IsEmpty || (_slots[i].itemId == itemId && _slots[i].stack < maxStack)) return true;
            }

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
            ItemDefinition def = null;
            if (_db != null && _db.TryGet(itemId, out def) && def.maxStack > 0)
                maxStack = def.maxStack;

            int remaining = amount;

            // Specialized Coin slots (50..53)
            if (GetCoinValue(itemId) > 0)
            {
                remaining = AddIntoRange(itemId, remaining, prefix, maxStack, CoinSlotStart, CoinSlotStart + CoinSlotCount);
                NormalizeCoinOverflow();
            }
            // Specialized Ammo slots (54..57)
            else if (IsAmmoItem(def))
            {
                remaining = AddIntoRange(itemId, remaining, prefix, maxStack, AmmoSlotStart, AmmoSlotStart + AmmoSlotCount);
            }

            if (remaining > 0)
                remaining = AddIntoRange(itemId, remaining, prefix, maxStack, 0, MainSlotCount);

            if (remaining != amount)
                Changed?.Invoke();

            return remaining;
        }

        private int AddIntoRange(int itemId, int remaining, byte prefix, int maxStack, int start, int end)
        {
            for (int i = start; i < end && remaining > 0; i++)
            {
                if (_slots[i].itemId == itemId && _slots[i].prefix == prefix && _slots[i].stack < maxStack)
                {
                    int add = Math.Min(remaining, maxStack - _slots[i].stack);
                    _slots[i].stack += add;
                    remaining -= add;
                }
            }
            for (int i = start; i < end && remaining > 0; i++)
            {
                if (_slots[i].IsEmpty)
                {
                    int add = Math.Min(remaining, maxStack);
                    _slots[i] = new InventorySlot { itemId = itemId, stack = add, prefix = prefix };
                    remaining -= add;
                }
            }
            return remaining;
        }

        private void NormalizeCoinOverflow()
        {
            // Promote 100 Copper -> 1 Silver -> 1 Gold -> 1 Platinum cleanly without empty gaps in 50..53
            long total = 0;
            for (int i = CoinSlotStart; i < CoinSlotStart + CoinSlotCount; i++)
            {
                if (_slots[i].IsEmpty) continue;
                long v = GetCoinValue(_slots[i].itemId);
                if (v > 0)
                {
                    total += v * _slots[i].stack;
                    _slots[i].Clear();
                }
            }
            if (total <= 0) return;

            int copp = (int)(total % 100); total /= 100;
            int silv = (int)(total % 100); total /= 100;
            int gold = (int)(total % 100); total /= 100;
            long plat = total;

            if (copp > 0) AddIntoRange(ItemID.CopperCoin, copp, 0, 100, CoinSlotStart, CoinSlotStart + CoinSlotCount);
            if (silv > 0) AddIntoRange(ItemID.SilverCoin, silv, 0, 100, CoinSlotStart, CoinSlotStart + CoinSlotCount);
            if (gold > 0) AddIntoRange(ItemID.GoldCoin, gold, 0, 100, CoinSlotStart, CoinSlotStart + CoinSlotCount);
            while (plat > 0)
            {
                int chunk = (int)Math.Min(plat, 9999);
                int left = AddIntoRange(ItemID.PlatinumCoin, chunk, 0, 9999, CoinSlotStart, CoinSlotStart + CoinSlotCount);
                if (left > 0)
                    AddIntoRange(ItemID.PlatinumCoin, left, 0, 9999, 0, MainSlotCount);
                plat -= chunk;
            }
        }

        public bool ConsumeSelected(int amount = 1)
        {
            return ConsumeActiveUseItem(amount);
        }

        public static bool IsAmmoItem(ItemDefinition def)
        {
            return def != null && def.ammo > 0 && GetCoinValue(def.id) == 0 && def.id != ItemID.Acorn;
        }

        public bool CanSlotAccept(int slotIndex, int itemId)
        {
            if (itemId <= 0) return true;
            if (slotIndex >= CoinSlotStart && slotIndex < CoinSlotStart + CoinSlotCount)
                return GetCoinValue(itemId) > 0;
            if (slotIndex >= AmmoSlotStart && slotIndex < AmmoSlotStart + AmmoSlotCount)
                return IsAmmoItem(GetItemDef(itemId));
            return true;
        }

        public bool TrySwapSlots(int a, int b)
        {
            if (a < 0 || a >= TotalSlotCount || b < 0 || b >= TotalSlotCount || a == b)
                return false;
            if (!CanSlotAccept(a, _slots[b].itemId) || !CanSlotAccept(b, _slots[a].itemId))
                return false;
            var tmp = _slots[a];
            _slots[a] = _slots[b];
            _slots[b] = tmp;
            Changed?.Invoke();
            return true;
        }

        public void SwapSlots(int a, int b) => TrySwapSlots(a, b);

        public void ClearAll()
        {
            for (int i = 0; i < TotalSlotCount; i++)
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
            for (int i = 0; i < TotalSlotCount; i++)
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

                int vIdx = 10 + i;
                if (save != null && save.Armor != null && vIdx < save.Armor.Length && save.Armor[vIdx].ItemId > 0 && save.Armor[vIdx].Stack > 0)
                {
                    _vanity[i] = new InventorySlot { itemId = save.Armor[vIdx].ItemId, stack = save.Armor[vIdx].Stack, prefix = save.Armor[vIdx].Prefix };
                }
                else
                {
                    _vanity[i].Clear();
                }

                if (save != null && save.Dye != null && i < save.Dye.Length && save.Dye[i].ItemId > 0 && save.Dye[i].Stack > 0)
                {
                    _dyes[i] = new InventorySlot { itemId = save.Dye[i].ItemId, stack = save.Dye[i].Stack, prefix = save.Dye[i].Prefix };
                }
                else
                {
                    _dyes[i].Clear();
                }
            }

            // Sanitize any misplaced non-coin/non-ammo items in specialized slots 50..57 from legacy saves
            for (int i = CoinSlotStart; i < TotalSlotCount; i++)
            {
                if (_slots[i].IsEmpty || CanSlotAccept(i, _slots[i].itemId)) continue;
                var misplaced = _slots[i];
                _slots[i].Clear();
                AddIntoRange(misplaced.itemId, misplaced.stack, misplaced.prefix, 9999, 0, MainSlotCount);
            }
            Changed?.Invoke();
        }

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
            var parts = new System.Collections.Generic.List<string>(4);
            if (p > 0) parts.Add($"{p}白金");
            if (g > 0) parts.Add($"{g}金");
            if (s > 0) parts.Add($"{s}银");
            if (c > 0) parts.Add($"{c}铜");
            return string.Join(" ", parts);
        }
    }
}
