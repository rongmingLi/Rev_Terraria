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
            private readonly HashSet<int> exteriorTiles = new HashSet<int>();
            private readonly HashSet<int> entranceFloor = new HashSet<int>();
            private readonly ushort wall;
            private (int X, int Y)? surfaceEntrance;

            internal DungeonAccessPath(ushort wall) => this.wall = wall;

            internal void AddStep(WorldMap world, int x, int feetY)
            {
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 3; dy++)
                        tiles.Add(world.Index(x + dx, feetY - dy));
            }

            internal bool Contains(WorldMap world, int x, int y) => tiles.Contains(world.Index(x, y));

            internal void SetSurfaceEntrance(int x, int y) => surfaceEntrance = (x, y);

            internal bool BlocksSurfaceVegetation(int x, int groundY) => surfaceEntrance is { } entrance &&
                Math.Abs(x - entrance.X) <= 9 && Math.Abs(groundY - entrance.Y) <= 28;

            internal void AddExteriorColumn(WorldMap world, int x, int fromY, int floorY)
            {
                for (int y = fromY; y < floorY; y++)
                {
                    int index = world.Index(x, y);
                    tiles.Add(index);
                    exteriorTiles.Add(index);
                }
            }

            internal void PreserveEntranceFloor(WorldMap world, int left, int right, int y)
            {
                for (int x = left; x <= right; x++)
                    entranceFloor.Add(world.Index(x, y));
            }

            internal bool Intersects(WorldMap world, int x, int y, int width, int height)
            {
                for (int dx = 0; dx < width; dx++)
                    for (int dy = 0; dy < height; dy++)
                        if (world.InBounds(x + dx, y + dy) && Contains(world, x + dx, y + dy))
                            return true;
                return false;
            }

            private static bool IsDoorOrLintel(WorldMap world, int x, int y)
            {
                if (!world.InBounds(x, y) || !world.IsActive(x, y)) return false;
                ushort t = world.GetTileType(x, y);
                if (t == TileID.ClosedDoor || t == TileID.OpenDoor) return true;
                if (!DungeonHabitat.IsDungeonBrick(t)) return false;
                // Preserve the vertical 1-tile brick lintel directly above a Dungeon door.
                for (int dy = 1; dy <= 11 && world.InBounds(x, y + dy); dy++)
                {
                    if (!world.IsActive(x, y + dy)) return false;
                    ushort below = world.GetTileType(x, y + dy);
                    if (below == TileID.ClosedDoor || below == TileID.OpenDoor) return true;
                    if (!DungeonHabitat.IsDungeonBrick(below)) return false;
                }
                return false;
            }

            internal void ClearSurfaceEntranceObstructions(WorldMap world)
            {
                // Lightweight FinalCleanup guard: remove stray sand/debris/liquids spilled onto the surface approach by later passes.
                foreach (int index in exteriorTiles)
                {
                    int x = index / world.Height;
                    int y = index % world.Height;
                    if (!world.InBounds(x, y)) continue;
                    if (world.IsActive(x, y))
                        world.ClearTile(x, y);
                    world.SetWall(x, y, 0);
                    world.Liquid[index] = 0;
                    world.LiquidType[index] = 0;
                }
            }

            internal void KeepOpen(WorldMap world)
            {
                foreach (int index in tiles)
                {
                    int x = index / world.Height;
                    int y = index % world.Height;
                    bool outdoors = exteriorTiles.Contains(index);
                    if (!outdoors && IsDoorOrLintel(world, x, y))
                        continue;
                    if (outdoors ? world.IsActive(x, y) : TileRules.IsSolid(world, x, y))
                    {
                        world.ClearTile(x, y);
                        // Clear any 2x2 pot directly resting on this removed floor so nothing is left floating.
                        if (world.InBounds(x, y - 1) && world.IsActive(x, y - 1) && world.GetTileType(x, y - 1) == TileID.Pots)
                            ClearMultiTilePotAt(world, x, y - 1);
                    }
                    if (outdoors)
                        world.SetWall(x, y, 0);
                    else if (!IsDungeonWall(world.WallType[index]))
                        world.SetWall(x, y, wall);
                    world.Liquid[index] = 0;
                    world.LiquidType[index] = 0;
                }

                short platformFrame = DungeonPlatformFrameY(DungeonFurnitureColor(wall));
                foreach (int index in entranceFloor)
                {
                    int x = index / world.Height;
                    int y = index % world.Height;
                    if (!world.IsActive(x, y))
                        world.SetTile(x, y, TileID.Platforms, frameY: platformFrame);
                }
            }
        }

        private static void PrepareDungeonAccess(WorldGenerationContext context, DungeonRuntimeData data,
            ushort brickTile, ushort brickWall, DungeonAccessPath access, int seed)
        {
            var world = context.World;
            var routeRandom = new GenerationRandom(seed);
            int minimumRoomDepth = Math.Min((int)Math.Ceiling(context.RockLayer) + 6, GetDungeonHallDepthLimit(context, data));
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

            int entrance = world.Index(world.DungeonX, world.DungeonY);
            int end = FindDungeonAccess(world, entrance, destinations, allowCrackedBrick: false, out var previous);
            if (end < 0)
                end = FindDungeonAccess(world, entrance, destinations, allowCrackedBrick: true, out previous);

            if (end < 0)
            {
                // Join the closest reached point to a deep room if the generated passages have a gap.
                var (from, to) = ClosestDungeonAccessEndpoints(world, entrance, previous, destinations);
                CarveDungeonAccessConnector(world, data, access, from, to, brickTile, brickWall, routeRandom);
                end = from;
            }

            ProtectDungeonRoute(world, access, previous, end);
            access.KeepOpen(world);
            EnsureDungeonRoomsReachable(world, data, access, entrance, brickTile, brickWall, routeRandom);
        }

        private static void ProtectDungeonRoute(WorldMap world, DungeonAccessPath access,
            Dictionary<int, int> previous, int end)
        {
            for (int step = end; previous.TryGetValue(step, out int parent); step = parent)
            {
                access.AddStep(world, step / world.Height, step % world.Height);
                if (step == parent) break;
            }
        }

        private static void EnsureDungeonRoomSpread(WorldGenerationContext context, DungeonRuntimeData data,
            ushort brickTile, ushort brickWall)
        {
            int left = data.Rooms[0].Center.X;
            int right = left;
            var distinct = new List<DungeonRoomInfo>();
            foreach (var room in data.Rooms)
            {
                left = Math.Min(left, room.Center.X);
                right = Math.Max(right, room.Center.X);
                if (!distinct.Exists(other => Math.Abs(other.Center.X - room.Center.X) +
                    Math.Abs(other.Center.Y - room.Center.Y) < 24))
                    distinct.Add(room);
            }
            if (distinct.Count >= 3 && right - left >= 52) return;

            // Recover two branch rooms when a constrained layout clusters around its starting point.
            var anchor = data.Rooms[0];
            var rng = new GenerationRandom(anchor.RandomSeed);
            int limit = GetDungeonHallDepthLimit(context, data);
            int baseY = Math.Max(anchor.Center.Y, (int)Math.Ceiling(context.RockLayer) + 14);
            for (int side = -1; side <= 1; side += 2)
            {
                int x = Math.Clamp(anchor.Center.X + side * rng.Next(43, 60), 30, context.World.Width - 31);
                int y = Math.Clamp(baseY + side * rng.Next(8, 19), 40, limit);
                data.Rooms.Add(GenerateLegacyRoom(context, data, brickTile, brickWall, x, y,
                    rng.Next(), startingRoom: false));
            }
        }

        private static void EnsureDungeonRoomsReachable(WorldMap world, DungeonRuntimeData data,
            DungeonAccessPath access, int entrance, ushort brickTile, ushort brickWall, GenerationRandom routeRandom)
        {
            var disconnected = new HashSet<int>();
            foreach (var room in data.Rooms)
                disconnected.Add(world.Index(room.Center.X, room.Center.Y));

            var noStopPoints = new HashSet<int>();
            while (disconnected.Count > 0)
            {
                FindDungeonAccess(world, entrance, noStopPoints, allowCrackedBrick: true, out var reached);
                disconnected.RemoveWhere(room =>
                {
                    if (!reached.ContainsKey(room)) return false;
                    ProtectDungeonRoute(world, access, reached, room);
                    return true;
                });
                if (disconnected.Count == 0)
                {
                    access.KeepOpen(world);
                    break;
                }

                var (from, to) = ClosestDungeonAccessEndpoints(world, entrance, reached, disconnected);
                ProtectDungeonRoute(world, access, reached, from);
                CarveDungeonAccessConnector(world, data, access, from, to, brickTile, brickWall, routeRandom);
                disconnected.Remove(to);
                access.KeepOpen(world);
            }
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
            int from, int to, ushort brickTile, ushort brickWall, GenerationRandom routeRandom)
        {
            CarveDungeonRoute(world, data, access, brickTile, brickWall,
                (from / world.Height, from % world.Height), (to / world.Height, to % world.Height),
                routeRandom, isMainDescent: false);
        }
    }
}
