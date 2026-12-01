using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static DungeonHallInfo GenerateLegacyHall(WorldGenerationContext context, DungeonRuntimeData data,
            ushort brickTile, ushort crackedTile, ushort brickWall, int i, int j, int seed, bool isEntranceHall)
        {
            var world = context.World;
            var hallRng = new GenerationRandom(seed);
            var hall = new DungeonHallInfo { RandomSeed = seed, StartX = i, StartY = j };

            int strength = (int)(data.HallSizeScalar * 4.0) + hallRng.Next(2);
            int steps = (int)(data.HallStepScalar * 35.0) + hallRng.Next(45);
            bool crackedBrick = hallRng.NextDouble() <= 0.166 && !isEntranceHall;
            hall.CrackedBrick = crackedBrick;

            double vx = data.LastHallDirX;
            double vy = data.LastHallDirY;
            if (isEntranceHall)
            {
                steps += (int)(data.HallStepScalar * 20.0);
                data.LastHallDirX = 0;
                data.LastHallDirY = 0;
                vx = 0;
                vy = 0;
            }
            else if (hallRng.Next(5) == 0)
            {
                strength *= 2;
                steps /= 2;
            }

            int underworldCutoff = context.UnderworldY - 100;
            double startDirX = 0, startDirY = 0;
            bool flipVerticalFlag = false;

            if (isEntranceHall)
            {
                vx = data.UseSkewedEntranceHalls ? (hallRng.Next(2) == 0 ? -0.35 : 0.35) : 0.0;
                vy = -1.0;
                startDirX = 0;
                startDirY = -1;
            }
            else if (vx == 0.0 && vy == 0.0)
            {
                int dirSign = hallRng.Next(2) == 0 ? -1 : 1;
                bool horizontal = hallRng.Next(2) == 0;
                if (j + strength >= underworldCutoff && !horizontal && dirSign > 0)
                    horizontal = true;

                if (horizontal)
                {
                    vx = dirSign;
                    startDirX = dirSign;
                    startDirY = 0;
                    vy = hallRng.Next(3) == 0 ? (hallRng.Next(2) == 0 ? -0.2 : 0.2) : 0.0;
                }
                else
                {
                    if (hallRng.NextDouble() <= 0.66)
                    {
                        int s = hallRng.Next(2) == 0 ? -1 : 1;
                        int r = hallRng.Next(10, 20);
                        vx = s * r * 0.1;
                        vy = 0;
                        startDirY = dirSign;
                        flipVerticalFlag = true;
                    }
                    else if (hallRng.Next(2) == 0)
                    {
                        int s = hallRng.Next(2) == 0 ? -1 : 1;
                        int r = hallRng.Next(20, 40);
                        vx = s * r * 0.01;
                        vy = 0;
                        startDirY = dirSign;
                    }
                    else
                    {
                        steps /= 2;
                        vx = 0;
                        vy = dirSign;
                        startDirY = dirSign;
                    }
                }
            }

            if (!isEntranceHall)
            {
                double leftBound = world.Width * 0.25;
                double rightBound = world.Width * 0.75;
                bool aboveRock = context.RemixWorldGen ? (j < context.WorldSurface + 100) : (j < context.RockLayer + 100);
                if (i > world.Width - 200)
                {
                    vx = -1.0;
                    vy = hallRng.Next(3) == 0 ? (hallRng.Next(2) == 0 ? -0.2 : 0.2) : 0.0;
                    startDirX = -1; startDirY = 0;
                }
                else if (i < 200)
                {
                    vx = 1.0;
                    vy = hallRng.Next(3) == 0 ? (hallRng.Next(2) == 0 ? -0.2 : 0.2) : 0.0;
                    startDirX = 1; startDirY = 0;
                }
                else if (j >= underworldCutoff)
                {
                    vy = -1.0;
                    vx = hallRng.Next(2) == 0 ? ((hallRng.Next(2) == 0 ? 1 : -1) * hallRng.Next(20, 50) * 0.01) : 0.0;
                    startDirX = 0; startDirY = -1;
                }
                else if (j < 200)
                {
                    vy = 1.0;
                    vx = hallRng.Next(2) == 0 ? ((hallRng.Next(2) == 0 ? 1 : -1) * hallRng.Next(20, 50) * 0.01) : 0.0;
                    startDirX = 0; startDirY = 1;
                }
                else if (aboveRock)
                {
                    vy = 1.0;
                    if (hallRng.NextDouble() <= 0.66)
                    {
                        vx = (hallRng.Next(2) == 0 ? 1 : -1) * hallRng.Next(10, 20) * 0.1;
                        flipVerticalFlag = true;
                    }
                    else if (hallRng.Next(2) == 0)
                    {
                        _ = hallRng.Next(2);
                        vx = hallRng.Next(20, 50) * 0.01;
                    }
                    else vx = 0;
                    startDirX = 0; startDirY = 1;
                }
                else if (i < world.Width / 2 && i > leftBound)
                {
                    vx = -1.0;
                    vy = hallRng.Next(3) == 0 ? (hallRng.Next(2) == 0 ? -0.2 : 0.2) : 0.0;
                    startDirX = -1; startDirY = 0;
                }
                else if (i > world.Width / 2 && i < rightBound)
                {
                    vx = 1.0;
                    vy = hallRng.Next(3) == 0 ? (hallRng.Next(2) == 0 ? -0.2 : 0.2) : 0.0;
                    startDirX = 1; startDirY = 0;
                }
            }

            data.LastHallDirX = startDirX;
            data.LastHallDirY = startDirY;

            if (!isEntranceHall && Math.Abs(vx) > Math.Abs(vy) && hallRng.Next(3) != 0)
                strength = (int)(hallRng.Next(110, 150) * 0.01f * strength);

            hall.Bounds.SetBounds(i, j, i, j);
            double px = i, py = j;
            // Keep the corridor tall enough for the standing player at each step.
            double clearRadius = Math.Max(3.0, strength * 0.2);
            int flipCounter = 0;

            while (steps > 0)
            {
                if (!isEntranceHall)
                {
                    bool outOfBounds = (vx > 0 && px > world.Width - 100) ||
                                       (vx < 0 && px < 100) ||
                                       (vy > 0 && py >= underworldCutoff) ||
                                       (vy < 0 && py < 100) ||
                                       (!flipVerticalFlag && py < context.RockLayer + 50);
                    if (outOfBounds) break;
                }
                else if (py <= FindDungeonSurfaceY(context, (int)px) + 2)
                {
                    data.CreatedEntranceOnSurface = true;
                    break;
                }

                int minX = Math.Clamp((int)(px - strength - 4 - hallRng.Next(6)), 1, world.Width - 2);
                int maxX = Math.Clamp((int)(px + strength + 4 + hallRng.Next(6)), 1, world.Width - 2);
                int minY = Math.Clamp((int)(py - strength - 4 - hallRng.Next(6)), 1, world.Height - 2);
                int maxY = Math.Clamp((int)(py + strength + 4 + hallRng.Next(6)), 1, world.Height - 2);

                data.DungeonBounds.UpdateBounds(minX, minY, maxX, maxY);
                hall.Bounds.UpdateBounds(minX, minY, maxX, maxY);

                for (int x = minX; x < maxX; x++)
                {
                    for (int y = minY; y < maxY; y++)
                    {
                        int idx = world.Index(x, y);
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        // Neighboring shell passes overlap the room and corridor interiors.
                        if (y <= context.UnderworldY + 7 && !IsDungeonWall(world.WallType[idx]) &&
                            !IsDungeonBrick(world.TileType[idx]))
                            world.SetTile(x, y, brickTile);
                    }
                }

                for (int x = minX + 1; x < maxX - 1; x++)
                {
                    for (int y = minY + 1; y < maxY - 1; y++)
                    {
                        if (y < context.UnderworldY + 7)
                            world.SetWall(x, y, brickWall);
                    }
                }

                int extraClear = ((vy == 0.0 && hallRng.Next(strength + 1) == 0) ||
                                  (vx == 0.0 && hallRng.Next(Math.Max(1, strength - 1)) == 0) ||
                                  hallRng.Next(Math.Max(1, strength * 3)) == 0)
                    ? hallRng.Next(1, 3) : 0;

                int cMinX = Math.Clamp((int)(px - clearRadius - extraClear), 1, world.Width - 2);
                int cMaxX = Math.Clamp((int)(px + clearRadius + extraClear), 1, world.Width - 2);
                int cMinY = Math.Clamp((int)(py - clearRadius - extraClear), 1, world.Height - 2);
                int cMaxY = Math.Clamp((int)(py + clearRadius + extraClear), 1, world.Height - 2);

                for (int x = cMinX; x < cMaxX; x++)
                {
                    for (int y = cMinY; y < cMaxY; y++)
                    {
                        if (crackedBrick && world.IsActive(x, y))
                            world.SetTile(x, y, crackedTile);
                        else
                            world.ClearTile(x, y);
                        if (y < context.UnderworldY)
                            world.SetWall(x, y, brickWall);
                    }
                }

                // Use world depth for the ascent so adjoining segments share the same spacing.
                if (isEntranceHall ? (int)py % 5 == 0 : steps % 15 == 0)
                    data.PlatformSpots.Add(((int)px, (int)py));
                if (steps == 2)
                    data.DoorSpots.Add(((int)px, (int)py));

                px += vx;
                py += vy;
                steps--;

                if (flipVerticalFlag && (flipCounter + 1) > hallRng.Next(10, 20))
                {
                    vy = -vy;
                    flipCounter = 0;
                }
                else
                {
                    flipCounter++;
                }
            }

            data.GeneratingX = Math.Clamp((int)px, 50, world.Width - 50);
            data.GeneratingY = Math.Clamp((int)py, 40, world.Height - 50);
            hall.EndX = data.GeneratingX;
            hall.EndY = data.GeneratingY;
            return hall;
        }

        private static void GenerateLegacyEntrance(WorldGenerationContext context, DungeonRuntimeData data,
            ushort brickTile, ushort brickWall, int i, int j, int seed)
        {
            var world = context.World;
            var entRng = new GenerationRandom(seed);

            int shaftEndY = j;
            bool onSurface = !context.DrunkWorldGen && !context.NoSurfaceSecretSeed && !context.RemixWorldGen;
            if (onSurface)
            {
                // Anchor dungeon entrance directly on actual surface terrain at x = i
                int groundY = FindDungeonSurfaceY(context, i);
                j = groundY;
            }

            int topY = (int)(j - data.EntranceStrengthY * 0.45);
            data.DungeonBounds.UpdateBounds(i, topY);

            int dir = i <= world.Width / 2 ? 1 : -1;
            if (context.DrunkWorldGen || context.GetGoodWorldGen) dir = -dir;

            int minX = Math.Clamp((int)(i - data.EntranceStrengthX * 0.6 - entRng.Next(2, 5)), 1, world.Width - 2);
            int maxX = Math.Clamp((int)(i + data.EntranceStrengthX * 0.6 + entRng.Next(2, 5)), 1, world.Width - 2);
            int minY = Math.Clamp((int)(topY - data.EntranceStrengthY * 0.6 - entRng.Next(2, 5)), 1, world.Height - 2);
            int maxY = Math.Clamp((int)(topY + data.EntranceStrengthY * 0.6 + entRng.Next(8, 16)), 1, world.Height - 2);
            data.DungeonBounds.UpdateBounds(minX, minY, maxX, maxY);

            // Clear terrain covering the entrance roof/facade (up to open sky on surface worlds)
            int clearTopY = onSurface ? Math.Max(4, minY - 24) : Math.Max(1, minY - 6);
            for (int x = Math.Max(1, minX - 4); x < Math.Min(world.Width - 1, maxX + 4); x++)
            {
                for (int y = clearTopY; y < Math.Min(world.Height - 1, maxY + 2); y++)
                {
                    int idx = world.Index(x, y);
                    world.Liquid[idx] = 0;
                    world.LiquidType[idx] = 0;
                    if (IsOpenDungeonTile(world, x, y)) continue;
                    world.ClearTile(x, y);
                    if (y < context.WorldSurface) world.SetWall(x, y, 0);
                }
            }

            for (int x = minX; x < maxX; x++)
            {
                for (int y = minY; y < maxY; y++)
                {
                    int idx = world.Index(x, y);
                    world.Liquid[idx] = 0;
                    if (world.WallType[idx] != brickWall)
                    {
                        ushort w = (x > minX + 1 && x < maxX - 2 && y > minY + 1 && y < maxY - 2) ? brickWall : (ushort)0;
                        world.SetWall(x, y, w);
                        world.SetTile(x, y, brickTile);
                    }
                }
            }

            // Roof turrets
            int a1MaxX = Math.Clamp(minX + 5 + entRng.Next(4), 1, world.Width - 2);
            int a1MinY = Math.Clamp(minY - 3 - entRng.Next(3), 1, world.Height - 2);
            for (int x = minX; x < a1MaxX; x++)
                for (int y = a1MinY; y < minY; y++)
                    world.SetTile(x, y, brickTile);

            int a2MinX = Math.Clamp(maxX - 5 - entRng.Next(4), 1, world.Width - 2);
            int a2MinY = Math.Clamp(minY - 3 - entRng.Next(3), 1, world.Height - 2);
            for (int x = a2MinX; x < maxX; x++)
                for (int y = a2MinY; y < minY; y++)
                    world.SetTile(x, y, brickTile);

            // Pillars down to surface
            int pillarStride = entRng.Next(4) + 2;
            int pillarOffset = entRng.Next(2);
            int pillarMinY = Math.Clamp(minY - 3 - pillarOffset - 1, 1, world.Height - 2);
            for (int x = minX; x < maxX; x += pillarStride)
                for (int y = pillarMinY; y < minY; y++)
                    world.SetTile(x, y, brickTile);

            for (int x = minX; x < maxX; x++)
            {
                for (int y = maxY - 1; y < context.WorldSurface && y < world.Height - 10; y++)
                {
                    if (IsOpenDungeonTile(world, x, y)) continue;
                    world.Liquid[world.Index(x, y)] = 0;
                    world.SetTile(x, y, brickTile);
                    if (x > minX && x < maxX - 1)
                        world.SetWall(x, y, brickWall);
                }
            }

            // Inner clear (keep ceiling/floor/side brick shells intact; Y uses 0.5 factor like X)
            int innerMinX = Math.Clamp((int)(i - data.EntranceStrengthX * 0.45), minX + 3, maxX - 4);
            int innerMaxX = Math.Clamp((int)(i + data.EntranceStrengthX * 0.45), innerMinX + 2, maxX - 3);
            int innerMinY = Math.Clamp((int)(topY - data.EntranceStrengthY * 0.45), minY + 3, maxY - 5);
            int innerMaxY = Math.Clamp((int)(topY + data.EntranceStrengthY * 0.45), innerMinY + 6, maxY - 3);
            for (int x = innerMinX; x < innerMaxX; x++)
                for (int y = innerMinY; y < innerMaxY; y++)
                {
                    world.ClearTile(x, y);
                    world.SetWall(x, y, brickWall);
                }

            // Connect entrance hall bottom down into the ascending shaft so the dungeon is always walkable
            int shaftLinkMinX = Math.Clamp(i - 3, innerMinX, innerMaxX - 1);
            int shaftLinkMaxX = Math.Clamp(i + 3, shaftLinkMinX + 1, innerMaxX);
            int shaftLinkBottom = Math.Clamp(Math.Max(maxY + 6, shaftEndY + 8), innerMaxY, world.Height - 10);
            for (int x = shaftLinkMinX; x <= shaftLinkMaxX; x++)
                for (int y = innerMaxY; y <= shaftLinkBottom; y++)
                {
                    world.ClearTile(x, y);
                    world.SetWall(x, y, brickWall);
                }

            // Porch extension & Old Man spawn (uses EntranceStrengthX2 / EntranceStrengthY2)
            int porchLen = Math.Clamp(data.EntranceStrengthX2 / 2, 14, 26);
            int porchHeight = Math.Clamp(data.EntranceStrengthY2, 10, 15);
            int floorY = innerMaxY; // solid brick floor sits at floorY..floorY+2
            int porchStartX = dir > 0 ? maxX - 2 : minX + 1 - porchLen;
            int porchEndX = dir > 0 ? maxX - 2 + porchLen : minX + 1;
            porchStartX = Math.Clamp(porchStartX, 5, world.Width - 6);
            porchEndX = Math.Clamp(porchEndX, porchStartX + 6, world.Width - 5);
            int porchRoofTopY = Math.Clamp(floorY - porchHeight - 3, 5, floorY - 8);
            int porchCeilingY = porchRoofTopY + 3;

            // Clear air above porch & inside porch (clear hillside above roof on surface worlds)
            int porchClearTopY = onSurface ? Math.Max(4, porchRoofTopY - 24) : Math.Max(4, porchRoofTopY - 6);
            for (int x = porchStartX - 2; x <= porchEndX + 2; x++)
            {
                for (int y = porchClearTopY; y < floorY; y++)
                {
                    if (!world.InWorld(x, y, 4)) continue;
                    int idx = world.Index(x, y);
                    world.Liquid[idx] = 0;
                    world.LiquidType[idx] = 0;
                    if (x < minX || x >= maxX || y >= porchCeilingY)
                        world.ClearTile(x, y);
                    if (y < context.WorldSurface && (x < minX || x >= maxX))
                        world.SetWall(x, y, 0);
                }
            }

            // Porch roof + crenellations
            for (int x = porchStartX; x <= porchEndX; x++)
            {
                for (int y = porchRoofTopY; y < porchCeilingY; y++)
                    if (world.InWorld(x, y, 4)) world.SetTile(x, y, brickTile);
                if ((x - porchStartX) % 3 == 0 && world.InWorld(x, porchRoofTopY - 1, 4))
                    world.SetTile(x, porchRoofTopY - 1, brickTile);
            }

            // Porch back wall + solid brick foundation down to surface
            for (int x = porchStartX + 1; x < porchEndX; x++)
            {
                for (int y = porchCeilingY; y < floorY; y++)
                    if (world.InWorld(x, y, 4)) world.SetWall(x, y, brickWall);
            }
            for (int x = porchStartX; x <= porchEndX; x++)
            {
                int baseBottom = Math.Min(world.Height - 10, Math.Max(floorY + 6, context.WorldSurface + 4));
                for (int y = floorY; y <= baseBottom; y++)
                {
                    if (!world.InWorld(x, y, 4)) continue;
                    if (IsOpenDungeonTile(world, x, y)) continue;
                    if (y > floorY + 3 && SolidTile(world, x, y) && !IsDungeonBrick(world.GetTileType(x, y)))
                        break;
                    world.Liquid[world.Index(x, y)] = 0;
                    world.SetTile(x, y, brickTile);
                    if (x > porchStartX && x < porchEndX)
                        world.SetWall(x, y, brickWall);
                }
            }

            // Open archway between main entrance hall and porch
            int archMinX = dir > 0 ? innerMaxX - 1 : porchEndX - 3;
            int archMaxX = dir > 0 ? porchStartX + 3 : innerMinX + 1;
            int archTopY = Math.Max(porchCeilingY + 1, floorY - 7);
            for (int x = Math.Min(archMinX, archMaxX); x <= Math.Max(archMinX, archMaxX); x++)
                for (int y = archTopY; y < floorY; y++)
                    if (world.InWorld(x, y, 4))
                    {
                        world.ClearTile(x, y);
                        world.SetWall(x, y, brickWall);
                    }

            // Decorative outer pillars supporting porch roof (leave bottom 6 tiles open to walk in)
            int outerPillarX = dir > 0 ? porchEndX - 1 : porchStartX + 1;
            int midPillarX = (porchStartX + porchEndX) / 2;
            for (int y = porchCeilingY; y < Math.Min(floorY - 6, porchCeilingY + 4); y++)
            {
                if (world.InWorld(outerPillarX, y, 4)) world.SetTile(outerPillarX, y, brickTile);
                if (world.InWorld(midPillarX, y, 4)) world.SetTile(midPillarX, y, brickTile);
            }

            // Entrance steps leading down from porch outside edge
            int stepEdgeX = dir > 0 ? porchEndX + 1 : porchStartX - 1;
            for (int s = 0; s < 5; s++)
            {
                int sx = stepEdgeX + dir * s;
                int sy = floorY + s;
                if (!world.InWorld(sx, sy, 4)) break;
                for (int cy = sy - 6; cy < sy; cy++)
                    if (world.InWorld(sx, cy, 4)) world.ClearTile(sx, cy);
                for (int fy = sy; fy < Math.Min(world.Height - 10, sy + 8); fy++)
                {
                    if (fy > sy + 1 && SolidTile(world, sx, fy)) break;
                    world.SetTile(sx, fy, brickTile);
                }
            }

            // Hang a chandelier inside the porch and inside the main entrance hall
            int porchMidX = (porchStartX + porchEndX) / 2;
            if (world.InWorld(porchMidX, porchCeilingY + 2, 4))
                PlaceMultiTile(world, porchMidX - 1, porchCeilingY, TileID.Chandeliers, 3, 3, 0, 0);
            int hallMidX = (innerMinX + innerMaxX) / 2;
            if (world.InWorld(hallMidX, innerMinY + 2, 4))
                PlaceMultiTile(world, hallMidX - 1, innerMinY, TileID.Chandeliers, 3, 3, 0, 0);

            data.DungeonBounds.UpdateBounds(porchStartX, porchRoofTopY, porchEndX, floorY + 6);

            world.DungeonX = Math.Clamp(porchMidX, 10, world.Width - 10);
            world.DungeonY = Math.Clamp(floorY - 1, 10, world.Height - 20);
        }

        private static bool IsOpenDungeonTile(WorldMap world, int x, int y) =>
            !world.IsActive(x, y) && IsDungeonWall(world.GetWallType(x, y));
    }
}
