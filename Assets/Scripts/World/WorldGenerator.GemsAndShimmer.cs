using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static bool SolidOrSlopedTile(WorldMap world, int x, int y)
        {
            if (!world.InBounds(x, y)) return false;
            int idx = world.Index(x, y);
            return (world.Flags[idx] & 1) != 0 && (IsTileSolid(world.TileType[idx]) || (world.Flags[idx] & 30) != 0);
        }

        // 1:1 Gems (0x193d2c0..0x193e0dc) — Stage 039
        private static void PassGems(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            double[] weights = { 0.3, 0.1, 0.25, 0.45, 0.5, 0.05 };

            for (int tileType = 63; tileType <= 68; tileType++)
            {
                double count = world.Width * weights[tileType - 63] * 0.2;
                for (int i = 0; i < count; i++)
                {
                    int attempts = -3;
                    while (attempts < 0)
                    {
                        int x = rng.Next(0, world.Width);
                        int y = rng.Next(context.WorldSurface, world.Height);
                        if (world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Stone)
                        {
                            TileRunner(context, x, y, rng.Next(2, 6), rng.Next(3, 7), tileType);
                            break;
                        }
                        attempts++;
                    }
                }
            }

            var desert = context.UndergroundDesertLocation;
            for (int pass = 0; pass < 2; pass++)
            {
                int x = pass == 0 ? 5 : world.Width - 5;
                int endX = pass == 0 ? world.Width - 5 : 5;
                int step = pass == 0 ? 1 : -1;
                while (x != endX)
                {
                    if (desert.Width <= 0 || x <= desert.X || x >= desert.Right)
                    {
                        int nx = x + step;
                        for (int k = 10; k < world.Height - 10; k++)
                        {
                            if (world.IsActive(x, k) && world.IsActive(x, k + 1) &&
                                IsTileSand(world.GetTileType(x, k)) && IsTileSand(world.GetTileType(x, k + 1)))
                            {
                                ushort t = world.GetTileType(x, k);
                                if (!world.IsActive(nx, k) && !world.IsActive(nx, k + 1))
                                {
                                    int dropY = k;
                                    while (world.InWorld(nx, dropY + 1, 10) && !world.IsActive(nx, dropY + 1))
                                        dropY++;
                                    world.ClearTile(x, k);
                                    world.SetTile(nx, dropY, t, active: true);
                                }
                            }
                        }
                    }
                    x += step;
                }
            }
        }

        private static bool IsTileSand(ushort t) => t == TileID.Sand || t == 112 || t == 234 || t == 116;

        // 1:1 GravitatingSandCleanup (0x193e0e0..0x193e4ec) — Stage 040
        private static void PassGravitatingSandCleanup(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.RoundLandmassesSecretSeed) return;

            var world = context.World;
            for (int i = 0; i < world.Width; i++)
            {
                bool hasBelow = false;
                int belowY = 0;
                for (int j = world.Height - 1; j >= 1; j--)
                {
                    if (SolidOrSlopedTile(world, i, j))
                    {
                        ushort type = world.GetTileType(i, j);
                        if (hasBelow && belowY != world.Height && j < context.WorldSurface && IsTileSand(type) && j < belowY)
                        {
                            for (int k = j; k < belowY; k++)
                            {
                                if (context.DungeonAccess?.Contains(world, i, k) == true) continue;
                                if (world.IsActive(i, k))
                                {
                                    ushort kt = world.GetTileType(i, k);
                                    if (kt == TileID.Containers || kt == TileID.Containers2 || kt == TileID.DemonAltar || kt == TileID.LihzahrdAltar || kt == TileID.Heart)
                                        continue;
                                }
                                world.SetTile(i, k, type, active: true);
                            }
                        }
                        hasBelow = true;
                        belowY = j;
                    }
                }
            }
        }

        // 1:1 Shimmer (0x193ea0c..0x193f29c) — Stage 042
        private static void PassShimmer(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            int minY = (int)(context.WorldSurface + context.RockLayer) / 2 + 50;
            int maxY = (int)(context.RockLayer + (world.Height * 2 - 500)) / 3;
            if (maxY > world.Height - 460) maxY = world.Height - 460;
            if (maxY <= minY) maxY = minY + 50;

            static int SafeNextRange(GenerationRandom r, int a, int b)
            {
                int lo = Math.Min(a, b);
                int hi = Math.Max(a, b);
                return lo < hi ? r.Next(lo, hi) : r.Next(lo, lo + 1);
            }

            int y = rng.Next(minY, maxY);
            int x = context.DungeonLocation < world.Width / 2
                ? SafeNextRange(rng, (int)(world.Width * 0.89), world.Width - 200)
                : SafeNextRange(rng, 200, (int)(world.Width * 0.11));

            int annMinY = context.WorldSurface + 150;
            int annMaxY = (int)(context.WorldSurface + context.RockLayer + 150.0) / 2;
            if (annMaxY <= annMinY) annMaxY = annMinY + 50;
            if (context.TenthAnniversaryWorldGen) y = rng.Next(annMinY, annMaxY);

            int tries = 1;
            while (tries < 25000 && !ShimmerMakeBiome(context, x, y))
            {
                if (tries <= 9999 && context.TenthAnniversaryWorldGen)
                {
                    y = rng.Next(annMinY, annMaxY);
                }
                else if (tries < 20001)
                {
                    int lo = (int)(context.WorldSurface + context.RockLayer) / 2 + 20;
                    if (maxY <= lo) maxY = lo + 50;
                    y = rng.Next(lo, maxY);
                    x = context.DungeonLocation < world.Width / 2
                        ? SafeNextRange(rng, (int)(world.Width * 0.89), world.Width - 200)
                        : SafeNextRange(rng, 200, (int)(world.Width * 0.11));
                }
                else
                {
                    int lo = context.WorldSurface + 120;
                    if (maxY <= lo) maxY = lo + 50;
                    y = rng.Next(lo, maxY);
                    x = context.DungeonLocation < world.Width / 2
                        ? SafeNextRange(rng, (int)(world.Width * 0.8), world.Width - 200)
                        : SafeNextRange(rng, 200, (int)(world.Width * 0.2));
                }
                tries++;
            }

            context.ShimmerPosition = (x, y);
            context.Structures.AddProtectedStructure(x - 100, y - 100, 200, 200);
        }

        private static bool ShimmerMakeBiome(WorldGenerationContext context, int X, int Y)
        {
            var world = context.World;
            var rng = context.Random;
            int num = rng.Next(2);
            bool flag = num != 0;
            double num2 = rng.NextDouble();
            double num3 = rng.NextDouble();
            double num4 = rng.NextDouble();
            int num5 = rng.Next(105, 125);
            int num7 = (int)((num4 * -0.1 + 1.0) * 0.3 * num5);
            int num8 = rng.Next(9, 13);

            int minX = X - num5, maxX = X + num5;
            int minY = Y - num5, maxY = Y + num5;
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (!world.InWorld(x, y, 50)) return false;
                    ushort t = world.GetTileType(x, y);
                    if (t == TileID.Crimstone || t == TileID.Ebonstone) return false;
                }
            }

            int num13 = Y;
            if (rng.Next(4) == 0) num13 -= rng.Next(2);
            int num14 = Y - num8;
            int num15 = num14;
            if (rng.Next(4) == 0) num15 -= rng.Next(2);

            // Rodata tables at 0x2a43c30..0x2a43c50: {0.55, 0.6}, {1.4, 1.2}
            double sideScale = flag ? 0.6 : 0.55;
            double num16 = num5 * 0.9 * (num2 * -0.1 + 1.05) * sideScale;
            double num17 = (-num5) * (num3 * -0.1 + 1.05);

            for (int j = minY; j <= maxY; j++)
            {
                int absDy = Math.Abs(j - Y);
                double yScale = j > Y ? 1.2 : 1.4;
                double num19 = absDy * yScale;
                double num20 = j > Y ? absDy * 1.3 : absDy;

                for (int i = minX; i <= maxX; i++)
                {
                    int idx = world.Index(i, j);
                    world.Liquid[idx] = 0;

                    if (rng.Next(4) == 0) num13 = Y - rng.Next(2);
                    if (rng.Next(4) == 0) num15 = num14 + rng.Next(2);

                    int num21 = (int)Math.Sqrt(
                        Math.Pow(Math.Abs(i - X) * (rng.NextDouble() * 0.02 + 1.0), 2.0) +
                        Math.Pow(num20 * (rng.NextDouble() * 0.02 + 1.0), 2.0));

                    if (num21 < num5)
                    {
                        world.ClearTile(i, j);
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        world.TileType[idx] = TileID.Stone;
                        if (i > X - num5 + 5 + rng.Next(2) && i < X + num5 - 5 - rng.Next(2))
                            world.Flags[idx] = 1;
                        if (num21 < num5 * 0.9)
                            world.SetWall(i, j, 0);
                    }

                    int num22 = (int)Math.Sqrt(
                        Math.Pow(Math.Abs(i - X) * (rng.NextDouble() * 0.02 + 1.0), 2.0) +
                        Math.Pow(num19 * (rng.NextDouble() * 0.02 + 1.0), 2.0));

                    if (j < num13 && j > num15)
                        world.ClearTile(i, j);
                    if (j < num13 && num22 < (int)(num16 * (rng.NextDouble() * 0.02 + 1.0)))
                        world.ClearTile(i, j);

                    int num23 = (int)Math.Sqrt(
                        Math.Pow(Math.Abs(i - X) * (rng.NextDouble() * 0.02 + 1.0), 2.0) +
                        Math.Pow((absDy * 2) * (rng.NextDouble() * 0.02 + 1.0), 2.0));

                    if (j >= Y - 1 && num23 < (int)(num7 * (rng.NextDouble() * 0.025 + 1.0)))
                    {
                        if (!(j > Y + 2 && num23 == num7 - 1 && rng.Next(2) == 0))
                            world.ClearTile(i, j);
                        if (j >= Y)
                        {
                            world.Liquid[idx] = (byte)(j == Y ? 127 : 255);
                            world.LiquidType[idx] = 3; // Shimmer
                        }
                    }
                }
            }

            if (num == 0)
            {
                int offset = rng.Next(-15, 1);
                int curX = (int)(X - num7) - 5 - offset;
                int endX = (int)(X + num7) + rng.Next(0, 16);
                int count = 0;
                while (curX < endX)
                {
                    int curY = Y - 7;
                    while (curY > 10 && !world.IsActive(curX, curY + 4)) curY--;
                    int w = rng.Next(5, 10);
                    int steps = rng.Next(15, 21);
                    int leftX = curX - w;
                    while (w > 0)
                    {
                        leftX = curX - w;
                        for (int k = leftX; k < curX + w; k++)
                            world.SetTile(k, curY, TileID.Stone, active: true);
                        count++;
                        if (rng.Next(3) < count) { curX += rng.Next(-1, 2); w--; count = 0; }
                        steps--;
                        if (steps < 0) w--;
                        curY++;
                    }
                    int tx = leftX - rng.Next(1, 3);
                    world.SetTile(tx, curY - 2, TileID.Stone, active: true);
                    world.SetTile(tx, curY - 1, TileID.Stone, active: true);
                    world.SetTile(tx, curY, TileID.Stone, active: true);
                    if (rng.Next(2) == 0) world.SetTile(tx, curY + 1, TileID.Stone, active: true);
                    curX += rng.Next(9, 14);
                }
            }

            ShimmerMakeBiomeOpening(context, -1, X - num5, Y, num8);
            ShimmerMakeBiomeOpening(context, 1, X + num5, Y, num8);

            for (int l = 0; l < 500; l++)
            {
                int gx = rng.Next(X - 70, X + 70);
                int gy = rng.Next(Y - 2, Y + 3);
                int gt = rng.Next(7);
                if (SolidTile(world, gx - 1, gy) && SolidTile(world, gx + 1, gy))
                    _ = gt;
            }
            return true;
        }

        private static void ShimmerMakeBiomeOpening(WorldGenerationContext context, int xDir, int startX, int startY, int openingHeight)
        {
            var world = context.World;
            var rng = context.Random;
            int curX = startX;
            int y = startY;
            while (true)
            {
                bool allAir = true;
                for (int dy = -openingHeight; dy <= 0; dy++)
                {
                    int ty = y + 2 + dy;
                    if (!world.InWorld(curX + 2 * xDir, ty)) { allAir = true; break; }
                    if (SolidTile(world, curX, ty) || SolidTile(world, curX + xDir, ty) || SolidTile(world, curX + 2 * xDir, ty))
                        allAir = false;
                    world.ClearTile(curX, ty);
                }
                for (int oy = 1 - openingHeight; oy < 0; oy++)
                    if (world.InWorld(curX, y + oy))
                        world.ClearTile(curX, y + oy);

                if (SolidTile(world, curX, y - 1)) world.SetWall(curX, y - 1, 0);
                if (SolidTile(world, curX, y)) world.SetWall(curX, y, 0);

                if (rng.Next(2) == 0) y += rng.Next(-1, 2);
                curX += xDir;
                if (curX < 50 || curX > world.Width - 50 || allAir || Math.Abs(curX - startX) >= 101)
                    break;
            }
        }

        // 1:1 DirtWallCleanup (0x193f2a0..0x1941e70) — Stage 043
        private static void PassDirtWallCleanup(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed) return;

            var world = context.World;
            var rng = context.Random;

            for (int i = 3; i < world.Width - 3; i++)
            {
                bool flag = true;
                for (int j = 0; j < context.WorldSurface; j++)
                {
                    if (flag)
                    {
                        ushort w = world.GetWallType(i, j);
                        if (w == 2 || w == 40 || w == 64 || w == 86) world.SetWall(i, j, 0);

                        if (world.IsActive(i, j))
                        {
                            ushort t = world.GetTileType(i, j);
                            if (t == TileID.Sand || t == 112 || t == 234) { flag = true; continue; }
                        }

                        if ((world.GetWallType(i - 1, j) == 2 || world.GetWallType(i - 1, j) == 40) && rng.Next(2) == 0) world.SetWall(i - 1, j, 0);
                        if ((world.GetWallType(i - 3, j) == 2 || world.GetWallType(i - 3, j) == 40) && rng.Next(2) == 0) world.SetWall(i - 3, j, 0);
                        if (world.GetWallType(i + 1, j) == 2 || world.GetWallType(i + 1, j) == 40) world.SetWall(i + 1, j, 0);
                        if ((world.GetWallType(i + 2, j) == 2 || world.GetWallType(i + 2, j) == 40) && rng.Next(2) == 0) world.SetWall(i + 2, j, 0);
                        if ((world.GetWallType(i + 3, j) == 2 || world.GetWallType(i + 3, j) == 40) && rng.Next(2) == 0) world.SetWall(i + 3, j, 0);

                        flag = !world.IsActive(i, j);
                    }
                    else if (j + 4 < world.Height &&
                             world.GetWallType(i, j) == 0 && world.GetWallType(i, j + 1) == 0 && world.GetWallType(i, j + 2) == 0 &&
                             world.GetWallType(i, j + 3) == 0 && world.GetWallType(i, j + 4) == 0 && world.GetWallType(i + 1, j) == 0 &&
                             world.GetWallType(i - 1, j) == 0 && world.GetWallType(i - 2, j) == 0 && world.GetWallType(i + 2, j) == 0 &&
                             !world.IsActive(i, j) && !world.IsActive(i, j + 1) && !world.IsActive(i, j + 2) && !world.IsActive(i, j + 3))
                    {
                        flag = true;
                    }
                }
            }

            for (int i = world.Width - 5; i >= 5; i--)
            {
                bool flag = true;
                for (int j = 0; j < context.WorldSurface; j++)
                {
                    if (flag)
                    {
                        ushort w = world.GetWallType(i, j);
                        if (w == 2 || w == 40 || w == 64) world.SetWall(i, j, 0);

                        if (world.IsActive(i, j) && world.GetTileType(i, j) == TileID.Sand) { flag = true; continue; }

                        if (world.GetWallType(i - 1, j) == 2 || world.GetWallType(i - 1, j) == 40) world.SetWall(i - 1, j, 0);
                        if ((world.GetWallType(i - 2, j) == 2 || world.GetWallType(i - 2, j) == 40) && rng.Next(2) == 0) world.SetWall(i - 2, j, 0);
                        if ((world.GetWallType(i - 3, j) == 2 || world.GetWallType(i - 3, j) == 40) && rng.Next(2) == 0) world.SetWall(i - 3, j, 0);
                        if (world.GetWallType(i + 1, j) == 2 || world.GetWallType(i + 1, j) == 40) world.SetWall(i + 1, j, 0);
                        if (world.GetWallType(i + 2, j) == 2 || world.GetWallType(i + 2, j) == 40) world.SetWall(i + 2, j, 0);
                        if ((world.GetWallType(i + 3, j) == 2 || world.GetWallType(i + 3, j) == 40) && rng.Next(2) == 0) world.SetWall(i + 3, j, 0);

                        flag = !world.IsActive(i, j);
                    }
                    else if (j + 4 < world.Height &&
                             world.GetWallType(i, j) == 0 && world.GetWallType(i, j + 1) == 0 && world.GetWallType(i, j + 2) == 0 &&
                             world.GetWallType(i, j + 3) == 0 && world.GetWallType(i, j + 4) == 0 && world.GetWallType(i - 1, j) == 0 &&
                             world.GetWallType(i + 1, j) == 0 && world.GetWallType(i - 2, j) == 0 && world.GetWallType(i + 2, j) == 0 &&
                             !world.IsActive(i, j) && !world.IsActive(i, j + 1) && !world.IsActive(i, j + 2) && !world.IsActive(i, j + 3))
                    {
                        flag = true;
                    }
                }
            }
        }
    }
}
