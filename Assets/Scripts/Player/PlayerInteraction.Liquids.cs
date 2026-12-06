using System;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerInteraction
    {
        private static bool IsLiquidTool(int itemId) => itemId is ItemID.EmptyBucket or
            ItemID.WaterBucket or ItemID.LavaBucket or ItemID.HoneyBucket or ItemID.BottomlessBucket or
            ItemID.BottomlessLavaBucket or ItemID.BottomlessHoneyBucket or ItemID.BottomlessShimmerBucket or
            ItemID.SuperAbsorbantSponge or ItemID.LavaAbsorbantSponge or ItemID.HoneyAbsorbantSponge or ItemID.UltraAbsorbantSponge;

        private bool TryUseLiquidTool(int itemId, int tx, int ty)
        {
            if (!IsLiquidTool(itemId)) return false;

            int index = _world.Index(tx, ty);
            byte amount = _world.Liquid[index];
            byte type = _world.LiquidType[index];
            switch (itemId)
            {
                case ItemID.EmptyBucket:
                    int filledBucket = type switch
                    {
                        LiquidSim.LiquidWater => ItemID.WaterBucket,
                        LiquidSim.LiquidLava => ItemID.LavaBucket,
                        LiquidSim.LiquidHoney => ItemID.HoneyBucket,
                        _ => 0
                    };
                    if (filledBucket == 0 || amount == 0 || NearbyLiquidAmount(tx, ty, type) <= 100) return true;
                    RemoveBucketful(tx, ty, type);
                    ExchangeBucket(filledBucket, tx, ty);
                    SoundManager.PlayLiquidBucket(type, pouring: false);
                    return true;
                case ItemID.SuperAbsorbantSponge:
                case ItemID.LavaAbsorbantSponge:
                case ItemID.HoneyAbsorbantSponge:
                case ItemID.UltraAbsorbantSponge:
                    if (amount == 0) return true;
                    if (itemId != ItemID.UltraAbsorbantSponge && type != (itemId switch
                    {
                        ItemID.LavaAbsorbantSponge => LiquidSim.LiquidLava,
                        ItemID.HoneyAbsorbantSponge => LiquidSim.LiquidHoney,
                        _ => LiquidSim.LiquidWater
                    })) return true;
                    RemoveBucketful(tx, ty, type);
                    SoundManager.PlayLiquidBucket(type, pouring: false);
                    return true;
                default:
                    byte pouredType = itemId switch
                    {
                        ItemID.LavaBucket or ItemID.BottomlessLavaBucket => LiquidSim.LiquidLava,
                        ItemID.HoneyBucket or ItemID.BottomlessHoneyBucket => LiquidSim.LiquidHoney,
                        ItemID.BottomlessShimmerBucket => LiquidSim.LiquidShimmer,
                        _ => LiquidSim.LiquidWater
                    };
                    if (amount == 255 || (amount != 0 && type != pouredType) || TileRules.IsSolidForLiquid(_world, tx, ty))
                        return true;
                    _world.SetLiquid(tx, ty, 255, pouredType);
                    if (itemId is ItemID.WaterBucket or ItemID.LavaBucket or ItemID.HoneyBucket)
                        ExchangeBucket(ItemID.EmptyBucket, tx, ty);
                    SoundManager.PlayLiquidBucket(pouredType, pouring: true);
                    return true;
            }
        }

        private int NearbyLiquidAmount(int tx, int ty, byte type)
        {
            int total = 0;
            for (int x = tx - 1; x <= tx + 1; x++)
                for (int y = ty - 1; y <= ty + 1; y++)
                    if (_world.InBounds(x, y) && _world.LiquidType[_world.Index(x, y)] == type)
                        total += _world.Liquid[_world.Index(x, y)];
            return total;
        }

        private void RemoveBucketful(int tx, int ty, byte type)
        {
            int remaining = 255;
            Remove(tx, ty);
            for (int x = tx - 1; x <= tx + 1 && remaining > 0; x++)
                for (int y = ty - 1; y <= ty + 1 && remaining > 0; y++)
                    if (x != tx || y != ty) Remove(x, y);

            void Remove(int x, int y)
            {
                if (!_world.InBounds(x, y)) return;
                int index = _world.Index(x, y);
                if (_world.LiquidType[index] != type) return;
                int amount = _world.Liquid[index];
                int taken = Math.Min(remaining, amount);
                remaining -= taken;
                _world.SetLiquid(x, y, (byte)(amount - taken), type);
            }
        }

        private void ExchangeBucket(int result, int tx, int ty)
        {
            var active = _inventory.GetActiveUseSlot();
            if (active.stack == 1)
            {
                active.itemId = result;
                active.prefix = 0;
                if (_inventory.HasMouseItem) _inventory.SetMouseItem(active);
                else _inventory.SetSlot(_inventory.EffectiveSelectedIndex, active);
            }
            else if (_inventory.ConsumeActiveUseItem() && _inventory.AddItem(result, 1) != 0)
            {
                _worldCtrl.SpawnDrop(result, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
            }
        }
    }
}
