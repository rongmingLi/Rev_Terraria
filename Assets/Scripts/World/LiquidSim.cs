using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla-aligned cellular liquid simulation (Terraria.Liquid &amp; LiquidBuffer, v1.4.5.6.4):
    /// - 4x4 merge matrix: Water (0), Lava (1), Honey (2), Shimmer (3) with priority Shimmer > Honey > Lava > Water
    /// - Exact 24-unit merge threshold (left/right/up zero-sum >= 24; down self >= 24 or <= 23 residual clear)
    /// - Per-liquid flow speed throttling: Water/Shimmer every 1 step, Lava every 6 steps, Honey every 11 steps (bypassed on quickFall)
    /// - Underworld water evaporation (y > Height - 200 -> -2 per step)
    /// - Sub-3 horizontal film evaporation (-1), settling <= 1 / <= 19 cleanup, and Lava 3x3 grass scorching to Dirt/Mud
    /// - Bubble (379) liquid barrier, Grate (546) liquid pass-through, CheckWaterDeath / CheckLavaDeath + CanKillTile
    /// - Active queue limit (25000 / 5000), LiquidBuffer (49997), StartPanic (45000 for 3601 ticks) &amp; QuickWater.
    /// </summary>
    public static class LiquidSim
    {
        public const byte LiquidWater = 0;
        public const byte LiquidLava = 1;
        public const byte LiquidHoney = 2;
        public const byte LiquidShimmer = 3;

        public const int MaxLiquid = 25000;
        public const int ReducedMaxLiquid = 5000;
        public const int MaxLiquidBuffer = 49997;
        public const int PanicBufferThreshold = 45000;
        public const int PanicDelayTicks = 3601;

        public static bool UseReducedMaxLiquids;
        public static bool QuickSettle;
        public static bool PanicMode { get; private set; }
        public static int PanicY { get; private set; }

        private static int _stepCounter;
        private static int _panicCounter;
        private static int _stuckAmount;
        private static int _stuckCount;
        private static readonly HashSet<long> _liquidBuffer = new HashSet<long>();
        private static readonly Queue<long> _liquidBufferOrder = new Queue<long>();

        public static void Reset()
        {
            _stepCounter = 0;
            _panicCounter = 0;
            _stuckAmount = 0;
            _stuckCount = 0;
            PanicMode = false;
            PanicY = 0;
            QuickSettle = false;
            _liquidBuffer.Clear();
            _liquidBufferOrder.Clear();
        }

        public static void AddBuffer(int x, int y)
        {
            if (_liquidBuffer.Count >= MaxLiquidBuffer)
                return;
            long key = PackCoord(x, y);
            if (_liquidBuffer.Add(key))
                _liquidBufferOrder.Enqueue(key);
        }

        public static void StartPanic(WorldMap world)
        {
            _liquidBuffer.Clear();
            _liquidBufferOrder.Clear();
            _panicCounter = 0;
            PanicMode = true;
            PanicY = world != null ? Math.Max(3, world.Height - 3) : 3;
        }

        public static bool StepRegion(
            WorldMap world,
            int minX,
            int maxX,
            int minY,
            int maxY,
            Action<int, int, ushort> onTileWashed = null)
        {
            if (world == null) return false;

            _stepCounter++;

            if (!PanicMode)
            {
                if (_liquidBuffer.Count >= PanicBufferThreshold)
                {
                    _panicCounter++;
                    if (_panicCounter >= PanicDelayTicks)
                        StartPanic(world);
                }
                else
                {
                    _panicCounter = 0;
                }
            }

            if (PanicMode)
            {
                bool panicChanged = false;
                for (int row = 0; row < 5 && PanicY >= 3; row++)
                {
                    if (QuickSettleRegion(world, 4, world.Width - 5, PanicY, PanicY, onTileWashed))
                        panicChanged = true;
                    PanicY--;
                }
                if (PanicY < 3)
                    PanicMode = false;
                return panicChanged;
            }

            minX = Math.Max(2, minX);
            maxX = Math.Min(world.Width - 3, maxX);
            minY = Math.Max(2, minY);
            maxY = Math.Min(world.Height - 3, maxY);

            int curMaxLiquid = UseReducedMaxLiquids ? ReducedMaxLiquid : MaxLiquid;
            int activeCount = CountActiveLiquidsInRegion(world, minX, maxX, minY, maxY, curMaxLiquid);

            // Stuck deadlock counter (vanilla UpdateLiquid 0x115D438)
            if (activeCount >= 1 && Math.Abs(activeCount - _stuckAmount) < 50)
            {
                _stuckCount++;
                if (_stuckCount >= 10000)
                {
                    _stuckCount = 0;
                    return QuickSettleRegion(world, minX, maxX, minY, maxY, onTileWashed);
                }
            }
            else
            {
                _stuckAmount = activeCount;
                _stuckCount = 0;
            }

            bool quickFall = QuickSettle || (UseReducedMaxLiquids && activeCount > 2000) || activeCount >= curMaxLiquid;
            if (quickFall)
                return QuickSettleRegion(world, minX, maxX, minY, maxY, onTileWashed);

            // Per-liquid step throttling (Water=1/1, Shimmer=1/1, Lava=1/6, Honey=1/11)
            bool stepLava = (_stepCounter % 6) == 0;
            bool stepHoney = (_stepCounter % 11) == 0;
            int underworldLayer = world.Height - 200;
            bool anyVisibleChange = false;

            // Drain queued buffer items within budget
            while (_liquidBufferOrder.Count > 0 && activeCount < curMaxLiquid - 1)
            {
                long key = _liquidBufferOrder.Dequeue();
                _liquidBuffer.Remove(key);
                activeCount++;
            }

            // Bottom-up scan so falling liquid doesn't teleport multiple tiles per tick
            for (int y = maxY; y >= minY; y--)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int idx = world.Index(x, y);
                    byte amt = world.Liquid[idx];
                    if (amt == 0) continue;

                    // Solid block barrier (Bubble=solid for liquid, Grate=pass-through for liquid)
                    if (TileRules.IsSolidForLiquid(world, x, y))
                        continue;

                    byte lType = world.LiquidType[idx];

                    // 1. Cross-liquid 4x4 merge check (Shimmer > Honey > Lava > Water)
                    if (LiquidCheck(world, x, y, lType, onTileWashed))
                    {
                        anyVisibleChange = true;
                        if (world.Liquid[idx] == 0 || TileRules.IsSolidForLiquid(world, x, y))
                            continue;
                        amt = world.Liquid[idx];
                    }

                    // 2. Wash fragile tiles (Water/Honey/Shimmer -> CheckWaterDeath; Lava -> CheckLavaDeath; gated by CanKillTile)
                    if (amt > 0 && CheckLiquidWashTile(world, x, y, lType, onTileWashed))
                        anyVisibleChange = true;

                    // 3. Underworld water evaporation (y > UnderworldLayer, strictly greater)
                    if (lType == LiquidWater && y > underworldLayer)
                    {
                        byte evap = amt < 2 ? amt : (byte)2;
                        amt = (byte)(amt - evap);
                        world.Liquid[idx] = amt;
                        if (amt == 0)
                        {
                            world.LiquidType[idx] = 0;
                            world.MarkTileAndNeighborsDirty(x, y);
                            anyVisibleChange = true;
                            continue;
                        }
                        anyVisibleChange = true;
                    }

                    // 4.Lava 3x3 grass scorching
                    if (lType == LiquidLava)
                    {
                        if (ScorchSurroundingGrass(world, x, y))
                            anyVisibleChange = true;
                    }

                    // 5. Viscosity delay throttling for Lava (1/6) and Honey (1/11)
                    if (lType == LiquidLava && !stepLava) continue;
                    if (lType == LiquidHoney && !stepHoney) continue;

                    // 6. Downward pouring
                    int downY = y + 1;
                    int downIdx = world.Index(x, downY);
                    if (!TileRules.IsSolidForLiquid(world, x, downY))
                    {
                        byte downAmt = world.Liquid[downIdx];
                        byte downType = world.LiquidType[downIdx];

                        if (downAmt > 0 && downType != lType)
                        {
                            if (LiquidCheck(world, x, y, lType, onTileWashed))
                                anyVisibleChange = true;
                            continue;
                        }

                        if ((downAmt == 0 || downType == lType) && downAmt < 255)
                        {
                            int transfer = Math.Min((int)amt, 255 - downAmt);
                            if (transfer > 0)
                            {
                                // Vanilla top-off quirk (0x115A9D0): if source is 255 and only 1 unit transferred (254->255), keep source at 255
                                bool retainFullTop = amt == 255 && transfer == 1;
                                world.Liquid[idx] = retainFullTop ? (byte)255 : (byte)(amt - transfer);
                                world.Liquid[downIdx] = (byte)(downAmt + transfer);
                                world.LiquidType[downIdx] = lType;
                                if (world.Liquid[idx] == 0)
                                    world.LiquidType[idx] = 0;

                                if (CheckLiquidWashTile(world, x, downY, lType, onTileWashed))
                                    anyVisibleChange = true;
                                if (lType == LiquidLava)
                                    ScorchSurroundingGrass(world, x, downY);

                                if (transfer >= 4 || world.Liquid[idx] == 0 || world.Liquid[downIdx] == 255)
                                {
                                    world.MarkTileAndNeighborsDirty(x, y);
                                    world.MarkTileAndNeighborsDirty(x, downY);
                                    anyVisibleChange = true;
                                }

                                amt = world.Liquid[idx];
                                if (amt == 0) continue;
                            }
                        }
                    }

                    // 7. Horizontal equalization & ultra-thin film evaporation (liquid < 3 extra -1; settle <= 1 to 0)
                    amt = world.Liquid[idx];
                    if (amt <= 1)
                    {
                        // Settling forced zero for <= 1 residual
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        world.MarkTileAndNeighborsDirty(x, y);
                        anyVisibleChange = true;
                        continue;
                    }

                    int dir = ((x + y + _stepCounter) & 1) == 0 ? 1 : -1;
                    bool flowed = false;
                    if (TryFlowSide(world, x, y, x + dir, y, idx, lType, onTileWashed))
                    {
                        flowed = true;
                        anyVisibleChange = true;
                    }
                    if (world.Liquid[idx] > 1 && TryFlowSide(world, x, y, x - dir, y, idx, lType, onTileWashed))
                    {
                        flowed = true;
                        anyVisibleChange = true;
                    }

                    // Vanilla thin film cleanup when liquid <= 19 on open edge or 254 -> 255 snap
                    byte postAmt = world.Liquid[idx];
                    if (!flowed && postAmt == 254)
                    {
                        world.Liquid[idx] = 255;
                    }
                    else if (!flowed && postAmt <= 1)
                    {
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        world.MarkTileAndNeighborsDirty(x, y);
                        anyVisibleChange = true;
                    }
                }
            }

            return anyVisibleChange;
        }

        /// <summary>
        /// Vanilla Liquid.QuickWater (0x1158B64): instant bottom-up settling bypassing Lava/Honey viscosity delays.
        /// </summary>
        public static void QuickWater(WorldMap world, int verbose = 0)
        {
            if (world != null)
                QuickSettleRegion(world, 2, world.Width - 3, 2, world.Height - 3, playSound: false);
        }

        public static bool QuickSettleRegion(
            WorldMap world,
            int minX,
            int maxX,
            int minY,
            int maxY,
            Action<int, int, ushort> onTileWashed = null, bool playSound = true)
        {
            if (world == null) return false;

            minX = Math.Max(2, minX);
            maxX = Math.Min(world.Width - 3, maxX);
            minY = Math.Max(2, minY);
            maxY = Math.Min(world.Height - 3, maxY);

            int underworldLayer = world.Height - 200;
            bool anyChange = false;

            for (int y = maxY; y >= minY; y--)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int idx = world.Index(x, y);
                    byte amt = world.Liquid[idx];
                    if (amt == 0) continue;
                    if (TileRules.IsSolidForLiquid(world, x, y)) continue;

                    byte lType = world.LiquidType[idx];
                    if (lType == LiquidWater && y > underworldLayer)
                    {
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        world.MarkTileAndNeighborsDirty(x, y);
                        anyChange = true;
                        continue;
                    }

                    if (LiquidCheck(world, x, y, lType, onTileWashed, playSound))
                    {
                        anyChange = true;
                        if (world.Liquid[idx] == 0 || TileRules.IsSolidForLiquid(world, x, y))
                            continue;
                        amt = world.Liquid[idx];
                    }

                    if (lType == LiquidLava)
                        ScorchSurroundingGrass(world, x, y);

                    // Drop vertically as far as possible within bounds
                    int curY = y;
                    while (curY + 1 <= world.Height - 3 && amt > 0)
                    {
                        int dIdx = world.Index(x, curY + 1);
                        if (TileRules.IsSolidForLiquid(world, x, curY + 1))
                            break;

                        byte dAmt = world.Liquid[dIdx];
                        byte dType = world.LiquidType[dIdx];
                        if (dAmt > 0 && dType != lType)
                        {
                            if (LiquidCheck(world, x, curY, lType, onTileWashed, playSound))
                                anyChange = true;
                            amt = world.Liquid[world.Index(x, curY)];
                            break;
                        }
                        if (dAmt >= 255) break;

                        int move = Math.Min((int)amt, 255 - dAmt);
                        int cIdx = world.Index(x, curY);
                        world.Liquid[cIdx] = (byte)(amt - move);
                        if (world.Liquid[cIdx] == 0) world.LiquidType[cIdx] = 0;
                        world.Liquid[dIdx] = (byte)(dAmt + move);
                        world.LiquidType[dIdx] = lType;
                        CheckLiquidWashTile(world, x, curY + 1, lType, onTileWashed);
                        if (lType == LiquidLava)
                            ScorchSurroundingGrass(world, x, curY + 1);
                        world.MarkTileAndNeighborsDirty(x, curY);
                        world.MarkTileAndNeighborsDirty(x, curY + 1);
                        anyChange = true;
                        curY++;
                        amt = world.Liquid[world.Index(x, curY)];
                    }

                    // Horizontal spread at settled Y
                    int sIdx = world.Index(x, curY);
                    byte rem = world.Liquid[sIdx];
                    if (rem > 1)
                    {
                        if (TryFlowSide(world, x, curY, x - 1, curY, sIdx, lType, onTileWashed, playSound)) anyChange = true;
                        if (world.Liquid[sIdx] > 1 && TryFlowSide(world, x, curY, x + 1, curY, sIdx, lType, onTileWashed, playSound)) anyChange = true;
                    }
                    else if (rem == 1)
                    {
                        world.Liquid[sIdx] = 0;
                        world.LiquidType[sIdx] = 0;
                        world.MarkTileAndNeighborsDirty(x, curY);
                        anyChange = true;
                    }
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
            Action<int, int, ushort> onTileWashed = null, bool playSound = true)
        {
            if (world == null || !world.InBounds(x, y)) return false;

            // 1. Full solid non-sloped non-halfbrick early exit (halfBrick and slopes do NOT block merge check!)
            if (TileRules.IsFullSolidBlockForLiquidMerge(world, x, y))
                return false;

            int idx = world.Index(x, y);
            byte selfLiquid = world.Liquid[idx];
            if (selfLiquid == 0) return false;

            bool waterNearby = false;
            bool lavaNearby = false;
            bool honeyNearby = false;
            bool shimmerNearby = false;
            int totalNeighborLiquid = 0;

            // 2. Branch A: Left (x-1, y), Right (x+1, y), Up (x, y-1)
            AccumulateAndZeroCrossNeighbor(world, x - 1, y, thisLiquidType, ref totalNeighborLiquid, ref waterNearby, ref lavaNearby, ref honeyNearby, ref shimmerNearby);
            AccumulateAndZeroCrossNeighbor(world, x + 1, y, thisLiquidType, ref totalNeighborLiquid, ref waterNearby, ref lavaNearby, ref honeyNearby, ref shimmerNearby);
            AccumulateAndZeroCrossNeighbor(world, x, y - 1, thisLiquidType, ref totalNeighborLiquid, ref waterNearby, ref lavaNearby, ref honeyNearby, ref shimmerNearby);

            if (waterNearby || lavaNearby || honeyNearby || shimmerNearby)
            {
                GetLiquidMergeTypes(thisLiquidType, waterNearby, lavaNearby, honeyNearby, shimmerNearby, out ushort mergeTile, out byte mergeType);
                if (totalNeighborLiquid >= 24 && mergeType != thisLiquidType)
                {
                    bool canReplaceSelf = !world.IsActive(x, y) || TileRules.IsObsidianKillTile(world, x, y);
                    if (canReplaceSelf)
                    {
                        if (world.IsActive(x, y))
                        {
                            ushort oldType = world.GetTileType(x, y);
                            world.ClearTile(x, y);
                            onTileWashed?.Invoke(x, y, oldType);
                        }
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        PlaceMergeTile(world, x, y, mergeTile, playSound);
                        return true;
                    }
                }
                world.MarkTileAndNeighborsDirty(x, y);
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

                world.Liquid[idx] = 0;
                world.LiquidType[idx] = 0;
                world.Liquid[downIdx] = 0;
                world.LiquidType[downIdx] = 0;

                int targetY = containerFlag ? y + 1 : y;
                if (!containerFlag && world.IsActive(x, y) && !TileRules.IsObsidianKillTile(world, x, y))
                    targetY = y + 1;

                if (world.IsActive(x, targetY))
                {
                    if (!TileRules.CanKillTile(world, x, targetY))
                    {
                        world.MarkTileAndNeighborsDirty(x, y);
                        world.MarkTileAndNeighborsDirty(x, y + 1);
                        return true;
                    }
                    ushort oldType = world.GetTileType(x, targetY);
                    world.ClearTile(x, targetY);
                    onTileWashed?.Invoke(x, targetY, oldType);
                }

                PlaceMergeTile(world, x, targetY, mergeTile, playSound);
                world.MarkTileAndNeighborsDirty(x, y + 1);
                return true;
            }
            else
            {
                // selfLiquid <= 23: do NOT generate a block; zero out self residual liquid only
                world.Liquid[idx] = 0;
                world.LiquidType[idx] = 0;
                world.MarkTileAndNeighborsDirty(x, y);
                return true;
            }
        }

        private static void AccumulateAndZeroCrossNeighbor(
            WorldMap world,
            int nx,
            int ny,
            byte thisLiquidType,
            ref int totalLiquid,
            ref bool waterNearby,
            ref bool lavaNearby,
            ref bool honeyNearby,
            ref bool shimmerNearby)
        {
            if (!world.InBounds(nx, ny)) return;
            int nIdx = world.Index(nx, ny);
            byte nAmt = world.Liquid[nIdx];
            if (nAmt == 0) return;
            byte nType = world.LiquidType[nIdx];
            if (nType == thisLiquidType) return;

            MarkLiquidTypeFlag(nType, ref waterNearby, ref lavaNearby, ref honeyNearby, ref shimmerNearby);
            totalLiquid += nAmt;
            world.Liquid[nIdx] = 0;
            world.LiquidType[nIdx] = 0;
            world.MarkTileAndNeighborsDirty(nx, ny);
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

        private static void PlaceMergeTile(WorldMap world, int x, int y, ushort mergeTileType, bool playSound)
        {
            world.SetTile(x, y, mergeTileType, active: true);
            TileFraming.FrameNeighborhood(world, x, y);
            world.MarkTileAndNeighborsDirty(x, y);
            if (playSound) SoundManager.PlaySplash(false);
        }

        private static bool TryFlowSide(
            WorldMap world,
            int sx,
            int sy,
            int nx,
            int ny,
            int sIdx,
            byte lType,
            Action<int, int, ushort> onTileWashed, bool playSound = true)
        {
            if (!world.InBounds(nx, ny) || TileRules.IsSolidForLiquid(world, nx, ny))
                return false;

            int nIdx = world.Index(nx, ny);
            byte sAmt = world.Liquid[sIdx];
            byte nAmt = world.Liquid[nIdx];
            byte nType = world.LiquidType[nIdx];

            if (nAmt > 0 && nType != lType)
                return LiquidCheck(world, sx, sy, lType, onTileWashed, playSound);

            // Vanilla horizontal equalization: if source liquid < 3, subtract 1 extra unit so thin films evaporate
            int effSource = sAmt < 3 ? Math.Max(0, sAmt - 1) : sAmt;
            if (sAmt < 3 && effSource != sAmt)
            {
                world.Liquid[sIdx] = (byte)effSource;
                if (effSource == 0)
                {
                    world.LiquidType[sIdx] = 0;
                    world.MarkTileAndNeighborsDirty(sx, sy);
                    return true;
                }
                sAmt = (byte)effSource;
            }

            int diff = sAmt - nAmt;
            if (diff <= 2) return false;

            int flow = (int)Math.Round((sAmt + nAmt) * 0.5, MidpointRounding.ToEven) - nAmt;
            if (flow <= 0) return false;

            world.Liquid[sIdx] = (byte)(sAmt - flow);
            world.Liquid[nIdx] = (byte)(nAmt + flow);
            world.LiquidType[nIdx] = lType;
            if (world.Liquid[sIdx] == 0)
                world.LiquidType[sIdx] = 0;

            bool washed = CheckLiquidWashTile(world, nx, ny, lType, onTileWashed);
            if (lType == LiquidLava)
                ScorchSurroundingGrass(world, nx, ny);

            if (washed || flow >= 4 || nAmt == 0 || world.Liquid[sIdx] == 0)
            {
                world.MarkTileAndNeighborsDirty(sx, sy);
                world.MarkTileAndNeighborsDirty(nx, ny);
                return true;
            }
            return false;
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
            if (!TileRules.CanKillTile(world, tx, ty))
                return false;

            ushort tileType = world.GetTileType(tx, ty);
            world.ClearTile(tx, ty);
            TileFraming.FrameNeighborhood(world, tx, ty);
            onTileWashed?.Invoke(tx, ty, tileType);
            return true;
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

        private static int CountActiveLiquidsInRegion(WorldMap world, int minX, int maxX, int minY, int maxY, int cap)
        {
            int count = 0;
            for (int x = minX; x <= maxX; x++)
            {
                int col = x * world.Height;
                for (int y = minY; y <= maxY; y++)
                {
                    byte amt = world.Liquid[col + y];
                    if (amt > 0 && amt < 255)
                    {
                        count++;
                        if (count >= cap)
                        {
                            AddBuffer(x, y);
                            return count;
                        }
                    }
                }
            }
            return count;
        }

        private static long PackCoord(int x, int y) => ((long)x << 24) | (uint)y;
    }
}
