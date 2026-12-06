using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static void SettleGenerationLiquids(WorldGenerationContext context)
        {
            int budget = Math.Max(1000000, context.World.Width * context.World.Height);
            context.LiquidSettlementConvergence.Add(GenerationLiquidSettler.Settle(context.World, budget, context.LavaLine));
        }

        private static void CleanupGeneratedTiles(WorldGenerationContext context)
        {
            var world = context.World;
            for (int x = 0; x < world.Width; x++)
                for (int y = 0; y < world.Height; y++)
                {
                    int i = world.Index(x, y);
                    if (world.Liquid[i] != 0 && TileRules.IsSolidForLiquid(world, x, y))
                        world.Liquid[i] = 0;
                    if (world.Liquid[i] == 0) world.LiquidType[i] = 0;
                    if ((world.Flags[i] & 1) == 0)
                    {
                        world.TileType[i] = 0; world.Flags[i] = 0;
                        world.FrameX[i] = 0; world.FrameY[i] = 0;
                    }
                    else if (!TileRules.IsSolidForFraming(world.TileType[i]))
                        world.Flags[i] &= 1;
                }
            RunVanillaTileIntegrityCleanup(world);
        }

        // CheckChest (0x1867210) checks frames and floor support during tile framing.
        private static void CheckGeneratedChestTile(WorldMap world, int x, int y, ushort type)
        {
            int index = world.Index(x, y);
            int frameX = world.FrameX[index];
            int frameY = world.FrameY[index];
            if (frameX < 0 || frameY < 0)
            {
                world.ClearTile(x, y);
                return;
            }
            int left = x - (frameX / 18) % 2;
            int top = y - (frameY % 36) / 18;
            int styleFrameX = (frameX / 36) * 36;

            bool intact = HasMatchingChestFrames(world, left, top, type, styleFrameX);
            bool supported = CanStandOnSolid(world, left, top + 2, 2);
            if (intact && supported)
                return;

            var chest = world.FindChest(left, top);
            // Protect an intact non-empty chest (vanilla CheckChest), but never leave broken 1..3-tile fragments behind.
            if (intact && chest != null && !chest.IsEmpty())
                return;

            if (chest != null && !chest.IsEmpty())
                UnityEngine.Debug.LogWarning($"[WorldGen] Removed damaged chest fragment at ({left},{top}) type={type}.");
            world.RemoveChest(left, top);
            ClearMatchingArea(world, left, top, 2, 2, type);
        }

        private static bool HasMatchingChestFrames(WorldMap world, int left, int top, ushort type, int styleFrameX)
        {
            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                {
                    int x = left + dx, y = top + dy;
                    if (!world.InBounds(x, y) || !world.IsActive(x, y) || world.GetTileType(x, y) != type)
                        return false;
                    int index = world.Index(x, y);
                    if (world.FrameX[index] != styleFrameX + dx * 18 || world.FrameY[index] != dy * 18)
                        return false;
                }
            return true;
        }

        private static bool IsFloorSupportedObjectType(ushort t) => t is
            TileID.Containers or TileID.Containers2 or TileID.ClosedDoor or TileID.OpenDoor or
            TileID.DemonAltar or TileID.LihzahrdAltar or TileID.Heart or TileID.Pots or TileID.Statues or
            TileID.Tables or TileID.Tables2 or TileID.WorkBenches or TileID.Chairs or TileID.Toilets or TileID.Bookcases or
            TileID.Dressers or TileID.Pianos or TileID.Benches or TileID.GrandfatherClocks or TileID.Lamps or
            TileID.Bathtubs or TileID.Beds or TileID.Candelabras or TileID.Sinks or TileID.AlchemyTable or
            TileID.BewitchingTable or TileID.Hellforge or TileID.Anvils or TileID.Furnaces or TileID.Campfire or
            TileID.Trees or TileID.PalmTree or TileID.MushroomTrees or TileID.PressurePlates or TileID.Boulder or
            TileID.Explosives or TileID.SmallPiles or TileID.LargePiles or TileID.LargePiles2 or
            TileID.RollingCactus or TileID.AntlionLarva or TileID.CatBast or TileID.OasisPlants or TileID.Sunflower;

        private static bool IsFullSolidSupport(WorldMap world, int x, int y, bool rejectCracked = false)
        {
            if (!world.InBounds(x, y) || !TileRules.IsSolid(world, x, y))
                return false;
            if (world.IsHalfBrick(x, y) || world.GetSlope(x, y) != 0)
                return false;
            if (rejectCracked && DungeonHabitat.IsCrackedBrick(world, x, y))
                return false;
            return true;
        }

        /// <summary>
        /// Vanilla Pass 103 (TileCleanup @ 0x197f5ec) + full-world anchor validation:
        /// flattens half-bricks/slopes under supported tiles and removes any broken or unsupported
        /// multi-tile objects, doors, ceiling fixtures, wall paintings, shelf props, chains, and orphan spikes.
        /// </summary>
        internal static void RunVanillaTileIntegrityCleanup(WorldMap world)
        {
            if (world == null) return;

            // 1. Flatten half-bricks and slopes directly underneath supported structures (vanilla TileCleanup slope/halfBrick fix).
            for (int x = 1; x < world.Width - 1; x++)
            {
                for (int y = 1; y < world.Height - 2; y++)
                {
                    if (!world.IsActive(x, y)) continue;
                    ushort t = world.GetTileType(x, y);
                    if (IsFloorSupportedObjectType(t) && TileRules.IsSolid(world, x, y + 1) &&
                        (world.IsHalfBrick(x, y + 1) || world.GetSlope(x, y + 1) != 0))
                    {
                        world.SetTileShape(x, y + 1, halfBrick: false, slope: 0);
                    }
                }
            }

            // 2. Two passes of anchor validation so removing an invalid table/platform also cleans props resting on it.
            for (int pass = 0; pass < 2; pass++)
            {
                bool removedAny = false;

                for (int x = 1; x < world.Width - 1; x++)
                {
                    for (int y = 1; y < world.Height - 1; y++)
                    {
                        if (!world.IsActive(x, y)) continue;
                        ushort t = world.GetTileType(x, y);
                        int idx = world.Index(x, y);
                        short fx = world.FrameX[idx];
                        short fy = world.FrameY[idx];

                        // Floor-supported multi-tile furniture, pots, statues, hearts, hellforges
                        if (TryGetFloorMultiTileSpec(t, out int tw, out int th, out int strideX, out int strideY, out bool rejectCracked))
                        {
                            int ox = x - (fx >= 0 ? (fx % strideX) / 18 : 0);
                            int oy = y - (fy >= 0 ? (fy % strideY) / 18 : 0);
                            if (!IsIntactMultiTile(world, ox, oy, tw, th, t) ||
                                !HasSolidRowSupport(world, ox, oy + th, tw, rejectCracked))
                            {
                                ClearMatchingArea(world, ox, oy, tw, th, t);
                                removedAny = true;
                            }
                            continue;
                        }

                        // Doors (ClosedDoor 1x3, OpenDoor 2x3)
                        if (t == TileID.ClosedDoor)
                        {
                            int oy = y - (fy >= 0 ? (fy % 54) / 18 : 0);
                            if (!IsIntactMultiTile(world, x, oy, 1, 3, TileID.ClosedDoor) ||
                                !IsFullSolidSupport(world, x, oy + 3) ||
                                !IsFullSolidSupport(world, x, oy - 1))
                            {
                                ClearMatchingArea(world, x, oy, 1, 3, TileID.ClosedDoor);
                                removedAny = true;
                            }
                            continue;
                        }
                        if (t == TileID.OpenDoor)
                        {
                            int ox = x - (fx >= 0 ? (fx % 36) / 18 : 0);
                            int oy = y - (fy >= 0 ? (fy % 54) / 18 : 0);
                            int hingeX = (fx >= 0 && (fx % 72) < 36) ? ox : ox + 1;
                            if (!IsIntactMultiTile(world, ox, oy, 2, 3, TileID.OpenDoor) ||
                                !IsFullSolidSupport(world, hingeX, oy + 3) ||
                                !IsFullSolidSupport(world, hingeX, oy - 1))
                            {
                                ClearMatchingArea(world, ox, oy, 2, 3, TileID.OpenDoor);
                                removedAny = true;
                            }
                            continue;
                        }

                        // Ceiling-supported multi-tile fixtures (Banners 1x3, HangingLanterns 1x2, Chandeliers 3x3)
                        if (t == TileID.Banners)
                        {
                            int oy = y - (fy >= 0 ? (fy % 54) / 18 : 0);
                            if (!IsIntactMultiTile(world, x, oy, 1, 3, TileID.Banners) ||
                                !IsFullSolidSupport(world, x, oy - 1))
                            {
                                ClearMatchingArea(world, x, oy, 1, 3, TileID.Banners);
                                removedAny = true;
                            }
                            continue;
                        }
                        if (t == TileID.HangingLanterns)
                        {
                            int oy = y - (fy >= 0 ? (fy % 36) / 18 : 0);
                            if (!IsIntactMultiTile(world, x, oy, 1, 2, TileID.HangingLanterns) ||
                                !IsFullSolidSupport(world, x, oy - 1))
                            {
                                ClearMatchingArea(world, x, oy, 1, 2, TileID.HangingLanterns);
                                removedAny = true;
                            }
                            continue;
                        }
                        if (t == TileID.Chandeliers)
                        {
                            int ox = x - (fx >= 0 ? (fx % 54) / 18 : 0);
                            int oy = y - (fy >= 0 ? (fy % 54) / 18 : 0);
                            if (!IsIntactMultiTile(world, ox, oy, 3, 3, TileID.Chandeliers) ||
                                !IsFullSolidSupport(world, ox + 1, oy - 1))
                            {
                                ClearMatchingArea(world, ox, oy, 3, 3, TileID.Chandeliers);
                                removedAny = true;
                            }
                            continue;
                        }

                        // Wall-mounted paintings (require intact footprint & background wall behind every tile)
                        if (TryGetPaintingSpec(t, out int pw, out int ph))
                        {
                            int ox = x - (fx >= 0 ? (fx % (pw * 18)) / 18 : 0);
                            int oy = y - (fy >= 0 ? (fy % (ph * 18)) / 18 : 0);
                            if (!IsIntactMultiTile(world, ox, oy, pw, ph, t) ||
                                !HasBackgroundWallArea(world, ox, oy, pw, ph))
                            {
                                ClearMatchingArea(world, ox, oy, pw, ph, t);
                                removedAny = true;
                            }
                            continue;
                        }

                        // 1x1 shelf/table props (Books, Bottles, WaterCandle, Candles, Bowls)
                        if (t is TileID.Books or TileID.Bottles or TileID.WaterCandle or TileID.Candles or TileID.Bowls)
                        {
                            if (!TileRules.SupportsShelfProp(world, x, y + 1))
                            {
                                world.ClearTile(x, y);
                                removedAny = true;
                            }
                            continue;
                        }

                        // 1x1 hanging chains & vines (top-to-bottom scan guarantees connection to solid ceiling)
                        if (t == TileID.Chain || IsHangingVineType(t))
                        {
                            bool anchored = IsFullSolidSupport(world, x, y - 1) ||
                                (world.IsActive(x, y - 1) && world.GetTileType(x, y - 1) == t);
                            if (!anchored)
                            {
                                world.ClearTile(x, y);
                                removedAny = true;
                            }
                            continue;
                        }

                        // Vertical tree/mushroom/cactus/bamboo columns must rest on solid ground at their base
                        if (IsVerticalTreeStackType(t))
                        {
                            int topY = y;
                            int baseY = y;
                            while (baseY + 1 < world.Height - 1 && world.IsActive(x, baseY + 1) &&
                                   world.GetTileType(x, baseY + 1) == t)
                            {
                                baseY++;
                            }
                            bool supported = IsFullSolidSupport(world, x, baseY + 1);
                            if (!supported && IsBranchingTreeType(t))
                            {
                                // Preserve side branches/arms attached horizontally to a main trunk.
                                supported =
                                    (world.IsActive(x - 1, baseY) && world.GetTileType(x - 1, baseY) == t) ||
                                    (world.IsActive(x + 1, baseY) && world.GetTileType(x + 1, baseY) == t);
                            }
                            if (!supported)
                            {
                                for (int cy = topY; cy <= baseY; cy++)
                                    world.ClearTile(x, cy);
                                removedAny = true;
                            }
                            y = baseY;
                            continue;
                        }

                        // 1x1 ground weeds/plants must rest on solid ground
                        if (IsSingleGroundPlantType(t))
                        {
                            if (!IsFullSolidSupport(world, x, y + 1))
                            {
                                world.ClearTile(x, y);
                                removedAny = true;
                            }
                            continue;
                        }

                        // Orphan floating spikes (must be anchored within 2 tiles to a solid non-spike tile)
                        if (t == TileID.Spikes && !IsSpikeAnchored(world, x, y))
                        {
                            world.ClearTile(x, y);
                            removedAny = true;
                        }
                    }
                }

                if (!removedAny) break;
            }
        }

        private static bool IsVerticalTreeStackType(ushort t) => t is
            TileID.MushroomTrees or TileID.Trees or TileID.PalmTree or TileID.Cactus or TileID.Bamboo or
            TileID.VanityTreeSakura or TileID.VanityTreeYellowWillow or TileID.TreeAsh ||
            (t >= TileID.TreeTopaz && t <= TileID.TreeAmber);

        private static bool IsBranchingTreeType(ushort t) => t is
            TileID.Trees or TileID.Cactus or TileID.VanityTreeSakura or TileID.VanityTreeYellowWillow or TileID.TreeAsh ||
            (t >= TileID.TreeTopaz && t <= TileID.TreeAmber);

        private static bool IsSingleGroundPlantType(ushort t) => t is
            TileID.Plants or TileID.CorruptPlants or TileID.CrimsonPlants or TileID.JunglePlants or
            TileID.MushroomPlants or TileID.HallowedPlants or TileID.Plants2 or TileID.JunglePlants2 or
            TileID.HallowedPlants2;

        private static bool IsHangingVineType(ushort t) => t is
            TileID.Vines or TileID.VineFlowers or TileID.JungleVines or TileID.CrimsonVines or
            TileID.HallowedVines or TileID.MushroomVines or TileID.CorruptVines or TileID.AshVines;

        private static bool TryGetFloorMultiTileSpec(ushort t, out int tw, out int th, out int strideX, out int strideY, out bool rejectCracked)
        {
            rejectCracked = false;
            switch (t)
            {
                case TileID.Pots: tw = 2; th = 2; strideX = 36; strideY = 36; rejectCracked = true; return true;
                case TileID.Tables: tw = 3; th = 2; strideX = 54; strideY = 36; rejectCracked = true; return true;
                case TileID.WorkBenches: tw = 2; th = 1; strideX = 36; strideY = 18; rejectCracked = true; return true;
                case TileID.Chairs:
                case TileID.Toilets: tw = 1; th = 2; strideX = 18; strideY = 40; rejectCracked = true; return true;
                case TileID.Bookcases: tw = 3; th = 4; strideX = 54; strideY = 72; rejectCracked = true; return true;
                case TileID.Dressers:
                case TileID.Pianos:
                case TileID.Benches: tw = 3; th = 2; strideX = 54; strideY = 36; rejectCracked = true; return true;
                case TileID.GrandfatherClocks: tw = 2; th = 5; strideX = 36; strideY = 90; rejectCracked = true; return true;
                case TileID.Lamps: tw = 1; th = 3; strideX = 18; strideY = 54; rejectCracked = true; return true;
                case TileID.Bathtubs:
                case TileID.Beds: tw = 4; th = 2; strideX = 72; strideY = 36; rejectCracked = true; return true;
                case TileID.Candelabras:
                case TileID.Sinks: tw = 2; th = 2; strideX = 36; strideY = 36; rejectCracked = true; return true;
                case TileID.AlchemyTable:
                case TileID.BewitchingTable: tw = 3; th = 3; strideX = 54; strideY = 54; rejectCracked = true; return true;
                case TileID.Statues: tw = 2; th = 3; strideX = 36; strideY = 54; return true;
                case TileID.Heart: tw = 2; th = 2; strideX = 36; strideY = 36; return true;
                case TileID.Hellforge: tw = 3; th = 2; strideX = 54; strideY = 36; return true;
                default:
                    tw = th = strideX = strideY = 0;
                    return false;
            }
        }

        private static bool TryGetPaintingSpec(ushort t, out int pw, out int ph)
        {
            switch (t)
            {
                case TileID.Painting3X3: pw = 3; ph = 3; return true;
                case TileID.Painting4X3: pw = 4; ph = 3; return true;
                case TileID.Painting6X4: pw = 6; ph = 4; return true;
                case TileID.Painting2X3: pw = 2; ph = 3; return true;
                case TileID.Painting3X2: pw = 3; ph = 2; return true;
                default: pw = ph = 0; return false;
            }
        }

        private static bool IsIntactMultiTile(WorldMap world, int ox, int oy, int tw, int th, ushort type)
        {
            for (int dx = 0; dx < tw; dx++)
                for (int dy = 0; dy < th; dy++)
                    if (!world.InBounds(ox + dx, oy + dy) || !world.IsActive(ox + dx, oy + dy) ||
                        world.GetTileType(ox + dx, oy + dy) != type)
                        return false;
            return true;
        }

        private static bool HasSolidRowSupport(WorldMap world, int ox, int floorY, int width, bool rejectCracked)
        {
            for (int dx = 0; dx < width; dx++)
                if (!IsFullSolidSupport(world, ox + dx, floorY, rejectCracked))
                    return false;
            return true;
        }

        private static bool HasBackgroundWallArea(WorldMap world, int ox, int oy, int tw, int th)
        {
            for (int dx = 0; dx < tw; dx++)
                for (int dy = 0; dy < th; dy++)
                    if (!world.InBounds(ox + dx, oy + dy) || world.GetWallType(ox + dx, oy + dy) == 0)
                        return false;
            return true;
        }

        private static void ClearMatchingArea(WorldMap world, int ox, int oy, int tw, int th, ushort type)
        {
            for (int dx = 0; dx < tw; dx++)
                for (int dy = 0; dy < th; dy++)
                    if (world.InBounds(ox + dx, oy + dy) && world.IsActive(ox + dx, oy + dy) &&
                        world.GetTileType(ox + dx, oy + dy) == type)
                        world.ClearTile(ox + dx, oy + dy);
        }

        private static bool IsSolidNonSpike(WorldMap world, int x, int y) =>
            world.InBounds(x, y) && TileRules.IsSolid(world, x, y) && world.GetTileType(x, y) != TileID.Spikes;

        private static bool IsSpikeAnchored(WorldMap world, int x, int y)
        {
            // Directly adjacent to a solid non-spike block (1st layer flush on floor/ceiling/wall)
            if (IsSolidNonSpike(world, x - 1, y) || IsSolidNonSpike(world, x + 1, y) ||
                IsSolidNonSpike(world, x, y - 1) || IsSolidNonSpike(world, x, y + 1))
                return true;
            // Or 2nd crust layer directly resting on a 1st-layer spike that touches a solid block
            int[] dxs = { -1, 1, 0, 0 };
            int[] dys = { 0, 0, -1, 1 };
            for (int k = 0; k < 4; k++)
            {
                int nx = x + dxs[k], ny = y + dys[k];
                if (!world.InBounds(nx, ny) || !world.IsActive(nx, ny) || world.GetTileType(nx, ny) != TileID.Spikes)
                    continue;
                if (IsSolidNonSpike(world, nx - 1, ny) || IsSolidNonSpike(world, nx + 1, ny) ||
                    IsSolidNonSpike(world, nx, ny - 1) || IsSolidNonSpike(world, nx, ny + 1))
                    return true;
            }
            return false;
        }

        internal static void ClearMultiTilePotAt(WorldMap world, int x, int y)
        {
            if (world == null || !world.InBounds(x, y) || !world.IsActive(x, y) || world.GetTileType(x, y) != TileID.Pots)
                return;
            int idx = world.Index(x, y);
            int dx = (world.FrameX[idx] % 36) / 18;
            int dy = (world.FrameY[idx] % 36) / 18;
            int ox = x - dx;
            int oy = y - dy;
            ClearMatchingArea(world, ox, oy, 2, 2, TileID.Pots);
        }

        internal static void RemoveFloatingGeneratedPots(WorldMap world) => RunVanillaTileIntegrityCleanup(world);
    }
}
