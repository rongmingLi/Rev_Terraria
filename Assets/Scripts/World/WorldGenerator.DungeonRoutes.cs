using System;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static void CarveDungeonRoute(WorldMap world, DungeonRuntimeData data, DungeonAccessPath access,
            ushort brick, ushort wall, (int X, int Y) from, (int X, int Y) to, GenerationRandom rng, bool isMainDescent)
        {
            int rise = to.Y - from.Y;
            int length = Math.Abs(rise);
            int side = rng.Next(2) == 0 ? -1 : 1;
            var previous = from;
            int distance = 0;
            while (length - distance > (isMainDescent ? 37 : 49))
            {
                distance += isMainDescent ? rng.Next(25, 37) : rng.Next(28, 43);
                int deviation = isMainDescent ? rng.Next(10, 21) : rng.Next(7, 14);
                int x = from.X + (int)Math.Round((to.X - from.X) * (distance / (double)length));
                var turn = (X: Math.Clamp(x + side * deviation, 16, world.Width - 17),
                    Y: from.Y + Math.Sign(rise) * distance);
                CarveDungeonRouteSegment(world, data, access, brick, wall, previous, turn, isMainDescent ? 4 : 3,
                    lowerBound: isMainDescent ? from.Y - 2 : 5);
                if (isMainDescent)
                    CarveDungeonRouteCrossSection(world, data, access, brick, wall, turn.X, turn.Y, rng.Next(5, 8), from.Y - 2);
                previous = turn;
                side = -side;
            }

            CarveDungeonRouteSegment(world, data, access, brick, wall, previous, to, isMainDescent ? 4 : 3,
                lowerBound: isMainDescent ? from.Y - 2 : 5);
        }

        private static void CarveDungeonRouteSegment(WorldMap world, DungeonRuntimeData data, DungeonAccessPath access,
            ushort brick, ushort wall, (int X, int Y) from, (int X, int Y) to, int radius, int lowerBound)
        {
            int dx = to.X - from.X;
            int dy = to.Y - from.Y;
            int steps = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
            for (int step = 0; step <= steps; step++)
            {
                int x = from.X + (int)Math.Round(dx * (step / (double)steps));
                int y = from.Y + (int)Math.Round(dy * (step / (double)steps));
                CarveDungeonRouteCrossSection(world, data, access, brick, wall, x, y, radius, lowerBound);
                // Only place an occasional bridge at the midpoint of long steep drops, never a dense ladder
                if (step == steps / 2 && Math.Abs(dy) >= 24 && Math.Abs(dy) > Math.Abs(dx) * 2)
                    data.PlatformSpots.Add((x, y));
            }
        }

        private static void CarveDungeonRouteCrossSection(WorldMap world, DungeonRuntimeData data, DungeonAccessPath access,
            ushort brick, ushort wall, int centerX, int centerY, int radius, int lowerBound)
        {
            int top = Math.Max(lowerBound, centerY - 5);
            for (int x = centerX - radius - 2; x <= centerX + radius + 2; x++)
            for (int y = top; y <= centerY + 4; y++)
            {
                if (!world.InWorld(x, y, 4)) continue;
                bool interior = Math.Abs(x - centerX) <= radius && y >= centerY - 2 && y <= centerY + 1;
                if (interior)
                {
                    ClearDungeonEntranceTile(world, x, y, wall);
                }
                else if (!IsDungeonWall(world.GetWallType(x, y)))
                {
                    world.SetTile(x, y, brick);
                    world.SetWall(x, y, wall);
                    world.Liquid[world.Index(x, y)] = 0;
                }
            }
            access.AddStep(world, centerX, centerY);
            data.DungeonBounds.UpdateBounds(centerX - radius - 2, top, centerX + radius + 2, centerY + 4);
        }
    }
}
