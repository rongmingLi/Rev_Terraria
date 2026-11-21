using System;
using TerrariaMod.Data;
using TerrariaMod.Player;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla 40-slot container state bound to a 2x2 chest tile's top-left (X, Y).
    /// </summary>
    public class WorldChest
    {
        public const int MaxSlots = 40;

        public int X;
        public int Y;
        public string Name = string.Empty;
        public readonly InventorySlot[] Items = new InventorySlot[MaxSlots];

        public bool IsEmpty()
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                if (!Items[i].IsEmpty)
                    return false;
            }
            return true;
        }

        public int AddItem(int itemId, int amount, byte prefix, ItemDatabase db)
        {
            if (itemId <= 0 || amount <= 0) return amount;
            int maxStack = 9999;
            if (db != null && db.TryGet(itemId, out var def) && def.maxStack > 0)
                maxStack = def.maxStack;

            int remaining = amount;
            for (int i = 0; i < MaxSlots && remaining > 0; i++)
            {
                if (Items[i].itemId == itemId && Items[i].prefix == prefix && Items[i].stack < maxStack)
                {
                    int add = Math.Min(remaining, maxStack - Items[i].stack);
                    Items[i].stack += add;
                    remaining -= add;
                }
            }
            for (int i = 0; i < MaxSlots && remaining > 0; i++)
            {
                if (Items[i].IsEmpty)
                {
                    int add = Math.Min(remaining, maxStack);
                    Items[i] = new InventorySlot { itemId = itemId, stack = add, prefix = prefix };
                    remaining -= add;
                }
            }
            return remaining;
        }

        public int QuickStackFrom(InventoryModel inv, ItemDatabase db)
        {
            if (inv == null) return 0;
            int moved = 0;
            // Only quick-stack from main bag slots (10..49), preserving hotbar (0..9)
            for (int s = InventoryModel.HotbarCount; s < InventoryModel.MainSlotCount; s++)
            {
                var slot = inv.GetSlot(s);
                if (slot.IsEmpty || slot.favorited) continue;
                if (!ContainsItem(slot.itemId)) continue;

                int leftover = AddItem(slot.itemId, slot.stack, slot.prefix, db);
                int taken = slot.stack - leftover;
                if (taken > 0)
                {
                    inv.SetSlot(s, leftover > 0
                        ? new InventorySlot { itemId = slot.itemId, stack = leftover, prefix = slot.prefix }
                        : default);
                    moved += taken;
                }
            }
            return moved;
        }

        public int TakeAllTo(InventoryModel inv)
        {
            if (inv == null) return 0;
            int moved = 0;
            for (int i = 0; i < MaxSlots; i++)
            {
                if (Items[i].IsEmpty) continue;
                int leftover = inv.AddItem(Items[i].itemId, Items[i].stack, Items[i].prefix);
                int taken = Items[i].stack - leftover;
                if (taken > 0)
                {
                    moved += taken;
                    if (leftover <= 0) Items[i].Clear();
                    else Items[i].stack = leftover;
                }
            }
            return moved;
        }

        public int DepositAllFrom(InventoryModel inv, ItemDatabase db)
        {
            if (inv == null) return 0;
            int moved = 0;
            for (int s = InventoryModel.HotbarCount; s < InventoryModel.MainSlotCount; s++)
            {
                var slot = inv.GetSlot(s);
                if (slot.IsEmpty || slot.favorited) continue;

                int leftover = AddItem(slot.itemId, slot.stack, slot.prefix, db);
                int taken = slot.stack - leftover;
                if (taken > 0)
                {
                    inv.SetSlot(s, leftover > 0
                        ? new InventorySlot { itemId = slot.itemId, stack = leftover, prefix = slot.prefix }
                        : default);
                    moved += taken;
                }
            }
            return moved;
        }

        public int RestockTo(InventoryModel inv, ItemDatabase db)
        {
            if (inv == null) return 0;
            int moved = 0;
            for (int s = 0; s < InventoryModel.TotalSlotCount; s++)
            {
                var slot = inv.GetSlot(s);
                if (slot.IsEmpty) continue;
                int maxStack = 9999;
                if (db != null && db.TryGet(slot.itemId, out var def) && def.maxStack > 0)
                    maxStack = def.maxStack;
                if (slot.stack >= maxStack) continue;

                for (int c = 0; c < MaxSlots && slot.stack < maxStack; c++)
                {
                    if (Items[c].IsEmpty || Items[c].itemId != slot.itemId || Items[c].prefix != slot.prefix)
                        continue;
                    int take = Math.Min(maxStack - slot.stack, Items[c].stack);
                    if (take <= 0) continue;
                    slot.stack += take;
                    Items[c].stack -= take;
                    if (Items[c].stack <= 0) Items[c].Clear();
                    inv.SetSlot(s, slot);
                    moved += take;
                }
            }
            return moved;
        }

        public void Sort(ItemDatabase db)
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                if (Items[i].IsEmpty) continue;
                int maxS = 9999;
                if (db != null && db.TryGet(Items[i].itemId, out var def) && def.maxStack > 0) maxS = def.maxStack;
                for (int j = i + 1; j < MaxSlots && Items[i].stack < maxS; j++)
                {
                    if (Items[j].IsEmpty || Items[j].itemId != Items[i].itemId || Items[j].prefix != Items[i].prefix) continue;
                    int move = Math.Min(maxS - Items[i].stack, Items[j].stack);
                    Items[i].stack += move;
                    Items[j].stack -= move;
                    if (Items[j].stack <= 0) Items[j].Clear();
                }
            }

            var nonEmpty = new System.Collections.Generic.List<InventorySlot>(MaxSlots);
            for (int i = 0; i < MaxSlots; i++)
                if (!Items[i].IsEmpty) nonEmpty.Add(Items[i]);
            nonEmpty.Sort((a, b) => a.itemId != b.itemId ? a.itemId.CompareTo(b.itemId) : b.stack.CompareTo(a.stack));
            for (int i = 0; i < MaxSlots; i++)
                Items[i] = i < nonEmpty.Count ? nonEmpty[i] : default;
        }

        private bool ContainsItem(int itemId)
        {
            for (int i = 0; i < MaxSlots; i++)
                if (!Items[i].IsEmpty && Items[i].itemId == itemId)
                    return true;
            return false;
        }
    }
}
