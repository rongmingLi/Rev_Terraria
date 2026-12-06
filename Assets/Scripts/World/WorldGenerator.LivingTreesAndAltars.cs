using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pass 046: LivingTrees (0x19438f0)
        private static void PassLivingTrees(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            double scale = world.Width / 4200.0;
            int maxBase = (int)(scale * 2.0);
            int count = rng.Next(0, maxBase + 1);
            if (count == 0 && rng.Next(2) == 0)
                count = 1;

            int minScanY = 0;
            if (context.ExtraFloatingIslandsSecretSeed)
                minScanY = FindLowestCloud(context) + 1;

            int total;
            int spawnGuard = 200;
            if (context.ExtraLivingTreesSecretSeed)
            {
                total = count + (int)(scale * 30.0);
                minScanY = FindLowestCloud(context) + 1;
                spawnGuard = 150;
            }
            else if (context.NotTheBeesWorldGen && context.TenthAnniversaryWorldGen && !context.DrunkWorldGen)
            {
                total = count + (int)(scale * 10.0);
            }
            else if (context.DrunkWorldGen || context.RemixWorldGen)
            {
                total = count + maxBase;
            }
            else if (context.TenthAnniversaryWorldGen)
            {
                total = count + (int)(scale * 3.0);
            }
            else
            {
                total = count;
            }

            int startY = Math.Max(0, minScanY);
            int beachDist = context.OceanWidth;

            for (int i = 0; i < total; i++)
            {
                int attempts = 0;
                int maxAttempts = world.Width / 2;
                while (true)
                {
                    int x = (context.TenthAnniversaryWorldGen && !context.RemixWorldGen)
                        ? rng.Next((int)(world.Width * 0.15), (int)(world.Width * 0.85f))
                        : rng.Next(beachDist, world.Width - beachDist);

                    attempts++;
                    if (x <= world.Width / 2 - spawnGuard || x >= world.Width / 2 + spawnGuard)
                    {
                        int y = startY;
                        while (y < context.WorldSurface && world.InWorld(x, y, 5) && !world.IsActive(x, y))
                            y++;

                        if (y < context.WorldSurface && world.InWorld(x, y, 5) &&
                            (world.GetTileType(x, y) == TileID.Dirt ||
                             (context.NotTheBeesWorldGen && world.GetTileType(x, y) == TileID.JungleGrass) ||
                             (context.NotTheBeesWorldGen && context.TenthAnniversaryWorldGen && !context.DrunkWorldGen)))
                        {
                            int groundY = y - 1;
                            if (groundY >= 151)
                            {
                                bool canPlace = true;
                                if (IsTileNearby(world, x, groundY, 191, 10) || IsTileNearby(world, x, groundY, 192, 10))
                                {
                                    canPlace = false;
                                }
                                else if (!context.ErrorWorldSecretSeed)
                                {
                                    for (int j = Math.Max(5, x - 50); j < Math.Min(world.Width - 5, x + 50); j++)
                                    {
                                        for (int k = Math.Max(5, y - 51); k < Math.Min(world.Height - 5, y + 49); k++)
                                        {
                                            if (!world.IsActive(j, k)) continue;
                                            ushort t = world.GetTileType(j, k);
                                            if (t == 41 || t == 43 || t == 44 || t == 481 || t == 482 || t == 483)
                                                canPlace = false;
                                            else if ((t == 189 || t == 196 || t == 460 || t == 717 || t == 718 || t == 719) && !context.ExtraLivingTreesSecretSeed)
                                                canPlace = false;
                                        }
                                    }
                                }

                                bool nearMCave = false;
                                if (!context.ExtraLivingTreesSecretSeed)
                                {
                                    for (int l = 0; l < context.NumMCaves; l++)
                                    {
                                        if (x > context.MCaveX[l] - 50 && x < context.MCaveX[l] + 50)
                                        {
                                            nearMCave = true;
                                            break;
                                        }
                                    }
                                }

                                if (!nearMCave && canPlace && GrowLivingTree(context, x, groundY, patch: false))
                                {
                                    for (int dir = -1; dir <= 1; dir += 2)
                                    {
                                        int subCount = rng.Next(4);
                                        if (context.ExtraLivingTreesSecretSeed) subCount += rng.Next(5, 11);
                                        else if (context.NotTheBeesWorldGen && context.TenthAnniversaryWorldGen && !context.DrunkWorldGen) subCount += rng.Next(3, 7);
                                        else if (context.DrunkWorldGen || context.TenthAnniversaryWorldGen) subCount += rng.Next(2, 5);
                                        else if (context.RemixWorldGen) subCount += rng.Next(1, 6);
                                        else if (context.ErrorWorldSecretSeed) subCount += rng.Next(1, 4);

                                        int x2 = x;
                                        for (int m = 0; m < subCount; m++)
                                        {
                                            x2 += rng.Next(13, 31) * dir;
                                            if (!world.InWorld(x2, 20, 20) || (x2 > world.Width / 2 - spawnGuard && x2 < world.Width / 2 + spawnGuard))
                                                continue;

                                            int y2 = Math.Max(5, y - 2);
                                            while (!world.IsActive(x2, y2) && y2 < world.Height - 10)
                                                y2++;
                                            if (world.IsActive(x2, y2))
                                            {
                                                while (y2 >= 5 && world.IsActive(x2, y2 - 1))
                                                    y2--;
                                            }
                                            GrowLivingTree(context, x2, y2, patch: true);
                                        }
                                    }
                                    break;
                                }
                            }
                        }
                    }

                    if (attempts > maxAttempts)
                        break;
                }
            }
        }

        private static bool GrowLivingTree_CanPlaceLeaves(WorldMap world, int i, int j)
        {
            if (!world.InWorld(i, j, 5)) return false;
            ushort w = world.GetWallType(i, j);
            if (w == 244 || w == 78 || IsDungeonWall(w)) return false;
            if (world.IsActive(i, j))
            {
                ushort t = world.GetTileType(i, j);
                if (t == 191) return false;
                return !IsTileSolid(t);
            }
            return true;
        }

        private static bool GrowLivingTree(WorldGenerationContext context, int i, int j, bool patch)
        {
            var world = context.World;
            var rng = context.Random;
            if (!world.InWorld(i, j, 25)) return false;
            if (!SolidTile(world, i, j + 1) || world.IsActive(i, j)) return false;

            if (!context.ErrorWorldSecretSeed)
            {
                ushort groundType = world.GetTileType(i, j + 1);
                bool valid = groundType == 0 || groundType == 2 || groundType == 1 || groundType == 40 ||
                             groundType == 7 || groundType == 6 || groundType == 9 || groundType == 8 ||
                             groundType == 166 || groundType == 167 || groundType == 168 || groundType == 169;
                if (!valid && context.NotTheBeesWorldGen)
                    valid = groundType == 60 || groundType == 59;
                if (!valid) return false;
            }
            if (j <= 149) return false;

            int left = i - rng.Next(2, 3);
            int right = i + rng.Next(2, 3);
            if (context.ExtraLivingTreesSecretSeed)
            {
                left -= rng.Next(0, 3);
                right += rng.Next(0, 3);
            }
            else if (context.NotTheBeesWorldGen && !context.DrunkWorldGen)
            {
                left -= rng.Next(0, 2);
                right += rng.Next(0, 2);
            }

            if (rng.Next(5) == 0)
            {
                if (rng.Next(2) == 0) left--;
                else right++;
            }

            int checkMinX = patch ? i - 20 : i - 50;
            int checkMaxX = patch ? i + 20 : i + 50;
            int num5 = patch ? i + rng.Next(1, 3) : right;
            int num6 = patch ? i - rng.Next(1, 3) : left;
            int baseWidth = right - left;
            bool makePassage = baseWidth > 3;

            int minCheckY = (context.ExtraLivingTreesSecretSeed || context.ExtraFloatingIslandsSecretSeed)
                ? Math.Max(5, FindLowestCloud(context) + 1)
                : 5;

            for (int k = Math.Max(5, checkMinX); k <= Math.Min(world.Width - 6, checkMaxX); k++)
            {
                for (int l = minCheckY; l < j - 5; l++)
                {
                    if (world.IsActive(k, l))
                    {
                        if (!patch) return false;
                        ushort t = world.GetTileType(k, l);
                        if (t != 0 && t != 1 && t != 2 && t != 383 && t != 384 && t != 191 && t != 192)
                            return false;
                    }
                }
            }

            int[] bX = new int[1000];
            int[] bY = new int[1000];
            int[] bDir = new int[1000];
            int[] bW = new int[1000];
            int[] leafX = new int[2000];
            int[] leafY = new int[2000];
            bool[] leafLarge = new bool[2000];

            int curRight = num5;
            int curLeft = left;
            int num9 = rng.Next(-8, -4);
            int num10 = rng.Next(2);
            int num11 = rng.Next(5, 15);
            bool extra = context.ExtraLivingTreesSecretSeed && num5 - num6 > 6;
            int branchChance = extra ? 7 : 2;
            int shrinkStep = extra ? 0 : 1;
            int branchOffset = extra ? 1 : 0;
            int branchCount = 0;
            int curY = j;

            while (curY > 35 && branchCount < 990)
            {
                num9++;
                if (num9 > num11)
                {
                    num11 = rng.Next(5, 15);
                    bY[branchCount] = curY + rng.Next(5);
                    if (num10 == 1 || rng.Next(5) == 0)
                    {
                        bDir[branchCount] = 1;
                        bX[branchCount] = curRight;
                        bW[branchCount] = curRight - curLeft;
                        if (rng.Next(branchChance) == 0)
                        {
                            curRight--;
                            num9 -= branchOffset;
                        }
                        else
                        {
                            num10 = 0;
                            num9 -= shrinkStep;
                        }
                    }
                    else
                    {
                        bDir[branchCount] = -1;
                        bX[branchCount] = curLeft;
                        bW[branchCount] = curRight - curLeft;
                        if (rng.Next(branchChance) == 0)
                        {
                            curLeft++;
                            num9 -= branchOffset;
                        }
                        else
                        {
                            num10 = 1;
                            num9 -= shrinkStep;
                        }
                    }
                    branchCount++;
                }

                if (curRight - curLeft < 0) break;

                for (int m = curLeft; m <= curRight; m++)
                {
                    if (world.InWorld(m, curY, 5) && !IsDungeonWall(world.GetWallType(m, curY)))
                        world.SetTile(m, curY, 191);
                }
                curY--;
            }

            int leafCount = 0;
            for (int n = 0; n < branchCount - 1 && leafCount < 1990; n++)
            {
                int bx = bX[n], dir = bDir[n], by = bY[n];
                int bLen = (int)((rng.Next(20, 30) * 0.1 + 1.0) * bW[n]);
                if (world.InWorld(bx + dir, by + 1, 5) && !IsDungeonWall(world.GetWallType(bx + dir, by + 1)))
                    world.SetTile(bx + dir, by + 1, 191);

                int stepTimer = rng.Next(3, 5);
                while (bLen >= 1 && world.InWorld(bx, by, 10) && leafCount < 1990)
                {
                    if (!IsDungeonWall(world.GetWallType(bx, by)))
                        world.SetTile(bx, by, 191);

                    if (rng.Next(10) != 0) bx += dir;
                    else by += rng.Next(2) != 0 ? 1 : -1;

                    if (stepTimer > 0) stepTimer--;
                    else
                    {
                        if (rng.Next(2) == 0)
                        {
                            stepTimer = rng.Next(2, 5);
                            if (world.InWorld(bx, by, 10) && !IsDungeonWall(world.GetWallType(bx, by)))
                            {
                                int subDir = rng.Next(2) != 0 ? 1 : -1;
                                world.SetTile(bx, by, 191);
                                world.SetTile(bx, by + subDir, 191);
                                leafX[leafCount] = bx; leafY[leafCount] = by; leafLarge[leafCount] = true; leafCount++;
                                if (leafCount < 1995)
                                {
                                    leafX[leafCount] = bx + rng.Next(-5, 6);
                                    leafY[leafCount] = by + subDir + rng.Next(-5, 6);
                                    leafLarge[leafCount] = true;
                                    leafCount++;
                                }
                            }
                        }
                        if (bLen == 2)
                        {
                            leafX[leafCount] = bx; leafY[leafCount] = by; leafCount++;
                            break;
                        }
                    }
                    bLen--;
                }
            }

            int crownX = (curLeft + curRight) / 2;
            int crownH = rng.Next(baseWidth * 3, Math.Max(baseWidth * 3 + 1, baseWidth * 5));
            int leftCd = 0, rightCd = 0;
            while (crownH >= 1 && curY >= 30 && world.InWorld(crownX, curY, 10) && leafCount < 1990)
            {
                if (!IsDungeonWall(world.GetWallType(crownX, curY)))
                    world.SetTile(crownX, curY, 191);
                if (leftCd > 0) leftCd--;
                if (rightCd > 0) rightCd--;

                for (int cDir = -1; cDir <= 1; cDir += 2)
                {
                    if ((cDir < 0 && leftCd == 0) || (cDir > 0 && rightCd == 0))
                    {
                        if (rng.Next(2) == 0)
                        {
                            int cLen = rng.Next(baseWidth, Math.Max(baseWidth + 1, baseWidth * 3));
                            if (cDir < 0) leftCd = rng.Next(3, 5);
                            else rightCd = rng.Next(3, 5);

                            int cx = crownX, cy = curY, subCd = 0;
                            while (cLen >= 0 && world.InWorld(cx, cy, 10) && leafCount < 1990)
                            {
                                cx += cDir;
                                if (!IsDungeonWall(world.GetWallType(cx, cy)))
                                    world.SetTile(cx, cy, 191);
                                if (cLen == 0)
                                {
                                    leafX[leafCount] = cx; leafY[leafCount] = cy; leafLarge[leafCount] = true; leafCount++;
                                }
                                if (rng.Next(5) == 0)
                                {
                                    cy += rng.Next(2) == 0 ? -1 : 1;
                                    if (world.InWorld(cx, cy, 10) && !IsDungeonWall(world.GetWallType(cx, cy)))
                                        world.SetTile(cx, cy, 191);
                                }
                                if (cLen == 0) break;
                                if (subCd > 0) subCd--;
                                else if (rng.Next(3) == 0 && leafCount < 1995)
                                {
                                    subCd = rng.Next(2, 4);
                                    int subY = rng.Next(2) == 0 ? -1 : 1;
                                    if (world.InWorld(cx, cy + subY, 10) && !IsDungeonWall(world.GetWallType(cx, cy + subY)))
                                        world.SetTile(cx, cy + subY, 191);
                                    leafX[leafCount] = cx; leafY[leafCount] = cy + subY; leafLarge[leafCount] = true;
                                    leafX[leafCount + 1] = cx + rng.Next(-5, 6);
                                    leafY[leafCount + 1] = cy + subY + rng.Next(-5, 6);
                                    leafLarge[leafCount + 1] = true;
                                    leafCount += 2;
                                }
                                cLen--;
                            }
                        }
                    }
                }

                leafX[leafCount] = crownX; leafY[leafCount] = curY; leafCount++;
                if (rng.Next(4) == 0)
                {
                    crownX += rng.Next(2) == 0 ? -1 : 1;
                    if (world.InWorld(crownX, curY, 10) && !IsDungeonWall(world.GetWallType(crownX, curY)))
                        world.SetTile(crownX, curY, 191);
                }
                curY--;
                crownH--;
            }

            // Roots
            int minRootLen = (int)(baseWidth * 3.5);
            int maxRootLen = Math.Max(minRootLen + 1, baseWidth * 6);
            int centerX = (num5 + num6) / 2;
            for (int r = num6; r <= num5; r++)
            {
                int downCount = rng.Next(1, 6);
                int ry = j + 1;
                while (downCount > 0 && ry < world.Height - 20)
                {
                    if (SolidTile(world, r, ry)) downCount--;
                    if (world.InWorld(r, ry, 5)) world.SetTile(r, ry, 191);
                    ry++;
                }

                int rootBranches = rng.Next(2, Math.Max(3, baseWidth + 1));
                for (int s = 0; s < rootBranches; s++)
                {
                    int rx = r;
                    int rDir = r >= centerX ? 1 : -1;
                    if ((r == centerX - 1 || r == centerX + 1) && baseWidth < 8) rDir = 0;
                    int rLen = rng.Next(minRootLen, maxRootLen);
                    int rDown = 1, curRDir = rDir, curRY = ry;
                    while (rLen >= 1 && world.InWorld(rx, curRY, 10))
                    {
                        rx += curRDir;
                        if (world.GetWallType(rx, curRY) != 244) world.SetTile(rx, curRY, 191);
                        curRY += rDown;
                        if (world.GetWallType(rx, curRY) != 244) world.SetTile(rx, curRY, 191);
                        if (!world.IsActive(rx, curRY + 1)) { curRDir = 0; rDown = 1; }
                        if (rng.Next(3) == 0)
                        {
                            if (rDir > 0) curRDir = curRDir == 0 ? 1 : 0;
                            else if (rDir < 0) curRDir = curRDir == 0 ? -1 : 0;
                            else curRDir = rng.Next(-1, 2);
                        }
                        if (rng.Next(3) == 0) rDown = rDown == 0 ? 1 : 0;
                        rLen--;
                    }
                }
            }

            // Leaves
            int leafTotal = context.RemixWorldGen ? 0 : leafCount;
            for (int t = 0; t < leafTotal; t++)
            {
                int baseR = context.ErrorWorldSecretSeed ? rng.Next(3, 12) : rng.Next(5, 8);
                int radius = (int)(baseR * (baseWidth * 0.05 + 1.0));
                if (leafLarge[t]) radius = baseWidth + rng.Next(6, 12);
                int lx = leafX[t], ly = leafY[t];
                double yScale = rng.Next(5) * -0.1 + 2.0;

                for (int x3 = lx - radius * 2; x3 <= lx + radius * 2; x3++)
                {
                    for (int y3 = ly - radius * 2; y3 <= ly + radius * 2; y3++)
                    {
                        if (!GrowLivingTree_CanPlaceLeaves(world, x3, y3)) continue;
                        if (leafLarge[t])
                        {
                            double dist = Math.Sqrt((lx - x3) * (double)(lx - x3) + (ly - y3) * (double)(ly - y3));
                            if (dist < radius * 0.9) world.SetTile(x3, y3, 192);
                        }
                        else if (Math.Abs(lx - x3) + (ly - y3) * yScale < radius)
                        {
                            world.SetTile(x3, y3, 192);
                        }
                    }
                }
            }

            if (makePassage)
                GrowLivingTree_MakePassage(context, j, ref num6, ref num5);

            return true;
        }

        private static void GrowLivingTree_MakePassage(WorldGenerationContext context, int j, ref int minl, ref int minr)
        {
            var world = context.World;
            var rng = context.Random;
            int depth = rng.Next(400, 700);
            _ = rng.Next(5, 16);
            int curY = j;
            int stepCounter = 0;

            while (depth > 0 && curY < world.Height - 50)
            {
                if (world.InWorld(minl, curY + 1, 5) && !world.IsActive(minl, curY + 1) && world.GetWallType(minl, curY + 1) == 244)
                    break;
                if (world.InWorld(minr, curY + 1, 5) && !world.IsActive(minr, curY + 1) && world.GetWallType(minr, curY + 1) == 244)
                    break;

                for (int k = minl - 1; k <= minr + 1; k++)
                {
                    if (!world.InWorld(k, curY, 5)) continue;
                    if (k > minl && k < minr)
                    {
                        world.ClearTile(k, curY);
                        world.SetWall(k, curY, 244);
                    }
                    else
                    {
                        world.SetTile(k, curY, 191);
                        if (curY >= context.WorldSurface) world.SetWall(k, curY, 244);
                    }
                }

                int midX = (minl + minr) / 2;
                if (world.InWorld(midX, curY, 5))
                {
                    world.ClearTile(midX, curY);
                    world.SetTile(midX, curY, TileID.Platforms);
                }

                stepCounter++;
                if (stepCounter >= 6)
                {
                    stepCounter = 0;
                    int dir = rng.Next(3);
                    int dx = dir == 0 ? -1 : (dir == 1 ? 1 : 0);
                    minl = Math.Clamp(minl + dx, 10, world.Width - 15);
                    minr = Math.Clamp(minr + dx, minl + 2, world.Width - 10);
                }

                curY++;
                depth--;
            }
        }

        // 1:1 Pass 047: LivingTreeWalls (0x19453e8)
        private static void PassLivingTreeWalls(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            for (int i = 25; i < world.Width - 25; i++)
            {
                int xLeft = i - 1, xRight = i + 1;
                for (int j = 25; j < context.WorldSurface && j < world.Height - 5; j++)
                {
                    if (world.GetTileType(i, j) == 191 ||
                        world.GetTileType(i, j - 1) == 191 ||
                        world.GetTileType(xLeft, j) == 191 ||
                        world.GetTileType(xRight, j) == 191 ||
                        world.GetTileType(i, j + 1) == 191)
                    {
                        bool enclosed = true;
                        for (int k = xLeft; k <= xRight; k++)
                        {
                            for (int l = -1; l <= 1; l++)
                            {
                                if (k != i && l != 0)
                                {
                                    if (!world.IsActive(k, j + l) || world.GetTileType(k, j + l) != 191)
                                        enclosed &= world.GetWallType(k, j + l) == 244;
                                }
                            }
                        }
                        if (enclosed) world.SetWall(i, j, 244);
                    }
                }
            }
        }

        // 1:1 Pass 048: DemonAndCrimsonAltars (0x1945a28)
        private static void PassDemonAndCrimsonAltars(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int count = (int)((world.Width * (double)world.Height) * 3.3e-06);
            if (context.RemixWorldGen) count *= 3;
            if (context.DualDungeonsSecretSeed) count /= 2;

            int minY = context.RemixWorldGen ? 100 : (int)((context.WorldSurface * 2.0 + context.RockLayer) / 3.0);
            int maxY = context.RemixWorldGen ? (int)(world.Height * 0.9) : (int)((context.RockLayer + (world.Height * 2 - 700)) / 3.0);
            if (maxY <= minY) maxY = minY + 50;

            for (int i = 0; i < count; i++)
            {
                int tries = 0;
                while (tries < 10000)
                {
                    int x;
                    do
                    {
                        x = rng.Next(281, Math.Max(282, world.Width - 283));
                    }
                    while (x > world.Width * 0.45 && x < world.Width * 0.55);

                    int y = rng.Next(minY, maxY);
                    double distShimmer = Math.Sqrt((x - context.ShimmerPosition.X) * (x - context.ShimmerPosition.X) +
                                                   (y - context.ShimmerPosition.Y) * (y - context.ShimmerPosition.Y));
                    if (!OceanDepths(world, x, y) && distShimmer >= 120.0 &&
                        (!context.DualDungeonsSecretSeed || !context.Structures.IntersectsAnyPotentialDungeonBounds(x, y, 0)))
                    {
                        int style = world.IsCrimson ? 1 : 0;
                        if (context.DrunkWorldGen)
                            style = (context.CrimsonLeft ? (x < world.Width / 2) : (x >= world.Width / 2)) ? 1 : 0;

                        if (!IsTileNearby(world, x, y, TileID.DemonAltar, 3) && world.InWorld(x, y, 10) &&
                            !IsDungeonWall(world.GetWallType(x, y)) &&
                            IsDungeonAreaClear(world, x - 1, y - 1, 3, 2, requireDungeonWall: false) &&
                            CanStandOnSolid(world, x - 1, y + 1, 3))
                        {
                            PlaceMultiTile(world, x - 1, y - 1, TileID.DemonAltar, 3, 2, style * 54, 0);
                            break;
                        }
                    }
                    tries++;
                }
            }
        }
    }
}
