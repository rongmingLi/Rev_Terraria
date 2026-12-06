using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // Pass 053: SettleLiquids (0x194902c)
        private static void PassSettleLiquids(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            double oceanLevel = OceanLevel(world);
            for (int y = 0; y <= oceanLevel && y < world.Height; y++)
            {
                for (int x = 0; x < world.Width; x++)
                {
                    if (OceanDepths(world, x, y))
                        world.LiquidType[world.Index(x, y)] = 0;
                }
            }
            SettleGenerationLiquids(context);
        }

        // 1:1 Pass 054: RemoveSurfaceWaterAboveSand (0x194b830)
        private static void PassRemoveSurfaceWaterAboveSand(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            for (int x = 400; x < world.Width - 400; x++)
            {
                int y = 100;
                while (y < context.WorldSurface - 1.0 && y < world.Height - 5 && !world.IsActive(x, y))
                    y++;

                ushort type = world.GetTileType(x, y);
                if (type == 53 || type == 151 || type == 396 || type == 397 || type == 404 || type == 407)
                {
                    for (int curY = y - 1; curY >= 100; curY--)
                    {
                        if (world.IsActive(x, curY)) break;
                        world.Liquid[world.Index(x, curY)] = 0;
                    }
                }
            }
        }

        // 1:1 Pass 055: Oasis (0x194ba78)
        private static void PassOasis(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.RoundLandmassesSecretSeed || context.NoSurfaceSecretSeed ||
                (context.NotTheBeesWorldGen && !context.DontStarveWorldGen))
                return;

            var world = context.World;
            var rng = context.Random;
            int num = world.Width / 2100 + rng.Next(2);
            int minX = context.OceanWidth + 300;
            if (minX >= world.Width - minX) return;

            for (int i = 0; i < num; i++)
            {
                int attempts = world.Width * 2;
                while (attempts > 0)
                {
                    attempts--;
                    int x = rng.Next(minX, world.Width - minX);
                    int y = rng.Next(100, Math.Max(101, context.WorldSurface));
                    if (PlaceOasis(context, x, y))
                        break;
                }
            }
        }

        private static bool PlaceOasis(WorldGenerationContext context, int x, int y)
        {
            var world = context.World;
            var rng = context.Random;
            if (!world.InWorld(x, y, 20) || world.IsActive(x, y) || world.GetWallType(x, y) != 0)
                return false;

            while (!world.IsActive(x, y) && world.GetWallType(x, y) == 0 && y <= context.WorldSurface && y < world.Height - 20)
                y++;

            if (y > context.WorldSurface - 10.0 || world.GetTileType(x, y) != TileID.Sand)
                return false;

            for (int i = 0; i < context.NumOasis; i++)
            {
                double dist = Math.Sqrt((context.OasisPosition[i].X - x) * (double)(context.OasisPosition[i].X - x) +
                                        (context.OasisPosition[i].Y - y) * (double)(context.OasisPosition[i].Y - y));
                if (dist < 350.0) return false;
            }

            int width = rng.Next(45, 61);
            int height = context.OasisHeight;

            for (int cx = Math.Max(5, x - (width + 50)); cx <= Math.Min(world.Width - 6, x + (width + 50)); cx++)
            {
                int distX = Math.Abs(cx - x);
                for (int dy = -height; dy <= height + 3; dy++)
                {
                    if (!world.InWorld(cx, y + dy, 2)) continue;
                    if (!world.IsActive(cx, y + dy))
                    {
                        if ((world.Liquid[world.Index(cx, y + dy)] != 0 || world.GetWallType(cx, y + dy) != 0) &&
                            distX < width && (dy < 0 ? height : dy) < height / 2)
                            return false;
                    }
                    else if (IsTileSolid(world.GetTileType(cx, y + dy)))
                    {
                        ushort t = world.GetTileType(cx, y + dy);
                        if ((t == 151 || t == 397) && distX < width && (dy < 0 ? height : dy) < height / 2)
                            return false;
                        if (t != TileID.Sand) return false;
                    }
                }
            }

            int offset = 0;
            while (offset <= 20)
            {
                int checkY = y + offset + 5;
                if (world.InWorld(x - width, checkY, 2) && world.InWorld(x + width, checkY, 2) &&
                    world.IsActive(x - width, checkY) && world.GetWallType(x - width, checkY) == 0 &&
                    world.IsActive(x + width, checkY) && world.GetWallType(x + width, checkY) == 0)
                    offset++;
                else break;
            }
            y += offset;

            int minX = Math.Max(1, x - width * 3);
            int maxX = Math.Min(world.Width - 1, x + width * 3);
            int maxY = Math.Min(world.Height - 1, y + height * 3);
            int minY = Math.Max(1, y - height * 4);
            double halfWidth = width / 2;
            double normDiv = Math.Max(1, maxX - x);

            for (int i = minX; i < maxX; i++)
            {
                double dx = Math.Abs(i - x);
                double d2 = dx * 0.7;
                double d8 = d2 * d2;
                double d0 = (1.0 - dx / normDiv) * 2.3;
                d0 *= d0; d0 *= d0;

                for (int j = minY; j < maxY; j++)
                {
                    int dy = (y - j < 0) ? (y - minY) : (y - j);
                    double dist = Math.Sqrt(d8 + dy * 1.35 * (dy * 1.35));
                    double threshold = (rng.NextDouble() * 0.04 + 0.53) * halfWidth;

                    if (context.DungeonAccess?.Contains(world, i, j) == true) continue;
                    if (dist < threshold)
                    {
                        world.ClearTile(i, j);
                        int idx = world.Index(i, j);
                        if (y - j == 1) world.Liquid[idx] = 127;
                        else if (j > y + 1) world.Liquid[idx] = 255;
                        world.LiquidType[idx] = 0;
                    }
                    else if (j < y)
                    {
                        if (halfWidth < threshold + d0 * (dy * 3) && world.GetTileType(i, j) == TileID.Sand)
                            world.ClearTile(i, j);
                    }
                    else if (world.GetWallType(i, j) == 0)
                    {
                        if (d2 >= threshold + d0 * dy && (!world.IsActive(i, j) || !IsTileSolid(world.GetTileType(i, j))))
                            world.SetTile(i, j, TileID.Sand);
                    }
                }
            }

            if (context.NumOasis < context.MaxOasis)
            {
                context.OasisPosition[context.NumOasis] = (x, y);
                context.OasisWidth[context.NumOasis] = width;
                context.NumOasis++;
            }

            // Place OasisPlants (TileID.OasisPlants = 530, 3x2, 9 horizontal styles) along sandy oasis shores
            int placedPlants = 0;
            for (int px = Math.Max(8, x - width); px <= Math.Min(world.Width - 10, x + width) && placedPlants < 10; px++)
            {
                if (rng.Next(5) != 0) continue;
                for (int py = Math.Max(10, y - height * 2); py < Math.Min(world.Height - 20, y + height); py++)
                {
                    if (!world.IsActive(px, py)) continue;
                    if (world.GetTileType(px, py) == TileID.Sand &&
                        world.IsActive(px + 1, py) && world.GetTileType(px + 1, py) == TileID.Sand &&
                        world.IsActive(px + 2, py) && world.GetTileType(px + 2, py) == TileID.Sand &&
                        !world.IsActive(px, py - 1) && !world.IsActive(px + 1, py - 1) && !world.IsActive(px + 2, py - 1) &&
                        !world.IsActive(px, py - 2) && !world.IsActive(px + 1, py - 2) && !world.IsActive(px + 2, py - 2) &&
                        world.Liquid[world.Index(px + 1, py - 1)] < 128)
                    {
                        int style = rng.Next(9); // Tiles_530.png: 9 horizontal 3x2 styles (54px per style)
                        PlaceMultiTile(world, px, py - 2, TileID.OasisPlants, 3, 2, style * 54, 0);
                        placedPlants++;
                        px += 3;
                    }
                    break;
                }
            }
            return true;
        }
    }
}
