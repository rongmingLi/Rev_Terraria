using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;

namespace TerrariaMod.World
{
    /// <summary>
    /// All-in-one PC acceptance test world ("PCVerifyTest", 800x360) containing EVERY item,
    /// liquid basin, fall/jump ruler, space sky-ladder, housing pair, forest/ore wall, and
    /// pre-stocked chest required by Docs/PC端功能验证方案_重力_提示_控制系统.md.
    /// </summary>
    public static class PCVerifyTestWorldBuilder
    {
        public const int WorldWidth = 800;
        public const int WorldHeight = 360;
        public const int GroundY = 180;
        public const int SpawnCenterX = 400;

        public static WorldMap Build(ItemDatabase itemDb = null)
        {
            const int w = WorldWidth;
            const int h = WorldHeight;
            const int groundY = GroundY;
            const int cx = SpawnCenterX;

            var world = new WorldMap(w, h)
            {
                WorldName = "PCVerifyTest",
                WorldId = 6099,
                SurfaceLayer = groundY,
                RockLayer = 240,
                SpawnX = cx,
                SpawnY = groundY - 1,
                DayTime = true,
                Time = 27000.0
            };

            // 1. Base terrain: grass surface, dirt subsurface, stone rock layer
            for (int x = 0; x < w; x++)
            {
                world.SetTile(x, groundY, TileID.Grass, active: true);
                for (int y = groundY + 1; y < 230; y++)
                    world.SetTile(x, y, TileID.Dirt, active: true);
                for (int y = 230; y < h; y++)
                    world.SetTile(x, y, TileID.Stone, active: true);
            }
            for (int y = 0; y < h; y++)
            {
                world.SetTile(0, y, TileID.Stone, active: true);
                world.SetTile(w - 1, y, TileID.Stone, active: true);
            }

            // Flatten spawn plaza cleanly with stone floor
            for (int x = cx - 35; x <= cx + 56; x++)
            {
                world.SetTile(x, groundY, TileID.Stone, active: true);
                world.SetTile(x, groundY + 1, TileID.Stone, active: true);
            }

            // =========================================================================
            // SPAWN PLAZA (cx - 10 .. cx + 14)
            // =========================================================================
            // Platform step (cx - 6 .. cx - 3, y = groundY - 2) for S/Down platform drop test
            for (int x = cx - 6; x <= cx - 3; x++)
                world.SetTile(x, groundY - 2, TileID.Platforms, active: true, frameX: 0, frameY: 0);

            // Forest Pylon #1 (cx - 9, groundY - 4) for Pylon interaction & error messages
            PlaceMultiTile(world, cx - 9, groundY - 4, TileID.TeleportationPylon, 3, 4, 0, 0);

            // 3 dedicated labeled chests right next to spawn
            BuildGravityMobilityChest(world, cx + 2, groundY - 2, itemDb);
            BuildEventsMessagesChest(world, cx + 5, groundY - 2, itemDb);
            BuildWeaponsGearChest(world, cx + 8, groundY - 2, itemDb);

            // =========================================================================
            // WEST ZONE A (cx - 34 .. cx - 12): 6/7-Tile Jump Ruler & Gravity-Flip Ceiling
            // =========================================================================
            // 6-tile stone jump ruler (default full jump = ~6.5 tiles -> CAN climb onto top)
            for (int dy = 1; dy <= 6; dy++)
                world.SetTile(cx - 15, groundY - dy, TileID.Stone, active: true);
            world.SetTile(cx - 14, groundY - 6, TileID.Platforms, active: true, frameX: 0, frameY: 0);
            world.SetTile(cx - 15, groundY - 7, TileID.Torches, active: true, frameX: 0, frameY: 0);

            // 7-tile stone jump ruler (default full jump CANNOT clear; Balloon/FrogLeg CAN clear)
            for (int dy = 1; dy <= 7; dy++)
                world.SetTile(cx - 19, groundY - dy, TileID.Stone, active: true);
            world.SetTile(cx - 18, groundY - 7, TileID.Platforms, active: true, frameX: 0, frameY: 0);

            // Safe flat ceiling corridor at groundY - 12 for Gravitation Potion / Gravity Globe (PHY-11, PC-04)
            for (int x = cx - 34; x <= cx - 13; x++)
            {
                world.SetTile(x, groundY - 12, TileID.Stone, active: true);
                world.SetTile(x, groundY - 13, TileID.Stone, active: true);
            }
            world.SetTile(cx - 24, groundY - 11, TileID.Torches, active: true, frameX: 0, frameY: 0);
            world.SetTile(cx - 30, groundY - 11, TileID.Torches, active: true, frameX: 0, frameY: 0);

            // =========================================================================
            // WEST ZONE B (cx - 56 .. cx - 38): 24 / 35 / 65-Tile Fall Tower + Space Sky Ladder
            // =========================================================================
            int ladderX = cx - 44;
            // Climbable platform ladder from groundY up to Space (y = 28; space layer < 57)
            for (int y = groundY - 4; y >= 28; y -= 4)
            {
                for (int x = ladderX - 1; x <= ladderX + 1; x++)
                    world.SetTile(x, y, TileID.Platforms, active: true, frameX: 0, frameY: 0);
                if ((groundY - y) % 12 == 0)
                    world.SetTile(ladderX - 2, y, TileID.Stone, active: true);
                if ((groundY - y) % 12 == 0)
                    world.SetTile(ladderX - 2, y - 1, TileID.Torches, active: true, frameX: 0, frameY: 0);
            }

            // Ledge 1: 24 tiles above ground (PHY-04 safe drop: 0 fall damage) -> X = ladderX+2..ladderX+5 (358..361)
            BuildJumpOffLedge(world, ladderX + 2, ladderX + 5, groundY - 24);
            // Ledge 2: 35 tiles above ground (PHY-04: ~100 fall damage; PHY-05/PHY-09 immunity test) -> X = ladderX-6..ladderX-3 (350..353)
            BuildJumpOffLedge(world, ladderX - 6, ladderX - 3, groundY - 35);
            // Ledge 3: 65 tiles above ground (MSG-02 lethal drop -> "{0}发明了重力。")
            // Platform bridge extends WEST past Ledge 2 to an unobstructed solid jump-off ledge at ladderX-11..ladderX-7 (345..349),
            // completely clear of Ledge 1 (358..361), Ledge 2 (350..353), Ore Wall (336..340), and Zone A Ceiling (366..387)!
            for (int x = ladderX - 6; x <= ladderX - 2; x++)
                world.SetTile(x, groundY - 65, TileID.Platforms, active: true, frameX: 0, frameY: 0);
            BuildJumpOffLedge(world, ladderX - 11, ladderX - 7, groundY - 65);

            // Space Low-Gravity Deck (y = 28, ty < 57 -> 0.25x gravity, PHY-06)
            for (int x = ladderX - 10; x <= ladderX + 10; x++)
                world.SetTile(x, 28, TileID.Stone, active: true);
            world.SetTile(ladderX - 10, 27, TileID.Torches, active: true, frameX: 0, frameY: 0);
            world.SetTile(ladderX + 10, 27, TileID.Torches, active: true, frameX: 0, frameY: 0);
            // Clear wide stone landing pad under all 3 ledges (341..365)
            for (int x = cx - 59; x <= cx - 35; x++)
                world.SetTile(x, groundY, TileID.Stone, active: true);

            // =========================================================================
            // WEST ZONE C (cx - 92 .. cx - 60): Natural Trees + Exposed Ore/Stone Wall (PC-15 AutoSelect)
            // =========================================================================
            // Exposed mineable Stone + Copper/Iron/Gold ore wall for Shift->Pickaxe test
            for (int x = cx - 64; x <= cx - 60; x++)
            {
                for (int dy = 1; dy <= 5; dy++)
                {
                    ushort t = dy == 2 ? TileID.Copper : (dy == 3 ? TileID.Iron : (dy == 4 ? TileID.Gold : TileID.Stone));
                    world.SetTile(x, groundY - dy, t, active: true);
                }
            }
            // Grow 5 real Terraria trees on Grass for Shift->Axe test
            int[] treeXs = { cx - 70, cx - 75, cx - 80, cx - 85, cx - 90 };
            for (int i = 0; i < treeXs.Length; i++)
            {
                int tx = treeXs[i];
                world.SetTile(tx, groundY, TileID.Grass, active: true);
                world.SetTile(tx, groundY - 1, TileID.Saplings, active: true);
                WorldEvolution.TryGrowTree(world, tx, groundY - 1);
            }

            // =========================================================================
            // EAST ZONE D (cx + 16 .. cx + 56): 4 Open-Top Surface Liquid Pools (Water/Honey/Lava/Shimmer)
            // =========================================================================
            // Pool 1: Deep Water (width 10, depth 7 -> swim physics + drown death reason MSG-03)
            BuildOpenLiquidPool(world, cx + 16, groundY, innerWidth: 10, depth: 7, liquidType: 0);
            // Pool 2: Honey (width 8, depth 5 -> 0.25x gravity + 0.35x speed + Honey buff PHY-08)
            BuildOpenLiquidPool(world, cx + 28, groundY, innerWidth: 8, depth: 5, liquidType: 2);
            // Pool 3: Lava (width 8, depth 5 -> Lava death reason MSG-03)
            BuildOpenLiquidPool(world, cx + 38, groundY, innerWidth: 8, depth: 5, liquidType: 1);
            // Pool 4: Aether Shimmer (width 6, depth 5 + sealed under-cavern with return platforms PHY-07)
            BuildShimmerPoolWithCavern(world, cx + 48, groundY, innerWidth: 6, depth: 5);

            // =========================================================================
            // EAST ZONE E (cx + 58 .. cx + 118): Housing Validation Pair + Circuit + Minecart Track
            // =========================================================================
            // House #1: Standard Valid Wooden House (interior 12x6 = 72 tiles >= 60 -> "此房屋符合要求。")
            BuildWoodenHouse(world, cx + 58, groundY, innerWidth: 12, innerHeight: 6, includeTorch: true);
            // House #2: Missing-Light Wooden House (interior 12x6 = 72 tiles, no torch -> "这个房屋缺少光源。")
            BuildWoodenHouse(world, cx + 73, groundY, innerWidth: 12, innerHeight: 6, includeTorch: false);

            // 20-tile Minecart Track (cx + 89 .. cx + 108) for R key mount/minecart test (PC-11)
            for (int x = cx + 89; x <= cx + 108; x++)
            {
                world.SetTile(x, groundY, TileID.Stone, active: true);
                world.SetTile(x, groundY - 1, TileID.MinecartTrack, active: true, frameX: 18, frameY: 0);
            }

            // Simple Switch -> Torch wiring demo at cx + 110 .. cx + 112 (PC-10 right-click interaction)
            world.SetTile(cx + 110, groundY, TileID.Stone, active: true);
            world.SetTile(cx + 111, groundY, TileID.Stone, active: true);
            world.SetTile(cx + 112, groundY, TileID.Stone, active: true);
            world.SetTile(cx + 110, groundY - 2, TileID.Switches, active: true, frameX: 0, frameY: 0);
            world.SetTile(cx + 112, groundY - 2, TileID.Torches, active: true, frameX: 0, frameY: 0);
            for (int x = cx + 110; x <= cx + 112; x++)
                world.SetWire(x, groundY - 2, 1, true);

            // Underground Pylon #2 at cx + 114
            for (int x = cx + 113; x <= cx + 118; x++)
                world.SetTile(x, groundY, TileID.Stone, active: true);
            PlaceMultiTile(world, cx + 114, groundY - 4, TileID.TeleportationPylon, 3, 4, 162, 0);

            // Frame all active zone tiles cleanly
            for (int x = cx - 96; x <= cx + 122; x++)
                for (int y = 20; y <= groundY + 14; y++)
                    if (world.InBounds(x, y))
                        TileFraming.FrameTile(world, x, y);

            return world;
        }

