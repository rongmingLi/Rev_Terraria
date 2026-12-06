using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static void PassSurfaceGrass(WorldMap world, GenerationTerrain terrain)
        {
            int w = world.Width, h = world.Height;
            for (int x = 3; x < w - 3; x++)
            {
                int sy = terrain.GroundAt(x);
                int idx = x * h + sy;
                if ((world.Flags[idx] & 1) == 0) continue;

                // Ensure natural surface 2-tile DirtUnsafe wall buffer is clean even after lakes/caves/slopes
                int wallMinY = Math.Max(5, sy - 8);
                int wallMaxY = Math.Min(h - 5, sy + 2);
                for (int wy = wallMinY; wy <= wallMaxY; wy++)
                {
                    int wIdx = x * h + wy;
                    if (world.WallType[wIdx] == WallID.DirtUnsafe)
                        world.WallType[wIdx] = 0;
                }

                ushort top = world.TileType[idx];
                if (top == TileID.Dirt)
                {
                    world.TileType[idx] = TileID.Grass;
                    top = TileID.Grass;
                }
                else if (top == TileID.Mud)
                {
                    world.TileType[idx] = TileID.JungleGrass;
                    top = TileID.JungleGrass;
                }

                // Spread surface grass along exposed step walls & diagonal water/slope corners
                if (top == TileID.Grass || top == TileID.JungleGrass || top == TileID.CorruptGrass || top == TileID.CrimsonGrass)
                {
                    ushort soilTarget = top == TileID.JungleGrass ? TileID.Mud : TileID.Dirt;
                    int stepMaxY = Math.Min(h - 5, Math.Max(sy, Math.Max(terrain.GroundAt(x - 1), terrain.GroundAt(x + 1))) + 1);
                    for (int gy = sy + 1; gy <= stepMaxY; gy++)
                    {
                        int gIdx = x * h + gy;
                        if ((world.Flags[gIdx] & 1) == 0 || world.TileType[gIdx] != soilTarget)
                            continue;
                        if (HasExposedEightNeighbor(world, x, gy))
                            world.TileType[gIdx] = top;
                    }
                }

            }
        }

        private static void PassTrees(WorldMap world, Random rng, int oceanW, DungeonAccessPath dungeonAccess)
        {
            int maxSurfY = Math.Min(world.Height - 20, Math.Max((int)world.SurfaceLayer + 30, 420));
            int cooldown = 0;
            for (int x = Math.Max(20, oceanW); x < world.Width - Math.Max(20, oceanW); x++)
            {
                if (cooldown > 0) { cooldown--; continue; }
                if (Math.Abs(x - world.SpawnX) <= 6) continue;

                // Scan down to the actual current surface tile (terrain.GroundAt can be stale after caves/dunes/lakes)
                int sy = 5;
                while (sy < maxSurfY && !world.IsActive(x, sy)) sy++;
                if (sy >= maxSurfY || sy <= 15) continue;
                if (dungeonAccess?.BlocksSurfaceVegetation(x, sy) == true) continue;
                if (world.Liquid[world.Index(x, sy - 1)] != 0) continue;

                ushort top = world.GetTileType(x, sy);
                if (!WorldEvolution.IsTreeGrassSoil(top)) continue;

                // Clear any small surface plant at (x, sy-1) before growing tree
                if (world.IsActive(x, sy - 1)) continue;
                if (rng.Next(10) < 7)
                {
                    if (WorldEvolution.TryGrowTree(world, x, sy - 1, rng))
                        cooldown = rng.Next(4, 10);
                }
            }
        }

        private static void PassSurfacePlants(WorldMap world, Random rng, GenerationTerrain terrain, int oceanW)
        {
            for (int x = oceanW; x < world.Width - oceanW; x++)
            {
                int sy = terrain.GroundAt(x);
                if (Math.Abs(x - world.SpawnX) <= 4 || world.Liquid[world.Index(x, sy - 1)] != 0) continue;
                if (world.GetTileType(x, sy) == TileID.Grass && !world.IsActive(x, sy - 1) && rng.Next(4) == 0)
                    world.SetTile(x, sy - 1, TileID.Plants, frameX: (short)(rng.Next(8) * 18));
            }
        }

        private static bool HasExposedEightNeighbor(WorldMap world, int x, int y)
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
