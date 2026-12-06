using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    internal static class DungeonHabitat
    {
        internal static bool IsUnsafeWall(ushort wall) =>
            wall is WallID.BlueDungeonUnsafe or WallID.GreenDungeonUnsafe or WallID.PinkDungeonUnsafe
                or WallID.BlueDungeonSlabUnsafe or WallID.GreenDungeonSlabUnsafe or WallID.PinkDungeonSlabUnsafe
                or WallID.BlueDungeonTileUnsafe or WallID.GreenDungeonTileUnsafe or WallID.PinkDungeonTileUnsafe;

        internal static bool IsDungeonBrick(ushort tile) =>
            tile is TileID.BlueDungeonBrick or TileID.GreenDungeonBrick or TileID.PinkDungeonBrick;

        internal static bool IsCrackedBrick(ushort tile) =>
            tile is TileID.CrackedBlueDungeonBrick or TileID.CrackedGreenDungeonBrick or TileID.CrackedPinkDungeonBrick;

        internal static bool IsCrackedBrick(WorldMap world, int x, int y) =>
            world.InBounds(x, y) && world.IsActive(x, y) && IsCrackedBrick(world.GetTileType(x, y));

        internal static bool TryBreakCrackedBrick(WorldMap world, int x, int y)
        {
            if (!IsCrackedBrick(world, x, y)) return false;

            ushort type = world.GetTileType(x, y);
            var broken = new List<(int X, int Y)> { (x, y) };
            world.ClearTile(x, y);
            for (int i = 0; i < broken.Count; i++)
            {
                var (bx, by) = broken[i];
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = bx + dx;
                    int ny = by + dy;
                    if (!IsCrackedBrick(world, nx, ny) ||
                        UnityEngine.Random.Range(0, dx == 0 && dy == -1 ? 3 : 6) != 0)
                        continue;

                    world.ClearTile(nx, ny);
                    broken.Add((nx, ny));
                }
            }
            foreach (var (bx, by) in broken)
            {
                if (world.InBounds(bx, by - 1) && world.IsActive(bx, by - 1) && world.GetTileType(bx, by - 1) == TileID.Pots)
                    WorldGenerator.ClearMultiTilePotAt(world, bx, by - 1);
                TileFraming.FrameNeighborhood(world, bx, by);
            }
            DustManager.SpawnTileDust(x, y, type, 10);
            return true;
        }

        internal static bool IsUnderground(WorldMap world, int x, int y) =>
            world.InWorld(x, y, 2) && y > world.SurfaceLayer && IsUnsafeWall(world.GetWallType(x, y));

        internal static void BreakCrackedBricksInGrenadeBlast(WorldMap world, int projectile, int x, int y)
        {
            if (projectile is not (ProjectileID.Grenade or ProjectileID.BouncyGrenade or ProjectileID.StickyGrenade))
                return;

            const int radius = 4;
            for (int dy = -radius; dy <= radius; dy++)
            for (int dx = -radius; dx <= radius; dx++)
                if (dx * dx + dy * dy <= radius * radius)
                    TryBreakCrackedBrick(world, x + dx, y + dy);
        }

        internal static bool IsIntruding(WorldMap world, int x, int y) =>
            !world.DownedSkeletron && world.InWorld(world.DungeonX, world.DungeonY, 5) &&
            (!world.RemixWorld || y >= world.DungeonY + 40) && IsUnderground(world, x, y);

        internal static bool TryFindFloor(WorldMap world, int x, int nearY, int range, out int floorY)
        {
            floorY = 0;
            if (x < 2 || x >= world.Width - 2) return false;
            int bestDistance = range + 1;
            for (int y = Math.Max(4, nearY - range); y <= Math.Min(world.Height - 3, nearY + range); y++)
            {
                int distance = Math.Abs(nearY - y);
                if (distance >= bestDistance || !TileRules.IsSolid(world, x, y) ||
                    !IsDungeonBrick(world.GetTileType(x, y)) || !IsUnsafeWall(world.GetWallType(x, y - 1)))
                    continue;

                int air = world.Index(x, y - 1);
                if (TileRules.IsSolid(world, x, y - 1) || TileRules.IsSolid(world, x, y - 2) ||
                    TileRules.IsSolid(world, x, y - 3) || world.Liquid[air] > 32)
                    continue;

                floorY = y;
                bestDistance = distance;
            }
            return floorY > 0;
        }
    }
}