        /// <summary>
        /// Stocks the player's hotbar and bag for immediate testing without even needing to open chests first.
        /// </summary>
        public static void GrantTestKit(InventoryModel inv)
        {
            if (inv == null) return;
            inv.ClearAll();

            // Hotbar (0..9): every core tool, non-autoReuse vs autoReuse weapon, grapple, blocks & pure material
            inv.SetSlot(0, new InventorySlot { itemId = ItemID.IronPickaxe, stack = 1 });
            inv.SetSlot(1, new InventorySlot { itemId = ItemID.IronAxe, stack = 1 });
            inv.SetSlot(2, new InventorySlot { itemId = ItemID.CopperShortsword, stack = 1 }); // autoReuse = false
            inv.SetSlot(3, new InventorySlot { itemId = ItemID.WandofSparking, stack = 1 });   // autoReuse = true + mana cost
            inv.SetSlot(4, new InventorySlot { itemId = ItemID.WoodenBow, stack = 1 });        // ranged + non-autoReuse
            inv.SetSlot(5, new InventorySlot { itemId = ItemID.GrapplingHook, stack = 1 });    // E quick grapple
            inv.SetSlot(6, new InventorySlot { itemId = ItemID.Torch, stack = 99 });
            inv.SetSlot(7, new InventorySlot { itemId = ItemID.Wood, stack = 200 });
            inv.SetSlot(8, new InventorySlot { itemId = ItemID.WoodPlatform, stack = 100 });
            inv.SetSlot(9, new InventorySlot { itemId = ItemID.Gel, stack = 99 });             // pure non-usable material (PC-19)

            // Bag row 1 (10..19): potions & quick mobility items ready for H/J/B/R/W tests
            inv.SetSlot(10, new InventorySlot { itemId = ItemID.LesserHealingPotion, stack = 30 });
            inv.SetSlot(11, new InventorySlot { itemId = ItemID.LesserManaPotion, stack = 30 });
            inv.SetSlot(12, new InventorySlot { itemId = ItemID.IronskinPotion, stack = 20 });
            inv.SetSlot(13, new InventorySlot { itemId = ItemID.SwiftnessPotion, stack = 20 });
            inv.SetSlot(14, new InventorySlot { itemId = ItemID.GravitationPotion, stack = 20 });
            inv.SetSlot(15, new InventorySlot { itemId = ItemID.FeatherfallPotion, stack = 20 });
            inv.SetSlot(16, new InventorySlot { itemId = ItemID.Umbrella, stack = 1 });
            inv.SetSlot(17, new InventorySlot { itemId = ItemID.SlimySaddle, stack = 1 });
            inv.SetSlot(18, new InventorySlot { itemId = ItemID.MagicMirror, stack = 1 });
            inv.SetSlot(19, new InventorySlot { itemId = ItemID.Shuriken, stack = 200 });

            // Ammo & Coins (60 Silver triggers Merchant NPC arrival automatically for MSG-08!)
            inv.AddItem(ItemID.WoodenArrow, 500);
            inv.AddItem(ItemID.SilverCoin, 60);
            inv.AddItem(ItemID.CopperCoin, 150);
            inv.SelectedIndex = 0;
        }

