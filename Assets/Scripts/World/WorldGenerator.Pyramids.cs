using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pyramids (0x1941e74..0x1942eac) — Stage 044
        private static void PassPyramids(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            if (context.TenthAnniversaryWorldGen && !context.DualDungeonsSecretSeed && context.UndergroundDesertLocation.Width > 0)
            {
                int cx = context.UndergroundDesertLocation.X + context.UndergroundDesertLocation.Width / 2;
                Pyramid(context, cx, context.UndergroundDesertLocation.Y - 10, 75, 125, false);
            }

            for (int i = 0; i < context.NumPyr; i++)
            {
                int x = context.PyrX[i];
                int y = context.PyrY[i];
                if (x < 301 || x >= world.Width - 300) continue;
                if (context.DungeonSide <= -1 && context.DungeonLocation + world.Width * 0.15 > x) continue;
                if (context.DungeonSide >= 1 && context.DungeonLocation - world.Width * 0.15 < x) continue;
                if (context.TenthAnniversaryWorldGen && !context.DualDungeonsSecretSeed && context.UndergroundDesertLocation.Contains(x, y)) continue;

                y -= 51;
                while (y + 51 < context.WorldSurface && !world.IsActive(x, y + 51)) y++;
                if (y + 51 >= context.WorldSurface || world.GetTileType(x, y + 51) != TileID.Sand) continue;

                int minDist = world.Width;
                for (int j = 0; j < i; j++)
                {
                    int d = Math.Abs(x - context.PyrX[j]);
                    if (d < minDist) minDist = d;
                }
                if (minDist < (context.DrunkWorldGen ? 110 : 220)) continue;

                int startY = y + 50, maxHeight = 125;
                if (context.DualDungeonsSecretSeed)
                {
                    if (context.Structures.IntersectsAnyPotentialDungeonBounds(x, y + 175, 5))
                    { maxHeight = 100; startY = y; }
                    if (context.Structures.IntersectsAnyPotentialDungeonBounds(x, startY + maxHeight, 5)) continue;
                }
                Pyramid(context, x, startY, 75, maxHeight, context.DualDungeonsSecretSeed);
            }

            if (context.SurfaceIsDesertSecretSeed)
            {
                int count = rng.Next(5, 8) * (world.Width / 4200);
                for (int k = 0; k < count; k++)
                {
                    int x;
                    do { x = rng.Next(300, world.Width - 300); }
                    while (x > world.Width * 0.47 && x < world.Width * 0.53);

                    int y = FindLowestCloud(context);
                    while (y < context.WorldSurface && !world.IsActive(x, y)) y++;
                    if (y < context.WorldSurface && world.GetTileType(x, y) == TileID.Sand)
                        Pyramid(context, x, y - 1, 75, 125, false);
                }
            }
        }

        private static bool Pyramid(WorldGenerationContext context, int i, int j, int minHeight = 75, int maxHeight = 125, bool dungeonCheck = false)
        {
            var world = context.World;
            var rng = context.Random;
            if (!world.InWorld(i, j, 20)) return false;
            if (world.IsActive(i, j) && (world.GetTileType(i, j) == 151 || world.GetWallType(i, j) == 151))
                return false;

            if (context.DualDungeonsSecretSeed && context.Structures.IntersectsAnyPotentialDungeonBounds(i, j + maxHeight, 5))
                return false;

            if (context.SurfaceIsDesertSecretSeed || context.ErrorWorldSecretSeed)
            {
                if (IsTileNearby(world, i, j, 151, 100) || IsTileNearby(world, i, j, 203, 100) || IsTileNearby(world, i, j, 25, 100))
                    return false;
            }
            if (context.SurfaceIsDesertSecretSeed || context.ErrorWorldSecretSeed || context.DualDungeonsSecretSeed)
            {
                if (IsTileNearby(world, i, j, 41, 100) || IsTileNearby(world, i, j, 43, 100) || IsTileNearby(world, i, j, 44, 100))
                    return false;
            }

            int topOffset = rng.Next(7);
            int tunnelStartOffset = rng.Next(9, 13);
            int height = rng.Next(minHeight, maxHeight);
            int bottomY = Math.Min(world.Height - 10, j + height);

            int curY = j - topOffset;
            int startX = i - 1;
            int rowWidth = 1;
            for (int y = curY; y < bottomY; y++)
            {
                for (int x = startX; x < startX + rowWidth; x++)
                    if (world.InWorld(x, y, 5)) world.SetTile(x, y, 151, active: true);
                startX--;
                rowWidth += 2;
            }

            for (int x = startX - 5; x <= i + 6; x++)
            {
                for (int y = j - 1; y <= bottomY + 1; y++)
                {
                    if (!world.InWorld(x, y, 5)) continue;
                    bool allBrick = true;
                    for (int mx = x - 1; mx <= x + 1 && allBrick; mx++)
                        for (int my = y - 1; my <= y + 1; my++)
                            if (!world.IsActive(mx, my) || world.GetTileType(mx, my) != 151) { allBrick = false; break; }
                    if (allBrick) world.SetWall(x, y, 34);
                }
            }

            int dir = rng.Next(2) == 0 ? -1 : 1;
            int tunnelHeight = rng.Next(5, 8);
            int curX = i - dir * tunnelStartOffset;
            int tunnelY = j + tunnelStartOffset;
            int steps = rng.Next(20, 30);

            while (world.InWorld(curX, tunnelY + tunnelHeight, 5))
            {
                bool placed = false, sandAbove = false;
                int maxTunnelY = tunnelY + tunnelHeight;
                for (int y = tunnelY; y <= maxTunnelY; y++)
                {
                    if (world.IsActive(curX, y - 1) && world.GetTileType(curX, y - 1) == TileID.Sand) sandAbove = true;
                    if (world.IsActive(curX, y) && world.GetTileType(curX, y) == 151)
                    {
                        world.SetWall(curX, y + 1, 34);
                        world.SetWall(curX + dir, y, 34);
                        world.ClearTile(curX, y);
                        placed = true;
                    }
                    if (sandAbove) world.SetTile(curX, y, TileID.Sand, active: true);
                }
                curX -= dir;
                if (!placed) break;
            }

            int shaftY = tunnelY;
            int limitY = bottomY - tunnelHeight * 2;
            int roomBottomLimit = bottomY - tunnelHeight;
            bool firstSeg = true, secondSeg = false;

            while (shaftY < roomBottomLimit)
            {
                for (int y = shaftY; y <= shaftY + tunnelHeight; y++)
                    if (world.InWorld(curX, y)) world.ClearTile(curX, y);

                steps = shaftY + 1 < limitY ? steps - 1 : 10;
                shaftY++;
                curX += dir;

                if (steps <= 0)
                {
                    if (firstSeg)
                    {
                        dir = -dir;
                        steps = rng.Next(15, 20);
                        firstSeg = false;
                    }
                    else if (secondSeg)
                    {
                        dir = -dir;
                        steps = rng.Next(20, 40);
                        firstSeg = false;
                        secondSeg = true;
                    }
                    else
                    {
                        int roomHalfH = rng.Next(7, 13);
                        int roomW = rng.Next(23, 28);
                        int roomX = curX;
                        int yMin = shaftY - roomHalfH + tunnelHeight;
                        int yMax = shaftY + tunnelHeight;
                        for (int col = roomW; col > 0; col--)
                        {
                            for (int y = yMin; y <= yMax; y++)
                            {
                                if ((col == roomW || col == 1) && y < yMin + 2) continue;
                                if ((col == roomW - 1 || col == 2 || col == roomW - 2 || col == 3) && y < yMin + 1) continue;
                                if (world.InWorld(roomX, y)) world.ClearTile(roomX, y);
                            }
                            roomX += dir;
                        }

                        int endX = roomX - dir;
                        int roomMinX = Math.Min(endX, curX);
                        int roomMaxX = Math.Max(endX, curX);

                        int lootIdx = rng.Next(3);
                        if (lootIdx == 0) lootIdx = rng.Next(3);
                        if (context.TenthAnniversaryWorldGen && lootIdx == 0) lootIdx++;
                        int[] pyramidLoot = { 848, 857, 934 };
                        int chestX = (roomMinX + roomMaxX) / 2;
                        int chestY = shaftY + tunnelHeight - 1;
                        PlaceMultiTile(world, chestX, chestY, TileID.Containers, 2, 2, 1 * 36, 0);
                        var pyramidChest = world.GetOrCreateChest(chestX, chestY);
                        pyramidChest.AddItem(pyramidLoot[lootIdx], 1, 0, null);

                        int floorY = shaftY + tunnelHeight;
                        int pileCount = rng.Next(1, 10);
                        for (int p = 0; p < pileCount; p++)
                        {
                            int px = rng.Next(roomMinX, roomMaxX);
                            int potStyle = rng.Next(16, 19);
                            if (Math.Abs(px - chestX) > 2 && world.InWorld(px, floorY - 1, 5) &&
                                !world.IsActive(px, floorY) && !world.IsActive(px + 1, floorY) &&
                                !world.IsActive(px, floorY - 1) && !world.IsActive(px + 1, floorY - 1) &&
                                CanStandOnSolid(world, px, floorY + 1, 2))
                            {
                                PlaceMultiTile(world, px, floorY - 1, TileID.Pots, 2, 2, 0, potStyle * 36);
                            }
                        }
                        rng.Next(4, 7); rng.Next(4, 7); rng.Next(4, 7); rng.Next(4, 7);
                        for (int px = roomMinX; px <= roomMaxX; px++)
                        {
                            int pileRoll = rng.Next(25, 28);
                            if (Math.Abs(px - chestX) > 2 && pileRoll == 26 && world.InWorld(px, floorY, 5) &&
                                !world.IsActive(px, floorY) && SolidTile(world, px, floorY + 1))
                            {
                                world.SetTile(px, floorY, TileID.GoldCoinPile, active: true);
                            }
                        }

                        steps = rng.Next(10, 15);
                        firstSeg = false;
                        secondSeg = true;
                        curX = roomX;
                        if (dungeonCheck) break;
                    }
                }
            }

            if (dungeonCheck) return true;

            int exitLen = rng.Next(100, 200);
            int maxExitSteps = rng.Next(500, 800);
            int turnSteps = rng.Next(10, 50);
            int exitX = curX - (dir == 1 ? tunnelHeight : 0);
            int turnY = rng.Next(5, 10);
            int exitHeight = tunnelHeight - 1;
            exitLen--; maxExitSteps--; turnSteps--;

            bool exitContinue;
            do
            {
                int xStart = exitX - turnY - rng.Next(2);
                int xEnd = exitX + tunnelHeight + turnY + rng.Next(2);
                for (int x = xStart; x <= xEnd; x++)
                {
                    if (!world.InWorld(x, shaftY, 5)) continue;
                    ushort w = world.GetWallType(x, shaftY);
                    bool dungeonWall = w == WallID.BlueDungeonUnsafe || w == WallID.GreenDungeonUnsafe || w == WallID.PinkDungeonUnsafe;
                    if (x >= exitX && x <= exitX + tunnelHeight)
                        world.ClearTile(x, shaftY);
                    else if (!dungeonWall)
                        world.SetTile(x, shaftY, 151, active: true);
                    if (x >= exitX - 1 && x <= exitX + tunnelHeight + 1 && !dungeonWall)
                        world.SetWall(x, shaftY, 34);
                }
                shaftY++;
                exitX += dir;
                if (shaftY >= world.Height - 10) break;

                if (exitLen > 0) exitContinue = true;
                else
                {
                    int activeCount = 0;
                    for (int x = exitX + 1; x <= exitX + exitHeight; x++)
                        if (world.IsActive(x, shaftY)) activeCount++;
                    exitContinue = (activeCount & 1) != 0;
                }

                if (turnSteps < 0)
                {
                    turnSteps = rng.Next(10, 50);
                    dir = -dir;
                }
                exitLen--; maxExitSteps--; turnSteps--;
            }
            while (maxExitSteps > 0 && exitContinue);

            return true;
        }

        // 1:1 DirtRockWallRunner (0x1942eb0..0x194315c) — Stage 045
        private static void PassDirtRockWallRunner(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            for (int i = 0; i < world.Width; i++)
            {
                int x = rng.Next(10, world.Width - 10);
                int y = rng.Next(10, Math.Max(11, context.WorldSurface));
                if (world.GetWallType(x, y) == WallID.DirtUnsafe)
                    DirtyRockRunner(context, x, y);
            }
        }

        private static void DirtyRockRunner(WorldGenerationContext context, int i, int j)
        {
            var world = context.World;
            var rng = context.Random;
            int size = rng.Next(2, 6);
            int steps = rng.Next(5, 50);
            double remaining = steps;
            double velX = rng.Next(-10, 11) * 0.1;
            double velY = rng.Next(-10, 11) * 0.1;
            if (size < 1 || steps < 1) return;

            double posX = i, posY = j;
            double halfSize = size * 0.5;
            while (remaining > 0.0)
            {
                double radius = (remaining / steps) * size * 0.5;
                int minX = Math.Max(0, (int)(posX - radius));
                int maxX = Math.Min(world.Width, (int)(posX + radius));
                int minY = Math.Max(0, (int)(posY - radius));
                int maxY = Math.Min(world.Height, (int)(posY + radius));

                for (int k = minX; k < maxX; k++)
                {
                    for (int l = minY; l < maxY; l++)
                    {
                        if (Math.Abs(k - posX) + Math.Abs(l - posY) < halfSize * (1.0 + rng.Next(-10, 11) * 0.015))
                        {
                            if (world.GetWallType(k, l) == WallID.DirtUnsafe)
                                world.SetWall(k, l, 59);
                        }
                    }
                }
                posX += velX;
                posY += velY;
                velX = Math.Max(-1.0, Math.Min(1.0, velX + rng.Next(-10, 11) * 0.05));
                remaining -= 1.0;
                velY = Math.Max(-1.0, Math.Min(1.0, velY + rng.Next(-10, 11) * 0.05));
            }
        }
    }
}
