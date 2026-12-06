using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static void CarveWorm(WorldMap world, Random rng, float x, float y, float vx, float vy, float radius, int steps)
        {
            int w = world.Width, h = world.Height;
            for (int s = 0; s < steps; s++)
            {
                int ir = (int)Math.Ceiling(radius);
                int cx = (int)x, cy = (int)y;
                for (int dx = -ir; dx <= ir; dx++)
                {
                    for (int dy = -ir; dy <= ir; dy++)
                    {
                        if (dx * dx + dy * dy > radius * radius) continue;
                        int tx = cx + dx, ty = cy + dy;
                        if (tx <= 2 || tx >= w - 3 || ty <= 5 || ty >= h - 6) continue;
                        int idx = tx * h + ty;
                        if (world.Liquid[idx] > 0) continue; // never drain oceans or surface lakes
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                    }
                }
                x += vx;
                y += vy;
                vx = Math.Clamp(vx + (float)(rng.NextDouble() - 0.5) * 0.45f, -1.2f, 1.2f);
                vy = Math.Clamp(vy + (float)(rng.NextDouble() - 0.5) * 0.45f, -0.8f, 1.2f);
                radius = Math.Clamp(radius + (float)(rng.NextDouble() - 0.5) * 0.4f, 1.8f, 5.2f);
            }
        }

        private static void CarveDisc(WorldMap world, int cx, int cy, int rx, int ry, bool fillWater = false)
        {
            int w = world.Width, h = world.Height;
            for (int dx = -rx; dx <= rx; dx++)
            {
                for (int dy = -ry; dy <= ry; dy++)
                {
                    double d = (dx * dx) / (double)(rx * rx) + (dy * dy) / (double)(ry * ry);
                    if (d > 1.0) continue;
                    int x = cx + dx, y = cy + dy;
                    if (x <= 2 || x >= w - 3 || y <= 5 || y >= h - 6) continue;
                    int idx = x * h + y;
                    world.Flags[idx] = 0;
                    world.TileType[idx] = 0;
                    if (fillWater && dy >= 0)
                    {
                        world.Liquid[idx] = 255;
                        world.LiquidType[idx] = 0;
                    }
                }
            }
        }

        private static void PlaceOreBlob(WorldMap world, Random rng, int cx, int cy, ushort oreTile, int size, bool replaceAshOnly)
        {
            int w = world.Width, h = world.Height;
            float x = cx, y = cy;
            for (int i = 0; i < size; i++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (rng.Next(3) == 0) continue;
                        int tx = (int)x + dx, ty = (int)y + dy;
                        if (tx <= 2 || tx >= w - 3 || ty <= 10 || ty >= h - 4) continue;
                        int idx = tx * h + ty;
                        if ((world.Flags[idx] & 1) == 0) continue;
                        ushort cur = world.TileType[idx];
                        if (replaceAshOnly ? (cur == TileID.Ash) : (cur == TileID.Stone || cur == TileID.Dirt || cur == TileID.Mud || cur == TileID.IceBlock))
                            world.TileType[idx] = oreTile;
                    }
                }
                x += (float)(rng.NextDouble() * 2.0 - 1.0);
                y += (float)(rng.NextDouble() * 2.0 - 1.0);
            }
        }

        private static void BuildHouseBox(WorldMap world, int x0, int y0, int bw, int bh, ushort wallBlock, ushort backWall)
        {
            int w = world.Width, h = world.Height;
            for (int dx = 0; dx < bw; dx++)
            {
                for (int dy = 0; dy < bh; dy++)
                {
                    int x = x0 + dx, y = y0 + dy;
                    if (x <= 2 || x >= w - 3 || y <= 5 || y >= h - 6) continue;
                    int idx = x * h + y;
                    bool border = dx == 0 || dx == bw - 1 || dy == 0 || dy == bh - 1;
                    world.WallType[idx] = backWall;
                    world.Liquid[idx] = 0;
                    world.LiquidType[idx] = 0;
                    if (border)
                    {
                        bool doorHole = (dx == 0 || dx == bw - 1) && dy >= bh - 4 && dy <= bh - 2;
                        if (doorHole)
                        {
                            world.Flags[idx] = 0;
                            world.TileType[idx] = 0;
                        }
                        else
                        {
                            world.Flags[idx] = 1;
                            world.TileType[idx] = wallBlock;
                        }
                    }
                    else
                    {
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                    }
                }
            }

            // Place closed doors in both doorways & basic interior lighting/furniture
            int doorTopY = y0 + bh - 4;
            if (bh >= 6)
            {
                if (world.InBounds(x0, doorTopY) && world.InBounds(x0, doorTopY + 2))
                    PlaceMultiTile(world, x0, doorTopY, TileID.ClosedDoor, 1, 3, 0, 0);
                if (world.InBounds(x0 + bw - 1, doorTopY) && world.InBounds(x0 + bw - 1, doorTopY + 2))
                    PlaceMultiTile(world, x0 + bw - 1, doorTopY, TileID.ClosedDoor, 1, 3, 0, 0);
            }
            int floorY = y0 + bh - 2;
            int ceilY = y0 + 1;
            if (bw >= 9 && bh >= 6)
            {
                // Table & chair on right side (chest is usually placed near center-left)
                int tableX = x0 + bw - 5;
                if (world.InBounds(tableX, floorY - 1) && !world.IsActive(tableX, floorY) && !world.IsActive(tableX + 2, floorY))
                    PlaceMultiTile(world, tableX, floorY - 1, TileID.Tables, 3, 2, 0, 0);
                int chairX = x0 + bw - 2;
                if (world.InBounds(chairX, floorY - 1) && !world.IsActive(chairX, floorY))
                    PlaceMultiTile(world, chairX, floorY - 1, TileID.Chairs, 1, 2, 0, 0);
                int lampX = x0 + bw / 2;
                if (world.InBounds(lampX, ceilY + 1) && !world.IsActive(lampX, ceilY))
                    PlaceMultiTile(world, lampX, ceilY, TileID.HangingLanterns, 1, 2, 0, 0);
            }
        }

        private static bool CanStandOnSolid(WorldMap world, int x0, int groundY, int width)
        {
            for (int dx = 0; dx < width; dx++)
            {
                if (!world.InBounds(x0 + dx, groundY) || !TileRules.IsSolid(world, x0 + dx, groundY))
                    return false;
            }
            return true;
        }

        private static void PlaceMultiTile(WorldMap world, int topLeftX, int topLeftY, ushort tileId, int tw, int th, int fxBase, int fyBase)
        {
            for (int dx = 0; dx < tw; dx++)
            {
                for (int dy = 0; dy < th; dy++)
                {
                    int x = topLeftX + dx, y = topLeftY + dy;
                    if (!world.InBounds(x, y)) continue;
                    world.SetTile(x, y, tileId, active: true, frameX: (short)(fxBase + dx * 18), frameY: (short)(fyBase + dy * 18));
                }
            }
        }

        private static void PassSmoothSlopes(WorldMap world, GenerationTerrain terrain)
        {
            int w = world.Width;
            for (int x = 4; x < w - 4; x++)
            {
                if (Math.Abs(x - world.SpawnX) <= 12) continue;
                int sy = terrain.GroundAt(x);
                if (!world.IsActive(x, sy) || world.IsActive(x, sy - 1)) continue;
                ushort t = world.GetTileType(x, sy);
                if (!TileRules.IsSolidForFraming(t)) continue;

                bool leftSolid = TileRules.IsSolid(world, x - 1, sy);
                bool rightSolid = TileRules.IsSolid(world, x + 1, sy);
                bool botSolid = TileRules.IsSolid(world, x, sy + 1);
                if (!botSolid) continue;

                if (leftSolid && !rightSolid)
                    world.SetTileShape(x, sy, halfBrick: false, slope: 1); // ◣
                else if (!leftSolid && rightSolid)
                    world.SetTileShape(x, sy, halfBrick: false, slope: 2); // ◢
            }
        }

        private static void FinalizeSpawn(WorldMap world, GenerationTerrain terrain)
        {
            int center = world.Width / 2;
            for (int distance = 0; distance < world.Width / 4; distance++)
            {
                int left = center - distance, right = center + distance;
                if (IsSafeSpawn(world, left, terrain.GroundAt(left) - 1))
                { world.SpawnX = left; world.SpawnY = terrain.GroundAt(left) - 1; return; }
                if (IsSafeSpawn(world, right, terrain.GroundAt(right) - 1))
                { world.SpawnX = right; world.SpawnY = terrain.GroundAt(right) - 1; return; }
            }
            world.SpawnX = center;
            world.SpawnY = Math.Clamp(terrain.GroundAt(center) - 1, 6, world.Height - 3);
            ClearSpawnArea(world);
        }

        private static bool IsSafeSpawn(WorldMap world, int sx, int sy)
        {
            for (int x = sx - 2; x <= sx + 2; x++)
            {
                if (!world.InBounds(x, sy + 1) || !TileRules.IsSolid(world, x, sy + 1)) return false;
                ushort ground = world.GetTileType(x, sy + 1);
                if (ground != TileID.Grass && ground != TileID.Dirt && ground != TileID.SnowBlock) return false;
                if (world.IsHalfBrick(x, sy + 1) || world.GetSlope(x, sy + 1) != 0) return false;
                for (int y = sy - 4; y <= sy; y++)
                    if (!world.InBounds(x, y) || world.IsActive(x, y) || world.Liquid[world.Index(x, y)] != 0) return false;
            }
            return true;
        }

        private static void ClearSpawnArea(WorldMap world)
        {
            for (int x = world.SpawnX - 3; x <= world.SpawnX + 3; x++)
            {
                for (int y = world.SpawnY - 4; y <= world.SpawnY; y++)
                {
                    world.ClearTile(x, y);
                    int index = world.Index(x, y);
                    world.Liquid[index] = 0;
                    world.LiquidType[index] = 0;
                }
                world.SetTile(x, world.SpawnY + 1, TileID.Grass);
                world.Liquid[world.Index(x, world.SpawnY + 1)] = 0;
                world.LiquidType[world.Index(x, world.SpawnY + 1)] = 0;
            }
        }

        private static GenerationRandom ApproximateRng(WorldGenerationContext context, string passId)
        {
            // Salt the stage's own stream so its draws are reflected in the generation report.
            unchecked
            {
                uint hash = 2166136261u;
                foreach (char ch in passId)
                    hash = (hash ^ (byte)ch) * 16777619u;
                context.Random.Reset((int)(hash ^ ((uint)context.Seed * 2654435761u)));
            }
            return context.Random;
        }

        private static void FrameAllTiles(WorldMap world)
        {
            int w = world.Width, h = world.Height;
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    if (!world.IsActive(x, y)) continue;
                    ushort type = world.GetTileType(x, y);
                    if (type is TileID.Containers or TileID.Containers2)
                        CheckGeneratedChestTile(world, x, y, type);
                    else
                        TileFraming.FrameTile(world, x, y);
                }
        }

    }
}
