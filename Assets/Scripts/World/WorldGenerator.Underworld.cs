using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Underworld (0x19305ac..0x1934500) — Stage 031
        private static void PassUnderworld(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            int num = maxTilesY - rng.Next(150, 190);
            int num2 = maxTilesY - rng.Next(40, 70);

            // 1. Ash ceiling & underworld cavity
            for (int i = 0; i < maxTilesX; i++)
            {
                num += rng.Next(-3, 4);
                if (num < maxTilesY - 190) num = maxTilesY - 190;
                if (num > maxTilesY - 160) num = maxTilesY - 160;

                bool spiderHell = context.NotTheBeesAndForTheWorthyNoCelebration && !context.NoSpiderCavesActuallyNoSpiderCaves;
                int num3 = context.NotTheBeesAndForTheWorthyNoCelebration ? (num - 30) : num;
                int startY = Math.Max(0, num3 - rng.Next(3) - 20);

                for (int j = startY; j < maxTilesY; j++)
                {
                    int idx = world.Index(i, j);
                    if (j <= num3 && spiderHell)
                    {
                        world.SetWall(i, j, WallID.SpiderUnsafe);
                        continue;
                    }

                    if (j < num)
                    {
                        world.TileType[idx] = TileID.Ash;
                        if (spiderHell)
                            world.SetWall(i, j, WallID.SpiderUnsafe);
                    }
                    else
                    {
                        world.ClearTile(i, j);
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        if (spiderHell)
                        {
                            world.SetWall(i, j, WallID.SpiderUnsafe);
                            if (j < num2 && rng.Next(10) == 0)
                            {
                                world.SetTile(i, j, TileID.Cobweb, active: true);
                                world.Flags[idx] = 1;
                            }
                        }
                        else
                        {
                            world.SetWall(i, j, 0);
                        }
                    }
                }
            }

            // 2. Lava lake fill
            for (int k = 10; k < maxTilesX - 10; k++)
            {
                num2 += rng.Next(-10, 11);
                if (num2 > maxTilesY - 60) num2 = maxTilesY - 60;
                if (num2 < maxTilesY - 100) num2 = maxTilesY - 120;

                for (int l = Math.Max(0, num2); l < maxTilesY - 10; l++)
                {
                    int idx = world.Index(k, l);
                    if ((world.Flags[idx] & 1) == 0)
                    {
                        world.LiquidType[idx] = 1;
                        world.Liquid[idx] = 255;
                    }
                }
            }

            // 3. Ash pillars/stalactites
            for (int m = 0; m < maxTilesX; m++)
            {
                if (rng.Next(50) == 0)
                {
                    int num4 = maxTilesY - 65;
                    while (num4 > maxTilesY - 135 && !world.IsActive(m, num4))
                        num4--;

                    TileRunner(context, rng.Next(0, maxTilesX), num4 + rng.Next(20, 50), rng.Next(15, 20), 1000, TileID.Ash, true, 0.0, rng.Next(1, 3), true, true, -1);
                }
            }

            LiquidSim.QuickWater(world, -2, context.LavaLine);

            // 4. Ash islands & underworld caverns
            for (int n = 0; n < maxTilesX; n++)
            {
                if (rng.Next(13) != 0) continue;

                int num5 = maxTilesY - 65;
                while (num5 > maxTilesY - 140 && (world.Liquid[world.Index(n, num5)] > 0 || world.IsActive(n, num5)))
                    num5--;

                if ((!context.DrunkWorldGen && !context.RemixWorldGen) || rng.Next(3) == 0 || !(n > maxTilesX * 0.4 && n < maxTilesX * 0.6))
                {
                    TileRunner(context, n, num5 - rng.Next(2, 5), rng.Next(5, 30), 1000, TileID.Ash, true, 0.0, rng.Next(1, 3), true, true, -1);
                }

                double num6 = rng.Next(1, 3);
                if (rng.Next(3) == 0) num6 *= 0.5;

                if ((!context.DrunkWorldGen && !context.RemixWorldGen) || rng.Next(3) == 0 || !(n > maxTilesX * 0.4 && n < maxTilesX * 0.6))
                {
                    if (rng.Next(2) == 0)
                        TileRunner(context, n, num5 - rng.Next(2, 5), (int)(num6 * rng.Next(5, 15)), (int)(num6 * rng.Next(10, 15)), TileID.Ash, true, 1.0, 0.3, false, true, -1);
                    if (rng.Next(2) == 0)
                        TileRunner(context, n, num5 - rng.Next(2, 5), (int)(num6 * rng.Next(5, 15)), (int)(num6 * rng.Next(10, 15)), TileID.Ash, true, -1.0, 0.3, false, true, -1);
                }

                TileRunner(context, n + rng.Next(-10, 10), num5 + rng.Next(-10, 10), rng.Next(5, 15), rng.Next(5, 10), -2, false, rng.Next(-1, 3), rng.Next(-1, 3), false, true, -1);

                if (rng.Next(3) == 0)
                    TileRunner(context, n + rng.Next(-10, 10), num5 + rng.Next(-10, 10), rng.Next(10, 30), rng.Next(10, 20), -2, false, rng.Next(-1, 3), rng.Next(-1, 3), false, true, -1);

                if (rng.Next(5) == 0)
                    TileRunner(context, n + rng.Next(-15, 15), num5 + rng.Next(-15, 10), rng.Next(15, 30), rng.Next(5, 20), -2, false, rng.Next(-1, 3), rng.Next(-1, 3), false, true, -1);
            }

            // 5. Small cavern cutouts
            for (int num7 = 0; num7 < maxTilesX; num7++)
            {
                TileRunner(context, rng.Next(20, maxTilesX - 20), rng.Next(maxTilesY - 180, maxTilesY - 10), rng.Next(2, 7), rng.Next(2, 7), -2, false, 0.0, 0.0, false, true, -1);
            }

            if (context.DrunkWorldGen || context.RemixWorldGen)
            {
                for (int num8 = 0; num8 < maxTilesX * 2; num8++)
                {
                    TileRunner(context, rng.Next((int)(maxTilesX * 0.35), (int)(maxTilesX * 0.65)), rng.Next(maxTilesY - 180, maxTilesY - 10), rng.Next(5, 20), rng.Next(5, 10), -2, false, 0.0, 0.0, false, true, -1);
                }
            }

            // 6. Lava crust strips
            for (int num9 = 0; num9 < maxTilesX; num9++)
            {
                int i1 = world.Index(num9, maxTilesY - 145);
                if ((world.Flags[i1] & 1) == 0) { world.Liquid[i1] = 255; world.LiquidType[i1] = 1; }
                int i2 = world.Index(num9, maxTilesY - 144);
                if ((world.Flags[i2] & 1) == 0) { world.Liquid[i2] = 255; world.LiquidType[i2] = 1; }
            }

            // 7. Hellstone ore (tile 58)
            for (int num10 = 0; num10 < (int)((double)(maxTilesX * maxTilesY) * 0.0008); num10++)
            {
                TileRunner(context, rng.Next(0, maxTilesX), rng.Next(maxTilesY - 140, maxTilesY), rng.Next(2, 7), rng.Next(3, 7), TileID.Hellstone, false, 0.0, 0.0, false, true, -1);
            }

            // 8. Ash forest / Remix starting mound
            if (context.RemixWorldGen)
            {
                GenerateUnderworldStartingMound(context);
            }
            else if (!context.DrunkWorldGen)
            {
                for (int num11 = 25; num11 < maxTilesX - 25; num11++)
                {
                    if (num11 >= maxTilesX * 0.17 && num11 <= maxTilesX * 0.83) continue;
                    int endY = maxTilesY + rng.Next(-1, 2) - 100;
                    for (int num12 = Math.Max(1, maxTilesY - 300); num12 < endY; num12++)
                    {
                        if (world.GetTileType(num11, num12) == TileID.Ash && world.IsActive(num11, num12) &&
                            (!world.IsActive(num11 - 1, num12 - 1) || !world.IsActive(num11, num12 - 1) || !world.IsActive(num11 + 1, num12 - 1) ||
                             !world.IsActive(num11 - 1, num12 + 1) || !world.IsActive(num11, num12 + 1) || !world.IsActive(num11 + 1, num12 + 1)))
                        {
                            world.TileType[world.Index(num11, num12)] = 633; // AshGrass
                        }
                    }
                }
                for (int num13 = 25; num13 < maxTilesX - 25; num13++)
                {
                    if (num13 >= maxTilesX * 0.17 && num13 <= maxTilesX * 0.83) continue;
                    for (int num14 = Math.Max(1, maxTilesY - 200); num14 < maxTilesY - 50; num14++)
                    {
                        if (world.GetTileType(num13, num14) == 633 && world.IsActive(num13, num14) && !world.IsActive(num13, num14 - 1) && rng.Next(3) == 0)
                            TryGrowingAshTree(context, num13, num14);
                    }
                }
            }

            AddHellHouses(context);

            if (context.DrunkWorldGen)
            {
                for (int num15 = 25; num15 < maxTilesX - 25; num15++)
                {
                    int endY = maxTilesY + rng.Next(-1, 2) - 100;
                    for (int num16 = Math.Max(1, maxTilesY - 300); num16 < endY; num16++)
                    {
                        if (world.GetTileType(num15, num16) == TileID.Ash && world.IsActive(num15, num16) &&
                            (!world.IsActive(num15 - 1, num16 - 1) || !world.IsActive(num15, num16 - 1) || !world.IsActive(num15 + 1, num16 - 1) ||
                             !world.IsActive(num15 - 1, num16 + 1) || !world.IsActive(num15, num16 + 1) || !world.IsActive(num15 + 1, num16 + 1)))
                        {
                            world.TileType[world.Index(num15, num16)] = 633;
                        }
                    }
                }
                for (int num17 = 25; num17 < maxTilesX - 25; num17++)
                {
                    for (int num18 = Math.Max(1, maxTilesY - 200); num18 < maxTilesY - 50; num18++)
                    {
                        if (world.GetTileType(num17, num18) == 633 && world.IsActive(num17, num18) && !world.IsActive(num17, num18 - 1) && rng.Next(3) == 0)
                            TryGrowingAshTree(context, num17, num18);
                    }
                }
            }
        }

        private static void TryGrowingAshTree(WorldGenerationContext context, int x, int y)
        {
            var world = context.World;
            var rng = context.Random;
            if (!world.InWorld(x, y, 6)) return;
            if (world.Liquid[world.Index(x, y - 1)] > 0) return;

            // Keep clean horizontal/vertical spacing between neighboring ash trees even on stepped slopes
            for (int nx = x - 4; nx <= x + 4; nx++)
            {
                for (int ny = y - 6; ny <= y + 3; ny++)
                {
                    if (!world.InBounds(nx, ny)) continue;
                    if (world.IsActive(nx, ny) && world.GetTileType(nx, ny) == TileID.TreeAsh)
                        return;
                }
            }

            // Measure available vertical headroom (underworld ceilings can be low); adapt height cleanly
            int desired = rng.Next(5, 13);
            int maxClear = 0;
            for (int ty = 1; ty <= desired + 2; ty++)
            {
                if (!world.InBounds(x, y - ty) || world.IsActive(x, y - ty) || world.Liquid[world.Index(x, y - ty)] > 0)
                    break;
                maxClear = ty;
            }
            if (maxClear < 5) return;
            int height = Math.Min(desired, maxClear - 1);

            bool leftRoot = world.InWorld(x - 1, y, 4) && SolidTile(world, x - 1, y) && !world.IsActive(x - 1, y - 1);
            bool rightRoot = world.InWorld(x + 1, y, 4) && SolidTile(world, x + 1, y) && !world.IsActive(x + 1, y - 1);

            for (int ty = 1; ty <= height; ty++)
            {
                int py = y - ty;
                short fx = 0;
                short fy = (short)(rng.Next(3) * 22);
                if (ty == 1)
                {
                    if (leftRoot && rightRoot) { fx = 88; fy = (short)(132 + rng.Next(3) * 22); }
                    else if (leftRoot) { fx = 66; fy = (short)(132 + rng.Next(3) * 22); }
                    else if (rightRoot) { fx = 0; fy = (short)(132 + rng.Next(3) * 22); }
                }
                else if (ty == height)
                {
                    fx = 22;
                    fy = (short)(198 + rng.Next(3) * 22);
                }
                world.SetTile(x, py, TileID.TreeAsh, active: true, frameX: fx, frameY: fy);

                if (ty >= 3 && ty <= height - 2)
                {
                    int branchRoll = rng.Next(5);
                    if (branchRoll == 0 && world.InWorld(x - 1, py, 4) && !world.IsActive(x - 1, py))
                    {
                        world.SetTile(x - 1, py, TileID.TreeAsh, active: true, frameX: 44, frameY: (short)(198 + rng.Next(3) * 22));
                        world.FrameX[world.Index(x, py)] = 66;
                        world.FrameY[world.Index(x, py)] = (short)(rng.Next(3) * 22);
                    }
                    else if (branchRoll == 1 && world.InWorld(x + 1, py, 4) && !world.IsActive(x + 1, py))
                    {
                        world.SetTile(x + 1, py, TileID.TreeAsh, active: true, frameX: 66, frameY: (short)(198 + rng.Next(3) * 22));
                        world.FrameX[world.Index(x, py)] = 44;
                        world.FrameY[world.Index(x, py)] = (short)(rng.Next(3) * 22);
                    }
                }
            }

            if (leftRoot)
                world.SetTile(x - 1, y - 1, TileID.TreeAsh, active: true, frameX: 44, frameY: (short)(132 + rng.Next(3) * 22));
            if (rightRoot)
                world.SetTile(x + 1, y - 1, TileID.TreeAsh, active: true, frameX: 22, frameY: (short)(132 + rng.Next(3) * 22));
        }

        private static void GenerateUnderworldStartingMound(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            int num = (int)(world.Width * 0.38f);
            int num2 = (int)(world.Width * 0.62f);
            int num3 = world.Height - 1;
            LiquidSim.QuickWater(world, -2, context.LavaLine);

            bool flag = false;
            for (int i = num; i < num2 || num3 < world.Height - 1; i++)
            {
                if (flag)
                {
                    if (i >= num2)
                    {
                        num3 += rng.Next(1, 4);
                        if (num3 > world.Height - 1) num3 = world.Height - 1;
                    }
                    else
                    {
                        int mid = world.Width / 2;
                        if (i <= mid - 5 || i >= mid + 5)
                        {
                            if (rng.Next(4) == 0)
                            {
                                int prev = num3;
                                if (rng.Next(3) == 0) num3 = prev + rng.Next(-1, 2);
                                else if (rng.Next(6) == 0) num3 = prev + rng.Next(-2, 3);
                                else if (rng.Next(8) == 0) num3 = prev + rng.Next(-4, 5);
                            }
                        }
                        num3 = Math.Max(world.Height - 160, Math.Min(world.Height - 135, num3));
                    }
                }
                else
                {
                    num3 -= rng.Next(1, 4);
                    if (num3 < world.Height - 135) flag = true;
                }

                for (int j = num3; j > num3 - 20; j--)
                {
                    if (j >= 0) world.Liquid[world.Index(i, j)] = 0;
                }
                for (int k = num3; k < world.Height; k++)
                {
                    int idx = world.Index(i, k);
                    world.ClearTile(i, k);
                    world.Liquid[idx] = 0;
                    world.LiquidType[idx] = 0;
                    world.SetWall(i, k, 0);
                    world.SetTile(i, k, TileID.Ash, active: true);
                }
            }

            LiquidSim.QuickWater(world, -2, context.LavaLine);
            num2 += 15;
            for (int l = num; l < num2; l++)
            {
                for (int m = Math.Max(1, world.Height - 300); m < world.Height - 115; m++)
                {
                    world.Liquid[world.Index(l, m)] = 0;
                    if (world.GetTileType(l, m) == TileID.Ash && world.IsActive(l, m) &&
                        (!world.IsActive(l - 1, m - 1) || !world.IsActive(l, m - 1) || !world.IsActive(l + 1, m - 1) ||
                         !world.IsActive(l - 1, m + 1) || !world.IsActive(l, m + 1) || !world.IsActive(l + 1, m + 1)))
                    {
                        world.TileType[world.Index(l, m)] = 633;
                    }
                }
            }
            for (int n = num; n < num2; n++)
            {
                for (int ty = Math.Max(1, world.Height - 200); ty <= world.Height - 116; ty++)
                {
                    if (world.GetTileType(n, ty) == 633 && world.IsActive(n, ty) && !world.IsActive(n, ty - 1) && rng.Next(3) == 0)
                        TryGrowingAshTree(context, n, ty);
                }
            }
        }

        private static void AddHellHouses(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            int num = (int)(world.Width * 0.25);

            // 1. Place HellForts
            for (int i = 100; i < world.Width - 100; i++)
            {
                if (i > num && (context.DrunkWorldGen || context.RemixWorldGen) && i < world.Width - num) continue;
                if (!context.DrunkWorldGen && !context.RemixWorldGen && (i < num || i > world.Width - num)) continue;

                int num2 = world.Height - 40;
                while (num2 > 10 && (world.IsActive(i, num2) || world.Liquid[world.Index(i, num2)] > 0))
                    num2--;

                if (world.IsActive(i, num2 + 1))
                {
                    ushort brick = (ushort)rng.Next(75, 77);
                    if (rng.Next(5) >= 1) brick = 75;
                    byte wall = (byte)(brick == 75 ? 14 : 13);
                    if (context.GetGoodWorldGen) brick = 76;

                    HellFort(context, i, num2, brick, wall);
                    i += rng.Next(30, 130);
                    if (rng.Next(10) == 0) i += rng.Next(0, 200);
                }
            }

            // 2. Demon Torches (tile 4, style 7)
            double num4 = (world.Width / 4200) * 200.0;
            int placedCount = 0;
            int failCount = 0;
            while ((float)placedCount < (float)num4)
            {
                int tx = rng.Next((int)(world.Width * 0.2), (int)(world.Width * 0.8));
                int ty = rng.Next(world.Height - 300, world.Height - 20);
                bool placed = false;
                if (world.IsActive(tx, ty) && (world.GetTileType(tx, ty) == 75 || world.GetTileType(tx, ty) == 76))
                {
                    int dir = world.GetWallType(tx - 1, ty) != 0 ? -1 : (world.GetWallType(tx + 1, ty) != 0 ? 1 : 0);
                    int placeX = tx + dir;
                    if (!world.IsActive(placeX, ty) && !world.IsActive(placeX, ty + 1))
                    {
                        bool nearTorch = false;
                        for (int ox = tx - 8; ox < tx + 8 && !nearTorch; ox++)
                            for (int oy = ty - 8; oy < ty + 8; oy++)
                                if (world.InWorld(ox, oy) && world.IsActive(ox, oy) && world.GetTileType(ox, oy) == 4)
                                { nearTorch = true; break; }

                        if (!nearTorch)
                        {
                            world.SetTile(placeX, ty, 4, active: true);
                            placedCount++;
                            failCount = 0;
                            placed = true;
                        }
                    }
                }
                if (!placed)
                {
                    failCount++;
                    if (failCount >= 1000) { placedCount++; failCount = 0; }
                }
            }

            // 3. Obsidian Furniture
            double num10 = 4200000.0 / world.Width;
            for (int j = 0; j < num10; j++)
            {
                int fx = rng.Next(num, world.Width - num);
                int fy = rng.Next(world.Height - 250, world.Height - 20);
                int tries = 100001;
                while ((world.GetWallType(fx, fy) != 13 && world.GetWallType(fx, fy) != 14) || world.IsActive(fx, fy))
                {
                    fx = rng.Next(num, world.Width - num);
                    fy = rng.Next(world.Height - 250, world.Height - 20);
                    if (context.DrunkWorldGen || context.RemixWorldGen)
                        fx = rng.Next(2) == 0 ? rng.Next(50, num) : rng.Next(world.Width - num, world.Width - 50);
                    if (--tries == 0) break;
                }
                if (tries == 0) continue;

                fy--;
                while (!SolidTile(world, fx, fy + 1) && fy + 1 < world.Height - 20) fy++;

                int lx = fx, rx = fx, span = -2;
                while (lx > 5 && !world.IsActive(lx, fy) && SolidTile(world, lx, fy + 1)) { lx--; span++; }
                while (rx < world.Width - 5 && !world.IsActive(rx, fy) && SolidTile(world, rx, fy + 1)) { rx++; span++; }

                int cx = (lx + rx) / 2;
                if (world.IsActive(cx, fy) || (world.GetWallType(cx, fy) != 13 && world.GetWallType(cx, fy) != 14) || !SolidTile(world, cx, fy + 1))
                    continue;

                int r = rng.Next(13);
                int halfW = (r == 0 || r == 5 || r == 6 || r == 7 || r == 8 || r == 10) ? 5 : (r == 1 || r == 3 ? 4 : (r == 11 ? 2 : 3));
                int height = (r == 0 || r == 6 || r == 7 || r == 8 || r == 11) ? 4 : (r == 3 ? 6 : (r == 2 || r == 9 ? 5 : 3));

                for (int x = cx - halfW; x <= cx + halfW && r != -1; x++)
                    for (int y = fy - height; y <= fy; y++)
                        if (!world.InWorld(x, y) || world.IsActive(x, y)) { r = -1; break; }

                if (halfW * 1.75 > span) r = -1;

                switch (r)
                {
                    case 0:
                        rng.Next(6);
                        if (CanStandOnSolid(world, cx - 1, fy + 1, 3))
                            PlaceMultiTile(world, cx - 1, fy - 1, TileID.Tables, 3, 2, 0, 0);
                        break;
                    case 1:
                        rng.Next(4);
                        if (CanStandOnSolid(world, cx, fy + 1, 2))
                            PlaceMultiTile(world, cx, fy, TileID.WorkBenches, 2, 1, 0, 0);
                        rng.Next(2);
                        break;
                    case 2:
                        if (CanStandOnSolid(world, cx, fy + 1, 2))
                            PlaceMultiTile(world, cx, fy - 2, TileID.Statues, 2, 3, 0, 0);
                        break;
                    case 3:
                        if (CanStandOnSolid(world, cx - 1, fy + 1, 3))
                            PlaceMultiTile(world, cx - 1, fy - 3, TileID.Bookcases, 3, 4, 0, 0);
                        break;
                    case 4:
                        rng.Next(2);
                        if (CanStandOnSolid(world, cx, fy + 1, 1))
                            PlaceMultiTile(world, cx, fy - 1, TileID.Chairs, 1, 2, 0, 0);
                        break;
                    case 5:
                        rng.Next(2);
                        if (CanStandOnSolid(world, cx - 1, fy + 1, 4))
                            PlaceMultiTile(world, cx - 1, fy - 1, TileID.Beds, 4, 2, 0, 0);
                        break;
                    case 6:
                        if (CanStandOnSolid(world, cx - 1, fy + 1, 3))
                            PlaceMultiTile(world, cx - 1, fy - 1, TileID.Pianos, 3, 2, 0, 0);
                        break;
                    case 7:
                        if (CanStandOnSolid(world, cx - 1, fy + 1, 3))
                            PlaceMultiTile(world, cx - 1, fy - 1, TileID.Dressers, 3, 2, 0, 0);
                        break;
                    case 8:
                        if (CanStandOnSolid(world, cx - 1, fy + 1, 3))
                            PlaceMultiTile(world, cx - 1, fy - 1, TileID.Benches, 3, 2, 0, 0);
                        break;
                    case 9:
                        if (CanStandOnSolid(world, cx, fy + 1, 2))
                            PlaceMultiTile(world, cx, fy - 4, TileID.GrandfatherClocks, 2, 5, 0, 0);
                        break;
                    case 10:
                        rng.Next(2);
                        if (CanStandOnSolid(world, cx - 1, fy + 1, 4))
                            PlaceMultiTile(world, cx - 1, fy - 1, TileID.Bathtubs, 4, 2, 0, 0);
                        break;
                    case 11:
                        if (CanStandOnSolid(world, cx, fy + 1, 1))
                            PlaceMultiTile(world, cx, fy - 2, TileID.Lamps, 1, 3, 0, 0);
                        break;
                    case 12:
                        if (CanStandOnSolid(world, cx - 1, fy + 1, 3))
                            PlaceMultiTile(world, cx - 1, fy - 1, 100, 3, 2, 0, 0);
                        break;
                }
            }

            // 4. Hell Paintings
            double num13 = 420000.0 / world.Width;
            for (int k = 0; k < num13; k++)
            {
                int px = rng.Next(num, world.Width - num);
                int py = rng.Next(world.Height - 250, world.Height - 20);
                int tries = 0;
                while ((world.GetWallType(px, py) != 13 && world.GetWallType(px, py) != 14) || world.IsActive(px, py))
                {
                    px = rng.Next(num, world.Width - num);
                    py = rng.Next(world.Height - 250, world.Height - 20);
                    if (context.DrunkWorldGen || context.RemixWorldGen)
                        px = rng.Next(2) == 0 ? rng.Next(50, num) : rng.Next(world.Width - num, world.Width - 50);
                    if (--tries == -100000) break;
                }
                if (1 - tries >= 100001) continue;

                int cx = px, cy = py;
                for (int pass = 0; pass < 2; pass++)
                {
                    int lx = cx, rx = cx;
                    while (lx > 10 && !world.IsActive(lx, cy) && (world.GetWallType(lx, cy) == 13 || world.GetWallType(lx, cy) == 14)) lx--;
                    while (rx < world.Width - 10 && !world.IsActive(rx, cy) && (world.GetWallType(rx, cy) == 13 || world.GetWallType(rx, cy) == 14)) rx++;
                    cx = (lx + rx) / 2;
                    int ty = cy, by = cy;
                    while (ty > 10 && !world.IsActive(cx, ty) && (world.GetWallType(cx, ty) == 13 || world.GetWallType(cx, ty) == 14)) ty--;
                    while (by < world.Height - 10 && !world.IsActive(cx, by) && (world.GetWallType(cx, by) == 13 || world.GetWallType(cx, by) == 14)) by++;
                    cy = (ty + by) / 2;
                }

                int w = -2, lx2 = cx, rx2 = cx;
                while (lx2 > 10 && !world.IsActive(lx2, cy) && !world.IsActive(lx2, cy - 1) && !world.IsActive(lx2, cy + 1)) { lx2--; w++; }
                while (rx2 < world.Width - 10 && !world.IsActive(rx2, cy) && !world.IsActive(rx2, cy - 1) && !world.IsActive(rx2, cy + 1)) { rx2++; w++; }
                cx = (lx2 + rx2) / 2;

                int h = -2, ty2 = cy, by2 = cy;
                while (ty2 > 10 && !world.IsActive(cx, ty2) && !world.IsActive(cx - 1, ty2) && !world.IsActive(cx + 1, ty2)) { ty2--; h++; }
                while (by2 < world.Height - 10 && !world.IsActive(cx, by2) && !world.IsActive(cx - 1, by2) && !world.IsActive(cx + 1, by2)) { by2++; h++; }
                cy = (ty2 + by2) / 2;

                if (w >= 8 && h >= 6)
                {
                    // RandHellPicture consumes rng.Next(4)
                    rng.Next(4);
                    PlaceMultiTile(world, cx - 1, cy - 1, TileID.Painting3X3, 3, 3, 0, 0);
                }
            }

            // 5. Hanging Lanterns, Chandeliers, and Hell Banners
            int[] bannerStyles = new int[3];
            bannerStyles[0] = rng.Next(16, 22);
            do { bannerStyles[1] = rng.Next(16, 22); } while (bannerStyles[1] == bannerStyles[0]);
            do { bannerStyles[2] = rng.Next(16, 22); } while (bannerStyles[2] == bannerStyles[0] || bannerStyles[2] == bannerStyles[1]);

            for (int l = 0; l < num13; l++)
            {
                int bx = rng.Next(num, world.Width - num);
                int by = rng.Next(world.Height - 250, world.Height - 20);
                int tries = 0;
                while ((world.GetWallType(bx, by) != 13 && world.GetWallType(bx, by) != 14) || world.IsActive(bx, by))
                {
                    bx = rng.Next(num, world.Width - num);
                    by = rng.Next(world.Height - 250, world.Height - 20);
                    if (context.DrunkWorldGen || context.RemixWorldGen)
                        bx = rng.Next(2) == 0 ? rng.Next(50, num) : rng.Next(world.Width - num, world.Width - 50);
                    if (--tries == -100000) break;
                }
                if (1 - tries >= 100001) continue;

                int cy = by + 2;
                while (cy - 2 >= 11 && !SolidTile(world, bx, cy - 2)) cy--;
                if (world.GetWallType(bx, cy) != 13 && world.GetWallType(bx, cy) != 14) continue;

                int kind = rng.Next(3);
                int maxX = bx + (kind == 1 ? 3 : 1);
                int maxY = cy + (kind == 2 ? 2 : 3);
                bool clear = true;
                for (int x = bx - 1; x <= maxX && clear; x++)
                {
                    for (int y = cy; y <= maxY; y++)
                    {
                        if (!world.InWorld(x, y)) { clear = false; break; }
                        if (!world.IsActive(x, y)) continue;
                        if (x < bx || x == maxX)
                        {
                            ushort t = world.GetTileType(x, y);
                            if (t == 10 || t == 11 || t == 34 || t == 42 || t == 91) { clear = false; break; }
                        }
                        else { clear = false; break; }
                    }
                }
                if (!clear) continue;

                if (kind == 2) PlaceMultiTile(world, bx, cy, TileID.HangingLanterns, 1, 2, 0, 0);
                else if (kind == 1) PlaceMultiTile(world, bx, cy, TileID.Chandeliers, 3, 3, 0, 0);
                else
                {
                    int bStyle = bannerStyles[rng.Next(3)];
                    PlaceMultiTile(world, bx, cy, TileID.Banners, 1, 3, bStyle * 18, 0);
                }
            }
        }

        private static void HellFort(WorldGenerationContext context, int i, int j, ushort type = 75, byte wall = 14)
        {
            var world = context.World;
            var rng = context.Random;
            int[] colX0 = new int[5], colX1 = new int[5];
            int[] rowY0 = new int[10], rowY1 = new int[10];

            int num = context.DrunkWorldGen ? 40 : 20;
            int num2 = context.DrunkWorldGen ? 8 : 4;
            if (context.ErrorWorldSecretSeed)
            {
                if (rng.Next(15) == 0) num *= 3;
                if (rng.Next(15) == 0) j -= rng.Next(400);
            }

            colX0[2] = i - rng.Next(num2 / 2, num / 2);
            colX1[2] = i + rng.Next(num2 / 2, num / 2);
            colX0[3] = colX1[2];
            colX1[3] = colX0[3] + rng.Next(num2, num);
            colX0[4] = colX1[3];
            colX1[4] = colX0[4] + rng.Next(num2, num);
            colX1[1] = colX0[2];
            colX0[1] = colX1[1] - rng.Next(num2, num);
            colX1[0] = colX0[1];
            colX0[0] = colX1[0] - rng.Next(num2, num);

            rowY0[3] = j - rng.Next(6, 12);
            rowY1[3] = j;
            for (int k = 4; k < 10; k++) { rowY0[k] = j; j += rng.Next(6, 12); rowY1[k] = j; }
            int top = rowY0[3];
            for (int k = 2; k >= 0; k--) { rowY1[k] = top; top -= rng.Next(6, 12); rowY0[k] = top; }

            bool[,] rooms = new bool[5, 10];
            int minFloor = 3, maxFloor = 3;
            bool flag1 = false, flag2 = false;

            for (int l = 0; l < 2; l++)
            {
                if (rng.Next(3) != 0 && !context.DrunkWorldGen) continue;
                int row = rng.Next(10);
                if (row < minFloor) minFloor = row;
                if (row > maxFloor) maxFloor = row;

                int col;
                if (rng.Next(2) == 0 || context.DrunkWorldGen)
                {
                    if (l == 0) { rooms[0, row] = true; rooms[1, row] = true; col = 0; }
                    else { rooms[3, row] = true; rooms[4, row] = true; col = 4; }
                }
                else
                {
                    col = l == 0 ? 1 : 3;
                    rooms[col, row] = true;
                }
                if (l == 0) flag1 = true; else flag2 = true;

                int dir = rng.Next(2) == 0 ? -1 : 1;
                if (rng.Next(10) >= 1)
                {
                    while (row >= 0 && row < 10) { rooms[col, row] = true; row += dir; }
                }
            }

            for (int m = 0; m < 5; m++)
            {
                bool clearCol = colX0[m] < 10 || colX1[m] > world.Width - 10;
                if (!clearCol)
                {
                    for (int y = context.UnderworldLayer; y < world.Height; y++)
                        if (world.GetWallType(colX0[m], y) != 0) { clearCol = true; break; }
                }
                if (clearCol)
                    for (int r = 0; r < 10; r++) rooms[m, r] = false;
            }

            int rMin = rng.Next(10); if (rMin < minFloor) minFloor = rMin;
            int rMax = rng.Next(10); if (rMax > maxFloor) maxFloor = rMax;
            if (!flag1 && !flag2)
            {
                while (maxFloor - minFloor < 5)
                {
                    int a = rng.Next(10); if (a < minFloor) minFloor = a;
                    int b = rng.Next(10); if (b > maxFloor) maxFloor = b;
                }
            }
            for (int n = minFloor; n <= maxFloor; n++) rooms[2, n] = true;

            for (int col = 0; col < 5; col++)
                for (int row = 0; row < 10; row++)
                    if (rooms[col, row] && ((rowY0[row] < context.UnderworldLayer && !context.ErrorWorldSecretSeed) || rowY1[row] > world.Height - 20))
                        rooms[col, row] = false;

            for (int col = 0; col < 5; col++)
            {
                for (int row = 0; row < 10; row++)
                {
                    if (!rooms[col, row]) continue;
                    for (int x = colX0[col]; x <= colX1[col]; x++)
                    {
                        for (int y = rowY0[row]; y <= rowY1[row]; y++)
                        {
                            if (!world.InWorld(x, y, 10)) continue;
                            world.Liquid[world.Index(x, y)] = 0;
                            if (x == colX0[col] || x == colX1[col] || y == rowY0[row] || y == rowY1[row])
                            {
                                world.SetTile(x, y, type, active: true);
                                world.Flags[world.Index(x, y)] = 1;
                            }
                            else
                            {
                                world.SetWall(x, y, wall);
                                world.ClearTile(x, y);
                            }
                        }
                    }
                }
            }

            for (int col = 0; col < 4; col++)
            {
                bool[] valid = new bool[10];
                bool any = false;
                for (int row = 0; row < 10; row++)
                    if (rooms[col, row] && rooms[col + 1, row]) { valid[row] = true; any = true; }
                if (any)
                {
                    int r; do { r = rng.Next(10); } while (!valid[r]);
                    int dx = colX1[col], dy = rowY1[r];
                    if (world.InWorld(dx, dy, 10))
                    {
                        for (int oy = 1; oy <= 3; oy++) { world.ClearTile(dx, dy - oy); world.SetWall(dx, dy - oy, wall); }
                        world.SetTile(dx, dy - 1, 10, active: true);
                    }
                }
            }

            for (int col = 0; col < 5; col++)
            {
                for (int row = 0; row < 10; row++)
                {
                    if (!rooms[col, row] || !world.InWorld(colX0[col], rowY1[row], 10)) continue;
                    if (row > 0 && rooms[col, row - 1] && colX1[col] - 1 > colX0[col] + 2)
                    {
                        int sx = rng.Next(colX0[col] + 2, colX1[col] - 1);
                        int ex = rng.Next(colX0[col] + 2, colX1[col] - 1);
                        int tries = 10001;
                        while ((ex - sx < 2 || ex - sx > 5) && --tries != 0)
                        {
                            sx = rng.Next(colX0[col] + 2, colX1[col] - 1);
                            ex = rng.Next(colX0[col] + 2, colX1[col] - 1);
                        }
                        if (tries > 0 && ex >= sx && sx >= 20 && ex <= world.Width - 20 && world.InWorld(sx, rowY0[row], 5))
                        {
                            for (int x = sx; x <= ex && x >= 20; x++)
                            {
                                world.SetTile(x, rowY0[row], TileID.Platforms, active: true);
                                world.SetWall(x, rowY0[row], wall);
                            }
                        }
                    }
                    if (col < 4 && rooms[col + 1, row] && rng.Next(3) == 0)
                    {
                        int dx = colX1[col], dy = rowY1[row];
                        for (int oy = 1; oy <= 3; oy++) { world.ClearTile(dx, dy - oy); world.SetWall(dx, dy - oy, wall); }
                        world.SetTile(dx, dy - 1, 10, active: true);
                    }
                }
            }

            for (int col = 0; col < 5; col++)
            {
                bool[] valid = new bool[10];
                bool any = false;
                for (int row = 0; row < 10; row++) if (rooms[col, row]) { valid[row] = true; any = true; }
                if (!any) continue;
                bool anyDry = false;
                for (int row = 0; row < 10; row++)
                {
                    if (!valid[row]) continue;
                    int dx = colX0[col] - 1, dy = rowY1[row];
                    if (world.InWorld(dx, dy, 5) && world.Liquid[world.Index(dx, dy - 1)] == 0 && world.Liquid[world.Index(dx, dy - 2)] == 0 && world.Liquid[world.Index(dx, dy - 3)] == 0)
                        anyDry = true;
                    else valid[row] = false;
                }
                if (anyDry)
                {
                    int r; do { r = rng.Next(10); } while (!valid[r]);
                    int dx = colX0[col], dy = rowY1[r];
                    if (world.InWorld(dx, dy, 5))
                    {
                        for (int oy = 1; oy <= 3; oy++) world.ClearTile(dx, dy - oy);
                        world.SetTile(dx, dy - 1, 10, active: true);
                    }
                }
                break;
            }

            for (int row = 0; row < 10; row++)
            {
                bool[] valid = new bool[5];
                bool any = false;
                for (int col = 0; col < 5; col++) if (rooms[col, row]) { valid[col] = true; any = true; }
                if (!any) continue;
                int c; do { c = rng.Next(5); } while (!valid[c]);
                if (colX1[c] - 1 <= colX0[c] + 2) break;
                int sx = rng.Next(colX0[c] + 2, colX1[c] - 1);
                int ex = rng.Next(colX0[c] + 2, colX1[c] - 1);
                int tries = 10001;
                while ((ex - sx < 2 || ex - sx > 5) && --tries != 0)
                {
                    sx = rng.Next(colX0[c] + 2, colX1[c] - 1);
                    ex = rng.Next(colX0[c] + 2, colX1[c] - 1);
                }
                if (tries == 0 || ex < sx || sx < 10) break;

                bool roofClear = true, roofDry = true;
                for (int x = sx; x <= ex && x <= world.Width - 10; x++)
                {
                    if (world.IsActive(x, rowY0[row] - 1)) roofClear = false;
                    if (world.Liquid[world.Index(x, rowY0[row] - 1)] > 0) roofDry = false;
                }
                if (roofClear && roofDry)
                {
                    for (int x = sx; x <= ex && x <= world.Width - 10 && x >= 10; x++)
                        world.SetTile(x, rowY0[row], TileID.Platforms, active: true);
                }
                break;
            }
        }
    }
}
