using System;
using System.Collections.Generic;

namespace TerrariaMod.World
{
    /// <summary>Generation-only work queue around the existing liquid solver; never uses its runtime buffer.</summary>
    public static class GenerationLiquidSettler
    {
        public static bool Settle(WorldMap world, int maxChunkUpdates = 250000)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (maxChunkUpdates < 1) throw new ArgumentOutOfRangeException(nameof(maxChunkUpdates));
            int rows = world.ChunksY;
            var queue = new Queue<int>();
            var queued = new bool[world.ChunksX * rows];
            int applyingKey = -1;
            var before = new ushort[(WorldMap.ChunkSize + 2) * (WorldMap.ChunkSize + 2)];
            void Enqueue(int cx, int cy)
            {
                if (cx < 0 || cy < 0 || cx >= world.ChunksX || cy >= rows) return;
                int key = cx * rows + cy;
                if (key == applyingKey) return;
                if (!queued[key]) { queued[key] = true; queue.Enqueue(key); }
            }
            void Changed(int x, int y)
            {
                for (int cx = Math.Max(0, x - 1) / WorldMap.ChunkSize; cx <= Math.Min(world.Width - 1, x + 1) / WorldMap.ChunkSize; cx++)
                    for (int cy = Math.Max(0, y - 1) / WorldMap.ChunkSize; cy <= Math.Min(world.Height - 1, y + 1) / WorldMap.ChunkSize; cy++)
                        Enqueue(cx, cy);
            }
            for (int x = 2; x < world.Width - 2; x++)
                for (int y = 2; y < world.Height - 2; y++)
                    if (world.Liquid[world.Index(x, y)] != 0) Enqueue(x / WorldMap.ChunkSize, y / WorldMap.ChunkSize);
            // The quick solver may drop liquid below its requested rectangle. Dirty notifications
            // capture those distant writes. A one-tile halo also catches small, unnotified side flows.
            world.ChunkDirty += Enqueue;
            try
            {
                for (int count = 0; queue.Count > 0 && count < maxChunkUpdates; count++)
                {
                    int key = queue.Dequeue(); queued[key] = false;
                    int cx = key / rows, cy = key % rows;
                    int x0 = Math.Max(2, cx * WorldMap.ChunkSize);
                    int x1 = Math.Min(world.Width - 3, (cx + 1) * WorldMap.ChunkSize - 1);
                    int y0 = Math.Max(2, cy * WorldMap.ChunkSize);
                    int y1 = Math.Min(world.Height - 3, (cy + 1) * WorldMap.ChunkSize - 1);
                    if (x0 > x1 || y0 > y1) continue;
                    int index = 0;
                    for (int x = x0 - 1; x <= x1 + 1; x++)
                        for (int y = y0 - 1; y <= y1 + 1; y++)
                        {
                            int tile = world.Index(x, y);
                            before[index++] = (ushort)(world.Liquid[tile] | world.LiquidType[tile] << 8);
                        }
                    applyingKey = key;
                    BalanceSupportedRuns(world, x0, x1, y0, y1);
                    LiquidSim.QuickSettleRegion(world, x0, x1, y0, y1, playSound: false);
                    applyingKey = -1;
                    index = 0;
                    for (int x = x0 - 1; x <= x1 + 1; x++)
                        for (int y = y0 - 1; y <= y1 + 1; y++)
                        {
                            int tile = world.Index(x, y);
                            if (before[index++] != (world.Liquid[tile] | world.LiquidType[tile] << 8)) Changed(x, y);
                        }
                }
                return queue.Count == 0;
            }
            finally { world.ChunkDirty -= Enqueue; }
        }

        // Bulk equalization avoids thousands of one-cell diffusion sweeps across an ocean.
        // This is a project approximation of quick settling, not a recovered native formula.
        // Only connected runs with a solid/full-liquid floor and a single liquid kind participate.
        private static void BalanceSupportedRuns(WorldMap world, int x0, int x1, int y0, int y1)
        {
            for (int y = y1; y >= y0; y--)
                for (int x = x0; x <= x1; x++)
                {
                    int index = world.Index(x, y);
                    if (world.Liquid[index] == 0) continue;
                    byte kind = world.LiquidType[index];
                    if (!CanBalance(world, x, y, kind)) continue;
                    int left = x, right = x;
                    while (left > 2 && CanBalance(world, left - 1, y, kind)) left--;
                    while (right < world.Width - 3 && CanBalance(world, right + 1, y, kind)) right++;
                    int total = 0;
                    for (int cell = left; cell <= right; cell++) total += world.Liquid[world.Index(cell, y)];
                    int amount = total / (right - left + 1), remainder = total % (right - left + 1);
                    for (int cell = left; cell <= right; cell++)
                    {
                        int tile = world.Index(cell, y);
                        byte value = (byte)(amount + (cell - left < remainder ? 1 : 0));
                        byte type = value == 0 ? (byte)0 : kind;
                        if (world.Liquid[tile] == value && world.LiquidType[tile] == type) continue;
                        world.Liquid[tile] = value; world.LiquidType[tile] = type;
                        world.MarkTileAndNeighborsDirty(cell, y);
                    }
                    x = right;
                }
        }

        private static bool CanBalance(WorldMap world, int x, int y, byte kind)
        {
            // Active non-solid objects must go through the solver's wash/mix rules.
            if (y >= world.Height - 3 || world.IsActive(x, y)) return false;
            int tile = world.Index(x, y), below = tile + 1;
            if (world.Liquid[tile] != 0 && world.LiquidType[tile] != kind) return false;
            return TileRules.IsSolidForLiquid(world, x, y + 1) ||
                (world.Liquid[below] == 255 && world.LiquidType[below] == kind);
        }
    }
}
