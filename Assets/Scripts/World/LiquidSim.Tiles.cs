using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class LiquidSim
    {
        private static bool RemoveWashedObject(WorldMap world, int x, int y, Action<int, int, ushort> onTileWashed)
        {
            if (!TileRules.CanKillTile(world, x, y)) return false;
            ushort type = world.GetTileType(x, y);
            int width = 1, height = 1, left = x, top = y;
            int index = world.Index(x, y);
            if (TileRules.GetMultiTileSize(type, out width, out height, out _, out _))
            {
                left -= (world.FrameX[index] / 18) % width;
                top -= type is TileID.Chairs or TileID.Toilets
                    ? (world.FrameY[index] % 40) / 18 : (world.FrameY[index] / 18) % height;
            }
            else if (type == TileID.SmallPiles && world.FrameY[index] >= 18)
            {
                width = 2;
                height = 1;
                left -= (world.FrameX[index] / 18) % 2;
            }

            for (int column = left; column < left + width; column++)
                for (int row = top; row < top + height; row++)
                    if (world.IsActive(column, row) && world.GetTileType(column, row) == type &&
                        !TileRules.CanKillTile(world, column, row))
                        return false;

            for (int column = left; column < left + width; column++)
                for (int row = top; row < top + height; row++)
                    if (world.IsActive(column, row) && world.GetTileType(column, row) == type)
                        world.ClearTile(column, row);

            if (type is TileID.Containers or TileID.Containers2 or TileID.Dressers)
                world.RemoveChest(left, top);

            onTileWashed?.Invoke(x, y, type);
            for (int column = left; column < left + width; column++)
            {
                for (int row = top; row < top + height; row++)
                    TileFraming.FrameNeighborhood(world, column, row);

                // Hanging vines below a removed support lose their anchor as a chain.
                for (int row = top + height; world.IsActive(column, row) &&
                    TileFraming.IsVineTile(world.GetTileType(column, row)) && TileRules.CanKillTile(world, column, row); row++)
                {
                    ushort vine = world.GetTileType(column, row);
                    world.ClearTile(column, row);
                    TileFraming.FrameNeighborhood(world, column, row);
                    onTileWashed?.Invoke(column, row, vine);
                }

                if (world.IsActive(column, top - 1) && TileRules.IsGroundAnchoredProp(world.GetTileType(column, top - 1)) &&
                    !TileRules.SupportsShelfProp(world, column, top))
                    RemoveWashedObject(world, column, top - 1, onTileWashed);
            }
            return true;
        }

        private static bool ApplyUndergroundDesertLava(WorldMap world, int x, int y)
        {
            if (world.RemixWorld) return false;
            int left = Math.Max(0, x - 3), right = Math.Min(world.Width - 1, x + 3);
            int top = Math.Max(0, y - 3), bottom = Math.Min(world.Height - 1, y + 3);
            for (int tx = left; tx <= right; tx++)
                for (int ty = top; ty <= bottom; ty++)
                    if (world.GetWallType(tx, ty) is WallID.Sandstone or WallID.HardenedSand)
                    {
                        bool changed = false;
                        for (int column = left; column <= right; column++)
                            for (int row = top; row <= bottom; row++)
                            {
                                int index = world.Index(column, row);
                                byte amount = world.Liquid[index];
                                if (amount == 0 || world.LiquidType[index] == LiquidLava) continue;
                                world.SetLiquid(column, row, amount, LiquidLava);
                                changed = true;
                            }
                        return changed;
                    }
            return false;
        }

        private static void OverwriteLiquidContact(WorldMap world, int x, int y, ushort mergeTile, int adjacentRow)
        {
            byte type = y >= world.Height - 200 ? LiquidLava : mergeTile switch
            {
                TileID.Obsidian or TileID.CrispyHoneyBlock => LiquidLava,
                TileID.ShimmerBlock => LiquidShimmer,
                _ => LiquidWater
            };
            bool hasVerticalContact = world.InBounds(x, adjacentRow) &&
                world.Liquid[world.Index(x, adjacentRow)] != 0 &&
                world.LiquidType[world.Index(x, adjacentRow)] != world.LiquidType[world.Index(x, y)];
            // Keep the contiguous wet row available for the strip pass before any liquid is removed.
            OverwriteRow(y);
            if (hasVerticalContact) OverwriteRow(adjacentRow);

            void OverwriteRow(int row)
            {
                if (world.Liquid[world.Index(x, row)] == 0) return;
                for (int column = x; column >= 0 && world.Liquid[world.Index(column, row)] != 0; column--)
                    world.SetLiquid(column, row, world.Liquid[world.Index(column, row)], type);
                for (int column = x + 1; column < world.Width && world.Liquid[world.Index(column, row)] != 0; column++)
                    world.SetLiquid(column, row, world.Liquid[world.Index(column, row)], type);
            }
        }
    }
}
