using System;

namespace TerrariaMod.World
{
    /// <summary>QuickWater, WaterCheck, and active-liquid updates for world generation and loading.</summary>
    public static class GenerationLiquidSettler
    {
        public static bool Settle(WorldMap world, int maxUpdates = 250000, int? generationLavaLine = null)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (maxUpdates < 1) throw new ArgumentOutOfRangeException(nameof(maxUpdates));

            LiquidSim.QuickWater(world, generationLavaLine: generationLavaLine);

            using var liquids = new LiquidSim.Runtime(world, playSound: false, settling: true,
                generationLavaLine: generationLavaLine);
            const int MaxScans = 10;
            bool changed = false;
            void MarkChanged(int x, int y) => changed = true;
            world.TileChanged += MarkChanged;
            try
            {
                for (int scan = 0; scan < MaxScans && liquids.HasWork; scan++)
                {
                    changed = false;
                    int allowance = Math.Min(maxUpdates, Math.Max(8, liquids.PendingCount * 5));
                    for (int update = 0; update < allowance && liquids.HasWork; update++)
                    {
                        liquids.Tick(onTileWashed: null);
                        maxUpdates--;
                    }

                    if (maxUpdates == 0) break;
                    if (liquids.HasWork || changed) liquids.Recheck();
                }
                return !liquids.HasWork;
            }
            finally { world.TileChanged -= MarkChanged; }
        }
    }
}
