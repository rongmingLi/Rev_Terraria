using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // Pass 105: MicroBiomes (0x1982314) — Minecart Tracks, Enchanted Sword Shrines, Dead Man's Chests
        private static void GenerateVanillaMicroBiomes(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            GenerateMicroBiomeMinecartTracks(context);
            GenerateMicroBiomeSwordShrines(context);
            if (!context.NoTrapsWorldGen)
                GenerateMicroBiomeDeadMansChests(context);
        }

        private static void ClearSeveredVerticalPlantsAbove(WorldMap world, int x, int startY)
        {
            for (int y = startY; y >= 5; y--)
            {
                if (!world.InBounds(x, y) || !world.IsActive(x, y))
                    break;
                ushort t = world.GetTileType(x, y);
                bool isVerticalPlant = t is TileID.MushroomTrees or TileID.Trees or TileID.PalmTree or
                    TileID.Cactus or TileID.Bamboo or TileID.VanityTreeSakura or TileID.VanityTreeYellowWillow or
                    TileID.TreeAsh or TileID.Plants or TileID.CorruptPlants or TileID.CrimsonPlants or
                    TileID.JunglePlants or TileID.MushroomPlants or TileID.HallowedPlants or
                    TileID.Plants2 or TileID.JunglePlants2 or TileID.HallowedPlants2 ||
                    (t >= TileID.TreeTopaz && t <= TileID.TreeAmber);
                if (!isVerticalPlant)
                    break;
                world.ClearTile(x, y);
            }
        }

        private static bool IsMicroBiomeTileProtected(WorldGenerationContext context, int x, int y)
        {
            var world = context.World;
            if (!world.InWorld(x, y, 12)) return true;
            ushort w = world.GetWallType(x, y);
            if (IsDungeonWall(w) || w == WallID.LihzahrdBrickUnsafe || w == WallID.HiveUnsafe)
                return true;
            if (world.IsActive(x, y))
            {
                ushort t = world.GetTileType(x, y);
                if (IsDungeonBrick(t) || t == TileID.LihzahrdBrick || t == TileID.Hive ||
                    t == TileID.Containers || t == TileID.Containers2 || t == TileID.DemonAltar ||
                    t == TileID.LihzahrdAltar || t == TileID.Heart || t == TileID.ClosedDoor ||
                    t == TileID.OpenDoor || t == TileID.MinecartTrack || t == TileID.LargePiles2)
                    return true;
            }
            return false;
        }

        // 1. Underground Minecart Tracks (aligned with vanilla Terraria.GameContent.Generation.TrackGenerator)
        private const int TrackPlayerHeight = 6; // Vanilla TrackGenerator.playerHeight = 6

        private enum TrackPlacementState { Available, Obstructed, Invalid }
        private enum TrackMode { Normal, Tunnel }

        private struct TrackNode
        {
            public int X;
            public int Y;
            public int Slope; // -1 = Up, 0 = Straight, +1 = Down
            public TrackMode Mode;
        }

        private static bool IsTrackInvalidWall(ushort w)
        {
            if (w == 0) return false;
            if (IsDungeonWall(w)) return true;
            // Vanilla TrackGenerator blocks micro-biomes/structures (Dungeon, Temple, Glowing Mushroom, Hive, Spider,
            // Granite, Marble, Cabins, Living Trees) while ALLOWING Underground Snow, Jungle, and Underground Desert!
            return w is WallID.LihzahrdBrickUnsafe or WallID.MushroomUnsafe or WallID.Mushroom or WallID.HiveUnsafe or
                WallID.SpiderUnsafe or WallID.GraniteUnsafe or WallID.MarbleUnsafe or
                WallID.Wood or WallID.Planked or WallID.BorealWood or WallID.RichMaogany or
                WallID.GraniteBlock or WallID.MarbleBlock or WallID.LivingWoodUnsafe or WallID.SandstoneBrick or
                WallID.ObsidianBrickUnsafe or WallID.HellstoneBrickUnsafe or WallID.FlowerUnsafe;
        }

        private static bool IsTrackInvalidTile(ushort t)
        {
            if (IsDungeonBrick(t)) return true;
            return t is TileID.LihzahrdBrick or TileID.Hive or TileID.HoneyBlock or TileID.CrispyHoneyBlock or
                TileID.MushroomGrass or TileID.MushroomTrees or TileID.MushroomPlants or TileID.MushroomBlock or
                TileID.Granite or TileID.Marble or TileID.GraniteBlock or TileID.MarbleBlock or
                TileID.BorealWood or TileID.RichMahogany or TileID.SandstoneBrick or
                TileID.WoodenBeam or TileID.BorealBeam or TileID.RichMahoganyBeam or
                TileID.GraniteColumn or TileID.MarbleColumn or TileID.SandstoneColumn or TileID.MushroomBeam or
                TileID.Sand or TileID.Ebonsand or TileID.Crimsand or
                TileID.Pearlsand or TileID.Silt or TileID.Slush or
                TileID.Containers or TileID.Containers2 or TileID.DemonAltar or TileID.LihzahrdAltar or
                TileID.Heart or TileID.ClosedDoor or TileID.OpenDoor or TileID.Platforms or
                TileID.WoodBlock or TileID.LivingWood or TileID.MinecartTrack or TileID.Spikes or
                TileID.WoodenSpikes or TileID.Traps or TileID.Boulder or TileID.Cobweb or
                TileID.LargePiles2 or TileID.ObsidianBrick or TileID.HellstoneBrick;
        }

        private static bool IsTrackLocationInvalid(WorldGenerationContext context, int x, int y, int minX, int maxX, int minY, int maxY)
        {
            var world = context.World;
            if (!world.InWorld(x, y, 20) || x < minX || x > maxX || y < minY || y > maxY)
                return true;

            // Never break out above natural surface terrain
            int surfaceY = context.Terrain != null ? context.Terrain.GroundAt(x) : context.WorldSurface;
            if (y < surfaceY + 10)
                return true;

            if (IsTrackInvalidWall(world.GetWallType(x, y)))
                return true;

            // Keep minecart tracks clear of open Glowing Mushroom cavern interiors (even when wall == 0)
            for (int m = 0; m < context.NumMushroomBiomes; m++)
            {
                var mp = context.MushroomBiomesPosition[m];
                int mdx = x - mp.X;
                int mdy = y - mp.Y;
                if (mdx * mdx + mdy * mdy * 4 < 68 * 68)
                    return true;
            }

            if (world.IsActive(x, y) && IsTrackInvalidTile(world.GetTileType(x, y)))
                return true;

            int idx = world.Index(x, y);
            if (world.Liquid[idx] > 0 && (world.LiquidType[idx] != 0 || world.Liquid[idx] >= 160))
                return true;

            return false;
        }

        private static TrackPlacementState CalculateTrackState(WorldGenerationContext context, int x, int y, int minX, int maxX, int minY, int maxY)
        {
            var world = context.World;
            if (context.Structures.IntersectsAnyProtected(x - 1, y - TrackPlayerHeight - 1, 3, TrackPlayerHeight + 3))
                return TrackPlacementState.Invalid;

            // Vanilla IsMinecartTrack clearance: keep vertical separation from existing tracks
            for (int sy = y - 10; sy <= y + 10; sy++)
            {
                if (world.InBounds(x, sy) && world.IsActive(x, sy) && world.GetTileType(x, sy) == TileID.MinecartTrack)
                    return TrackPlacementState.Invalid;
            }

            bool obstructed = false;
            for (int dy = -TrackPlayerHeight - 1; dy <= 1; dy++)
            {
                int yy = y + dy;
                if (IsTrackLocationInvalid(context, x, yy, minX, maxX, minY, maxY))
                    return TrackPlacementState.Invalid;

                if (dy >= -TrackPlayerHeight && dy <= 0 &&
                    world.IsActive(x, yy) && TileRules.IsSolidForFraming(world.GetTileType(x, yy)))
                {
                    obstructed = true;
                }
            }

            return obstructed ? TrackPlacementState.Obstructed : TrackPlacementState.Available;
        }

        private static bool CanTrackSlopesTouch(int a, int b) => a == b || a == 0 || b == 0;

        private static bool TryFindSuitableTrackOrigin(WorldGenerationContext context, ref int x, ref int y, int minX, int maxX, int minY, int maxY)
        {
            // Vanilla FindSuitableOrigin: probe nearby column for an open cavern headroom of playerHeight (6)
            if (CalculateTrackState(context, x, y, minX, maxX, minY, maxY) == TrackPlacementState.Available)
                return true;

            for (int dy = 1; dy <= 24; dy++)
            {
                if (y + dy <= maxY && CalculateTrackState(context, x, y + dy, minX, maxX, minY, maxY) == TrackPlacementState.Available)
                {
                    y += dy;
                    return true;
                }
                if (y - dy >= minY && CalculateTrackState(context, x, y - dy, minX, maxX, minY, maxY) == TrackPlacementState.Available)
                {
                    y -= dy;
                    return true;
                }
            }
            return false;
        }

        private static bool TryRewriteTrackHistoryToAvoid(
            WorldGenerationContext context,
            List<TrackNode> history,
            int dir,
            int minX,
            int maxX,
            int minY,
            int maxY,
            int lookback)
        {
            int startIdx = Math.Max(1, history.Count - lookback);
            int[] candidateSlopes = { -1, 1 };
            int midY = (minY + maxY) / 2;
            if (history[history.Count - 1].Y < midY)
            {
                candidateSlopes[0] = 1;
                candidateSlopes[1] = -1;
            }

            foreach (int slope in candidateSlopes)
            {
                if (startIdx > 0 && !CanTrackSlopesTouch(history[startIdx - 1].Slope, slope))
                    continue;

                var rewritten = new List<TrackNode>(history.Count - startIdx + 2);
                int rx = history[startIdx - 1].X;
                int ry = history[startIdx - 1].Y;
                bool valid = true;

                int totalSteps = (history.Count - startIdx) + 2;
                for (int s = 0; s < totalSteps; s++)
                {
                    rx += dir;
                    ry += slope;
                    var st = CalculateTrackState(context, rx, ry, minX, maxX, minY, maxY);
                    if (st == TrackPlacementState.Invalid)
                    {
                        valid = false;
                        break;
                    }
                    rewritten.Add(new TrackNode
                    {
                        X = rx,
                        Y = ry,
                        Slope = slope,
                        Mode = st == TrackPlacementState.Obstructed ? TrackMode.Tunnel : TrackMode.Normal
                    });
                }

                if (valid && rewritten.Count > 0 && rewritten[rewritten.Count - 1].Mode == TrackMode.Normal)
                {
                    history.RemoveRange(startIdx, history.Count - startIdx);
                    history.AddRange(rewritten);
                    return true;
                }
            }

            return false;
        }

        private static bool TryCreateTrackTunnel(
            WorldGenerationContext context,
            List<TrackNode> history,
            int dir,
            int minX,
            int maxX,
            int minY,
            int maxY,
            int maxLength,
            int maxTunnelSpan)
        {
            var last = history[history.Count - 1];
            int slope = last.Slope;
            if (slope != 0 && history.Count >= 2 && history[history.Count - 2].Slope == slope)
                slope = 0;

            var tunnel = new List<TrackNode>(maxTunnelSpan);
            int tx = last.X;
            int ty = last.Y;

            for (int step = 0; step < maxTunnelSpan && history.Count + tunnel.Count < maxLength; step++)
            {
                tx += dir;
                ty += slope;
                var st = CalculateTrackState(context, tx, ty, minX, maxX, minY, maxY);
                if (st == TrackPlacementState.Invalid)
                    return false;

                tunnel.Add(new TrackNode
                {
                    X = tx,
                    Y = ty,
                    Slope = slope,
                    Mode = st == TrackPlacementState.Obstructed ? TrackMode.Tunnel : TrackMode.Normal
                });

                if (st == TrackPlacementState.Available)
                {
                    history.AddRange(tunnel);
                    return true;
                }
            }

            return false;
        }

        private static void SmoothTrackHistory(WorldGenerationContext context, List<TrackNode> history, int minX, int maxX, int minY, int maxY)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                bool changed = false;

                // 1. Flatten single-tile spikes: (Y, Y±1, Y) -> (Y, Y, Y)
                for (int i = 1; i < history.Count - 1; i++)
                {
                    if (history[i - 1].Y == history[i + 1].Y && history[i].Y != history[i - 1].Y)
                    {
                        int flatY = history[i - 1].Y;
                        var st = CalculateTrackState(context, history[i].X, flatY, minX, maxX, minY, maxY);
                        if (st != TrackPlacementState.Invalid)
                        {
                            var node = history[i];
                            node.Y = flatY;
                            node.Mode = st == TrackPlacementState.Obstructed ? TrackMode.Tunnel : TrackMode.Normal;
                            history[i] = node;
                            changed = true;
                        }
                    }
                }

                // 2. Flatten short 2-tile kinks: (Y, Y±1, Y±1, Y) -> (Y, Y, Y, Y)
                for (int i = 1; i < history.Count - 2; i++)
                {
                    if (history[i - 1].Y == history[i + 2].Y &&
                        history[i].Y == history[i + 1].Y &&
                        history[i].Y != history[i - 1].Y)
                    {
                        int flatY = history[i - 1].Y;
                        var st1 = CalculateTrackState(context, history[i].X, flatY, minX, maxX, minY, maxY);
                        var st2 = CalculateTrackState(context, history[i + 1].X, flatY, minX, maxX, minY, maxY);
                        if (st1 != TrackPlacementState.Invalid && st2 != TrackPlacementState.Invalid)
                        {
                            var n1 = history[i];
                            n1.Y = flatY;
                            n1.Mode = st1 == TrackPlacementState.Obstructed ? TrackMode.Tunnel : TrackMode.Normal;
                            history[i] = n1;

                            var n2 = history[i + 1];
                            n2.Y = flatY;
                            n2.Mode = st2 == TrackPlacementState.Obstructed ? TrackMode.Tunnel : TrackMode.Normal;
                            history[i + 1] = n2;
                            changed = true;
                        }
                    }
                }

                if (!changed) break;
            }

            // Recompute per-node slopes after smoothing so tunnel headroom & framing stay exact
            for (int i = 1; i < history.Count; i++)
            {
                var node = history[i];
                node.Slope = Math.Clamp(node.Y - history[i - 1].Y, -1, 1);
                history[i] = node;
            }
        }

        private static bool TryPlaceSingleTrack(
            WorldGenerationContext context,
            int originX,
            int originY,
            int minLength,
            int maxLength,
            int minX,
            int maxX,
            int minY,
            int maxY)
        {
            var world = context.World;
            var rng = context.Random;

            if (!TryFindSuitableTrackOrigin(context, ref originX, ref originY, minX, maxX, minY, maxY))
                return false;

            int dir = rng.Next(2) == 0 ? 1 : -1;
            int targetMaxLen = rng.Next(minLength, maxLength + 1);
            var history = new List<TrackNode>(targetMaxLen)
            {
                new TrackNode { X = originX, Y = originY, Slope = 0, Mode = TrackMode.Normal }
            };

            int maxTunnelSpan = targetMaxLen >= 350 ? 96 : 56;
            int preferredSlope = 0;
            int slopeCooldown = rng.Next(12, 26);

            while (history.Count < targetMaxLen)
            {
                var cur = history[history.Count - 1];
                int nx = cur.X + dir;
                if (nx < minX || nx > maxX) break;

                if (--slopeCooldown <= 0)
                {
                    int roll = rng.Next(6);
                    int candidate = roll <= 3 ? 0 : (roll == 4 ? -1 : 1);
                    preferredSlope = CanTrackSlopesTouch(cur.Slope, candidate) ? candidate : 0;
                    slopeCooldown = preferredSlope == 0 ? rng.Next(14, 30) : rng.Next(6, 14);
                }

                // 1. Prefer following open cavern air (Available)
                int chosenSlope = int.MinValue;
                int[] tryOrder = preferredSlope == 0
                    ? new[] { 0, -1, 1 }
                    : new[] { preferredSlope, 0, -preferredSlope };

                TrackPlacementState primaryState = TrackPlacementState.Invalid;
                for (int k = 0; k < tryOrder.Length; k++)
                {
                    int s = tryOrder[k];
                    if (!CanTrackSlopesTouch(cur.Slope, s)) continue;
                    var st = CalculateTrackState(context, nx, cur.Y + s, minX, maxX, minY, maxY);
                    if (k == 0) primaryState = st;
                    if (st == TrackPlacementState.Available)
                    {
                        chosenSlope = s;
                        break;
                    }
                }

                if (chosenSlope != int.MinValue)
                {
                    history.Add(new TrackNode
                    {
                        X = nx,
                        Y = cur.Y + chosenSlope,
                        Slope = chosenSlope,
                        Mode = TrackMode.Normal
                    });
                    continue;
                }

                // 2. Hit rock or micro-biome boundary: first try bending around it
                if (TryRewriteTrackHistoryToAvoid(context, history, dir, minX, maxX, minY, maxY, lookback: 18))
                    continue;

                // 3. If obstructed by plain rock (not an Invalid micro-biome), bore a tunnel to the next cavern
                if (primaryState == TrackPlacementState.Obstructed &&
                    TryCreateTrackTunnel(context, history, dir, minX, maxX, minY, maxY, targetMaxLen, maxTunnelSpan))
                {
                    continue;
                }

                break;
            }

            if (history.Count < minLength)
                return false;

            SmoothTrackHistory(context, history, minX, maxX, minY, maxY);

            // PlacePath: pure vanilla MinecartTrack with TrackPlayerHeight (6..7) headroom and natural cave walls intact.
            for (int i = 0; i < history.Count; i++)
            {
                var node = history[i];
                int tx = node.X;
                int ty = node.Y;

                int extraHeadroom = (node.Slope != 0 || (node.Mode == TrackMode.Tunnel && (i & 3) != 0)) ? 1 : 0;
                int clearTop = -(TrackPlayerHeight + extraHeadroom);

                for (int dy = clearTop; dy <= 0; dy++)
                {
                    int ry = ty + dy;
                    if (!world.InWorld(tx, ry, 5)) continue;
                    world.ClearTile(tx, ry);
                    world.Liquid[world.Index(tx, ry)] = 0;
                    world.LiquidType[world.Index(tx, ry)] = 0;
                }
                ClearSeveredVerticalPlantsAbove(world, tx, ty + clearTop - 1);

                world.SetTile(tx, ty, TileID.MinecartTrack, active: true, frameX: 18, frameY: 0);
            }

            for (int i = 0; i < history.Count; i++)
                MinecartSystem.FrameTrack(world, history[i].X, history[i].Y);
            world.SetTileShape(history[0].X, history[0].Y, false, MinecartSystem.EndpointBouncy);
            world.SetTileShape(history[history.Count - 1].X, history[history.Count - 1].Y, false, MinecartSystem.EndpointBouncy);
            return true;
        }

        private static void GenerateTrackBatch(
            WorldGenerationContext context,
            int targetCount,
            int minLength,
            int maxLength,
            int maxFailsPerTrack)
        {
            var world = context.World;
            var rng = context.Random;

            // Exact vanilla RandomWorldPoint(top: WorldSurface, right: 10, bottom: 200, left: 10)
            int originMinX = 10;
            int originMaxX = Math.Max(originMinX + 1, world.Width - 10);
            int originMinY = Math.Clamp(context.WorldSurface, 30, Math.Max(31, world.Height - 210));
            int originMaxY = Math.Max(originMinY + 1, world.Height - 200);

            // Track travel bounds stay clear of world border / oceans and Underworld
            int trackMinX = Math.Max(50, context.OceanWidth + 20);
            int trackMaxX = Math.Max(trackMinX + 40, world.Width - trackMinX);
            int trackMinY = originMinY;
            int trackMaxY = originMaxY;

            int placed = 0;
            int consecutiveFails = 0;
            while (placed < targetCount)
            {
                int ox = rng.Next(originMinX, originMaxX);
                int oy = rng.Next(originMinY, originMaxY);

                bool ok = !context.Structures.IntersectsAnyPotentialDungeonBounds(ox, oy) &&
                          TryPlaceSingleTrack(context, ox, oy, minLength, maxLength, trackMinX, trackMaxX, trackMinY, trackMaxY);

                if (ok)
                {
                    placed++;
                    consecutiveFails = 0;
                }
                else
                {
                    consecutiveFails++;
                    if (consecutiveFails > maxFailsPerTrack)
                    {
                        placed++;
                        consecutiveFails = 0;
                    }
                }
            }
        }

        private static void GenerateMicroBiomeMinecartTracks(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;

            // Exact vanilla 1.4.5.6.4 Content/WorldGen Passes -> Micro Biomes ranges:
            // Width scale = Width / 4200.0; Area scale = (Width / 4200.0) * (Height / 1200.0)
            // Small (4200x1200):  Normal 4..7  (150..300),  Long 1..2 (400..1000)
            // Medium (6400x1800): Normal 9..16 (228..457),  Long 1..3 (609..1523)
            // Large (8400x2400):  Normal 16..28 (300..600), Long 2..4 (800..2000)
            double scaleX = world.Width / 4200.0;
            double scaleArea = scaleX * (world.Height / 1200.0);

            int normalCountMin = Math.Max(1, (int)(4 * scaleArea));
            int normalCountMax = Math.Max(normalCountMin, (int)(7 * scaleArea));
            int normalLenMin = Math.Max(60, (int)(150 * scaleX));
            int normalLenMax = Math.Max(normalLenMin, (int)(300 * scaleX));

            int longCountMin = Math.Max(1, (int)(1 * scaleX));
            int longCountMax = Math.Max(longCountMin, (int)(2 * scaleX));
            int longLenMin = Math.Max(120, (int)(400 * scaleX));
            int longLenMax = Math.Max(longLenMin, (int)(1000 * scaleX));

            int normalCount = rng.Next(normalCountMin, normalCountMax + 1);
            int longCount = rng.Next(longCountMin, longCountMax + 1);

            // Vanilla retry cap per track: Main.maxTilesX / 2 (105-MicroBiomes.asm 0x1983c54)
            int maxFailsPerTrack = Math.Max(150, world.Width / 2);

            int trackMinX = Math.Max(50, context.OceanWidth + 20);
            int trackMaxX = Math.Max(trackMinX + 40, world.Width - trackMinX);
            int trackMinY = Math.Clamp(context.WorldSurface, 30, Math.Max(31, world.Height - 210));
            int trackMaxY = Math.Max(trackMinY + 1, world.Height - 200);

            // Seed 1 sweeping track through each major underground biome (Snow, Underground Desert, Underground Jungle)
            // within the vanilla track count budget so large surface biomes reliably have a traversing underground track.
            int biomeTracksPlaced = 0;

            // 1) Underground Snow / Ice biome
            int snowMidY = Math.Clamp((int)((context.WorldSurface + Math.Max(context.WorldSurface + 80, context.LavaLine - 180)) * 0.5), trackMinY + 20, trackMaxY - 20);
            if (snowMidY > 0 && snowMidY < world.Height && context.SnowMaxX[snowMidY] > context.SnowMinX[snowMidY] + 40)
            {
                if (TrySeedTrackInBiome(context, context.SnowMinX[snowMidY] + 20, context.SnowMaxX[snowMidY] - 20,
                    Math.Max(trackMinY + 15, context.WorldSurface + 35), Math.Min(trackMaxY - 15, Math.Max(context.WorldSurface + 90, context.LavaLine - 160)),
                    normalLenMin, normalLenMax, trackMinX, trackMaxX, trackMinY, trackMaxY, 160))
                    biomeTracksPlaced++;
            }

            // 2) Underground Desert biome
            var hive = context.UndergroundDesertHiveLocation;
            if (hive.Width > 60 && hive.Height > 80)
            {
                if (TrySeedTrackInBiome(context, hive.X + 24, hive.Right - 24,
                    Math.Max(trackMinY + 15, hive.Y + 30), Math.Min(trackMaxY - 15, hive.Bottom - 30),
                    normalLenMin, normalLenMax, trackMinX, trackMaxX, trackMinY, trackMaxY, 160))
                    biomeTracksPlaced++;
            }

            // 3) Underground Jungle biome
            int jungleCx = context.JungleX > 0 ? context.JungleX : context.JungleOriginX;
            if (jungleCx > trackMinX + 40 && jungleCx < trackMaxX - 40)
            {
                int jSpan = Math.Max(120, (int)(160 * scaleX));
                if (TrySeedTrackInBiome(context, Math.Max(trackMinX + 20, jungleCx - jSpan), Math.Min(trackMaxX - 20, jungleCx + jSpan),
                    Math.Max(trackMinY + 20, (int)context.RockLayer), Math.Min(trackMaxY - 20, Math.Max((int)context.RockLayer + 80, context.UnderworldY - 200)),
                    normalLenMin, normalLenMax, trackMinX, trackMaxX, trackMinY, trackMaxY, 160))
                    biomeTracksPlaced++;
            }

            int remainingNormal = Math.Max(1, normalCount - biomeTracksPlaced);
            GenerateTrackBatch(context, remainingNormal, normalLenMin, normalLenMax, maxFailsPerTrack);
            GenerateTrackBatch(context, longCount, longLenMin, longLenMax, maxFailsPerTrack);
        }

        private static bool TrySeedTrackInBiome(
            WorldGenerationContext context,
            int boxMinX, int boxMaxX, int boxMinY, int boxMaxY,
            int minLength, int maxLength,
            int trackMinX, int trackMaxX, int trackMinY, int trackMaxY,
            int attempts)
        {
            if (boxMaxX <= boxMinX + 10 || boxMaxY <= boxMinY + 10) return false;
            var rng = context.Random;
            for (int t = 0; t < attempts; t++)
            {
                int ox = rng.Next(boxMinX, boxMaxX);
                int oy = rng.Next(boxMinY, boxMaxY);
                if (context.Structures.IntersectsAnyPotentialDungeonBounds(ox, oy)) continue;
                if (TryPlaceSingleTrack(context, ox, oy, minLength, maxLength, trackMinX, trackMaxX, trackMinY, trackMaxY))
                    return true;
            }
            return false;
        }

        // 2. Enchanted Sword Shrines (EnchantedSwordBiome)
        private static void GenerateMicroBiomeSwordShrines(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            int targetShrines = Math.Max(1, world.Width / 2200);
            int outerMargin = Math.Max(120, context.OceanWidth + 60);
            int leftMaxX = Math.Max(outerMargin + 60, (int)(world.Width * 0.36));
            int rightMinX = Math.Min(world.Width - outerMargin - 60, (int)(world.Width * 0.64));
            int rightMaxX = Math.Max(rightMinX + 40, world.Width - outerMargin);

            int placed = 0;
            for (int attempt = 0; attempt < targetShrines * 120 && placed < targetShrines; attempt++)
            {
                bool useLeft = (attempt & 1) == 0;
                int cx = useLeft ? rng.Next(outerMargin, leftMaxX) : rng.Next(rightMinX, rightMaxX);
                int surfY = context.Terrain != null ? context.Terrain.GroundAt(cx) : context.WorldSurface;
                if (surfY < 30 || surfY > context.RockLayer - 60) continue;

                // Keep sword shrines in outer forest/jungle zones, away from Dungeon, Desert, Snow, and Evil biomes
                ushort surfTile = world.IsActive(cx, surfY) ? world.GetTileType(cx, surfY) : (ushort)0;
                if (surfTile is TileID.Sand or TileID.SnowBlock or TileID.IceBlock or
                    TileID.CorruptGrass or TileID.CrimsonGrass or TileID.Ebonstone or TileID.Crimstone ||
                    IsDungeonBrick(surfTile))
                    continue;

                int cy = Math.Clamp(surfY + rng.Next(46, 78), surfY + 35, Math.Max(surfY + 40, (int)context.RockLayer + 25));
                if (cy + 16 >= world.Height - 60) continue;

                if (context.Structures.IntersectsAnyProtected(cx - 20, cy - 16, 41, 30))
                    continue;

                bool safe = true;
                for (int x = cx - 18; x <= cx + 18 && safe; x++)
                {
                    for (int y = cy - 13; y <= cy + 12; y++)
                    {
                        if (IsMicroBiomeTileProtected(context, x, y)) { safe = false; break; }
                    }
                }
                if (!safe) continue;

                // Carve iconic 1-tile vertical surface fissure leading down to the shrine dome
                int shaftStart = Math.Max(10, surfY + rng.Next(3, 9));
                int shaftEnd = cy - 9;
                for (int sy = shaftStart; sy <= shaftEnd; sy++)
                {
                    if (!world.InWorld(cx, sy, 5) || IsMicroBiomeTileProtected(context, cx, sy)) break;
                    world.ClearTile(cx, sy);
                    world.Liquid[world.Index(cx, sy)] = 0;
                }

                // Carve oval underground shrine grotto (rx=15, ry=10) with Flower Wall, grassy mound, and flanking pools
                const int rx = 15;
                const int ry = 10;
                int waterY = cy + 4;
                int pedestalY = cy + 2; // Top surface of central dirt/grass mound

                for (int dx = -rx - 2; dx <= rx + 2; dx++)
                {
                    int x = cx + dx;
                    for (int dy = -ry - 2; dy <= ry + 2; dy++)
                    {
                        int y = cy + dy;
                        if (!world.InWorld(x, y, 5)) continue;
                        double norm = (dx * dx) / (double)(rx * rx) + (dy * dy) / (double)(ry * ry);
                        int idx = world.Index(x, y);

                        if (norm <= 1.0)
                        {
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                            world.SetWall(x, y, WallID.FlowerUnsafe);

                            // Floor contour: raised central grassy mound (|dx| <= 4) with shallow side pools
                            int floorY = Math.Abs(dx) <= 3
                                ? pedestalY
                                : (Math.Abs(dx) <= 5 ? pedestalY + (Math.Abs(dx) - 3) : cy + 6);

                            if (y >= floorY)
                            {
                                world.SetTile(x, y, y == floorY ? TileID.Grass : TileID.Dirt, active: true);
                            }
                            else
                            {
                                world.ClearTile(x, y);
                                if (y >= waterY && Math.Abs(dx) > 4)
                                {
                                    world.Liquid[idx] = 255;
                                    world.LiquidType[idx] = 0;
                                }
                            }
                        }
                        else if (norm <= 1.35)
                        {
                            // Ensure cohesive dirt/grass shell around the grotto
                            if (!world.IsActive(x, y))
                                world.SetTile(x, y, TileID.Dirt, active: true);
                        }
                    }
                }

                // Grow lush grass ceiling fringe + hanging vines inside the dome
                for (int dx = -rx + 2; dx <= rx - 2; dx++)
                {
                    int x = cx + dx;
                    for (int y = cy - ry - 1; y <= cy - 2; y++)
                    {
                        if (world.IsActive(x, y) && !world.IsActive(x, y + 1))
                        {
                            world.SetTile(x, y, TileID.Grass, active: true);
                            if (rng.Next(2) == 0 && Math.Abs(dx) > 2)
                            {
                                int vLen = rng.Next(2, 6);
                                for (int vy = 1; vy <= vLen && !world.IsActive(x, y + vy) && y + vy < waterY; vy++)
                                    world.SetTile(x, y + vy, TileID.Vines, active: true);
                            }
                            break;
                        }
                    }
                }

                // Place authentic Enchanted Sword in Stone (TileID.LargePiles2, 3x2, style 17 -> frameX = 17*54 = 918, frameY = 0)
                for (int ox = -1; ox <= 1; ox++)
                {
                    world.SetTile(cx + ox, pedestalY, TileID.Grass, active: true);
                    world.SetTileShape(cx + ox, pedestalY, false, 0);
                    world.ClearTile(cx + ox, pedestalY - 1);
                    world.ClearTile(cx + ox, pedestalY - 2);
                }
                PlaceMultiTile(world, cx - 1, pedestalY - 2, TileID.LargePiles2, 3, 2, 17 * 54, 0);

                context.Structures.AddProtectedStructure(cx - rx - 2, cy - ry - 2, rx * 2 + 5, ry * 2 + 5);
                placed++;
            }
        }

        // 3. Dead Man's Chests (DeadMansChestBiome)
        private static void GenerateMicroBiomeDeadMansChests(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            int targetChests = Math.Max(3, world.Width / 1100);
            int minX = Math.Max(140, context.OceanWidth + 80);
            int maxX = Math.Max(minX + 100, world.Width - minX);
            int minY = Math.Clamp((int)context.RockLayer + 25, 100, world.Height - 250);
            int maxY = Math.Clamp(Math.Min(context.LavaLine - 25, world.Height - 220), minY + 30, world.Height - 200);

            int placed = 0;
            for (int attempt = 0; attempt < targetChests * 180 && placed < targetChests; attempt++)
            {
                int cx = rng.Next(minX, maxX);
                int cy = rng.Next(minY, maxY);
                if (!world.InWorld(cx, cy, 16)) continue;
                if (world.IsActive(cx, cy) || world.Liquid[world.Index(cx, cy)] > 0) continue;
                if (context.Structures.IntersectsAnyProtected(cx - 12, cy - 12, 25, 20)) continue;

                // Drop to solid stone cavern floor
                int drop = 0;
                while (drop < 18 && cy < maxY && !SolidTile(world, cx, cy + 1)) { cy++; drop++; }
                if (cy >= maxY || !CanStandOnSolid(world, cx, cy + 1, 2)) continue;
                if (IsMicroBiomeTileProtected(context, cx, cy) || IsMicroBiomeTileProtected(context, cx + 1, cy) ||
                    IsMicroBiomeTileProtected(context, cx, cy + 1) || IsMicroBiomeTileProtected(context, cx + 1, cy + 1))
                    continue;
                if (world.IsActive(cx, cy) || world.IsActive(cx + 1, cy) ||
                    world.IsActive(cx, cy - 1) || world.IsActive(cx + 1, cy - 1))
                    continue;
                if (world.Liquid[world.Index(cx, cy)] > 0 || world.Liquid[world.Index(cx + 1, cy)] > 0)
                    continue;

                // Flatten floor under chest & place Dead Man's Chest (TileID.Containers2, style 4 -> frameX = 4*36 = 144)
                world.SetTileShape(cx, cy + 1, false, 0);
                world.SetTileShape(cx + 1, cy + 1, false, 0);
                PlaceMultiTile(world, cx, cy - 1, TileID.Containers2, 2, 2, 4 * 36, 0);
                var chest = world.GetOrCreateChest(cx, cy - 1);
                chest.AddItem(ItemID.DeadMansSweater, 1, 0, null);
                chest.AddItem(rng.Next(2) == 0 ? ItemID.GoldBar : ItemID.PlatinumBar, rng.Next(5, 13), 0, null);
                chest.AddItem(ItemID.HealingPotion, rng.Next(3, 6), 0, null);
                chest.AddItem(ItemID.RecallPotion, rng.Next(2, 5), 0, null);
                chest.AddItem(ItemID.Bomb, rng.Next(6, 13), 0, null);
                chest.AddItem(ItemID.Torch, rng.Next(10, 21), 0, null);
                chest.AddItem(ItemID.GoldCoin, rng.Next(2, 5), 0, null);

                // Wire 1 (Red): 2..4 Dart Traps on left/right walls firing inward toward the chest
                int dartsPlaced = 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int rowOff = 0; rowOff >= -1; rowOff--)
                    {
                        int ty = cy + rowOff;
                        for (int dist = 4; dist <= 13; dist++)
                        {
                            int tx = (side > 0 ? cx + 1 : cx) + side * dist;
                            if (!world.InWorld(tx, ty, 6) || IsMicroBiomeTileProtected(context, tx, ty)) break;
                            if (!SolidTile(world, tx, ty)) continue;

                            // Found solid wall; place Dart Trap facing inward toward chest
                            world.SetTile(tx, ty, TileID.Traps, active: true, frameX: (short)(side > 0 ? 0 : 18), frameY: 0);
                            int x0 = Math.Min(cx, tx);
                            int x1 = Math.Max(cx + 1, tx);
                            for (int wx = x0; wx <= x1; wx++)
                                world.SetWire(wx, ty, 1, true);
                            dartsPlaced++;
                            break;
                        }
                    }
                }

                // Wire 2 (Blue): 2..3 Overhead Boulders on Actuated Stone Blocks above the chest
                int bouldersPlaced = 0;
                int[] boulderOffsets = { -3, 0, 3 };
                foreach (int bxOff in boulderOffsets)
                {
                    int bx = cx + bxOff;
                    int by = cy - rng.Next(7, 12);
                    if (!world.InWorld(bx, by, 8) || !world.InWorld(bx + 1, by + 2, 8)) continue;
                    if (IsMicroBiomeTileProtected(context, bx, by) || IsMicroBiomeTileProtected(context, bx + 1, by + 2))
                        continue;

                    // Carve 2x2 boulder pocket + actuated support ledge below
                    for (int dx = 0; dx < 2; dx++)
                    {
                        world.SetTile(bx + dx, by + 2, TileID.Stone, active: true);
                        world.SetTileShape(bx + dx, by + 2, false, 0);
                        world.SetActuator(bx + dx, by + 2, true);
                        for (int dy = 0; dy < 2; dy++)
                        {
                            world.ClearTile(bx + dx, by + dy);
                            world.Liquid[world.Index(bx + dx, by + dy)] = 0;
                        }
                    }
                    PlaceMultiTile(world, bx, by, TileID.Boulder, 2, 2, 0, 0);

                    // Route Blue Wire (2) from chest (cx, cy) up to the actuated support blocks
                    int minWx = Math.Min(cx, bx);
                    int maxWx = Math.Max(cx, bx + 1);
                    for (int wx = minWx; wx <= maxWx; wx++)
                        world.SetWire(wx, by + 2, 2, true);
                    for (int wy = by + 2; wy <= cy; wy++)
                        world.SetWire(cx, wy, 2, true);
                    bouldersPlaced++;
                }

                // Wire 3 (Green): 2 Buried Explosives beneath the chest floor
                int[] expOffsets = { -2, 3 };
                foreach (int exOff in expOffsets)
                {
                    int ex = cx + exOff;
                    int ey = cy + 3;
                    if (!world.InWorld(ex, ey, 6) || IsMicroBiomeTileProtected(context, ex, ey)) continue;
                    world.SetTile(ex, ey, TileID.Explosives, active: true, frameX: 0, frameY: 0);
                    int minWx = Math.Min(cx, ex);
                    int maxWx = Math.Max(cx, ex);
                    for (int wx = minWx; wx <= maxWx; wx++)
                        world.SetWire(wx, ey, 3, true);
                    for (int wy = cy; wy <= ey; wy++)
                        world.SetWire(cx, wy, 3, true);
                }

                if (dartsPlaced > 0 || bouldersPlaced > 0)
                {
                    context.Structures.AddProtectedStructure(cx - 8, cy - 12, 18, 17);
                    placed++;
                }
            }
        }
    }
}
