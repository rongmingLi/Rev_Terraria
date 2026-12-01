using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 MountainCaveOpenings (0x193bfd4..0x193c208) — Stage 037
        private static void PassMountainCaveOpenings(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            for (int i = 0; i < context.NumMCaves; i++)
            {
                int x = context.MCaveX[i];
                int y = context.MCaveY[i];
                CaveOpenater(context, x, y);
                Cavinator(context, x, y, context.Random.Next(40, 50));
            }
        }

        private static void CaveOpenater(WorldGenerationContext context, int i, int j)
        {
            var world = context.World;
            var rng = context.Random;
            int size = rng.Next(7, 12);
            int dir = rng.Next(2) == 0 ? -1 : 1;
            if (rng.Next(10) != 0)
                dir = i >= world.Width / 2 ? -1 : 1;

            double posX = i, posY = j;
            double velX = dir, velY = 0.0;
            int steps = 100;
            while (steps > 0)
            {
                int ix = Math.Max(0, Math.Min(world.Width - 1, (int)posX));
                int iy = Math.Max(0, Math.Min(world.Height - 1, (int)posY));
                if (world.GetWallType(ix, iy) == 0 || (world.IsActive(ix, iy) && !CanBeClearedDuringGeneration(context, world.GetTileType(ix, iy), ix, iy)))
                    steps = 0;

                int minX = Math.Max(0, (int)(posX - size * 0.5));
                int maxX = Math.Min(world.Width, (int)(posX + size * 0.5));
                int minY = Math.Max(0, (int)(posY - size * 0.5));
                int maxY = Math.Min(world.Height, (int)(posY + size * 0.5));

                int scale = rng.Next(80, 120);
                double radius = size * scale * 0.01 * 0.4;
                for (int k = minX; k < maxX; k++)
                {
                    for (int l = minY; l < maxY; l++)
                    {
                        double dist = Math.Sqrt((k - posX) * (k - posX) + (l - posY) * (l - posY));
                        if (dist < radius && CanBeClearedDuringGeneration(context, world.GetTileType(k, l), k, l))
                            world.ClearTile(k, l);
                    }
                }

                posX += velX;
                posY += velY;
                velX += rng.Next(-10, 11) * 0.05;
                velY += rng.Next(-10, 11) * 0.05;
                if (velX > dir + 0.5) velX = dir + 0.5;
                if (velX < dir - 0.5) velX = dir - 0.5;
                if (velY > 0.0) velY = 0.0;
                if (velY < -0.5) velY = -0.5;
                steps--;
            }
        }

        private static void Cavinator(WorldGenerationContext context, int i, int j, int steps)
        {
            var world = context.World;
            var rng = context.Random;
            int size = rng.Next(7, 15);
            double dirX = rng.Next(2) == 0 ? -1.0 : 1.0;
            int numSteps = rng.Next(20, 40);
            int initVelY = rng.Next(10, 20);
            double posX = i, posY = j;
            double velX = dirX, velY = initVelY * 0.01;

            while (numSteps > 0)
            {
                int minX = Math.Max(0, (int)(posX - size * 0.5));
                int maxX = Math.Min(world.Width, (int)(posX + size * 0.5));
                int minY = Math.Max(0, (int)(posY - size * 0.5));
                int maxY = Math.Min(world.Height, (int)(posY + size * 0.5));

                int scale = rng.Next(80, 120);
                double radius = size * scale * 0.01 * 0.4;
                numSteps--;
                for (int k = minX; k < maxX; k++)
                {
                    for (int l = minY; l < maxY; l++)
                    {
                        double dist = Math.Sqrt((k - posX) * (k - posX) + (l - posY) * (l - posY));
                        if (dist < radius)
                        {
                            ushort t = world.GetTileType(k, l);
                            ushort w = world.GetWallType(k, l);
                            if ((world.IsActive(k, l) && (t == TileID.BlueDungeonBrick || t == TileID.GreenDungeonBrick || t == TileID.PinkDungeonBrick)) ||
                                (w == WallID.BlueDungeonUnsafe || w == WallID.GreenDungeonUnsafe || w == WallID.PinkDungeonUnsafe))
                            {
                                numSteps = 0;
                                break;
                            }
                            if (!world.IsActive(k, l) || (CanBeClearedDuringGeneration(context, t, k, l) && t != TileID.Sand))
                                world.ClearTile(k, l);
                        }
                        if (numSteps == 0) break;
                    }
                    if (numSteps == 0) break;
                }

                posX += velX;
                posY += velY;
                velX += rng.Next(-10, 11) * 0.05;
                velY += rng.Next(-10, 11) * 0.05;
                if (velX > dirX + 0.5) velX = dirX + 0.5;
                if (velX < dirX - 0.5) velX = dirX - 0.5;
                if (velY > 2.0) velY = 2.0;
                if (velY < 0.0) velY = 0.0;
            }

            if (steps > 0 && (int)posY < context.RockLayer + 50.0)
                Cavinator(context, (int)posX, (int)posY, steps - 1);
        }

        // 1:1 BeachesAndOceanCleanup (0x193c20c..0x193d2bc) — Stage 038
        private static void PassBeachesAndOceanCleanup(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed) return;

            var world = context.World;
            var rng = context.Random;
            bool flagLeft = false, flagRight = false;
            if (rng.Next(4) == 0)
            {
                if (rng.Next(2) == 0) flagLeft = true;
                else flagRight = true;
            }

            for (int side = 0; side < 2; side++)
            {
                if (side == 0)
                {
                    int start = rng.Next(WorldGenerationContext.OceanWaterStartRandomMin, WorldGenerationContext.OceanWaterStartRandomMax);
                    if (context.DungeonSide >= 1)
                        start = WorldGenerationContext.OceanWaterForcedJungleLength;

                    int beachLimit = Math.Min(start, context.LeftBeachEnd - 50);
                    int startX = beachLimit - 1;
                    int sy = 0;
                    while (sy < world.Height - 1 && !world.IsActive(startX, sy)) sy++;

                    context.ShellStartYLeft = sy;
                    int waterSurfaceY = sy + rng.Next(1, 5);
                    int step = 0;
                    double depth = 1.0;

                    for (int x = startX; x >= 0; x--)
                    {
                        if (x < 31) depth += 1.0;
                        else { step++; depth = TuneOceanDepth(context, depth, step, flagLeft); }

                        double bottomY = depth + waterSurfaceY + rng.Next(15, 20);
                        if (bottomY > 0.0)
                        {
                            double floorY = depth * 0.75 + waterSurfaceY - 3.0;
                            for (int y = 0; y < bottomY && y < world.Height; y++)
                            {
                                ushort existing = world.IsActive(x, y) ? world.GetTileType(x, y) : (ushort)0;
                                ushort above = (y > 0 && world.IsActive(x, y - 1)) ? world.GetTileType(x, y - 1) : (ushort)0;
                                if (existing == TileID.Containers || existing == TileID.Containers2 ||
                                    above == TileID.Containers || above == TileID.Containers2 ||
                                    IsDungeonWall(world.GetWallType(x, y)))
                                    continue;
                                int idx = world.Index(x, y);
                                if (y < floorY)
                                {
                                    world.ClearTile(x, y);
                                    if (y > waterSurfaceY)
                                    {
                                        world.Liquid[idx] = 255;
                                        world.LiquidType[idx] = 0;
                                    }
                                }
                                else if (y > waterSurfaceY)
                                {
                                    world.SetTile(x, y, TileID.Sand, active: true);
                                }
                                else if (y == waterSurfaceY)
                                {
                                    world.Liquid[idx] = 127;
                                    if (context.ShellStartXLeft == 0)
                                        context.ShellStartXLeft = x;
                                }
                                world.SetWall(x, y, 0);
                            }
                        }
                    }
                }
                else
                {
                    int start = world.Width - rng.Next(WorldGenerationContext.OceanWaterStartRandomMin, WorldGenerationContext.OceanWaterStartRandomMax);
                    if (context.DungeonSide <= -1)
                        start = world.Width - WorldGenerationContext.OceanWaterForcedJungleLength;

                    int startX = Math.Max(start, context.RightBeachStart + 50);
                    int sy = 0;
                    while (sy < world.Height - 1 && !world.IsActive(startX, sy)) sy++;

                    context.ShellStartXRight = 0;
                    context.ShellStartYRight = sy;
                    int waterSurfaceY = sy + rng.Next(1, 5);
                    int step = 0;
                    double depth = 1.0;

                    for (int x = startX; x < world.Width; x++)
                    {
                        if (x >= world.Width - 30) depth += 1.0;
                        else { step++; depth = TuneOceanDepth(context, depth, step, flagRight); }

                        double bottomY = depth + waterSurfaceY + rng.Next(15, 20);
                        if (bottomY > 0.0)
                        {
                            double floorY = depth * 0.75 + waterSurfaceY - 3.0;
                            for (int y = 0; y < bottomY && y < world.Height; y++)
                            {
                                ushort existing = world.IsActive(x, y) ? world.GetTileType(x, y) : (ushort)0;
                                ushort above = (y > 0 && world.IsActive(x, y - 1)) ? world.GetTileType(x, y - 1) : (ushort)0;
                                if (existing == TileID.Containers || existing == TileID.Containers2 ||
                                    above == TileID.Containers || above == TileID.Containers2 ||
                                    IsDungeonWall(world.GetWallType(x, y)))
                                    continue;
                                int idx = world.Index(x, y);
                                if (y < floorY)
                                {
                                    world.ClearTile(x, y);
                                    if (y > waterSurfaceY)
                                    {
                                        world.Liquid[idx] = 255;
                                        world.LiquidType[idx] = 0;
                                    }
                                }
                                else if (y > waterSurfaceY)
                                {
                                    world.SetTile(x, y, TileID.Sand, active: true);
                                }
                                else if (y == waterSurfaceY)
                                {
                                    world.Liquid[idx] = 127;
                                    if (context.ShellStartXRight == 0)
                                        context.ShellStartXRight = x;
                                }
                                world.SetWall(x, y, 0);
                            }
                        }
                    }
                }
            }
        }

        private static double TuneOceanDepth(WorldGenerationContext context, double currentDepth, int x, bool doubleDepth)
        {
            var rng = context.Random;
            double mult;
            if (x <= 2) mult = doubleDepth ? 0.001 : 0.2;
            else if (x <= 5) mult = doubleDepth ? 0.002 : 0.15;
            else if (x <= 8) mult = doubleDepth ? 0.004 : 0.1;
            else if (x <= 14) mult = doubleDepth ? 0.007 : 0.07;
            else if (x <= 49) mult = doubleDepth ? 0.01 : 0.05;
            else if (x <= 74) mult = doubleDepth ? 0.014 : 0.04;
            else if (x <= 99) mult = doubleDepth ? 0.019 : 0.03;
            else if (x <= 124) mult = doubleDepth ? 0.027 : 0.02;
            else if (x <= 149) mult = doubleDepth ? 0.038 : 0.01;
            else if (x <= 174) mult = doubleDepth ? 0.005 : 0.052;
            else if (x <= 199) mult = doubleDepth ? 0.08 : 0.001;
            else if (x <= 229) mult = doubleDepth ? 0.12 : 0.01;
            else if (x <= 234) mult = doubleDepth ? 0.16 : 0.05;
            else if (x <= 239) mult = doubleDepth ? 0.27 : 0.1;
            else if (x <= 244) mult = doubleDepth ? 0.43 : 0.05;
            else if (x <= 254) mult = doubleDepth ? 0.6 : 0.01;
            else return currentDepth;

            return currentDepth + rng.Next(10, 20) * mult;
        }

        // 1:1 OceanCaves (0x193e4f0..0x193ea08) — Stage 041
        private static void PassOceanCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.RoundLandmassesSecretSeed || context.NoSurfaceSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxValue = context.RemixWorldGen ? 2 : 3;

            for (int i = 0; i < 2; i++)
            {
                bool rightSide = false;
                if (i == 0)
                {
                    if (context.DungeonSide >= 1) continue;
                }
                else
                {
                    if (context.DungeonSide <= -1) return;
                    rightSide = true;
                }

                if (rng.Next(maxValue) == 0 || context.DrunkWorldGen || context.TenthAnniversaryWorldGen)
                {
                    int x = rightSide ? rng.Next(world.Width - 95, world.Width - 55) : rng.Next(55, 95);
                    int y = 0;
                    while (y < world.Height - 1 && !world.IsActive(x, y)) y++;
                    OceanCave(context, x, y);
                }
            }
        }

        private static bool BadOceanCaveTile(WorldMap world, int x, int y)
        {
            if (!world.InWorld(x, y, 5)) return true;
            if (IsDungeonWall(world.GetWallType(x, y))) return true;
            ushort t = world.IsActive(x, y) ? world.GetTileType(x, y) : (ushort)0;
            ushort above = world.IsActive(x, y - 1) ? world.GetTileType(x, y - 1) : (ushort)0;
            if (t == TileID.Containers || t == TileID.Containers2 || t == TileID.DemonAltar || t == TileID.LihzahrdAltar || t == TileID.Heart)
                return true;
            if (above == TileID.Containers || above == TileID.Containers2 || above == TileID.DemonAltar || above == TileID.LihzahrdAltar || above == TileID.Heart)
                return true;
            return t == TileID.BlueDungeonBrick || t == TileID.GreenDungeonBrick || t == TileID.PinkDungeonBrick ||
                   t == 226 || t == 151 || t == 203 || t == 25;
        }

        private static void OceanCave(WorldGenerationContext context, int startX, int startY)
        {
            var world = context.World;
            var rng = context.Random;
            if (context.NumOceanCaveTreasure >= context.MaxOceanCaveTreasure)
                context.NumOceanCaveTreasure = 0;

            double num = rng.NextDouble();
            double initVelX = startX >= world.Width / 2 ? (num * -0.5 - 0.35) : (num * 0.25 + 0.25);
            double num3 = rng.NextDouble();
            int initRadius = rng.Next(17, 25);
            int initSteps = rng.Next(600, 800);
            if (initSteps < 1 || initRadius < 5)
            {
                context.NumOceanCaveTreasure++;
                return;
            }

            bool hitDungeon = false;
            double posX = startX, posY = startY;
            double velX = initVelX, velY = num3 * 0.25 + 0.4;
            int minWaterY = startY - 10;
            int maxDropY = startY + 30;
            double radius = initRadius;
            double steps = initSteps;
            bool firstIter = true;
            bool dropping = true;

            while (steps > 0.0 && radius > 4.0)
            {
                if (hitDungeon || (posX > WorldGenerationContext.BeachBordersWidth - 50 && posX < world.Width - WorldGenerationContext.BeachBordersWidth + 50))
                {
                    radius *= 0.96;
                    steps *= 0.96;
                }

                bool wideEnough = radius >= 6.0 && steps >= 20.0;
                double rRand = rng.NextDouble();
                double rDecay = firstIter ? 0.01 : 0.02;
                double sDecay = firstIter ? -0.5 : -1.0;

                if (wideEnough)
                    context.OceanCaveTreasure[context.NumOceanCaveTreasure] = ((int)posX, (int)posY);

                radius -= rRand * rDecay + rDecay;
                double box = radius * 3.0;
                int minX = Math.Max(1, (int)(posX - box));
                int maxX = Math.Min(world.Width - 1, (int)(posX + box));
                int minY = Math.Max(1, (int)(posY - box));
                int maxY = Math.Min(world.Height - 1, (int)(posY + box));
                steps += sDecay;

                double sRatio = steps / 100.0;
                double rRatio = (radius - 4.0) / 5.0;
                double innerR = radius * 0.5 + 1.0;
                double outerR = radius * 1.5 + 1.0;
                double hardR = radius * 1.1 + 1.0;
                double liqR = radius * 1.3 + 1.0;
                int centerX = (int)posX;
                bool doStalactite = true;

                for (int x = minX; x < maxX; x++)
                {
                    bool sideA = (initVelX > 0.0 && x < posX) || (initVelX < 0.0 && x > posX);
                    bool sideB = (initVelX > 0.0 && x > startX) || (initVelX < 0.0 && x < startX);
                    for (int y = minY; y < maxY; y++)
                    {
                        if (!hitDungeon)
                            hitDungeon = context.DualDungeonsSecretSeed && context.Structures.IntersectsAnyPotentialDungeonBounds(x, y, 5);
                        if (BadOceanCaveTile(world, x, y)) continue;

                        double dist = Math.Sqrt((x - posX) * (x - posX) + (y - posY) * (y - posY));
                        if (wideEnough && dist < innerR)
                        {
                            world.TileType[world.Index(x, y)] = 264;
                            world.ClearTile(x, y);
                        }
                        else if (dist < outerR && world.GetTileType(x, y) != 264)
                        {
                            if (posY > y)
                            {
                                if (sideA)
                                {
                                    if (dist < hardR)
                                    {
                                        world.TileType[world.Index(x, y)] = 397;
                                        if (world.Liquid[world.Index(x, y)] == 255) world.SetWall(x, y, 0);
                                    }
                                    else if (world.GetTileType(x, y) != 397)
                                    {
                                        world.TileType[world.Index(x, y)] = TileID.Sand;
                                    }
                                }
                            }
                            else if (sideB)
                            {
                                if (world.Liquid[world.Index(x, y)] == 255) world.SetWall(x, y, 0);
                                world.SetTile(x, y, TileID.Sand, active: true);
                                if (doStalactite && x == centerX)
                                {
                                    int h1 = rng.Next(3) + 50;
                                    int h2 = rng.Next(3) + 43;
                                    int w = rng.Next(3) + 20;
                                    int wL = initVelX < 0.0 ? w : 0;
                                    int wR = initVelX < 0.0 ? 0 : w;
                                    if (steps < 100.0) { h1 = (int)(sRatio * h1); h2 = (int)(sRatio * h2); }
                                    if (radius < 9.0) { h1 = (int)(rRatio * h1); h2 = (int)(rRatio * h2); }
                                    for (int k = centerX - wL; k <= centerX + wR; k++)
                                    {
                                        for (int l = y; l < y + h1; l++)
                                        {
                                            if (BadOceanCaveTile(world, k, l)) continue;
                                            if (l > y + h2 && SolidTile(world, k, l) && world.GetTileType(k, l) != TileID.Sand) break;
                                            world.SetTile(k, l, (ushort)(l > y + h2 ? 397 : TileID.Sand), active: true);
                                            if (rng.Next(3) == 0 && !BadOceanCaveTile(world, k - 1, l)) world.SetTile(k - 1, l, TileID.Sand, active: true);
                                            if (rng.Next(3) == 0 && !BadOceanCaveTile(world, k + 1, l)) world.SetTile(k + 1, l, TileID.Sand, active: true);
                                        }
                                    }
                                    doStalactite = false;
                                }
                            }
                        }

                        if (y > minWaterY && dist < liqR)
                        {
                            int liqIdx = world.Index(x, y);
                            world.Liquid[liqIdx] = 255;
                            world.LiquidType[liqIdx] = 0;
                        }
                        if (doStalactite && x == centerX && posY < y)
                        {
                            doStalactite = false;
                            for (int k = x - 2; k <= x + 2; k++)
                                for (int l = y; l < y + 100; l++)
                                    if (!BadOceanCaveTile(world, k, l))
                                    {
                                        int liqIdx = world.Index(k, l);
                                        world.Liquid[liqIdx] = 255;
                                        world.LiquidType[liqIdx] = 0;
                                    }
                        }
                    }
                }

                posX += velX;
                posY += velY;
                velX += rng.NextDouble() * 0.1 - 0.05;
                velY += rng.NextDouble() * 0.1 - 0.05;

                if (dropping)
                {
                    dropping = posY <= (context.WorldSurface * 2.0 + context.RockLayer) / 3.0 || posY <= maxDropY;
                    velY = Math.Max(0.35, Math.Min(1.0, velY));
                }
                else
                {
                    if (posX < world.Width / 2.0) { if (velX < 0.5) velX += 0.02; }
                    else if (velX > -0.5) { velX -= 0.02; }

                    if (wideEnough)
                    {
                        if (posY < (context.WorldSurface * 4.0 + context.RockLayer) / 5.0)
                            velY = (velY < 0.0 ? velY * 0.97 : velY) + 0.02;
                        else if (velY > -0.1)
                            velY = velY * 0.99 - 0.01;
                    }
                    else
                    {
                        velY = (velY < 0.0 ? velY * 0.95 : velY) + 0.04;
                    }
                    velY = Math.Max(-1.0, Math.Min(1.0, velY));
                }

                firstIter = false;
                if (posX < world.Width / 2.0) velX = Math.Max(num3, Math.Min(1.0, velX));
                else velX = Math.Max(-1.0, Math.Min(-0.1, velX));
            }
            context.NumOceanCaveTreasure++;
        }
    }
}
