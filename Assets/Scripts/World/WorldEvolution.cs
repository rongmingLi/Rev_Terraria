using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla-aligned WorldGen.UpdateWorld random-tile evolution:
    /// - Grass spreading onto air-exposed Dirt neighbors
    /// - Tall grass / flower sprouting on Grass
    /// - Saplings growing into full multi-tile Trees with canopy & side branches.
    /// </summary>
    public static class WorldEvolution
    {
        private static readonly Random Rng = new Random();

        public static void StepRegion(WorldMap world, int minX, int maxX, int minY, int maxY, int samples = 18)
        {
            if (world == null) return;
            minX = Math.Max(3, minX);
            maxX = Math.Min(world.Width - 4, maxX);
            minY = Math.Max(16, minY);
            maxY = Math.Min(world.Height - 4, maxY);
            if (minX >= maxX || minY >= maxY) return;

            for (int i = 0; i < samples; i++)
            {
                int x = Rng.Next(minX, maxX + 1);
                int y = Rng.Next(minY, maxY + 1);
                if (!world.IsActive(x, y)) continue;

                ushort type = world.GetTileType(x, y);
                if (type == TileID.Grass)
                {
                    TrySpreadGrass(world, x, y);
                    if (!world.IsActive(x, y - 1) && Rng.Next(12) == 0)
                    {
                        short fx = (short)(Rng.Next(0, 6) * 18);
                        world.SetTile(x, y - 1, TileID.Plants, active: true, frameX: fx, frameY: 0);
                        world.MarkTileAndNeighborsDirty(x, y - 1);
                    }
                }
                else if (type == TileID.Saplings && Rng.Next(25) == 0)
                {
                    TryGrowTree(world, x, y);
                }
                else if (type == TileID.JungleGrass && y > world.RockLayer && TempleEncounter.CanGrowBulbs(world) && Rng.Next(5) == 0)
                {
                    TempleEncounter.TryGrowBulb(world, x, y);
                }
                else if (TileRules.IsHerbTile(type))
                {
                    GrowHerb(world, x, y, type);
                }
            }
        }

        private static void GrowHerb(WorldMap world, int x, int y, ushort type)
        {
            int index = world.Index(x, y);
            short frameX = world.FrameX[index];
            if (frameX < 0 || frameX % 18 != 0 || frameX / 18 >= 7) return;
            bool bloom = (frameX / 18) switch
            {
                0 => world.DayTime,
                1 => !world.DayTime,
                5 => world.DayTime && world.Time >= WorldLighting.DayLength * 0.65,
                _ => Rng.Next(3) == 0
            };
            ushort next = type == TileID.ImmatureHerbs
                ? TileID.MatureHerbs
                : bloom ? TileID.BloomingHerbs : TileID.MatureHerbs;
            if (next != type)
                world.SetTile(x, y, next, frameX: frameX, frameY: world.FrameY[index]);
        }

        private static void TrySpreadGrass(WorldMap world, int gx, int gy)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = gx + dx;
                    int ny = gy + dy;
                    if (!world.InBounds(nx, ny) || !world.IsActive(nx, ny)) continue;
                    if (world.GetTileType(nx, ny) != TileID.Dirt) continue;

                    if (HasAirExposure(world, nx, ny))
                    {
                        world.SetTile(nx, ny, TileID.Grass, active: true);
                        TileFraming.FrameNeighborhood(world, nx, ny);
                        return;
                    }
                }
            }
        }

        private static bool HasAirExposure(WorldMap world, int x, int y)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx;
                    int ny = y + dy;
                    if (world.InBounds(nx, ny) && !TileRules.IsSolid(world, nx, ny))
                        return true;
                }
            }
            return false;
        }

        public static bool IsStandard22Tree(ushort type)
        {
            return type == TileID.Trees ||
                   (type >= TileID.TreeTopaz && type <= TileID.TreeAmber) ||
                   type == TileID.VanityTreeSakura ||
                   type == TileID.VanityTreeYellowWillow ||
                   type == TileID.TreeAsh;
        }

        public static bool IsVerticalTreeTile(ushort type)
        {
            return IsStandard22Tree(type) ||
                   type == TileID.PalmTree ||
                   type == TileID.Cactus ||
                   type == TileID.MushroomTrees;
        }

        public static bool IsTreeGrassSoil(ushort type)
        {
            return type == TileID.Grass ||
                   type == TileID.CorruptGrass ||
                   type == TileID.CrimsonGrass ||
                   type == TileID.CorruptJungleGrass ||
                   type == TileID.CrimsonJungleGrass ||
                   type == TileID.HallowedGrass ||
                   type == TileID.JungleGrass ||
                   type == TileID.MushroomGrass ||
                   type == TileID.SnowBlock;
        }

        internal static ushort GetTreeSoil(WorldMap world, int x, int y)
        {
            const ushort type = TileID.Trees;
            if (IsTreeSideRoot(world, x, y, type, out int offset) ||
                IsTreeSideBranch(world, x, y, type, out offset))
                x += offset;

            // Read from the central trunk so branches spanning another column use the same soil.
            while (world.IsActive(x, y) && world.GetTileType(x, y) == type)
                y++;
            return world.IsActive(x, y) ? world.GetTileType(x, y) : TileID.Grass;
        }

        public static bool IsLeftTreeRoot(WorldMap world, int x, int y, ushort treeType)
        {
            if (world == null || !world.InBounds(x, y) || !world.IsActive(x, y) || world.GetTileType(x, y) != treeType)
                return false;
            int idx = world.Index(x, y);
            int fxMod = world.FrameX[idx] >= 0 ? (world.FrameX[idx] % 176) : -1;
            int fy = world.FrameY[idx];
            return fxMod == 44 && fy >= 132 && fy <= 176;
        }

        public static bool IsRightTreeRoot(WorldMap world, int x, int y, ushort treeType)
        {
            if (world == null || !world.InBounds(x, y) || !world.IsActive(x, y) || world.GetTileType(x, y) != treeType)
                return false;
            int idx = world.Index(x, y);
            int fxMod = world.FrameX[idx] >= 0 ? (world.FrameX[idx] % 176) : -1;
            int fy = world.FrameY[idx];
            return fxMod == 22 && fy >= 132 && fy <= 176;
        }

        public static bool IsTreeSideRoot(WorldMap world, int x, int y, ushort treeType, out int trunkOffsetX)
        {
            if (IsLeftTreeRoot(world, x, y, treeType))
            {
                trunkOffsetX = 1;
                return true;
            }
            if (IsRightTreeRoot(world, x, y, treeType))
            {
                trunkOffsetX = -1;
                return true;
            }
            trunkOffsetX = 0;
            return false;
        }

        public static bool IsTreeSideBranch(WorldMap world, int x, int y, ushort treeType, out int trunkOffsetX)
        {
            trunkOffsetX = 0;
            if (world == null || !world.InBounds(x, y) || !world.IsActive(x, y) || world.GetTileType(x, y) != treeType)
                return false;
            int idx = world.Index(x, y);
            int fxMod = world.FrameX[idx] >= 0 ? (world.FrameX[idx] % 176) : -1;
            int fy = world.FrameY[idx];
            if ((fxMod == 44 && fy >= 198) || (fxMod == 66 && fy >= 0 && fy <= 44))
            {
                trunkOffsetX = 1;
                return true;
            }
            if ((fxMod == 66 && fy >= 198) || (fxMod == 88 && fy >= 66 && fy <= 110))
            {
                trunkOffsetX = -1;
                return true;
            }
            return false;
        }

        public static bool CanPlaceTreeRootAt(WorldMap world, int rx, int ry, int dirFromTrunk, ushort treeType)
        {
            if (world == null || !world.InBounds(rx, ry) || !world.InBounds(rx, ry + 1))
                return false;
            if (!world.IsActive(rx, ry + 1) || !TileRules.IsSolid(world, rx, ry + 1))
                return false;
            if (world.IsHalfBrick(rx, ry + 1) || world.GetSlope(rx, ry + 1) != 0)
                return false;
            if (world.IsActive(rx, ry) && !TileRules.IsCuttablePlant(world.GetTileType(rx, ry)))
                return false;
            int outerX = rx + dirFromTrunk;
            if (world.InBounds(outerX, ry) && world.IsActive(outerX, ry) && world.GetTileType(outerX, ry) == treeType)
                return false;
            return true;
        }

        public static void UpdateTreeBaseFrame(WorldMap world, int cx, int cy, int preferredVariant = -1)
        {
            if (world == null || !world.InBounds(cx, cy) || !world.IsActive(cx, cy))
                return;
            ushort treeType = world.GetTileType(cx, cy);
            if (!IsStandard22Tree(treeType))
                return;

            int idx = world.Index(cx, cy);
            int sheetX = (Math.Max((short)0, world.FrameX[idx]) / 176) * 176;
            int v = (preferredVariant == 0 || preferredVariant == 22 || preferredVariant == 44)
                ? preferredVariant
                : ((Math.Abs(world.FrameY[idx]) / 22) % 3) * 22;

            bool hasLeftRoot = IsLeftTreeRoot(world, cx - 1, cy, treeType);
            bool hasRightRoot = IsRightTreeRoot(world, cx + 1, cy, treeType);
            bool hasTrunkAbove = world.InBounds(cx, cy - 1) && world.IsActive(cx, cy - 1) && world.GetTileType(cx, cy - 1) == treeType;
            bool hasTrunkBelow = world.InBounds(cx, cy + 1) && world.IsActive(cx, cy + 1) && world.GetTileType(cx, cy + 1) == treeType;

            if (hasTrunkAbove && !hasTrunkBelow)
            {
                if (hasLeftRoot && hasRightRoot)
                {
                    world.FrameX[idx] = (short)(sheetX + 88);
                    world.FrameY[idx] = (short)(132 + v);
                }
                else if (hasLeftRoot)
                {
                    world.FrameX[idx] = (short)(sheetX + 66);
                    world.FrameY[idx] = (short)(132 + v);
                }
                else if (hasRightRoot)
                {
                    world.FrameX[idx] = (short)sheetX;
                    world.FrameY[idx] = (short)(132 + v);
                }
                else
                {
                    world.FrameX[idx] = (short)sheetX;
                    world.FrameY[idx] = (short)v;
                }
            }
            else if (!hasTrunkAbove && !hasTrunkBelow)
            {
                if (hasLeftRoot && hasRightRoot)
                {
                    world.FrameX[idx] = (short)(sheetX + 154);
                    world.FrameY[idx] = (short)(132 + v);
                }
                else if (hasLeftRoot)
                {
                    world.FrameX[idx] = (short)(sheetX + 154);
                    world.FrameY[idx] = (short)v;
                }
                else if (hasRightRoot)
                {
                    world.FrameX[idx] = (short)(sheetX + 154);
                    world.FrameY[idx] = (short)(66 + v);
                }
                else
                {
                    world.FrameX[idx] = (short)(sheetX + 110);
                    world.FrameY[idx] = (short)v;
                }
            }
            else if (!hasTrunkAbove && hasTrunkBelow)
            {
                world.FrameX[idx] = (short)(sheetX + 110);
                world.FrameY[idx] = (short)v;
            }

            world.MarkTileAndNeighborsDirty(cx, cy);
        }

        public static void UpdateTreeTrunkSocketFrame(WorldMap world, int cx, int cy)
        {
            if (world == null || !world.InBounds(cx, cy) || !world.IsActive(cx, cy))
                return;
            ushort treeType = world.GetTileType(cx, cy);
            if (!IsStandard22Tree(treeType))
                return;

            bool hasTrunkAbove = world.InBounds(cx, cy - 1) && world.IsActive(cx, cy - 1) && world.GetTileType(cx, cy - 1) == treeType;
            bool hasTrunkBelow = world.InBounds(cx, cy + 1) && world.IsActive(cx, cy + 1) && world.GetTileType(cx, cy + 1) == treeType;
            if (!hasTrunkAbove || !hasTrunkBelow)
                return;

            int idx = world.Index(cx, cy);
            int sheetX = (Math.Max((short)0, world.FrameX[idx]) / 176) * 176;
            int v = ((Math.Abs(world.FrameY[idx]) / 22) % 3) * 22;
            world.FrameX[idx] = (short)sheetX;
            world.FrameY[idx] = (short)v;
            world.MarkTileAndNeighborsDirty(cx, cy);
        }

        public static bool TryGrowTree(WorldMap world, int sx, int sy, Random random = null, ushort? overrideTreeType = null)
        {
            if (world == null || !world.InBounds(sx, sy + 1)) return false;
            ushort soil = world.GetTileType(sx, sy + 1);
            var rng = random ?? Rng;

            ushort treeType;
            if (overrideTreeType.HasValue)
            {
                treeType = overrideTreeType.Value;
                bool isGemTree = treeType >= TileID.TreeTopaz && treeType <= TileID.TreeAmber;
                if (isGemTree)
                {
                    if (soil != TileID.Stone && soil != TileID.Ebonstone && soil != TileID.Crimstone && soil != TileID.Pearlstone)
                        return false;
                }
                else if (treeType == TileID.TreeAsh)
                {
                    if (soil != TileID.AshGrass && soil != TileID.Ash) return false;
                }
                else if (!IsTreeGrassSoil(soil))
                {
                    return false;
                }
            }
            else
            {
                if (!IsTreeGrassSoil(soil)) return false;
                treeType = TileID.Trees;
                if (soil == TileID.Grass)
                {
                    int vanityRoll = rng.Next(28);
                    if (vanityRoll == 0) treeType = TileID.VanityTreeSakura;
                    else if (vanityRoll == 1) treeType = TileID.VanityTreeYellowWillow;
                }
            }
            if (world.IsHalfBrick(sx, sy + 1) || world.GetSlope(sx, sy + 1) != 0) return false;

            int height;
            if (treeType >= TileID.TreeTopaz && treeType <= TileID.TreeAmber)
                height = rng.Next(7, 14);
            else if (treeType == TileID.VanityTreeSakura || treeType == TileID.VanityTreeYellowWillow)
                height = rng.Next(7, 12);
            else
                height = soil switch
                {
                    TileID.SnowBlock => rng.Next(9, 15),
                    TileID.JungleGrass => rng.Next(11, 17),
                    TileID.MushroomGrass => rng.Next(6, 10),
                    _ => rng.Next(7, 13)
                };

            for (int h = 1; h <= height + 2; h++)
            {
                int cy = sy - h;
                if (!world.InBounds(sx, cy) || TileRules.IsSolid(world, sx, cy))
                    return false;
            }

            // Clear sapling and build trunk from sy upward
            for (int h = 0; h < height; h++)
            {
                int ty = sy - h;
                short fy = (short)(rng.Next(0, 3) * 22);
                world.SetTile(sx, ty, treeType, active: true, frameX: 0, frameY: fy);

                // Occasional side branch
                if (h >= 2 && h < height - 2 && rng.Next(4) == 0)
                {
                    int side = rng.Next(2) == 0 ? -1 : 1;
                    int bx = sx + side;
                    if (world.InBounds(bx, ty) && !world.IsActive(bx, ty))
                    {
                        short bfx = side < 0 ? (short)44 : (short)66;
                        short bfy = (short)(198 + rng.Next(0, 3) * 22);
                        world.SetTile(bx, ty, treeType, active: true, frameX: bfx, frameY: bfy);
                    }
                }
            }

            // Grow left/right root flares on flat solid ground and align center base frame
            bool canL = CanPlaceTreeRootAt(world, sx - 1, sy, -1, treeType);
            bool canR = CanPlaceTreeRootAt(world, sx + 1, sy, +1, treeType);
            bool placeL = canL && rng.Next(3) != 0;
            bool placeR = canR && rng.Next(3) != 0;
            if (!placeL && !placeR && (canL || canR))
            {
                if (canL && canR)
                {
                    if (rng.Next(2) == 0) placeL = true;
                    else placeR = true;
                }
                else
                {
                    placeL = canL;
                    placeR = canR;
                }
            }
            if (placeL)
                world.SetTile(sx - 1, sy, treeType, active: true, frameX: 44, frameY: (short)(132 + rng.Next(0, 3) * 22));
            if (placeR)
                world.SetTile(sx + 1, sy, treeType, active: true, frameX: 22, frameY: (short)(132 + rng.Next(0, 3) * 22));
            UpdateTreeBaseFrame(world, sx, sy);

            // Canopy sentinel at top
            int topY = sy - height;
            short topFy = (short)(198 + rng.Next(0, 3) * 22);
            world.SetTile(sx, topY, treeType, active: true, frameX: 22, frameY: topFy);
            world.MarkTileAndNeighborsDirty(sx, topY);
            world.MarkTileAndNeighborsDirty(sx, sy);
            return true;
        }

        public static int RepairLegacyTreeStumps(WorldMap world)
        {
            if (world == null) return 0;
            int repaired = 0;
            for (int x = 2; x < world.Width - 2; x++)
            {
                for (int y = 2; y < world.Height - 2; y++)
                {
                    if (!world.IsActive(x, y) || world.GetTileType(x, y) != TileID.Trees)
                        continue;
                    bool belowTree = world.IsActive(x, y + 1) && world.GetTileType(x, y + 1) == TileID.Trees;
                    bool aboveTree = world.IsActive(x, y - 1) && world.GetTileType(x, y - 1) == TileID.Trees;
                    if (belowTree || !aboveTree || !TileRules.IsSolid(world, x, y + 1))
                        continue;

                    int idx = world.Index(x, y);
                    int fxMod = world.FrameX[idx] >= 0 ? (world.FrameX[idx] % 176) : -1;
                    short fy = world.FrameY[idx];
                    bool hasL = IsLeftTreeRoot(world, x - 1, y, TileID.Trees);
                    bool hasR = IsRightTreeRoot(world, x + 1, y, TileID.Trees);

                    bool orphanSocket = fy >= 132 && fy <= 176 &&
                        ((fxMod == 0 && !hasR) ||
                         (fxMod == 66 && !hasL) ||
                         (fxMod == 88 && (!hasL || !hasR)));
                    bool floatingBase = fy >= 0 && fy <= 44 && (fxMod == 22 || fxMod == 44);
                    if (!orphanSocket && !floatingBase)
                        continue;

                    int sheetX = (Math.Max((short)0, world.FrameX[idx]) / 176) * 176;
                    uint h = (uint)((x * 73856093) ^ (y * 19349663));
                    if (!hasL && CanPlaceTreeRootAt(world, x - 1, y, -1, TileID.Trees) && (fxMod == 66 || fxMod == 88 || (h & 3) != 0))
                    {
                        int lv = (int)((h >> 2) % 3) * 22;
                        world.SetTile(x - 1, y, TileID.Trees, active: true, frameX: (short)(sheetX + 44), frameY: (short)(132 + lv));
                    }
                    if (!hasR && CanPlaceTreeRootAt(world, x + 1, y, +1, TileID.Trees) && (fxMod == 0 || fxMod == 88 || ((h >> 4) & 3) != 0))
                    {
                        int rv = (int)((h >> 6) % 3) * 22;
                        world.SetTile(x + 1, y, TileID.Trees, active: true, frameX: (short)(sheetX + 22), frameY: (short)(132 + rv));
                    }

                    UpdateTreeBaseFrame(world, x, y);
                    repaired++;
                }
            }
            return repaired;
        }

        public static int RepairLegacySurfaceSlopeWalls(WorldMap world)
        {
            if (world == null || world.WorldGeneratorVersion != 1)
                return 0;

            int repaired = 0;
            int maxScanY = Math.Min(world.Height - 5, (int)(world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28) + 16);
            for (int x = 2; x < world.Width - 2; x++)
            {
                int topY = -1;
                for (int y = 5; y <= maxScanY; y++)
                {
                    if (world.IsActive(x, y) && TileRules.IsSolidForFraming(world.GetTileType(x, y)))
                    {
                        topY = y;
                        break;
                    }
                }
                if (topY < 0) continue;

                int minY = Math.Max(5, topY - 12);
                int maxY = Math.Min(world.Height - 5, topY + 2);
                for (int y = minY; y <= maxY; y++)
                {
                    int idx = world.Index(x, y);
                    if (world.WallType[idx] == WallID.DirtUnsafe)
                    {
                        world.WallType[idx] = 0;
                        world.WallFrameX[idx] = -1;
                        world.MarkTileAndNeighborsDirty(x, y);
                        repaired++;
                    }
                }

                // Ensure any exposed inner-corner Dirt right next to surface grass/water gets grass + reframed
                ushort topType = world.GetTileType(x, topY);
                if (TileFraming.IsGrassSheetTile(topType))
                {
                    ushort soilTarget = topType == TileID.JungleGrass ? TileID.Mud : TileID.Dirt;
                    for (int y = topY + 1; y <= Math.Min(world.Height - 5, topY + 2); y++)
                    {
                        if (!world.IsActive(x, y) || world.GetTileType(x, y) != soilTarget)
                            continue;
                        if (HasSurfaceOrSlopeExposure(world, x, y))
                        {
                            world.TileType[world.Index(x, y)] = topType;
                            TileFraming.FrameNeighborhood(world, x, y);
                        }
                    }
                }
            }
            return repaired;
        }

        private static bool HasSurfaceOrSlopeExposure(WorldMap world, int x, int y)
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
    }
}
