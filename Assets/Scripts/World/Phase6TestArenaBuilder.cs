using System;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;

namespace TerrariaMod.World
{
    /// <summary>
    /// Builds an all-in-one Phase 6 acceptance testing environment around a world tile anchor:
    /// - Far-West: 24-tile Minecart track (R key), Half-Brick & Slopes 1..4 ramp/arch, Forest Pylon #1
    /// - Center-East: 2 pre-stocked chests (Wiring/Shimmer/Construction & Combat/Events/Gear/Coins/Ammo)
    /// - East: 4-liquid test basin (Water, Honey, Lava, Aether Shimmer) + sealed underground cavern
    /// - Far-East (well-spaced from Shimmer): 4-color non-overlapping circuit + 2 Teleporters + Underground Pylon #2
    /// </summary>
    public static class Phase6TestArenaBuilder
    {
        public static (int minX, int maxX, int minY, int maxY) BuildArenaAround(
            WorldMap world, int centerX, int feetY, ItemDatabase itemDb = null)
        {
            if (world == null) return (0, 0, 0, 0);

            int cx = Math.Clamp(centerX, 48, world.Width - 56);
            int groundY = Math.Clamp(feetY + 1, 18, world.Height - 18);
            int minX = cx - 42;
            int maxX = cx + 52;
            int minY = Math.Max(4, groundY - 28);
            int maxY = groundY + 14;

            // 1. Clear airspace (tiles + walls) with smooth 4+ tile edge ramp transitions so west/east entrances never pinch player head
            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y < groundY; y++)
                    ClearCell(world, x, y, clearWall: true);

                SetSolidStone(world, x, groundY);
                SetSolidStone(world, x, groundY + 1);
            }
            // Also clear natural terrain overhang 3 tiles past west/east edges to avoid 2-tile head-pinch gaps
            for (int x = minX - 4; x < minX; x++)
            {
                for (int y = Math.Max(4, groundY - 8); y < groundY; y++)
                    ClearCell(world, x, y, clearWall: false);
            }
            for (int x = maxX + 1; x <= maxX + 4; x++)
            {
                for (int y = Math.Max(4, groundY - 8); y < groundY; y++)
                    ClearCell(world, x, y, clearWall: false);
            }

            // Ensure spawn center is clear
            for (int x = cx - 2; x <= cx + 1; x++)
            {
                for (int y = groundY - 5; y < groundY; y++)
                    ClearCell(world, x, y, clearWall: true);
            }

            // 2. West zone: 24-tile Minecart Track (cx - 42 .. cx - 19) + Slopes/HalfBrick Arch (cx - 17 .. cx - 12) + Forest Pylon #1 (cx - 9)
            for (int x = cx - 42; x <= cx - 19; x++)
                world.SetTile(x, groundY - 1, TileID.MinecartTrack, active: true, frameX: 18, frameY: 0);
            for (int x = cx - 42; x <= cx - 19; x++)
                TileFraming.FrameTile(world, x, groundY - 1);

            // Walkable Half-brick + Smooth Ramp
            SetShapedStone(world, cx - 17, groundY - 1, halfBrick: true, slope: 0);
            SetShapedStone(world, cx - 16, groundY - 1, halfBrick: false, slope: 2); // ◢
            SetSolidStone(world, cx - 15, groundY - 1);
            SetShapedStone(world, cx - 14, groundY - 1, halfBrick: false, slope: 1); // ◣
            SetShapedStone(world, cx - 13, groundY - 1, halfBrick: true, slope: 0);

            // Overhead stone arch (4 tiles high clearance so player can never hit head)
            for (int x = cx - 16; x <= cx - 13; x++)
                SetSolidStone(world, x, groundY - 6);
            SetShapedStone(world, cx - 16, groundY - 5, halfBrick: false, slope: 3); // ◤
            SetShapedStone(world, cx - 13, groundY - 5, halfBrick: false, slope: 4); // ◥

