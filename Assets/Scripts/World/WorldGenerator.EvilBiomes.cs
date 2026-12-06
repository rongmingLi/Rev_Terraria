using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static bool CanEvilReplace(WorldMap world, int x, int y)
        {
            if (!world.InWorld(x, y)) return false;
            return IsCanBeClearedDuringGeneration(world.GetTileType(x, y));
        }

        private static int FindLowestCloud(WorldGenerationContext context)
        {
            if (context.NoSurfaceSecretSeed) context.LowestCloud = 150;
            if (context.LowestCloud >= 0) return context.LowestCloud;

            var world = context.World;
            int lowest = 0;
            for (int y = 20; y < context.WorldSurface; y++)
            {
                for (int x = 20; x < world.Width - 20; x++)
                {
                    if (world.IsActive(x, y) && IsTileCloud(world.GetTileType(x, y)))
                    {
                        lowest = y;
                        break;
                    }
                }
            }
            context.LowestCloud = lowest;
            return lowest;
        }

        private static bool IsTileNearby(WorldMap world, int x, int y, ushort type, int distance)
        {
            int step = type == 235 ? 3 : 1;
            int maxX = Math.Min(world.Width - 1, x + distance);
            int maxY = Math.Min(world.Height - 1, y + distance);
            int minY = Math.Max(0, y - distance);
            int minX = Math.Max(0, x - distance);

            for (int j = minY; j <= maxY; j += step)
                for (int i = minX; i <= maxX; i += step)
                    if (world.IsActive(i, j) && world.GetTileType(i, j) == type)
                        return true;
            return false;
        }

        private static void Place3x2(WorldMap world, int x, int y, ushort type, int style = 0)
        {
            if (x < 5 || y < 5 || x > world.Width - 5 || y > world.Height - 5) return;

            for (int i = x - 1; i <= x + 1; i++)
            {
                int yTop = (type == 14 && style == 25) ? y : y - 1;
                if (world.IsActive(i, yTop) || (type == 215 && world.Liquid[world.Index(i, yTop)] > 0))
                    return;
                if (type == 26 && !SolidTile(world, i, y + 1))
                    return;
            }

            for (int i = x - 1; i <= x + 1; i++)
            {
                for (int j = y - 1; j <= y; j++)
                {
                    int idx = world.Index(i, j);
                    world.Flags[idx] = 1;
                    world.TileType[idx] = type;
                    world.FrameX[idx] = (short)(style * 54 + (i - (x - 1)) * 18);
                    world.FrameY[idx] = (short)((j - (y - 1)) * 18);
                }
            }
        }

        private static void AddShadowOrb(WorldGenerationContext context, int x, int y, bool shadowOrb = true)
        {
            var world = context.World;
            if (x < 10 || y < 10 || x > world.Width - 10 || y > world.Height - 10) return;

            int frameXOffset = world.IsCrimson ? 36 : 0;
            for (int dx = 0; dx < 2; dx++)
            {
                for (int dy = 0; dy < 2; dy++)
                {
                    int tx = x - 1 + dx;
                    int ty = y - 1 + dy;
                    int idx = world.Index(tx, ty);
                    world.Flags[idx] = 1;
                    world.TileType[idx] = 31;
                    world.FrameX[idx] = (short)(frameXOffset + dx * 18);
                    world.FrameY[idx] = (short)(dy * 18);
                }
            }
        }

        private static void CrimPlaceHearts(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            for (int i = 0; i < context.HeartCount; i++)
            {
                int num = rng.Next(16, 21);
                int cx = context.HeartPos[i].X;
                int cy = context.HeartPos[i].Y;
                for (int x = cx - num / 2; x < cx + num / 2; x++)
                {
                    for (int y = cy - num / 2; y < cy + num / 2; y++)
                    {
                        if (!world.InWorld(x, y)) continue;
                        double dist = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                        if (dist < num * 0.4)
                        {
                            world.SetTile(x, y, context.CrimStone, active: true);
                            world.SetWall(x, y, context.CrimStoneWall);
                        }
                    }
                }
            }
            for (int i = 0; i < context.HeartCount; i++)
            {
                int num = rng.Next(10, 14);
                int cx = context.HeartPos[i].X;
                int cy = context.HeartPos[i].Y;
                for (int x = cx - num / 2; x < cx + num / 2; x++)
                {
                    for (int y = cy - num / 2; y < cy + num / 2; y++)
                    {
                        if (!world.InWorld(x, y)) continue;
                        double dist = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                        if (dist < num * 0.3)
                        {
                            world.ClearTile(x, y);
                            world.SetWall(x, y, context.CrimStoneWall);
                        }
                    }
                }
            }
            for (int i = 0; i < context.HeartCount; i++)
                AddShadowOrb(context, context.HeartPos[i].X, context.HeartPos[i].Y, false);
        }

        private static void CrimVein(WorldGenerationContext context, double posX, double posY, double dirX, double dirY)
        {
            var world = context.World;
            var rng = context.Random;
            double size = rng.Next(15, 26);
            int maxDist = rng.Next(100, 150);
            if (dirY < 0.0) maxDist -= 25;

            double startX = posX, startY = posY;
            double initDirX = dirX, initDirY = dirY;

            while (true)
            {
                size += rng.Next(-50, 51) * 0.02;
                if (size < 15.0) size = 15.0;
                if (size > 25.0) size = 25.0;

                for (int x = (int)(posX - size * 0.5); x < posX + size * 0.5; x++)
                {
                    for (int y = (int)(posY - size * 0.5); y < posY + size * 0.5; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        double dist = Math.Sqrt((x - posX) * (x - posX) + (y - posY) * (y - posY));
                        if (dist < size * 0.2)
                        {
                            world.ClearTile(x, y);
                            world.SetWall(x, y, context.CrimStoneWall);
                        }
                        else if (dist < size * 0.4)
                        {
                            if (world.GetWallType(x, y) != context.CrimStoneWall)
                            {
                                world.SetTile(x, y, context.CrimStone, active: true);
                                world.SetWall(x, y, context.CrimStoneWall);
                            }
                        }
                    }
                }

                dirX += rng.Next(-50, 51) * 0.05;
                dirY += rng.Next(-50, 51) * 0.05;
                if (dirY < initDirY - 0.75) dirY = initDirY - 0.75;
                if (dirY > initDirY + 0.75) dirY = initDirY + 0.75;
                if (dirX < initDirX - 0.75) dirX = initDirX - 0.75;
                if (dirX > initDirX + 0.75) dirX = initDirX + 0.75;

                posX += dirX;
                posY += dirY;
                if (Math.Abs(posX - startX) + Math.Abs(posY - startY) > maxDist)
                    break;
            }

            if (context.HeartCount < context.HeartPos.Length)
                context.HeartPos[context.HeartCount++] = ((int)posX, (int)posY);
        }

        private static void CrimEnt(WorldGenerationContext context, double posX, double posY, int dir)
        {
            var world = context.World;
            var rng = context.Random;
            double size = rng.Next(6, 11);
            double velX = -dir * 2.0;
            double velY = rng.Next(-20, 0) * 0.01;
            double count = 1.0;

            bool running;
            do
            {
                running = count < 20.0;
                size += rng.Next(-10, 11) * 0.02;
                if (size < 6.0) size = 6.0;
                if (size > 10.0) size = 10.0;

                for (int x = (int)(posX - size * 0.5); x < posX + size * 0.5; x++)
                {
                    for (int y = (int)(posY - size * 0.5); y < posY + size * 0.5; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        double dist = Math.Sqrt((x - posX) * (x - posX) + (y - posY) * (y - posY));
                        if (dist < size * 0.5 && world.IsActive(x, y) && world.GetTileType(x, y) == context.CrimStone)
                        {
                            world.ClearTile(x, y);
                            running = true;
                        }
                    }
                }
                posX += velX;
                posY += velY;
                count += 1.0;
            }
            while (running);
        }

        private static void CrimStart(WorldGenerationContext context, int i, int j)
        {
            var world = context.World;
            var rng = context.Random;
            double worldSurface = context.NoSurfaceSecretSeed ? context.RockLayer : context.WorldSurface;
            if (j > worldSurface) j = (int)worldSurface;

            while (j < world.Height - 10 && !SolidTile(world, i, j))
                j++;

            int startY = j;
            double posX = i, posY = j;
            double velX = rng.Next(-20, 21) * 0.1;
            double velY = rng.Next(20, 201) * 0.01;
            int dir = velX < 0.0 ? -1 : 1;
            double radius = rng.Next(15, 26);
            int steerBias = 0;

            while (true)
            {
                radius += rng.Next(-50, 51) * 0.01;
                if (radius < 15.0) radius = 15.0;
                if (radius > 25.0) radius = 25.0;

                for (int x = (int)(posX - radius * 0.5); x < posX + radius * 0.5; x++)
                {
                    for (int y = (int)(posY - radius * 0.5); y < posY + radius * 0.5; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        double dist = Math.Abs(x - posX) + Math.Abs(y - posY);
                        if (y > startY)
                        {
                            if (dist < radius * 0.3)
                            {
                                world.ClearTile(x, y);
                                world.SetWall(x, y, context.CrimStoneWall);
                            }
                            else if (dist < radius * 0.8)
                            {
                                if (world.GetWallType(x, y) != context.CrimStoneWall)
                                    world.SetTile(x, y, context.CrimStone, active: false);
                                if (dist < radius * 0.6)
                                    world.SetWall(x, y, context.CrimStoneWall);
                            }
                        }
                        else if (dist < radius * 0.3 && world.IsActive(x, y))
                        {
                            world.ClearTile(x, y);
                            world.SetWall(x, y, context.CrimStoneWall);
                        }
                    }
                }

                if (posX > i + 50) steerBias = -100;
                if (posX < i - 50) steerBias = 100;
                if (steerBias < 0) velX += rng.Next(20, 51) * -0.01;
                else if (steerBias > 0) velX += rng.Next(20, 51) * 0.01;
                else velX += rng.Next(-50, 51) * 0.01;

                velY += rng.Next(-50, 51) * 0.01;
                if (velY < 0.25) velY = 0.25;
                if (velY > 2.0) velY = 2.0;
                if (velX < -2.0) velX = -2.0;
                if (velX > 2.0) velX = 2.0;

                posX += velX;
                posY += velY;
                if (posY > worldSurface + 100.0) break;
            }

            for (int k = 0; k < 50; k++)
            {
                double r = rng.Next(40, 55);
                int cx = rng.Next(-20, 21) + (int)posX;
                int cy = rng.Next(-20, 21) + (int)posY;
                for (int x = (int)(cx - r * 0.5); x < cx + r * 0.5; x++)
                {
                    for (int y = (int)(cy - r * 0.5); y < cy + r * 0.5; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        double dx = Math.Abs(x - cx) * (rng.Next(-20, 21) * 0.01 + 1.0);
                        double dy = Math.Abs(y - cy) * (rng.Next(-20, 21) * 0.01 + 1.0);
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist < r * 0.25)
                        {
                            world.ClearTile(x, y);
                            world.SetWall(x, y, context.CrimStoneWall);
                        }
                        else if (dist < r * 0.4)
                        {
                            if (world.GetWallType(x, y) != context.CrimStoneWall)
                                world.SetTile(x, y, context.CrimStone, active: false);
                            if (dist < r * 0.35)
                                world.SetWall(x, y, context.CrimStoneWall);
                        }
                    }
                }
            }

            int veinCount = rng.Next(5, 9);
            var veinDirs = new (double X, double Y)[veinCount];
            for (int k = 0; k < veinCount; k++)
            {
                double vx = rng.Next(-20, 21) * 0.15;
                double vy = rng.Next(0, 21) * 0.15;
                int tries = 0;
                bool retry = true;
                while (retry)
                {
                    vx = rng.Next(-20, 21) * 0.15;
                    vy = rng.Next(0, 21) * 0.15;
                    while (Math.Abs(vx) + Math.Abs(vy) < 1.5)
                    {
                        vx = rng.Next(-20, 21) * 0.15;
                        vy = rng.Next(0, 21) * 0.15;
                    }
                    retry = false;
                    for (int l = 0; l < k; l++)
                    {
                        if (vx > veinDirs[l].X - 0.75 && vx < veinDirs[l].X + 0.75 &&
                            vy > veinDirs[l].Y - 0.75 && vy < veinDirs[l].Y + 0.75)
                        {
                            retry = true;
                        }
                    }
                    if (++tries > 10000) break;
                }
                veinDirs[k] = (vx, vy);
                CrimVein(context, (int)posX, (int)posY, vx, vy);
            }

            int minX = world.Width, maxX = 0;
            posX = i;
            posY = startY;
            double moundSize = rng.Next(25, 35);
            double lift = rng.Next(0, 6);
            for (int m = 0; m < 50; m++)
            {
                if (lift > 0.0)
                {
                    double d = rng.Next(10, 30) * 0.01;
                    lift -= d;
                    posY -= d;
                }
                int cx = rng.Next(-2, 3) + (int)posX;
                int cy = rng.Next(-2, 3) + (int)posY;
                for (int x = (int)(cx - moundSize * 0.5); x < cx + moundSize * 0.5; x++)
                {
                    for (int y = (int)(cy - moundSize * 0.5); y < cy + moundSize * 0.5; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        double dx = Math.Abs(x - cx) * (rng.Next(-20, 21) * 0.015 + 1.0);
                        double dy = Math.Abs(y - cy) * (rng.Next(-20, 21) * 0.015 + 1.0);
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist < moundSize * 0.2 * (rng.Next(90, 111) * 0.01))
                        {
                            world.ClearTile(x, y);
                            world.SetWall(x, y, context.CrimStoneWall);
                        }
                        else if (dist < moundSize * 0.45)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (world.GetWallType(x, y) != context.CrimStoneWall)
                                world.SetTile(x, y, context.CrimStone, active: true);
                            if (dist < moundSize * 0.35)
                                world.SetWall(x, y, context.CrimStoneWall);
                        }
                    }
                }
            }

            for (int x = minX; x <= maxX; x++)
            {
                if (x < 0 || x >= world.Width) continue;
                int y = startY;
                while (y < world.Height - 1 && ((world.GetTileType(x, y) == context.CrimStone && world.IsActive(x, y)) || world.GetWallType(x, y) == context.CrimStoneWall))
                    y++;
                int depth = rng.Next(15, 20);
                while (y < world.Height - 1 && !world.IsActive(x, y) && world.GetWallType(x, y) != context.CrimStoneWall && depth > 0)
                {
                    depth--;
                    if (CanEvilReplace(world, x, y))
                        world.SetTile(x, y, context.CrimStone, active: true);
                    y++;
                }
            }

            CrimEnt(context, posX, posY, dir);
        }

        private static void ChasmRunner(WorldGenerationContext context, int startX, int startY, int steps, bool makeOrb = false)
        {
            var world = context.World;
            var rng = context.Random;
            double worldSurface = context.NoSurfaceSecretSeed ? context.RockLayer : context.WorldSurface;

            double posX = startX, posY = startY;
            double velX = rng.Next(-10, 11) * 0.1;
            double velY = rng.Next(11) * 0.2 + 0.5;
            double size = rng.Next(5) + 7;
            double remaining = steps;
            bool flag = !makeOrb;
            bool branched = false;

            while (size > 0.0)
            {
                if (remaining > 0.0)
                {
                    size += rng.Next(3);
                    size -= rng.Next(3);
                    if (size < 7.0) size = 7.0;
                    if (size > 20.0) size = 20.0;
                    if (remaining == 1.0 && size < 10.0) size = 10.0;
                }
                else if (posY > worldSurface + 45.0)
                {
                    size -= rng.Next(4);
                }

                if (remaining > 0.0 && posY <= context.RockLayer)
                    remaining -= 1.0;
                else
                    remaining = -1.0;

                if (!branched && posY > worldSurface + 20.0)
                {
                    branched = true;
                    ChasmRunnerSideways(context, (int)posX, (int)posY, -1, rng.Next(20, 40));
                    ChasmRunnerSideways(context, (int)posX, (int)posY, 1, rng.Next(20, 40));
                }

                if (remaining > 5.0)
                {
                    int minX = Math.Max(0, (int)(posX - size * 0.5));
                    int maxX = Math.Min(world.Width - 1, (int)(posX + size * 0.5));
                    int minY = Math.Max(0, (int)(posY - size * 0.5));
                    int maxY = Math.Min(world.Height, (int)(posY + size * 0.5));
                    for (int x = minX; x < maxX; x++)
                    {
                        for (int y = minY; y < maxY; y++)
                        {
                            if (!CanEvilReplace(world, x, y)) continue;
                            if (Math.Abs(x - posX) + Math.Abs(y - posY) < size * 0.5 * (rng.Next(-10, 11) * 0.015 + 1.0))
                            {
                                ushort t = world.GetTileType(x, y);
                                if (t != 31 && t != 22 && t != 204)
                                    world.ClearTile(x, y);
                            }
                        }
                    }
                }

                if (posY < worldSurface + 45.0 && remaining <= 2.0)
                    remaining = 2.0;

                if (remaining <= 0.0 && !flag)
                {
                    flag = true;
                    if (makeOrb)
                    {
                        AddShadowOrb(context, (int)posX, (int)posY, false);
                    }
                    else
                    {
                        for (int tries = 0; tries < 9999; tries++)
                        {
                            int ax = Math.Max(5, Math.Min(world.Width - 5, rng.Next((int)posX - 25, (int)posX + 25)));
                            int ay = Math.Max(5, Math.Min(world.Height - 5, rng.Next((int)posY - 50, (int)posY)));
                            if (ay > worldSurface)
                            {
                                if (!IsTileNearby(world, ax, ay, 26, 3))
                                    Place3x2(world, ax, ay, 26, 0);
                                if (world.GetTileType(ax, ay) == 26)
                                    break;
                            }
                        }
                    }
                }

                posX += velX;
                posY += velY;
                velX += rng.Next(-10, 11) * 0.01;
                if (velX > 0.3) velX = 0.3;
                if (velX < -0.3) velX = -0.3;

                int eMinX = Math.Max(1, (int)(posX - size * 1.1));
                int eMaxX = Math.Min(world.Width - 1, (int)(posX + size * 1.1));
                int eMinY = Math.Max(0, (int)(posY - size * 1.1));
                int eMaxY = Math.Min(world.Height, (int)(posY + size * 1.1));
                for (int x = eMinX; x < eMaxX; x++)
                {
                    for (int y = eMinY; y < eMaxY; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        if (Math.Abs(x - posX) + Math.Abs(y - posY) < size * 1.1 * (rng.Next(-10, 11) * 0.015 + 1.0))
                        {
                            int idx = world.Index(x, y);
                            if (world.TileType[idx] != context.EbonStone && rng.Next(3, 20) + startY < y)
                                world.Flags[idx] = 1;
                            if (steps <= 5)
                                world.Flags[idx] = 1;
                            if (world.TileType[idx] != 31)
                                world.TileType[idx] = context.EbonStone;
                            if (rng.Next(3, 20) + startY < y)
                                world.SetWall(x, y, context.EbonStoneWall);
                        }
                    }
                }
            }

            if (makeOrb && !flag)
            {
                int ox = Math.Clamp((int)posX, 15, world.Width - 15);
                int oy = Math.Clamp((int)posY, context.WorldSurface + 25, world.Height - 220);
                AddShadowOrb(context, ox, oy, !world.IsCrimson);
            }
        }

        private static void ChasmRunnerSideways(WorldGenerationContext context, int startX, int startY, int direction, int steps)
        {
            var world = context.World;
            var rng = context.Random;
            int randX = rng.Next(10, 21);
            int randY = rng.Next(-10, 10);
            double size = rng.Next(5) + 7;
            double posX = startX, posY = startY;
            double velX = randX * 0.1 * direction;
            double velY = randY * 0.01;
            double remaining = steps;

            while (remaining > 0.0)
            {
                if (remaining > 0.0)
                {
                    size += rng.Next(3);
                    size -= rng.Next(3);
                    if (size < 7.0) size = 7.0;
                    if (size > 20.0) size = 20.0;
                    if (remaining == 1.0 && size < 10.0) size = 10.0;
                }
                else
                {
                    size -= rng.Next(4);
                }

                if (posY > context.RockLayer && remaining > 0.0 && !context.NoSurfaceSecretSeed)
                    remaining = 0.0;

                int minX = Math.Max(1, (int)(posX - size * 0.5));
                int maxX = Math.Min(world.Width - 1, (int)(posX + size * 0.5));
                int minY = Math.Max(0, (int)(posY - size * 0.5));
                int maxY = Math.Min(world.Height, (int)(posY + size * 0.5));
                for (int x = minX; x < maxX; x++)
                {
                    for (int y = minY; y < maxY; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        if (Math.Abs(x - posX) + Math.Abs(y - posY) < size * 0.5 * (rng.Next(-10, 11) * 0.015 + 1.0))
                        {
                            ushort t = world.GetTileType(x, y);
                            if (t != 31 && t != 22 && t != 204)
                                world.ClearTile(x, y);
                        }
                    }
                }

                posX += velX;
                posY += velY;
                velY += rng.Next(-10, 10) * 0.1;
                if (posY < startY - 20) velY += rng.Next(20) * 0.01;
                if (posY > startY + 20) velY += rng.Next(20) * -0.01;

                velX += rng.Next(-10, 11) * 0.01;
                if (direction == 1) { if (velX < 0.5) velX = 0.5; if (velX > 2.0) velX = 2.0; }
                else if (direction == -1) { if (velX > -0.5) velX = -0.5; if (velX < -2.0) velX = -2.0; }

                int eMinX = Math.Max(1, (int)(posX - size * 1.1));
                int eMaxX = Math.Min(world.Width - 1, (int)(posX + size * 1.1));
                int eMinY = Math.Max(0, (int)(posY - size * 1.1));
                int eMaxY = Math.Min(world.Height, (int)(posY + size * 1.1));

                for (int x = eMinX; x < eMaxX; x++)
                {
                    for (int y = eMinY; y < eMaxY; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        if (Math.Abs(x - posX) + Math.Abs(y - posY) < size * 1.1 * (rng.Next(-10, 11) * 0.015 + 1.0))
                        {
                            if (world.GetWallType(x, y) != context.EbonStoneWall)
                            {
                                ushort t = world.GetTileType(x, y);
                                if (!world.IsActive(x, y) || (t != 31 && t != 22 && t != 204))
                                {
                                    world.SetTile(x, y, context.EbonStone, active: true);
                                    if (world.GetWallType(x, y) == 2) world.SetWall(x, y, 0);
                                }
                            }
                        }
                    }
                }

                for (int x = eMinX; x < eMaxX; x++)
                {
                    for (int y = eMinY; y < eMaxY; y++)
                    {
                        if (!CanEvilReplace(world, x, y)) continue;
                        if (Math.Abs(x - posX) + Math.Abs(y - posY) < size * 1.1 * (rng.Next(-10, 11) * 0.015 + 1.0))
                        {
                            if (world.GetWallType(x, y) != context.EbonStoneWall)
                            {
                                ushort t = world.GetTileType(x, y);
                                if (!world.IsActive(x, y) || (t != 31 && t != 22 && t != 204))
                                {
                                    world.SetTile(x, y, context.EbonStone, active: true);
                                    PlaceWall(context, x, y, context.EbonStoneWall, mute: true);
                                }
                            }
                        }
                    }
                }

                if (velY < -0.5) velY = -0.5;
                if (velY > 0.5) velY = 0.5;
                remaining -= 1.0;
            }

            if (rng.Next(3) == 0)
            {
                int x = (int)posX, y = (int)posY;
                if (world.InWorld(x, y))
                {
                    while (y < world.Height - 1 && !world.IsActive(x, y)) y++;
                    TileRunner(context, x, y, rng.Next(2, 6), rng.Next(3, 7), TileID.Demonite, false, 0.0, 0.0, false, true, -1);
                }
            }
        }

        // 1:1 CorruptionAndCrimson (0x1934504..0x1939fc0) — Stage 032
        private static void PassCorruptionAndCrimson(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            double num = context.WorldSurfaceLow;
            double worldSurface = context.WorldSurface;
            if (context.SurfaceIsInSpaceSecretSeed)
                num = FindLowestCloud(context) + 10;

            if (context.NoSurfaceSecretSeed)
            {
                worldSurface = context.RockLayer;
                num = worldSurface * 0.5;
            }

            int jungleMin = maxTilesX, jungleMax = 0;
            int snowMin = maxTilesX, snowMax = 0;
            for (int x = 0; x < maxTilesX; x++)
            {
                for (int y = 0; y < worldSurface; y++)
                {
                    if (world.IsActive(x, y))
                    {
                        ushort type = world.GetTileType(x, y);
                        if (type == TileID.JungleGrass)
                        {
                            if (x < jungleMin) jungleMin = x;
                            if (x > jungleMax) jungleMax = x;
                        }
                        else if (type == TileID.SnowBlock || type == TileID.IceBlock)
                        {
                            if (x < snowMin) snowMin = x;
                            if (x > snowMax) snowMax = x;
                        }
                    }
                }
            }

            int jungleMinBound = jungleMin - 10;
            int jungleMaxBound = jungleMax + 10;
            int snowMinBound = snowMin - 10;
            int snowMaxBound = snowMax + 10;

            double evilCount = maxTilesX * 0.00045;
            int edgeAvoid = 500, dungeonAvoid = 100;
            if (context.RemixWorldGen)
            {
                evilCount *= 2.0;
            }
            else if (context.TenthAnniversaryWorldGen && !context.DontStarveWorldGen)
            {
                edgeAvoid = 1000;
                dungeonAvoid = 200;
            }

            bool hasCrimson = world.IsCrimson || context.DrunkWorldGen;
            if (context.DrunkWorldGen) evilCount *= 0.5;

            int startYBase = (int)num;

            if (hasCrimson)
            {
                for (int c = 0; c < evilCount; c++)
                {
                    int snowLeft = snowMinBound, snowRight = snowMaxBound;
                    int jungleLeft = jungleMinBound, jungleRight = jungleMaxBound;
                    int left = 0, right = 0, center = 0;

                    while (true)
                    {
                        bool valid = true;
                        int spawnProtect;
                        if (context.DrunkWorldGen)
                        {
                            center = context.CrimsonLeft
                                ? rng.Next(edgeAvoid, (int)(maxTilesX * 0.5))
                                : rng.Next((int)(maxTilesX * 0.5), maxTilesX - edgeAvoid);
                            spawnProtect = 100;
                        }
                        else
                        {
                            center = rng.Next(edgeAvoid, maxTilesX - edgeAvoid);
                            spawnProtect = 200;
                        }

                        left = center - rng.Next(200) - 100;
                        right = center + rng.Next(200) + 100;
                        if (left < WorldGenerationContext.EvilBiomeBeachAvoidance)
                            left = WorldGenerationContext.EvilBiomeBeachAvoidance;
                        if (right > maxTilesX - WorldGenerationContext.EvilBiomeBeachAvoidance)
                            right = maxTilesX - WorldGenerationContext.EvilBiomeBeachAvoidance;
                        if (center < left + WorldGenerationContext.EvilBiomeAvoidanceMidFixer)
                            center = left + WorldGenerationContext.EvilBiomeAvoidanceMidFixer;
                        if (center > right - WorldGenerationContext.EvilBiomeAvoidanceMidFixer)
                            center = right - WorldGenerationContext.EvilBiomeAvoidanceMidFixer;

                        if (left < 400 && context.DungeonSide <= 0) left = 400;
                        else if (context.DungeonSide >= 0 && left > maxTilesX - 400) left = maxTilesX - 400;

                        if (left < context.DungeonLocation + dungeonAvoid && right > context.DungeonLocation - dungeonAvoid)
                            valid = false;

                        if (context.RemixWorldGen) { if (valid) break; continue; }

                        if (!context.TenthAnniversaryWorldGen || context.DontStarveWorldGen)
                        {
                            int spawnX = maxTilesX / 2;
                            if ((center > spawnX - spawnProtect && center < spawnX + spawnProtect) ||
                                (left > spawnX - spawnProtect && left < spawnX + spawnProtect) ||
                                (right > spawnX - spawnProtect && right < spawnX + spawnProtect))
                                valid = false;
                        }

                        var desert = context.UndergroundDesertLocation;
                        if (desert.Width > 0 && ((center > desert.X && center < desert.X + desert.Width) ||
                            (left > desert.X && left < desert.X + desert.Width) ||
                            (right > desert.X && right < desert.X + desert.Width)))
                            valid = false;

                        if ((!context.NotTheBeesWorldGen || context.RemixWorldGen) &&
                            jungleLeft < jungleRight && right > jungleLeft && left < jungleRight)
                        {
                            jungleLeft += 2;
                            jungleRight -= 2;
                            continue;
                        }

                        if (snowLeft < snowRight && right > snowLeft && left < snowRight)
                        {
                            snowLeft += 2;
                            snowRight -= 2;
                            continue;
                        }

                        if (valid)
                            break;
                    }

                    if (!context.FlipInfections)
                        CrimStart(context, center, startYBase - 10);

                    int chasmCooldown = 0;
                    for (int x = left; x < right; x++)
                    {
                        if (context.FlipInfections)
                        {
                            if (chasmCooldown > 0) chasmCooldown--;
                            if ((x == center || chasmCooldown == 0) && worldSurface - 1.0 > startYBase)
                            {
                                int cy = startYBase;
                                while (!world.IsActive(x, cy) && world.GetWallType(x, cy) == 0 && cy < worldSurface - 1.0) cy++;
                                if (world.IsActive(x, cy) || world.GetWallType(x, cy) != 0)
                                {
                                    if (x == center) { ChasmRunner(context, center, cy, rng.Next(150) + 150, true); chasmCooldown = 20; }
                                    else if (rng.Next(35) == 0 && chasmCooldown == 0) { ChasmRunner(context, x, cy, rng.Next(50) + 50, true); chasmCooldown = 30; }
                                }
                            }
                        }

                        if (worldSurface - 1.0 > startYBase)
                        {
                            int sy = startYBase;
                            while (!world.IsActive(x, sy) && sy < worldSurface - 1.0) sy++;
                            if (sy < worldSurface - 1.0 && world.IsActive(x, sy))
                            {
                                int depth = rng.Next(10, 14);
                                for (int k = 0; k < depth; k++)
                                {
                                    if (sy + k < maxTilesY && world.IsActive(x, sy + k) && world.GetTileType(x, sy + k) == TileID.JungleGrass &&
                                        x >= left + rng.Next(5) && x < right - rng.Next(5))
                                    {
                                        world.TileType[world.Index(x, sy + k)] = 662;
                                    }
                                }
                            }
                        }
                    }

                    double surfaceY = worldSurface + 40.0;
                    for (int x = left; x < right; x++)
                    {
                        surfaceY += rng.Next(-2, 3);
                        if (surfaceY < worldSurface + 30.0) surfaceY = worldSurface + 30.0;
                        if (surfaceY > worldSurface + 50.0) surfaceY = worldSurface + 50.0;

                        int minY = context.SurfaceIsInSpaceSecretSeed ? 0 : (int)num;
                        for (int y = minY; y < surfaceY; y++)
                        {
                            if ((x <= left + 1 || x >= right - 2) && rng.Next(2) == 0) continue;
                            if ((y < minY + 1.0 || y >= surfaceY - 2.0) && rng.Next(2) == 0) continue;

                            int idx = world.Index(x, y);
                            if (context.NoSurfaceSecretSeed)
                            {
                                if (world.WallType[idx] == 216) world.WallType[idx] = 218;
                                else if (world.WallType[idx] == 187) world.WallType[idx] = 221;
                            }

                            if ((world.Flags[idx] & 1) == 0) continue;

                            if (world.TileType[idx] == TileID.Sand && x >= left + rng.Next(5) && x <= right - rng.Next(5))
                                world.TileType[idx] = 234;

                            if (y >= worldSurface - 1.0)
                            {
                                if (world.TileType[idx] == TileID.Dirt)
                                {
                                    context.GrassSpread = 0;
                                    SpreadGrass(context, x, y, TileID.Dirt, 199, true);
                                }
                                else if (world.TileType[idx] == TileID.Mud)
                                {
                                    context.GrassSpread = 0;
                                    SpreadGrass(context, x, y, TileID.Mud, 662, true);
                                }
                            }

                            if (world.WallType[idx] == 216) world.WallType[idx] = 218;
                            else if (world.WallType[idx] == 187) world.WallType[idx] = 221;

                            ushort t = world.TileType[idx];
                            if (t == TileID.Stone && x >= left + rng.Next(5) && x <= right - rng.Next(5)) world.TileType[idx] = 203;
                            else if (t == TileID.Grass) world.TileType[idx] = 199;
                            else if (t == TileID.JungleGrass) world.TileType[idx] = 662;
                            else if (t == TileID.IceBlock) world.TileType[idx] = 200;
                            else if (t == 396) world.TileType[idx] = 401;
                            else if (t == 397) world.TileType[idx] = 399;
                        }
                    }

                    int altarCount = rng.Next(10, 15);
                    for (int a = 0; a < altarCount; a++)
                    {
                        int tries = 0, range = 0;
                        bool placed = false;
                        while (range <= 100 && !placed)
                        {
                            int ax = rng.Next(left - range, right + range);
                            int ay = rng.Next((int)worldSurface - range / 2, (int)worldSurface + range + 1);
                            while (OceanDepths(world, ax, ay))
                            {
                                ax = rng.Next(left - range, right + range);
                                ay = rng.Next((int)worldSurface - range / 2, (int)worldSurface + range + 1);
                            }
                            if (++tries > 100) { range++; tries = 0; }
                            if (!world.InWorld(ax, ay, 5)) continue;
                            if (world.IsActive(ax, ay))
                            {
                                while (ay > worldSurface && world.IsActive(ax, ay)) ay--;
                            }
                            else
                            {
                                while (ay < maxTilesY - 5 && !world.IsActive(ax, ay)) ay++;
                            }

                            if (range > 10 || (world.IsActive(ax, ay + 1) && world.GetTileType(ax, ay + 1) == 203))
                            {
                                if (!IsTileNearby(world, ax, ay, 26, 3))
                                    Place3x2(world, ax, ay, 26, 1);
                                if (world.GetTileType(ax, ay) == 26)
                                    placed = true;
                            }
                        }
                    }

                    if (context.FlipInfections)
                    {
                        for (int x = left; x < right; x++)
                        {
                            for (int y = 0; y < maxTilesY - 50; y++)
                            {
                                if (!world.IsActive(x, y) || world.GetTileType(x, y) != 31) continue;
                                for (int ox = x - 13; ox < x + 13; ox++)
                                {
                                    if (ox <= 10 || ox >= maxTilesX - 10) continue;
                                    for (int oy = y - 13; oy < y + 13; oy++)
                                    {
                                        if (oy < 0 || oy >= maxTilesY) continue;
                                        int dist = Math.Abs(ox - x) + Math.Abs(oy - y);
                                        if (dist < rng.Next(11) + 9)
                                        {
                                            if (rng.Next(3) != 0 && world.GetTileType(ox, oy) != 31)
                                                world.SetTile(ox, oy, 203, active: true);
                                            if (Math.Abs(ox - x) <= 1 && Math.Abs(oy - y) <= 1)
                                                world.ClearTile(ox, oy);
                                        }
                                        if (world.GetTileType(ox, oy) != 31 && Math.Abs(ox - x) <= rng.Next(3) + 2 && Math.Abs(oy - y) <= rng.Next(3) + 2)
                                            world.ClearTile(ox, oy);
                                    }
                                }
                            }
                        }
                    }
                }

                if (!context.FlipInfections)
                    CrimPlaceHearts(context);
            }

            if (hasCrimson && !context.DrunkWorldGen) return;

            for (int c = 0; c < evilCount; c++)
            {
                int snowLeft = snowMinBound, snowRight = snowMaxBound;
                int jungleLeft = jungleMinBound, jungleRight = jungleMaxBound;
                int left = 0, right = 0, center = 0;

                while (true)
                {
                    bool valid = true;
                    if (context.DrunkWorldGen)
                    {
                        center = context.CrimsonLeft
                            ? rng.Next((int)(maxTilesX * 0.5), maxTilesX - edgeAvoid)
                            : rng.Next(edgeAvoid, (int)(maxTilesX * 0.5));
                    }
                    else
                    {
                        center = rng.Next(edgeAvoid, maxTilesX - edgeAvoid);
                    }

                    left = center - rng.Next(200) - 100;
                    right = center + rng.Next(200) + 100;
                    if (left < WorldGenerationContext.EvilBiomeBeachAvoidance)
                        left = WorldGenerationContext.EvilBiomeBeachAvoidance;
                    if (right > maxTilesX - WorldGenerationContext.EvilBiomeBeachAvoidance)
                        right = maxTilesX - WorldGenerationContext.EvilBiomeBeachAvoidance;
                    if (center < left + WorldGenerationContext.EvilBiomeAvoidanceMidFixer)
                        center = left + WorldGenerationContext.EvilBiomeAvoidanceMidFixer;
                    if (center > right - WorldGenerationContext.EvilBiomeAvoidanceMidFixer)
                        center = right - WorldGenerationContext.EvilBiomeAvoidanceMidFixer;

                    if (left < context.DungeonLocation + dungeonAvoid && right > context.DungeonLocation - dungeonAvoid)
                        valid = false;

                    if (context.RemixWorldGen) { if (valid) break; continue; }

                    if (!context.TenthAnniversaryWorldGen || context.DontStarveWorldGen)
                    {
                        int spawnX = maxTilesX / 2;
                        if ((center > spawnX - 200 && center < spawnX + 200) ||
                            (left > spawnX - 200 && left < spawnX + 200) ||
                            (right > spawnX - 200 && right < spawnX + 200))
                            valid = false;
                    }

                    var desert = context.UndergroundDesertLocation;
                    if (desert.Width > 0 && ((center > desert.X && center < desert.X + desert.Width) ||
                        (left > desert.X && left < desert.X + desert.Width) ||
                        (right > desert.X && right < desert.X + desert.Width)))
                        valid = false;

                    if ((!context.NotTheBeesWorldGen || context.RemixWorldGen) &&
                        jungleLeft < jungleRight && right > jungleLeft && left < jungleRight)
                    {
                        jungleLeft += 2;
                        jungleRight -= 2;
                        continue;
                    }

                    if (snowLeft < snowRight && right > snowLeft && left < snowRight)
                    {
                        snowLeft += 2;
                        snowRight -= 2;
                        continue;
                    }

                    if (valid)
                        break;
                }

                if (context.FlipInfections)
                    CrimStart(context, center, startYBase - 10);

                int chasmCooldown = 0;
                for (int x = left; x < right; x++)
                {
                    if (!context.FlipInfections)
                    {
                        if (chasmCooldown > 0) chasmCooldown--;
                        if (x == center || chasmCooldown == 0)
                        {
                            int cy = Math.Max(5, Math.Min(startYBase, (int)context.WorldSurfaceLow - 20));
                            while (!world.IsActive(x, cy) && world.GetWallType(x, cy) == 0 && cy < worldSurface + 30.0) cy++;
                            if (world.IsActive(x, cy) || world.GetWallType(x, cy) != 0)
                            {
                                if (x == center) { ChasmRunner(context, center, cy, rng.Next(150) + 150, true); chasmCooldown = 20; }
                                else if (rng.Next(35) == 0 && chasmCooldown == 0) { ChasmRunner(context, x, cy, rng.Next(50) + 50, true); chasmCooldown = 30; }
                            }
                        }
                    }

                    if (worldSurface - 1.0 > startYBase)
                    {
                        int sy = startYBase;
                        while (!world.IsActive(x, sy) && sy < worldSurface - 1.0) sy++;
                        if (sy < worldSurface - 1.0 && world.IsActive(x, sy))
                        {
                            int depth = rng.Next(10, 14);
                            for (int k = 0; k < depth; k++)
                            {
                                if (sy + k < maxTilesY && world.IsActive(x, sy + k) && world.GetTileType(x, sy + k) == TileID.JungleGrass &&
                                    x >= left + rng.Next(5) && x < right - rng.Next(5))
                                {
                                    world.TileType[world.Index(x, sy + k)] = 661;
                                }
                            }
                        }
                    }
                }

                double surfaceY = worldSurface + 30.0;
                for (int x = left; x < right; x++)
                {
                    surfaceY += rng.Next(-2, 3);
                    if (surfaceY < worldSurface + 30.0) surfaceY = worldSurface + 30.0;
                    if (surfaceY > worldSurface + 50.0) surfaceY = worldSurface + 50.0;

                    int minY = context.SurfaceIsInSpaceSecretSeed ? 0 : (int)num;
                    for (int y = minY; y < surfaceY; y++)
                    {
                        if ((x <= left + 1 || x >= right - 2) && rng.Next(2) == 0) continue;
                        if ((y < minY + 1.0 || y >= surfaceY - 2.0) && rng.Next(2) == 0) continue;

                        int idx = world.Index(x, y);
                        if (context.NoSurfaceSecretSeed)
                        {
                            if (world.WallType[idx] == 216) world.WallType[idx] = 217;
                            else if (world.WallType[idx] == 187) world.WallType[idx] = 220;
                        }

                        if ((world.Flags[idx] & 1) == 0) continue;

                        if (world.TileType[idx] == TileID.Sand && x >= left + rng.Next(5) && x <= right - rng.Next(5))
                            world.TileType[idx] = 112;

                        if (y >= worldSurface - 1.0)
                        {
                            if (world.TileType[idx] == TileID.Dirt)
                            {
                                context.GrassSpread = 0;
                                SpreadGrass(context, x, y, TileID.Dirt, 23, true);
                            }
                            else if (world.TileType[idx] == TileID.Mud)
                            {
                                context.GrassSpread = 0;
                                SpreadGrass(context, x, y, TileID.Mud, 661, true);
                            }
                        }

                        if (world.WallType[idx] == 216) world.WallType[idx] = 217;
                        else if (world.WallType[idx] == 187) world.WallType[idx] = 220;

                        ushort t = world.TileType[idx];
                        if (t == TileID.Stone && x >= left + rng.Next(5) && x <= right - rng.Next(5)) world.TileType[idx] = 25;
                        else if (t == TileID.Grass) world.TileType[idx] = 23;
                        else if (t == TileID.JungleGrass) world.TileType[idx] = 661;
                        else if (t == TileID.IceBlock) world.TileType[idx] = 163;
                        else if (t == 396) world.TileType[idx] = 400;
                        else if (t == 397) world.TileType[idx] = 398;
                    }
                }

                if (context.FlipInfections)
                {
                    CrimPlaceHearts(context);
                }
                else
                {
                    for (int x = left; x < right; x++)
                    {
                        for (int y = 0; y < maxTilesY - 50; y++)
                        {
                            if (!world.IsActive(x, y) || world.GetTileType(x, y) != 31) continue;
                            for (int ox = x - 13; ox < x + 13; ox++)
                            {
                                if (ox <= 10 || ox >= maxTilesX - 10) continue;
                                for (int oy = y - 13; oy < y + 13; oy++)
                                {
                                    if (oy < 0 || oy >= maxTilesY) continue;
                                    int dist = Math.Abs(ox - x) + Math.Abs(oy - y);
                                    if (dist < rng.Next(11) + 9)
                                    {
                                        if (rng.Next(3) != 0 && world.GetTileType(ox, oy) != 31)
                                            world.SetTile(ox, oy, 25, active: true);
                                        if (world.GetTileType(ox, oy) != 31 && Math.Abs(ox - x) <= 1 && Math.Abs(oy - y) <= 1)
                                            world.ClearTile(ox, oy);
                                    }
                                    if (world.GetTileType(ox, oy) != 31 && Math.Abs(ox - x) <= rng.Next(3) + 2 && Math.Abs(oy - y) <= rng.Next(3) + 2)
                                        world.ClearTile(ox, oy);
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
