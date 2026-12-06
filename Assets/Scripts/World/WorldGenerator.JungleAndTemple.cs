using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pass 049: SurfaceWaterInJungle (0x194651c)
        private static void PassSurfaceWaterInJungle(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed) return;
            var world = context.World;
            for (int i = 0; i < world.Width; i++)
            {
                int y = Math.Max(2, (int)context.WorldSurfaceLow);
                while (y < context.WorldSurface - 1.0 && y < world.Height - 5)
                {
                    if (world.IsActive(i, y))
                    {
                        if (world.GetTileType(i, y) == TileID.JungleGrass)
                        {
                            int idx1 = world.Index(i, y - 1);
                            int idx2 = world.Index(i, y - 2);
                            world.Liquid[idx1] = 255; world.LiquidType[idx1] = 0;
                            world.Liquid[idx2] = 255; world.LiquidType[idx2] = 0;
                        }
                        break;
                    }
                    y++;
                }
            }
        }

        // 1:1 Pass 050: LihzahrdTemple (0x19467e4)
        private static void PassLihzahrdTemple(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            double num = 0.25;
            int num2 = 0, num3 = 0;

            while (true)
            {
                int y = rng.Next(Math.Min((int)context.RockLayer, world.Height - 601), Math.Max(Math.Min((int)context.RockLayer, world.Height - 601) + 1, world.Height - 600));
                double r = rng.NextDouble();
                int x = (int)(((num * r + 0.1) * (-context.DungeonSide) + 0.5) * world.Width);

                if (world.InWorld(x, y, 10) && world.IsActive(x, y) && world.GetTileType(x, y) == TileID.JungleGrass)
                {
                    MakeTemple(context, x, y);
                    return;
                }

                num3++;
                if (num3 == 1000002)
                {
                    if (num == 0.35)
                    {
                        num2++;
                        if (num2 > 10) break;
                    }
                    num = Math.Min(0.35, num + 0.05);
                    num3 = 0;
                }
            }

            int fallbackX = world.Width - context.DungeonLocation;
            int fallbackY = Math.Min(world.Height - 150, (int)context.RockLayer + 100);
            MakeTemple(context, fallbackX, fallbackY);
        }

        private static void MakeTemple(WorldGenerationContext context, int x, int y)
        {
            var world = context.World;
            var rng = context.Random;
            int count = rng.Next(Math.Max(2, (int)(world.Width / 4200.0 * 10.0)), Math.Max(3, (int)(world.Width / 4200.0 * 16.0)));
            if (context.DrunkWorldGen || context.GetGoodWorldGen) count *= 3;
            else if (context.RemixWorldGen) count *= 2;

            var rooms = new GenerationArea[count + 10];
            int initDir = rng.Next(2) == 0 ? -1 : 1;
            int num3 = rng.Next(1, 3);
            int num4 = 0, dir = initDir, curX = x, curY = y;

            for (int i = 0; i < count; i++)
            {
                int limitY = curY + 70;
                int offset = -10;
                num4++;
                int rw, rh, nx, ny;
                bool intersects;
                int guard = 0;
                do
                {
                    rw = rng.Next(25, 50);
                    rh = rng.Next(20, 35);
                    if (rh > rw) rh = rw;

                    if (i == count - 1 || limitY >= context.UnderworldY - 10)
                    {
                        rw = rng.Next(55, 65);
                        int rh2 = rng.Next(45, 50);
                        if (rh2 > rw) rh2 = rw;
                        rw = (int)(rw * 1.6);
                        rh = (int)(rh2 * 1.35);
                        curY += rng.Next(5, 10);
                        count = i + 1;
                    }

                    if (num4 > num3)
                    {
                        ny = curY + rng.Next(rh + 1, rh + 3) + offset;
                        nx = curX + rng.Next(-5, 6);
                        dir = -dir;
                    }
                    else
                    {
                        nx = curX + (rng.Next(rw + 1, rw + 3) + offset) * dir;
                        ny = curY + rng.Next(-5, 6);
                    }

                    nx = Math.Clamp(nx, rw / 2 + 15, world.Width - rw / 2 - 15);
                    ny = Math.Clamp(ny, rh / 2 + 15, world.Height - rh / 2 - 15);
                    rooms[i] = new GenerationArea(nx - rw / 2, ny - rh / 2, rw, rh);
                    intersects = false;
                    if (num4 > limitY && i > 0)
                    {
                        for (int j = 0; j < i; j++)
                            if (rooms[i].Intersects(rooms[j])) intersects = true;
                        if (rng.Next(100) == 0) offset++;
                    }
                    guard++;
                }
                while (intersects && guard < 200);

                curX = nx; curY = ny;
                if (num4 > num3) { num3++; num4 = 1; }
            }

            // Connect rooms with Lihzahrd Brick (226)
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x1 = rooms[i].X + (pass == 1 ? rooms[i].Width - 1 : 0);
                        int y1 = rooms[i].Y, y2 = y1 + rooms[i].Height;
                        int tx = rooms[0].X + (j == 1 ? rooms[0].Width - 1 : 0);
                        int ty1 = rooms[0].Y, ty2 = ty1 + rooms[0].Height;

                        while (y2 != ty2 || y1 != ty1 || x1 != tx)
                        {
                            if (x1 < tx) x1++; else if (x1 > tx) x1--;
                            if (y1 < ty1) y1++; else if (y1 > ty1) y1--;
                            if (y2 < ty2) y2++; else if (y2 > ty2) y2--;
                            for (int cy = y1; cy < y2; cy++)
                            {
                                if (world.InWorld(x1, cy, 5))
                                {
                                    world.Liquid[world.Index(x1, cy)] = 0;
                                    world.SetTile(x1, cy, TileID.LihzahrdBrick);
                                }
                            }
                        }
                    }
                }
            }

            // Carve individual rooms
            for (int i = 0; i < count; i++)
            {
                var r = rooms[i];
                for (int cx = r.X; cx < r.Right; cx++)
                    for (int cy = r.Y; cy < r.Bottom; cy++)
                        if (world.InWorld(cx, cy, 5))
                        {
                            world.Liquid[world.Index(cx, cy)] = 0;
                            world.SetTile(cx, cy, TileID.LihzahrdBrick);
                        }

                int minX = r.X + rng.Next(3, 8);
                int maxX = r.Right - rng.Next(3, 8);
                int minY = r.Y + rng.Next(3, 8);
                int maxY = r.Bottom - rng.Next(3, 8);
                int midX = (minX + maxX) / 2, midY = (minY + maxY) / 2;
                int cMinX = minX, cMaxX = maxX, cMinY = minY, cMaxY = maxY;

                for (int cx = minX; cx < maxX; cx++)
                {
                    for (int cy = minY; cy < maxY; cy++)
                    {
                        if (rng.Next(20) == 0) cMinY += rng.Next(-1, 2);
                        if (rng.Next(20) == 0) cMaxY += rng.Next(-1, 2);
                        if (rng.Next(20) == 0) cMinX += rng.Next(-1, 2);
                        if (rng.Next(20) == 0) cMaxX += rng.Next(-1, 2);
                        cMinX = Math.Clamp(cMinX, minX, midX);
                        cMaxX = Math.Clamp(cMaxX, midX, maxX);
                        cMinY = Math.Clamp(cMinY, minY, midY);
                        cMaxY = Math.Clamp(cMaxY, midY, maxY);
                        if (cx >= cMinX && cx <= cMaxX && cy >= cMinY && cy <= cMaxY && world.InWorld(cx, cy, 5))
                        {
                            world.ClearTile(cx, cy);
                            world.SetWall(cx, cy, WallID.LihzahrdBrickUnsafe);
                        }
                    }
                }
            }

            // Temple pather
            int pathX = Math.Clamp(x, 15, world.Width - 15);
            int pathY = Math.Clamp(y, 15, world.Height - 15);
            var accessPoints = new (int X, int Y)[count];
            for (int i = 0; i < count; i++)
            {
                var r = rooms[i];
                int rx1 = r.X + 8, ry1 = r.Y + 8;
                int rx2 = Math.Max(rx1 + 1, rx1 + r.Width - 16);
                int ry2 = Math.Max(ry1 + 1, ry1 + r.Height - 16);
                int px = i == count - 1 ? rx1 + (r.Width - 16) / 2 + rng.Next(-10, 10) : rng.Next(rx1, rx2);
                int py = i == count - 1 ? ry1 + (r.Height - 16) / 2 + rng.Next(-10, 10) : rng.Next(ry1, ry2);
                px = Math.Clamp(px, 15, world.Width - 15);
                py = Math.Clamp(py, 15, world.Height - 15);
                accessPoints[i] = (px, py);

                int guard = 0;
                while ((pathX != px || pathY != py) && guard++ < 500)
                    TemplePather(context, ref pathX, ref pathY, px, py);
            }

            int left = world.Width - 20, right = 20, top = world.Height - 20, bottom = 20;
            for (int i = 0; i < count; i++)
            {
                var r = rooms[i];
                if (r.Width > 0 && r.Height > 0)
                {
                    if (r.X < left) left = r.X;
                    if (r.Right > right) right = r.Right;
                    if (r.Y < top) top = r.Y;
                    if (r.Bottom > bottom) bottom = r.Bottom;
                }
            }
            left = Math.Max(10, left - 10);
            right = Math.Min(world.Width - 10, right + 10);
            top = Math.Max(10, top - 10);
            bottom = Math.Min(world.Height - 10, bottom + 10);

            for (int cx = left; cx < right; cx++)
                for (int cy = top; cy < bottom; cy++)
                    OuterTempled(world, cx, cy);
            for (int cx = right - 1; cx >= left; cx--)
                for (int cy = top; cy < bottom; cy++)
                    OuterTempled(world, cx, cy);

            // Lihzahrd Altar in final room
            var boss = rooms[count - 1];
            int ax = Math.Clamp(boss.X + boss.Width / 2, 20, world.Width - 20);
            int ay = Math.Clamp(boss.Y + boss.Height / 2, 20, world.Height - 20);
            while (ay < world.Height - 15 && !world.IsActive(ax, ay + 2)) ay++;
            for (int ox = ax; ox <= ax + 2; ox++)
                if (world.InWorld(ox, ay + 2, 5)) world.SetTile(ox, ay + 2, TileID.LihzahrdBrick);
            for (int ox = ax - 1; ox <= ax + 2; ox++)
                for (int oy = ay; oy < ay + 2; oy++)
                    if (world.InWorld(ox, oy, 5)) world.ClearTile(ox, oy);
            PlaceMultiTile(world, ax, ay, TileID.LihzahrdAltar, 3, 2, 0, 0);
            PlaceTemplePowerCellChest(context, ax, ay);
            context.LAltarX = ax;
            context.LAltarY = ay;

            context.TLeft = left;
            context.TRight = right;
            context.TTop = top;
            context.TBottom = bottom;
            context.TRooms = count;
            context.TempleEntrance = PrepareTempleEntrance(context, accessPoints);
            context.TempleEntrance.Build(world);
        }

        private static void PlaceTemplePowerCellChest(WorldGenerationContext context, int altarX, int altarY)
        {
            var world = context.World;
            for (int distance = 5; distance <= 15; distance++)
            for (int side = -1; side <= 1; side += 2)
            {
                int x = altarX + distance * side;
                int y = altarY;
                while (y < altarY + 6 && !SolidTile(world, x, y + 2)) y++;
                if (!world.InWorld(x, y, 5) || !CanStandOnSolid(world, x, y + 2, 2) ||
                    world.IsActive(x, y) || world.IsActive(x + 1, y) ||
                    world.IsActive(x, y + 1) || world.IsActive(x + 1, y + 1) ||
                    world.GetWallType(x, y) != WallID.LihzahrdBrickUnsafe ||
                    world.GetWallType(x + 1, y) != WallID.LihzahrdBrickUnsafe)
                    continue;

                PlaceMultiTile(world, x, y, TileID.Containers, 2, 2, 16 * 36, 0);
                world.GetOrCreateChest(x, y).AddItem(ItemID.LihzahrdPowerCell, 1, 0, null);
                return;
            }
        }

        private static void TemplePather(WorldGenerationContext context, ref int num, ref int num2, int destX, int destY)
        {
            var world = context.World;
            var rng = context.Random;
            int steps = rng.Next(5, 20);
            int rad = rng.Next(2, 5);
            while (steps > 0 && (num != destX || num2 != destY))
            {
                if (num > destX) num--; else if (num < destX) num++;
                if (num2 > destY) num2--; else if (num2 < destY) num2++;
                for (int i = num - rad; i < num + rad; i++)
                    for (int j = num2 - rad; j < num2 + rad; j++)
                        if (world.InWorld(i, j, 5))
                        {
                            world.ClearTile(i, j);
                            world.SetWall(i, j, WallID.LihzahrdBrickUnsafe);
                        }
                steps--;
            }
        }

        private static void OuterTempled(WorldMap world, int x, int y)
        {
            if ((world.IsActive(x, y) && world.GetTileType(x, y) == TileID.LihzahrdBrick) || world.GetWallType(x, y) == WallID.LihzahrdBrickUnsafe)
                return;
            for (int i = x - 6; i <= x + 6; i++)
                for (int j = y - 6; j <= y + 6; j++)
                    if (world.InWorld(i, j, 2) && !world.IsActive(i, j) && world.GetWallType(i, j) == WallID.LihzahrdBrickUnsafe)
                    {
                        world.Liquid[world.Index(x, y)] = 0;
                        world.SetTile(x, y, TileID.LihzahrdBrick);
                        return;
                    }
        }

        // 1:1 Pass 051: Beehives (0x19498d0)
        private static void PassBeehives(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            double scale = world.Width / 4200.0;
            double count = rng.Next((int)(scale * 5.0), Math.Max((int)(scale * 5.0) + 1, (int)(scale * 8.0))) + 1;
            if (context.DrunkWorldGen) count *= 0.667;

            int minTop = (int)(context.WorldSurface + context.RockLayer) / 2;
            int maxBot = Math.Max(minTop + 50, world.Height - 300);

            int attempts = 10000;
            while (--attempts >= 0 && count > 0.0)
            {
                int ox = rng.Next(20, Math.Max(21, world.Width - 20));
                int oy = rng.Next(minTop, maxBot);
                if (!PlaceHiveBiome(context, ox, oy))
                    continue;

                int patches = rng.Next(5);
                count -= 1.0;
                if (patches < 1) continue;

                int placed = 0, innerAttempts = 10000;
                while (innerAttempts > 0)
                {
                    double dist = rng.NextDouble() * 60.0 + 30.0;
                    double angle = rng.NextDouble() * 6.2831854820251465;
                    int px = ox + (int)(dist * Math.Cos(angle));
                    innerAttempts--;
                    if (px <= 50 || px >= world.Width - 50) continue;
                    int py = oy + (int)(dist * Math.Sin(angle));
                    if (PlaceHoneyPatchBiome(context, px, py))
                        placed++;
                    if (placed >= patches) break;
                }
            }
        }

        private static bool PlaceHiveBiome(WorldGenerationContext context, int ox, int oy)
        {
            var world = context.World;
            var rng = context.Random;
            var area = new GenerationArea(ox - 50, oy - 50, 100, 100);
            if (!context.Structures.CanPlace(area)) return false;

            int solid = 0, jungle = 0, grass = 0;
            for (int dx = -15; dx <= 15; dx++)
            {
                for (int dy = -15; dy <= 15; dy++)
                {
                    if (dx * dx + dy * dy > 225 || !world.InWorld(ox + dx, oy + dy, 5)) continue;
                    if (SolidTile(world, ox + dx, oy + dy))
                    {
                        solid++;
                        ushort t = world.GetTileType(ox + dx, oy + dy);
                        if (t == 60 || t == 59) jungle++;
                        if (t == 60) grass++;
                    }
                }
            }
            if (solid == 0 || (double)jungle / solid < 0.75 || grass < 2) return false;

            int numTunnels = rng.Next(2, 5);
            if (context.NotTheBeesWorldGen) numTunnels += rng.Next(7, 10);
            else if (context.DrunkWorldGen) numTunnels += rng.Next(2, 5);

            double vx = ox, vy = oy;
            for (int i = 0; i < numTunnels; i++)
            {
                int sub = rng.Next(2, 5);
                for (int j = 0; j < sub; j++)
                    (vx, vy) = CreateHiveTunnel(context, (int)vx, (int)vy);
            }

            if (context.NumLarva < context.LarvaX.Length)
            {
                int lx = Math.Clamp((int)vx, 5, world.Width - 5);
                int ly = Math.Clamp((int)vy, 5, world.Height - 5);
                context.LarvaX[context.NumLarva] = lx;
                context.LarvaY[context.NumLarva] = ly;
                context.NumLarva++;
                for (int i = lx - 1; i <= lx + 1; i++)
                    for (int j = ly - 2; j <= ly + 1; j++)
                        if (world.InWorld(i, j, 5))
                        {
                            if (j == ly + 1) world.SetTile(i, j, TileID.Hive);
                            else world.ClearTile(i, j);
                        }
            }

            context.Structures.AddStructure(area, 5);
            return true;
        }

        private static (double X, double Y) CreateHiveTunnel(WorldGenerationContext context, int i, int j)
        {
            var world = context.World;
            var rng = context.Random;
            double rad = rng.Next(12, 21);
            double steps = rng.Next(10, 21);
            double px = i, py = j;
            double vx = rng.Next(-10, 11) * 0.2, vy = rng.Next(-10, 11) * 0.2;

            while (steps > 0.0 && rad > 0.0)
            {
                if (py > world.Height - 250) steps = 0.0;
                steps -= 1.0;
                double curR = rad * (1.0 + rng.Next(-20, 20) * 0.01);
                int minX = Math.Max(5, (int)(px - curR));
                int maxX = Math.Min(world.Width - 5, (int)(px + curR));
                int minY = Math.Max(5, (int)(py - curR));
                int maxY = Math.Min(world.Height - 5, (int)(py + curR));

                for (int k = minX; k < maxX; k++)
                {
                    for (int l = minY; l < maxY; l++)
                    {
                        double dist = Math.Sqrt((k - px) * (k - px) + (l - py) * (l - py));
                        if (dist < rad * 0.4 * (1.0 + rng.Next(-10, 11) * 0.005))
                        {
                            int idx = world.Index(k, l);
                            if (rng.Next(3) == 0) world.Liquid[idx] = 255;
                            world.LiquidType[idx] = 2; // Honey
                            world.SetWall(k, l, 86);
                            world.ClearTile(k, l);
                        }
                        else if (dist < rad * 0.75 * (1.0 + rng.Next(-10, 11) * 0.005))
                        {
                            world.Liquid[world.Index(k, l)] = 0;
                            if (world.GetWallType(k, l) != 86 && world.GetWallType(k, l) != 244)
                                world.SetTile(k, l, TileID.Hive);
                        }
                        if (dist < rad * 0.6 * (1.0 + rng.Next(-10, 11) * 0.005))
                            world.SetWall(k, l, 86);
                    }
                }
                px += vx; py += vy;
                vx += rng.Next(-10, 11) * 0.05;
                vy += rng.Next(-10, 11) * 0.05;
            }
            return (px, py);
        }

        private static bool PlaceHoneyPatchBiome(WorldGenerationContext context, int ox, int oy)
        {
            var world = context.World;
            if (!world.InWorld(ox, oy, 15) || (world.IsActive(ox, oy) && SolidTile(world, ox, oy))) return false;
            int y = oy;
            int scan = 0;
            while (scan < 80 && y < world.Height - 15 && !SolidTile(world, ox, y)) { y++; scan++; }
            if (scan >= 80) return false;
            y += 2;
            var area = new GenerationArea(ox - 8, y - 8, 16, 16);
            if (!context.Structures.CanPlace(area)) return false;

            for (int dx = -4; dx <= 4; dx++)
                for (int dy = -3; dy <= 3; dy++)
                    if (world.InWorld(ox + dx, y + dy, 5) && dx * dx / 16.0 + dy * dy / 9.0 <= 1.0)
                    {
                        world.ClearTile(ox + dx, y + dy);
                        int idx = world.Index(ox + dx, y + dy);
                        world.Liquid[idx] = 255;
                        world.LiquidType[idx] = 2;
                    }
            context.Structures.AddStructure(area);
            return true;
        }

        // 1:1 Pass 052: JungleShrines (0x194a050)
        private static void PassJungleShrines(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            _ = rng.Next(40, Math.Max(41, world.Width - 40));
            int minY = (int)(context.RockLayer + context.WorldSurface) / 2;
            int maxY = Math.Max(minY + 50, world.Height - 400);
            _ = rng.Next(minY, maxY);

            double count = world.Width / 4200.0 * rng.Next(7, 12);
            for (int i = 0; i < count; i++)
            {
                int attempts = 0;
                while (attempts <= world.Width * 10)
                {
                    int x = rng.Next(40, Math.Max(41, world.Width / 2 - 40));
                    if (context.DungeonLocation <= world.Width / 2) x += world.Width / 2;
                    int y = rng.Next(minY, maxY);
                    int hw = rng.Next(2, 4), hh = rng.Next(2, 4);
                    var rect = new GenerationArea(x - hw - 1, y - hh - 1, hw * 2 + 3, hh * 2 + 3);

                    if (world.InWorld(x, y, 35) && world.IsActive(x, y) && world.GetTileType(x, y) == TileID.JungleGrass &&
                        context.Structures.CanPlace(rect, 1))
                    {
                        bool blocked = false;
                        for (int k = x - 30; k < x + 30 && !blocked; k += 3)
                            for (int l = y - 30; l < y + 30; l += 3)
                            {
                                ushort t = world.GetTileType(k, l);
                                ushort w = world.GetWallType(k, l);
                                if ((world.IsActive(k, l) && (t == 225 || t == 229 || t == 226 || t == 119 || t == 120)) || w == 86 || w == 87)
                                    blocked = true;
                            }

                        if (!blocked)
                        {
                            ushort hutTile = (ushort)context.JungleHut;
                            ushort wallType = context.JungleHut switch
                            {
                                119 => 23,
                                120 => 24,
                                158 => 42,
                                175 => 45,
                                45 => 10,
                                _ => 23
                            };

                            for (int m = x - hw - 1; m <= x + hw + 1; m++)
                                for (int n = y - hh - 1; n <= y + hh + 1; n++)
                                {
                                    world.Liquid[world.Index(m, n)] = 0;
                                    world.SetTile(m, n, hutTile);
                                }
                            for (int m = x - hw; m <= x + hw; m++)
                                for (int n = y - hh; n <= y + hh; n++)
                                {
                                    world.ClearTile(m, n);
                                    world.SetWall(m, n, wallType);
                                }
                            if (context.NumJChests < context.JChestX.Length)
                            {
                                context.JChestX[context.NumJChests] = x;
                                context.JChestY[context.NumJChests] = y;
                                context.NumJChests++;
                            }
                            context.Structures.AddStructure(rect);
                            break;
                        }
                    }
                    attempts++;
                }
            }
        }
    }
}
