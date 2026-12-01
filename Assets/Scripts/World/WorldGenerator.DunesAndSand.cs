using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private enum DuneWindDirection
        {
            Left = 0,
            Right = 1
        }

        private sealed class SurfaceMap
        {
            private readonly short[] _heights;
            public int X { get; }
            public int Width => _heights.Length;
            public int Top { get; }
            public int Bottom { get; }
            public double Average { get; }

            private SurfaceMap(short[] heights, int x, double worldSurface)
            {
                _heights = heights;
                X = x;
                int bottom = 0;
                int top = int.MaxValue;
                long sum = 0;
                for (int i = 0; i < heights.Length; i++)
                {
                    int h = heights[i];
                    sum += h;
                    if (h > bottom) bottom = h;
                    if (h < top) top = h;
                }
                if (bottom > worldSurface - 10.0)
                    bottom = (int)worldSurface - 10;
                Bottom = bottom;
                Top = top;
                Average = (double)sum / heights.Length;
            }

            public short this[int absoluteX] => _heights[absoluteX - X];

            // SurfaceMap.FromArea (0xb6e364) + SurfaceMap..ctor (0xb74074)
            public static SurfaceMap FromArea(WorldMap world, int startX, int width)
            {
                int maxY = world.Height / 2 + 50;
                short[] heights = new short[width];
                int endX = startX + width;

                for (int x = startX; x < endX; x++)
                {
                    int foundY = 0;
                    bool found = false;
                    if (world.Height >= 2)
                    {
                        for (int y = 50; y < maxY; y++)
                        {
                            if (world.InBounds(x, y) && world.IsActive(x, y))
                            {
                                if (IsTileCloud(world.TileType[world.Index(x, y)]))
                                {
                                    found = false;
                                }
                                else if (!found)
                                {
                                    foundY = y;
                                    found = true;
                                }
                            }
                        }
                    }
                    heights[x - startX] = (short)(found ? foundY : maxY);
                }

                return new SurfaceMap(heights, startX, world.SurfaceLayer);
            }
        }

        private sealed class DunesDescription
        {
            public GenerationArea Area { get; }
            public int AreaCenterX => Area.X + Area.Width / 2;
            public SurfaceMap Surface { get; }
            public DuneWindDirection WindDirection { get; }

            private DunesDescription(GenerationArea area, SurfaceMap surface, DuneWindDirection windDirection)
            {
                Area = area;
                Surface = surface;
                WindDirection = windDirection;
            }

            // DunesDescription.CreateFromPlacement (0xb3ed5c)
            public static DunesDescription CreateFromPlacement(WorldGenerationContext context, int originX, int originY, int width, int height)
            {
                var area = new GenerationArea(originX - width / 2, originY - height / 2, width, height);
                var surface = SurfaceMap.FromArea(context.World, area.X - 20, area.Width + 40);
                var wind = context.Random.Next(2) != 0 ? DuneWindDirection.Right : DuneWindDirection.Left;
                return new DunesDescription(area, surface, wind);
            }
        }

        private sealed class DunesBiome
        {
            private readonly double _heightScale;
            private readonly WorldGenRange _singleDunesWidth;
            private readonly Dictionary<int, (int MinTop, int MaxDepth)> _touchedColumns = new Dictionary<int, (int, int)>();

            public DunesBiome(double heightScale, WorldGenRange singleDunesWidth)
            {
                _heightScale = heightScale;
                _singleDunesWidth = singleDunesWidth;
            }

            // DunesBiome.Place (0xb3ebbc)
            public void Place(WorldGenerationContext context, int originX, int originY, GenerationStructures structures)
            {
                _touchedColumns.Clear();
                var world = context.World;
                var rng = context.Random;

                int h1 = (int)(_heightScale * rng.Next(60, 100));
                int h2 = (int)(_heightScale * rng.Next(60, 100));
                int w1 = _singleDunesWidth.GetRandom(rng, world.Width, world.Height);
                int w2 = _singleDunesWidth.GetRandom(rng, world.Width, world.Height);

                var desc1 = DunesDescription.CreateFromPlacement(context, originX - w1 / 2 + 30, originY, w1, h1);
                var desc2 = DunesDescription.CreateFromPlacement(context, originX + w2 / 2 - 30, originY, w2, h2);

                PlaceSingle(context, desc1, structures);
                PlaceSingle(context, desc2, structures);

                // Sync GenerationTerrain for all modified columns so downstream passes observe accurate ground/rock bounds.
                foreach (var kv in _touchedColumns)
                {
                    int col = kv.Key;
                    int scanStart = Math.Max(0, Math.Min(context.Terrain.GroundAt(col), kv.Value.MinTop) - 1);
                    int newGround = -1;
                    for (int y = scanStart; y < world.Height; y++)
                    {
                        if (world.IsActive(col, y))
                        {
                            newGround = y;
                            break;
                        }
                    }
                    if (newGround >= 0)
                    {
                        context.Terrain.ReplaceGround(col, newGround, Math.Min(world.Height, kv.Value.MaxDepth));
                    }
                }
            }

            // DunesBiome.PlaceSingle (0xb3eedc)
            private void PlaceSingle(WorldGenerationContext context, DunesDescription desc, GenerationStructures structures)
            {
                var rng = context.Random;
                int hills = rng.Next(3) + 7;
                int hillWidth = (int)(2.0 / (hills + 1) * desc.Area.Width);
                int stepOffset = (2 * hillWidth) / 5; // ARM64 smull div by 5 = (int)(hillWidth * 2 * 0.4)

                for (int i = 0; i < hills; i++)
                {
                    int cx = (int)((double)i / (hills + 1) * desc.Area.Width + desc.Area.X) + stepOffset + rng.Next(-5, 6);
                    double scale = (1.0 - Math.Abs((double)i / (hills - 1) - 0.5) * 2.0) * 0.3 + 0.2;
                    scale *= _heightScale;
                    PlaceHill(context, cx - hillWidth / 2, cx + hillWidth / 2, scale, desc);
                }

                int extra = rng.Next(2) + 1;
                for (int i = 0; i < extra; i++)
                {
                    int cx = desc.AreaCenterX + rng.Next(-10, 11);
                    PlaceHill(context, cx - desc.Area.Width / 4, cx + desc.Area.Width / 4, 0.8 * _heightScale, desc);
                }

                structures.AddStructure(desc.Area, 20);
            }

            // DunesBiome.PlaceHill (0xb3f1bc)
            private void PlaceHill(WorldGenerationContext context, int startX, int endX, double scale, DunesDescription desc)
            {
                int p1X = startX;
                int p1Y = desc.Surface[startX];
                int p2X = endX;
                int p2Y = desc.Surface[endX];

                int peakX = (startX + endX) / 2;
                int peakY = (p1Y + p2Y) / 2 - (int)(scale * 35.0);

                int shift = context.Random.Next((p2X - peakX) / 16, (p2X - peakX) / 4 + 1);
                if (desc.WindDirection == DuneWindDirection.Left)
                    shift = -shift;
                peakX += shift;

                int anchorX = 0;
                int anchorY = (int)(scale * 12.0);
                int negAnchorX = -anchorX / 2;
                int negAnchorY = -anchorY / 2;

                if (desc.WindDirection == DuneWindDirection.Left)
                {
                    PlaceCurvedLine(context, p1X, p1Y, peakX, peakY, anchorX, anchorY, desc);
                    PlaceCurvedLine(context, peakX, peakY, p2X, p2Y, negAnchorX, negAnchorY, desc);
                }
                else
                {
                    PlaceCurvedLine(context, p1X, p1Y, peakX, peakY, negAnchorX, negAnchorY, desc);
                    PlaceCurvedLine(context, peakX, peakY, p2X, p2Y, anchorX, anchorY, desc);
                }
            }

            // DunesBiome.PlaceCurvedLine (0xb3f464)
            private void PlaceCurvedLine(
                WorldGenerationContext context,
                int startX, int startY,
                int endX, int endY,
                int anchorX, int anchorY,
                DunesDescription desc)
            {
                var world = context.World;
                double p1x = startX;
                double p1y = startY;
                double p2x = endX;
                double p2y = endY;

                double ctrlX = (startX + endX) / 2 + anchorX;
                double ctrlY = (startY + endY) / 2 + anchorY;

                double step = 0.5 / (endX - startX);
                int prevX = -1;
                int prevY = -1;

                for (double t = 0.0; t <= 1.0; t += step)
                {
                    double a1x = p1x + (ctrlX - p1x) * t;
                    double a1y = p1y + (ctrlY - p1y) * t;
                    double a2x = ctrlX + (p2x - ctrlX) * t;
                    double a2y = ctrlY + (p2y - ctrlY) * t;

                    int ptX = (int)(a1x + (a2x - a1x) * t);
                    int ptY = (int)(a1y + (a2y - a1y) * t);

                    if (ptX == prevX && ptY == prevY)
                        continue;
                    prevX = ptX;
                    prevY = ptY;

                    int radicand = desc.Area.Width / 2 - Math.Abs(ptX - desc.AreaCenterX);
                    int depthDelta = radicand <= 0 ? 0 : (int)(Math.Sqrt(radicand) * 3.0);
                    int maxDepth = desc.Surface[ptX] + depthDelta;

                    for (int y = ptY - 10; y < ptY; y++)
                    {
                        if (world.InBounds(ptX, y) && world.IsActive(ptX, y) && world.GetTileType(ptX, y) != TileID.Sand)
                        {
                            ClearTileEverything(world, ptX, y);
                        }
                    }

                    for (int y = ptY; y < maxDepth; y++)
                    {
                        ResetTileToType(world, ptX, y, TileID.Sand);
                    }

                    if ((uint)ptX < (uint)world.Width)
                    {
                        int topRecord = Math.Min(ptY - 10, ptY);
                        if (_touchedColumns.TryGetValue(ptX, out var existing))
                        {
                            _touchedColumns[ptX] = (Math.Min(existing.MinTop, topRecord), Math.Max(existing.MaxDepth, maxDepth));
                        }
                        else
                        {
                            _touchedColumns[ptX] = (topRecord, maxDepth);
                        }
                    }
                }
            }
        }

        // DungeonCrawler.SetupDungeonGenVarVariables (0xac9fe4), CreatePotentialDungeonBounds (0xae2594),
        // GetCurrentDungeonStyle (0xad189c), MakeDungeon_GetEntranceSettings (0xacacf0)
        private static void SetupDungeonGenVarVariables(WorldGenerationContext context, DungeonGenVars genVars, GenerationRandom rng)
        {
            var world = context.World;
            int colorIdx = rng.Next(3);
            genVars.DungeonColor = colorIdx;
            switch (colorIdx)
            {
                case 0: // Blue
                    genVars.BrickTileType = TileID.BlueDungeonBrick;
                    genVars.BrickWallType = WallID.BlueDungeonUnsafe;
                    genVars.BrickCrackedTileType = TileID.CrackedBlueDungeonBrick;
                    genVars.WindowGlassWallType = WallID.GreenStainedGlass;
                    genVars.WindowClosedGlassWallType = WallID.PinkDungeonSlabUnsafe;
                    genVars.WindowEdgeWallType = WallID.GreenDungeonUnsafe;
                    genVars.WindowPlatformItemTypes = new[] { 1386 };
                    break;
                case 1: // Green
                    genVars.BrickTileType = TileID.GreenDungeonBrick;
                    genVars.BrickWallType = WallID.GreenDungeonUnsafe;
                    genVars.BrickCrackedTileType = TileID.CrackedGreenDungeonBrick;
                    genVars.WindowGlassWallType = WallID.RedStainedGlass;
                    genVars.WindowClosedGlassWallType = WallID.BlueDungeonSlabUnsafe;
                    genVars.WindowEdgeWallType = WallID.PinkDungeonUnsafe;
                    genVars.WindowPlatformItemTypes = new[] { 1385 };
                    break;
                default: // 2: Pink
                    genVars.BrickTileType = TileID.PinkDungeonBrick;
                    genVars.BrickWallType = WallID.PinkDungeonUnsafe;
                    genVars.BrickCrackedTileType = TileID.CrackedPinkDungeonBrick;
                    genVars.WindowGlassWallType = WallID.BlueStainedGlass;
                    genVars.WindowClosedGlassWallType = WallID.GreenDungeonSlabUnsafe;
                    genVars.WindowEdgeWallType = WallID.BlueDungeonUnsafe;
                    genVars.WindowPlatformItemTypes = new[] { 1384 };
                    break;
            }

            CreatePotentialDungeonBounds(context, genVars, 0.1f, 0.05f, genVars.DungeonSide == -1);
            var style = GetCurrentDungeonStyle(genVars);
            genVars.DungeonStyle = style;
            genVars.DungeonGenerationStyles.Clear();
            genVars.DungeonGenerationStyles.Add(style);

            int entranceType = 0;
            for (int k = 0; k < 50; k++)
            {
                int r1 = rng.Next(3);
                int r2 = rng.Next(3);
                entranceType = r2 == 0 ? 2 : (r1 == 0 ? 1 : 0);
                if (!context.SurfaceIsInSpaceSecretSeed || r2 != 0)
                    break;
            }

            bool bury = entranceType == 1 || entranceType == 2;
            genVars.PreGenDungeonEntranceSettings = new PreGenDungeonEntranceSettings
            {
                EntranceType = entranceType,
                StyleData = style,
                BuryEntrance = bury,
                BuriedEntranceYOffset = (bury ? 20 : 0) + (context.DualDungeonsSecretSeed ? 30 : 0),
                BuriedEntranceSandDugoutYOffset = context.DualDungeonsSecretSeed ? -30 : 0,
                RoughHeight = entranceType == 1 ? 55 : (entranceType == 2 ? 120 : 40),
                RandomSeed = rng.Next()
            };
        }

        private static void CreatePotentialDungeonBounds(
            WorldGenerationContext context,
            DungeonGenVars genVars,
            double leftScreenPercent,
            double rightScreenPercent,
            bool leftSide)
        {
            var world = context.World;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;
            int underworldLayer = maxTilesY - 200;

            double topPercent = (world.SurfaceLayer + 10.0) / maxTilesY;
            double bottomPercent = (underworldLayer - 10.0) / maxTilesY;

            int left = leftSide ? (int)(0.5 * leftScreenPercent * maxTilesX) : (int)((leftScreenPercent * 0.5 + 0.5) * maxTilesX);
            int right = leftSide ? (int)((0.5 - 0.5 * leftScreenPercent) * maxTilesX) : maxTilesX - (int)(rightScreenPercent * maxTilesX);
            int top = (int)(topPercent * maxTilesY);
            int bottom = (int)(bottomPercent * maxTilesY);

            genVars.OuterPotentialDungeonBounds.SetBounds(left, top, right, bottom);
            genVars.InnerPotentialDungeonBounds.SetBounds(left + 10, top + 10, right - 10, bottom - 10);
        }

        private static DungeonGenerationStyleData GetCurrentDungeonStyle(DungeonGenVars genVars)
        {
            return new DungeonGenerationStyleData
            {
                Style = 0,
                UnbreakableWallProgressionTier = 3,
                BrickTileType = genVars.BrickTileType,
                BrickWallType = genVars.BrickWallType,
                BrickCrackedTileType = genVars.BrickCrackedTileType,
                WindowGlassWallType = genVars.WindowGlassWallType,
                WindowClosedGlassWallType = genVars.WindowClosedGlassWallType,
                WindowEdgeWallType = genVars.WindowEdgeWallType,
                WindowPlatformItemTypes = genVars.WindowPlatformItemTypes,
                PitTrapTileType = genVars.BrickWallType,
                LiquidType = -1,
                LockedBiomeChestType = -1,
                LockedBiomeChestStyle = -1,
                BiomeChestItemType = -1,
                BiomeChestLootItemType = -1,
                EdgeDither = false,
                BiomeRoomType = 6
            };
        }

        // WorldGen.RandomWorldPoint (0x1797cb8)
        private static (int X, int Y) RandomWorldPoint(WorldGenerationContext context, int top, int right, int bottom, int left)
        {
            var world = context.World;
            var rng = context.Random;
            int x = rng.Next(left, world.Width - right);
            int y = rng.Next(top, world.Height - bottom);
            return (x, y);
        }

        // Stage 004: DunesAndPyramidLocations (<>c.<AddPasses>b__306_1 @ 0x1919c08)
        private static void PassDunesAndPyramidLocations(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;

            SetupDungeonGenVarVariables(context, context.CurrentDungeonGenVars, rng);
            if (context.DualDungeonsSecretSeed)
            {
                context.CurrentDungeon = 1;
                SetupDungeonGenVarVariables(context, context.CurrentDungeonGenVars, rng);
                context.CurrentDungeon = 0;
            }

            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed)
                return;

            int count = context.DunesPassCountRange.GetRandom(rng, world.Width, world.Height);
            double pyramidChance = context.DunesChanceOfPyramid;
            if (context.DrunkWorldGen || context.SurfaceIsDesertSecretSeed)
                pyramidChance = 1.0;

            context.PyrX = new int[count + 3];
            context.PyrY = new int[count + 3];
            context.NumPyr = 0;

            if (count < 1)
                return;

            var dunesBiome = new DunesBiome(context.DunesBiomeHeightScale, context.DunesBiomeSingleWidthRange);
            int minJungleDist = (int)((world.Width / 4200.0) * 600.0);

            for (int i = 0; i < count; i++)
            {
                int attempts = 1;
                int ptX, ptY;
                while (true)
                {
                    (ptX, ptY) = RandomWorldPoint(context, 0, 500, 0, 500);
                    bool nearJungle = Math.Abs(ptX - context.JungleOriginX) < minJungleDist && attempts < world.Width;
                    bool nearSpawn = Math.Abs(ptX - world.Width / 2) < 300;
                    bool nearSnow = ptX > context.SnowOriginLeft - 300 && ptX < context.SnowOriginRight + 300 && attempts < world.Width * 2;
                    attempts++;
                    if (!nearJungle && !nearSpawn && !nearSnow)
                        break;
                }

                dunesBiome.Place(context, ptX, ptY, context.Structures);

                if (rng.NextDouble() <= pyramidChance)
                {
                    int px = rng.Next(ptX - 200, ptX + 200);
                    int py = 20;
                    while (py - 20 < world.Height)
                    {
                        if (world.InBounds(px, py - 20) && world.IsActive(px, py - 20))
                        {
                            context.PyrX[context.NumPyr] = px;
                            context.PyrY[context.NumPyr] = py;
                            context.NumPyr++;
                            break;
                        }
                        py++;
                    }
                }
            }
        }

        // Stage 005: OceanSand (<>c.<AddPasses>b__306_2 @ 0x191a550)
        private static void PassOceanSand(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            var terrain = context.Terrain;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            if (context.PyrX == null)
            {
                context.PyrX = new int[3];
                context.PyrY = new int[3];
            }

            for (int k = 0; k < 3; k++)
            {
                int x;
                do
                {
                    x = rng.Next(maxTilesX);
                } while (x > 0.4 * maxTilesX && x < 0.6 * maxTilesX);

                int depth = rng.Next(35, 90);
                if (k == 1)
                {
                    depth += (int)((maxTilesX / 4200.0) * rng.Next(20, 40));
                }
                bool flag1 = rng.Next(3) == 0;
                int width = rng.Next(35, 90);
                bool flag2 = rng.Next(3) == 0;

                int endX = x + ((width << (flag2 ? 1 : 0)) << (k == 1 ? 1 : 0));
                if (endX > maxTilesX) endX = maxTilesX;

                int startX;
                if (k == 2)
                {
                    startX = context.RightBeachStart;
                    endX = maxTilesX;
                }
                else if (k == 0)
                {
                    startX = 0;
                    endX = context.LeftBeachEnd;
                }
                else
                {
                    // k == 1 consumes RNG above, then skips sand placement (0x191ab6c -> 0x191b0a0).
                    continue;
                }

                int baseY = rng.Next(50, 100);
                if (endX - startX <= 0)
                    continue;

                int midX = (startX + endX) / 2;
                int distFromStart = 0;
                int remainingRight = endX - startX;
                double oceanSurfaceCap = (world.SurfaceLayer + world.RockLayer) * 0.5;

                for (int col = startX; col < endX; col++, remainingRight--, distFromStart++)
                {
                    if (rng.Next(2) == 0)
                    {
                        baseY = Math.Clamp(baseY + rng.Next(-1, 2), 50, 200);
                    }

                    int y = 0;
                    while (y < oceanSurfaceCap && y < maxTilesY)
                    {
                        if (world.IsActive(col, y))
                            break;
                        y++;
                    }

                    if (col == midX && rng.Next(6) == 0)
                    {
                        if (context.NumPyr < context.PyrX.Length)
                        {
                            context.PyrX[context.NumPyr] = midX;
                            context.PyrY[context.NumPyr] = y;
                            context.NumPyr++;
                        }
                    }

                    int minBound = Math.Min(Math.Min(baseY, remainingRight), distFromStart);
                    int maxDepth = minBound + rng.Next(5) + y;
                    for (int row = y; row < maxDepth; row++)
                    {
                        if (col > startX + rng.Next(5) && col < endX - rng.Next(5))
                        {
                            if (world.InBounds(col, row))
                                world.TileType[world.Index(col, row)] = TileID.Sand;
                        }
                    }

                    int clampedRockCover = Math.Min(maxTilesY, maxDepth);
                    if (clampedRockCover > terrain.RockAt(col))
                    {
                        terrain.ReplaceGround(col, terrain.GroundAt(col), clampedRockCover);
                    }
                }
            }
        }

        // Stage 006: SandPatches (<>c.<AddPasses>b__306_3 @ 0x191b0e4)
        private static void PassSandPatches(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            int count = (int)(maxTilesX * 0.013);
            if (context.RemixWorldGen)
                count /= 4;

            int surfaceY = (int)world.SurfaceLayer;
            int rockY = Math.Max(surfaceY + 1, (int)world.RockLayer);

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(0, maxTilesX);
                int y = rng.Next(surfaceY, rockY);
                if (context.RemixWorldGen)
                {
                    int remixMin = (int)world.RockLayer - 100;
                    int remixMax = Math.Max(remixMin + 1, maxTilesY - 350);
                    y = rng.Next(remixMin, remixMax);
                }
                else
                {
                    while (x > 0.46 * maxTilesX && x < 0.54 * maxTilesX && y < world.SurfaceLayer + 150.0)
                    {
                        x = rng.Next(0, maxTilesX);
                        y = rng.Next(surfaceY, rockY);
                    }
                }

                int strength = rng.Next(15, 70);
                int steps = rng.Next(20, 130);
                TileRunner(context, x, y, strength, steps, TileID.Sand,
                    addTile: false, speedX: 0.0, speedY: 0.0, noYChange: false, overRide: true, ignoreTileType: -1);
            }
        }

        // Stage 007: Tunnels (<>c.<AddPasses>b__306_4 @ 0x191b6b8)
        private static void PassTunnels(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed || context.SurfaceIsDesertSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            int count = (int)(maxTilesX * 0.0015);
            if (context.RemixWorldGen)
                count = (int)(count * 1.5);

            for (int k = 0; k < count; k++)
            {
                if (context.NumTunnels >= context.MaxTunnels - 1)
                    break;

                int[] arrayX = new int[10];
                int[] arrayY = new int[10];
                int x = rng.Next(450, Math.Max(451, maxTilesX - 450));

                if (!context.RemixWorldGen)
                {
                    if (context.TenthAnniversaryWorldGen)
                    {
                        x = rng.Next((int)(0.2 * maxTilesX), (int)(0.8 * maxTilesX));
                    }
                    else
                    {
                        while (x > 0.4 * maxTilesX && x < 0.6 * maxTilesX)
                        {
                            x = rng.Next(450, Math.Max(451, maxTilesX - 450));
                        }
                    }
                }

                int step = 0;
                int y = 0; // Initialized once outside the 10-step walk (matches 0x191bc50).
                bool sandHit = false;
                while (true)
                {
                    x %= maxTilesX;
                    while (y < maxTilesY)
                    {
                        if (world.IsActive(x, y))
                            break;
                        y++;
                    }
                    if (y < maxTilesY && world.GetTileType(x, y) == TileID.Sand)
                        sandHit = true;

                    arrayX[step] = x;
                    arrayY[step] = y - rng.Next(11, 16);
                    x += rng.Next(5, 11);
                    step++;
                    if (step == 10)
                    {
                        if (!sandHit)
                            break;
                        step = 0;
                        sandHit = false;
                    }
                }

                context.TunnelX[context.NumTunnels] = arrayX[5];
                context.NumTunnels++;

                for (int m = 0; m < 10; m++)
                {
                    int tx = arrayX[m];
                    int ty = arrayY[m];
                    TileRunner(context, tx, ty, rng.Next(5, 8), rng.Next(6, 9),
                        TileID.Dirt, addTile: true, speedX: -2.0, speedY: -0.3, noYChange: false, overRide: true, ignoreTileType: -1);
                    TileRunner(context, tx, ty, rng.Next(5, 8), rng.Next(6, 9),
                        TileID.Dirt, addTile: true, speedX: 2.0, speedY: -0.3, noYChange: false, overRide: true, ignoreTileType: -1);
                }
            }
        }
    }
}
