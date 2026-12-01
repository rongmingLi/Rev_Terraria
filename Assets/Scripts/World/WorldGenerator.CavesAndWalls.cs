using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static int DoubleToInt(double value)
        {
            return double.IsPositiveInfinity(value) ? int.MinValue : (int)value;
        }

        private static bool InWorldBounds(WorldMap world, int x, int y)
        {
            return x >= 0 && x < world.Width && y >= 0 && y < world.Height;
        }

        private static bool ShouldAvoidSurfaceHole(WorldGenerationContext context, int x, int y)
        {
            int maxTilesX = context.World.Width;
            int avoid = WorldGenerationContext.SmallHolesBeachAvoidance;
            if ((x < avoid || x > maxTilesX - avoid) && y < context.WorldSurfaceHigh)
                return true;

            return x > maxTilesX * 0.45 && x < maxTilesX * 0.55 && y < context.WorldSurface;
        }

        // 1:1 WorldGen.Mountinater (0x18e01a4)
        private static void Mountinater(WorldGenerationContext context, int i, int j)
        {
            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            double strength = rng.Next(80, 120);
            double stepsLeft = rng.Next(40, 55);
            if (context.RemixWorldGen)
                stepsLeft *= 1.5;

            double vx = rng.Next(-10, 11) * 0.1;
            double vy = rng.Next(-20, -10) * 0.1;

            double posX = i;
            double posY = stepsLeft * 0.5 + j;

            while (stepsLeft > 0.0 && strength > 0.0)
            {
                strength -= rng.Next(4);

                double half = strength * 0.5;
                int minX = DoubleToInt(posX - half);
                int maxX = DoubleToInt(posX + half);
                int minY = DoubleToInt(posY - half);
                int maxY = DoubleToInt(posY + half);

                if (minX < 0) minX = 0;
                if (maxX > maxTilesX) maxX = maxTilesX;
                if (minY < 0) minY = 0;
                if (maxY > maxTilesY) maxY = maxTilesY;

                double radius = strength * rng.Next(80, 120) * 0.01 * 0.4;

                for (int x = minX; x < maxX; x++)
                {
                    double dx = x - posX;
                    double dx2 = dx * dx;
                    for (int y = minY; y < maxY; y++)
                    {
                        double dy = y - posY;
                        if (Math.Sqrt(dx2 + dy * dy) < radius)
                        {
                            int idx = world.Index(x, y);
                            if ((world.Flags[idx] & 1) == 0)
                            {
                                world.Flags[idx] |= 1;
                                world.TileType[idx] = TileID.Dirt;
                            }
                        }
                    }
                }

                posX += vx;
                posY += vy;

                vx += rng.Next(-10, 11) * 0.05;
                vy += rng.Next(-10, 11) * 0.05;
                stepsLeft -= 1.0;

                if (stepsLeft <= 0.0)
                    break;

                if (vx > 0.5) vx = 0.5;
                if (vx < -0.5) vx = -0.5;
                if (vy > -0.5) vy = -0.5;
                if (vy < -1.5) vy = -1.5;
            }
        }

        // 008 · MountainCaves (0x191c11c)
        private static void PassMountainCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed || context.SurfaceIsDesertSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;

            context.NumMCaves = 0;
            int count = DoubleToInt(maxTilesX * 0.001);
            if (context.RemixWorldGen)
                count = DoubleToInt(count * 1.5);

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(DoubleToInt(maxTilesX * 0.25), DoubleToInt(maxTilesX * 0.75));
                bool ok = false;
                int tries = 0;

                while (!ok)
                {
                    if (!context.RemixWorldGen)
                    {
                        int centerX = maxTilesX / 2;
                        while (x > centerX - 90 && x < centerX + 90)
                        {
                            x = rng.Next(DoubleToInt(maxTilesX * 0.25), DoubleToInt(maxTilesX * 0.75));
                        }
                    }

                    ok = true;
                    for (int k = 0; k < context.NumMCaves; k++)
                    {
                        if (Math.Abs(x - context.MCaveX[k]) <= 99)
                        {
                            ok = false;
                            tries++;
                            break;
                        }
                    }

                    if (!ok && tries >= maxTilesX / 5)
                        break;
                }

                if (!ok)
                    continue;

                for (int y = 0; y < context.WorldSurface; y++)
                {
                    if (!world.IsActive(x, y))
                        continue;

                    bool blocked = false;
                    for (int cx = x - 50; cx < x + 50; cx++)
                    {
                        for (int cy = y - 25; cy < y + 25; cy++)
                        {
                            if (!InWorldBounds(world, cx, cy))
                                continue;

                            int idx = world.Index(cx, cy);
                            if ((world.Flags[idx] & 1) == 0)
                                continue;

                            ushort tileType = world.TileType[idx];
                            if (tileType == TileID.Sand || tileType == TileID.SandstoneBrick || tileType == TileID.SandStoneSlab)
                                blocked = true;
                        }
                    }

                    if (!blocked)
                    {
                        Mountinater(context, x, y);
                        if (context.NumMCaves < context.MCaveX.Length)
                        {
                            context.MCaveX[context.NumMCaves] = x;
                            context.MCaveY[context.NumMCaves] = y;
                            context.NumMCaves++;
                        }
                        break;
                    }
                }
            }
        }

        // 009 · DirtWallBackgrounds (0x191cb2c)
        private static void PassDirtWallBackgrounds(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;

            int offset = 0;
            for (int x = 1; x < maxTilesX - 1; x++)
            {
                offset += rng.Next(-1, 2);
                if (offset < 0) offset = 0;
                if (offset > 10) offset = 10;

                ushort wallType = WallID.DirtUnsafe;
                bool placeWall = false;

                for (int y = 0; y < context.WorldSurface + 10.0 && y <= context.WorldSurface + offset; y++)
                {
                    int idx = world.Index(x, y);
                    if ((world.Flags[idx] & 1) != 0)
                        wallType = world.TileType[idx] == TileID.SnowBlock ? WallID.SnowWallUnsafe : WallID.DirtUnsafe;

                    if (placeWall && world.WallType[idx] != WallID.JungleUnsafe)
                        world.WallType[idx] = wallType;

                    if (world.IsActive(x, y) &&
                        world.IsActive(x - 1, y) &&
                        world.IsActive(x + 1, y) &&
                        world.IsActive(x, y + 1) &&
                        world.IsActive(x - 1, y + 1) &&
                        world.IsActive(x + 1, y + 1))
                    {
                        placeWall = true;
                    }
                }
            }
        }

        // 010 · RocksInDirt (0x191d368)
        private static void PassRocksInDirt(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;
            double area = (double)(maxTilesX * maxTilesY);

            double count1 = area * 0.00015;
            for (int k = 0; k < count1; k++)
            {
                int x = rng.Next(0, maxTilesX);
                int y = rng.Next(0, DoubleToInt(context.WorldSurfaceLow));
                int strength = rng.Next(4, 15);
                int steps = rng.Next(5, 40);
                TileRunner(context, x, y, strength, steps, TileID.Stone, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }

            double count2 = area * 0.0002;
            for (int k = 0; k < count2; k++)
            {
                int x = rng.Next(0, maxTilesX);
                int low = DoubleToInt(context.WorldSurfaceLow);
                int high = DoubleToInt(context.WorldSurfaceHigh) + 1;
                int y = rng.Next(low, high);
                if (!world.IsActive(x, y - 10))
                    y = rng.Next(low, high);

                int strength = rng.Next(4, 10);
                int steps = rng.Next(5, 30);
                TileRunner(context, x, y, strength, steps, TileID.Stone, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }

            double count3 = area * 0.0045;
            for (int k = 0; k < count3; k++)
            {
                int x = rng.Next(0, maxTilesX);
                int y = rng.Next(DoubleToInt(context.WorldSurfaceHigh), DoubleToInt(context.RockLayerHigh) + 1);
                int strength = rng.Next(2, 7);
                int steps = rng.Next(2, 23);
                TileRunner(context, x, y, strength, steps, TileID.Stone, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }
        }

        // 011 · DirtInRocks (0x191dc90)
        private static void PassDirtInRocks(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;
            double count = (double)(maxTilesX * maxTilesY) * 0.005;

            for (int k = 0; k < count; k++)
            {
                int x = rng.Next(0, maxTilesX);
                int y = rng.Next(DoubleToInt(context.RockLayerLow), maxTilesY);
                int strength = rng.Next(2, 6);
                int steps = rng.Next(2, 40);
                TileRunner(context, x, y, strength, steps, TileID.Dirt, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }

            if (context.RemixWorldGen)
            {
                for (int x = 0; x < maxTilesX; x++)
                {
                    int startY = DoubleToInt(context.WorldSurface) + rng.Next(-1, 3);
                    for (int y = startY; y < maxTilesY; y++)
                    {
                        int idx = world.Index(x, y);
                        if ((world.Flags[idx] & 1) == 0)
                            continue;

                        ushort t = world.TileType[idx];
                        if (t == TileID.Dirt)
                            world.TileType[idx] = TileID.Stone;
                        else if (t == TileID.Stone)
                            world.TileType[idx] = TileID.Dirt;
                    }
                }
            }
        }

        // 012 · Clay (0x191e32c)
        private static void PassClay(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;
            double area = (double)(maxTilesX * maxTilesY);

            int count1 = DoubleToInt(area * 2e-05);
            for (int k = 0; k < count1; k++)
            {
                int x = rng.Next(0, maxTilesX);
                int y = rng.Next(0, DoubleToInt(context.WorldSurfaceLow));
                int strength = rng.Next(4, 14);
                int steps = rng.Next(10, 50);
                TileRunner(context, x, y, strength, steps, TileID.ClayBlock, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }

            if (context.RemixWorldGen)
            {
                int countRemix = DoubleToInt(area * 7e-05);
                for (int k = 0; k < countRemix; k++)
                {
                    int x = rng.Next(0, maxTilesX);
                    int y = rng.Next(DoubleToInt(context.RockLayer) - 25, maxTilesY - 350);
                    int strength = rng.Next(8, 15);
                    int steps = rng.Next(5, 50);
                    TileRunner(context, x, y, strength, steps, TileID.ClayBlock, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
                }
            }
            else
            {
                int count2 = DoubleToInt(area * 5e-05);
                for (int k = 0; k < count2; k++)
                {
                    int x = rng.Next(0, maxTilesX);
                    int y = rng.Next(DoubleToInt(context.WorldSurfaceLow), DoubleToInt(context.WorldSurfaceHigh) + 1);
                    int strength = rng.Next(8, 14);
                    int steps = rng.Next(15, 45);
                    TileRunner(context, x, y, strength, steps, TileID.ClayBlock, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
                }

                int count3 = DoubleToInt(area * 2e-05);
                for (int k = 0; k < count3; k++)
                {
                    int x = rng.Next(0, maxTilesX);
                    int y = rng.Next(DoubleToInt(context.WorldSurfaceHigh), DoubleToInt(context.RockLayerHigh) + 1);
                    int strength = rng.Next(8, 15);
                    int steps = rng.Next(5, 50);
                    TileRunner(context, x, y, strength, steps, TileID.ClayBlock, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
                }
            }

            for (int x = 5; x < maxTilesX - 5; x++)
            {
                for (int y = 1; y < context.WorldSurface - 1.0; y++)
                {
                    if (!world.IsActive(x, y))
                        continue;

                    int endY = y + 5;
                    for (int cy = y; cy < endY; cy++)
                    {
                        int idx = world.Index(x, cy);
                        if (world.TileType[idx] == TileID.ClayBlock)
                            world.TileType[idx] = TileID.Dirt;
                    }
                    break;
                }
            }
        }

        // 013 · SmallHoles (0x191ef9c)
        private static void PassSmallHoles(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;
            int count = DoubleToInt((double)(maxTilesX * maxTilesY) * 0.0015);
            if (count < 1)
                return;

            int surfaceHigh = DoubleToInt(context.WorldSurfaceHigh);

            for (int k = 0; k < count; k++)
            {
                int type = rng.Next(5) == 0 ? -2 : -1;

                int x = rng.Next(0, maxTilesX);
                int y = rng.Next(surfaceHigh, maxTilesY);
                if (context.RemixWorldGen)
                {
                    while (ShouldAvoidSurfaceHole(context, x, y))
                    {
                        x = rng.Next(0, maxTilesX);
                        y = rng.Next(surfaceHigh, maxTilesY);
                    }
                }
                else if (context.TenthAnniversaryWorldGen)
                {
                    while (x > maxTilesX * 0.2 && x < maxTilesX * 0.8 && y < context.WorldSurface)
                    {
                        x = rng.Next(0, maxTilesX);
                        y = rng.Next(surfaceHigh, maxTilesY);
                    }
                }

                int strength = rng.Next(2, 5);
                int steps = rng.Next(2, 20);
                if (context.RemixWorldGen && y > context.RockLayer)
                {
                    strength = DoubleToInt(strength * 0.8);
                    steps = DoubleToInt(steps * 0.9);
                }

                TileRunner(context, x, y, strength, steps, type, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);

                x = rng.Next(0, maxTilesX);
                y = rng.Next(surfaceHigh, maxTilesY);
                if (context.RemixWorldGen)
                {
                    while (ShouldAvoidSurfaceHole(context, x, y))
                    {
                        x = rng.Next(0, maxTilesX);
                        y = rng.Next(surfaceHigh, maxTilesY);
                    }
                }
                else if (context.TenthAnniversaryWorldGen)
                {
                    while (x > maxTilesX * 0.2 && x < maxTilesX * 0.8 && y < context.WorldSurface)
                    {
                        x = rng.Next(0, maxTilesX);
                        y = rng.Next(surfaceHigh, maxTilesY);
                    }
                }

                strength = rng.Next(8, 15);
                steps = rng.Next(7, 30);
                if (context.RemixWorldGen && y > context.RockLayer)
                {
                    strength = DoubleToInt(strength * 0.7);
                    steps = DoubleToInt(steps * 0.9);
                }

                TileRunner(context, x, y, strength, steps, type, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }
        }

        // 014 · DirtLayerCaves (0x191fc64)
        private static void PassDirtLayerCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            int count = DoubleToInt((double)(maxTilesX * maxTilesY) * 3e-05);
            if (context.RemixWorldGen)
                count <<= 1;
            if (count < 1)
                return;

            int surfaceLow = DoubleToInt(context.WorldSurfaceLow);
            int rockHighPlusOne = DoubleToInt(context.RockLayerHigh) + 1;

            for (int k = 0; k < count; k++)
            {
                if (context.RockLayerHigh > maxTilesY)
                    continue;

                int type = rng.Next(6) == 0 ? -2 : -1;
                int x = rng.Next(0, maxTilesX);
                int y = rng.Next(surfaceLow, rockHighPlusOne);
                while (ShouldAvoidSurfaceHole(context, x, y))
                {
                    x = rng.Next(0, maxTilesX);
                    y = rng.Next(surfaceLow, rockHighPlusOne);
                }

                int strength = rng.Next(5, 15);
                int steps = rng.Next(30, 200);
                if (context.RemixWorldGen)
                {
                    strength = DoubleToInt(strength * 1.1);
                    steps = DoubleToInt(steps * 1.9);
                }

                TileRunner(context, x, y, strength, steps, type, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }
        }

        // 015 · RockLayerCaves (0x192037c)
        private static void PassRockLayerCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;
            double area = (double)(maxTilesX * maxTilesY);

            int count = DoubleToInt(area * 0.00013);
            if (context.RemixWorldGen)
                count = DoubleToInt(count * 1.1);

            int rockHigh = DoubleToInt(context.RockLayerHigh);

            for (int k = 0; k < count; k++)
            {
                if (context.RockLayerHigh > maxTilesY)
                    continue;

                int type = rng.Next(10) == 0 ? -2 : -1;
                int strength = rng.Next(6, 20);
                int steps = rng.Next(50, 300);
                if (context.RemixWorldGen)
                {
                    strength = DoubleToInt(strength * 0.7);
                    steps = DoubleToInt(steps * 0.7);
                }

                int x = rng.Next(0, maxTilesX);
                int y = rng.Next(rockHigh, maxTilesY);
                TileRunner(context, x, y, strength, steps, type, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }

            if (context.RemixWorldGen)
            {
                int extraCount = DoubleToInt(area * 0.00013 * 0.4);
                for (int k = 0; k < extraCount; k++)
                {
                    if (context.RockLayerHigh > maxTilesY)
                        continue;

                    int type = rng.Next(10) == 0 ? -2 : -1;
                    int strength = rng.Next(7, 26);
                    int steps = rng.Next(50, 200);
                    double speedX = rng.Next(100, 221) * 0.1;
                    double speedY = rng.Next(-10, 11) * 0.02;
                    int x = rng.Next(0, maxTilesX);
                    int y = rng.Next(rockHigh, maxTilesY);

                    TileRunner(context, x, y, strength, steps, type, addTile: false, speedX, speedY, noYChange: true, overRide: true, ignoreTileType: -1);
                    TileRunner(context, x, y, strength, steps, type, addTile: false, -speedX, -speedY, noYChange: true, overRide: true, ignoreTileType: -1);
                }
            }
        }
    }
}
