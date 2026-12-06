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

            bool isMushroomTree = treeType == TileID.Trees && soil == TileID.MushroomGrass;
            if (isMushroomTree)
            {
                // Enforce horizontal trunk separation (vanilla GrowTree spacing) so mushroom trunks never fuse
                for (int nx = sx - 2; nx <= sx + 2; nx++)
                {
                    if (nx == sx) continue;
                    for (int ny = sy - 2; ny <= sy + 1; ny++)
                    {
                        if (world.InBounds(nx, ny) && world.IsActive(nx, ny) && world.GetTileType(nx, ny) == TileID.Trees)
                            return false;
                    }
                }
            }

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
                    TileID.MushroomGrass => rng.Next(5, 13),
                    _ => rng.Next(7, 13)
                };

            if (isMushroomTree)
            {
                // Adaptive clearance for underground mushroom caves (vanilla allows shorter 4..5-tile giants under low ceilings)
                int maxClear = 0;
                for (int h = 1; h <= height + 2; h++)
                {
                    int cy = sy - h;
                    if (!world.InBounds(sx, cy) || TileRules.IsSolid(world, sx, cy) || world.Liquid[world.Index(sx, cy)] > 0)
                        break;
                    maxClear = h;
                }
                if (maxClear < 5) return false;
                height = Math.Min(height, maxClear - 1);
                if (height < 4) return false;
            }
            else
            {
                for (int h = 1; h <= height + 2; h++)
                {
                    int cy = sy - h;
                    if (!world.InBounds(sx, cy) || TileRules.IsSolid(world, sx, cy))
                        return false;
                }
            }

            bool caplessMushroom = isMushroomTree && height <= 6 && rng.Next(7) == 0;

            // Clear sapling and build trunk from sy upward
            int lastLeftBranchH = -3;
            int lastRightBranchH = -3;
            for (int h = 0; h < height; h++)
            {
                int ty = sy - h;
                short fy = (short)(rng.Next(0, 3) * 22);
                short trunkFx = 0;
                if (caplessMushroom && h == height - 1)
                {
                    // Tiles_5_6 col 0 rows 9..11 (fy=198..242): rounded blue-spotted stalk tip for capless mushroom stalks
                    fy = (short)(198 + rng.Next(0, 3) * 22);
                }
                else if (isMushroomTree && h >= 1 && rng.Next(4) == 0)
                {
                    // Verified Tiles_5_6 col 1 (fx=22) / col 2 (fx=44) rows 3..5 (fy=66..110):
                    // full 16px beige stalk with glowing blue mushroom knobs bulging right (c1) or left (c2)
                    trunkFx = (short)(rng.Next(2) == 0 ? 22 : 44);
                    fy = (short)(66 + rng.Next(0, 3) * 22);
                }
                world.SetTile(sx, ty, treeType, active: true, frameX: trunkFx, frameY: fy);

                // Real side branch tiles in WorldMap (vanilla Tree_Branches_14 + Tiles_5_6 bare mini-mushroom stubs)
                bool canBranch = isMushroomTree
                    ? (h >= 1 && (caplessMushroom || h < height - 1))
                    : (h >= 2 && h < height - 2);
                if (canBranch)
                {
                    int branchRollMax = isMushroomTree ? (caplessMushroom ? 2 : 3) : 4;
                    if (rng.Next(branchRollMax) == 0)
                    {
                        int side = rng.Next(2) == 0 ? -1 : 1;
                        if (isMushroomTree)
                        {
                            if (side < 0 && h - lastLeftBranchH < 2) side = 1;
                            else if (side > 0 && h - lastRightBranchH < 2) side = -1;
                        }
                        bool spacingOk = !isMushroomTree || (side < 0 ? (h - lastLeftBranchH >= 2) : (h - lastRightBranchH >= 2));
                        int bx = sx + side;
                        if (spacingOk && world.InBounds(bx, ty) && !world.IsActive(bx, ty) && world.Liquid[world.Index(bx, ty)] == 0)
                        {
                            bool useBareStub = isMushroomTree && rng.Next(3) == 0;
                            short bfx, bfy;
                            if (useBareStub)
                            {
                                // Verified Tiles_5_6 bare glowing mini-mushroom branches:
                                // Left: col 3 (fx=66) rows 0..1 (fy=0, 22); Right: col 4 (fx=88) rows 3..4 (fy=66, 88)
                                bfx = side < 0 ? (short)66 : (short)88;
                                bfy = side < 0 ? (short)(rng.Next(0, 2) * 22) : (short)(66 + rng.Next(0, 2) * 22);
                            }
                            else
                            {
                                // Real leafy/capped side branch rendered via Tree_Branches_14
                                bfx = side < 0 ? (short)44 : (short)66;
                                bfy = (short)(198 + rng.Next(0, 3) * 22);
                            }
                            world.SetTile(bx, ty, treeType, active: true, frameX: bfx, frameY: bfy);
                            if (side < 0) lastLeftBranchH = h;
                            else lastRightBranchH = h;
                        }
                    }
                }
            }

            // Grow left/right root flares on flat solid ground and align center base frame.
            // On Glowing Mushroom trees (Tiles_5_6), these are slim concave mushroom base flares (r7=154)
            // and occasional mini-mushroom root buds (r6=132 / r8=176), matching vanilla WorldGen.GrowTree 1:1.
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
            {
                short rootFy = isMushroomTree
                    ? (rng.Next(3) != 0 ? (short)154 : (short)(rng.Next(2) == 0 ? 132 : 176))
                    : (short)(132 + rng.Next(0, 3) * 22);
                world.SetTile(sx - 1, sy, treeType, active: true, frameX: 44, frameY: rootFy);
            }
            if (placeR)
            {
                short rootFy = isMushroomTree
                    ? (rng.Next(3) != 0 ? (short)154 : (short)(rng.Next(2) == 0 ? 132 : 176))
                    : (short)(132 + rng.Next(0, 3) * 22);
                world.SetTile(sx + 1, sy, treeType, active: true, frameX: 22, frameY: rootFy);
            }
            UpdateTreeBaseFrame(world, sx, sy);

            // Canopy sentinel at top (capless multi-branch mushroom stalks terminate with a bare stalk top)
            int topY = sy - height;
            if (!caplessMushroom)
            {
                short topFy = (short)(198 + rng.Next(0, 3) * 22);
                world.SetTile(sx, topY, treeType, active: true, frameX: 22, frameY: topFy);
            }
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
                    if (world.GetTileType(x, y + 1) == TileID.MushroomGrass)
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
