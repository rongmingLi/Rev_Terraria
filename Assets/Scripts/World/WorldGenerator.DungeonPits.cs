using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static void DungeonGlobalPits(WorldGenerationContext context, DungeonRuntimeData data,
            ushort brick, ushort wall)
        {
            var world = context.World;
            var random = context.Random;
            ushort cracked = brick switch
            {
                TileID.GreenDungeonBrick => TileID.CrackedGreenDungeonBrick,
                TileID.PinkDungeonBrick => TileID.CrackedPinkDungeonBrick,
                _ => TileID.CrackedBlueDungeonBrick
            };

            int target = Math.Max(1, world.Width / 2100);
            int placed = 0;
            bool builtWiredPit = false;
            for (int attempt = 0; attempt < 600 && placed < target; attempt++)
            {
                var room = data.Rooms[random.Next(data.Rooms.Count)];
                if (room.Center.Y <= context.WorldSurface + 12) continue;

                int width = random.Next(8, 14);
                int height = random.Next(8, 16);
                int x = random.Next(room.InnerBounds.Left, room.InnerBounds.Right + 1) - width / 2;
                if (!world.InWorld(x, room.Center.Y, 8) || !world.InWorld(x + width - 1, room.Center.Y, 8)) continue;

                int floor = room.Center.Y;
                int scanEnd = Math.Min(room.OuterBounds.Bottom, context.UnderworldY - height - 3);
                while (floor < scanEnd && !SolidTile(world, x + width / 2, floor))
                    floor++;

                if (floor >= scanEnd || !CanPlaceDungeonPit(context, x, floor, width, height)) continue;

                // Keep the cracked covers as well as the one-shot pressure-plate variant.
                bool wired = !builtWiredPit && TryWireDungeonMechanism(world, x + width - 2, floor, x + 1, floor - 1, 3);
                int waterRows = random.Next(3) == 0 ? random.Next(2, 5) : 0;
                for (int dy = 0; dy < height; dy++)
                for (int dx = 0; dx < width; dx++)
                {
                    int tx = x + dx;
                    int ty = floor + dy;
                    int index = world.Index(tx, ty);
                    world.SetWall(tx, ty, wall);
                    world.Liquid[index] = 0;
                    world.LiquidType[index] = 0;
                    if (dx == 0 || dx == width - 1 || dy == height - 1)
                        world.SetTile(tx, ty, brick);
                    else if (dy == 0)
                    {
                        world.SetTile(tx, ty, wired ? brick : cracked);
                        if (wired) world.SetActuator(tx, ty, true);
                    }
                    else if (dx == 1 || dx == width - 2 || dy == height - 2)
                        world.SetTile(tx, ty, TileID.Spikes);
                    else
                    {
                        world.ClearTile(tx, ty);
                        if (dy >= height - 2 - waterRows)
                            world.Liquid[index] = byte.MaxValue;
                    }
                }

                if (wired)
                {
                    world.SetTile(x + 1, floor - 1, TileID.PressurePlates, frameY: 7 * 18);
                    builtWiredPit = true;
                }
                data.DungeonBounds.UpdateBounds(x, floor, x + width - 1, floor + height - 1);
                placed++;
            }
        }

        private static bool CanPlaceDungeonPit(WorldGenerationContext context, int x, int y, int width, int height)
        {
            var world = context.World;
            if (!IsDungeonAreaClear(world, x, y - 2, width, 2, requireDungeonWall: true) ||
                context.DungeonAccess?.Intersects(world, x, y, width, height) == true)
                return false;

            for (int dx = 0; dx < width; dx++)
            {
                int tx = x + dx;
                if (!SolidTile(world, tx, y) || !DungeonHabitat.IsDungeonBrick(world.GetTileType(tx, y)))
                    return false;

                for (int dy = 1; dy < height; dy++)
                {
                    int ty = y + dy;
                    if (DungeonHabitat.IsCrackedBrick(world, tx, ty) ||
                        (world.IsActive(tx, ty) && !SolidTile(world, tx, ty)) ||
                        (!world.IsActive(tx, ty) && IsDungeonWall(world.GetWallType(tx, ty))))
                        return false;
                }
            }
            return true;
        }
    }
}