            // Forest Pylon #1 (3x4, style 0)
            PlaceMultiTile(world, cx - 9, groundY - 4, TileID.TeleportationPylon, 3, 4, 0, 0);

            // 3. Center-East chests right next to spawn (2x2 each)
            PlaceStockedChest(world, cx + 2, groundY - 2, fxStyleBase: 36, "Phase6 基建微光箱", chestIndex: 0, itemDb);
            PlaceStockedChest(world, cx + 5, groundY - 2, fxStyleBase: 0, "Phase6 事件装备箱", chestIndex: 1, itemDb);

            // 4. Liquid test basin (Water, Honey, Lava) + Aether Shimmer Pool (cx + 8 .. cx + 26)
            // Seal 2 thick stone layers around & underneath the cavern so natural lava below cannot leak in.
            int left = cx + 8;
            int top = groundY - 1;
            for (int x = left; x <= left + 20; x++)
            {
                for (int y = top; y <= top + 14; y++)
                {
                    bool isUnderShimmerAir = x >= left + 13 && x <= left + 18 && y >= top + 7 && y <= top + 11;
                    bool isCavernBottomSeal = y >= top + 12 && x >= left;
                    bool isLeftWall = x == left || (x == left + 13 && y <= top + 6) || (x == left + 18 && y <= top + 6) || (x == left + 20 && y >= top + 6);
                    bool isFloor = (y == top + 11 && x <= left + 13) || (y == top + 6 && x >= left && x <= left + 18) || isCavernBottomSeal;
                    bool isMidDivider = y >= top + 7 && y <= top + 10 && x == left + 6;

                    if (isLeftWall || isFloor || isMidDivider)
                    {
                        SetSolidStone(world, x, y);
                    }
                    else if (isUnderShimmerAir)
                    {
                        ClearCell(world, x, y, clearWall: false);
                        if (x == left + 14 && y == top + 11)
                            world.SetTile(x, y, TileID.Platforms, active: true, frameX: 0, frameY: 0);
                        if (x == left + 15 && y == top + 8)
                            world.SetTile(x, y, TileID.Torches, active: true, frameX: 0, frameY: 0);
                    }
                    else if (y >= top + 1 && y <= top + 5 && x >= left + 1 && x <= left + 12)
                    {
                        SetLiquid(world, x, y, liquidType: 0); // Water
                    }
                    else if (y >= top + 7 && y <= top + 10 && x >= left + 1 && x <= left + 5)
                    {
                        SetLiquid(world, x, y, liquidType: 2); // Honey
                    }
                    else if (y >= top + 7 && y <= top + 10 && x >= left + 7 && x <= left + 12)
                    {
                        SetLiquid(world, x, y, liquidType: 1); // Lava
                    }
                    else if (y >= top + 1 && y <= top + 5 && x >= left + 14 && x <= left + 17)
                    {
                        SetLiquid(world, x, y, liquidType: 3); // Aether Shimmer
                    }
                    else if (y == top && x >= left + 1 && x <= left + 17)
                    {
                        if (x == left + 13) SetSolidStone(world, x, y);
                        else world.SetTile(x, y, TileID.Platforms, active: true, frameX: 0, frameY: 0);
                    }
                    else
                    {
                        ClearCell(world, x, y);
                    }
                }
            }
            // Exit stairs from Shimmer cavern cleanly on left + 19 (away from Pylons & Circuits)
            world.SetTile(left + 19, top + 9, TileID.Platforms, active: true, frameX: 0, frameY: 0);
            world.SetTile(left + 19, top + 6, TileID.Platforms, active: true, frameX: 0, frameY: 0);
            world.SetTile(left + 19, top + 3, TileID.Platforms, active: true, frameX: 0, frameY: 0);
            for (int sy = top + 1; sy <= top + 11; sy++)
            {
                if (sy != top + 9 && sy != top + 6 && sy != top + 3)
                    ClearCell(world, left + 19, sy, clearWall: false);
            }

