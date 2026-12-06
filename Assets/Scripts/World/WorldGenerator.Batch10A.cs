using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pass 071: CaveWallsInEnclosedSpaces (0x1959c94)
        private static void PassCaveWallsInEnclosedSpaces(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int minY = context.RemixWorldGen ? context.WorldSurface + 25 : (int)(context.WorldSurface + context.RockLayer) / 2;
            int maxY = context.RemixWorldGen ? (int)context.RockLayer : Math.Max(minY + 10, world.Height - 220);

            int count = (int)(world.Width * 0.04);
            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(200, Math.Max(201, world.Width - 200));
                int y = rng.Next(minY, maxY);
                if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && world.GetWallType(x, y) == 0 && !IsInsideMushroomBiome(context, x, y))
                {
                    int wType = rng.Next(2) == 0 ? 59 : 61;
                    if (y > context.LavaLine) wType = 79;
                    for (int dx = -3; dx <= 3; dx++)
                        for (int dy = -3; dy <= 3; dy++)
                            if (world.InWorld(x + dx, y + dy, 2) && world.GetWallType(x + dx, y + dy) == 0)
                                world.SetWall(x + dx, y + dy, (ushort)wType);
                }
            }

            int count2 = (int)(world.Width * 0.02);
            for (int k = 0; k < count2; k++)
            {
                int x = rng.Next(200, Math.Max(201, world.Width - 200));
                int y = rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 10, context.LavaLine));
                if (world.InWorld(x, y, 5) && world.GetWallType(x, y) == 64 && !world.IsActive(x, y))
                    world.SetWall(x, y, 15);
            }
        }

        // 1:1 Pass 072: UndergroundJungleTrees (0x195ac8c)
        private static void PassUndergroundJungleTrees(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int cooldown = 0;
            for (int i = 5; i < world.Width - 5; i++)
            {
                if (cooldown > 0) { cooldown--; continue; }
                for (int j = Math.Max(5, context.WorldSurface - 1); j < Math.Max(10, world.Height - 350); j++)
                {
                    if ((rng.Next(10) == 0 || context.DrunkWorldGen) &&
                        world.IsActive(i, j) && world.GetTileType(i, j) == TileID.JungleGrass &&
                        context.DungeonAccess?.BlocksSurfaceVegetation(i, j) != true &&
                        !world.IsActive(i, j - 1) && world.Liquid[world.Index(i, j - 1)] == 0)
                    {
                        if (WorldEvolution.TryGrowTree(world, i, j - 1, rng))
                        {
                            cooldown = rng.Next(4, 9);
                            break;
                        }
                    }
                }
            }
        }

        // 1:1 Pass 073: FloatingIslandHouses (0x195af34)
        private static void PassFloatingIslandHouses(WorldGenerationContext context)
        {
            var world = context.World;
            int[] skyLoot = { ItemID.Starfury, ItemID.LuckyHorseshoe, ItemID.ShinyRedBalloon };
            for (int i = 0; i < context.NumIslandHouses; i++)
            {
                if (context.SkyLake[i]) continue;
                int cx = context.FloatingIslandHouseX[i];
                int cy = context.FloatingIslandHouseY[i];
                if (!world.InWorld(cx, cy, 10)) continue;
                BuildHouseBox(world, cx - 5, cy - 6, 11, 6, TileID.Sunplate, WallID.DiscWall);
                int chestX = cx - 1;
                int chestY = cy - 3;
                PlaceMultiTile(world, chestX, chestY, TileID.Containers, 2, 2, 13 * 36, 0);
                var chest = world.GetOrCreateChest(chestX, chestY);
                chest.Name = "天域箱";
                chest.AddItem(skyLoot[i % skyLoot.Length], 1, 0, null);
                chest.AddItem(ItemID.GoldCoin, 2, 0, null);
                chest.AddItem(ItemID.HealingPotion, 3, 0, null);
            }
        }

        // 1:1 Pass 074: QuickCleanup (0x195b0f8)
        private static void PassQuickCleanup(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            for (int i = 20; i < world.Width - 20; i++)
            {
                for (int j = 20; j < world.Height - 20; j++)
                {
                    int idx = world.Index(i, j);
                    if (OceanDepths(world, i, j) && world.Liquid[idx] > 0 && world.LiquidType[idx] != 0)
                        world.LiquidType[idx] = 0;

                    if (j < context.WorldSurface && OceanDepths(world, i, j) && !context.RoundLandmassesSecretSeed &&
                        world.IsActive(i, j) && world.GetTileType(i, j) == TileID.Sand)
                    {
                        int num = rng.Next(4, 7);
                        bool ok = true;
                        for (int k = j + 1; k < j + num && k < world.Height - 5; k++)
                        {
                            ushort kt = world.GetTileType(i, k);
                            if (world.IsActive(i, k) && (kt == 397 || kt == 53)) { ok = false; break; }
                        }
                        if (ok && j + num < world.Height - 5 &&
                            (!world.IsActive(i, j + 2) || (world.GetTileType(i, j + 2) != 397 && world.GetTileType(i, j + 2) != 53 && world.GetTileType(i, j + 2) != 495)) &&
                            (!world.IsActive(i, j + 3) || (world.GetTileType(i, j + 3) != 397 && world.GetTileType(i, j + 3) != 53 && world.GetTileType(i, j + 3) != 495)))
                        {
                            for (int k = j + 1; k < j + num; k++)
                            {
                                ushort kt = world.GetTileType(i, k);
                                if (world.IsActive(i, k) && (kt == TileID.Containers || kt == TileID.Containers2 || kt == TileID.DemonAltar || kt == TileID.LihzahrdAltar || kt == TileID.Heart))
                                    continue;
                                world.SetTile(i, k, TileID.Dirt);
                            }
                        }
                    }

                    ushort wall = world.WallType[idx];
                    if (wall != WallID.Sandstone && wall != WallID.HardenedSand)
                        continue;

                    ushort tile = world.TileType[idx];
                    if (tile == TileID.Mud || tile == TileID.Silt || tile == TileID.Slush ||
                        tile == TileID.Granite || tile == TileID.Marble)
                        world.TileType[idx] = TileID.HardenedSand;

                    if (context.DualDungeonsSecretSeed)
                        continue;

                    if (j <= context.RockLayer)
                    {
                        world.Liquid[idx] = 0;
                    }
                    else if (world.Liquid[idx] > 0)
                    {
                        world.Liquid[idx] = 255;
                        world.LiquidType[idx] = 1;
                    }
                }
            }
        }

        // 1:1 Pass 075: PotsGraveyardsAndBoulderPiles (0x195ce90)
        private static void PassPotsGraveyardsAndBoulderPiles(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            double count = world.Width * (double)world.Height * 0.0008;

            for (int n = 0; n < count; n++)
            {
                bool placed = false;
                for (int tries = 0; tries < 200 && !placed; tries++)
                {
                    int y = rng.Next((int)context.WorldSurfaceHigh, Math.Max((int)context.WorldSurfaceHigh + 10, world.Height - 10));
                    if ((double)n / count > 0.93) y = Math.Max(20, world.Height - 150);
                    else if ((double)n / count > 0.75) y = (int)context.WorldSurfaceLow;

                    int x = rng.Next(20, Math.Max(21, world.Width - 20));
                    while (y < world.Height - 20 && !world.IsActive(x, y + 1)) y++;
                    if (y < world.Height - 20 && world.InWorld(x, y, 5) &&
                        (y >= context.WorldSurface || world.GetWallType(x, y) != 0) &&
                        !world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                        !world.IsActive(x, y - 1) && !world.IsActive(x + 1, y - 1) &&
                        CanStandOnSolid(world, x, y + 1, 2) &&
                        !world.IsHalfBrick(x, y + 1) && !world.IsHalfBrick(x + 1, y + 1) &&
                        world.GetSlope(x, y + 1) == 0 && world.GetSlope(x + 1, y + 1) == 0 &&
                        !DungeonHabitat.IsCrackedBrick(world, x, y + 1) && !DungeonHabitat.IsCrackedBrick(world, x + 1, y + 1) &&
                        world.GetTileType(x, y + 1) != TileID.Spikes && world.GetTileType(x + 1, y + 1) != TileID.Spikes &&
                        context.DungeonAccess?.Intersects(world, x, y - 1, 2, 3) != true &&
                        world.Liquid[world.Index(x, y)] == 0 && world.Liquid[world.Index(x + 1, y)] == 0 &&
                        !OceanDepths(world, x, y))
                    {
                        ushort floorType = world.GetTileType(x, y + 1);
                        ushort bgWall = world.GetWallType(x, y);
                        int col = rng.Next(0, 3); // Tiles_28.png has 3 columns (0, 36, 72)
                        int row;
                        if (IsDungeonWall(bgWall) || DungeonHabitat.IsDungeonBrick(floorType))
                            row = rng.Next(10, 13); // Dungeon skull pots
                        else if (y > world.Height - 200 || floorType == TileID.Ash || floorType == TileID.ObsidianBrick || floorType == TileID.HellstoneBrick)
                            row = rng.Next(13, 16); // Underworld pots
                        else if (floorType == TileID.IceBlock || floorType == TileID.SnowBlock || floorType == TileID.Slush)
                            row = rng.Next(4, 7);   // Tundra pots
                        else if (floorType == TileID.JungleGrass || floorType == TileID.Mud)
                            row = rng.Next(7, 10);  // Jungle pots
                        else
                            row = rng.Next(0, 4);   // Standard cave/forest clay pots
                        PlaceMultiTile(world, x, y - 1, TileID.Pots, 2, 2, col * 36, row * 36);
                        placed = true;
                    }
                }
            }

            // Ensure every Glowing Mushroom biome gets natural cavern pots scattered on its terraces
            for (int m = 0; m < context.NumMushroomBiomes; m++)
            {
                var center = context.MushroomBiomesPosition[m];
                int target = rng.Next(4, 8);
                int done = 0;
                for (int tries = 0; tries < 240 && done < target; tries++)
                {
                    int x = center.X + rng.Next(-60, 61);
                    int y = center.Y + rng.Next(-24, 25);
                    if (!world.InWorld(x, y, 6) || world.IsActive(x, y)) continue;
                    int drop = 0;
                    while (drop < 18 && y < world.Height - 25 && !world.IsActive(x, y + 1)) { y++; drop++; }
                    if (!world.InWorld(x, y, 6) || !CanStandOnSolid(world, x, y + 1, 2)) continue;
                    if (world.GetTileType(x, y + 1) != TileID.MushroomGrass) continue;
                    if (world.IsActive(x, y) || world.IsActive(x + 1, y) ||
                        world.IsActive(x, y - 1) || world.IsActive(x + 1, y - 1)) continue;
                    if (world.IsHalfBrick(x, y + 1) || world.IsHalfBrick(x + 1, y + 1) ||
                        world.GetSlope(x, y + 1) != 0 || world.GetSlope(x + 1, y + 1) != 0) continue;
                    if (world.Liquid[world.Index(x, y)] > 0 || world.Liquid[world.Index(x + 1, y)] > 0) continue;

                    int col = rng.Next(0, 3);
                    int row = rng.Next(0, 4);
                    PlaceMultiTile(world, x, y - 1, TileID.Pots, 2, 2, col * 36, row * 36);
                    done++;
                }
            }
        }

        // 1:1 Pass 076: Hellforges (0x195ea40)
        private static void PassHellforges(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.World.Width < 200) return;
            var world = context.World;
            var rng = context.Random;
            int num = rng.Next(Math.Max(1, world.Width / 840), Math.Max(2, world.Width / 420));
            for (int i = 0; i < num; i++)
            {
                for (int j = 0; j < 10000; j++)
                {
                    int x = rng.Next(10, world.Width - 10);
                    int y = rng.Next(Math.Max(10, world.Height - 250), Math.Max(20, world.Height - 30));
                    ushort wall = world.GetWallType(x, y);
                    if (wall == 13 || wall == 14)
                    {
                        while (!world.IsActive(x, y) && y < world.Height - 20) y++;
                        y--;
                        if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && !world.IsActive(x + 1, y) && !world.IsActive(x + 2, y) &&
                            CanStandOnSolid(world, x, y + 1, 3))
                        {
                            PlaceMultiTile(world, x, y - 1, TileID.Hellforge, 3, 2, 0, 0);
                            break;
                        }
                    }
                }
            }
        }

        // 1:1 Pass 077: SpreadingGrassOnSurfaceSunflowersEvilsOnSurfaceAndLavaCleanup (0x195f09c)
        private static void PassSpreadingGrassOnSurfaceSunflowersEvilsOnSurfaceAndLavaCleanup(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            // Spread surface grass on exposed Dirt / Mud across the world surface (vanilla 077)
            PassSurfaceGrass(world, context.Terrain);
            int surfMaxY = Math.Min(world.Height - 10, context.WorldSurface + 15);
            for (int x = 10; x < world.Width - 10; x++)
            {
                for (int y = 5; y <= surfMaxY; y++)
                {
                    if (!world.IsActive(x, y)) continue;
                    ushort t = world.GetTileType(x, y);
                    if (t == TileID.Dirt && !world.IsActive(x, y - 1) && world.Liquid[world.Index(x, y - 1)] < 200)
                    {
                        ushort grassType = TileID.Grass;
                        ushort below = world.IsActive(x, y + 1) ? world.GetTileType(x, y + 1) : (ushort)0;
                        ushort left = world.IsActive(x - 1, y) ? world.GetTileType(x - 1, y) : (ushort)0;
                        ushort right = world.IsActive(x + 1, y) ? world.GetTileType(x + 1, y) : (ushort)0;
                        if (below == TileID.Ebonstone || left == TileID.CorruptGrass || right == TileID.CorruptGrass)
                            grassType = TileID.CorruptGrass;
                        else if (below == TileID.Crimstone || left == TileID.CrimsonGrass || right == TileID.CrimsonGrass)
                            grassType = TileID.CrimsonGrass;
                        world.SetTile(x, y, grassType);
                    }
                    else if (t == TileID.Mud && !world.IsActive(x, y - 1) && y < context.WorldSurface)
                    {
                        world.SetTile(x, y, TileID.JungleGrass);
                    }
                }
            }

            if (context.NotTheBeesWorldGen || context.RemixWorldGen || context.TenthAnniversaryWorldGen)
            {
                for (int i = 50; i < world.Width - 50; i++)
                {
                    for (int j = 50; j <= context.WorldSurface && j < world.Height - 10; j++)
                    {
                        if (world.IsActive(i, j) && world.GetTileType(i, j) == TileID.JungleGrass)
                        {
                            for (int k = i - 1; k <= i + 1; k++)
                                for (int l = j - 1; l <= j + 1; l++)
                                    if (world.IsActive(k, l) && world.GetTileType(k, l) == TileID.Dirt)
                                        world.SetTile(k, l, world.IsActive(k, l - 1) ? TileID.Mud : TileID.JungleGrass);
                        }
                    }
                }
            }

            if (context.RemixWorldGen)
            {
                for (int x = 5; x < world.Width - 5; x++)
                    for (int y = Math.Max(5, context.RemixSurfaceLayerLow + rng.Next(-1, 2)); y < Math.Min(world.Height - 5, context.RemixSurfaceLayerHigh); y++)
                        if (world.GetTileType(x, y) == TileID.Dirt && world.IsActive(x, y) && !world.IsActive(x, y - 1))
                            world.SetTile(x, y, TileID.Grass);
            }
        }

        // 1:1 Pass 078: SurfaceOreAndStone (0x196155c)
        private static void PassSurfaceOreAndStone(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.World.Width < 420) return;
            var world = context.World;
            var rng = context.Random;

            int oreCount = rng.Next(1, Math.Max(2, world.Width * 5 / 4200));
            for (int i = 0; i < oreCount; i++)
            {
                int x = rng.Next(context.OceanWidth, Math.Max(context.OceanWidth + 10, world.Width - context.OceanWidth));
                int y = rng.Next((int)context.WorldSurfaceLow, Math.Max((int)context.WorldSurfaceLow + 5, (int)context.WorldSurfaceHigh));
                if (world.InWorld(x, y, 10) && world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Dirt)
                    TileRunner(context, x, y, rng.Next(3, 6), rng.Next(5, 10), context.CopperTile);
            }

            int stoneCount = rng.Next(1, Math.Max(2, world.Width * 7 / 4200));
            for (int k = 0; k < stoneCount; k++)
            {
                int x = rng.Next(context.OceanWidth, Math.Max(context.OceanWidth + 10, world.Width - context.OceanWidth));
                int y = rng.Next((int)context.WorldSurfaceLow, Math.Max((int)context.WorldSurfaceLow + 5, (int)context.WorldSurfaceHigh));
                if (world.InWorld(x, y, 10) && world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Dirt)
                    TileRunner(context, x, y, rng.Next(3, 6), rng.Next(5, 10), TileID.Stone);
            }
        }

        // 1:1 Pass 079: FallenLogsAndWaterFeatures (0x1961eb8)
        private static void PassFallenLogsAndWaterFeatures(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed) return;
            var world = context.World;
            var rng = context.Random;

            int num = world.Width / 2100 + rng.Next(context.RemixWorldGen ? 0 : -1, 2);
            int minX = context.OceanWidth + 20;
            if (minX >= world.Width - minX) return;

            for (int i = 0; i < num; i++)
            {
                int tries = 5000;
                while (tries-- > 0)
                {
                    int x = rng.Next(minX, world.Width - minX);
                    int y = rng.Next(10, Math.Max(15, context.WorldSurface));
                    if (!world.InWorld(x, y, 15) || world.IsActive(x, y) || world.GetWallType(x, y) != 0) continue;
                    while (!world.IsActive(x, y) && world.GetWallType(x, y) == 0 && y <= context.WorldSurface) y++;
                    if (y > context.WorldSurface - 10) continue;

                    if (world.GetTileType(x, y) == TileID.Grass && world.GetTileType(x - 1, y) == TileID.Grass && world.GetTileType(x + 1, y) == TileID.Grass &&
                        !world.IsActive(x, y - 1) && !world.IsActive(x + 1, y - 1) && !world.IsActive(x + 2, y - 1) &&
                        CanStandOnSolid(world, x, y, 3))
                    {
                        PlaceMultiTile(world, x, y - 2, 488, 3, 2, 0, 0);
                        if (rng.Next(2) == 0) { context.LogX = x; context.LogY = y - 1; }
                        break;
                    }
                }
            }
        }

        // 1:1 Pass 080: Traps (0x19639d4)
        private static void PassTraps(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            int minY = Math.Max(20, context.WorldSurface + 20);
            int maxY = Math.Max(minY + 20, world.Height - 210);
            int scale = Math.Max(1, world.Width / 4200);
            int trapBudget = (int)(world.Width * 0.035);
            if (context.NoTrapsWorldGen) trapBudget *= 5;
            else if (context.GetGoodWorldGen) trapBudget *= 2;

            for (int i = 0; i < trapBudget; i++)
            {
                int x = rng.Next(60, Math.Max(61, world.Width - 60));
                int y = rng.Next(minY, maxY);
                if (!world.InWorld(x, y, 12) || OceanDepths(world, x, y)) continue;
                ushort wall = world.GetWallType(x, y);
                if (IsDungeonWall(wall) || wall == WallID.LihzahrdBrickUnsafe) continue;

                // Find floor for pressure plate
                int py = y;
                while (py < maxY && !world.IsActive(x, py + 1)) py++;
                if (py >= maxY || world.IsActive(x, py) || !SolidTile(world, x, py + 1)) continue;
                ushort floorT = world.GetTileType(x, py + 1);
                if (floorT == TileID.Containers || floorT == TileID.Containers2 || floorT == 162) continue;

                int kind = rng.Next(10);
                if (kind < 6)
                {
                    // Dart Trap (137) + Pressure Plate (135) + Red Wire
                    int dir = rng.Next(2) == 0 ? -1 : 1;
                    int dist = rng.Next(4, 10);
                    int tx = x + dir * dist;
                    int ty = py - rng.Next(0, 2);
                    if (!world.InWorld(tx, ty, 6) || !SolidTile(world, tx, ty)) continue;
                    if (context.DungeonShelfSupports.Contains(world.Index(tx, ty))) continue;
                    ushort existing = world.GetTileType(tx, ty);
                    if (IsDungeonBrick(existing) || IsDungeonWall(world.GetWallType(tx, ty))) continue;
                    if (existing == TileID.Containers || existing == TileID.Containers2 || existing == TileID.DemonAltar || existing == TileID.LihzahrdAltar || existing == TileID.Heart)
                        continue;
                    if (world.IsActive(tx, ty - 1) && (world.GetTileType(tx, ty - 1) == TileID.Containers || world.GetTileType(tx, ty - 1) == TileID.Containers2))
                        continue;

                    world.SetTile(x, py, 135, active: true, frameX: 0, frameY: 36); // Gray Pressure Plate
                    world.SetTile(tx, ty, TileID.Traps, active: true, frameX: (short)(dir > 0 ? 0 : 18), frameY: 0);
                    int step = tx > x ? 1 : -1;
                    for (int wx = x; wx != tx + step; wx += step)
                        world.SetWire(wx, py, 1, true);
                    for (int wy = Math.Min(py, ty); wy <= Math.Max(py, ty); wy++)
                        world.SetWire(tx, wy, 1, true);
                }
                else if (kind < 9)
                {
                    // Boulder Trap (138, 2x2) above Pressure Plate (135) + Red Wire
                    int by = py - rng.Next(6, 12);
                    if (!world.InWorld(x, by, 6)) continue;
                    bool safe = true;
                    for (int dx = 0; dx < 2 && safe; dx++)
                        for (int dy = -1; dy <= 1 && safe; dy++)
                        {
                            ushort ct = world.IsActive(x + dx, by + dy) ? world.GetTileType(x + dx, by + dy) : (ushort)0;
                            if (ct == TileID.Containers || ct == TileID.Containers2 || ct == TileID.DemonAltar || ct == TileID.LihzahrdAltar || ct == TileID.Heart)
                                safe = false;
                        }
                    if (!safe || !CanStandOnSolid(world, x, by + 2, 2)) continue;
                    world.SetTile(x, py, 135, active: true, frameX: 0, frameY: 36);
                    PlaceMultiTile(world, x, by, 138, 2, 2, 0, 0); // Boulder
                    for (int wy = by + 1; wy <= py; wy++)
                        world.SetWire(x, wy, 1, true);
                }
                else
                {
                    // Explosives Trap (141) buried below Pressure Plate (135) + Red Wire
                    int ey = py + 2;
                    if (!world.InWorld(x, ey, 6) || !SolidTile(world, x, ey)) continue;
                    ushort existing = world.GetTileType(x, ey);
                    if (existing == TileID.Containers || existing == TileID.Containers2 || existing == TileID.DemonAltar || existing == TileID.LihzahrdAltar || existing == TileID.Heart)
                        continue;
                    world.SetTile(x, py, 135, active: true, frameX: 0, frameY: 36);
                    world.SetTile(x, ey, 141, active: true); // Explosives
                    for (int wy = py; wy <= ey; wy++)
                        world.SetWire(x, wy, 1, true);
                }
            }
            _ = scale;
        }
    }
}
