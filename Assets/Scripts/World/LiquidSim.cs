using System;
using TerrariaMod.Core;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    /// <summary>Tile liquid movement, reactions and generation-time settling.</summary>
    public static partial class LiquidSim
    {
        public const byte LiquidWater = 0;
        public const byte LiquidLava = 1;
        public const byte LiquidHoney = 2;
        public const byte LiquidShimmer = 3;

        /// <summary>
        /// Vanilla Liquid.QuickWater (0x1158B64): instant bottom-up settling bypassing Lava/Honey viscosity delays.
        /// </summary>
        public static void QuickWater(WorldMap world, int verbose = 0, int? generationLavaLine = null)
        {
            if (world != null)
                QuickSettleRegion(world, 4, world.Width - 5, 3, world.Height - 3,
                    playSound: false, settling: true, generationLavaLine: generationLavaLine);
        }

        public static bool QuickSettleRegion(
            WorldMap world,
            int minX,
            int maxX,
            int minY,
            int maxY,
            Action<int, int, ushort> onTileWashed = null, bool playSound = true, bool settling = false,
            int? generationLavaLine = null)
        {
            if (world == null) return false;

            minX = Math.Max(2, minX);
            maxX = Math.Min(world.Width - 3, maxX);
            minY = Math.Max(2, minY);
            maxY = Math.Min(world.Height - 3, maxY);

            bool anyChange = false;

            for (int y = maxY; y >= minY; y--)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int idx = world.Index(x, y);
                    if (world.Liquid[idx] == 0) continue;
                    if (IsLiquidBlocked(world, x, y, settling)) continue;

                    byte lType = world.LiquidType[idx];
                    if (lType != LiquidWater && LiquidCheck(world, x, y, lType, onTileWashed, playSound, settling,
                        generationLavaLine.HasValue))
                    {
                        anyChange = true;
                        if (world.Liquid[idx] == 0 || IsLiquidBlocked(world, x, y, settling))
                            continue;
                        lType = world.LiquidType[idx];
                    }

                    if (MoveQuickLiquid(world, x, y, lType, onTileWashed, playSound, settling, generationLavaLine))
                        anyChange = true;
                }
            }

            return anyChange;
        }

        /// <summary>
        /// Vanilla Liquid.GetLiquidMergeTypes (RVA 0x116981C):
        /// Priority: Shimmer (3) > Honey (2) > Lava (1) > Water (0).
        /// </summary>
        public static void GetLiquidMergeTypes(
            byte thisLiquidType, bool waterNearby, bool lavaNearby, bool honeyNearby, bool shimmerNearby,
            out ushort mergeTileType, out byte mergeLiquidType)
        {
            mergeTileType = TileID.Obsidian;
            mergeLiquidType = thisLiquidType;

            if (thisLiquidType != LiquidWater && waterNearby)
            {
                mergeTileType = thisLiquidType == LiquidLava ? TileID.Obsidian
                    : (thisLiquidType == LiquidHoney ? TileID.HoneyBlock : TileID.ShimmerBlock);
                mergeLiquidType = LiquidWater;
            }
            if (thisLiquidType != LiquidLava && lavaNearby)
            {
                mergeTileType = thisLiquidType == LiquidWater ? TileID.Obsidian
                    : (thisLiquidType == LiquidHoney ? TileID.CrispyHoneyBlock : TileID.ShimmerBlock);
                mergeLiquidType = LiquidLava;
            }
            if (thisLiquidType != LiquidHoney && honeyNearby)
            {
                mergeTileType = thisLiquidType == LiquidWater ? TileID.HoneyBlock
                    : (thisLiquidType == LiquidLava ? TileID.CrispyHoneyBlock : TileID.ShimmerBlock);
                mergeLiquidType = LiquidHoney;
            }
            if (thisLiquidType != LiquidShimmer && shimmerNearby)
            {
                mergeTileType = TileID.ShimmerBlock;
                mergeLiquidType = LiquidShimmer;
            }
        }

        /// <summary>
        /// Vanilla Liquid.LiquidCheck (RVA 0x11690D8):
        /// - Full solid non-sloped non-halfbrick tile early out ((sHeader &amp; 0x7460) == 0x0020)
        /// - Branch A: Left/Right/Up neighbor cross-liquids are zeroed and summed; if totalLiquid >= 24, creates merge tile at (x, y)
        /// - Branch B: Down neighbor cross-liquid: if self.liquid >= 24, zeros both and creates merge tile; if self.liquid &lt;= 23, zeros self without creating tile.
        /// </summary>
        public static bool LiquidCheck(
            WorldMap world,
            int x,
            int y,
            byte thisLiquidType,
            Action<int, int, ushort> onTileWashed = null, bool playSound = true, bool settling = false, bool generating = false)
        {
            if (world == null || !world.InBounds(x, y)) return false;

            // 1. Full solid non-sloped non-halfbrick early exit (halfBrick and slopes do NOT block merge check!)
            if (TileRules.IsFullSolidBlockForLiquidMerge(world, x, y))
                return false;

            int idx = world.Index(x, y);
            byte selfLiquid = world.Liquid[idx];
            if (selfLiquid == 0) return false;
            if (generating && thisLiquidType == LiquidLava && ApplyUndergroundDesertLava(world, x, y)) return true;

            bool waterNearby = false;
            bool lavaNearby = false;
            bool honeyNearby = false;
            bool shimmerNearby = false;
            int totalNeighborLiquid = 0;

            // 2. Branch A: Left (x-1, y), Right (x+1, y), Up (x, y-1)
            ReadCrossNeighbor(x - 1, y);
            ReadCrossNeighbor(x + 1, y);
            ReadCrossNeighbor(x, y - 1);

            if (waterNearby || lavaNearby || honeyNearby || shimmerNearby)
            {
                GetLiquidMergeTypes(thisLiquidType, waterNearby, lavaNearby, honeyNearby, shimmerNearby, out ushort mergeTile, out byte mergeType);
                if (totalNeighborLiquid >= 24 && mergeType != thisLiquidType)
                {
                    bool canReplaceSelf = !world.IsActive(x, y) || TileRules.IsObsidianKillTile(world, x, y);
                    if (canReplaceSelf)
                    {
                        if (settling)
                        {
                            OverwriteLiquidContact(world, x, y, mergeTile, y - 1);
                            return true;
                        }
                        ClearCrossNeighbor(x - 1, y);
                        ClearCrossNeighbor(x + 1, y);
                        ClearCrossNeighbor(x, y - 1);
                        if (!settling && world.IsActive(x, y))
                        {
                            ushort oldType = world.GetTileType(x, y);
                            world.ClearTile(x, y);
                            onTileWashed?.Invoke(x, y, oldType);
                        }
                        world.SetLiquid(x, y, 0, LiquidWater, markTileDirty: false);
                        PlaceMergeTile(world, x, y, mergeTile, playSound, settling);
                        return true;
                    }
                }
                ClearCrossNeighbor(x - 1, y);
                ClearCrossNeighbor(x + 1, y);
                ClearCrossNeighbor(x, y - 1);
                return totalNeighborLiquid > 0;
            }

            // 3. Branch B: Down neighbor (x, y + 1)
            if (!world.InBounds(x, y + 1)) return false;
            int downIdx = world.Index(x, y + 1);
            byte downLiquid = world.Liquid[downIdx];
            byte downLiquidType = world.LiquidType[downIdx];
            if (downLiquid <= 0 || downLiquidType == thisLiquidType)
                return false;

            bool selfIsContainer = world.IsActive(x, y) && TileRules.IsContainerTile(world.GetTileType(x, y));
            bool downIsContainer = world.IsActive(x, y + 1) && TileRules.IsContainerTile(world.GetTileType(x, y + 1));
            bool containerFlag = selfIsContainer && !downIsContainer;

            // Cuttable plant cleanup on (x, y + 1) when non-water liquid merges downward
            if (thisLiquidType != LiquidWater && world.IsActive(x, y + 1))
            {
                ushort downTileType = world.GetTileType(x, y + 1);
                if (TileRules.IsCuttablePlant(downTileType) && TileRules.CanKillTile(world, x, y + 1))
                {
                    world.ClearTile(x, y + 1);
                    onTileWashed?.Invoke(x, y + 1, downTileType);
                }
            }

            bool canMergeDown = !world.IsActive(x, y + 1) || TileRules.IsObsidianKillTile(world, x, y + 1) || containerFlag;
            if (!canMergeDown)
                return false;

            if (selfLiquid >= 24)
            {
                MarkLiquidTypeFlag(downLiquidType, ref waterNearby, ref lavaNearby, ref honeyNearby, ref shimmerNearby);
                GetLiquidMergeTypes(thisLiquidType, waterNearby, lavaNearby, honeyNearby, shimmerNearby, out ushort mergeTile, out _);
                if (settling)
                {
                    OverwriteLiquidContact(world, x, y, mergeTile, y + 1);
                    return true;
                }

                world.SetLiquid(x, y, 0, LiquidWater, markTileDirty: false);
                world.SetLiquid(x, y + 1, 0, LiquidWater, markTileDirty: false);

                // LiquidCheck (0x116972c) passes the source position to CreateLiquidMergeTile.
                if (!settling && world.IsActive(x, y))
                {
                    if (selfIsContainer || !TileRules.CanKillTile(world, x, y))
                    {
                        world.MarkTileAndNeighborsDirty(x, y);
                        world.MarkTileAndNeighborsDirty(x, y + 1);
                        return true;
                    }
                    ushort oldType = world.GetTileType(x, y);
                    world.ClearTile(x, y);
                    onTileWashed?.Invoke(x, y, oldType);
                }

                PlaceMergeTile(world, x, y, mergeTile, playSound, settling);
                world.MarkTileAndNeighborsDirty(x, y + 1);
                return true;
            }
            else
            {
                // selfLiquid <= 23: do NOT generate a block; zero out self residual liquid only
                world.SetLiquid(x, y, 0, LiquidWater);
                return true;
            }
            void ReadCrossNeighbor(int nx, int ny)
            {
                if (!world.InBounds(nx, ny)) return;
                int neighbor = world.Index(nx, ny);
                byte amount = world.Liquid[neighbor], kind = world.LiquidType[neighbor];
                if (amount == 0 || kind == thisLiquidType) return;
                MarkLiquidTypeFlag(kind, ref waterNearby, ref lavaNearby, ref honeyNearby, ref shimmerNearby);
                totalNeighborLiquid += amount;
            }

            void ClearCrossNeighbor(int nx, int ny)
            {
                if (!world.InBounds(nx, ny)) return;
                int neighbor = world.Index(nx, ny);
                if (world.Liquid[neighbor] != 0 && world.LiquidType[neighbor] != thisLiquidType)
                    world.SetLiquid(nx, ny, 0, LiquidWater);
            }
        }

        private static void MarkLiquidTypeFlag(
            byte lType,
            ref bool waterNearby,
            ref bool lavaNearby,
            ref bool honeyNearby,
            ref bool shimmerNearby)
        {
            switch (lType)
            {
                case LiquidWater: waterNearby = true; break;
                case LiquidLava: lavaNearby = true; break;
                case LiquidHoney: honeyNearby = true; break;
                case LiquidShimmer: shimmerNearby = true; break;
            }
        }

        internal static void PourBombLiquid(WorldMap world, int x, int y, byte type)
        {
            if (TileRules.IsSolidForLiquid(world, x, y)) return;
            int index = world.Index(x, y);
            if (world.Liquid[index] == 0)
            {
                world.SetLiquid(x, y, byte.MaxValue, type);
                return;
            }

            byte existing = world.LiquidType[index];
            if (existing == type || world.IsActive(x, y)) return;
            GetLiquidMergeTypes(type, existing == LiquidWater, existing == LiquidLava,
                existing == LiquidHoney, existing == LiquidShimmer, out ushort mergeTile, out _);
            world.SetLiquid(x, y, 0, LiquidWater, markTileDirty: false);
            PlaceMergeTile(world, x, y, mergeTile, playSound: false, settling: false);
        }

        private static void PlaceMergeTile(WorldMap world, int x, int y, ushort mergeTileType,
            bool playSound, bool settling)
        {
            if (settling) return;
            world.SetTile(x, y, mergeTileType, active: true);
            TileFraming.FrameNeighborhood(world, x, y);
            world.MarkTileAndNeighborsDirty(x, y);
            if (playSound)
            {
                SoundManager.PlayLiquidMerge(mergeTileType);
                UnityEngine.Color puff = mergeTileType switch
                {
                    TileID.Obsidian => new UnityEngine.Color(0.84f, 0.86f, 0.90f, 0.85f),
                    TileID.HoneyBlock => new UnityEngine.Color(0.98f, 0.78f, 0.22f, 0.85f),
                    TileID.CrispyHoneyBlock => new UnityEngine.Color(0.86f, 0.52f, 0.16f, 0.85f),
                    TileID.ShimmerBlock => new UnityEngine.Color(0.86f, 0.62f, 1.0f, 0.90f),
                    _ => new UnityEngine.Color(0.85f, 0.85f, 0.85f, 0.85f)
                };
                DustManager.SpawnColorBurst(
                    new UnityEngine.Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)),
                    puff, 6, 3.2f);
            }
        }

        private static bool MoveQuickLiquid(WorldMap world, int x, int y, byte type,
            Action<int, int, ushort> onTileWashed, bool playSound, bool settling, int? generationLavaLine)
        {
            int startX = x, startY = y;
            int amount = world.Liquid[world.Index(x, y)];
            bool changed = false;
            while (amount > 0)
            {
                if (TryCellBelow(x))
                {
                    y++;
                    ConvertDeepWater();
                    continue;
                }

                int drop = FindDrop(-1);
                if (drop == x) drop = FindDrop(1);
                if (drop == x) break;
                x = drop;
                y++;
                ConvertDeepWater();
            }

            if (x != startX || y != startY)
            {
                world.SetLiquid(startX, startY, 0, type);
                changed = true;
            }
            world.SetLiquid(x, y, (byte)amount, type);
            if (amount == 0) return changed;
            return type != LiquidWater && LiquidCheck(world, x, y, type, onTileWashed, playSound, settling,
                generationLavaLine.HasValue) || changed;

            bool TryCellBelow(int column)
            {
                if (!CanShareLiquid(world, column, y + 1, type, settling)) return false;
                int below = world.Liquid[world.Index(column, y + 1)];
                if (below == 0) return y < world.Height - 5;
                int transfer = Math.Min(255 - below, amount);
                if (transfer != 0)
                {
                    world.SetLiquid(column, y + 1, (byte)(below + transfer), type);
                    amount -= transfer;
                    changed = true;
                }
                return false;
            }

            int FindDrop(int direction)
            {
                for (int column = x + direction; amount > 0 && column >= 5 && column <= world.Width - 5; column += direction)
                {
                    if (world.Liquid[world.Index(column, y)] != 0 || IsLiquidBlocked(world, column, y, settling)) break;
                    if (TryCellBelow(column)) return column;
                }
                return x;
            }

            void ConvertDeepWater()
            {
                if (type == LiquidWater && !world.RemixWorld && generationLavaLine is int line && y > line)
                    type = LiquidLava;
            }
        }

        private static bool CheckLiquidWashTile(
            WorldMap world,
            int tx,
            int ty,
            byte liquidType,
            Action<int, int, ushort> onTileWashed)
        {
            if (!world.InBounds(tx, ty) || !world.IsActive(tx, ty))
                return false;

            // Water (0), Honey (2), Shimmer (3) share CheckWaterDeath; Lava (1) uses CheckLavaDeath
            bool shouldWash = liquidType == LiquidLava
                ? TileRules.CheckLavaDeath(world, tx, ty)
                : TileRules.CheckWaterDeath(world, tx, ty);
            if (!shouldWash)
                return false;

            // Always gate by CanKillTile to protect non-empty chests, Demon/Crimson Altars (26), Lihzahrd Altar (237)
            return RemoveWashedObject(world, tx, ty, onTileWashed);
        }

        /// <summary>
        /// Vanilla Liquid.DelWater (RVA 0x115D560):
        /// Lava scorches a 3x3 neighborhood around (cx, cy):
        /// - Dirt-based grasses (2, 23, 109, 199, 477, 492) -> Dirt (0)
        /// - Mud-based grasses (60, 70, 661, 662) -> Mud (59)
        /// </summary>
        public static bool ScorchSurroundingGrass(WorldMap world, int cx, int cy)
        {
            if (world == null) return false;
            bool changed = false;
            for (int i = cx - 1; i <= cx + 1; i++)
            {
                for (int j = cy - 1; j <= cy + 1; j++)
                {
                    if (!world.InBounds(i, j) || !world.IsActive(i, j)) continue;
                    ushort t = world.GetTileType(i, j);
                    if (TileRules.IsDirtGrassTile(t))
                    {
                        world.SetTile(i, j, TileID.Dirt, active: true);
                        TileFraming.FrameNeighborhood(world, i, j);
                        changed = true;
                    }
                    else if (TileRules.IsMudGrassTile(t))
                    {
                        world.SetTile(i, j, TileID.Mud, active: true);
                        TileFraming.FrameNeighborhood(world, i, j);
                        changed = true;
                    }
                }
            }
            return changed;
        }

    }
}