            // 5. Well-spaced East Circuit Arena (cx + 31 .. cx + 44):
            // Teleporter A (cx+31..33), Lever (cx+34), Teleporter B (cx+35..37) on Red wire,
            // Switch (cx+39, groundY-2) -> Actuated Gate (cx+40, 3 blocks) [Red], Door (cx+42) [Yellow at groundY-4], Torch (cx+43) [Blue], Timer (cx+44) [Green -> Torch]
            PlaceMultiTile(world, cx + 31, groundY - 1, TileID.Teleporter, 3, 1, 0, 0);
            world.SetTile(cx + 34, groundY - 1, TileID.Lever, active: true, frameX: 0, frameY: 0);
            PlaceMultiTile(world, cx + 35, groundY - 1, TileID.Teleporter, 3, 1, 0, 0);
            for (int x = cx + 32; x <= cx + 36; x++)
                world.SetWire(x, groundY - 1, 1, true); // Red wire exclusively pairs Teleporter A <-> Lever <-> Teleporter B

            world.SetTile(cx + 39, groundY - 2, TileID.Switches, active: true, frameX: 0, frameY: 0);
            for (int dy = 1; dy <= 3; dy++)
            {
                SetSolidStone(world, cx + 40, groundY - dy);
                world.SetActuator(cx + 40, groundY - dy, true);
                world.SetWire(cx + 40, groundY - dy, 1, true);
                world.SetTile(cx + 42, groundY - dy, TileID.ClosedDoor, active: true, frameX: 0, frameY: (short)((3 - dy) * 18));
            }
            world.SetWire(cx + 39, groundY - 2, 1, true); // Switch -> 3-block vertical Actuated Stone Gate (Red)
            world.SetWire(cx + 39, groundY - 1, 1, true);
            world.SetWire(cx + 40, groundY - 1, 1, true);

            world.SetTile(cx + 43, groundY - 2, TileID.Torches, active: true, frameX: 0, frameY: 0);
            world.SetTile(cx + 44, groundY - 1, TileID.Timers, active: true, frameX: 0, frameY: 0);

            // Blue Wire (2): Switch -> Torch (passes cleanly along groundY-2, avoiding actuated gate? Wait: gate is at cx+40, so wire Blue only triggers Torch, NOT an actuator)
            for (int x = cx + 39; x <= cx + 43; x++)
                world.SetWire(x, groundY - 2, 2, true);

            // Yellow Wire (4): Switch -> Door (routes UP to groundY-4 above the 3-block gate so it never crosses cx+40)
            world.SetWire(cx + 39, groundY - 2, 4, true);
            world.SetWire(cx + 39, groundY - 3, 4, true);
            for (int x = cx + 39; x <= cx + 42; x++)
                world.SetWire(x, groundY - 4, 4, true);
            world.SetWire(cx + 42, groundY - 3, 4, true);

            // Green Wire (3): 1s Timer -> Torch ONLY
            world.SetWire(cx + 44, groundY - 1, 3, true);
            world.SetWire(cx + 43, groundY - 1, 3, true);
            world.SetWire(cx + 43, groundY - 2, 3, true);

            // 6. Far-East Underground Pylon #2 (3x4, style 3 -> fxBase = 162) placed safely at cx + 48, clear of Shimmer and Circuits
            PlaceMultiTile(world, cx + 48, groundY - 4, TileID.TeleportationPylon, 3, 4, 162, 0);

            for (int x = minX - 4; x <= maxX + 4; x++)
                for (int y = minY - 1; y <= maxY + 1; y++)
                    TileFraming.FrameNeighborhood(world, x, y);