        private static void BuildGravityMobilityChest(WorldMap world, int x, int y, ItemDatabase itemDb)
        {
            var chest = CreateChest(world, x, y, fxBase: 0, "1. 重力与机动验收箱");
            if (chest == null) return;
            chest.AddItem(ItemID.ShinyRedBalloon, 1, 0, itemDb);
            chest.AddItem(ItemID.FrogLeg, 1, 0, itemDb);
            chest.AddItem(ItemID.CloudinaBottle, 1, 0, itemDb);
            chest.AddItem(ItemID.LuckyHorseshoe, 1, 0, itemDb);
            chest.AddItem(ItemID.AngelWings, 1, 0, itemDb);
            chest.AddItem(ItemID.SlimySaddle, 1, 0, itemDb);
            chest.AddItem(ItemID.EoCShield, 1, 0, itemDb);
            chest.AddItem(ItemID.GrapplingHook, 1, 0, itemDb);
            chest.AddItem(ItemID.GravityGlobe, 1, 0, itemDb);
            chest.AddItem(ItemID.Umbrella, 1, 0, itemDb);
            chest.AddItem(ItemID.UmbrellaHat, 1, 0, itemDb);
            chest.AddItem(ItemID.GravitationPotion, 20, 0, itemDb);
            chest.AddItem(ItemID.FeatherfallPotion, 20, 0, itemDb);
            chest.AddItem(ItemID.IronskinPotion, 20, 0, itemDb);
            chest.AddItem(ItemID.SwiftnessPotion, 20, 0, itemDb);
            chest.AddItem(ItemID.RegenerationPotion, 20, 0, itemDb);
            chest.AddItem(ItemID.LesserHealingPotion, 30, 0, itemDb);
            chest.AddItem(ItemID.LesserManaPotion, 30, 0, itemDb);
            chest.AddItem(ItemID.LifeCrystal, 5, 0, itemDb);
            chest.AddItem(ItemID.ManaCrystal, 5, 0, itemDb);
            chest.AddItem(ItemID.MagicMirror, 1, 0, itemDb);
        }

