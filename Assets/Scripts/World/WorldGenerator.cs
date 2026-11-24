using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public enum WorldSizePreset
    {
        Compact1600 = 0, // 1600 x 600 (fast test/dev preset)
        Small4200 = 1,   // 4200 x 1200 (vanilla Small)
        Medium6400 = 2,  // 6400 x 1800 (vanilla Medium)
        Large8400 = 3    // 8400 x 2400 (vanilla Large)
    }

    public enum WorldEvilOption
    {
        Random = 0,
        Corruption = 1,
        Crimson = 2
    }

    public struct WorldGenConfig
    {
        public string WorldName;
        public string SeedText;
        public WorldSizePreset Size;
        public int GameMode; // 0=Classic, 1=Expert, 2=Master
        public WorldEvilOption Evil;

        public static WorldGenConfig DefaultCompact => new WorldGenConfig
        {
            WorldName = "New Terraria",
            SeedText = "14564",
            Size = WorldSizePreset.Compact1600,
            GameMode = 0,
            Evil = WorldEvilOption.Random
        };

        public void GetDimensions(out int width, out int height)
        {
            switch (Size)
            {
                case WorldSizePreset.Small4200: width = 4200; height = 1200; break;
                case WorldSizePreset.Medium6400: width = 6400; height = 1800; break;
                case WorldSizePreset.Large8400: width = 8400; height = 2400; break;
                default: width = 1600; height = 600; break;
            }
        }
    }

    /// <summary>
    /// Vanilla-structured procedural WorldGen pipeline inspired by Terraria.WorldGen.AddPasses:
    /// Terrain -> Caves -> Biomes (Snow/Desert/Jungle/Evil/Ocean) -> Ores -> Floating Islands ->
    /// Dungeon -> Aether Shimmer -> Underground Cabins/Chests -> Smooth Slopes -> Foliage & Framing.
    /// </summary>
    public static class WorldGenerator
    {
        public static WorldMap Generate(WorldGenConfig cfg, Action<string, float> onProgress = null)
        {
            cfg.GetDimensions(out int w, out int h);
            string seedStr = string.IsNullOrWhiteSpace(cfg.SeedText)
                ? Environment.TickCount.ToString()
                : cfg.SeedText.Trim();
            int seed = ComputeStableHash(seedStr);
            var rng = new Random(seed);

            var world = new WorldMap(w, h)
            {
                FormatVersion = 230,
                WorldName = string.IsNullOrWhiteSpace(cfg.WorldName) ? "New World" : cfg.WorldName.Trim(),
                SeedText = seedStr,
                WorldId = Math.Abs(seed) | 1,
                GameMode = Math.Clamp(cfg.GameMode, 0, 2),
                Time = 13500.0,
                DayTime = true
            };
            rng.NextBytes(world.UniqueId);

            bool isCrimson = cfg.Evil == WorldEvilOption.Crimson ||
                             (cfg.Evil == WorldEvilOption.Random && rng.Next(2) == 1);
            world.IsCrimson = isCrimson;
            int jungleSide = rng.Next(2) == 0 ? 1 : -1;
            int dungeonSide = -jungleSide;

            bool copperAlt = rng.Next(2) == 1; // Copper vs Tin
            bool ironAlt = rng.Next(2) == 1;   // Iron vs Lead
            bool silverAlt = rng.Next(2) == 1; // Silver vs Tungsten
            bool goldAlt = rng.Next(2) == 1;   // Gold vs Platinum

            int oceanW = Math.Max(70, (int)(w * 0.065));
            int surfBase = (int)(h * 0.28);
            int rockBase = (int)(h * 0.39);
            int underworldY = h >= 1000 ? h - 200 : Math.Max(h - 90, (int)(h * 0.82));
            world.SurfaceLayer = surfBase + 8;
            world.RockLayer = rockBase;
            world.SpawnX = w / 2;

            int[] surfY = new int[w];

            // 1. Terrain
            onProgress?.Invoke("生成地表与岩层", 0.10f);
            PassTerrain(world, rng, surfY, surfBase, rockBase, underworldY, oceanW);

            // 2. Biomes (Oceans, Surface Lakes, Snow, Desert, Jungle, Corruption/Crimson)
            onProgress?.Invoke("塑形群系与海洋", 0.25f);
            PassOceans(world, surfY, oceanW);
            PassSurfaceLakes(world, rng, surfY, oceanW);
            PassSnowBiome(world, rng, surfY, rockBase, underworldY, dungeonSide);
            PassDesertBiome(world, rng, surfY, rockBase, jungleSide);
            PassJungleBiome(world, rng, surfY, rockBase, underworldY, jungleSide);
            PassEvilBiome(world, rng, surfY, rockBase, isCrimson, jungleSide);

            // 3. Caves & Underground Water Pools
            onProgress?.Invoke("雕刻洞穴与地下湖", 0.42f);
            PassCaves(world, rng, surfY, rockBase, underworldY, oceanW);
            PassUnderworld(world, rng, underworldY);

            // 4. Ores, Gems, Heart Crystals & Pots
            onProgress?.Invoke("埋藏矿脉与生命水晶", 0.56f);
            PassOres(world, rng, surfY, rockBase, underworldY, copperAlt, ironAlt, silverAlt, goldAlt);
            PassHeartCrystalsAndPots(world, rng, surfBase, underworldY);

            // 5. Floating Islands, Dungeon & Aether Shimmer
            onProgress?.Invoke("构筑空岛、地牢与微光以太", 0.70f);
            PassFloatingIslands(world, rng, surfBase, oceanW);
            PassDungeon(world, rng, surfY, rockBase, underworldY, dungeonSide);
            PassAetherShimmer(world, rng, rockBase, underworldY, jungleSide, oceanW);

            // 6. Underground Cabins & Buried Chests
            onProgress?.Invoke("生成地下小屋与宝箱战利品", 0.82f);
            PassUndergroundHouses(world, rng, surfBase, rockBase, underworldY, oceanW);

            // 7. Smooth Slopes, Foliage, Trees, Spawn & Framing
            onProgress?.Invoke("平滑地形、植被与拼砖", 0.92f);
            PassSmoothSlopes(world, surfY);
            PassFoliageAndTrees(world, rng, surfY, oceanW);
            FinalizeSpawn(world, surfY);
            FrameAllTiles(world);

            // Ensure spawn center stays comfortably above SurfaceLayer and all surface valleys/lakes keep sky parallax behind them
            int maxValleyY = surfBase + 16;
            for (int x = oceanW + 4; x < w - oceanW - 4; x++)
                if (surfY[x] > maxValleyY) maxValleyY = surfY[x];
            world.SurfaceLayer = Math.Min(rockBase - 4, maxValleyY + 4);

            onProgress?.Invoke("世界生成完成", 1.0f);
            return world;
        }

        private static void PassTerrain(WorldMap world, Random rng, int[] surfY, int surfBase, int rockBase, int underworldY, int oceanW)
        {
            int w = world.Width, h = world.Height;
            double p1 = rng.NextDouble() * 100.0;
            double p2 = rng.NextDouble() * 100.0;
            double p3 = rng.NextDouble() * 100.0;
            int spawn = w / 2;

            for (int x = 0; x < w; x++)
            {
                double n = Math.Sin(x * 0.018 + p1) * (h * 0.022)
                         + Math.Sin(x * 0.055 + p2) * (h * 0.009)
                         + Math.Cos(x * 0.13 + p3) * 2.2;
                int sy = surfBase + (int)Math.Round(n);

                // Flatten spawn plaza
                int distSpawn = Math.Abs(x - spawn);
                if (distSpawn < 18)
                {
                    float t = distSpawn / 18f;
                    sy = (int)Math.Round(surfBase * (1f - t) + sy * t);
                }

                // Slope down toward left/right ocean basins
                if (x < oceanW + 20)
                {
                    float t = 1f - Math.Clamp((x - oceanW * 0.25f) / (oceanW * 0.95f), 0f, 1f);
                    sy += (int)Math.Round(t * 22f);
                }
                else if (x > w - oceanW - 20)
                {
                    float t = 1f - Math.Clamp(((w - 1 - x) - oceanW * 0.25f) / (oceanW * 0.95f), 0f, 1f);
                    sy += (int)Math.Round(t * 22f);
                }

                sy = Math.Clamp(sy, 25, rockBase - 12);
                surfY[x] = sy;

                int dirtDepth = (int)(rockBase - sy + Math.Sin(x * 0.07 + p2) * 8.0);
                for (int y = sy; y < h; y++)
                {
                    int idx = x * h + y;
                    world.Flags[idx] = 1;
                    if (y >= underworldY + (int)(Math.Sin(x * 0.06) * 5))
                    {
                        world.TileType[idx] = TileID.Ash;
                    }
                    else if (y < sy + Math.Max(14, dirtDepth))
                    {
                        world.TileType[idx] = TileID.Dirt;
                        if (y > sy + 2) world.WallType[idx] = WallID.DirtUnsafe;
                    }
                    else
                    {
                        world.TileType[idx] = TileID.Stone;
                        world.WallType[idx] = WallID.Stone;
                    }
                }
            }
        }

        private static void PassOceans(WorldMap world, int[] surfY, int oceanW)
        {
            int w = world.Width, h = world.Height;
            int waterLine = (int)(h * 0.28) + 2;
            for (int side = 0; side < 2; side++)
            {
                int xStart = side == 0 ? 1 : w - oceanW;
                int xEnd = side == 0 ? oceanW : w - 2;
                int borderX = side == 0 ? 0 : w - 1;
                for (int y = waterLine - 2; y < Math.Min(h - 10, waterLine + 80); y++)
                {
                    int bIdx = borderX * h + y;
                    world.Flags[bIdx] = 1;
                    world.TileType[bIdx] = TileID.Sand;
                    world.Liquid[bIdx] = 0;
                    world.LiquidType[bIdx] = 0;
                }

                for (int x = xStart; x <= xEnd; x++)
                {
                    float tShore = side == 0
                        ? Math.Clamp((x - 1f) / Math.Max(1f, oceanW - 1f), 0f, 1f)
                        : Math.Clamp((w - 2f - x) / Math.Max(1f, oceanW - 1f), 0f, 1f);
                    float depthCurve = 1f - tShore * tShore;
                    int oceanMaxDepth = w >= 3000 ? 44 : 32;
                    int sy = waterLine + 3 + (int)Math.Round(depthCurve * oceanMaxDepth);
                    if (tShore > 0.88f)
                        sy = Math.Min(sy, surfY[x]);
                    surfY[x] = sy;

                    // Carve open sky/water down to sy cleanly so no terrain humps remain inside ocean water
                    for (int y = Math.Max(4, waterLine - 24); y < sy; y++)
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

                    for (int y = sy; y < Math.Min(h - 10, sy + 34); y++)
                    {
                        int idx = x * h + y;
                        world.Flags[idx] = 1;
                        world.TileType[idx] = TileID.Sand;
                        if (y <= sy + 2)
                            world.WallType[idx] = 0;
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                    }
                }
            }
        }

        private static void PassSurfaceLakes(WorldMap world, Random rng, int[] surfY, int oceanW)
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
                int leftEdge = surfY[Math.Clamp(lx - rx - 3, oceanW + 4, w - oceanW - 5)];
                int rightEdge = surfY[Math.Clamp(lx + rx + 3, oceanW + 4, w - oceanW - 5)];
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
                        int targetBankY = Math.Min(surfY[bx], waterTop - 1);
                        for (int y = targetBankY; y <= Math.Max(surfY[bx], waterTop + 3); y++)
                        {
                            int idx = bx * h + y;
                            world.Flags[idx] = 1;
                            world.TileType[idx] = TileID.Dirt;
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                        }
                        surfY[bx] = targetBankY;
                    }
                }

                for (int dx = -rx; dx <= rx; dx++)
                {
                    int x = lx + dx;
                    if (x <= oceanW + 4 || x >= w - oceanW - 5) continue;
                    double nx = dx / (double)rx;
                    int bedY = waterTop + Math.Max(1, (int)Math.Round((1.0 - nx * nx) * maxDepth));
                    for (int y = Math.Min(surfY[x], waterTop - 6); y < bedY; y++)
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
                    for (int y = bedY; y < Math.Min(h - 10, bedY + 5); y++)
                    {
                        int idx = x * h + y;
                        world.Flags[idx] = 1;
                        world.TileType[idx] = TileID.Dirt;
                        if (y <= bedY + 2)
                            world.WallType[idx] = 0;
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                    }
                    surfY[x] = bedY;
                }
            }
        }

        private static void PassSnowBiome(WorldMap world, Random rng, int[] surfY, int rockBase, int underworldY, int dungeonSide)
        {
            int w = world.Width, h = world.Height;
            int cx = w / 2 + dungeonSide * (int)(w * 0.22);
            int halfW = Math.Max(65, (int)(w * 0.075));
            int maxY = Math.Min(underworldY - 25, rockBase + (int)(h * 0.28));

            for (int x = Math.Max(10, cx - halfW); x <= Math.Min(w - 11, cx + halfW); x++)
            {
                int edgeJitter = rng.Next(-4, 5);
                if (Math.Abs(x - cx) > halfW - 6 && rng.Next(2) == 0) continue;
                for (int y = surfY[x]; y < maxY + edgeJitter; y++)
                {
                    int idx = x * h + y;
                    if ((world.Flags[idx] & 1) == 0) continue;
                    ushort t = world.TileType[idx];
                    if (t == TileID.Dirt) world.TileType[idx] = TileID.SnowBlock;
                    else if (t == TileID.Stone) world.TileType[idx] = TileID.IceBlock;
                }
            }
        }

        private static void PassDesertBiome(WorldMap world, Random rng, int[] surfY, int rockBase, int jungleSide)
        {
            int w = world.Width, h = world.Height;
            int cx = w / 2 + jungleSide * (int)(w * 0.20);
            int halfW = Math.Max(55, (int)(w * 0.065));
            int maxY = Math.Min(h - 60, rockBase + (int)(h * 0.20));

            for (int x = Math.Max(10, cx - halfW); x <= Math.Min(w - 11, cx + halfW); x++)
            {
                float norm = Math.Abs(x - cx) / (float)halfW;
                int depth = (int)((1f - norm * norm) * (maxY - surfY[x]));
                for (int y = surfY[x]; y < surfY[x] + depth; y++)
                {
                    int idx = x * h + y;
                    if ((world.Flags[idx] & 1) == 0) continue;
                    if (y < surfY[x] + 18)
                        world.TileType[idx] = TileID.Sand;
                    else if (y < surfY[x] + 38)
                        world.TileType[idx] = TileID.HardenedSand;
                    else
                    {
                        world.TileType[idx] = TileID.Sandstone;
                        world.WallType[idx] = WallID.Sandstone;
                    }
                }
            }
        }

        private static void PassJungleBiome(WorldMap world, Random rng, int[] surfY, int rockBase, int underworldY, int jungleSide)
        {
            int w = world.Width, h = world.Height;
            int cx = w / 2 + jungleSide * (int)(w * 0.33);
            int halfW = Math.Max(75, (int)(w * 0.085));
            int maxY = Math.Min(underworldY - 20, rockBase + (int)(h * 0.35));

            for (int x = Math.Max(10, cx - halfW); x <= Math.Min(w - 11, cx + halfW); x++)
            {
                for (int y = surfY[x]; y < maxY + rng.Next(-4, 5); y++)
                {
                    int idx = x * h + y;
                    if ((world.Flags[idx] & 1) == 0) continue;
                    ushort t = world.TileType[idx];
                    if (t == TileID.Dirt || t == TileID.Stone)
                    {
                        world.TileType[idx] = TileID.Mud;
                        if (y > surfY[x] + 3) world.WallType[idx] = WallID.Jungle;
                    }
                }
            }
        }

        private static void PassEvilBiome(WorldMap world, Random rng, int[] surfY, int rockBase, bool isCrimson, int jungleSide)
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
                    for (int y = surfY[x]; y < rockBase + 35; y++)
                    {
                        int idx = x * h + y;
                        if ((world.Flags[idx] & 1) == 0) continue;
                        ushort t = world.TileType[idx];
                        if (t == TileID.Stone || t == TileID.Dirt || t == TileID.IceBlock)
                        {
                            if (y == surfY[x] && t == TileID.Dirt)
                                world.TileType[idx] = isCrimson ? TileID.CrimsonGrass : TileID.CorruptGrass;
                            else if (y > surfY[x] + 4 || t != TileID.Dirt)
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
                    int syTop = surfY[Math.Clamp(sx, 0, w - 1)];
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

        private static void PassCaves(WorldMap world, Random rng, int[] surfY, int rockBase, int underworldY, int oceanW)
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
                    for (int wy = Math.Max(0, surfY[wx] - 6); wy <= Math.Min(h - 1, surfY[wx] + 10); wy++)
                        if (world.Liquid[world.Index(wx, wy)] > 0) { hitsWater = true; break; }
                if (hitsWater) continue;
                int sy = surfY[sx] - 1;
                CarveWorm(world, rng, sx, sy, (float)(rng.NextDouble() - 0.5) * 0.6f, 0.92f, 2.4f, 95 + rng.Next(70));
            }

            int cavernWorms = Math.Max(35, (w * h) / 28000);
            for (int i = 0; i < cavernWorms; i++)
            {
                int cx = rng.Next(oceanW + 12, Math.Max(oceanW + 13, w - oceanW - 12));
                int cy = rng.Next(surfY[cx] + 12, Math.Max(surfY[cx] + 20, underworldY - 12));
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
                int py = rng.Next(rockBase + 5, Math.Max(rockBase + 15, underworldY - 25));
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
            WorldMap world, Random rng, int[] surfY, int rockBase, int underworldY,
            bool copperAlt, bool ironAlt, bool silverAlt, bool goldAlt)
        {
            int w = world.Width;
            ushort tCopper = copperAlt ? TileID.Tin : TileID.Copper;
            ushort tIron = ironAlt ? TileID.Lead : TileID.Iron;
            ushort tSilver = silverAlt ? TileID.Tungsten : TileID.Silver;
            ushort tGold = goldAlt ? TileID.Platinum : TileID.Gold;

            int scale = Math.Max(1, (w * world.Height) / (1600 * 600));
            SpawnOreLayer(world, rng, surfY, 6, underworldY - 25, tCopper, 45 * scale, 4, 8);
            SpawnOreLayer(world, rng, surfY, 18, underworldY - 20, tIron, 42 * scale, 4, 8);
            SpawnOreLayer(world, rng, surfY, rockBase - 5, underworldY - 15, tSilver, 32 * scale, 3, 7);
            SpawnOreLayer(world, rng, surfY, rockBase + 25, underworldY - 10, tGold, 26 * scale, 3, 6);
        }

        private static void SpawnOreLayer(WorldMap world, Random rng, int[] surfY, int minDepthOrY, int maxY, ushort oreTile, int count, int minSize, int maxSize)
        {
            int w = world.Width;
            for (int i = 0; i < count; i++)
            {
                int ox = rng.Next(8, w - 8);
                int minY = minDepthOrY < 100 ? surfY[ox] + minDepthOrY : minDepthOrY;
                if (minY >= maxY) continue;
                int oy = rng.Next(minY, maxY);
                PlaceOreBlob(world, rng, ox, oy, oreTile, rng.Next(minSize, maxSize + 1), replaceAshOnly: false);
            }
        }

        private static void PassHeartCrystalsAndPots(WorldMap world, Random rng, int surfBase, int underworldY)
        {
            int w = world.Width, h = world.Height;
            int heartsTarget = Math.Max(8, w / 160);
            int placedHearts = 0;
            for (int tries = 0; tries < heartsTarget * 35 && placedHearts < heartsTarget; tries++)
            {
                int x = rng.Next(20, w - 20);
                int y = rng.Next(surfBase + 35, underworldY - 15);
                if (!world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                    !world.IsActive(x, y + 1) && !world.IsActive(x + 1, y + 1) &&
                    world.Liquid[world.Index(x, y + 1)] == 0 &&
                    CanStandOnSolid(world, x, y + 2, 2))
                {
                    PlaceMultiTile(world, x, y, TileID.Heart, 2, 2, 0, 0);
                    placedHearts++;
                }
            }

            int potsTarget = Math.Max(25, w / 45);
            int placedPots = 0;
            for (int tries = 0; tries < potsTarget * 25 && placedPots < potsTarget; tries++)
            {
                int x = rng.Next(15, w - 15);
                int y = rng.Next(surfBase + 15, underworldY - 10);
                if (!world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                    !world.IsActive(x, y + 1) && !world.IsActive(x + 1, y + 1) &&
                    world.Liquid[world.Index(x, y + 1)] == 0 &&
                    CanStandOnSolid(world, x, y + 2, 2))
                {
                    PlaceMultiTile(world, x, y, TileID.Pots, 2, 2, 0, 0);
                    placedPots++;
                }
            }
        }

        private static void PassFloatingIslands(WorldMap world, Random rng, int surfBase, int oceanW)
        {
            int w = world.Width, h = world.Height;
            int islandY = Math.Max(24, (int)(surfBase * 0.42));
            int count = w >= 6000 ? 4 : (w >= 3500 ? 3 : 2);
            int usable = w - oceanW * 2;
            for (int i = 0; i < count; i++)
            {
                int cx = oceanW + (int)(usable * ((i + 0.5) / count)) + rng.Next(-40, 41);
                if (Math.Abs(cx - world.SpawnX) < 35) cx += 45;
                int cy = islandY + rng.Next(-8, 12);

                int halfW = 14 + rng.Next(5);
                for (int dx = -halfW; dx <= halfW; dx++)
                {
                    int x = cx + dx;
                    if (x < 5 || x >= w - 5) continue;
                    float norm = Math.Abs(dx) / (float)halfW;
                    int thick = Math.Max(2, (int)((1f - norm * norm) * 8f));
                    for (int dy = 0; dy < thick; dy++)
                    {
                        int y = cy + dy;
                        int idx = x * h + y;
                        world.Flags[idx] = 1;
                        if (dy == 0 && Math.Abs(dx) <= halfW - 2)
                            world.TileType[idx] = TileID.Grass;
                        else if (dy >= thick - 2)
                            world.TileType[idx] = (dy == thick - 1 && rng.Next(4) == 0) ? TileID.RainCloud : TileID.Cloud;
                        else
                            world.TileType[idx] = TileID.Dirt;
                    }
                }

                // Skyware House + Skyware Chest
                BuildHouseBox(world, cx - 5, cy - 6, 11, 6, TileID.Sunplate, WallID.DiscWall);
                int chestX = cx - 1;
                int chestY = cy - 2;
                PlaceMultiTile(world, chestX, chestY, TileID.Containers, 2, 2, 13 * 36, 0);
                var chest = world.GetOrCreateChest(chestX, chestY);
                chest.Name = "天域箱";
                int[] skyLoot = { ItemID.Starfury, ItemID.LuckyHorseshoe, ItemID.ShinyRedBalloon };
                chest.AddItem(skyLoot[i % skyLoot.Length], 1, 0, null);
                chest.AddItem(ItemID.GoldCoin, 2, 0, null);
                chest.AddItem(ItemID.HealingPotion, 3, 0, null);
            }
        }

        private static void PassDungeon(WorldMap world, Random rng, int[] surfY, int rockBase, int underworldY, int dungeonSide)
        {
            int w = world.Width, h = world.Height;
            int dx = dungeonSide < 0 ? (int)(w * 0.14) : (int)(w * 0.86);
            int sy = surfY[Math.Clamp(dx, 0, w - 1)];
            ushort[] bricks = { TileID.BlueDungeonBrick, TileID.GreenDungeonBrick, TileID.PinkDungeonBrick };
            ushort brick = bricks[rng.Next(bricks.Length)];

            // Entrance hall on surface
            BuildHouseBox(world, dx - 7, sy - 7, 15, 8, brick, WallID.BlueDungeon);

            // Descending shaft + 2 chambers
            int bottomY = Math.Min(underworldY - 25, rockBase + 95);
            for (int y = sy - 1; y <= bottomY; y++)
            {
                for (int x = dx - 4; x <= dx + 4; x++)
                {
                    int idx = x * h + y;
                    if (x == dx - 4 || x == dx + 4 || y == bottomY)
                    {
                        world.Flags[idx] = 1;
                        world.TileType[idx] = brick;
                    }
                    else
                    {
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                    }
                    world.WallType[idx] = WallID.BlueDungeon;
                }
                if (y % 6 == 0)
                {
                    for (int px = dx - 3; px <= dx + 3; px++)
                    {
                        world.SetTile(px, y, TileID.Platforms, active: true, frameX: 0, frameY: 0);
                    }
                }
            }

            // Dungeon treasure chamber at bottom
            BuildHouseBox(world, dx - 10, bottomY - 7, 21, 8, brick, WallID.BlueDungeon);
            PlaceMultiTile(world, dx - 1, bottomY - 2, TileID.Containers, 2, 2, 1 * 36, 0); // Gold chest
            var dChest = world.GetOrCreateChest(dx - 1, bottomY - 2);
            dChest.Name = "地牢宝箱";
            dChest.AddItem(ItemID.Muramasa, 1, 0, null);
            dChest.AddItem(ItemID.CobaltShield, 1, 0, null);
            dChest.AddItem(ItemID.GoldenKey, 2, 0, null);
        }

        private static void PassAetherShimmer(WorldMap world, Random rng, int rockBase, int underworldY, int jungleSide, int oceanW)
        {
            int w = world.Width, h = world.Height;
            int ax = jungleSide > 0
                ? w - oceanW - Math.Max(48, (int)(w * 0.055))
                : oceanW + Math.Max(48, (int)(w * 0.055));
            int ay = Math.Clamp(rockBase + (underworldY - rockBase) / 2, rockBase + 22, underworldY - 28);

            // Vanilla-inspired Aether dome: outer sealed Stone/Amethyst ring, walkable shore ledges, and deep glowing Shimmer pool
            int rx = w >= 3000 ? 48 : 30;
            int ry = w >= 3000 ? 20 : 14;
            for (int dx = -rx - 4; dx <= rx + 4; dx++)
            {
                for (int dy = -ry - 4; dy <= ry + 4; dy++)
                {
                    int x = ax + dx, y = ay + dy;
                    if (!world.InBounds(x, y)) continue;
                    double d = (dx * dx) / (double)(rx * rx) + (dy * dy) / (double)(ry * ry);
                    int idx = x * h + y;
                    if (d <= 1.0)
                    {
                        bool shoreLedge = dy >= 1 && dy <= 2 && Math.Abs(dx) >= rx - 7;
                        if (shoreLedge)
                        {
                            world.Flags[idx] = 1;
                            world.TileType[idx] = TileID.Stone;
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                            continue;
                        }
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                        world.WallType[idx] = WallID.Stone;
                        if (dy >= 1)
                        {
                            world.Liquid[idx] = 255;
                            world.LiquidType[idx] = 3; // Shimmer
                        }
                        else
                        {
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                        }
                    }
                    else if (d <= 1.48)
                    {
                        world.Flags[idx] = 1;
                        world.TileType[idx] = (Math.Abs(dx * 3 + dy * 5) % 11 == 0) ? TileID.AmethystGemspark : TileID.Stone;
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                    }
                }
            }
        }

        private static void PassUndergroundHouses(WorldMap world, Random rng, int surfBase, int rockBase, int underworldY, int oceanW)
        {
            int w = world.Width;
            int houseCount = Math.Max(6, w / 220);
            int[] commonLoot =
            {
                ItemID.MagicMirror, ItemID.HermesBoots, ItemID.CloudinaBottle,
                ItemID.BandofRegeneration, ItemID.Extractinator, ItemID.FlareGun
            };

            for (int i = 0; i < houseCount; i++)
            {
                int hx = rng.Next(oceanW + 30, w - oceanW - 30);
                int hy = rng.Next(surfBase + 32, Math.Max(surfBase + 45, underworldY - 22));
                BuildHouseBox(world, hx, hy, 12, 7, TileID.WoodBlock, WallID.Wood);
                world.SetTile(hx + 2, hy + 5, TileID.WorkBenches, active: true, frameX: 0, frameY: 0);
                world.SetTile(hx + 3, hy + 5, TileID.WorkBenches, active: true, frameX: 18, frameY: 0);
                world.SetTile(hx + 8, hy + 2, TileID.Torches, active: true, frameX: 0, frameY: 0);

                int cx = hx + 5;
                int cy = hy + 4;
                PlaceMultiTile(world, cx, cy, TileID.Containers, 2, 2, 1 * 36, 0); // Gold chest
                var chest = world.GetOrCreateChest(cx, cy);
                chest.Name = "地下金箱";
                chest.AddItem(commonLoot[i % commonLoot.Length], 1, 0, null);
                chest.AddItem(ItemID.Torch, rng.Next(8, 18), 0, null);
                chest.AddItem(ItemID.IronBar, rng.Next(4, 11), 0, null);
                chest.AddItem(ItemID.HealingPotion, rng.Next(2, 5), 0, null);
                chest.AddItem(ItemID.SilverCoin, rng.Next(15, 45), 0, null);
            }
        }

        private static void PassFoliageAndTrees(WorldMap world, Random rng, int[] surfY, int oceanW)
        {
            int w = world.Width, h = world.Height;
            for (int x = 3; x < w - 3; x++)
            {
                int sy = surfY[x];
                int idx = x * h + sy;
                if ((world.Flags[idx] & 1) == 0) continue;

                // Ensure natural surface 2-tile DirtUnsafe wall buffer is clean even after lakes/caves/slopes
                int wallMinY = Math.Max(5, sy - 8);
                int wallMaxY = Math.Min(h - 5, sy + 2);
                for (int wy = wallMinY; wy <= wallMaxY; wy++)
                {
                    int wIdx = x * h + wy;
                    if (world.WallType[wIdx] == WallID.DirtUnsafe)
                        world.WallType[wIdx] = 0;
                }

                ushort top = world.TileType[idx];
                if (top == TileID.Dirt)
                {
                    world.TileType[idx] = TileID.Grass;
                    top = TileID.Grass;
                }
                else if (top == TileID.Mud)
                {
                    world.TileType[idx] = TileID.JungleGrass;
                    top = TileID.JungleGrass;
                }

                // Spread surface grass along exposed step walls & diagonal water/slope corners
                if (top == TileID.Grass || top == TileID.JungleGrass || top == TileID.CorruptGrass || top == TileID.CrimsonGrass)
                {
                    ushort soilTarget = top == TileID.JungleGrass ? TileID.Mud : TileID.Dirt;
                    int stepMaxY = Math.Min(h - 5, Math.Max(sy, Math.Max(surfY[x - 1], surfY[x + 1])) + 1);
                    for (int gy = sy + 1; gy <= stepMaxY; gy++)
                    {
                        int gIdx = x * h + gy;
                        if ((world.Flags[gIdx] & 1) == 0 || world.TileType[gIdx] != soilTarget)
                            continue;
                        if (HasExposedEightNeighbor(world, x, gy))
                            world.TileType[gIdx] = top;
                    }
                }

                if (x >= oceanW && x < w - oceanW && Math.Abs(x - world.SpawnX) > 4 && world.Liquid[x * h + (sy - 1)] == 0)
                {
                    if ((top == TileID.Grass || top == TileID.JungleGrass) && x % 7 == 0 && rng.Next(10) < 6)
                    {
                        if (!world.IsActive(x, sy - 1))
                        {
                            world.SetTile(x, sy - 1, TileID.Saplings, active: true);
                            WorldEvolution.TryGrowTree(world, x, sy - 1);
                        }
                    }
                    else if (top == TileID.Grass && !world.IsActive(x, sy - 1) && rng.Next(4) == 0)
                    {
                        short fx = (short)(rng.Next(0, 8) * 18);
                        world.SetTile(x, sy - 1, TileID.Plants, active: true, frameX: fx, frameY: 0);
                    }
                }
            }
        }

        private static bool HasExposedEightNeighbor(WorldMap world, int x, int y)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx, ny = y + dy;
                    if (!world.InBounds(nx, ny)) continue;
                    if (!world.IsActive(nx, ny) || !TileRules.IsSolidForFraming(world.GetTileType(nx, ny)))
                        return true;
                    if (world.IsHalfBrick(nx, ny) || world.GetSlope(nx, ny) != 0)
                        return true;
                }
            }
            return false;
        }

        private static void PassSmoothSlopes(WorldMap world, int[] surfY)
        {
            int w = world.Width;
            for (int x = 4; x < w - 4; x++)
            {
                if (Math.Abs(x - world.SpawnX) <= 12) continue;
                int sy = surfY[x];
                if (!world.IsActive(x, sy) || world.IsActive(x, sy - 1)) continue;
                ushort t = world.GetTileType(x, sy);
                if (!TileRules.IsSolidForFraming(t)) continue;

                bool leftSolid = TileRules.IsSolid(world, x - 1, sy);
                bool rightSolid = TileRules.IsSolid(world, x + 1, sy);
                bool botSolid = TileRules.IsSolid(world, x, sy + 1);
                if (!botSolid) continue;

                if (leftSolid && !rightSolid)
                    world.SetTileShape(x, sy, halfBrick: false, slope: 1); // ◣
                else if (!leftSolid && rightSolid)
                    world.SetTileShape(x, sy, halfBrick: false, slope: 2); // ◢
            }
        }

        private static void FinalizeSpawn(WorldMap world, int[] surfY)
        {
            int sx = world.SpawnX;
            int sy = surfY[Math.Clamp(sx, 0, world.Width - 1)] - 1;
            // Ensure spawn area has safe standing floor and headroom
            for (int x = sx - 3; x <= sx + 3; x++)
            {
                for (int y = sy - 4; y <= sy; y++)
                    if (world.InBounds(x, y)) world.ClearTile(x, y);
                if (world.InBounds(x, sy + 1) && !world.IsActive(x, sy + 1))
                    world.SetTile(x, sy + 1, TileID.Grass, active: true);
            }
            world.SpawnY = sy;
        }

        private static void FrameAllTiles(WorldMap world)
        {
            int w = world.Width, h = world.Height;
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                    if (world.IsActive(x, y))
                        TileFraming.FrameTile(world, x, y);
        }

        private static void CarveWorm(WorldMap world, Random rng, float x, float y, float vx, float vy, float radius, int steps)
        {
            int w = world.Width, h = world.Height;
            for (int s = 0; s < steps; s++)
            {
                int ir = (int)Math.Ceiling(radius);
                int cx = (int)x, cy = (int)y;
                for (int dx = -ir; dx <= ir; dx++)
                {
                    for (int dy = -ir; dy <= ir; dy++)
                    {
                        if (dx * dx + dy * dy > radius * radius) continue;
                        int tx = cx + dx, ty = cy + dy;
                        if (tx <= 2 || tx >= w - 3 || ty <= 5 || ty >= h - 6) continue;
                        int idx = tx * h + ty;
                        if (world.Liquid[idx] > 0) continue; // never drain oceans or surface lakes
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                    }
                }
                x += vx;
                y += vy;
                vx = Math.Clamp(vx + (float)(rng.NextDouble() - 0.5) * 0.45f, -1.2f, 1.2f);
                vy = Math.Clamp(vy + (float)(rng.NextDouble() - 0.5) * 0.45f, -0.8f, 1.2f);
                radius = Math.Clamp(radius + (float)(rng.NextDouble() - 0.5) * 0.4f, 1.8f, 5.2f);
            }
        }

        private static void CarveDisc(WorldMap world, int cx, int cy, int rx, int ry, bool fillWater = false)
        {
            int w = world.Width, h = world.Height;
            for (int dx = -rx; dx <= rx; dx++)
            {
                for (int dy = -ry; dy <= ry; dy++)
                {
                    double d = (dx * dx) / (double)(rx * rx) + (dy * dy) / (double)(ry * ry);
                    if (d > 1.0) continue;
                    int x = cx + dx, y = cy + dy;
                    if (x <= 2 || x >= w - 3 || y <= 5 || y >= h - 6) continue;
                    int idx = x * h + y;
                    world.Flags[idx] = 0;
                    world.TileType[idx] = 0;
                    if (fillWater && dy >= 0)
                    {
                        world.Liquid[idx] = 255;
                        world.LiquidType[idx] = 0;
                    }
                }
            }
        }

        private static void PlaceOreBlob(WorldMap world, Random rng, int cx, int cy, ushort oreTile, int size, bool replaceAshOnly)
        {
            int w = world.Width, h = world.Height;
            float x = cx, y = cy;
            for (int i = 0; i < size; i++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (rng.Next(3) == 0) continue;
                        int tx = (int)x + dx, ty = (int)y + dy;
                        if (tx <= 2 || tx >= w - 3 || ty <= 10 || ty >= h - 4) continue;
                        int idx = tx * h + ty;
                        if ((world.Flags[idx] & 1) == 0) continue;
                        ushort cur = world.TileType[idx];
                        if (replaceAshOnly ? (cur == TileID.Ash) : (cur == TileID.Stone || cur == TileID.Dirt || cur == TileID.Mud || cur == TileID.IceBlock))
                            world.TileType[idx] = oreTile;
                    }
                }
                x += (float)(rng.NextDouble() * 2.0 - 1.0);
                y += (float)(rng.NextDouble() * 2.0 - 1.0);
            }
        }

        private static void BuildHouseBox(WorldMap world, int x0, int y0, int bw, int bh, ushort wallBlock, ushort backWall)
        {
            int w = world.Width, h = world.Height;
            for (int dx = 0; dx < bw; dx++)
            {
                for (int dy = 0; dy < bh; dy++)
                {
                    int x = x0 + dx, y = y0 + dy;
                    if (x <= 2 || x >= w - 3 || y <= 5 || y >= h - 6) continue;
                    int idx = x * h + y;
                    bool border = dx == 0 || dx == bw - 1 || dy == 0 || dy == bh - 1;
                    world.WallType[idx] = backWall;
                    world.Liquid[idx] = 0;
                    world.LiquidType[idx] = 0;
                    if (border)
                    {
                        bool doorHole = (dx == 0 || dx == bw - 1) && dy >= bh - 4 && dy <= bh - 2;
                        if (doorHole)
                        {
                            world.Flags[idx] = 0;
                            world.TileType[idx] = 0;
                        }
                        else
                        {
                            world.Flags[idx] = 1;
                            world.TileType[idx] = wallBlock;
                        }
                    }
                    else
                    {
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                    }
                }
            }
        }

        private static bool CanStandOnSolid(WorldMap world, int x0, int groundY, int width)
        {
            for (int dx = 0; dx < width; dx++)
            {
                if (!world.InBounds(x0 + dx, groundY) || !TileRules.IsSolid(world, x0 + dx, groundY))
                    return false;
            }
            return true;
        }

        private static void PlaceMultiTile(WorldMap world, int topLeftX, int topLeftY, ushort tileId, int tw, int th, int fxBase, int fyBase)
        {
            for (int dx = 0; dx < tw; dx++)
            {
                for (int dy = 0; dy < th; dy++)
                {
                    int x = topLeftX + dx, y = topLeftY + dy;
                    if (!world.InBounds(x, y)) continue;
                    world.SetTile(x, y, tileId, active: true, frameX: (short)(fxBase + dx * 18), frameY: (short)(fyBase + dy * 18));
                }
            }
        }

        private static int ComputeStableHash(string s)
        {
            unchecked
            {
                int hash = 23;
                for (int i = 0; i < s.Length; i++)
                    hash = hash * 31 + s[i];
                return hash;
            }
        }
    }
}
