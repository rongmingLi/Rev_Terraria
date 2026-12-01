using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // Scheduling and solver details remain project approximations, with actual convergence recorded.
        private static void SettleGenerationLiquids(WorldGenerationContext context)
        {
            int budget = Math.Max(1000000, context.World.Width * context.World.Height);
            context.LiquidSettlementConvergence.Add(GenerationLiquidSettler.Settle(context.World, budget));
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
            ValidateGeneratedChests(world);
        }

        private static void ValidateGeneratedChests(WorldMap world)
        {
            foreach (var chest in world.Chests)
            {
                if (!world.InBounds(chest.X + 1, chest.Y + 2) || !CanStandOnSolid(world, chest.X, chest.Y + 2, 2))
                {
                    bool a0 = world.InBounds(chest.X, chest.Y + 2) && world.IsActive(chest.X, chest.Y + 2);
                    ushort t0 = world.InBounds(chest.X, chest.Y + 2) ? world.GetTileType(chest.X, chest.Y + 2) : (ushort)0;
                    bool a1 = world.InBounds(chest.X + 1, chest.Y + 2) && world.IsActive(chest.X + 1, chest.Y + 2);
                    ushort t1 = world.InBounds(chest.X + 1, chest.Y + 2) ? world.GetTileType(chest.X + 1, chest.Y + 2) : (ushort)0;
                    throw new InvalidOperationException($"Generated chest has no support at {chest.X},{chest.Y} (below=({a0}:{t0},{a1}:{t1})).");
                }
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 2; dy++)
                    {
                        int x = chest.X + dx, y = chest.Y + dy;
                        ushort type = world.GetTileType(x, y);
                        if (!world.IsActive(x, y) || (type != TileID.Containers && type != TileID.Containers2))
                            throw new InvalidOperationException($"Generated chest footprint was overwritten at {x},{y} (chest={chest.X},{chest.Y}, active={world.IsActive(x, y)}, type={type}).");
                    }
            }
        }
    }
}
