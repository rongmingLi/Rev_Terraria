using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        internal sealed class DungeonAccessPath
        {
            private readonly HashSet<int> tiles = new HashSet<int>();
            private readonly ushort wall;

            internal DungeonAccessPath(ushort wall) => this.wall = wall;

            internal void AddStep(WorldMap world, int x, int feetY)
            {
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 3; dy++)
                        tiles.Add(world.Index(x + dx, feetY - dy));
            }

            internal bool Contains(WorldMap world, int x, int y) => tiles.Contains(world.Index(x, y));

            internal bool Intersects(WorldMap world, int x, int y, int width, int height)
            {
                for (int dx = 0; dx < width; dx++)
                    for (int dy = 0; dy < height; dy++)
                        if (world.InBounds(x + dx, y + dy) && Contains(world, x + dx, y + dy))
                            return true;
                return false;
            }

            internal void KeepOpen(WorldMap world)
            {
                foreach (int index in tiles)
                {
                    int x = index / world.Height;
                    int y = index % world.Height;
                    if (TileRules.IsSolid(world, x, y))
                        world.ClearTile(x, y);
                    if (!IsDungeonWall(world.WallType[index]))
                        world.SetWall(x, y, wall);
                    world.Liquid[index] = 0;
                    world.LiquidType[index] = 0;
                }
            }
        }

        private static DungeonAccessPath PrepareDungeonAccess(WorldGenerationContext context, DungeonRuntimeData data,
            ushort brickTile, ushort brickWall)
        {
            var world = context.World;
            int minimumRoomDepth = Math.Min((int)Math.Ceiling(context.RockLayer) + 6, context.UnderworldY - 32);
            var destinations = new HashSet<int>();
            var deepestRoom = data.Rooms[0];
            foreach (var room in data.Rooms)
            {
                if (room.Center.Y > deepestRoom.Center.Y) deepestRoom = room;
                if (room.Center.Y >= minimumRoomDepth)
                    destinations.Add(world.Index(room.Center.X, room.Center.Y));
            }

            if (destinations.Count == 0)
            {
                int x = deepestRoom.Center.X;
                data.Rooms.Add(GenerateLegacyRoom(context, data, brickTile, brickWall, x, minimumRoomDepth,
                    deepestRoom.RandomSeed, startingRoom: false));
                destinations.Add(world.Index(x, minimumRoomDepth));
            }

            var access = new DungeonAccessPath(brickWall);
            int entrance = world.Index(world.DungeonX, world.DungeonY);
            int end = FindDungeonAccess(world, entrance, destinations, allowCrackedBrick: false, out var previous);
            if (end < 0)
                end = FindDungeonAccess(world, entrance, destinations, allowCrackedBrick: true, out previous);

            if (end < 0)
            {
                // Join the closest reached point to a deep room if the generated passages have a gap.
                var (from, to) = ClosestDungeonAccessEndpoints(world, entrance, previous, destinations);
                CarveDungeonAccessConnector(world, data, access, from, to, brickWall);
                end = from;
            }

            for (int step = end; previous.TryGetValue(step, out int parent); step = parent)
            {
                access.AddStep(world, step / world.Height, step % world.Height);
                if (step == parent) break;
            }

            access.KeepOpen(world);
            return access;
        }

        private static int FindDungeonAccess(WorldMap world, int entrance, HashSet<int> destinations,
            bool allowCrackedBrick, out Dictionary<int, int> predecessors)
        {
            var previous = new Dictionary<int, int>();
            predecessors = previous;
            var queue = new Queue<int>();
            Visit(entrance / world.Height, entrance % world.Height, entrance);
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (destinations.Contains(current)) return current;
                int x = current / world.Height;
                int y = current % world.Height;
                Visit(x - 1, y, current);
                Visit(x + 1, y, current);
                Visit(x, y - 1, current);
                Visit(x, y + 1, current);
            }
            return -1;

            void Visit(int x, int feetY, int parent)
            {
                if (!world.InWorld(x, feetY, 4)) return;
                int index = world.Index(x, feetY);
                if (previous.ContainsKey(index) || !IsDungeonWall(world.WallType[index])) return;

                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 3; dy++)
                    {
                        int column = x + dx;
                        int row = feetY - dy;
                        if (!TileRules.IsSolid(world, column, row)) continue;
                        ushort tile = world.GetTileType(column, row);
                        if (!allowCrackedBrick || tile is not
                            (TileID.CrackedBlueDungeonBrick or TileID.CrackedGreenDungeonBrick or TileID.CrackedPinkDungeonBrick))
                            return;
                    }

                previous.Add(index, parent);
                queue.Enqueue(index);
            }
        }

        private static (int From, int To) ClosestDungeonAccessEndpoints(WorldMap world, int entrance,
            Dictionary<int, int> reached, HashSet<int> destinations)
        {
            int from = entrance;
            int to = entrance;
            int bestDistance = int.MaxValue;
            IEnumerable<int> candidates = reached.Count == 0 ? new[] { entrance } : reached.Keys;
            foreach (int start in candidates)
            {
                foreach (int end in destinations)
                {
                    int distance = Math.Abs(start / world.Height - end / world.Height) +
                                   Math.Abs(start % world.Height - end % world.Height);
                    if (distance < bestDistance || (distance == bestDistance && (start < from || (start == from && end < to))))
                    {
                        bestDistance = distance;
                        from = start;
                        to = end;
                    }
                }
            }
            return (from, to);
        }

        private static void CarveDungeonAccessConnector(WorldMap world, DungeonRuntimeData data, DungeonAccessPath access,
            int from, int to, ushort brickWall)
        {
            int fromX = from / world.Height;
            int fromY = from % world.Height;
            int toX = to / world.Height;
            int toY = to % world.Height;

            int top = Math.Min(fromY, toY);
            int bottom = Math.Max(fromY, toY);
            for (int y = top; y <= bottom; y++)
            {
                access.AddStep(world, fromX, y);
                if (y > top && (y - top) % 5 == 0)
                    data.PlatformSpots.Add((fromX, y));
            }

            int left = Math.Min(fromX, toX);
            int right = Math.Max(fromX, toX);
            for (int x = left; x <= right; x++)
            {
                access.AddStep(world, x, toY);
                if (!world.IsActive(x, toY + 1))
                {
                    world.SetWall(x, toY + 1, brickWall);
                    data.PlatformSpots.Add((x, toY + 1));
                }
            }

            data.DungeonBounds.UpdateBounds(left, top - 2, right + 1, bottom + 1);
        }
    }
}
