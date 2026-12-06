using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class LiquidSim
    {
        internal sealed class Runtime : IDisposable
        {
            private const int BatchesPerRound = 10;
            private const int StillRounds = 8;
            private const int ActiveCapacity = 25000;
            private const int MaxActive = ActiveCapacity - 1;
            private const int MaxBuffered = 49997;
            private const int PanicThreshold = 45000;
            private const int PanicWait = 3601;

            private struct ActiveCell
            {
                public int Index;
                public int Delay;
                public int Still;
                public bool Skip;
            }

            private readonly WorldMap world;
            private readonly bool playSound;
            private readonly bool settling;
            private readonly int? generationLavaLine;
            private readonly List<ActiveCell> active = new List<ActiveCell>();
            private readonly Dictionary<int, int> activeSlots = new Dictionary<int, int>();
            private readonly List<int> overflow = new List<int>();
            private readonly HashSet<int> buffered = new HashSet<int>();
            private int batch;
            private int panicTicks;
            private int panicRow = -1;
            private int stuckRounds;
            private int lastActiveCount;
            private double elapsed;
            private bool writingLiquid;
            private readonly GenerationRandom random;

            internal Runtime(WorldMap world, bool playSound = true) : this(world, playSound, settling: false) { }

            internal Runtime(WorldMap world, bool playSound, bool settling, int? generationLavaLine = null)
            {
                this.world = world;
                this.playSound = playSound;
                this.settling = settling;
                this.generationLavaLine = generationLavaLine;
                random = new GenerationRandom(GenerationSeed.Translate(world.SeedText));
                Seed(waterCheck: settling);
                world.TileChanged += WakeNeighbors;
            }

            internal bool HasWork => active.Count != 0 || overflow.Count != 0 || panicRow >= 3;
            internal int PendingCount => active.Count + overflow.Count;

            public void Dispose() => world.TileChanged -= WakeNeighbors;

            internal void Recheck()
            {
                ClearQueues();
                Seed(waterCheck: true);
            }

            private void Seed(bool waterCheck)
            {
                int border = waterCheck ? 1 : 5;
                for (int y = world.Height - border - 1; y >= border; y--)
                    for (int x = border; x < world.Width - border; x++)
                    {
                        int index = world.Index(x, y);
                        if (world.Liquid[index] == 0) continue;
                        if (waterCheck)
                        {
                            if (IsLiquidBlocked(world, x, y, settling))
                            {
                                if (world.GetTileType(x, y) != TileID.Bubble) WriteLiquid(x, y, 0, LiquidWater);
                                continue;
                            }
                            CheckLiquidWashTile(world, x, y, world.LiquidType[index], onTileWashed: null);
                            // WaterCheck (0x18e6af8) tops up nearly full, open lower cells during the scan.
                            byte below = world.Liquid[index + 1];
                            if (below < 255 && !IsLiquidBlocked(world, x, y + 1, settling))
                            {
                                if (below >= 251) WriteLiquid(x, y + 1, 255, world.LiquidType[index + 1]);
                                else Add(x, y);
                            }
                            byte amount = world.Liquid[index];
                            if ((world.Liquid[index - world.Height] != amount && !IsLiquidBlocked(world, x - 1, y, settling)) ||
                                (world.Liquid[index + world.Height] != amount && !IsLiquidBlocked(world, x + 1, y, settling)))
                                Add(x, y);
                        }
                        if (world.InWorld(x, y, 5) && NeedsUpdate(world, x, y, settling))
                            Add(x, y);
                    }
            }

            internal void Advance(float seconds, Action<int, int, ushort> onTileWashed)
            {
                // WorldGen.UpdateWorld invokes Liquid.UpdateLiquid every other world tick.
                const double step = 2.0 / TerrariaPhysics.TicksPerSecond;
                elapsed = Math.Min(elapsed + seconds, 4 * step);
                while (elapsed >= step)
                {
                    elapsed -= step;
                    Tick(onTileWashed);
                }
            }

            internal void Tick(Action<int, int, ushort> onTileWashed)
            {
                if (!HasWork) return;

                if (panicRow < 3)
                {
                    panicTicks = overflow.Count >= PanicThreshold ? panicTicks + 1 : 0;
                    if (panicTicks >= PanicWait)
                    {
                        ClearQueues();
                        panicRow = world.Height - 3;
                    }
                }

                if (panicRow >= 3)
                {
                    for (int count = 0; count < 5 && panicRow >= 3; count++, panicRow--)
                        QuickSettleRegion(world, 4, world.Width - 5, panicRow, panicRow, onTileWashed, playSound, settling,
                            generationLavaLine);
                    if (panicRow < 3) Recheck();
                    return;
                }

                // Liquid.UpdateLiquid (0x115d150) divides capacity, then clips to the live count.
                const int stride = ActiveCapacity / BatchesPerRound;
                int start = stride * batch;
                int end = ++batch == BatchesPerRound ? active.Count : stride * batch;
                if (end > active.Count)
                {
                    end = active.Count;
                    batch = BatchesPerRound;
                }
                for (int slot = start; slot < end; slot++)
                    UpdateActiveCell(slot, onTileWashed);

                if (batch == BatchesPerRound)
                    FinishRound(onTileWashed);
            }

            private void ClearQueues()
            {
                active.Clear();
                activeSlots.Clear();
                overflow.Clear();
                buffered.Clear();
                batch = panicTicks = stuckRounds = lastActiveCount = 0;
            }

            private void UpdateActiveCell(int slot, Action<int, int, ushort> onTileWashed)
            {
                ActiveCell cell = active[slot];
                int x = cell.Index / world.Height, y = cell.Index % world.Height;
                byte oldAmount = world.Liquid[cell.Index];
                if (cell.Skip && !settling)
                {
                    cell.Skip = false;
                }
                else if (oldAmount == 0 || IsLiquidBlocked(world, x, y, settling))
                {
                    cell.Still = StillRounds;
                }
                else
                {
                    byte type = world.LiquidType[cell.Index];
                    if (type == LiquidWater && y > world.Height - 200 && oldAmount <= 2)
                    {
                        WriteLiquid(x, y, 0, type);
                        cell.Still = StillRounds;
                        active[slot] = cell;
                        return;
                    }
                    int delay = type == LiquidLava ? 6 : type == LiquidHoney ? 11 : 1;
                    bool canFlow = settling || ++cell.Delay >= delay;
                    bool fell = UpdateCell(x, y, type, canFlow, onTileWashed);
                    if (canFlow)
                    {
                        cell.Delay = 0;
                        byte newAmount = world.Liquid[cell.Index];
                        if (settling && oldAmount == 255 && newAmount == 254)
                        {
                            WriteLiquid(x, y, 255, world.LiquidType[cell.Index]);
                            newAmount = 255;
                        }
                        // A drained source keeps its skip flag until the next batch visits it.
                        cell.Still = newAmount == oldAmount ? cell.Still + 1 : 0;
                        if (newAmount != oldAmount) Add(x, y - 1);
                    }
                    if (fell && !settling)
                    {
                        cell.Skip = true;
                        if (activeSlots.TryGetValue(cell.Index + 1, out int lowerSlot))
                        {
                            ActiveCell lower = active[lowerSlot];
                            lower.Skip = true;
                            active[lowerSlot] = lower;
                        }
                    }
                }
                active[slot] = cell;
            }

            private void FinishRound(Action<int, int, ushort> onTileWashed)
            {
                batch = 0;
                for (int slot = active.Count - 1; slot >= 0; slot--)
                    if (active[slot].Still >= StillRounds)
                    {
                        int index = active[slot].Index;
                        if (world.Liquid[index] == 254)
                            WriteLiquid(index / world.Height, index % world.Height, 255, world.LiquidType[index]);
                        Retire(slot, force: false, onTileWashed);
                    }

                // Advance buffered cells only after stable entries have freed active slots.
                while (overflow.Count > 0 && active.Count < MaxActive)
                {
                    int index = overflow[0];
                    int last = overflow.Count - 1;
                    overflow[0] = overflow[last];
                    overflow.RemoveAt(last);
                    buffered.Remove(index);
                    Add(index / world.Height, index % world.Height);
                }

                int count = active.Count;
                if (count != 0 && Math.Abs(count - lastActiveCount) < 50)
                {
                    if (++stuckRounds >= 10000)
                    {
                        for (int slot = count - 1; slot >= 0; slot--)
                            Retire(slot, force: true, onTileWashed);
                        stuckRounds = 0;
                    }
                }
                else
                {
                    stuckRounds = 0;
                    lastActiveCount = count;
                }
            }

            private void Retire(int slot, bool force, Action<int, int, ushort> onTileWashed)
            {
                int index = active[slot].Index;
                int x = index / world.Height, y = index % world.Height;
                int amount = world.Liquid[index];
                byte type = world.LiquidType[index];
                bool blocked = IsLiquidBlocked(world, x, y, settling);
                if (!force && !blocked && amount > 19 && world.Liquid[index + 1] < 255 &&
                    !IsLiquidBlocked(world, x, y + 1, settling) && !IsLiquidBlocked(world, x, y - 1, settling))
                {
                    ActiveCell cell = active[slot];
                    cell.Still = 0;
                    active[slot] = cell;
                    return;
                }

                if (amount <= 1)
                {
                    WriteLiquid(x, y, 0, type);
                    ClearOrWake(x - 1);
                    ClearOrWake(x + 1);
                }
                else if (amount <= 19 && !blocked &&
                    (HasLessOpenLiquid(x - 1) || HasLessOpenLiquid(x + 1) ||
                     (world.Liquid[index + 1] < 255 && !IsLiquidBlocked(world, x, y + 1, settling))))
                {
                    WriteLiquid(x, y, 0, type);
                }

                if (world.Liquid[index] < 250) Add(x, y - 1);
                if (world.Liquid[index] != 0)
                {
                    WakeUnevenSide(x - 1);
                    WakeUnevenSide(x + 1);
                }
                if (!blocked && world.Liquid[index] > 0 && type != LiquidWater)
                {
                    LiquidCheck(world, x, y, type, onTileWashed, playSound, settling, generationLavaLine.HasValue);
                    if (type == LiquidLava) ScorchSurroundingGrass(world, x, y);
                }

                // Vanilla Liquid.DelWater parity: validate aquatic flora (lily pads/coral) & lava-vulnerable herbs on settle.
                if (!settling && world.IsActive(x, y))
                {
                    ushort retiredTile = world.GetTileType(x, y);
                    byte finalAmount = world.Liquid[index];
                    byte finalType = world.LiquidType[index];
                    if (retiredTile == TileID.LilyPad && (finalAmount == 0 || finalType != LiquidWater))
                    {
                        RemoveWashedObject(world, x, y, onTileWashed);
                    }
                    else if (retiredTile == TileID.Coral && (finalAmount == 0 || finalType == LiquidLava))
                    {
                        RemoveWashedObject(world, x, y, onTileWashed);
                    }
                    else if (TileRules.IsHerbTile(retiredTile) && finalAmount > 0 && finalType == LiquidLava &&
                             world.FrameX[index] / 18 != 5)
                    {
                        RemoveWashedObject(world, x, y, onTileWashed);
                    }
                }

                int last = active.Count - 1;
                activeSlots.Remove(index);
                if (slot != last)
                {
                    active[slot] = active[last];
                    activeSlots[active[slot].Index] = slot;
                }
                active.RemoveAt(last);

                bool HasLessOpenLiquid(int column) => world.Liquid[world.Index(column, y)] < amount &&
                    !IsLiquidBlocked(world, column, y, settling);

                void ClearOrWake(int column)
                {
                    if (world.Liquid[world.Index(column, y)] <= 1)
                        WriteLiquid(column, y, 0, LiquidWater);
                    else
                        Add(column, y);
                }

                void WakeUnevenSide(int column)
                {
                    int neighbor = world.Liquid[world.Index(column, y)];
                    if (neighbor > 0 && neighbor < 250 && neighbor != world.Liquid[index]) Add(column, y);
                }
            }

            private bool UpdateCell(int x, int y, byte type, bool canFlow, Action<int, int, ushort> onTileWashed)
            {
                WakeLiquidReactions(x, y, type);
                if (type != LiquidWater)
                    LiquidCheck(world, x, y, type, onTileWashed, playSound, settling, generationLavaLine.HasValue);
                int index = world.Index(x, y);
                int amount = world.Liquid[index];
                if (amount == 0 || IsLiquidBlocked(world, x, y, settling)) return false;
                type = world.LiquidType[index];

                if (!settling) CheckLiquidWashTile(world, x, y, type, onTileWashed);
                if (type == LiquidWater && y > world.Height - 200)
                {
                    amount = Math.Max(0, amount - 2);
                    WriteLiquid(x, y, (byte)amount, type);
                }
                if (!canFlow || amount == 0) return false;

                bool fell = false;
                if (CanShareLiquid(world, x, y + 1, type, settling))
                {
                    int below = world.Liquid[index + 1];
                    int transfer = Math.Min(amount, byte.MaxValue - below);
                    if (transfer > 0)
                    {
                        fell = true;
                        int remaining = amount - transfer;
                        // Keep the one-unit snap. Refilling larger transfers here makes a
                        // full column feed the same lateral depression every settling scan.
                        if (amount == 255 && remaining == 254) remaining = 255;
                        WriteLiquid(x, y, (byte)remaining, type);
                        WriteLiquid(x, y + 1, (byte)(below + transfer), type);
                        Add(x, y + 1);
                        if (!(amount == 255 && transfer == 1) && (!settling || remaining < 251))
                        {
                            Add(x - 1, y);
                            Add(x + 1, y);
                        }
                        if (!settling) CheckLiquidWashTile(world, x, y + 1, type, onTileWashed);
                    }
                }

                if (world.Liquid[index] > 0)
                    BalanceLiquidNeighbors(x, y, type);
                return fell;
            }

            private void WakeLiquidReactions(int x, int y, byte type)
            {
                // Liquid.Update (0x115a408–0x115a79c) wakes other liquids in reaction order.
                if (type == LiquidLava) return;
                int index = world.Index(x, y);
                int left = index - world.Height, right = index + world.Height;
                WakeKind(LiquidLava);
                if (type == LiquidHoney) return;
                WakeKind(LiquidHoney);
                if (type == LiquidWater) WakeKind(LiquidShimmer);

                void WakeKind(byte kind)
                {
                    if (HasLiquid(left, kind)) Add(x - 1, y);
                    if (HasLiquid(right, kind)) Add(x + 1, y);
                    if (HasLiquid(index - 1, kind)) Add(x, y - 1);
                    if (HasLiquid(index + 1, kind)) Add(x, y + 1);
                }

                bool HasLiquid(int neighbor, byte kind) => world.LiquidType[neighbor] == kind && world.Liquid[neighbor] != 0;
            }

            private void BalanceLiquidNeighbors(int x, int y, byte type)
            {
                bool openLeft = CanShareLiquid(world, x - 1, y, type, settling);
                bool openRight = CanShareLiquid(world, x + 1, y, type, settling);
                if (!openLeft && !openRight) return;

                int left = openLeft ? 1 : 0, right = openRight ? 1 : 0;
                // Liquid.Update (0x115ae78–0x115b3e8) uses only the adjacent cell at a
                // one-sided edge. With both sides open, the outer cells must already hold this liquid.
                if (openLeft && openRight)
                {
                    if (IsWetAndShareable(x - 2)) left++;
                    if (IsWetAndShareable(x + 2)) right++;
                    if (left == 2 && right == 2 && IsWetAndShareable(x - 3) && IsWetAndShareable(x + 3))
                        left = right = 3;
                }

                int index = world.Index(x, y);
                int center = world.Liquid[index];
                int count = left + right + 1;
                int total = center - (center < 3 ? 1 : 0);
                int minNeighbor = 255, maxNeighbor = 0;
                for (int column = x - left; column <= x + right; column++)
                {
                    if (column == x) continue;
                    int amount = world.Liquid[world.Index(column, y)];
                    minNeighbor = Math.Min(minNeighbor, amount);
                    maxNeighbor = Math.Max(maxNeighbor, amount);
                    total += amount;
                }
                if (center >= 3 && minNeighbor == center && maxNeighbor == center && !(count == 3 && center == 254)) return;

                byte level = (byte)Math.Clamp((int)Math.Round((double)total / count, MidpointRounding.ToEven), 0, 255);
                if (count == 3 && level == 254 && random.Next(30) == 0) level = 255;

                // Keeping this cell unchanged below a liquid column also leaves its settled neighbors asleep.
                if (count >= 5 && minNeighbor == level && maxNeighbor == level && world.Liquid[index - 1] != 0) return;
                bool centerChanges = center != level && !(settling && center == 255 && level == 254);
                for (int distance = 1; distance <= Math.Max(left, right); distance++)
                {
                    if (distance <= left) ApplyToNeighbor(x - distance);
                    if (distance <= right) ApplyToNeighbor(x + distance);
                }

                if (centerChanges) WriteLiquid(x, y, level, type);

                bool IsWetAndShareable(int column) => CanShareLiquid(world, column, y, type, settling) &&
                    world.Liquid[world.Index(column, y)] > 0;

                void ApplyToNeighbor(int column)
                {
                    int amount = world.Liquid[world.Index(column, y)];
                    // Settling already preserves a full center against a one-unit
                    // drop. Apply the same rule when this cell is updated from the side.
                    if (settling && amount == 255 && level == 254) return;
                    if (amount != level)
                    {
                        WriteLiquid(column, y, level, type);
                        Add(column, y);
                        if (level < amount) Add(column, y - 1);
                    }
                    else if (centerChanges)
                    {
                        Add(column, y);
                    }
                }
            }

            private void WakeNeighbors(int x, int y)
            {
                if (writingLiquid || panicRow >= 3) return;
                Add(x, y);
                Add(x, y - 1);
                Add(x, y + 1);
                for (int offset = 1; offset <= 3; offset++)
                {
                    Add(x - offset, y);
                    Add(x + offset, y);
                }
            }

            private void WriteLiquid(int x, int y, byte amount, byte type)
            {
                writingLiquid = true;
                try { world.SetLiquid(x, y, amount, type); }
                finally { writingLiquid = false; }
            }

            private void Add(int x, int y)
            {
                if (!world.InWorld(x, y, 5)) return;
                int index = world.Index(x, y);
                if (world.Liquid[index] == 0 || IsLiquidBlocked(world, x, y, settling) ||
                    activeSlots.ContainsKey(index) || buffered.Contains(index))
                    return;
                if (active.Count >= MaxActive)
                {
                    if (overflow.Count < MaxBuffered)
                    {
                        buffered.Add(index);
                        overflow.Add(index);
                    }
                    return;
                }
                activeSlots.Add(index, active.Count);
                active.Add(new ActiveCell { Index = index });
            }
        }

        private static bool IsLiquidBlocked(WorldMap world, int x, int y, bool settling)
        {
            if (!world.InBounds(x, y)) return true;
            ushort tile = world.GetTileType(x, y);
            if (tile is TileID.Boulder or TileID.RollingCactus or TileID.BouncyBoulder or
                (>= TileID.RainbowBoulder and <= TileID.BoulderThatSpawnsPet))
                return false;
            if (settling && (tile is TileID.ClosedDoor or TileID.MushroomBlock or TileID.LivingWood or TileID.LeafBlock))
                return false;
            return TileRules.IsSolidForLiquid(world, x, y);
        }

        private static bool NeedsUpdate(WorldMap world, int x, int y, bool settling)
        {
            if (IsLiquidBlocked(world, x, y, settling)) return false;
            int index = world.Index(x, y);
            int amount = world.Liquid[index];
            byte type = world.LiquidType[index];
            if (amount <= 1 || (type == LiquidWater && y > world.Height - 200) ||
                (world.IsActive(x, y) && (type == LiquidLava
                    ? TileRules.CheckLavaDeath(world, x, y) : TileRules.CheckWaterDeath(world, x, y))))
                return true;

            if (type != LiquidWater && world.Liquid[index - 1] != 0 && world.LiquidType[index - 1] != type)
                return true;

            if (world.InWorld(x, y + 1, 2) && !IsLiquidBlocked(world, x, y + 1, settling) &&
                (world.Liquid[index + 1] < byte.MaxValue || world.LiquidType[index + 1] != type))
                return true;

            return NeedsSideUpdate(x - 1) || NeedsSideUpdate(x + 1);

            bool NeedsSideUpdate(int nx)
            {
                if (!world.InWorld(nx, y, 2) || IsLiquidBlocked(world, nx, y, settling)) return false;
                int neighbor = world.Index(nx, y);
                int nearby = world.Liquid[neighbor];
                if (amount > nearby || (nearby != 0 && world.LiquidType[neighbor] != type)) return true;
                int far = nx + (nx - x);
                return nearby > 0 && CanShareLiquid(world, far, y, type, settling) &&
                    amount > world.Liquid[world.Index(far, y)];
            }
        }

        private static bool CanShareLiquid(WorldMap world, int x, int y, byte type, bool settling = false)
        {
            if (!world.InWorld(x, y, 2) || IsLiquidBlocked(world, x, y, settling)) return false;
            int index = world.Index(x, y);
            return world.Liquid[index] == 0 || world.LiquidType[index] == type;
        }

    }
}
