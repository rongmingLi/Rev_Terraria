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
            }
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

        public static bool TryGrowTree(WorldMap world, int sx, int sy)
        {
            if (world == null || !world.InBounds(sx, sy + 1)) return false;
            if (world.GetTileType(sx, sy + 1) != TileID.Grass) return false;

            int height = Rng.Next(7, 13);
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
                short fx = 0;
                short fy = (short)(Rng.Next(0, 3) * 22);
                if (h == 0)
                    fx = (short)(Rng.Next(0, 3) * 22); // root flare
                world.SetTile(sx, ty, TileID.Trees, active: true, frameX: fx, frameY: fy);

                // Occasional side branch
                if (h >= 2 && h < height - 2 && Rng.Next(4) == 0)
                {
                    int side = Rng.Next(2) == 0 ? -1 : 1;
                    int bx = sx + side;
                    if (world.InBounds(bx, ty) && !world.IsActive(bx, ty))
                    {
                        short bfx = side < 0 ? (short)44 : (short)66;
                        short bfy = (short)(198 + Rng.Next(0, 3) * 22);
                        world.SetTile(bx, ty, TileID.Trees, active: true, frameX: bfx, frameY: bfy);
                    }
                }
            }

            // Canopy sentinel at top
            int topY = sy - height;
            short topFy = (short)(198 + Rng.Next(0, 3) * 22);
            world.SetTile(sx, topY, TileID.Trees, active: true, frameX: 22, frameY: topFy);
            world.MarkTileAndNeighborsDirty(sx, topY);
            world.MarkTileAndNeighborsDirty(sx, sy);
            return true;
        }
    }
}
