using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    internal struct FastRandom
    {
        public ulong Seed;

        public FastRandom(int seed)
        {
            Seed = unchecked((ulong)(long)seed);
        }

        private FastRandom(ulong seed)
        {
            Seed = seed;
        }

        public FastRandom WithModifier(int modifier)
        {
            ulong m = (unchecked((ulong)(long)modifier) * 0x5DEECE66DUL + 11UL) & 0xFFFFFFFFFFFFUL;
            return new FastRandom(Seed ^ m);
        }

        public FastRandom WithModifier(int x, int y)
        {
            long mod = ((long)y << 6) + x + (long)((ulong)(long)y >> 2);
            ulong m = (unchecked((ulong)mod) * 0x5DEECE66DUL + 0xA0DBE5B8D98709D0UL) & 0xFFFFFFFFFFFFUL;
            return new FastRandom(Seed ^ m);
        }

        public int Next(int max)
        {
            if (max <= 0) return 0;
            if ((max & (max - 1)) == 0)
            {
                ulong next = Seed * 0x5DEECE66DUL + 11UL;
                Seed = next & 0xFFFFFFFFFFFFUL;
                return (int)((((next >> 17) & 0x7FFFFFFFUL) * (ulong)max) >> 31);
            }

            while (true)
            {
                ulong next = Seed * 0x5DEECE66DUL + 11UL;
                uint bits = (uint)((next >> 17) & 0x7FFFFFFFUL);
                int val = (int)(bits % (uint)max);
                Seed = next & 0xFFFFFFFFFFFFUL;
                if ((int)bits - val + (max - 1) >= 0)
                    return val;
            }
        }

        public double NextDouble()
        {
            return Next(int.MaxValue) / (double)int.MaxValue;
        }
    }

    public static partial class WorldGenerator
    {
        // 1:1 WorldGen.BiomeTileCheck (0x174d638)
        private static bool BiomeTileCheck(WorldMap world, int x, int y)
        {
            for (int ty = y - 50; ty <= y + 50; ty++)
            {
                for (int tx = x - 50; tx <= x + 50; tx++)
                {
                    if (!world.InBounds(tx, ty))
                        continue;

                    if (world.IsActive(tx, ty))
                    {
                        ushort t = world.GetTileType(tx, ty);
                        if (t == TileID.SnowBlock || t == TileID.IceBlock || t == TileID.CorruptIce ||
                            t == 70 || t == 72 || t == TileID.Marble || t == TileID.Granite ||
                            t == TileID.Sandstone || t == TileID.HardenedSand)
                        {
                            return true;
                        }
                    }

                    ushort w = world.GetWallType(tx, ty);
                    if (w == 187 || w == 216)
                        return true;
                }
            }
            return false;
        }

        // 1:1 Marble (0x1927868) — Stage 024
        private static void PassMarble(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var countRange = new WorldGenRange(4, 8, WorldGenScalingMode.WorldArea);
            int count = countRange.GetRandom(context.Random, world.Width, world.Height);
            if (context.DualDungeonsSecretSeed)
                count /= 2;

            if (count < 1)
                return;

            int stepX = (world.Width - 160) / count;
            int retries = 0;
            for (int i = 0; i < count; )
            {
                int px, py;
                bool validPos = true;

                if (context.DualDungeonsSecretSeed)
                {
                    int minX, maxX;
                    if (i == 0) { minX = 120; maxX = 220; }
                    else if (i == 1) { minX = world.Width - 220; maxX = world.Width - 120; }
                    else { minX = 120; maxX = world.Width - 120; }

                    int minY = context.RemixWorldGen ? (int)context.WorldSurface + 100 : (int)context.RockLayer + 20;
                    int h = context.RemixWorldGen ? (int)context.RockLayer - (int)context.WorldSurface - 100 : world.Height - (int)context.RockLayer - 200;
                    px = context.Random.Next(minX, Math.Max(minX + 1, maxX));
                    py = context.Random.Next(minY, Math.Max(minY + 1, minY + h));
                    validPos = !context.Structures.IntersectsAnyPotentialDungeonBounds(new GenerationArea(px - 40, py - 40, 80, 80));
                }
                else
                {
                    int minX = (int)(i / (double)count * (world.Width - 200)) + 100;
                    int minY = context.RemixWorldGen ? (int)context.WorldSurface + 100 : (int)context.RockLayer + 20;
                    int h = context.RemixWorldGen ? (int)context.RockLayer - (int)context.WorldSurface - 100 : world.Height - (int)context.RockLayer - 240;
                    px = context.Random.Next(minX, Math.Max(minX + 1, minX + stepX));
                    py = context.Random.Next(minY, Math.Max(minY + 1, minY + h));
                    while (px > world.Width * 0.45 && px < world.Width * 0.55)
                        px = context.Random.Next(WorldGenerationContext.BeachBordersWidth, world.Width - WorldGenerationContext.BeachBordersWidth);
                }

                if (validPos && MarbleBiomePlace(context, px, py))
                {
                    i++;
                    retries = 0;
                }
                else
                {
                    retries++;
                    if (retries > world.Width * 10)
                    {
                        i++;
                        retries = 0;
                    }
                }
            }
        }

        private struct MarbleSlab
        {
            public bool IsSolid;
            public bool HasWall;
        }

        // 1:1 MarbleBiome.IsGroupSolid (0xb4c4e0)
        private static bool IsGroupSolid(WorldMap world, int x, int y, int size)
        {
            int count = 0;
            for (int dx = 0; dx < size; dx++)
            {
                for (int dy = 0; dy < size; dy++)
                {
                    if (SolidTile(world, x + dx, y + dy))
                        count++;
                }
            }
            return count > (size / 4) * 3;
        }

        // 1:1 MarbleBiome.Place (0xb4c5c0)
        private static bool MarbleBiomePlace(WorldGenerationContext context, int originX, int originY)
        {
            var world = context.World;
            if (BiomeTileCheck(world, originX, originY))
                return false;

            var slabs = new MarbleSlab[56, 26];
            int totalW = context.Random.Next(80, 150);
            int totalH = context.Random.Next(40, 60);
            int colCount = totalW / 3;
            int rowCount = totalH / 3;
            int startX = originX - (colCount * 3) / 2;
            int halfH = (rowCount * 3) / 2;
            int randOffset = context.Random.Next(20, 30);

            int curColCount = colCount;
            int yBase = originY - halfH - 3;
            int colCenter = totalW / 6;
            int rowDiv3 = totalH / 3;
            int curRowStart = (colCount * 3 - randOffset) / 6;

            for (int i = -1; i <= curColCount; i++)
            {
                double t = (i - colCenter) / (double)colCount + 0.5;
                double dist = Math.Abs(t - 0.5);
                int arch = (int)((0.5 - dist) * 5.0) - 2;

                if (totalH > -6)
                {
                    int minR = -(rowDiv3) - 1;
                    for (int j = 0; j < rowCount + 2; j++)
                    {
                        int rowIdx = i + 1;
                        int x = startX + i * 3;
                        int y = yBase + j * 3;
                        bool groupSolid = IsGroupSolid(world, x, y, 3);
                        int rVal = minR + j;
                        int heightCheck = (rVal < 0 ? rowDiv3 + 1 : rVal) - rowCount + arch;

                        bool isSolid;
                        bool hasWall;
                        if (heightCheck > 3)
                        {
                            isSolid = groupSolid;
                            hasWall = false;
                        }
                        else if (heightCheck >= 1)
                        {
                            isSolid = (rVal > 0) || groupSolid;
                            hasWall = (rVal < 0) || (heightCheck < 3);
                        }
                        else if (heightCheck == 0)
                        {
                            isSolid = context.Random.Next(2) == 0 && (rVal > 0 || groupSolid);
                            hasWall = true;
                        }
                        else
                        {
                            isSolid = false;
                            hasWall = true;
                        }

                        bool insideEllipse = dist <= context.Random.NextDouble() * 0.1 + 0.35;
                        bool active = isSolid && (groupSolid || insideEllipse);
                        slabs[Math.Clamp(rowIdx, 0, 55), Math.Clamp(j, 0, 25)] = new MarbleSlab
                        {
                            IsSolid = active,
                            HasWall = hasWall && (groupSolid || insideEllipse)
                        };
                    }
                }
            }

            if (totalW >= -1)
            {
                int cx = totalW / 6;
                int cy = totalH / 6;
                int r2 = (cy + 1) * (cy + 1);
                double ratio = cy / (double)Math.Max(1, cx);
                double v0 = context.Random.NextDouble() * 2.0 - 1.0;
                double v1 = context.Random.NextDouble() * 2.0 - 1.0;
                double v2 = context.Random.NextDouble() * 2.0 - 1.0;
                double acc = 0.0;

                for (int i = 0; i <= cx * 2; i++)
                {
                    double dy = ratio * (i - cx);
                    int span = (int)Math.Sqrt(Math.Max(0.0, r2 - dy * dy));
                    double lt = i < cx ? (v0 + (v1 - v0) * (i / (double)Math.Max(1, cx))) : (v1 + (v2 - v1) * (i / (double)Math.Max(1, cx) - 1.0));
                    acc += lt;
                    int centerY = originY - halfH + (int)acc;

                    for (int j = cy - span; j <= cy + span; j++)
                    {
                        int x = startX + i * 3;
                        int y = centerY + (j - cy) * 3;
                        int si = Math.Clamp(i + 1, 0, 55);
                        int sj = Math.Clamp(j, 0, 25);
                        PlaceMarbleSlab(context, world, slabs[si, sj], x, y, 3);
                    }
                }
            }

            context.Structures.AddStructure(new GenerationArea(startX, originY - halfH, colCount * 3, totalH), 8);
            return true;
        }

        // 1:1 MarbleBiome.PlaceSlab (0xb4be40)
        private static void PlaceMarbleSlab(WorldGenerationContext context, WorldMap world, MarbleSlab slab, int x, int y, int size)
        {
            ushort tileType = context.DrunkWorldGen ? TileID.Granite : TileID.Marble;
            ushort wallType = context.DrunkWorldGen ? WallID.GraniteUnsafe : WallID.MarbleUnsafe;

            for (int dx = 0; dx < size; dx++)
            {
                int wx = x + dx;
                int yStart = 0;
                int yEnd = size;
                if (dx == 0 || dx == size - 1)
                {
                    if (context.Random.Next(2) == 0) yStart--;
                    if (context.Random.Next(2) == 0) yEnd++;
                }

                for (int dy = yStart; dy < yEnd; dy++)
                {
                    int wy = y + dy;
                    if (!world.InBounds(wx, wy))
                        continue;

                    if (slab.IsSolid)
                    {
                        ushort existing = world.GetTileType(wx, wy);
                        ushort setType = IsTileOre(existing) ? existing : tileType;
                        world.SetTile(wx, wy, setType, active: true);
                    }
                    else
                    {
                        world.ClearTile(wx, wy);
                    }

                    if (slab.HasWall)
                        world.SetWall(wx, wy, wallType);
                }
            }
        }

        // 1:1 Granite (0x1928118) — Stage 025
        private static void PassGranite(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var countRange = new WorldGenRange(4, 8, WorldGenScalingMode.WorldWidth);
            int count = countRange.GetRandom(context.Random, world.Width, world.Height);
            if (context.DualDungeonsSecretSeed)
                count /= 2;

            if (count < 1)
                return;

            var points = new List<(int X, int Y)>(count);
            int stepX = (world.Width - 200) / count;
            int retries = 0;

            for (int i = 0; i < count; )
            {
                int px, py;
                bool validPos = true;

                if (context.DualDungeonsSecretSeed)
                {
                    int minX, maxX;
                    if (i == 0) { minX = 120; maxX = 220; }
                    else if (i == 1) { minX = world.Width - 220; maxX = world.Width - 120; }
                    else { minX = 120; maxX = world.Width - 120; }

                    int minY = context.RemixWorldGen ? (int)context.WorldSurface + 100 : (int)context.RockLayer + 20;
                    int h = context.RemixWorldGen ? (int)context.RockLayer - (int)context.WorldSurface - 100 : world.Height - (int)context.RockLayer - 200;
                    px = context.Random.Next(minX, Math.Max(minX + 1, maxX));
                    py = context.Random.Next(minY, Math.Max(minY + 1, minY + h));
                    validPos = !context.Structures.IntersectsAnyPotentialDungeonBounds(new GenerationArea(px - 40, py - 40, 80, 80));
                }
                else
                {
                    int minX = (int)(i / (float)count * (world.Width - 200)) + 100;
                    int minY = context.RemixWorldGen ? (int)context.WorldSurface + 100 : (int)context.RockLayer + 20;
                    int h = context.RemixWorldGen ? (int)context.RockLayer - (int)context.WorldSurface - 100 : world.Height - (int)context.RockLayer - 240;
                    px = context.Random.Next(minX, Math.Max(minX + 1, minX + stepX));
                    py = context.Random.Next(minY, Math.Max(minY + 1, minY + h));
                    while (px > world.Width * 0.45 && px < world.Width * 0.55)
                        px = context.Random.Next(WorldGenerationContext.BeachBordersWidth, world.Width - WorldGenerationContext.BeachBordersWidth);
                }

                if (validPos && GraniteBiomeCanPlace(world, px, py))
                {
                    points.Add((px, py));
                    i++;
                    retries = 0;
                }
                else
                {
                    retries++;
                    if (retries > world.Width * 10)
                    {
                        i++;
                        retries = 0;
                    }
                }
            }

            foreach (var pt in points)
                GraniteBiomePlace(context, pt.X, pt.Y);
        }

        // 1:1 GraniteBiome.CanPlace (0xb40f48)
        private static bool GraniteBiomeCanPlace(WorldMap world, int x, int y)
        {
            if (BiomeTileCheck(world, x, y))
                return false;
            return !world.IsActive(x, y);
        }

        private struct MagmaCell
        {
            public double Pressure;
            public double Resistance;
            public bool IsActive;
        }

        private static readonly (double X, double Y)[] GraniteNormalVectors = BuildGraniteNormalVectors();

        private static (double X, double Y)[] BuildGraniteNormalVectors()
        {
            var list = new List<(double, double)>(8);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    list.Add((dx / len, dy / len));
                }
            }
            return list.ToArray();
        }

        // 1:1 GraniteBiome.Place (0xb410b8)
        private static void GraniteBiomePlace(WorldGenerationContext context, int originX, int originY)
        {
            var world = context.World;
            const int W = 200;
            const int H = 200;
            int ox = originX - W / 2;
            int oy = originY - H / 2;

            var source = new MagmaCell[W, H];
            var target = new MagmaCell[W, H];
            for (int x = 0; x < W; x++)
            {
                for (int y = 0; y < H; y++)
                {
                    double res = SolidTile(world, ox + x, oy + y) ? 4.0 : 1.0;
                    source[x, y] = new MagmaCell { Pressure = 0.0, Resistance = res, IsActive = false };
                    target[x, y] = source[x, y];
                }
            }

            // SimulatePressure (0xb41518)
            int minX = W / 2, maxX = W / 2, minY = H / 2, maxY = H / 2;
            for (int iter = 0; iter < 300; iter++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    for (int y = minY; y <= maxY; y++)
                    {
                        var cell = source[x, y];
                        if (!cell.IsActive)
                            continue;

                        double sumP = 0.0;
                        double vx = 0.0, vy = 0.0;
                        int vecIdx = 0;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            for (int dy = -1; dy <= 1; dy++)
                            {
                                if (dx == 0 && dy == 0) continue;
                                int nx = x + dx;
                                int ny = y + dy;
                                var nCell = source[nx, ny];
                                if (cell.Pressure > 0.01 && !nCell.IsActive)
                                {
                                    if (dx == -1) minX = Math.Max(1, Math.Min(minX, nx));
                                    else if (dx == 1) maxX = Math.Min(W - 2, Math.Max(maxX, nx));
                                    if (dy == -1) minY = Math.Max(1, Math.Min(minY, ny));
                                    else if (dy == 1) maxY = Math.Min(H - 2, Math.Max(maxY, ny));
                                    nCell.IsActive = true;
                                    target[nx, ny] = nCell;
                                }
                                sumP += nCell.Pressure;
                                var nv = GraniteNormalVectors[vecIdx++];
                                vx += nCell.Pressure * nv.X;
                                vy += nCell.Pressure * nv.Y;
                            }
                        }

                        double avgP = sumP * 0.125;
                        if (avgP > cell.Resistance)
                        {
                            double len = Math.Sqrt(vx * vx + vy * vy) * 0.125;
                            double d = Math.Max(0.0, avgP - len - cell.Pressure) + len + cell.Pressure * 0.875;
                            double pNew = Math.Max(0.0, d - cell.Resistance);
                            double rNew = Math.Max(0.0, cell.Resistance + pNew * -0.02);
                            target[x, y] = new MagmaCell { Pressure = pNew, Resistance = rNew, IsActive = true };
                        }
                    }
                }

                if (iter <= 1)
                    target[W / 2, H / 2] = new MagmaCell { Pressure = 25.0, Resistance = 0.0, IsActive = true };

                var tmp = source;
                source = target;
                target = tmp;
            }

            // ShouldUseLava (0xb42c44)
            bool useLava = true;
            if (oy + H / 2 <= context.LavaLine - 30)
            {
                useLava = false;
            }
            else
            {
                for (int dx = -50; dx < 50 && useLava; dx++)
                {
                    for (int dy = -50; dy < 50; dy++)
                    {
                        int wx = ox + W / 2 + dx;
                        int wy = oy + H / 2 + dy;
                        if (world.InBounds(wx, wy) && world.IsActive(wx, wy))
                        {
                            ushort t = world.GetTileType(wx, wy);
                            if (t == TileID.SnowBlock || t == 200 ||
                                t == TileID.IceBlock || t == TileID.CorruptIce || t == TileID.HallowedIce)
                            {
                                useLava = false;
                                break;
                            }
                        }
                    }
                }
            }

            // PlaceGranite (0xb41b28)
            ushort tileType = context.DrunkWorldGen ? TileID.Marble : TileID.Granite;
            ushort wallType = context.DrunkWorldGen ? WallID.MarbleUnsafe : WallID.GraniteUnsafe;

            for (int x = minX; x <= maxX; x++)
            {
                int wx = ox + x;
                for (int y = minY; y <= maxY; y++)
                {
                    int wy = oy + y;
                    if (wx < 10 || wy < 10 || wx >= world.Width - 10 || wy >= world.Height - 10)
                        continue;

                    var cell = source[x, y];
                    if (!cell.IsActive)
                        continue;

                    double s = (Math.Sin(wy * 0.4) * 0.7 + 1.2) * (0.5 / Math.Sqrt(Math.Max(1e-9, cell.Pressure - cell.Resistance)) + 0.2);
                    double r = 1.0 - Math.Max(0.0, Math.Min(1.0, cell.Pressure / 15.0)); // simplified clamp check
                    double threshold = SolidTile(world, wx, wy) ? 0.35 : 0.85;
                    if (s > threshold)
                    {
                        ushort existing = world.GetTileType(wx, wy);
                        ushort setType = IsTileOre(existing) ? existing : tileType;
                        world.SetTile(wx, wy, setType, active: true);
                        world.SetWall(wx, wy, wallType);
                    }
                    else if (cell.Resistance < 0.01)
                    {
                        world.ClearTile(wx, wy);
                        world.SetWall(wx, wy, wallType);
                    }

                    int idx = wx * world.Height + wy;
                    if (useLava && world.Liquid[idx] > 0)
                        world.LiquidType[idx] = 1;
                }
            }

            // CleanupTiles (0xb420d4)
            var toClear = new List<(int X, int Y)>();
            for (int x = minX; x <= maxX; x++)
            {
                int wx = ox + x;
                for (int y = minY; y <= maxY; y++)
                {
                    int wy = oy + y;
                    if (!source[x, y].IsActive || wx < 10 || wy < 10 || wx >= world.Width - 10 || wy >= world.Height - 10)
                        continue;
                    if (!SolidTile(world, wx, wy))
                        continue;

                    int solidNeighbors = 0;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            if (SolidTile(world, wx + dx, wy + dy))
                                solidNeighbors++;

                    if (solidNeighbors <= 2)
                        toClear.Add((wx, wy));
                }
            }

            foreach (var pt in toClear)
            {
                world.ClearTile(pt.X, pt.Y);
                world.SetWall(pt.X, pt.Y, wallType);
            }

            context.Structures.AddStructure(new GenerationArea(ox + minX, oy + minY, maxX - minX + 1, maxY - minY + 1), 8);
        }
    }
}
