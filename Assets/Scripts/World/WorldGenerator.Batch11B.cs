using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pass 101: SettleLiquidsPart2AndNotTheBees (0x197d870)
        private static void PassSettleLiquidsPart2AndNotTheBees(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            SettleGenerationLiquids(context);
        }

        // 1:1 Pass 102: CactusPalmTreesAndCoral (0x197dce4)
        private static void PassCactusPalmTreesAndCoral(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed) return;
            var world = context.World;
            var rng = context.Random;
            int step = context.RemixWorldGen ? 2 : 8;
            int leftMax = rng.Next(3, 13);
            int rightMax = rng.Next(3, 13);
            _ = rng.Next(2, 6);
            _ = rng.Next(2, 6);

            for (int n = 0; n < 3; n++)
            {
                int minX = n == 1 ? 400 : (n == 2 ? Math.Max(5, world.Width - 380) : 5);
                int maxX = n == 1 ? Math.Max(401, world.Width - 400) : (n == 2 ? world.Width - 5 : Math.Min(380, world.Width - 5));
                bool desert = n == 1;
                int chance = n == 1 ? step : (n == 2 ? rightMax : leftMax);
                int maxY = context.RemixWorldGen ? Math.Max(10, world.Height - 50) : context.WorldSurface + 1;

                for (int x = minX; x < maxX; x++)
                {
                    if (rng.Next(chance) != 0) continue;
                    for (int y = 5; y < maxY; y++)
                    {
                        if (!world.IsActive(x, y) || world.GetTileType(x, y) != TileID.Sand) continue;
                        if (context.DungeonAccess?.BlocksSurfaceVegetation(x, y) == true) continue;
                        if (!world.IsActive(x, y - 1) && world.GetWallType(x, y - 1) == 0)
                        {
                            if (!desert && world.Liquid[world.Index(x, y - 2)] == 255)
                            {
                                world.SetTile(x, y - 1, rng.Next(2) == 0 ? TileID.Coral : (ushort)324);
                                break;
                            }
                            else if (world.Liquid[world.Index(x, y - 1)] == 0)
                            {
                                bool nearOasisWater = false;
                                if (desert)
                                {
                                    for (int wx = x - 12; wx <= x + 12 && !nearOasisWater; wx += 2)
                                        for (int wy = y - 2; wy <= y + 4 && !nearOasisWater; wy += 2)
                                            if (world.InBounds(wx, wy) && world.Liquid[world.Index(wx, wy)] >= 128 && world.LiquidType[world.Index(wx, wy)] == 0)
                                                nearOasisWater = true;
                                }

                                if ((!desert || nearOasisWater) && rng.Next(2) == 0)
                                {
                                    int h = rng.Next(6, 13);
                                    bool clear = y - h > 5;
                                    for (int dy = 1; dy <= h && clear; dy++)
                                        if (world.IsActive(x, y - dy) || world.Liquid[world.Index(x, y - dy)] > 0) clear = false;
                                    if (clear)
                                    {
                                        for (int dy = 1; dy <= h; dy++)
                                            world.SetTile(x, y - dy, TileID.PalmTree);
                                        break;
                                    }
                                }
                                else if (desert && rng.Next(3) == 0)
                                {
                                    int h = rng.Next(4, 9);
                                    bool clear = y - h > 5;
                                    for (int dy = 1; dy <= h && clear; dy++)
                                        if (world.IsActive(x, y - dy) || world.Liquid[world.Index(x, y - dy)] > 0) clear = false;
                                    if (clear)
                                    {
                                        for (int dy = 1; dy <= h; dy++)
                                            world.SetTile(x, y - dy, TileID.Cactus);

                                        // Grow classic left / right cactus arms on stalks
                                        if (h >= 3 && rng.Next(6) != 0)
                                        {
                                            int armBaseMax = Math.Max(2, h - 1);
                                            int leftY = y - rng.Next(2, armBaseMax + 1);
                                            int leftH = rng.Next(1, 4);
                                            if (world.InWorld(x - 1, leftY - leftH, 4) && !world.IsActive(x - 1, leftY + 1))
                                            {
                                                bool armClear = true;
                                                for (int ay = 0; ay < leftH && armClear; ay++)
                                                    if (world.IsActive(x - 1, leftY - ay)) armClear = false;
                                                if (armClear)
                                                    for (int ay = 0; ay < leftH; ay++)
                                                        world.SetTile(x - 1, leftY - ay, TileID.Cactus);
                                            }
                                        }
                                        if (h >= 3 && rng.Next(5) != 0)
                                        {
                                            int armBaseMax = Math.Max(2, h - 1);
                                            int rightY = y - rng.Next(2, armBaseMax + 1);
                                            int rightH = rng.Next(1, 4);
                                            if (world.InWorld(x + 1, rightY - rightH, 4) && !world.IsActive(x + 1, rightY + 1))
                                            {
                                                bool armClear = true;
                                                for (int ay = 0; ay < rightH && armClear; ay++)
                                                    if (world.IsActive(x + 1, rightY - ay)) armClear = false;
                                                if (armClear)
                                                    for (int ay = 0; ay < rightH; ay++)
                                                        world.SetTile(x + 1, rightY - ay, TileID.Cactus);
                                            }
                                        }
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        // 1:1 Pass 103: TileCleanup (0x197f5ec)
        private static void PassTileCleanup(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            for (int k = 40; k < world.Width - 40; k++)
            {
                for (int l = 40; l < world.Height - 40; l++)
                {
                    int idx = world.Index(k, l);
                    if (world.WallType[idx] == 13 || world.WallType[idx] == 14 || world.WallType[idx] == 87)
                        world.Liquid[idx] = 0;

                    if (world.IsActive(k, l) && world.TileType[idx] == 162 && world.Liquid[world.Index(k, l + 1)] == 0)
                    {
                        ushort aboveT = world.IsActive(k, l - 1) ? world.GetTileType(k, l - 1) : (ushort)0;
                        if (aboveT != TileID.Containers && aboveT != TileID.Containers2 && aboveT != TileID.DemonAltar && aboveT != TileID.LihzahrdAltar && aboveT != TileID.Heart)
                            world.ClearTile(k, l);
                    }

                    if (!world.IsActive(k, l) && world.IsActive(k, l - 1) && SolidTile(world, k, l - 1) && l >= context.WorldSurface)
                    {
                        int d = rng.Next(3, 11);
                        int c = 3;
                        for (int m = l + 1; m <= l + d && m < world.Height - 5; m++)
                        {
                            if (world.Liquid[world.Index(k, m)] >= 200 && rng.Next(c) <= 1)
                            {
                                ushort drip = world.LiquidType[world.Index(k, m)] == 1 ? (ushort)374 : (world.LiquidType[world.Index(k, m)] == 2 ? (ushort)375 : (ushort)373);
                                world.SetTile(k, l, drip);
                                break;
                            }
                            c += 3;
                        }
                    }
                }
            }
            CleanupGeneratedTiles(context);
        }

        // 1:1 Pass 104: LihzahrdAltar (0x1981e0c)
        private static void PassLihzahrdAltar(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.LAltarX <= 5 || context.LAltarY <= 5) return;
            var world = context.World;
            int ax = context.LAltarX, ay = context.LAltarY;
            if (!world.InWorld(ax, ay, 5)) return;
            for (int i = 0; i < 3; i++)
                world.SetTile(ax + i, ay + 2, TileID.LihzahrdBrick);
            PlaceMultiTile(world, ax, ay, TileID.LihzahrdAltar, 3, 2, 0, 0);
        }

        // 1:1 Pass 105: MicroBiomes (0x1982314)
        private static void PassMicroBiomes(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            // Core vanilla MicroBiomes: Minecart Tracks, Enchanted Sword Shrines, Dead Man's Chests
            GenerateVanillaMicroBiomes(context);

            // ThinIce patches
            int thinIceCount = Math.Max(2, world.Width / 420);
            for (int i = 0; i < thinIceCount; i++)
            {
                int x = rng.Next(50, Math.Max(51, world.Width - 50));
                int y = context.WorldSurface + rng.Next(50, 100);
                if (world.InWorld(x, y, 10) && world.IsActive(x, y) && world.GetTileType(x, y) == TileID.IceBlock)
                    world.SetTile(x, y, 162);
            }
        }

        // 1:1 Pass 106: LilypadsCattailsBambooAndSeaweed (0x1984370)
        private static void PassLilypadsCattailsBambooAndSeaweed(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int maxY = context.RemixWorldGen ? Math.Max(20, world.Height - 200) : context.WorldSurface;

            for (int i = 20; i < world.Width - 20; i++)
            {
                bool ocean = i < context.OceanWidth || i >= world.Width - context.OceanWidth;
                for (int j = 5; j < maxY; j++)
                {
                    int idx = world.Index(i, j);
                    if (world.Liquid[idx] == 0 || world.LiquidType[idx] != 0) continue;

                    if (!world.IsActive(i, j) && world.Liquid[world.Index(i, j - 1)] == 0)
                    {
                        if (!ocean && rng.Next(10) == 0)
                        {
                            world.SetTile(i, j, 518); // Lily Pad
                        }
                        else if (!ocean && rng.Next(16) == 0 && j + 2 < world.Height && world.IsActive(i, j + 1))
                        {
                            ushort gt = world.GetTileType(i, j + 1);
                            if (gt == TileID.Grass || gt == TileID.JungleGrass || gt == TileID.Sand)
                            {
                                world.SetTile(i, j, 519); // Cattail
                                if (!world.IsActive(i, j - 1)) world.SetTile(i, j - 1, 519);
                            }
                        }
                    }

                    // Jungle Bamboo (571) on submerged JungleGrass
                    if (!ocean && !world.IsActive(i, j) && world.IsActive(i, j + 1) && world.GetTileType(i, j + 1) == TileID.JungleGrass && rng.Next(8) == 0)
                    {
                        int h = rng.Next(3, 8);
                        for (int dy = 0; dy < h && j - dy > 5 && !world.IsActive(i, j - dy); dy++)
                            world.SetTile(i, j - dy, 571); // Bamboo
                    }

                    // Ocean Seaweed (529) on underwater Ocean Sand
                    if (ocean && !world.IsActive(i, j) && world.IsActive(i, j + 1) && world.GetTileType(i, j + 1) == TileID.Sand && rng.Next(12) == 0)
                    {
                        int h = rng.Next(2, 6);
                        for (int dy = 0; dy < h && j - dy > 5 && !world.IsActive(i, j - dy) && world.Liquid[world.Index(i, j - dy)] > 0; dy++)
                            world.SetTile(i, j - dy, 529); // Seaweed
                    }
                }
            }
        }

        // 1:1 Pass 107: SpeleothemsAndGemTrees (0x1984dd4)
        private static void PassSpeleothemsAndGemTrees(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            for (int i = 20; i < world.Width - 20; i++)
            {
                for (int j = context.WorldSurface; j < world.Height - 20; j++)
                {
                    if (world.Liquid[world.Index(i, j - 1)] == 0 && rng.Next(5) == 0)
                    {
                        int r = rng.Next(7);
                        if (world.IsActive(i, j) && !world.IsActive(i, j - 1) && world.GetTileType(i, j) == TileID.Stone && rng.Next(100) == 0)
                            WorldEvolution.TryGrowTree(world, i, j - 1, rng, (ushort)(TileID.TreeTopaz + r));
                    }
                    if (!OceanDepths(world, i, j) && !world.IsActive(i, j) && rng.Next(5) == 0)
                    {
                        if (world.IsActive(i, j - 1) && world.GetTileType(i, j - 1) == TileID.Stone && rng.Next(20) == 0)
                            world.SetTile(i, j, 165); // Stalactite
                    }
                }
            }
        }

        // 1:1 Pass 108: BrokenTrapCleanup (0x1986394 -> WorldGen.ClearBrokenTraps)
        private static void PassBrokenTrapCleanup(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            ClearBrokenTraps(context.World);
        }

        private static bool HasAnyWire(WorldMap world, int x, int y) =>
            world.HasWire(x, y, 1) || world.HasWire(x, y, 2) || world.HasWire(x, y, 3) || world.HasWire(x, y, 4);

        private static void ClearBrokenTraps(WorldMap world)
        {
            for (int x = 2; x < world.Width - 2; x++)
            {
                for (int y = 2; y < world.Height - 2; y++)
                {
                    if (!world.IsActive(x, y)) continue;
                    ushort t = world.GetTileType(x, y);

                    // Pressure plates must sit on a full solid floor and be connected to at least one wire.
                    if (t == TileID.PressurePlates)
                    {
                        if (!IsFullSolidSupport(world, x, y + 1, rejectCracked: true) || !HasAnyWire(world, x, y))
                            world.ClearTile(x, y);
                        continue;
                    }

                    // Boulders (2x2) must be intact and resting on solid ground.
                    if (t == TileID.Boulder)
                    {
                        int idx = world.Index(x, y);
                        int ox = x - (world.FrameX[idx] >= 0 ? (world.FrameX[idx] % 36) / 18 : 0);
                        int oy = y - (world.FrameY[idx] >= 0 ? (world.FrameY[idx] % 36) / 18 : 0);
                        if (!IsIntactMultiTile(world, ox, oy, 2, 2, TileID.Boulder) ||
                            !HasSolidRowSupport(world, ox, oy + 2, 2, rejectCracked: true))
                        {
                            ClearMatchingArea(world, ox, oy, 2, 2, TileID.Boulder);
                        }
                        continue;
                    }

                    // Dart/SuperDart/Flame/SpikyBall traps left unwired by later carvings.
                    if (t == TileID.Traps && !HasAnyWire(world, x, y))
                    {
                        world.ClearTile(x, y);
                        continue;
                    }

                    // Geyser traps must be anchored to solid floor or ceiling.
                    if (t == TileID.GeyserTrap)
                    {
                        bool anchored = IsFullSolidSupport(world, x, y + 1) || IsFullSolidSupport(world, x, y - 1);
                        if (!anchored) world.ClearTile(x, y);
                    }
                }
            }
        }

        // 1:1 Pass 109: FinalCleanup (0x19866d0 -> FillWallHolesInArea + liquid/tile finalization)
        private static void PassFinalCleanup(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            for (int i = 0; i < world.Width; i++)
            {
                for (int j = 0; j < world.Height; j++)
                {
                    int idx = world.Index(i, j);
                    ushort w = world.WallType[idx];
                    if (IsDungeonWall(w))
                    {
                        world.LiquidType[idx] = 0;
                        if ((world.Flags[idx] & 1) != 0 && world.TileType[idx] == 374)
                            world.TileType[idx] = 373;
                    }
                    if (w == WallID.LihzahrdBrickUnsafe)
                        world.Liquid[idx] = 0;
                }
            }

            // Fill stray 1-tile background wall holes inside underground Dungeon & Temple interiors (vanilla FillWallHolesInArea).
            int holeMinY = Math.Max(10, context.WorldSurface + 6);
            for (int x = 10; x < world.Width - 10; x++)
            {
                for (int y = holeMinY; y < world.Height - 10; y++)
                {
                    if (world.GetWallType(x, y) != 0) continue;
                    ushort wl = world.GetWallType(x - 1, y);
                    ushort wr = world.GetWallType(x + 1, y);
                    ushort wu = world.GetWallType(x, y - 1);
                    ushort wd = world.GetWallType(x, y + 1);
                    ushort candidate = wl != 0 ? wl : (wr != 0 ? wr : (wu != 0 ? wu : wd));
                    if (candidate == 0 || (!IsDungeonWall(candidate) && candidate != WallID.LihzahrdBrickUnsafe))
                        continue;
                    int matches = (wl == candidate ? 1 : 0) + (wr == candidate ? 1 : 0) +
                                  (wu == candidate ? 1 : 0) + (wd == candidate ? 1 : 0);
                    if (matches >= 3)
                        world.SetWall(x, y, candidate);
                }
            }

            int pooCount = world.Width >= 8000 ? 9 : (world.Width >= 6000 ? 6 : 3);
            if (context.TenthAnniversaryWorldGen) pooCount *= 5;
            int placed = 0, guard = 3000;
            while (placed < pooCount && --guard > 0)
            {
                int x = rng.Next(50, Math.Max(51, world.Width - 50));
                int y = rng.Next(50, Math.Max(55, world.Height - 200));
                if (world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Dirt)
                {
                    world.SetTile(x, y, 668);
                    placed++;
                }
            }

            context.DungeonAccess?.ClearSurfaceEntranceObstructions(world);
            context.TempleEntrance?.ClearDoorVestibule(world);
            RunVanillaTileIntegrityCleanup(world);
            FinalizeWorld(context);
        }
    }
}