        private static void BuildEventsMessagesChest(WorldMap world, int x, int y, ItemDatabase itemDb)
        {
            var chest = CreateChest(world, x, y, fxBase: 36, "2. 事件与提示验收箱");
            if (chest == null) return;
            chest.AddItem(ItemID.SuspiciousLookingEye, 5, 0, itemDb);
            chest.AddItem(ItemID.SlimeCrown, 5, 0, itemDb);
            chest.AddItem(ItemID.BloodMoonStarter, 5, 0, itemDb);
            chest.AddItem(ItemID.GoblinBattleStandard, 5, 0, itemDb);
            chest.AddItem(ItemID.CopperCoin, 150, 0, itemDb);
            chest.AddItem(ItemID.SilverCoin, 99, 0, itemDb);
            chest.AddItem(ItemID.GoldCoin, 20, 0, itemDb);
            chest.AddItem(ItemID.Gel, 99, 0, itemDb);
            chest.AddItem(ItemID.Glowstick, 99, 0, itemDb);
            chest.AddItem(ItemID.Torch, 99, 0, itemDb);
            chest.AddItem(ItemID.Wood, 200, 0, itemDb);
            chest.AddItem(ItemID.StoneBlock, 200, 0, itemDb);
            chest.AddItem(ItemID.WoodPlatform, 100, 0, itemDb);
        }

