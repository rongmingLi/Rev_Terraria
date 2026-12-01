using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static double ClampDouble(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static (double X, double Y) DigTunnel(
            WorldGenerationContext context,
            double x,
            double y,
            double xDir,
            double yDir,
            int steps,
            int size,
            bool wet = false)
        {
            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            x = ClampDouble(x, size + 1.0, maxTilesX - size - 1.0);
            y = ClampDouble(y, size + 1.0, maxTilesY - size - 1.0);

            double xV = 0.0;
            double yV = 0.0;

            for (int step = 0; step < steps; step++)
            {
                int minX = DoubleToInt(x - size);
                int maxX = DoubleToInt(x + size);
                int minY = DoubleToInt(y - size);
                int maxY = DoubleToInt(y + size);

                for (int tx = minX; tx <= maxX; tx++)
                {
                    for (int ty = minY; ty <= maxY; ty++)
                    {
                        double threshold = size * (1.0 + rng.Next(-10, 11) * 0.005);
                        if (Math.Abs(tx - x) + Math.Abs(ty - y) < threshold &&
                            tx >= 0 && ty >= 0 && tx < maxTilesX && ty < maxTilesY)
                        {
                            int idx = world.Index(tx, ty);
                            world.Flags[idx] &= unchecked((byte)~1);
                            if (wet)
                            {
                                world.Liquid[idx] = 255;
                                world.LiquidType[idx] = 0;
                            }
                        }
                    }
                }

                x = ClampDouble(x + rng.Next(-50, 51) * 0.03, size * 0.6, size * 2.0);
                xV = ClampDouble(xV + rng.Next(-20, 21) * 0.01, -1.0, 1.0);
                yV = ClampDouble(yV + rng.Next(-20, 21) * 0.01, -1.0, 1.0);
                x += (xV + xDir) * 0.6;
                y += (yV + yDir) * 0.6;
            }

            return (x, y);
        }

        // 1:1 WorldGen.Caverer (0x18dcbfc)
        private static void Caverer(WorldGenerationContext context, int x, int y)
        {
            var rng = context.Random;
            int mode = rng.Next(2);

            if (mode == 0)
            {
                int count = rng.Next(7, 9);
                double vxMag = rng.Next(100) * 0.01;
                double vx = rng.Next(2) == 0 ? -vxMag : vxMag;
                double vyMag = 1.0 - vxMag;
                double vy = rng.Next(2) == 0 ? -vyMag : vyMag;

                double px = x;
                double py = y;
                for (int i = 0; i < count; i++)
                {
                    int steps = rng.Next(6, 20);
                    int size = rng.Next(4, 9);
                    (px, py) = DigTunnel(context, px, py, vx, vy, steps, size, wet: false);

                    int dvx = rng.Next(-20, 21);
                    int dvy = rng.Next(-20, 21);
                    vx = ClampDouble(vx + dvx * 0.1, -1.5, 1.5);
                    vy = ClampDouble(vy + dvy * 0.1, -1.5, 1.5);

                    int strength = rng.Next(5, 10);
                    int runnerSteps = rng.Next(10, 20);
                    TileRunner(context, DoubleToInt(px), DoubleToInt(py), strength, runnerSteps, -1, addTile: false, 0.0, 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
                }
            }
            else if (mode == 1)
            {
                int count = rng.Next(15, 30);
                double vxMag = rng.Next(100) * 0.01;
                double vx = rng.Next(2) == 0 ? -vxMag : vxMag;
                double vyMag = 1.0 - vxMag;
                double vy = rng.Next(2) == 0 ? -vyMag : vyMag;

                double px = x;
                double py = y;
                for (int i = 0; i < count; i++)
                {
                    int steps = rng.Next(5, 15);
                    int size = rng.Next(2, 6);
                    (px, py) = DigTunnel(context, px, py, vx, vy, steps, size, wet: true);

                    int dvx = rng.Next(-20, 21);
                    int dvy = rng.Next(-20, 21);
                    vx = ClampDouble(vx + dvx * 0.1, -1.5, 1.5);
                    vy = ClampDouble(vy + dvy * 0.1, -1.5, 1.5);
                }
            }
        }

        // 1:1 WorldGen.WavyCaverer (0x18cdfd8)
        private static void WavyCaverer(WorldGenerationContext context, int i, int j, int length, int type = -1, double heightScale = 1.0, double waveSpeed = 1.0)
        {
            var world = context.World;
            var rng = context.Random;

            double posX = i;
            double baseY = j;
            int dir = rng.Next(2);
            int baseHeight = rng.Next(11) + 15;
            int rampSteps = rng.Next(2) + 1;
            int edgeRamp = (int)Math.Ceiling((double)baseHeight / rampSteps);
            int slope = rng.NextDouble() * 3.0 - 1.0 > 0.0 ? 1 : -1;
            if (length < 1)
                return;

            double stepDir = (world.Width / 2 < i) ? -1.0 : 1.0;
            double amp = 1.0;
            double freq = 1.0;
            int height = dir + 2;
            int waveIdx = 0;

            for (int step = 0; step < length; step++)
            {
                posX += stepDir;
                if (step >= edgeRamp && step < length - edgeRamp)
                {
                    amp = Math.Min(2.0, Math.Max(0.5, 1.0 + (rng.NextDouble() - 0.5) * 0.25));
                    waveIdx++;
                    freq = Math.Min(1.1, Math.Max(0.9, freq + (rng.NextDouble() - 0.5) * 0.02));
                }

                double waveY = baseY + Math.Sin(waveIdx * 0.1 * freq * waveSpeed) * amp * heightScale + waveIdx * slope;
                int curHeight;
                if (step < edgeRamp)
                    curHeight = Math.Min(baseHeight + 2, height + rampSteps);
                else if (step >= length - edgeRamp)
                    curHeight = Math.Max(length - step, height - rampSteps);
                else
                    curHeight = height;

                int topOffset = (curHeight + dir + 2) / 4;
                double drawY = waveY - topOffset;

                for (int dy = 0; dy < curHeight; dy++)
                {
                    int tx = DoubleToInt(posX);
                    int ty = DoubleToInt(drawY) + dy;
                    if (tx >= 20 && tx < world.Width - 20 && ty >= 20 && ty < world.Height - 20)
                    {
                        int idx = world.Index(tx, ty);
                        if (type >= 0)
                        {
                            world.Flags[idx] |= 1;
                            world.TileType[idx] = (ushort)type;
                        }
                        else
                        {
                            world.Flags[idx] &= unchecked((byte)~1);
                            world.TileType[idx] = 0;
                        }
                    }
                }

                height = curHeight;
            }
        }

        // 016 · SurfaceCaves (0x1920c68)
        private static void PassSurfaceCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            int count1 = DoubleToInt(maxTilesX * 0.002);
            int count2 = DoubleToInt(maxTilesX * 0.0007);
            int count3 = DoubleToInt(maxTilesX * 0.0003);
            if (context.RemixWorldGen)
            {
                count1 *= 3;
                count2 *= 3;
                count3 *= 3;
            }

            int avoid2 = WorldGenerationContext.SurfaceCavesBeachAvoidance2;

            for (int k = 0; k < count1; k++)
            {
                int x;
                do
                {
                    x = rng.Next(0, maxTilesX);
                } while ((x > maxTilesX * 0.45 && x < maxTilesX * 0.55) || x < avoid2 + 20 || x > maxTilesX - avoid2 - 20);

                int y = 0;
                while (y < context.WorldSurfaceHigh && !world.IsActive(x, y))
                    y++;

                if (y < context.WorldSurfaceHigh)
                {
                    int strength = rng.Next(3, 6);
                    int steps = rng.Next(5, 50);
                    double speedX = rng.Next(-10, 11) * 0.1;
                    TileRunner(context, x, y, strength, steps, -1, addTile: false, speedX, 1.0, noYChange: false, overRide: true, ignoreTileType: -1);
                }
            }

            for (int k = 0; k < count2; k++)
            {
                int x;
                do
                {
                    x = rng.Next(0, maxTilesX);
                } while ((x > maxTilesX * 0.43 && x < maxTilesX * 0.57) || x < avoid2 + 20 || x > maxTilesX - avoid2 - 20);

                int y = 0;
                while (y < context.WorldSurfaceHigh && !world.IsActive(x, y))
                    y++;

                if (y < context.WorldSurfaceHigh)
                {
                    int strength = rng.Next(12, 25);
                    int steps = rng.Next(150, 500);
                    double speedX = rng.Next(-10, 11) * 0.1;
                    TileRunner(context, x, y, strength, steps, -1, addTile: false, speedX, 4.0, noYChange: false, overRide: true, ignoreTileType: -1);

                    int strength2 = rng.Next(8, 17);
                    int steps2 = rng.Next(60, 200);
                    double speedX2 = rng.Next(-10, 11) * 0.1;
                    TileRunner(context, x, y, strength2, steps2, -1, addTile: false, speedX2, 2.0, noYChange: false, overRide: true, ignoreTileType: -1);

                    int strength3 = rng.Next(5, 13);
                    int steps3 = rng.Next(40, 170);
                    double speedX3 = rng.Next(-10, 11) * 0.1;
                    TileRunner(context, x, y, strength3, steps3, -1, addTile: false, speedX3, 2.0, noYChange: false, overRide: true, ignoreTileType: -1);
                }
            }

            for (int k = 0; k < count3; k++)
            {
                int x;
                do
                {
                    x = rng.Next(0, maxTilesX);
                } while ((x > maxTilesX * 0.4 && x < maxTilesX * 0.6) || x < avoid2 + 20 || x > maxTilesX - avoid2 - 20);

                int y = 0;
                while (y < context.WorldSurfaceHigh && !world.IsActive(x, y))
                    y++;

                if (y < context.WorldSurfaceHigh)
                {
                    int strength = rng.Next(7, 12);
                    int steps = rng.Next(150, 250);
                    TileRunner(context, x, y, strength, steps, -1, addTile: false, 0.0, 1.0, noYChange: false, overRide: true, ignoreTileType: -1);
                }
            }

            int caverCount = DoubleToInt(maxTilesX / 4200.0 * 5.0);
            for (int k = 0; k < caverCount; k++)
            {
                int minY = Math.Min(DoubleToInt(world.RockLayer) + 100, maxTilesY - 400);
                int maxY = maxTilesY - 400;
                int x = rng.Next(avoid2, maxTilesX - avoid2);
                int y = rng.Next(minY, maxY);
                Caverer(context, x, y);
            }
        }

        // 017 · WavyCaves (0x1922264)
        private static void PassWavyCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || !context.DontStarveWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            double scale = world.Width / 4200.0;
            int count = DoubleToInt(scale * scale * 35.0);
            if (context.RemixWorldGen)
                count /= 3;

            int lastY = 0;
            for (int k = 0; k < count; k++)
            {
                double t = (double)k / count;
                int y;
                int tries = 100;
                do
                {
                    y = rng.Next(DoubleToInt(context.WorldSurface) + 100, context.UnderworldY - 100);
                    tries--;
                } while (Math.Abs(y - lastY) < 80 && tries > 0);

                int x = DoubleToInt(t * (world.Width - 160)) + 80;
                int length = rng.Next(3, 6) + 12;
                double ampScale = rng.NextDouble() + 0.25;
                int waveLen = rng.Next(300, 500);
                WavyCaverer(context, x, y, waveLen, -1, ampScale, length);
                lastY = y;
            }
        }

        // 018 · IceBiome (0x19227b4)
        private static void PassIceBiome(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;

            context.SnowTop = DoubleToInt(context.WorldSurface);
            int lava = context.LavaLine;
            int randDepth = rng.Next(160, 200);
            int snowEndY;
            if (context.RemixWorldGen)
            {
                lava = world.Height - 250;
                snowEndY = lava - rng.Next(160, 200);
            }
            else
            {
                snowEndY = lava - randDepth;
            }

            int maxY = lava - 140;
            if (maxY < 0)
                return;

            int minX = context.SnowOriginLeft;
            int maxX = context.SnowOriginRight;

            for (int y = 0; y <= maxY; y++)
            {
                minX += rng.Next(-4, 4);
                maxX += rng.Next(-3, 5);

                if (y > 0)
                {
                    minX = (context.SnowMinX[y - 1] + minX) / 2;
                    maxX = (context.SnowMaxX[y - 1] + maxX) / 2;
                }

                int shift = rng.Next(4) == 0 ? 1 : 0;
                if (context.DungeonSide < 0)
                {
                    minX -= shift;
                    maxX -= shift;
                }
                else
                {
                    minX += shift;
                    maxX += shift;
                }

                context.SnowMinX[y] = minX;
                context.SnowMaxX[y] = maxX;

                for (int x = minX; x < maxX; x++)
                {
                    if (y < snowEndY)
                    {
                        int idx = world.Index(x, y);
                        if (world.WallType[idx] == WallID.DirtUnsafe)
                            world.WallType[idx] = WallID.SnowWallUnsafe;

                        ushort t = world.TileType[idx];
                        if (t == TileID.Dirt || t == TileID.Grass || t == TileID.CorruptGrass || t == TileID.ClayBlock || t == TileID.Sand)
                            world.TileType[idx] = TileID.SnowBlock;
                        else if (t == TileID.Stone)
                            world.TileType[idx] = TileID.IceBlock;
                    }
                    else
                    {
                        int depth = y + rng.Next(-3, 4);
                        if (rng.Next(3) == 0)
                            depth += rng.Next(-4, 5);

                        if (depth >= 0)
                        {
                            if (depth >= 51)
                                depth = 50 - rng.Next(3);
                        }
                        else
                        {
                            depth = rng.Next(3);
                        }

                        for (int dy = 0; dy < depth; dy++)
                        {
                            int ty = y + dy;
                            int idx = world.Index(x, ty);
                            if (world.WallType[idx] == WallID.DirtUnsafe)
                                world.WallType[idx] = WallID.SnowWallUnsafe;

                            ushort t = world.TileType[idx];
                            if (t == TileID.Dirt || t == TileID.Grass || t == TileID.CorruptGrass || t == TileID.ClayBlock || t == TileID.Sand)
                                world.TileType[idx] = TileID.SnowBlock;
                            else if (t == TileID.Stone)
                                world.TileType[idx] = TileID.IceBlock;
                        }
                    }
                }

                if (context.SnowBottom < y)
                    context.SnowBottom = y;
            }
        }

        // 019 · Grass (0x1923500)
        private static void PassGrass(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            double count = (double)(maxTilesX * maxTilesY) * 0.002;
            int surfLow = DoubleToInt(context.WorldSurfaceLow);
            int surfHigh = DoubleToInt(context.WorldSurfaceHigh);

            for (int k = 0; k < count; k++)
            {
                int x1 = rng.Next(1, maxTilesX - 1);
                int y1 = rng.Next(surfLow, surfHigh);
                if (y1 >= maxTilesY) y1 = maxTilesY - 2;

                if (world.IsActive(x1 - 1, y1) && world.TileType[world.Index(x1 - 1, y1)] == TileID.Dirt &&
                    world.IsActive(x1 + 1, y1) && world.TileType[world.Index(x1 + 1, y1)] == TileID.Dirt &&
                    world.IsActive(x1, y1 - 1) && world.TileType[world.Index(x1, y1 - 1)] == TileID.Dirt &&
                    world.IsActive(x1, y1 + 1) && world.TileType[world.Index(x1, y1 + 1)] == TileID.Dirt)
                {
                    int idx = world.Index(x1, y1);
                    world.Flags[idx] |= 1;
                    world.TileType[idx] = TileID.Grass;
                }

                int x2 = rng.Next(1, maxTilesX - 1);
                int y2 = rng.Next(5, surfLow);
                if (y2 >= maxTilesY) y2 = maxTilesY - 2;

                if (world.IsActive(x2 - 1, y2) && world.TileType[world.Index(x2 - 1, y2)] == TileID.Dirt &&
                    world.IsActive(x2 + 1, y2) && world.TileType[world.Index(x2 + 1, y2)] == TileID.Dirt &&
                    world.IsActive(x2, y2 - 1) && world.TileType[world.Index(x2, y2 - 1)] == TileID.Dirt &&
                    world.IsActive(x2, y2 + 1) && world.TileType[world.Index(x2, y2 + 1)] == TileID.Dirt)
                {
                    int idx = world.Index(x2, y2);
                    world.Flags[idx] |= 1;
                    world.TileType[idx] = TileID.Grass;
                }
            }
        }
    }
}
