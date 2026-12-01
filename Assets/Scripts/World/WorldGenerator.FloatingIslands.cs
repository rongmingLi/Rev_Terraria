using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static bool WillWaterPlacedHereStayPut(WorldMap world, int x, int y)
        {
            return NeighborSupportsWater(world, x, y + 1)
                && NeighborSupportsWater(world, x - 1, y)
                && NeighborSupportsWater(world, x + 1, y);
        }

        private static bool NeighborSupportsWater(WorldMap world, int x, int y)
        {
            if (x < 0 || x >= world.Width || y < 0 || y >= world.Height) return false;
            int idx = world.Index(x, y);
            if ((world.Flags[idx] & 1) != 0 && (IsTileSolid(world.TileType[idx]) || world.TileType[idx] == TileID.Platforms))
                return true;
            return world.Liquid[idx] == 255;
        }

        // 1:1 FloatingIslands (0x1928b70..0x1929ca8) — Stage 026
        private static void PassFloatingIslands(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            context.NumIslandHouses = 0;

            int islandCount = (int)((double)world.Width * 0.0008);
            int skyLakes = context.SkyLakes > 0 ? context.SkyLakes : 1;
            int mainCount = islandCount;

            if (context.ExtraFloatingIslandsSecretSeed)
            {
                // Normal/reduced variations default to false on standard seeds
                mainCount = islandCount * 10;
                skyLakes *= 10;
            }

            int totalCount = skyLakes + mainCount;
            if (totalCount < 1) return;

            int islandsPlaced = 0;
            int lakeSpawnedFlag = 0;

            for (int iter = 0; iter < totalCount; iter++)
            {
                int targetX = 0;
                int attempts = context.SkyblockWorldGen ? (world.Width / 4 - 1) : (world.Width - 1);
                bool found = false;

                while (attempts >= 1)
                {
                    bool extraCheck = iter > 4;
                    targetX = rng.Next((int)((double)world.Width * 0.1), (int)((double)world.Width * 0.9));
                    int centerAvoid = context.ExtraFloatingIslandsSecretSeed ? 100 : 150;
                    if (!context.ErrorWorldSecretSeed)
                    {
                        while (targetX > world.Width / 2 - centerAvoid && targetX < world.Width / 2 + centerAvoid)
                            targetX = rng.Next((int)((double)world.Width * 0.1), (int)((double)world.Width * 0.9));
                    }

                    int houseAvoid = 180;
                    bool overlaps = false;
                    for (int h = 0; h < context.NumIslandHouses; h++)
                    {
                        if (targetX > context.FloatingIslandHouseX[h] - houseAvoid &&
                            targetX < context.FloatingIslandHouseX[h] + houseAvoid)
                        {
                            overlaps = true;
                            break;
                        }
                    }

                    if (!overlaps)
                    {
                        found = true;
                        break;
                    }
                    attempts--;
                }

                if (!found) continue;

                int targetY;
                if (context.NoSurfaceSecretSeed)
                {
                    targetY = rng.Next(200, context.UnderworldLayer - 200);
                }
                else
                {
                    int surfaceStart = 200;
                    if (!context.SkyblockWorldGen)
                    {
                        int sy = 200;
                        while ((double)sy < context.WorldSurface)
                        {
                            if (world.IsActive(targetX, sy))
                                break;
                            sy++;
                        }
                        surfaceStart = sy;
                    }
                    else
                    {
                        surfaceStart = (int)(context.WorldSurface * 0.5 + 100.0);
                    }
                    targetY = rng.Next(90, surfaceStart - 100);
                }

                bool makeLake = false;
                if (context.NoSurfaceSecretSeed)
                {
                    makeLake = islandsPlaced >= mainCount;
                }
                else
                {
                    if (context.ExtraFloatingIslandsSecretSeed)
                    {
                        makeLake = islandsPlaced >= mainCount || (iter >= 5 && lakeSpawnedFlag == 0);
                    }
                    if (!makeLake && (islandsPlaced >= mainCount || (iter > 4 && lakeSpawnedFlag == 0 && rng.Next(4) == 0)))
                    {
                        makeLake = true;
                    }
                }

                int style = 0;
                if (makeLake)
                {
                    context.SkyLake[context.NumIslandHouses] = true;
                    CloudLake(context, targetX, targetY);
                    lakeSpawnedFlag = 1;
                    style = 0;
                }
                else
                {
                    context.SkyLake[context.NumIslandHouses] = false;
                    if (context.DrunkWorldGen && !context.RemixWorldGen)
                    {
                        if (rng.Next(2) == 0)
                        {
                            SnowCloudIsland(context, targetX, targetY);
                            style = 3;
                        }
                        else
                        {
                            DesertCloudIsland(context, targetX, targetY);
                            style = 1;
                        }
                    }
                    else
                    {
                        if (context.RemixWorldGen && context.DrunkWorldGen && context.TenthAnniversaryWorldGen && context.GetGoodWorldGen)
                        {
                            if ((context.CrimsonLeft && targetX < world.Width / 2) || (!context.CrimsonLeft && targetX > world.Width / 2))
                                style = 5;
                            else
                                style = 4;
                        }
                        else if (context.NotTheBeesWorldGen && !context.RemixWorldGen)
                        {
                            style = 0;
                        }
                        else if (context.GetGoodWorldGen)
                        {
                            style = world.IsCrimson ? 5 : 4;
                        }
                        else if (context.TenthAnniversaryWorldGen)
                        {
                            style = 6;
                        }
                        CloudIsland(context, targetX, targetY);
                    }
                }

                context.FloatingIslandHouseX[context.NumIslandHouses] = targetX;
                context.FloatingIslandHouseY[context.NumIslandHouses] = targetY;
                context.FloatingIslandStyle[context.NumIslandHouses] = style;
                context.FloatingIslands.Add(new FloatingIslandSite(targetX, targetY, makeLake));
                context.NumIslandHouses++;
                islandsPlaced++;
            }

            if (context.ExtraFloatingIslandsSecretSeed && context.NumIslandHouses > islandCount * 2)
                context.NumIslandHouses = islandCount * 2;
        }

        private static void CloudIsland(WorldGenerationContext context, int x, int y)
            => CloudIslandCore(context, x, y, topTile: TileID.Dirt, puffTile: TileID.RainCloud, isLake: false, allowExtraCloud: true);

        private static void DesertCloudIsland(WorldGenerationContext context, int x, int y)
            => CloudIslandCore(context, x, y, topTile: TileID.Sand, puffTile: TileID.RainCloud, isLake: false, allowExtraCloud: false);

        private static void SnowCloudIsland(WorldGenerationContext context, int x, int y)
            => CloudIslandCore(context, x, y, topTile: TileID.SnowBlock, puffTile: 460, isLake: false, allowExtraCloud: false);

        private static void CloudLake(WorldGenerationContext context, int x, int y)
            => CloudIslandCore(context, x, y, topTile: 0, puffTile: TileID.RainCloud, isLake: true, allowExtraCloud: true);

        private static void CloudIslandCore(WorldGenerationContext context, int x, int y, ushort topTile, ushort puffTile, bool isLake, bool allowExtraCloud)
        {
            var world = context.World;
            var rng = context.Random;
            int minX = x, maxX = x, minY = y, maxY = y;
            double size = rng.Next(100, 150);
            int steps = rng.Next(20, 30);
            ushort cloudType = TileID.Cloud;
            if (allowExtraCloud && context.ExtraFloatingIslandsSecretSeed && rng.Next(3) == 0)
                cloudType = 718;

            double posX = x, posY = y;
            double velX = rng.Next(-20, 21) * 0.2;
            while (velX > -2.0 && velX < 2.0)
                velX = rng.Next(-20, 21) * 0.2;
            double velY = rng.Next(-20, -10) * 0.02;

            while (steps > 0 && size > 0.0)
            {
                size -= rng.Next(4);
                double half = size * 0.5;
                int left = Math.Max(0, (int)(posX - half));
                int right = Math.Min(world.Width, (int)(posX + half));
                int top = Math.Max(0, (int)(posY - half));
                int bottom = Math.Min(world.Height, (int)(posY + half));
                double radius = size * rng.Next(80, 120) * 0.01 * 0.4;
                double yLine = posY + 1.0;
                double yMax = posY + 2.0;

                for (int i = left; i < right; i++)
                {
                    if (rng.Next(2) == 0) yLine += rng.Next(-1, 2);
                    if (yLine < posY) yLine = posY;
                    if (yLine > yMax) yLine = yMax;

                    if (context.SurfaceIsInSpaceSecretSeed && !context.ErrorWorldSecretSeed)
                    {
                        double clearMax = Math.Max((double)top, Math.Min((double)bottom, yLine));
                        for (int j = 0; j <= clearMax; j++)
                        {
                            if (IsTileCloud(world.GetTileType(i, j)))
                                world.ClearTile(i, j);
                        }
                    }

                    for (int k = top; k < bottom; k++)
                    {
                        if (k > yLine)
                        {
                            double dx = Math.Abs(i - posX);
                            double dy = Math.Abs(k - posY) * 3.0;
                            if (Math.Sqrt(dx * dx + dy * dy) < radius)
                            {
                                if (i < minX) minX = i;
                                if (i > maxX) maxX = i;
                                if (k < minY) minY = k;
                                if (k > maxY) maxY = k;
                                world.SetTile(i, k, cloudType, active: true);
                            }
                        }
                    }
                }
                posX += velX;
                posY += velY;
                steps--;
                velX += rng.Next(-20, 21) * 0.05;
                if (velX > 1.0) velX = 1.0;
                if (velX < -1.0) velX = -1.0;
                if (velY > 0.2) velY = -0.2;
                if (velY < -0.2) velY = -0.2;
            }

            int puffX = minX + rng.Next(5);
            while (puffX < maxX)
            {
                int puffY = maxY;
                while (world.InWorld(puffX, puffY, 15) && !world.IsActive(puffX, puffY))
                    puffY--;
                int yOff = rng.Next(-3, 4);
                int r = rng.Next(4, 8);
                ushort pType = rng.Next(4) == 0 ? puffTile : cloudType;
                for (int l = puffX - r; l <= puffX + r; l++)
                {
                    for (int m = puffY + yOff - r; m <= puffY + yOff + r; m++)
                    {
                        if (m > minY && world.InWorld(l, m))
                        {
                            double dx = Math.Abs(l - puffX);
                            double dy = Math.Abs(m - (puffY + yOff)) * 2.0;
                            if (Math.Sqrt(dx * dx + dy * dy) < r + rng.Next(2))
                                world.SetTile(l, m, pType, active: true);
                        }
                    }
                }
                puffX += rng.Next(r, (int)(r * 1.5));
            }

            double topSize = rng.Next(80, 95);
            int topSteps = rng.Next(10, 15);
            double topPosX = x, topPosY = y;
            double topVelX = rng.Next(-20, 21) * 0.2;
            while (topVelX > -2.0 && topVelX < 2.0)
                topVelX = rng.Next(-20, 21) * 0.2;
            double topVelY = rng.Next(-20, -10) * 0.02;
            int topStartY = Math.Max(0, minY - 1);

            while (topSteps > 0 && topSize > 0.0)
            {
                topSize -= rng.Next(4);
                double half = topSize * 0.5;
                int left = Math.Max(0, (int)(topPosX - half));
                int right = Math.Min(world.Width, (int)(topPosX + half));
                int bottom = Math.Min(world.Height, (int)(topPosY + half));
                double radius = topSize * rng.Next(80, 120) * 0.01 * 0.4;
                double yLine = topPosY + 1.0;
                double yMax = topPosY + 2.0;

                for (int n = left; n < right; n++)
                {
                    if (rng.Next(2) == 0) yLine += rng.Next(-1, 2);
                    if (yLine < topPosY) yLine = topPosY;
                    if (yLine > yMax) yLine = yMax;

                    for (int num = topStartY; num < bottom; num++)
                    {
                        if (isLake)
                        {
                            if (num > yLine - 2.0)
                            {
                                double dx = Math.Abs(n - topPosX);
                                double dy = Math.Abs(num - topPosY) * 3.0;
                                if (Math.Sqrt(dx * dx + dy * dy) < radius && world.GetTileType(n, num) == cloudType)
                                {
                                    world.ClearTile(n, num);
                                    if (world.InWorld(n, num, 1))
                                    {
                                        world.SetWall(n, num, 0);
                                        world.SetWall(n - 1, num, 0);
                                        world.SetWall(n + 1, num, 0);
                                        world.SetWall(n, num - 1, 0);
                                        world.SetWall(n - 1, num - 1, 0);
                                        world.SetWall(n + 1, num - 1, 0);
                                    }
                                    if (num > yLine + 1.0)
                                    {
                                        int liqIdx = world.Index(n, num);
                                        if (WillWaterPlacedHereStayPut(world, n, num))
                                            world.Liquid[liqIdx] = 255;
                                        world.LiquidType[liqIdx] = 0;
                                    }
                                }
                            }
                        }
                        else if (num > yLine)
                        {
                            double dx = Math.Abs(n - topPosX);
                            double dy = Math.Abs(num - topPosY) * 3.0;
                            if (Math.Sqrt(dx * dx + dy * dy) < radius && world.GetTileType(n, num) == cloudType)
                                world.TileType[world.Index(n, num)] = topTile;
                        }
                    }
                }
                topPosX += topVelX;
                topPosY += topVelY;
                topSteps--;
                topVelX += rng.Next(-20, 21) * 0.05;
                if (topVelX > 1.0) topVelX = 1.0;
                if (topVelX < -1.0) topVelX = -1.0;
                if (topVelY > 0.2) topVelY = -0.2;
                if (isLake)
                {
                    if (topVelY < 0.0) topVelY = 0.0;
                }
                else
                {
                    if (topVelY < -0.2) topVelY = -0.2;
                }
            }

            if (!isLake)
            {
                int moundX = minX + rng.Next(5);
                while (moundX < maxX)
                {
                    int moundY = maxY;
                    while ((!world.IsActive(moundX, moundY) || (moundX < maxX && world.GetTileType(moundX, moundY) != topTile)) && moundY >= minY)
                        moundY--;

                    if (moundY < minY)
                    {
                        moundX += rng.Next(1, 4);
                        continue;
                    }
                    if (moundX >= maxX) break;

                    int yOff = rng.Next(0, 4);
                    int r = rng.Next(2, 5);
                    for (int i = moundX - r; i <= moundX + r; i++)
                    {
                        for (int j = moundY + yOff - r; j <= moundY + yOff + r; j++)
                        {
                            if (j > minY && world.InWorld(i, j))
                            {
                                double dx = Math.Abs(i - moundX);
                                double dy = Math.Abs(j - (moundY + yOff)) * 2.0;
                                if (Math.Sqrt(dx * dx + dy * dy) < r)
                                    world.TileType[world.Index(i, j)] = cloudType;
                            }
                        }
                    }
                    moundX += rng.Next(r, (int)(r * 1.5));
                }
            }

            for (int i = minX - 20; i <= maxX + 20; i++)
            {
                for (int j = minY - 20; j <= maxY + 20; j++)
                {
                    if (!world.InWorld(i, j, 1)) continue;
                    bool flag = true;
                    for (int k = i - 1; k <= i + 1 && flag; k++)
                    {
                        for (int l = j - 1; l <= j + 1; l++)
                        {
                            if (!world.IsActive(k, l) || (world.GetWallType(k, l) != 0 && world.GetWallType(k, l) != WallID.Cloud))
                            {
                                flag = false;
                                break;
                            }
                        }
                    }
                    if (flag) world.SetWall(i, j, WallID.Cloud);
                }
            }

            for (int i = minX; i <= maxX; i++)
            {
                int j = minY - 10;
                while (j + 1 < world.Height && !world.IsActive(i, j + 1))
                    j++;
                if (j < maxY && world.GetTileType(i, j + 1) == cloudType)
                {
                    if (rng.Next(10) == 0)
                    {
                        int w = rng.Next(1, 3);
                        for (int k = i - w; k <= i + w; k++)
                        {
                            if (!world.InWorld(k, j + 2)) continue;
                            if (world.GetTileType(k, j) == cloudType && WillWaterPlacedHereStayPut(world, k, j))
                            {
                                world.ClearTile(k, j);
                                world.Liquid[world.Index(k, j)] = 255;
                                world.LiquidType[world.Index(k, j)] = 0;
                            }
                            if (world.GetTileType(k, j + 1) == cloudType && WillWaterPlacedHereStayPut(world, k, j + 1))
                            {
                                world.ClearTile(k, j + 1);
                                world.Liquid[world.Index(k, j + 1)] = 255;
                                world.LiquidType[world.Index(k, j + 1)] = 0;
                            }
                            if (k > i - w && k < i + 2 && world.GetTileType(k, j + 2) == cloudType && WillWaterPlacedHereStayPut(world, k, j + 2))
                            {
                                world.ClearTile(k, j + 2);
                                world.Liquid[world.Index(k, j + 2)] = 255;
                                world.LiquidType[world.Index(k, j + 2)] = 0;
                            }
                        }
                    }
                    if (rng.Next(5) == 0 && WillWaterPlacedHereStayPut(world, i, j))
                    {
                        world.Liquid[world.Index(i, j)] = 255;
                        world.LiquidType[world.Index(i, j)] = 0;
                    }
                }
            }

            int extraCount = rng.Next(4);
            for (int c = 0; c <= extraCount; c++)
            {
                int cx = rng.Next(minX - 5, maxX + 5);
                int yAbove = rng.Next(20, 40);
                int r = rng.Next(4, 8);
                int cy = minY - yAbove;
                ushort extraType = rng.Next(2) == 0 ? puffTile : cloudType;
                for (int i = cx - r; i <= cx + r; i++)
                {
                    for (int j = cy - r; j <= cy + r; j++)
                    {
                        if (!world.InWorld(i, j)) continue;
                        double dx = Math.Abs(i - cx);
                        double dy = Math.Abs(j - cy) * 2.0;
                        if (Math.Sqrt(dx * dx + dy * dy) < r + rng.Next(-1, 2))
                            world.SetTile(i, j, extraType, active: true);
                    }
                }
                for (int i = cx - r + 2; i <= cx + r - 2; i++)
                {
                    int j = cy - r;
                    while (j < world.Height && !world.IsActive(i, j))
                        j++;
                    if (world.InWorld(i, j) && WillWaterPlacedHereStayPut(world, i, j))
                    {
                        world.ClearTile(i, j);
                        world.Liquid[world.Index(i, j)] = 255;
                        world.LiquidType[world.Index(i, j)] = 0;
                    }
                }
            }
        }
    }
}