        private static void BuildWeaponsGearChest(WorldMap world, int x, int y, ItemDatabase itemDb)
        {
            var chest = CreateChest(world, x, y, fxBase: 0, "3. 武器装备与交互箱");
            if (chest == null) return;
            chest.AddItem(ItemID.CopperShortsword, 1, 0, itemDb);
            chest.AddItem(ItemID.IronBroadsword, 1, 0, itemDb);
            chest.AddItem(ItemID.WandofSparking, 1, 0, itemDb);
            chest.AddItem(ItemID.Minishark, 1, 0, itemDb);
            chest.AddItem(ItemID.WoodenBow, 1, 0, itemDb);
            chest.AddItem(ItemID.WoodenArrow, 500, 0, itemDb);
            chest.AddItem(ItemID.Shuriken, 200, 0, itemDb);
            chest.AddItem(ItemID.IronPickaxe, 1, 0, itemDb);
            chest.AddItem(ItemID.IronAxe, 1, 0, itemDb);
            chest.AddItem(ItemID.IronHammer, 1, 0, itemDb);
            chest.AddItem(ItemID.IronHelmet, 1, 0, itemDb);
            chest.AddItem(ItemID.IronChainmail, 1, 0, itemDb);
            chest.AddItem(ItemID.IronGreaves, 1, 0, itemDb);
            chest.AddItem(ItemID.RedDye, 2, 0, itemDb);
            chest.AddItem(ItemID.MinecartTrack, 100, 0, itemDb);
        }

        private static WorldChest CreateChest(WorldMap world, int x, int y, int fxBase, string name)
        {
            PlaceMultiTile(world, x, y, TileID.Containers, 2, 2, fxBase, 0);
            var chest = world.GetOrCreateChest(x, y);
            if (chest != null)
            {
                chest.Name = name;
                for (int i = 0; i < WorldChest.MaxSlots; i++)
                    chest.Items[i].Clear();
            }
            return chest;
        }

        private static void BuildJumpOffLedge(WorldMap world, int x0, int x1, int y)
        {
            for (int x = x0; x <= x1; x++)
                world.SetTile(x, y, TileID.Stone, active: true);
            world.SetTile(x0, y - 1, TileID.Torches, active: true, frameX: 0, frameY: 0);
        }

        private static void BuildOpenLiquidPool(WorldMap world, int leftWallX, int groundY, int innerWidth, int depth, byte liquidType)
        {
            int rightWallX = leftWallX + innerWidth + 1;
            int floorY = groundY + depth + 1;

            for (int x = leftWallX; x <= rightWallX; x++)
            {
                for (int y = groundY; y <= floorY; y++)
                {
                    bool wall = x == leftWallX || x == rightWallX || y == floorY;
                    if (wall)
                    {
                        world.SetTile(x, y, TileID.Stone, active: true);
                        int idx = world.Index(x, y);
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                    }
                    else if (y == groundY)
                    {
                        world.SetTile(x, y, TileID.Platforms, active: true, frameX: 0, frameY: 0);
                        int idx = world.Index(x, y);
                        world.Liquid[idx] = 0;
                    }
                    else
                    {
                        world.ClearTile(x, y);
                        int idx = world.Index(x, y);
                        world.Liquid[idx] = 255;
                        world.LiquidType[idx] = liquidType;
                    }
                }
            }
        }

