using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // ClusterGroup.Generate (0xb70fcc) and DesertHive.PlaceClustersArea (0xb6fb08).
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
                    if (pt.X - 1 >= 0) AttemptClaimHiveCell(pt.X - 1, pt.Y, owner, clusters, o, context.Random);
                    if (pt.X + 1 < cw) AttemptClaimHiveCell(pt.X + 1, pt.Y, owner, clusters, o, context.Random);
                    if (pt.Y - 1 >= 0) AttemptClaimHiveCell(pt.X, pt.Y - 1, owner, clusters, o, context.Random);
                    if (pt.Y + 1 < ch) AttemptClaimHiveCell(pt.X, pt.Y + 1, owner, clusters, o, context.Random);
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
            var columnClusters = new List<int>();

            for (int x = Math.Max(1, areaX); x < Math.Min(world.Width - 1, areaR); x++)
            {
                double relX = x - desc.Hive.X;
                double px = (relX - DesertDescription.BlockScaleX * 0.5) * cw / desc.Hive.Width;
                columnClusters.Clear();
                for (int ci = 0; ci < hiveClusters.Count; ci++)
                    if (Math.Abs(hiveClusters[ci][0].X - px) <= 10.0)
                        columnClusters.Add(ci);

                for (int y = Math.Max(1, areaY); y < Math.Min(world.Height - 1, areaB); y++)
                {
                    int idx = world.Index(x, y);
                    byte savedLiquid = world.Liquid[idx];
                    byte savedLiquidType = world.LiquidType[idx];
                    ushort shellTile = fastRandom.Next(3) == 0 ? TileID.HardenedSand : TileID.Sand;

                    double relY = y - desc.Hive.Y;
                    double normX = (relX - DesertDescription.BlockScaleX * 0.5) / halfHiveW - 1.0;
                    double normY = (relY - DesertDescription.BlockScaleY * 0.5) / halfHiveH - 1.0;
                    bool innerHive = normX * normX + normY * normY < 0.8 * 0.8;

                    // Keep surface-to-hive entrance tunnels open where they pierce the upper hardened-sand cap
                    if (normY < -0.60 && !world.IsActive(x, y) && world.GetWallType(x, y) == WallID.Sandstone)
                        continue;

                    double py = (relY - DesertDescription.BlockScaleY * 0.5) * ch / desc.Hive.Height;

                    double best1 = 0.0, best2 = 0.0;
                    int closestCluster = -1;
                    foreach (int ci in columnClusters)
                    {
                        var pts = hiveClusters[ci];
                        if (Math.Abs(pts[0].Y - py) > 10.0)
                            continue;

                        double sum = 0.0;
                        for (int pi = 0; pi < pts.Count; pi++)
                        {
                            double dx = pts[pi].X - px;
                            double dy = pts[pi].Y - py;
                            sum += 1.0 / (dx * dx + dy * dy);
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
                    bool hardenedShell = total > 0.7 || innerHive;
                    if (!hardenedShell && (total <= 0.25 ||
                        fastRandom.WithModifier((int)relX, (int)relY).NextDouble() >= (total - 0.25) / 0.45))
                        continue;

                    bool placeWall = !context.RemixWorldGen || y >= context.RockLayer + context.Random.Next(-1, 2);

                    if (total > 3.5)
                    {
                        ClearTileEverything(world, x, y);
                        if (placeWall)
                        {
                            world.SetWall(x, y, WallID.Sandstone);
                            if (closestCluster % 15 == 2)
                                ResetTileToType(world, x, y, TileID.DesertFossil);
                        }
                    }
                    else if (total > 1.8)
                    {
                        if (placeWall) world.SetWall(x, y, WallID.Sandstone);
                        if (innerHive || world.IsActive(x, y))
                            ResetTileToType(world, x, y, TileID.Sandstone);
                    }
                    else
                    {
                        if (placeWall) world.SetWall(x, y, hardenedShell ? WallID.HardenedSand : WallID.Sandstone);
                        if (innerHive || world.IsActive(x, y))
                            ResetTileToType(world, x, y, shellTile);
                    }

                    if (context.RemixWorldGen)
                    {
                        world.Liquid[idx] = savedLiquid;
                        world.LiquidType[idx] = savedLiquidType;
                    }
                    else if ((hardenedShell && total <= 1.8) || y < context.WorldSurface)
                    {
                        world.Liquid[idx] = 0;
                    }
                    else if (world.Liquid[idx] > 0)
                    {
                        world.LiquidType[idx] = 1;
                    }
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

            // Place Underground Desert hazards: Rolling Cacti (484, 2x2) & Antlion Larva Eggs (485, 2x2)
            PlaceUndergroundDesertHazards(context, desc);
        }

        private static void PlaceUndergroundDesertHazards(WorldGenerationContext context, DesertDescription desc)
        {
            var world = context.World;
            var rng = context.Random;
            double scale = world.Width / 4200.0;
            int targetCacti = Math.Max(14, (int)(26 * scale));
            int targetEggs = Math.Max(16, (int)(32 * scale));
            int placedCacti = 0, placedEggs = 0;

            for (int tries = 0; tries < 2400 && (placedCacti < targetCacti || placedEggs < targetEggs); tries++)
            {
                int x = rng.Next(Math.Max(10, desc.Hive.X + 8), Math.Min(world.Width - 12, desc.Hive.Right - 8));
                int y = rng.Next(Math.Max(10, desc.Hive.Y + 8), Math.Min(world.Height - 40, desc.Hive.Bottom - 8));
                if (!world.InWorld(x, y, 8) || world.IsActive(x, y)) continue;

                // Drop to solid Sandstone / HardenedSand cavern floor
                int drop = 0;
                while (drop < 18 && y < world.Height - 30 && !world.IsActive(x, y + 1)) { y++; drop++; }
                if (!world.InWorld(x, y, 8) || !CanStandOnSolid(world, x, y + 1, 2)) continue;
                ushort floor = world.GetTileType(x, y + 1);
                if (floor != TileID.Sandstone && floor != TileID.HardenedSand && floor != TileID.DesertFossil)
                    continue;

                if (world.IsActive(x, y) || world.IsActive(x + 1, y) || world.IsActive(x, y - 1) || world.IsActive(x + 1, y - 1))
                    continue;
                if (world.Liquid[world.Index(x, y)] > 0 || world.Liquid[world.Index(x + 1, y)] > 0)
                    continue;

                if (placedCacti < targetCacti && (placedEggs >= targetEggs || rng.Next(2) == 0))
                {
                    PlaceMultiTile(world, x, y - 1, TileID.RollingCactus, 2, 2, 0, 0);
                    placedCacti++;
                }
                else if (placedEggs < targetEggs)
                {
                    int eggStyle = rng.Next(4); // Tiles_485.png: 4 horizontal styles (width 2x2 => 36px per style)
                    PlaceMultiTile(world, x, y - 1, TileID.AntlionLarva, 2, 2, eggStyle * 36, 0);
                    placedEggs++;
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

        private static void AttemptClaimHiveCell(int x, int y, int[,] owner, List<List<(int X, int Y)>> clusters,
            int targetCluster, GenerationRandom rng)
        {
            int current = owner[x, y];
            if (current == -1 || current == targetCluster)
                return;

            int replacement = rng.Next(2) == 0 ? -1 : targetCluster;
            foreach (var point in clusters[current])
                owner[point.X, point.Y] = replacement;
        }
    }
}
