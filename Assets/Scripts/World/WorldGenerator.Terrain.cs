using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private sealed class SurfaceHistory
        {
            private readonly double[] _heights;
            private int _index;

            public int Length => _heights.Length;

            public double this[int index]
            {
                get => _heights[(index + _index) % _heights.Length];
                set => _heights[(index + _index) % _heights.Length] = value;
            }

            public SurfaceHistory(int size)
            {
                _heights = new double[size];
            }

            public void Record(double height)
            {
                _heights[_index] = height;
                _index = (_index + 1) % _heights.Length;
            }
        }

        // TerrainPass.ApplyPass (0xb4eba0) + SurfaceHistory (0xb4fb5c..0xb50918)
        private static void PassTerrain(WorldGenerationContext context, int flatBeachPadding = 5)
        {
            var world = context.World;
            var rng = context.Random;
            var terrain = context.Terrain;
            int w = world.Width, h = world.Height;

            double worldSurface = h * 0.3 * (rng.Next(90, 110) * 0.005);
            double rockLayer = (worldSurface + h * 0.2) * (rng.Next(90, 110) * 0.01);
            double worldSurfaceHigh = worldSurface;
            double worldSurfaceLow = worldSurface;
            double rockLayerHigh = rockLayer;
            double rockLayerLow = rockLayer;

            var surfaceHistory = new SurfaceHistory(500);
            int leftFlatEnd = context.LeftBeachEnd + flatBeachPadding;
            int rightFlatStart = context.RightBeachStart - flatBeachPadding;
            double beachTargetY = h * 0.23;

            int featureCounter = 0;
            int featureType = 0;
            for (int x = 0; x < w; x++)
            {
                worldSurfaceLow = Math.Min(worldSurface, worldSurfaceLow);
                worldSurfaceHigh = Math.Max(worldSurface, worldSurfaceHigh);
                rockLayerLow = Math.Min(rockLayer, rockLayerLow);
                rockLayerHigh = Math.Max(rockLayer, rockLayerHigh);

                if (featureCounter <= 0)
                {
                    featureType = rng.Next(0, 5);
                    featureCounter = rng.Next(5, 40);
                    if (featureType == 0)
                        featureCounter *= (int)(rng.Next(5, 30) * 0.2);
                }
                featureCounter--;

                if (x > w * 0.45 && (featureType == 3 || featureType == 4) && x < w * 0.55)
                    featureType = rng.Next(3);
                if (x > w * 0.48 && x < w * 0.52)
                    featureType = 0;

                worldSurface += GenerateWorldSurfaceOffset(rng, featureType);

                double minSurfaceRatio = 0.17; // 0x2a331c8 (non-tenthAnniversary)
                const double maxSurfaceRatio = 0.26; // 0x2a331b8
                if (w < 4201) // WorldGen.GetWorldSize() == 0 (0x1728ea8)
                    minSurfaceRatio += 0.02;

                if (x < leftFlatEnd || x > rightFlatStart)
                {
                    worldSurface = Math.Clamp(worldSurface, minSurfaceRatio * h, beachTargetY);
                }
                else if (worldSurface < minSurfaceRatio * h)
                {
                    worldSurface = minSurfaceRatio * h;
                    featureCounter = 0;
                }
                else if (worldSurface > maxSurfaceRatio * h)
                {
                    worldSurface = maxSurfaceRatio * h;
                    featureCounter = 0;
                }

                while (rng.Next(0, 3) == 0)
                    rockLayer += rng.Next(-2, 3);

                if (rockLayer < worldSurface + h * 0.06)
                    rockLayer += 1.0;
                if (rockLayer > worldSurface + h * 0.35)
                    rockLayer -= 1.0;

                surfaceHistory.Record(worldSurface);
                FillTerrainColumn(world, terrain, x, worldSurface, rockLayer);

                if (x == rightFlatStart)
                {
                    if (worldSurface > beachTargetY)
                        RetargetSurfaceHistory(world, terrain, surfaceHistory, x, beachTargetY);
                    featureType = 0;
                    featureCounter = w - x;
                }
            }

            double mainWorldSurface = (int)(worldSurfaceHigh + 25.0);
            int sixMultipleOffset = (int)((rockLayerHigh - mainWorldSurface) / 6.0) * 6;
            double mainRockLayer = (int)(mainWorldSurface + sixMultipleOffset);
            int waterLine = (int)(mainRockLayer + h) / 2 + rng.Next(-100, 20);
            int lavaLine = waterLine + rng.Next(50, 80); // 0xb4f860..0xb4fa48

            if (rockLayerLow < worldSurfaceHigh + 20.0)
            {
                double diff = Math.Abs(rockLayerLow - worldSurfaceHigh);
                double mid = (rockLayerLow + worldSurfaceHigh) * 0.5;
                double halfGap = diff < 20.0 ? 10.0 : diff * 0.5;
                rockLayerLow = mid + halfGap;
                worldSurfaceHigh = mid - halfGap;
            }

            context.WorldSurfaceLow = worldSurfaceLow;
            context.WorldSurface = (int)mainWorldSurface;
            context.WorldSurfaceHigh = worldSurfaceHigh;
            context.RockLayerLow = rockLayerLow;
            context.RockLayer = mainRockLayer;
            context.RockLayerHigh = rockLayerHigh;
            context.WaterLine = waterLine;
            context.LavaLine = lavaLine;
            context.RemixSurfaceLayerLow = (int)rockLayerLow;
            context.RemixSurfaceLayerHigh = h - 350;
            context.RemixMushroomLayerLow = h - 350;
            context.RemixMushroomLayerHigh = context.UnderworldY;
            world.SurfaceLayer = mainWorldSurface;
            world.RockLayer = mainRockLayer;
        }

        // TerrainPass.GenerateWorldSurfaceOffset (0xb4fbc4), table 1 (normal seeds)
        private static double GenerateWorldSurfaceOffset(GenerationRandom rng, int featureType)
        {
            double offset = 0.0;
            switch (featureType)
            {
                case 0:
                    while (rng.Next(0, 7) == 0)
                        offset += rng.Next(-1, 2);
                    break;
                case 1:
                    while (rng.Next(0, 4) == 0)
                        offset -= 1.0;
                    while (rng.Next(0, 10) == 0)
                        offset += 1.0;
                    break;
                case 2:
                    while (rng.Next(0, 4) == 0)
                        offset += 1.0;
                    while (rng.Next(0, 10) == 0)
                        offset -= 1.0;
                    break;
                case 3:
                    while (rng.Next(0, 2) == 0)
                        offset -= 1.0;
                    while (rng.Next(0, 6) == 0)
                        offset += 1.0;
                    break;
                case 4:
                    while (rng.Next(0, 2) == 0)
                        offset += 1.0;
                    while (rng.Next(0, 5) == 0)
                        offset -= 1.0;
                    break;
            }
            return offset;
        }

        // TerrainPass.FillColumn (0xb501a4): (double)y < rockLayer places Dirt, so Stone starts at Ceiling(rockLayer).
        private static void FillTerrainColumn(WorldMap world, GenerationTerrain terrain, int x, double worldSurface, double rockLayer)
        {
            int h = world.Height;
            int surfaceY = Math.Clamp((int)worldSurface, 0, h);
            int rockY = Math.Clamp((int)Math.Ceiling(rockLayer), 0, h);
            terrain.SetBaseColumn(x, surfaceY, rockY);

            int y = 0;
            for (; y < surfaceY; y++)
            {
                int idx = x * h + y;
                world.Flags[idx] = 0;
                world.TileType[idx] = 0;
            }
            for (; y < h; y++)
            {
                int idx = x * h + y;
                world.Flags[idx] = 1;
                world.TileType[idx] = y < rockLayer ? TileID.Dirt : TileID.Stone;
            }
        }

        // TerrainPass.RetargetSurfaceHistory (0xb50358)
        private static void RetargetSurfaceHistory(WorldMap world, GenerationTerrain terrain, SurfaceHistory history, int targetX, double targetWorldSurface)
        {
            int len = history.Length;
            for (int i = 0; i < len / 2; i++)
            {
                if (history[len - 1] <= targetWorldSurface) break;
                for (int j = 0; j < len - i * 2; j++)
                {
                    double val = history[len - 1 - j] - 1.0;
                    history[len - 1 - j] = val;
                    if (val <= targetWorldSurface) break;
                }
            }
            for (int i = 0; i < len; i++)
            {
                int col = targetX - i;
                if (col < 0) break;
                double surf = history[len - 1 - i];
                RetargetColumn(world, terrain, col, surf);
            }
        }

        // TerrainPass.RetargetColumn (0xb50478)
        private static void RetargetColumn(WorldMap world, GenerationTerrain terrain, int x, double worldSurface)
        {
            int h = world.Height;
            int surfaceY = Math.Clamp((int)worldSurface, 0, h);
            int y = 0;
            for (; y < surfaceY; y++)
            {
                int idx = x * h + y;
                world.Flags[idx] = 0;
                world.TileType[idx] = 0;
            }
            for (; y < h; y++)
            {
                int idx = x * h + y;
                if ((world.Flags[idx] & 1) != 0 && world.TileType[idx] == TileID.Stone)
                    break;
                world.Flags[idx] = 1;
                world.TileType[idx] = TileID.Dirt;
            }
            terrain.SetBaseColumn(x, surfaceY, terrain.RockAt(x));
        }

        // Transitional R2 coastal basin carving & water fill (mapped to stage 038 BeachesAndOceanCleanup as Approximate).
        private static void PassBeachesAndOceanCleanupApprox(WorldGenerationContext context)
        {
            var world = context.World;
            var terrain = context.Terrain;
            int oceanW = context.OceanWidth;
            int w = world.Width, h = world.Height;
            int waterLine = context.OceanWaterY;
            for (int side = 0; side < 2; side++)
            {
                int xStart = side == 0 ? 1 : w - oceanW;
                int xEnd = side == 0 ? oceanW : w - 2;
                int borderX = side == 0 ? 0 : w - 1;
                int borderBottom = Math.Min(h - 10, waterLine + 80);
                for (int y = waterLine - 2; y < borderBottom; y++)
                {
                    int bIdx = borderX * h + y;
                    world.Flags[bIdx] = 1;
                    world.TileType[bIdx] = TileID.Sand;
                    world.Liquid[bIdx] = 0;
                    world.LiquidType[bIdx] = 0;
                }
                terrain.ReplaceGround(borderX, Math.Min(terrain.GroundAt(borderX), waterLine - 2), borderBottom);

                for (int x = xStart; x <= xEnd; x++)
                {
                    float tShore = side == 0
                        ? Math.Clamp((x - 1f) / Math.Max(1f, oceanW - 1f), 0f, 1f)
                        : Math.Clamp((w - 2f - x) / Math.Max(1f, oceanW - 1f), 0f, 1f);
                    float depthCurve = 1f - tShore * tShore;
                    int oceanMaxDepth = w >= 3000 ? 44 : 32;
                    int sy = waterLine + 3 + (int)Math.Round(depthCurve * oceanMaxDepth);
                    if (tShore > 0.88f)
                        sy = Math.Min(sy, terrain.GroundAt(x));
                    int carveStart = Math.Min(terrain.GroundAt(x), Math.Max(4, waterLine - 24));
                    int sandBottom = Math.Min(h - 10, sy + 34);

                    // Start at or above the old ground so tall coastline columns cannot leave suspended terrain.
                    for (int y = carveStart; y < sy; y++)
                    {
                        int idx = x * h + y;
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                        world.WallType[idx] = 0;
                        if (y >= waterLine)
                        {
                            world.Liquid[idx] = 255;
                            world.LiquidType[idx] = 0;
                        }
                        else
                        {
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                        }
                    }

                    for (int y = sy; y < sandBottom; y++)
                    {
                        int idx = x * h + y;
                        world.Flags[idx] = 1;
                        world.TileType[idx] = TileID.Sand;
                        if (y <= sy + 2)
                            world.WallType[idx] = 0;
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                    }
                    terrain.ReplaceGround(x, sy, sandBottom);
                }
            }
        }

        private static void PassSurfaceLakes(WorldMap world, Random rng, GenerationTerrain terrain, int oceanW)
        {
            int w = world.Width, h = world.Height;
            // Carve natural surface lakes across the overworld, including one clearly visible near Spawn West/East
            var centers = new List<int> { world.SpawnX + (rng.Next(2) == 0 ? -24 : 24) };
            int lakeCount = w >= 3000 ? 6 : 4;
            for (int i = 0; i < lakeCount; i++)
            {
                int lx = (int)((i + 1) * (w / (double)(lakeCount + 1))) + rng.Next(-35, 36);
                lx = Math.Clamp(lx, oceanW + 28, w - oceanW - 28);
                if (Math.Abs(lx - world.SpawnX) < 34) continue;
                centers.Add(lx);
            }

            foreach (int lx in centers)
            {
                int rx = rng.Next(10, 15);
                int maxDepth = rng.Next(5, 8);
                int leftEdge = terrain.GroundAt(Math.Clamp(lx - rx - 3, oceanW + 4, w - oceanW - 5));
                int rightEdge = terrain.GroundAt(Math.Clamp(lx + rx + 3, oceanW + 4, w - oceanW - 5));
                // Pick the LOWER ground (larger Y) so water never sits higher than a neighbouring valley as a floating dam
                int waterTop = Math.Max(leftEdge, rightEdge) + 1;

                // Ensure solid, gentle 4-tile grassy banks on both sides up to waterTop - 1
                for (int bank = 1; bank <= 4; bank++)
                {
                    int bxL = lx - rx - bank;
                    int bxR = lx + rx + bank;
                    foreach (int bx in new[] { bxL, bxR })
                    {
                        if (bx <= oceanW + 3 || bx >= w - oceanW - 4) continue;
                        int oldGroundY = terrain.GroundAt(bx);
                        int targetBankY = Math.Min(oldGroundY, waterTop - 1);
                        int bankBottom = Math.Max(oldGroundY, waterTop + 3) + 1;
                        for (int y = targetBankY; y < bankBottom; y++)
                        {
                            int idx = bx * h + y;
                            world.Flags[idx] = 1;
                            world.TileType[idx] = TileID.Dirt;
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                        }
                        terrain.ReplaceGround(bx, targetBankY, bankBottom);
                    }
                }

                for (int dx = -rx; dx <= rx; dx++)
                {
                    int x = lx + dx;
                    if (x <= oceanW + 4 || x >= w - oceanW - 5) continue;
                    double nx = dx / (double)rx;
                    int bedY = waterTop + Math.Max(1, (int)Math.Round((1.0 - nx * nx) * maxDepth));
                    for (int y = Math.Min(terrain.GroundAt(x), waterTop - 6); y < bedY; y++)
                    {
                        int idx = x * h + y;
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                        world.WallType[idx] = 0;
                        if (y >= waterTop)
                        {
                            world.Liquid[idx] = 255;
                            world.LiquidType[idx] = 0;
                        }
                        else
                        {
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                        }
                    }
                    int bedBottom = Math.Min(h - 10, bedY + 5);
                    for (int y = bedY; y < bedBottom; y++)
                    {
                        int idx = x * h + y;
                        world.Flags[idx] = 1;
                        world.TileType[idx] = TileID.Dirt;
                        if (y <= bedY + 2)
                            world.WallType[idx] = 0;
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                    }
                    terrain.ReplaceGround(x, bedY, bedBottom);
                }
            }
        }

        private static void PassSnowBiome(WorldMap world, Random rng, GenerationTerrain terrain, int underworldY, int dungeonSide)
        {
            int w = world.Width, h = world.Height;
            int cx = w / 2 + dungeonSide * (int)(w * 0.22);
            int halfW = Math.Max(65, (int)(w * 0.075));
            int depthPastRock = (int)(h * 0.28);

            for (int x = Math.Max(10, cx - halfW); x <= Math.Min(w - 11, cx + halfW); x++)
            {
                int edgeJitter = rng.Next(-4, 5);
                if (Math.Abs(x - cx) > halfW - 6 && rng.Next(2) == 0) continue;
                int maxY = Math.Min(underworldY - 25, terrain.RockAt(x) + depthPastRock);
                for (int y = terrain.GroundAt(x); y < maxY + edgeJitter; y++)
                {
                    int idx = x * h + y;
                    if ((world.Flags[idx] & 1) == 0) continue;
                    ushort t = world.TileType[idx];
                    if (t == TileID.Dirt) world.TileType[idx] = TileID.SnowBlock;
                    else if (t == TileID.Stone) world.TileType[idx] = TileID.IceBlock;
                }
            }
        }

        private static void PassDesertBiome(WorldMap world, GenerationTerrain terrain, int jungleSide)
        {
            int w = world.Width, h = world.Height;
            int cx = w / 2 + jungleSide * (int)(w * 0.20);
            int halfW = Math.Max(55, (int)(w * 0.065));
            int depthPastRock = (int)(h * 0.20);

            for (int x = Math.Max(10, cx - halfW); x <= Math.Min(w - 11, cx + halfW); x++)
            {
                float norm = Math.Abs(x - cx) / (float)halfW;
                int groundY = terrain.GroundAt(x);
                int maxY = Math.Min(h - 60, terrain.RockAt(x) + depthPastRock);
                int depth = (int)((1f - norm * norm) * (maxY - groundY));
                for (int y = groundY; y < groundY + depth; y++)
                {
                    int idx = x * h + y;
                    if ((world.Flags[idx] & 1) == 0) continue;
                    if (y < groundY + 18)
                        world.TileType[idx] = TileID.Sand;
                    else if (y < groundY + 38)
                        world.TileType[idx] = TileID.HardenedSand;
                    else
                    {
                        world.TileType[idx] = TileID.Sandstone;
                        world.WallType[idx] = WallID.Sandstone;
                    }
                }
            }
        }

        private static void PassJungleBiome(WorldMap world, Random rng, GenerationTerrain terrain, int underworldY, int jungleSide)
        {
            int w = world.Width, h = world.Height;
            int cx = w / 2 + jungleSide * (int)(w * 0.33);
            int halfW = Math.Max(75, (int)(w * 0.085));
            int depthPastRock = (int)(h * 0.35);

            for (int x = Math.Max(10, cx - halfW); x <= Math.Min(w - 11, cx + halfW); x++)
            {
                int groundY = terrain.GroundAt(x);
                int maxY = Math.Min(underworldY - 20, terrain.RockAt(x) + depthPastRock);
                for (int y = groundY; y < maxY + rng.Next(-4, 5); y++)
                {
                    int idx = x * h + y;
                    if ((world.Flags[idx] & 1) == 0) continue;
                    ushort t = world.TileType[idx];
                    if (t == TileID.Dirt || t == TileID.Stone)
                    {
                        world.TileType[idx] = TileID.Mud;
                        if (y > groundY + 3) world.WallType[idx] = WallID.Jungle;
                    }
                }
            }
        }

        private static void PassEvilBiome(WorldMap world, Random rng, GenerationTerrain terrain, bool isCrimson, int jungleSide)
        {
            int w = world.Width, h = world.Height;
            int count = w >= 6000 ? 2 : 1;
            for (int c = 0; c < count; c++)
            {
                int dir = c == 0 ? -jungleSide : jungleSide;
                int cx = w / 2 + dir * (int)(w * (c == 0 ? 0.14 : 0.28));
                int halfW = Math.Max(45, (int)(w * 0.045));

                for (int x = Math.Max(10, cx - halfW); x <= Math.Min(w - 11, cx + halfW); x++)
                {
                    int groundY = terrain.GroundAt(x);
                    int maxY = Math.Min(h, terrain.RockAt(x) + 35);
                    for (int y = groundY; y < maxY; y++)
                    {
                        int idx = x * h + y;
                        if ((world.Flags[idx] & 1) == 0) continue;
                        ushort t = world.TileType[idx];
                        if (t == TileID.Stone || t == TileID.Dirt || t == TileID.IceBlock)
                        {
                            if (y == groundY && t == TileID.Dirt)
                                world.TileType[idx] = isCrimson ? TileID.CrimsonGrass : TileID.CorruptGrass;
                            else if (y > groundY + 4 || t != TileID.Dirt)
                                world.TileType[idx] = isCrimson ? TileID.Crimstone : TileID.Ebonstone;
                        }
                        else if (t == TileID.Sand)
                        {
                            world.TileType[idx] = isCrimson ? TileID.Crimsand : TileID.Ebonsand;
                        }
                    }
                }

                // Carve chasm / crimson heart chamber + orbs & demon altars
                int shafts = w >= 4000 ? 3 : 2;
                for (int s = 0; s < shafts; s++)
                {
                    int sx = cx - halfW / 2 + (s * halfW) / Math.Max(1, shafts - 1);
                    int syTop = terrain.GroundAt(Math.Clamp(sx, 0, w - 1));
                    int syBot = Math.Min(h - 40, syTop + 48 + rng.Next(18));
                    CarveWorm(world, rng, sx, syTop, 0f, 1f, 2.5f, syBot - syTop);
                    CarveDisc(world, sx, syBot, 6, 5);

                    int altarX = Math.Clamp(sx - 1, 4, w - 6);
                    int altarY = syBot + 3;
                    if (CanStandOnSolid(world, altarX, altarY, 3))
                        PlaceMultiTile(world, altarX, altarY - 2, TileID.DemonAltar, 3, 2, isCrimson ? 54 : 0, 0);

                    int orbX = Math.Clamp(sx + (s % 2 == 0 ? -3 : 2), 4, w - 5);
                    int orbY = Math.Max(syTop + 12, syBot - 3);
                    PlaceMultiTile(world, orbX, orbY, TileID.ShadowOrbs, 2, 2, isCrimson ? 36 : 0, 0);
                }
            }
        }

        private static void PassCaves(WorldMap world, Random rng, GenerationTerrain terrain, int underworldY, int oceanW)
        {
            int w = world.Width, h = world.Height;
            // Prevent PassCaves surface openings from eating into surface lakes/oceans & clear unsightly flat walls near cave mouths
            int surfaceOpenings = Math.Max(3, w / 400);
            for (int i = 0; i < surfaceOpenings; i++)
            {
                int sx = rng.Next(oceanW + 25, w - oceanW - 25);
                if (Math.Abs(sx - world.SpawnX) < 40) continue;
                bool hitsWater = false;
                for (int wx = Math.Max(0, sx - 8); wx <= Math.Min(w - 1, sx + 8) && !hitsWater; wx++)
                    for (int wy = Math.Max(0, terrain.GroundAt(wx) - 6); wy <= Math.Min(h - 1, terrain.GroundAt(wx) + 10); wy++)
                        if (world.Liquid[world.Index(wx, wy)] > 0) { hitsWater = true; break; }
                if (hitsWater) continue;
                int sy = terrain.GroundAt(sx) - 1;
                CarveWorm(world, rng, sx, sy, (float)(rng.NextDouble() - 0.5) * 0.6f, 0.92f, 2.4f, 95 + rng.Next(70));
            }

            int cavernWorms = Math.Max(35, (w * h) / 28000);
            for (int i = 0; i < cavernWorms; i++)
            {
                int cx = rng.Next(oceanW + 12, Math.Max(oceanW + 13, w - oceanW - 12));
                int cy = rng.Next(terrain.GroundAt(cx) + 12, Math.Max(terrain.GroundAt(cx) + 20, underworldY - 12));
                float vx = (float)(rng.NextDouble() * 2.0 - 1.0);
                float vy = (float)(rng.NextDouble() * 1.4 - 0.5);
                float rad = 2.2f + (float)rng.NextDouble() * 3.0f;
                int steps = 35 + rng.Next(65);
                CarveWorm(world, rng, cx, cy, vx, vy, rad, steps);
            }

            // Underground water pools
            int pools = Math.Max(10, w / 120);
            for (int i = 0; i < pools; i++)
            {
                int px = rng.Next(oceanW + 15, w - oceanW - 15);
                int rockY = terrain.RockAt(px);
                int py = rng.Next(rockY + 5, Math.Max(rockY + 15, underworldY - 25));
                CarveDisc(world, px, py, 6 + rng.Next(5), 4 + rng.Next(3), fillWater: true);
            }
        }

        private static void PassUnderworld(WorldMap world, Random rng, int underworldY)
        {
            int w = world.Width, h = world.Height;
            int roof = underworldY + 12;
            int floor = h - 18;
            if (floor <= roof + 8) return;

            for (int x = 2; x < w - 2; x++)
            {
                int rY = roof + (int)Math.Round(Math.Sin(x * 0.05) * 4.5 + Math.Cos(x * 0.14) * 2.5);
                int fY = floor + (int)Math.Round(Math.Cos(x * 0.04) * 4.0);
                for (int y = rY; y < fY; y++)
                {
                    int idx = x * h + y;
                    world.Flags[idx] = 0;
                    world.TileType[idx] = 0;
                    world.WallType[idx] = 0;
                    if (y >= fY - 5)
                    {
                        world.Liquid[idx] = 255;
                        world.LiquidType[idx] = 1; // Lava
                    }
                }
            }

            // Hellstone veins in underworld ash
            int veins = Math.Max(20, w / 40);
            for (int i = 0; i < veins; i++)
            {
                int ox = rng.Next(12, w - 12);
                int oy = rng.Next(floor - 4, h - 4);
                PlaceOreBlob(world, rng, ox, oy, TileID.Hellstone, 5 + rng.Next(6), replaceAshOnly: true);
            }
        }

        private static void PassOres(
            WorldMap world, Random rng, GenerationTerrain terrain, int rockBase, int underworldY,
            bool copperAlt, bool ironAlt, bool silverAlt, bool goldAlt)
        {
            int w = world.Width;
            ushort tCopper = copperAlt ? TileID.Tin : TileID.Copper;
            ushort tIron = ironAlt ? TileID.Lead : TileID.Iron;
            ushort tSilver = silverAlt ? TileID.Tungsten : TileID.Silver;
            ushort tGold = goldAlt ? TileID.Platinum : TileID.Gold;

            int scale = Math.Max(1, (w * world.Height) / (1600 * 600));
            SpawnOreLayer(world, rng, terrain, 6, underworldY - 25, tCopper, 45 * scale, 4, 8);
            SpawnOreLayer(world, rng, terrain, 18, underworldY - 20, tIron, 42 * scale, 4, 8);
            SpawnOreLayer(world, rng, terrain, rockBase - 5, underworldY - 15, tSilver, 32 * scale, 3, 7);
            SpawnOreLayer(world, rng, terrain, rockBase + 25, underworldY - 10, tGold, 26 * scale, 3, 6);
        }

        private static void SpawnOreLayer(WorldMap world, Random rng, GenerationTerrain terrain, int minDepthOrY, int maxY, ushort oreTile, int count, int minSize, int maxSize)
        {
            int w = world.Width;
            for (int i = 0; i < count; i++)
            {
                int ox = rng.Next(8, w - 8);
                int minY = minDepthOrY < 100 ? terrain.GroundAt(ox) + minDepthOrY : minDepthOrY;
                if (minY >= maxY) continue;
                int oy = rng.Next(minY, maxY);
                PlaceOreBlob(world, rng, ox, oy, oreTile, rng.Next(minSize, maxSize + 1), replaceAshOnly: false);
            }
        }

    }
}