        private static void BuildShimmerPoolWithCavern(WorldMap world, int leftWallX, int groundY, int innerWidth, int depth)
        {
            BuildOpenLiquidPool(world, leftWallX, groundY, innerWidth, depth, liquidType: 3);
            // Sealed safe cavern below Shimmer pool with return platform shaft on right
            int rightWallX = leftWallX + innerWidth + 1;
            int cavTop = groundY + depth + 2;
            int cavBot = cavTop + 5;
            for (int x = leftWallX; x <= rightWallX + 2; x++)
            {
                for (int y = cavTop; y <= cavBot; y++)
                {
                    bool border = x == leftWallX || x == rightWallX + 2 || y == cavBot;
                    if (border)
                        world.SetTile(x, y, TileID.Stone, active: true);
                    else
                        world.ClearTile(x, y);
                }
            }
            world.SetTile(leftWallX + 2, cavTop + 1, TileID.Torches, active: true, frameX: 0, frameY: 0);
            // Return platform shaft up to surface on x = rightWallX + 1
            for (int y = groundY; y < cavBot; y++)
            {
                world.ClearTile(rightWallX + 1, y);
                if ((y - groundY) % 3 == 0)
                    world.SetTile(rightWallX + 1, y, TileID.Platforms, active: true, frameX: 0, frameY: 0);
            }
        }

        private static void BuildWoodenHouse(WorldMap world, int leftX, int groundY, int innerWidth, int innerHeight, bool includeTorch)
        {
            int rightX = leftX + innerWidth + 1;
            int roofY = groundY - innerHeight - 1;

            for (int x = leftX; x <= rightX; x++)
            {
                world.SetTile(x, groundY, TileID.WoodBlock, active: true);
                world.SetTile(x, roofY, TileID.WoodBlock, active: true);
            }
            for (int y = roofY + 1; y < groundY; y++)
            {
                world.SetTile(leftX, y, TileID.WoodBlock, active: true);
                world.SetTile(rightX, y, TileID.WoodBlock, active: true);
                for (int x = leftX + 1; x < rightX; x++)
                {
                    world.ClearTile(x, y);
                    int idx = world.Index(x, y);
                    world.WallType[idx] = WallID.Wood;
                }
            }

            // Left & right doors (3 tiles tall: groundY - 3 .. groundY - 1)
            for (int dy = 0; dy < 3; dy++)
            {
                world.SetTile(leftX, groundY - 3 + dy, TileID.ClosedDoor, active: true, frameX: 0, frameY: (short)(dy * 18));
                world.SetTile(rightX, groundY - 3 + dy, TileID.ClosedDoor, active: true, frameX: 0, frameY: (short)(dy * 18));
            }

            // WorkBench (2x1) + Chair (1x2)
            world.SetTile(leftX + 3, groundY - 1, TileID.WorkBenches, active: true, frameX: 0, frameY: 0);
            world.SetTile(leftX + 4, groundY - 1, TileID.WorkBenches, active: true, frameX: 18, frameY: 0);
            world.SetTile(leftX + 6, groundY - 2, TileID.Chairs, active: true, frameX: 0, frameY: 0);
            world.SetTile(leftX + 6, groundY - 1, TileID.Chairs, active: true, frameX: 0, frameY: 18);

            if (includeTorch)
                world.SetTile(leftX + 8, groundY - 4, TileID.Torches, active: true, frameX: 0, frameY: 0);
        }

        private static void PlaceMultiTile(WorldMap world, int topLeftX, int topLeftY, ushort tileId, int tw, int th, int fxBase, int fyBase)
        {
            for (int dx = 0; dx < tw; dx++)
                for (int dy = 0; dy < th; dy++)
                    if (world.InBounds(topLeftX + dx, topLeftY + dy))
                        world.SetTile(topLeftX + dx, topLeftY + dy, tileId, active: true, frameX: (short)(fxBase + dx * 18), frameY: (short)(fyBase + dy * 18));
        }
    }
}
