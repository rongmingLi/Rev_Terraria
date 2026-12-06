using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pass 091: GlowingMushroomPlantsUndergroundAndJunglePlants (0x1973720)
        // Vanilla calls WorldGen.TryGrowingTreeByType(TileID.Trees = 5, i, j - 1) up to 3x on MushroomGrass (70),
        // then WorldGen.PlaceTile(i, j - 1, TileID.MushroomPlants = 71) if still unoccupied.
        private static void PassGlowingMushroomPlantsUndergroundAndJunglePlants(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            for (int i = 5; i < world.Width - 5; i++)
            {
                for (int j = 5; j < world.Height - 5; j++)
                {
                    if (!CanPlaceGroundPlant(world, i, j)) continue;
                    ushort soil = world.GetTileType(i, j);
                    if (soil == TileID.MushroomGrass)
                    {
                        bool underground = j >= context.WorldSurface;
                        if (world.Liquid[world.Index(i, j - 1)] == 0 &&
                            !world.IsHalfBrick(i, j) && world.GetSlope(i, j) == 0 &&
                            rng.Next(underground ? 3 : 5) == 0)
                        {
                            // Exact vanilla 091-*.asm pattern: up to 3 attempts of TryGrowingTreeByType(TileID.Trees = 5)
                            for (int attempt = 0; attempt < 3 && !world.IsActive(i, j - 1); attempt++)
                            {
                                if (WorldEvolution.TryGrowTree(world, i, j - 1, rng, TileID.Trees))
                                    break;
                            }
                            if (world.IsActive(i, j - 1))
                                continue;
                        }

                        // Lush glowing mushroom carpet along MushroomGrass terraces (TileID.MushroomPlants = 71)
                        if (!world.IsActive(i, j - 1) && (underground ? rng.Next(5) != 0 : rng.Next(3) == 0))
                        {
                            int mStyle = rng.Next(4) == 0 ? rng.Next(0, 2) : rng.Next(2, 5);
                            world.SetTile(i, j - 1, TileID.MushroomPlants, active: true, frameX: (short)(mStyle * 18), frameY: 0);
                        }
                    }
                    else if ((soil == TileID.JungleGrass || soil == TileID.LihzahrdBrick) && rng.Next(5) == 0)
                        TryPlaceJunglePlant(context, i, j);
                }
            }
        }

        // 092: Add occasional jungle plants near the surface after the first pass.
        private static void PassJunglePlantsPart2(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int maxY = Math.Clamp(context.WorldSurface + 40, 6, world.Height - 1);
            for (int i = 0; i < world.Width / 2; i++)
            {
                int x = rng.Next(5, world.Width - 5);
                int y = rng.Next(5, maxY);
                while (y < maxY && !world.IsActive(x, y)) y++;
                if (y < maxY && world.GetTileType(x, y) == TileID.JungleGrass &&
                    CanPlaceGroundPlant(world, x, y))
                    TryPlaceJunglePlant(context, x, y);
            }
        }

        private static void TryPlaceJunglePlant(WorldGenerationContext context, int x, int y)
        {
            var world = context.World;
            int nearby = 0;
            for (int dx = -3; dx <= 3; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    int nx = x + dx;
                    int ny = y - 1 + dz;
                    if (world.IsActive(nx, ny) &&
                        (world.GetTileType(nx, ny) is TileID.JunglePlants or TileID.JunglePlants2) &&
                        ++nearby >= 2)
                        return;
                }
            }

            bool tall = !world.IsActive(x, y - 2) && world.Liquid[world.Index(x, y - 2)] == 0 &&
                        context.Random.Next(4) == 0;
            PlaceWeed(context, x, y - 1, tall ? TileID.JunglePlants2 : TileID.JunglePlants, tall ? 8 : 18);
        }

        // 1:1 Pass 093: Vines (0x197459c)
        private static void PassVines(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int surfaceLimit = context.RemixWorldGen ? Math.Max(20, world.Height - 200) : context.WorldSurface;

            for (int i = 5; i < world.Width - 5; i++)
            {
                int vineLen = 0;
                ushort vineType = TileID.Vines;
                for (int j = 5; j < surfaceLimit; j++)
                {
                    vineLen--;
                    if (vineLen >= 0 && !world.IsActive(i, j))
                        world.SetTile(i, j, vineType);
                    else
                        vineLen = 0;

                    if (world.IsActive(i, j))
                    {
                        ushort gt = world.GetTileType(i, j);
                        if (gt == TileID.Grass && rng.Next(5) <= 2)
                        {
                            vineLen = rng.Next(1, 10);
                            vineType = rng.Next(4) == 0 ? (ushort)382 : TileID.Vines; // VineFlowers or Vines
                        }
                        else if (gt == TileID.CrimsonGrass && rng.Next(5) <= 2)
                        {
                            vineLen = rng.Next(1, 10);
                            vineType = 205; // CrimsonVines
                        }
                    }
                }

                vineLen = 0;
                for (int j = 5; j < world.Height - 5; j++)
                {
                    vineLen--;
                    if (vineLen >= 0 && !world.IsActive(i, j))
                        world.SetTile(i, j, TileID.JungleVines);
                    else
                        vineLen = 0;

                    if (world.IsActive(i, j) && world.GetTileType(i, j) == TileID.JungleGrass && rng.Next(5) <= 2)
                        vineLen = rng.Next(1, 10);
                }

                // Glowing Mushroom hanging vines (TileID.MushroomVines = 528) under MushroomGrass ceilings:
                // Dense fringe of short 1..3-tile glowing buds interspersed with long 4..11-tile hanging drapes.
                vineLen = 0;
                for (int j = 5; j < world.Height - 5; j++)
                {
                    vineLen--;
                    if (vineLen >= 0 && !world.IsActive(i, j) && world.Liquid[world.Index(i, j)] == 0)
                        world.SetTile(i, j, TileID.MushroomVines);
                    else
                        vineLen = 0;

                    if (world.IsActive(i, j) && world.GetTileType(i, j) == TileID.MushroomGrass && rng.Next(4) != 0)
                        vineLen = rng.Next(3) == 0 ? rng.Next(4, 12) : rng.Next(1, 4);
                }
            }
        }

        // 1:1 Pass 094: Flowers (0x1977a18)
        private static void PassFlowers(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int count = (int)(world.Width * 0.004);
            if (context.RemixWorldGen) count *= 6;
            int[] styles = { 6, 9, 12, 15, 21, 24, 27, 30 };

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(100, Math.Max(101, world.Width - 100));
                int dx = rng.Next(15, 30);
                int dy = rng.Next(15, 30);
                int y = dy;
                while (y < context.WorldSurface - dy - 1 && !world.IsActive(x, y)) y++;
                if (y >= context.WorldSurface - dy - 1) continue;
                if (context.LogX >= 0) { x = context.LogX; y = context.LogY; context.LogX = -1; }

                int flowerStyle = styles[rng.Next(styles.Length)];
                for (int k = Math.Max(5, x - dx); k < Math.Min(world.Width - 5, x + dx); k++)
                {
                    for (int l = Math.Max(5, y - dy); l < Math.Min(world.Height - 5, y + dy); l++)
                    {
                        if (world.GetTileType(k, l + 1) == TileID.Grass &&
                            world.GetWallType(k, l + 1) == 0 &&
                            CanPlaceGroundPlant(world, k, l + 1) && rng.Next(4) == 0)
                        {
                            ushort fType = rng.Next(3) != 0 ? (ushort)73 : TileID.Plants;
                            world.SetTile(k, l, fType, active: true, frameX: (short)((flowerStyle + rng.Next(3)) * 18), frameY: 0);
                        }
                    }
                }
            }
        }

        // 1:1 Pass 095: Mushrooms (0x197a7f8)
        private static void PassMushrooms(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int count = (int)(world.Width * 0.002);
            if (context.RemixWorldGen) count *= 9;

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(20, Math.Max(21, world.Width - 20));
                int dx = rng.Next(4, 10), dy = rng.Next(15, 30);
                int y = 5;
                while (y < context.WorldSurface - 1 && !world.IsActive(x, y)) y++;
                if (y >= context.WorldSurface - 1) continue;

                for (int k = Math.Max(10, x - dx); k < Math.Min(world.Width - 10, x + dx); k++)
                {
                    for (int l = Math.Max(5, y - dy); l < Math.Min(world.Height - 10, y + dy); l++)
                    {
                        ushort t = world.GetTileType(k, l);
                        if (t == TileID.Plants || t == TileID.CorruptPlants)
                            world.FrameX[world.Index(k, l)] = 144;
                        else if (t == TileID.CrimsonPlants)
                            world.FrameX[world.Index(k, l)] = 270;
                    }
                }
            }
        }

        // 1:1 Pass 096: ExposedGemsInIceBiome (0x197b3ac)
        private static void PassExposedGemsInIceBiome(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int minY = context.RemixWorldGen ? context.WorldSurface : (int)(context.WorldSurface + context.RockLayer) / 2;
            int maxY = context.RemixWorldGen ? Math.Max(minY + 10, world.Height - 300) : Math.Max(minY + 10, context.LavaLine);

            for (int i = 0; i < world.Width * 0.25; i++)
            {
                int y = rng.Next(minY, maxY);
                int sMin = Math.Clamp(context.SnowMinX[y], 5, world.Width - 10);
                int sMax = Math.Clamp(context.SnowMaxX[y], sMin + 1, world.Width - 5);
                int x = rng.Next(sMin, sMax);
                if (!world.IsActive(x, y)) continue;
                ushort t = world.GetTileType(x, y);
                if (t == TileID.SnowBlock || t == TileID.IceBlock || t == 162 || t == 224)
                {
                    int n1 = rng.Next(1, 4), n2 = rng.Next(1, 4), n3 = rng.Next(1, 4), n4 = rng.Next(1, 4);
                    int r = rng.Next(12);
                    int style = r < 3 ? 0 : r < 6 ? 1 : r < 8 ? 2 : r < 10 ? 3 : r == 10 ? 4 : 5;
                    for (int k = x - n1; k < x + n2; k++)
                        for (int l = y - n3; l < y + n4; l++)
                            if (world.InWorld(k, l, 40) && !world.IsActive(k, l))
                                world.SetTile(k, l, 178, active: true, frameX: (short)(style * 18), frameY: 0);
                }
            }
        }

        // 1:1 Pass 097: ExposedGemsUnderground (0x197bd80)
        private static void PassExposedGemsUnderground(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int minY = (int)context.RockLayer;
            int maxY = Math.Max(minY + 10, world.Height - 300);

            for (int i = 0; i < world.Width; i++)
            {
                int x = rng.Next(20, Math.Max(21, world.Width - 20));
                int y = rng.Next(minY, maxY);
                if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && world.LiquidType[world.Index(x, y)] != 1 &&
                    !IsDungeonWall(world.GetWallType(x, y)) && world.GetWallType(x, y) != WallID.SpiderUnsafe)
                {
                    int r = rng.Next(12);
                    int style = r < 3 ? 0 : r < 6 ? 1 : r < 8 ? 2 : r < 10 ? 3 : r == 10 ? 4 : 5;
                    if (SolidTile(world, x, y + 1))
                        world.SetTile(x, y, 178, active: true, frameX: (short)(style * 18), frameY: 0);
                }
            }
        }

        // 1:1 Pass 098: LongMoss (0x197c854)
        private static void PassLongMoss(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            for (int i = 5; i < world.Width - 5; i++)
            {
                for (int j = 5; j < world.Height - 5; j++)
                {
                    if (!world.IsActive(i, j)) continue;
                    ushort t = world.GetTileType(i, j);
                    if ((t >= 179 && t <= 183) || t == 381 || t == 534 || t == 536 || t == 539 || t == 625)
                    {
                        if (!world.IsActive(i, j - 1)) world.SetTile(i, j - 1, 184);
                    }
                }
            }
        }

        // 1:1 Pass 099: DirtWallsIntoMudWallsInJungleAndJungleMinMax (0x197ccc8)
        private static void PassDirtWallsIntoMudWallsInJungleAndJungleMinMax(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int minX = 0, maxX = 0;

            for (int i = 5; i < world.Width - 5; i++)
            {
                bool found = false;
                for (int j = 5; j < context.WorldSurface + 20 && j < world.Height - 5; j++)
                    if (world.IsActive(i, j) && world.GetTileType(i, j) == TileID.JungleGrass) { minX = i; found = true; break; }
                if (found) break;
            }
            for (int i = world.Width - 5; i >= 6; i--)
            {
                bool found = false;
                for (int j = 5; j < context.WorldSurface + 20 && j < world.Height - 5; j++)
                    if (world.IsActive(i, j) && world.GetTileType(i, j) == TileID.JungleGrass) { maxX = i; found = true; break; }
                if (found) break;
            }

            if (minX > maxX || minX == 0) return;
            for (int i = minX; i <= maxX; i++)
            {
                bool outer = i < minX + 2 || i > maxX - 2;
                bool inner = i < minX + 3 || i > maxX - 3;
                for (int j = 5; j < context.WorldSurface + 20 && j < world.Height - 5; j++)
                {
                    if (outer && rng.Next(2) == 0) continue;
                    if (inner && rng.Next(3) == 0) continue;
                    ushort w = world.GetWallType(i, j);
                    if (w == 2 || w == 59) world.SetWall(i, j, 15);
                }
            }
        }

        // 1:1 Pass 100: BeeLarvaInBeehives (0x197d3f4)
        private static void PassBeeLarvaInBeehives(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            for (int n = 0; n < context.NumLarva; n++)
            {
                int x = context.LarvaX[n], y = context.LarvaY[n];
                if (!world.InWorld(x, y, 5)) continue;
                bool hasChest = false;
                for (int i = x - 1; i <= x + 1 && !hasChest; i++)
                    for (int j = y - 2; j <= y + 1; j++)
                        if (world.IsActive(i, j) && (world.GetTileType(i, j) == TileID.Containers || world.GetTileType(i, j) == TileID.Containers2))
                            hasChest = true;
                if (hasChest) continue;
                for (int i = x - 1; i <= x + 1; i++)
                    for (int j = y - 2; j <= y + 1; j++)
                        if (j == y + 1) world.SetTile(i, j, TileID.Hive);
                        else world.ClearTile(i, j);
                PlaceMultiTile(world, x - 1, y - 2, 231, 3, 3, 0, 0);
            }
        }
    }
}