            return (minX, maxX, minY, maxY);
        }

        public static void GrantPhase6TestInventory(InventoryModel inv)
        {
            if (inv == null) return;

            TryEnsureItem(inv, ItemID.IronPickaxe, 1);
            TryEnsureItem(inv, ItemID.WoodenHammer, 1);
            TryEnsureItem(inv, ItemID.Wrench, 1);
            TryEnsureItem(inv, ItemID.BlueWrench, 1);
            TryEnsureItem(inv, ItemID.WireCutter, 1);
            TryEnsureItem(inv, ItemID.Wire, 200);
            TryEnsureItem(inv, ItemID.Actuator, 20);
            TryEnsureItem(inv, ItemID.WoodenBow, 1);
            TryEnsureItem(inv, ItemID.WoodenArrow, 250);
            TryEnsureItem(inv, ItemID.BloodMoonStarter, 3);
            TryEnsureItem(inv, ItemID.GoblinBattleStandard, 3);
            TryEnsureItem(inv, ItemID.SlimeCrown, 3);
            TryEnsureItem(inv, ItemID.LunarOre, 25);
            TryEnsureItem(inv, ItemID.GoldCrown, 1);
            TryEnsureItem(inv, ItemID.RedDye, 1);
            TryEnsureItem(inv, ItemID.MinecartTrack, 100);
            TryEnsureItem(inv, ItemID.SilverCoin, 50);
            TryEnsureItem(inv, ItemID.CopperCoin, 150);
        }

        private static void TryEnsureItem(InventoryModel inv, int itemId, int amount)
        {
            for (int i = 0; i < InventoryModel.TotalSlotCount; i++)
                if (inv.GetSlot(i).itemId == itemId && inv.GetSlot(i).stack > 0) return;
            inv.AddItem(itemId, amount);
        }

        private static void PlaceStockedChest(
            WorldMap world, int topLeftX, int topLeftY, int fxStyleBase, string chestName, int chestIndex, ItemDatabase itemDb)
        {
            PlaceMultiTile(world, topLeftX, topLeftY, TileID.Containers, 2, 2, fxStyleBase, 0);
            var chest = world.GetOrCreateChest(topLeftX, topLeftY);
            if (chest == null) return;
            chest.Name = chestName;
            for (int i = 0; i < WorldChest.MaxSlots; i++)
                chest.Items[i].Clear();

            if (chestIndex == 0)
            {
                chest.AddItem(ItemID.Wrench, 1, 0, itemDb);
                chest.AddItem(ItemID.BlueWrench, 1, 0, itemDb);
                chest.AddItem(ItemID.GreenWrench, 1, 0, itemDb);
                chest.AddItem(ItemID.YellowWrench, 1, 0, itemDb);
                chest.AddItem(ItemID.WireCutter, 1, 0, itemDb);
                chest.AddItem(ItemID.Wire, 999, 0, itemDb);
                chest.AddItem(ItemID.Actuator, 99, 0, itemDb);
                chest.AddItem(ItemID.Switch, 20, 0, itemDb);
                chest.AddItem(ItemID.Lever, 10, 0, itemDb);
                chest.AddItem(ItemID.RedPressurePlate, 10, 0, itemDb);
                chest.AddItem(ItemID.Timer1Second, 10, 0, itemDb);
                chest.AddItem(ItemID.Teleporter, 4, 0, itemDb);
                chest.AddItem(ItemID.WoodenHammer, 1, 0, itemDb);
                chest.AddItem(ItemID.Pwnhammer, 1, 0, itemDb);
                chest.AddItem(ItemID.MinecartTrack, 200, 0, itemDb);
                chest.AddItem(ItemID.BottomlessShimmerBucket, 1, 0, itemDb);
                chest.AddItem(ItemID.LunarOre, 50, 0, itemDb);
                chest.AddItem(ItemID.LifeCrystal, 5, 0, itemDb);
                chest.AddItem(ItemID.ManaCrystal, 5, 0, itemDb);
                chest.AddItem(4876, 2, 0, itemDb);
                chest.AddItem(4917, 2, 0, itemDb);
                chest.AddItem(ItemID.Torch, 99, 0, itemDb);
            }
            else
            {
                chest.AddItem(ItemID.BloodMoonStarter, 5, 0, itemDb);
                chest.AddItem(ItemID.GoblinBattleStandard, 5, 0, itemDb);
                chest.AddItem(ItemID.SlimeCrown, 5, 0, itemDb);
                chest.AddItem(ItemID.SuspiciousLookingEye, 5, 0, itemDb);
                chest.AddItem(ItemID.WoodenBow, 1, 0, itemDb);
                chest.AddItem(ItemID.WoodenArrow, 500, 0, itemDb);
                chest.AddItem(ItemID.FlamingArrow, 200, 0, itemDb);
                chest.AddItem(ItemID.CopperCoin, 150, 0, itemDb);
                chest.AddItem(ItemID.SilverCoin, 99, 0, itemDb);
                chest.AddItem(ItemID.GoldCoin, 20, 0, itemDb);
                chest.AddItem(ItemID.IronHelmet, 1, 0, itemDb);
                chest.AddItem(ItemID.IronChainmail, 1, 0, itemDb);
                chest.AddItem(ItemID.IronGreaves, 1, 0, itemDb);
                chest.AddItem(ItemID.GoldCrown, 1, 0, itemDb);
                chest.AddItem(ItemID.RedDye, 2, 0, itemDb);
                chest.AddItem(ItemID.BlueDye, 2, 0, itemDb);
                chest.AddItem(ItemID.HermesBoots, 1, 0, itemDb);
                chest.AddItem(ItemID.CloudinaBottle, 1, 0, itemDb);
                chest.AddItem(ItemID.RodofDiscord, 1, 0, itemDb);
                chest.AddItem(ItemID.MagicMirror, 1, 0, itemDb);
                chest.AddItem(ItemID.LesserHealingPotion, 30, 0, itemDb);
            }
        }

        private static void ClearCell(WorldMap world, int x, int y, bool clearWall = false)
        {
            if (!world.InBounds(x, y)) return;
            world.ClearTile(x, y);
            int idx = world.Index(x, y);
            if (clearWall)
            {
                world.WallType[idx] = 0;
                world.WallFrameX[idx] = -1;
                world.WallFrameY[idx] = -1;
            }
            world.Liquid[idx] = 0;
            world.LiquidType[idx] = 0;
            world.WireFlags[idx] = 0;
        }

        private static void SetSolidStone(WorldMap world, int x, int y)
        {
            if (!world.InBounds(x, y)) return;
            world.SetTile(x, y, TileID.Stone, active: true);
            int idx = world.Index(x, y);
            world.Liquid[idx] = 0;
            world.LiquidType[idx] = 0;
        }

        private static void SetShapedStone(WorldMap world, int x, int y, bool halfBrick, byte slope)
        {
            SetSolidStone(world, x, y);
            world.SetTileShape(x, y, halfBrick, slope);
        }

        private static void SetLiquid(WorldMap world, int x, int y, byte liquidType)
        {
            if (!world.InBounds(x, y)) return;
            world.ClearTile(x, y);
            int idx = world.Index(x, y);
            world.Liquid[idx] = 255;
            world.LiquidType[idx] = liquidType;
        }

        private static void PlaceMultiTile(
            WorldMap world, int topLeftX, int topLeftY, ushort tileId, int tw, int th, int fxBase, int fyBase)
        {
            for (int dx = 0; dx < tw; dx++)
            {
                for (int dy = 0; dy < th; dy++)
                {
                    int x = topLeftX + dx;
                    int y = topLeftY + dy;
                    if (!world.InBounds(x, y)) continue;
                    world.SetTile(x, y, tileId, active: true, frameX: (short)(fxBase + dx * 18), frameY: (short)(fyBase + dy * 18));
                }
            }
        }
    }
}
