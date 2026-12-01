using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private sealed class DesertSurfaceMap
        {
            public readonly short[] Heights;
            public readonly int StartX;
            public readonly int Top;
            public readonly double Average;
            public int Width => Heights.Length;
            public int this[int x] => Heights[Math.Clamp(x - StartX, 0, Heights.Length - 1)];

            private DesertSurfaceMap(short[] heights, int startX, int top, double average)
            {
                Heights = heights;
                StartX = startX;
                Top = top;
                Average = average;
            }

            // 1:1 SurfaceMap.FromArea (0xb6e364)
            public static DesertSurfaceMap FromArea(WorldMap world, int startX, int width)
            {
                int maxScanY = world.Height / 2 + 50;
                if (maxScanY > world.Height) maxScanY = world.Height;
                var heights = new short[Math.Max(1, width)];
                int minTop = maxScanY;
                long sum = 0;

                for (int x = startX; x < startX + width; x++)
                {
                    bool found = false;
                    int foundY = 0;
                    if (world.Height >= 2 && world.InBounds(x, 0))
                    {
                        for (int y = 50; y < maxScanY; y++)
                        {
                            if (world.IsActive(x, y))
                            {
                                ushort t = world.GetTileType(x, y);
                                if (!IsTileCloud(t))
                                {
                                    if (!found)
                                        foundY = y;
                                    found = true;
                                }
                                else
                                {
                                    found = false;
                                }
                            }
                        }
                    }

                    short h = (short)(found ? foundY : maxScanY);
                    heights[x - startX] = h;
                    if (h < minTop) minTop = h;
                    sum += h;
                }

                return new DesertSurfaceMap(heights, startX, minTop, sum / (double)heights.Length);
            }
        }

        private sealed class DesertDescription
        {
            public GenerationArea CombinedArea;
            public GenerationArea Desert;
            public GenerationArea Hive;
            public double BlockScaleX = 10.0;
            public double BlockScaleY = 10.0;
            public int BlockColumnCount;
            public int BlockRowCount;
            public bool IsValid;
            public DesertSurfaceMap Surface;

            public void UpdateSurfaceMap(WorldMap world)
            {
                Surface = DesertSurfaceMap.FromArea(world, CombinedArea.X - 5, CombinedArea.Width + 10);
            }
        }

        // 1:1 DesertDescription.RowHasInvalidTiles (0xb6e9a0)
        private static bool DesertRowHasInvalidTiles(WorldGenerationContext context, int startX, int y, int width)
        {
            if (context.SkipDesertTileCheck)
                return false;

            var world = context.World;
            for (int x = startX; x < startX + width; x++)
            {
                ushort type = world.GetTileType(x, y);
                if ((!context.NotTheBeesWorldGen || context.RemixWorldGen) && (type == TileID.Mud || type == TileID.JungleGrass))
                    return true;
                if (type == TileID.SnowBlock || type == TileID.IceBlock)
                    return true;
            }
            return false;
        }

        // 1:1 DesertDescription.CreateFromPlacement (0xb6e59c)
        private static DesertDescription CreateDesertDescription(WorldGenerationContext context, int originX, int originY)
        {
            var world = context.World;
            double worldScale = world.Width / 4200.0;
            const double defaultScaleX = 10.0;
            const double defaultScaleY = 10.0;

            // Vanilla Underground Desert proportions: ~380-440 x 285-360 on Small4200, scaling with world size
            int width = (int)(worldScale * (380.0 + context.Random.NextDouble() * 60.0));
            int rawHeight = context.RemixWorldGen
                ? (int)(worldScale * 340.0)
                : (int)(worldScale * ((context.Random.NextDouble() * 0.4 + 1.5) * 190.0));

            int x = originX - width / 2;
            var surface = DesertSurfaceMap.FromArea(world, x - 5, width + 10);

            if (DesertRowHasInvalidTiles(context, x, surface.Top, width))
                return new DesertDescription { IsValid = false };

            int y = (int)(surface.Average + surface.Top) / 2;
            int hiveOffset = context.Random.Next(36, 52);
            int anniversaryOffset = context.TenthAnniversaryWorldGen ? (int)(worldScale * 20.0) : 0;
            int maxHeight = Math.Max(180, context.UnderworldY - y - hiveOffset - 130);
            int height = Math.Min(rawHeight, maxHeight);
            int blockColumnCount = Math.Max(16, (int)Math.Round(width / defaultScaleX));
            int blockRowCount = Math.Max(14, (int)Math.Round(height / defaultScaleY));
            int desertSurfaceDepth = Math.Min(height / 3 + hiveOffset + anniversaryOffset, hiveOffset + 85);

            return new DesertDescription
            {
                CombinedArea = new GenerationArea(x, y, width, height + hiveOffset),
                Hive = new GenerationArea(x, y + hiveOffset + anniversaryOffset, width, height - anniversaryOffset),
                Desert = new GenerationArea(x, y, width, desertSurfaceDepth),
                BlockScaleX = defaultScaleX,
                BlockScaleY = defaultScaleY,
                BlockColumnCount = blockColumnCount,
                BlockRowCount = blockRowCount,
                IsValid = true,
                Surface = surface
            };
        }

        // 1:1 DesertBiome (0x1924a40) & DesertBiome.Place (0xb39cb0) — Stage 022
        private static void PassDesertBiome(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            int dungeonSide = context.CurrentDungeonGenVars.DungeonSide;
            int halfW = world.Width / 2;
            int x = halfW - (context.Random.Next(halfW) / 8 + world.Width / 8) * dungeonSide;
            int attempts = 0;
            int round = 0;
            DesertDescription desc = null;

            while (true)
            {
                desc = CreateDesertDescription(context, x, (int)context.WorldSurfaceHigh + 25);
                bool overlapsSpawn = desc != null && desc.CombinedArea.X < halfW + 140 && (desc.CombinedArea.X + desc.CombinedArea.Width) > halfW - 140;
                if (desc != null && desc.IsValid && (!overlapsSpawn || round >= 2))
                    break;

                x = halfW - (context.Random.Next(halfW) / 2 + world.Width / 8 + context.Random.Next(Math.Max(1, (attempts + 1) / 12))) * dungeonSide;
                attempts++;
                if (attempts >= world.Width / 4)
                {
                    attempts = 0;
                    dungeonSide = -dungeonSide;
                    round++;
                    if (round >= 2)
                        context.SkipDesertTileCheck = true;
                    if (round >= 4)
                        break;
                }
            }

            if (desc == null || !desc.IsValid)
            {
                if (context.RemixWorldGen)
                {
                    for (int tx = 50; tx < world.Width - 50; tx++)
                    {
                        int ty = (int)context.RockLayer + context.Random.Next(-1, 2);
                        if (ty < world.Height - 50 && world.IsActive(tx, ty))
                        {
                            ushort t = world.GetTileType(tx, ty);
                            if (t == TileID.Sandstone || t == TileID.HardenedSand || t == TileID.Sand)
                            {
                                int d = ty;
                                int maxD = d + context.Random.Next(4, 7);
                                while (d < maxD && d < world.Height - 1 && world.IsActive(tx, d) && !SolidTile(world, tx, d - 1))
                                {
                                    ushort dt = world.GetTileType(tx, d);
                                    if (dt == TileID.Sandstone || dt == TileID.HardenedSand || dt == TileID.Sand)
                                        world.TileType[tx * world.Height + d] = TileID.Sand;
                                    d++;
                                }
                            }
                        }
                    }
                }
                return;
            }

            context.UndergroundDesertLocation = new GenerationArea(
                desc.CombinedArea.X - 10, desc.CombinedArea.Y - 10,
                desc.CombinedArea.Width + 20, desc.CombinedArea.Height + 20);
            context.UndergroundDesertHiveLocation = desc.Hive;

            SandMoundPlace(context, desc);
            desc.UpdateSurfaceMap(world);

            if (!context.TenthAnniversaryWorldGen && !context.ExtraLiquidSecretSeed && context.Random.NextDouble() <= 1.0)
            {
                switch (context.Random.Next(4))
                {
                    case 0: ChambersEntrancePlace(context, desc); break;
                    case 1: AnthillEntrancePlace(context, desc); break;
                    case 2: LarvaHoleEntrancePlace(context, desc); break;
                    case 3: PitEntrancePlace(context, desc); break;
                }
            }

            DesertHivePlace(context, desc);
            DesertBiomeCleanupArea(context, desc.Hive);

            context.Structures.AddStructure(new GenerationArea(
                desc.CombinedArea.X, 50,
                desc.CombinedArea.Width, Math.Max(1, desc.CombinedArea.Bottom - 20 - 50)), 10);
        }

        private static double UnclampedSmoothStep(double min, double max, double x)
        {
            double t = Math.Clamp((x - min) / (max - min), 0.0, 1.0);
            return t * t * (3.0 - 2.0 * t);
        }

        private static double SmootherStep(double t)
        {
            t = Math.Clamp(t, 0.0, 1.0);
            return t * t * t * (t * (t * 6.0 - 15.0) + 10.0);
        }

        // 1:1 SandMound.Place (0xb7382c)
        private static void SandMoundPlace(WorldGenerationContext context, DesertDescription desc)
        {
            var world = context.World;
            var desert = desc.Desert;
            int h1 = Math.Min(24, Math.Max(12, desert.Height / 4));
            int maxBowlDepth = Math.Max(34, desc.Hive.Y - desert.Y + 32);
            var surface = desc.Surface;

            int topOffset = 0;
            int bottomOffset = 0;

            for (int i = -5; i < desert.Width + 5; i++)
            {
                double t = Math.Clamp(Math.Abs((i + 5) / (double)(desert.Width + 10)) * 2.0 - 1.0, -1.0, 1.0);
                if (i % 3 == 0)
                    topOffset = Math.Clamp(topOffset + context.Random.Next(-1, 2), -6, 6);
                bottomOffset = Math.Clamp(bottomOffset + context.Random.Next(-1, 2), -8, 8);

                double curve = Math.Sqrt(Math.Max(0.0, 1.0 - t * t * t * t));
                int colX = desert.X + i;
                int surfY = surface[colX];
                int topY = surfY - (int)(curve * h1 * 0.55) + topOffset;
                int colBottom = surfY + (int)(curve * maxBowlDepth) + bottomOffset;
                if (colBottom <= topY) continue;

                if (Math.Abs(t) < 1.0)
                {
                    double smooth = UnclampedSmoothStep(0.5, 0.85, Math.Abs(t));
                    smooth = smooth * smooth * smooth;
                    int clearBottom = Math.Min(surfY + (int)(smooth * -12.0) + 4, topY);
                    for (int y = Math.Max(1, surfY - 24); y < clearBottom; y++)
                    {
                        if (world.InBounds(colX, y))
                            world.ClearTile(colX, y);
                    }
                }

                int sandDepth = Math.Max(14, (int)(22.0 * curve));
                for (int y = colBottom; y >= topY; y--)
                {
                    if (!world.InBounds(colX, y))
                        continue;
                    int idx = colX * world.Height + y;
                    if (!context.RemixWorldGen && (!context.SurfaceIsDesertSecretSeed || context.NoSurfaceSecretSeed))
                        world.Liquid[idx] = 0;

                    ushort fillType = (y - topY) < sandDepth ? TileID.Sand : TileID.HardenedSand;
                    world.SetTile(colX, y, fillType, active: true);
                    if (y > surfY + 6)
                        world.SetWall(colX, y, WallID.HardenedSand);
                    SquareWallFrame(context, colX, y, resetFrame: true);
                }
            }
        }

        // 1:1 ChambersEntrance.Place (0xb6d174) & PlaceAt (0xb6d330)
        private static void ChambersEntrancePlace(WorldGenerationContext context, DesertDescription desc)
        {
            int cx = desc.Desert.X + desc.Desert.Width / 2 + context.Random.Next(-40, 41);
            int cy = desc.Surface[cx];
            var world = context.World;

            int ox = cx;
            int oy = cy + 2;
            var moundMask = new HashSet<(int, int)>();
            for (int dx = -24; dx <= 24; dx++)
            {
                for (int dy = -12; dy <= 12; dy++)
                {
                    double norm = (dx * dx) / (24.0 * 24.0) + (dy * dy) / (12.0 * 12.0);
                    if (norm <= 1.0 && world.InBounds(ox + dx, oy + dy))
                    {
                        world.SetTile(ox + dx, oy + dy, TileID.Sand, active: true);
                        moundMask.Add((ox + dx, oy + dy));
                    }
                }
            }

            int dir = context.Random.Next(2) == 0 ? 1 : -1;
            var nodes = new List<(double X, double Y, int Dir)> { (cx + dir * -26, cy - 8, dir) };
            int count = context.Random.Next(2, 4);

            for (int i = 0; i < count; i++)
            {
                int yOff = context.Random.Next(-8, 9);
                int yBase = (int)((i + 1) / (double)count * (desc.Hive.Y - cy));
                int xOff = context.Random.Next(20, 41);
                int w = context.Random.Next(18, 29);
                int roomX = cx + xOff * dir;
                int roomY = cy + yBase + yOff;
                int rxHalf = w / 2;

                for (int dx = -rxHalf - 1; dx <= rxHalf + 1; dx++)
                {
                    for (int dy = -4; dy <= 4; dy++)
                    {
                        double norm = (dx * dx) / (double)(rxHalf * rxHalf) + (dy * dy) / 9.0;
                        int tx = roomX + dx;
                        int ty = roomY + dy;
                        if (!world.InBounds(tx, ty)) continue;
                        if (norm <= 1.0)
                        {
                            world.ClearTile(tx, ty);
                            world.SetWall(tx, ty, 187);
                        }
                        else if (norm <= 1.4 && world.GetTileType(tx, ty) == TileID.Sand)
                        {
                            world.SetTile(tx, ty, TileID.HardenedSand, active: true);
                            world.SetWall(tx, ty, 187);
                        }
                    }
                }

                nodes.Add((xOff * dir + cx - dir * (w / 2), yBase + yOff + cy, -dir));
                dir = -dir;
            }

            for (int j = 1; j < nodes.Count; j++)
            {
                var p0 = nodes[j - 1];
                var p3 = nodes[j];
                double ctrlDist = Math.Abs(p3.X - p0.X) * 1.5;
                for (double t = 0.0; t <= 1.0; t += 0.02)
                {
                    double p1x = p0.X + p0.Dir * ctrlDist * t;
                    double p1y = p0.Y;
                    double p2x = p3.X + p3.Dir * ctrlDist * (1.0 - t);
                    double p2y = p3.Y;

                    double u = 1.0 - t;
                    double bx = u * u * u * p0.X + 3 * u * u * t * p1x + 3 * u * t * t * p2x + t * t * t * p3.X;
                    double by = u * u * u * p0.Y + 3 * u * u * t * p1y + 3 * u * t * t * p2y + t * t * t * p3.Y;
                    int px = (int)bx;
                    int py = (int)by;

                    for (int dx = -1; dx <= 2; dx++)
                    {
                        for (int dy = -1; dy <= 4; dy++)
                        {
                            int tx = px + dx;
                            int ty = py + dy;
                            if (!world.InBounds(tx, ty)) continue;
                            if (dx >= 0 && dx < 2 && dy >= 0 && dy < 4)
                            {
                                if (world.IsActive(tx, ty))
                                    world.ClearTile(tx, ty);
                                world.SetWall(tx, ty, 187);
                            }
                            else if (world.GetTileType(tx, ty) == TileID.Sand)
                            {
                                world.SetTile(tx, ty, TileID.HardenedSand, active: true);
                            }
                        }
                    }
                }
            }

            for (int dx = -29; dx < 29; dx++)
                for (int dy = -12; dy < 0; dy++)
                    if (world.InBounds(ox + dx, oy + dy) && !moundMask.Contains((ox + dx, oy + dy)))
                        world.SetWall(ox + dx, oy + dy, 0);
        }

        // 1:1 AnthillEntrance.Place (0xb50ff4) & PlaceAt (0xb51244)
        private static void AnthillEntrancePlace(WorldGenerationContext context, DesertDescription desc)
        {
            int count = context.Random.Next(2, 4);
            for (int i = 0; i < count; i++)
            {
                int holeRadius = context.Random.Next(15, 18);
                int x = (int)((i + 1) / (double)(count + 1) * desc.Surface.Width) + desc.Desert.X;
                int y = desc.Surface[x];
                AnthillEntrancePlaceAt(context, x, y, holeRadius);
            }
        }

        private static void AnthillEntrancePlaceAt(WorldGenerationContext context, int posX, int posY, int holeRadius)
        {
            var world = context.World;
            int ox = posX;
            int oy = posY + 6;
            int tailH = (int)(holeRadius * 1.5);
            for (int dy = -tailH; dy <= 0; dy++)
            {
                double t = 1.0 - (-dy / (double)Math.Max(1, tailH));
                int hw = Math.Max(1, (int)(holeRadius * t));
                for (int dx = -hw; dx <= hw; dx++)
                    if (world.InBounds(ox + dx, oy + dy))
                        world.SetTile(ox + dx, oy + dy, TileID.Sand, active: true);
            }

            int x = posX;
            int endY = (posY - descSurfaceSafe(context, posX)) * 2 + context.UndergroundDesertHiveLocation.Y + 12;
            for (int y = posY - holeRadius - 3; y < endY; y++)
            {
                if (world.InBounds(x, y) && world.IsActive(x, y))
                {
                    world.ClearTile(x, y);
                    world.SetWall(x, y, 187);
                }

                if (y >= posY && y % 3 == 0)
                {
                    x += context.Random.Next(-1, 2);
                    if (y >= posY + 5)
                    {
                        for (int dx = -holeRadius; dx <= holeRadius; dx++)
                            for (int dy = -3; dy <= 3; dy++)
                                if (world.InBounds(x + dx, y + dy) && world.GetWallType(x + dx, y + dy) != 187)
                                    world.SetTile(x + dx, y + dy, TileID.Sand, active: true);

                        for (int dx = -(holeRadius - 2); dx <= holeRadius - 2; dx++)
                            for (int dy = -3; dy <= 3; dy++)
                                if (world.InBounds(x + dx, y + dy))
                                    world.SetWall(x + dx, y + dy, 187);
                    }
                }
            }

            int topY = oy + (3 - tailH);
            int rx = Math.Max(1, holeRadius / 2);
            int ry = Math.Max(1, holeRadius / 3);
            for (int dx = -rx; dx <= rx; dx++)
            {
                for (int dy = -ry; dy <= ry; dy++)
                {
                    if ((dx * dx) / (double)(rx * rx) + (dy * dy) / (double)(ry * ry) <= 1.0 && world.InBounds(ox + dx, topY + dy))
                    {
                        world.ClearTile(ox + dx, topY + dy);
                        world.SetWall(ox + dx, topY + dy, 0);
                    }
                }
            }
        }

        private static int descSurfaceSafe(WorldGenerationContext context, int x)
        {
            var world = context.World;
            for (int y = 50; y < world.Height / 2; y++)
                if (world.IsActive(x, y))
                    return y;
            return (int)context.WorldSurface;
        }

        // 1:1 LarvaHoleEntrance.Place (0xb7247c) & PlaceAt (0xb726ec)
        private static void LarvaHoleEntrancePlace(WorldGenerationContext context, DesertDescription desc)
        {
            int count = context.Random.Next(2, 4);
            for (int i = 0; i < count; i++)
            {
                int holeRadius = context.Random.Next(13, 16);
                int x = (int)((i + 1) / (double)(count + 1) * desc.Surface.Width) + desc.Desert.X;
                int y = desc.Surface[x];
                LarvaHoleEntrancePlaceAt(context, desc, x, y, holeRadius);
            }
        }

        private static void LarvaHoleEntrancePlaceAt(WorldGenerationContext context, DesertDescription desc, int posX, int posY, int holeRadius)
        {
            var world = context.World;
            for (int dx = -holeRadius; dx < holeRadius; dx++)
                for (int dy = -holeRadius * 2; dy < 0; dy++)
                    if (world.InBounds(posX + dx, posY + dy))
                    {
                        world.ClearTile(posX + dx, posY + dy);
                        world.SetWall(posX + dx, posY + dy, 0);
                    }

            int tailH = (int)(holeRadius * 1.5);
            for (int dy = 0; dy <= tailH; dy++)
            {
                double t = 1.0 - (dy / (double)Math.Max(1, tailH));
                int hw = Math.Max(1, (int)(holeRadius * t));
                for (int dx = -hw; dx <= hw; dx++)
                    if (world.InBounds(posX + dx, posY + dy))
                    {
                        world.ClearTile(posX + dx, posY + dy);
                        world.SetWall(posX + dx, posY + dy, 0);
                    }
            }

            int x = posX;
            int endY = (posY - desc.Surface[posX]) * 2 + desc.Hive.Y + 12;
            for (int y = posY + tailH; y < endY; y++)
            {
                if (world.InBounds(x, y) && world.IsActive(x, y))
                {
                    world.ClearTile(x, y);
                    world.SetWall(x, y, 187);
                }
                for (int dx = -2; dx <= 2; dx++)
                    for (int dy = -3; dy <= 3; dy++)
                        if (world.InBounds(x + dx, y + dy) && world.IsActive(x + dx, y + dy))
                        {
                            world.SetTile(x + dx, y + dy, TileID.HardenedSand, active: true);
                            world.SetWall(x + dx, y + dy, 187);
                        }

                if (y % 3 == 0)
                    x += context.Random.Next(-1, 2);
            }
        }

        // 1:1 PitEntrance.Place (0xb72f58) & PlaceAt (0xb730ac)
        private static void PitEntrancePlace(WorldGenerationContext context, DesertDescription desc)
        {
            var world = context.World;
            int holeRadius = context.Random.Next(6, 9);
            int cx = desc.CombinedArea.X + desc.CombinedArea.Width / 2;
            int cy = desc.Surface[cx];

            for (int i = -holeRadius - 3; i < holeRadius + 3; i++)
            {
                int x = i + cx;
                int startY = desc.Surface[x];
                double wallCurve = -3.0 * (i / (double)holeRadius) * (i / (double)holeRadius) + 15.0;
                int absI = Math.Abs(i);

                for (int y = startY; y <= desc.Hive.Y + 10; y++)
                {
                    double t = Math.Clamp((y - desc.Surface[x]) / (double)Math.Max(1, desc.Hive.Y - desc.Surface.Top), 0.0, 1.0);
                    double widthScale = t >= 0.6 ? ((1.0 - SmootherStep((t - 0.6) / 0.4)) * 0.5 + 0.5) : t;
                    int halfW = (int)(widthScale * holeRadius);

                    if (!world.InBounds(x, y)) continue;
                    if (absI < halfW)
                        world.ClearTile(x, y);
                    else if (t > 0.35 && absI < halfW + 3)
                        world.SetTile(x, y, TileID.HardenedSand, active: true);

                    if (absI < halfW + 3 && (y - cy) > wallCurve)
                    {
                        world.SetWall(x, y, 187);
                        SquareWallFrame(context, x, y - 1, resetFrame: true);
                        SquareWallFrame(context, x, y, resetFrame: true);
                    }
                }
            }

            for (int j = -holeRadius - 4; j < holeRadius + 4; j++)
            {
                int depth = Math.Min(10, (holeRadius + 4 - Math.Abs(j)) * (holeRadius + 4 - Math.Abs(j)));
                int x = j + cx;
                int sy = desc.Surface[x];
                for (int k = 0; k < depth; k++)
                    world.ClearTile(x, sy + k);
            }
        }

        // 1:1 DesertHive.Place (0xb6ec20) & ClusterGroup.Generate (0xb70fcc) & PlaceClustersArea (0xb6fb08) & AddTileVariance (0xb6ef38)
        private static void DesertHivePlace(WorldGenerationContext context, DesertDescription desc)
        {
            var world = context.World;
            int cw = desc.BlockColumnCount;
            int ch = desc.BlockRowCount;
            if (cw <= 2 || ch <= 2)
                return;

            bool[,] grid = new bool[cw, ch];
            int halfW = cw / 2 - 1;
            int halfH = ch / 2 - 1;

            for (int y = 0; y <= halfH * 2; y++)
            {
                double ny = halfW / (double)Math.Max(1, halfH) * (y - halfH);
                int span = Math.Min(halfW, (int)Math.Sqrt(Math.Max(0.0, (cw / 2) * (cw / 2) - ny * ny)));
                for (int x = halfW - span; x <= halfW + span; x++)
                    grid[x, y] = context.Random.Next(2) == 0;
            }

            var clusters = new List<List<(int X, int Y)>>();
            for (int x = 0; x < cw; x++)
            {
                for (int y = 0; y < ch; y++)
                {
                    if (grid[x, y] && context.Random.Next(2) == 0)
                    {
                        var cluster = new List<(int, int)>();
                        SearchForHiveCluster(grid, cw, ch, cluster, x, y, 2);
                        if (cluster.Count >= 3)
                            clusters.Add(cluster);
                    }
                }
            }

            int[,] owner = new int[cw, ch];
            for (int x = 0; x < cw; x++)
                for (int y = 0; y < ch; y++)
                    owner[x, y] = -1;

            for (int c = 0; c < clusters.Count; c++)
                foreach (var pt in clusters[c])
                    owner[pt.X, pt.Y] = c;

            for (int c = 0; c < clusters.Count; c++)
            {
                foreach (var pt in clusters[c])
                {
                    int o = owner[pt.X, pt.Y];
                    if (o == -1) continue;
                    if (pt.X - 1 >= 0) AttemptClaimHiveCell(pt.X - 1, pt.Y, owner, clusters, o);
                    if (pt.X + 1 < cw) AttemptClaimHiveCell(pt.X + 1, pt.Y, owner, clusters, o);
                    if (pt.Y - 1 >= 0) AttemptClaimHiveCell(pt.X, pt.Y - 1, owner, clusters, o);
                    if (pt.Y + 1 < ch) AttemptClaimHiveCell(pt.X, pt.Y + 1, owner, clusters, o);
                }
            }

            foreach (var c in clusters) c.Clear();
            for (int x = 0; x < cw; x++)
                for (int y = 0; y < ch; y++)
                    if (owner[x, y] != -1)
                        clusters[owner[x, y]].Add((x, y));

            var hiveClusters = new List<List<(double X, double Y)>>();
            foreach (var c in clusters)
            {
                if (c.Count <= 3) continue;
                var pts = new List<(double, double)>(c.Count);
                foreach (var pt in c)
                    pts.Add((pt.X + (context.Random.NextDouble() - 0.5) * 0.5, pt.Y + (context.Random.NextDouble() - 0.5) * 0.5));
                hiveClusters.Add(pts);
            }

            // PlaceClustersArea
            var fastRandom = new FastRandom(context.WorldId).WithModifier(57005);
            int areaX = desc.Hive.X - 20;
            int areaY = desc.Hive.Y - 20;
            int areaR = desc.Hive.Right + 20;
            int areaB = desc.Hive.Bottom + 20;
            double halfHiveW = desc.Hive.Width / 2.0;
            double halfHiveH = desc.Hive.Height / 2.0;

            for (int x = areaX; x < areaR; x++)
            {
                for (int y = areaY; y < areaB; y++)
                {
                    if (x < 1 || y < 1 || x >= world.Width - 1 || y >= world.Height - 1)
                        continue;

                    int idx = x * world.Height + y;
                    byte savedLiquid = world.Liquid[idx];
                    ushort tileType = fastRandom.Next(3) == 0 ? TileID.Sand : TileID.HardenedSand;

                    double relX = x - desc.Hive.X;
                    double relY = y - desc.Hive.Y;
                    double cxNorm = (relX - halfHiveW) / Math.Max(1.0, halfHiveW);
                    double cyNorm = (relY - halfHiveH) / Math.Max(1.0, halfHiveH);
                    double edgeWobble = 0.055 * Math.Sin(relX * 0.045 + relY * 0.025 + context.WorldId * 0.01)
                                      + 0.035 * Math.Cos(relY * 0.070 - relX * 0.030 - context.WorldId * 0.017);
                    double distFromCenter = Math.Sqrt(cxNorm * cxNorm + cyNorm * cyNorm) + edgeWobble;
                    if (distFromCenter > 1.05)
                        continue;

                    // Keep surface-to-hive entrance tunnels open where they pierce the upper hardened-sand cap
                    if (cyNorm < -0.60 && !world.IsActive(x, y) && world.GetWallType(x, y) == WallID.Sandstone)
                        continue;

                    double px = (relX - halfHiveW) / desc.BlockScaleX + cw * 0.5;
                    double py = (relY - halfHiveH) / desc.BlockScaleY + ch * 0.5;

                    double best1 = 0.0, best2 = 0.0;
                    int closestCluster = 0;
                    for (int ci = 0; ci < hiveClusters.Count; ci++)
                    {
                        var pts = hiveClusters[ci];
                        if (Math.Abs(pts[0].X - px) > 8.0 || Math.Abs(pts[0].Y - py) > 8.0)
                            continue;

                        double sum = 0.0;
                        for (int pi = 0; pi < pts.Count; pi++)
                        {
                            double dx = pts[pi].X - px;
                            double dy = pts[pi].Y - py;
                            double d2 = dx * dx + dy * dy;
                            if (d2 < 1e-4) d2 = 1e-4;
                            sum += 1.0 / d2;
                        }

                        if (sum > best1)
                        {
                            best2 = best1;
                            best1 = sum;
                            closestCluster = ci;
                        }
                        else if (sum > best2)
                        {
                            best2 = sum;
                        }
                    }

                    double total = best1 + best2;
                    double ratio = total > 1e-6 ? (best1 - best2) / total : 1.0;
                    bool wallCond = !context.RemixWorldGen || y >= context.RockLayer + context.Random.Next(-1, 2);

                    // Dual Voronoi ant-nest: interconnected winding tunnels along cluster boundaries (low ratio),
                    // solid sandstone islands inside cluster cores (high ratio), fossil veins in select cores,
                    // wrapped in an organic hardened-sand outer shell.
                    if (distFromCenter < 0.85 && best2 > 0.32 && ratio < 0.36)
                    {
                        world.ClearTile(x, y);
                        if (wallCond) world.SetWall(x, y, WallID.Sandstone);
                        if (!context.RemixWorldGen && y < context.LavaLine)
                            world.Liquid[idx] = 0;
                    }
                    else if (distFromCenter < 0.89 && total > 0.55)
                    {
                        if (wallCond) world.SetWall(x, y, WallID.Sandstone);
                        if (!context.RemixWorldGen && y < context.LavaLine)
                            world.Liquid[idx] = 0;
                        ushort bodyTile = (closestCluster % 10 == 2 && ratio > 0.72)
                            ? TileID.DesertFossil
                            : TileID.Sandstone;
                        world.SetTile(x, y, bodyTile, active: true);
                    }
                    else if (distFromCenter < 0.99)
                    {
                        if (fastRandom.WithModifier(x - desc.Hive.X, y - desc.Hive.Y).NextDouble() < (1.01 - distFromCenter) / 0.12)
                        {
                            if (wallCond) world.SetWall(x, y, WallID.HardenedSand);
                            if (!context.RemixWorldGen && y < context.LavaLine)
                                world.Liquid[idx] = 0;
                            if (distFromCenter < 0.94 || world.IsActive(x, y))
                                world.SetTile(x, y, tileType, active: true);
                        }
                    }

                    if (context.RemixWorldGen)
                        world.Liquid[idx] = savedLiquid;
                }
            }

            // AddTileVariance (0xb6ef38)
            for (int dx = -20; dx < desc.Hive.Width + 20; dx++)
            {
                int x = dx + desc.Hive.X;
                for (int dy = -20; dy < desc.Hive.Height + 20; dy++)
                {
                    int y = dy + desc.Hive.Y;
                    if (x >= 1 && y >= 1 && x < world.Width - 1 && y < world.Height - 2 &&
                        world.GetTileType(x, y) == TileID.Sand &&
                        (!SolidTile(world, x, y + 1) || !SolidTile(world, x, y + 2)))
                    {
                        world.TileType[x * world.Height + y] = TileID.HardenedSand;
                    }
                }
            }
        }

        private static void SearchForHiveCluster(bool[,] grid, int w, int h, List<(int X, int Y)> cluster, int x, int y, int maxDist)
        {
            if (x < 0 || y < 0 || x >= w || y >= h || !grid[x, y])
                return;
            grid[x, y] = false;
            cluster.Add((x, y));
            if (maxDist <= 0)
                return;
            SearchForHiveCluster(grid, w, h, cluster, x + 1, y, maxDist - 1);
            SearchForHiveCluster(grid, w, h, cluster, x - 1, y, maxDist - 1);
            SearchForHiveCluster(grid, w, h, cluster, x, y + 1, maxDist - 1);
            SearchForHiveCluster(grid, w, h, cluster, x, y - 1, maxDist - 1);
        }

        private static void AttemptClaimHiveCell(int x, int y, int[,] owner, List<List<(int X, int Y)>> clusters, int targetCluster)
        {
            int cur = owner[x, y];
            if (cur == -1 && clusters[targetCluster].Count > 0)
                owner[x, y] = targetCluster;
        }

        // 1:1 DesertBiome.CleanupArea (0xb3a044)
        private static void DesertBiomeCleanupArea(WorldGenerationContext context, GenerationArea area)
        {
            var world = context.World;
            for (int x = area.X - 20; x < area.Right + 20; x++)
                for (int y = area.Y - 20; y < area.Bottom + 20; y++)
                    if (x >= 1 && y >= 1 && x < world.Width - 1 && y < world.Height - 1)
                        SquareWallFrame(context, x, y, resetFrame: true);
        }
    }
}
