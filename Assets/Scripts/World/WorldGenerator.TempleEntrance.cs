using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        internal sealed class TempleEntrancePlan
        {
            private readonly HashSet<int> interior = new HashSet<int>();
            private readonly HashSet<int> approach = new HashSet<int>();
            private readonly HashSet<int> platforms = new HashSet<int>();
            private readonly GenerationBounds bounds = new GenerationBounds();
            private readonly int doorX;
            private readonly int feetY;

            internal TempleEntrancePlan(int doorX, int feetY, WorldGenerationContext context)
            {
                this.doorX = doorX;
                this.feetY = feetY;
                bounds.SetBounds(context.TLeft - 30, context.TTop - 30, context.TRight + 30, context.TBottom + 30);
            }

            internal bool Contains(WorldMap world, int x, int y) => interior.Contains(world.Index(x, y));

            internal void Support(WorldMap world, int x, int y)
            {
                platforms.Add(world.Index(x, y));
                platforms.Add(world.Index(x + 1, y));
            }

            internal void Connect(WorldMap world, (int X, int Y) from, (int X, int Y) to, bool inside, bool reverseAxes = false)
            {
                var route = inside ? interior : approach;
                int x = from.X;
                int y = from.Y;
                AddStep();
                int verticalSteps = 0;
                while (x != to.X || y != to.Y)
                {
                    if (x != to.X && (!reverseAxes || y == to.Y))
                    {
                        x += Math.Sign(to.X - x);
                        AddStep();
                    }
                    if (y != to.Y && (inside || reverseAxes || x == to.X))
                    {
                        y += Math.Sign(to.Y - y);
                        AddStep();
                        if (++verticalSteps % 5 == 0) Support(world, x, y + 1);
                    }
                }

                void AddStep()
                {
                    for (int dx = 0; dx < 2; dx++)
                        for (int dy = 0; dy < 3; dy++)
                            route.Add(world.Index(x + dx, y - dy));
                    if (inside) bounds.UpdateBounds(x, y - 2, x + 1, y);
                    else if (y == from.Y) Support(world, x, y + 1);
                }
            }

            internal void Build(WorldMap world)
            {
                OpenPassage(interior, true);
                SealOpenTempleEdges(world);
                OpenPassage(approach, false);

                foreach (int index in platforms)
                {
                    int x = index / world.Height;
                    int y = index % world.Height;
                    if (Math.Abs(x - doorX) <= 2 && Math.Abs(y - feetY) <= 3) continue;
                    if (!world.IsActive(x, y)) world.SetTile(x, y, TileID.Platforms);
                }

                // The door has two clear swing directions and a solid frame above and below.
                for (int x = doorX - 2; x <= doorX + 2; x++)
                {
                    world.SetTile(x, feetY + 1, TileID.LihzahrdBrick);
                    world.SetTile(x, feetY - 3, TileID.LihzahrdBrick);
                    for (int y = feetY - 2; y <= feetY; y++)
                    {
                        int index = world.Index(x, y);
                        world.ClearTile(x, y);
                        world.Liquid[index] = world.LiquidType[index] = 0;
                    }
                }
                PlaceMultiTile(world, doorX, feetY - 2, TileID.ClosedDoor, 1, 3, 0, TempleDoor.LockedStyle * TempleDoor.StyleHeight);

                void OpenPassage(HashSet<int> route, bool inside)
                {
                    foreach (int index in route)
                    {
                        int x = index / world.Height;
                        int y = index % world.Height;
                        if (TileRules.IsSolid(world, x, y)) world.ClearTile(x, y);
                        if (inside) world.SetWall(x, y, WallID.LihzahrdBrickUnsafe);
                        world.Liquid[index] = world.LiquidType[index] = 0;
                    }
                }
            }

            private void SealOpenTempleEdges(WorldMap world)
            {
                int left = Math.Max(5, bounds.Left);
                int right = Math.Min(world.Width - 6, bounds.Right);
                int top = Math.Max(5, bounds.Top);
                int bottom = Math.Min(world.Height - 6, bounds.Bottom);
                for (int x = left; x <= right; x++)
                    for (int y = top; y <= bottom; y++)
                    {
                        if (world.GetWallType(x, y) != WallID.LihzahrdBrickUnsafe || TileRules.IsSolid(world, x, y)) continue;
                        Seal(x - 1, y);
                        Seal(x + 1, y);
                        Seal(x, y - 1);
                        Seal(x, y + 1);
                    }

                void Seal(int x, int y)
                {
                    if (world.GetWallType(x, y) == WallID.LihzahrdBrickUnsafe || world.IsActive(x, y)) return;
                    world.SetTile(x, y, TileID.LihzahrdBrick);
                }
            }

            internal void ClearDoorVestibule(WorldMap world)
            {
                // Lightweight FinalCleanup guard: clear stray blocks/liquids directly blocking the door swing without rebuilding geometry.
                for (int x = doorX - 2; x <= doorX + 2; x++)
                {
                    if (!world.InWorld(x, feetY, 4)) continue;
                    for (int y = feetY - 2; y <= feetY; y++)
                    {
                        int index = world.Index(x, y);
                        world.Liquid[index] = world.LiquidType[index] = 0;
                        if (x == doorX) continue;
                        if (world.IsActive(x, y) && world.GetTileType(x, y) != TileID.ClosedDoor &&
                            world.GetTileType(x, y) != TileID.OpenDoor)
                            world.ClearTile(x, y);
                    }
                }
            }
        }

        private static TempleEntrancePlan PrepareTempleEntrance(WorldGenerationContext context, (int X, int Y)[] rooms)
        {
            var world = context.World;
            var first = rooms[0];
            int feet = first.Y + 1;
            int facing = rooms.Length > 1 && rooms[1].X < first.X ? 1 : -1;
            int shell = first.X;
            for (int x = first.X; x >= context.TLeft - 16 && x <= context.TRight + 16 && world.InWorld(x, feet, 12); x += facing)
                if (world.GetWallType(x, feet) == WallID.LihzahrdBrickUnsafe ||
                    (world.IsActive(x, feet) && world.GetTileType(x, feet) == TileID.LihzahrdBrick)) shell = x;

            int doorX = Math.Clamp(shell, 12, world.Width - 13);
            var plan = new TempleEntrancePlan(doorX, feet, context);
            int insideX = facing < 0 ? doorX : doorX - 1;
            int outsideX = facing < 0 ? doorX - 2 : doorX + 1;
            var previous = (X: first.X - 1, Y: feet);
            plan.Connect(world, (insideX, feet), previous, inside: true);
            for (int i = 1; i < rooms.Length; i++)
            {
                var next = (X: rooms[i].X - 1, Y: rooms[i].Y + 1);
                plan.Connect(world, previous, next, inside: true);
                previous = next;
            }

            int altarX = context.LAltarX;
            int altarY = context.LAltarY;
            var altarApproach = (X: altarX - 2, Y: Math.Min(previous.Y, altarY - 2));
            plan.Connect(world, previous, altarApproach, inside: true, reverseAxes: true);
            plan.Connect(world, altarApproach, (altarX - 2, altarY + 1), inside: true);
            plan.Support(world, altarX - 2, altarY + 2);

            var cave = FindTempleApproach(context, doorX, feet, facing);
            plan.Connect(world, (outsideX, feet), cave, inside: false);
            context.Structures.AddProtectedStructure(context.TLeft, context.TTop,
                context.TRight - context.TLeft, context.TBottom - context.TTop);
            int appLeft = Math.Min(outsideX, cave.X) - 2;
            int appTop = Math.Min(feet, cave.Y) - 4;
            int appWidth = Math.Abs(cave.X - outsideX) + 6;
            int appHeight = Math.Abs(cave.Y - feet) + 8;
            context.Structures.AddProtectedStructure(appLeft, appTop, appWidth, appHeight);
            return plan;
        }

        private static (int X, int Y) FindTempleApproach(WorldGenerationContext context, int doorX, int feet, int facing)
        {
            var world = context.World;
            int bestDistance = int.MaxValue;
            (int X, int Y) best = default;
            for (int distance = 7; distance <= 100; distance++)
            {
                int x = doorX + facing * distance;
                for (int y = feet - 60; y <= feet + 60; y++)
                {
                    if (!world.InWorld(x, y, 12) || world.GetWallType(x, y) == WallID.LihzahrdBrickUnsafe) continue;
                    int score = distance + Math.Abs(y - feet);
                    if (score >= bestDistance || !TileRules.IsSolid(world, x, y + 1) || !TileRules.IsSolid(world, x + 1, y + 1)) continue;
                    bool clear = true;
                    for (int dx = -2; dx <= 3 && clear; dx++)
                        for (int dy = 0; dy < 4; dy++)
                            if (TileRules.IsSolid(world, x + dx, y - dy) || world.Liquid[world.Index(x + dx, y - dy)] > 0 ||
                                world.GetWallType(x + dx, y - dy) == WallID.LihzahrdBrickUnsafe)
                            {
                                clear = false;
                                break;
                            }
                    if (!clear) continue;
                    bestDistance = score;
                    best = (x, y);
                }
            }
            if (bestDistance != int.MaxValue) return best;

            int approachX = Math.Clamp(doorX + facing * 15, 12, world.Width - 13);
            int surface = context.Terrain.GroundAt(approachX);
            return (approachX, Math.Max(20, Math.Min(surface - 5, feet - 15)));
        }
    }
}
