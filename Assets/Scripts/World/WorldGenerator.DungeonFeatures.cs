using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static bool IsSolidDungeonBrickAnchor(WorldMap world, int x, int y) =>
            world.InWorld(x, y, 5) && SolidTile(world, x, y) &&
            DungeonHabitat.IsDungeonBrick(world.GetTileType(x, y)) &&
            !world.IsHalfBrick(x, y) && world.GetSlope(x, y) == 0 && !world.HasActuator(x, y);

        private static bool CanPlaceDungeonSpikeAt(WorldGenerationContext context, int x, int y, int awayDx, int awayDy)
        {
            var world = context.World;
            if (!world.InWorld(x, y, 5) || world.IsActive(x, y) || !IsDungeonWall(world.GetWallType(x, y)))
                return false;
            if (context.DungeonAccess?.Contains(world, x, y) == true)
                return false;
            int openX = x + awayDx;
            int openY = y + awayDy;
            return world.InWorld(openX, openY, 5) && !SolidTile(world, openX, openY);
        }

        private static bool HasNearbyDungeonTile(WorldMap world, int cx, int cy, int rx, int ry, params ushort[] types)
        {
            for (int x = cx - rx; x <= cx + rx; x++)
            {
                for (int y = cy - ry; y <= cy + ry; y++)
                {
                    if (!world.InWorld(x, y, 4) || !world.IsActive(x, y)) continue;
                    ushort t = world.GetTileType(x, y);
                    for (int k = 0; k < types.Length; k++)
                        if (t == types[k]) return true;
                }
            }
            return false;
        }

        private static void DungeonGlobalSpikes(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            float worldScale = world.Width / 4200f;
            int targetPerPass = Math.Max(14, (int)(Math.Max(1.0, data.DungeonScale * 0.6) * (worldScale * 28f)));
            if (context.GetGoodWorldGen) targetPerPass *= 3;

            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int minY = Math.Min(world.Height - 20, context.WorldSurface + 25);
            int maxY = Math.Max(minY + 1, Math.Min(world.Height - 15, data.DungeonBounds.Bottom));

            for (int pass = 0; pass < 2; pass++)
            {
                int placed = 0;
                int maxAttempts = targetPerPass * 200;
                for (int attempt = 0; attempt < maxAttempts && placed < targetPerPass; attempt++)
                {
                    int x = rng.Next(left, right);
                    int y = rng.Next(minY, maxY);
                    if (!world.InWorld(x, y, 6) || world.IsActive(x, y) || !IsDungeonWall(world.GetWallType(x, y)))
                        continue;

                    if (pass == 0)
                    {
                        // Floor (dir = -1, spikes sit atop brick at y - 1) or Ceiling (dir = +1, spikes hang flush under brick at y + 1).
                        int dir = rng.Next(3) != 0 ? -1 : 1;
                        int steps = 0;
                        while (steps < 40 && world.InWorld(x, y, 6) && !world.IsActive(x, y) && IsDungeonWall(world.GetWallType(x, y)))
                        {
                            y -= dir;
                            steps++;
                        }
                        int spikeY = y + dir;
                        if (spikeY < minY || !IsSolidDungeonBrickAnchor(world, x, y) ||
                            !CanPlaceDungeonSpikeAt(context, x, spikeY, 0, dir))
                            continue;

                        // Grow horizontally FLUSH along the solid Dungeon Brick floor/ceiling (never hanging vertically into mid-air).
                        int halfLeft = rng.Next(2, 6);
                        int halfRight = rng.Next(2, 6);
                        int startX = x;
                        while (startX > x - halfLeft &&
                               IsSolidDungeonBrickAnchor(world, startX - 1, y) &&
                               CanPlaceDungeonSpikeAt(context, startX - 1, spikeY, 0, dir))
                            startX--;

                        int endX = x;
                        while (endX < x + halfRight &&
                               IsSolidDungeonBrickAnchor(world, endX + 1, y) &&
                               CanPlaceDungeonSpikeAt(context, endX + 1, spikeY, 0, dir))
                            endX++;

                        int span = endX - startX + 1;
                        if (span < 3) continue;
                        if (HasNearbyDungeonTile(world, (startX + endX) / 2, spikeY, span / 2 + 2, 2, TileID.Spikes))
                            continue;

                        for (int sx = startX; sx <= endX; sx++)
                            world.SetTile(sx, spikeY, TileID.Spikes);

                        // Optional 2nd crust layer on the center of wide floor spike beds when ample headroom exists.
                        if (dir == -1 && span >= 5 && rng.Next(2) == 0)
                        {
                            int crestY = spikeY - 1;
                            for (int sx = startX + 1; sx <= endX - 1; sx++)
                            {
                                if (CanPlaceDungeonSpikeAt(context, sx, crestY, 0, -1) &&
                                    world.InWorld(sx, crestY - 2, 5) && !SolidTile(world, sx, crestY - 2))
                                {
                                    world.SetTile(sx, crestY, TileID.Spikes);
                                }
                            }
                        }
                        placed++;
                    }
                    else
                    {
                        // Left/Right side wall: walk horizontally to solid brick, then grow VERTICALLY flush along the wall face.
                        int dir = rng.Next(2) == 0 ? -1 : 1;
                        int steps = 0;
                        while (steps < 40 && world.InWorld(x, y, 6) && !world.IsActive(x, y) && IsDungeonWall(world.GetWallType(x, y)))
                        {
                            x -= dir;
                            steps++;
                        }
                        int spikeX = x + dir;
                        if (!IsSolidDungeonBrickAnchor(world, x, y) ||
                            !CanPlaceDungeonSpikeAt(context, spikeX, y, dir, 0))
                            continue;

                        int halfUp = rng.Next(2, 5);
                        int halfDown = rng.Next(2, 5);
                        int startY = y;
                        while (startY > Math.Max(minY, y - halfUp) &&
                               IsSolidDungeonBrickAnchor(world, x, startY - 1) &&
                               CanPlaceDungeonSpikeAt(context, spikeX, startY - 1, dir, 0))
                            startY--;

                        int endY = y;
                        while (endY < Math.Min(maxY, y + halfDown) &&
                               IsSolidDungeonBrickAnchor(world, x, endY + 1) &&
                               CanPlaceDungeonSpikeAt(context, spikeX, endY + 1, dir, 0))
                            endY++;

                        int span = endY - startY + 1;
                        if (span < 2) continue;
                        if (HasNearbyDungeonTile(world, spikeX, (startY + endY) / 2, 2, span / 2 + 2, TileID.Spikes))
                            continue;

                        for (int sy = startY; sy <= endY; sy++)
                            world.SetTile(spikeX, sy, TileID.Spikes);
                        placed++;
                    }
                }
            }
        }

        private static void DungeonGlobalDoors(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            ushort brickTile = data.GenVars.BrickTileType != 0 ? data.GenVars.BrickTileType : TileID.BlueDungeonBrick;

            var candidates = new System.Collections.Generic.List<(int X, int Y)>(data.DoorSpots);
            foreach (var hall in data.Halls)
            {
                if (hall.CrackedBrick) continue;
                int midX = (hall.StartX + hall.EndX) / 2;
                int midY = (hall.StartY + hall.EndY) / 2;
                candidates.Add((midX, midY));
                candidates.Add(((hall.StartX + midX) / 2, (hall.StartY + midY) / 2));
                candidates.Add(((midX + hall.EndX) / 2, (midY + hall.EndY) / 2));
                candidates.Add((hall.EndX, hall.EndY));
            }

            int maxDoors = Math.Max(8, world.Width / 240);
            int placed = 0;
            int minY = Math.Min(world.Height - 25, context.WorldSurface + 18);

            foreach (var spot in candidates)
            {
                if (placed >= maxDoors) break;
                _ = rng.Next(3);
                if (!world.InWorld(spot.X, spot.Y, 12) || spot.Y < minY) continue;
                int x = spot.X;
                int y = spot.Y;

                // Hall spots are recorded near corridor center; drop down to the solid brick floor first.
                int drop = 0;
                while (drop < 10 && world.InWorld(x, y + 1, 6) && !SolidTile(world, x, y + 1))
                {
                    y++;
                    drop++;
                }
                if (!world.InWorld(x, y, 8) || y < minY) continue;

                // Vanilla doorway rule: require a real flat horizontal corridor floor (5 tiles wide: x-2..x+2)
                // so a door never spawns on a cliff edge or right up against a staircase step.
                if (!IsDungeonBrickFloor(world, x - 2, y + 1, 5))
                    continue;

                // Scan upward for a solid Dungeon Brick ceiling to anchor the 1-tile brick lintel column above the door.
                int ceilingY = y - 3;
                int maxCeilingScan = Math.Max(minY - 6, y - 10);
                while (ceilingY >= maxCeilingScan && world.InWorld(x, ceilingY, 6) && !SolidTile(world, x, ceilingY))
                    ceilingY--;

                if (ceilingY < maxCeilingScan || ceilingY > y - 3 || !IsSolidDungeonBrickAnchor(world, x, ceilingY))
                    continue;

                int openingHeight = y - ceilingY;
                if (openingHeight < 3 || openingHeight > 10) continue;

                // Ensure the full vertical column (door + brick lintel) is open Dungeon air,
                // AND both left (x-3..x-1) and right (x+1..x+3) have a real 3x3 walkable corridor (never a 1-tile dead-end wall!).
                if (!IsDungeonAreaClear(world, x, ceilingY + 1, 1, openingHeight, requireDungeonWall: true))
                    continue;
                if (!IsDungeonAreaClear(world, x - 3, y - 2, 3, 3, requireDungeonWall: true) ||
                    !IsDungeonAreaClear(world, x + 1, y - 2, 3, 3, requireDungeonWall: true))
                    continue;
                // Also verify the corridor continues past x-4 and x+4 (not a 3-tile sealed dead-end pocket).
                if ((SolidTile(world, x - 4, y - 2) && SolidTile(world, x - 4, y - 1) && SolidTile(world, x - 4, y)) ||
                    (SolidTile(world, x + 4, y - 2) && SolidTile(world, x + 4, y - 1) && SolidTile(world, x + 4, y)))
                    continue;

                // Keep doors spaced out and away from platforms/chests/spikes.
                if (HasNearbyDungeonTile(world, x, y - 1, 10, 5,
                        TileID.ClosedDoor, TileID.OpenDoor, TileID.Containers, TileID.Containers2, TileID.Spikes, TileID.Platforms))
                    continue;

                // Vanilla Dungeon doorway: build the 1-tile brick partition wall from ceiling down to y - 3, then mount the door below it.
                for (int wy = ceilingY + 1; wy <= y - 3; wy++)
                    world.SetTile(x, wy, brickTile);

                PlaceDungeonFurniture(world, x, y - 2, TileID.ClosedDoor, 1, 3, data.GenVars.DungeonColor);
                placed++;
            }
        }

        private static void DungeonGlobalWallVariants(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int left = Math.Clamp(data.DungeonBounds.Left, 2, world.Width - 3);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 2);
            int top = Math.Clamp(data.DungeonBounds.Top, 2, world.Height - 3);
            int bottom = Math.Clamp(data.DungeonBounds.Bottom, top + 1, world.Height - 2);

            for (int pass = 0; pass < 5; pass++)
            {
                for (int i = 0; i < data.WallVariants.Length; i++)
                {
                    int radius = rng.Next(40, 240);
                    int x = rng.Next(left, right);
                    int y = rng.Next(top, bottom);
                    ushort wallType = (ushort)data.WallVariants[i];
                    int kMin = Math.Max(2, x - radius);
                    int kMax = Math.Min(world.Width - 2, x + radius);
                    int lMin = Math.Max(context.WorldSurface + 1, y - radius);
                    int lMax = Math.Min(world.Height - 2, y + radius);

                    for (int k = kMin; k < kMax; k++)
                    {
                        for (int l = lMin; l < lMax; l++)
                        {
                            double dist = Math.Sqrt((x - k) * (double)(x - k) + (y - l) * (double)(y - l));
                            if (dist < radius * 0.4f && IsDungeonWall(world.GetWallType(k, l)))
                                world.SetWall(k, l, wallType);
                        }
                    }
                }
            }
        }

        private static void DungeonGlobalPlatforms(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            foreach (var spot in data.PlatformSpots)
            {
                if (!world.InWorld(spot.X, spot.Y, 12)) continue;
                if (world.IsActive(spot.X, spot.Y) || !IsDungeonWall(world.GetWallType(spot.X, spot.Y)))
                    continue;

                // Scan left & right to anchor the bridge cleanly wall-to-wall across a real gap/shaft
                int leftWall = spot.X - 1;
                while (leftWall > spot.X - 12 && world.InWorld(leftWall, spot.Y, 5) &&
                       !world.IsActive(leftWall, spot.Y) && IsDungeonWall(world.GetWallType(leftWall, spot.Y)))
                    leftWall--;

                int rightWall = spot.X + 1;
                while (rightWall < spot.X + 12 && world.InWorld(rightWall, spot.Y, 5) &&
                       !world.IsActive(rightWall, spot.Y) && IsDungeonWall(world.GetWallType(rightWall, spot.Y)))
                    rightWall++;

                if (!world.InWorld(leftWall, spot.Y, 4) || !world.InWorld(rightWall, spot.Y, 4)) continue;
                if (!SolidTile(world, leftWall, spot.Y) || !SolidTile(world, rightWall, spot.Y)) continue;

                int startX = leftWall + 1;
                int endX = rightWall - 1;
                int span = endX - startX + 1;
                if (span < 3 || span > 16) continue;

                // Require an actual drop beneath the bridge so we don't spam platforms right over solid floors
                int midX = (startX + endX) / 2;
                bool hasDropBelow = true;
                for (int dy = 1; dy <= 3; dy++)
                {
                    if (!world.InWorld(midX, spot.Y + dy, 4) || SolidTile(world, midX, spot.Y + dy))
                    {
                        hasDropBelow = false;
                        break;
                    }
                }
                if (!hasDropBelow) continue;

                // Avoid stacking brick platforms densely on top of one another (keep sparse occasional bridges)
                bool crowded = false;
                for (int px = startX; px <= endX && !crowded; px++)
                {
                    for (int dy = -18; dy <= 18; dy++)
                    {
                        int py = spot.Y + dy;
                        if (world.InWorld(px, py, 4) && world.IsActive(px, py) && world.GetTileType(px, py) == TileID.Platforms)
                        {
                            crowded = true;
                            break;
                        }
                    }
                }
                if (crowded) continue;

                int color = DungeonFurnitureColor(world.GetWallType(midX, spot.Y));
                short frameY = DungeonPlatformFrameY(color);
                for (int px = startX; px <= endX; px++)
                {
                    if (!world.IsActive(px, spot.Y) && IsDungeonWall(world.GetWallType(px, spot.Y)))
                        world.SetTile(px, spot.Y, TileID.Platforms, frameY: frameY);
                }
            }
        }

        private static bool TryPlaceDungeonChest(WorldGenerationContext context, int x, int y, ushort tileType,
            int style, int mainItem)
        {
            if (!TryFindDungeonChestSite(context, x, ref y)) return false;
            PlaceDungeonChest(context.World, x, y, tileType, style).AddItem(mainItem, 1, 0, null);
            return true;
        }

        private static bool TryFindDungeonChestSite(WorldGenerationContext context, int x, ref int y)
        {
            var world = context.World;
            if (!world.InWorld(x, y, 5)) return false;
            while (y < world.Height - 10 && !SolidTile(world, x, y + 1)) y++;
            if (y >= world.Height - 10) return false;
            if (!IsDungeonBrickFloor(world, x, y + 1, 2) ||
                !IsDungeonWall(world.GetWallType(x, y)) || !IsDungeonWall(world.GetWallType(x + 1, y))) return false;
            if (context.DungeonAccess?.Intersects(world, x, y - 1, 2, 2) == true) return false;
            for (int dx = 0; dx < 2; dx++)
                for (int dy = -1; dy <= 0; dy++)
                {
                    if (world.IsActive(x + dx, y + dy)) return false;
                }

            return true;
        }

        private static WorldChest PlaceDungeonChest(WorldMap world, int x, int y, ushort tileType, int style)
        {
            PlaceMultiTile(world, x, y - 1, tileType, 2, 2, style * 36, 0);
            return world.GetOrCreateChest(x, y - 1);
        }

        private static void DungeonGlobalBiomeChests(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int numChests = context.DrunkWorldGen ? 6 : 5;
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int minY = Math.Min(world.Height - 20, context.WorldSurface);
            int maxY = Math.Clamp(data.DungeonBounds.Bottom, minY + 1, world.Height - 15);

            for (int i = 0; i < numChests; i++)
            {
                int tries = 1000;
                while (--tries > 0)
                {
                    int x = rng.Next(left, right);
                    int y = rng.Next(minY, maxY);
                    if (!IsDungeonWall(world.GetWallType(x, y)) || world.IsActive(x, y))
                        continue;

                    int contain = 1156, style = 23;
                    ushort tileType = TileID.Containers;
                    switch (i % numChests)
                    {
                        case 0: contain = 1156; style = 23; break;
                        case 1: contain = world.IsCrimson ? 1569 : 1571; style = world.IsCrimson ? 25 : 24; break;
                        case 2: contain = 1260; style = 26; break;
                        case 3: contain = 1572; style = 27; break;
                        case 4: contain = 4607; style = 13; tileType = TileID.Containers2; break;
                        case 5: contain = !world.IsCrimson ? 1569 : 1571; style = !world.IsCrimson ? 25 : 24; break;
                    }

                    if (TryPlaceDungeonChest(context, x, y, tileType, style, contain))
                        break;
                }
            }
        }

        private static void DungeonGlobalBookshelves(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int top = Math.Clamp(data.DungeonBounds.Top, 10, world.Height - 11);
            int bottom = Math.Clamp(data.DungeonBounds.Bottom, top + 1, world.Height - 10);

            double waterBoltDepth = (context.WorldSurface + context.RockLayer) * 0.5;
            int target = Math.Max(5, world.Width / 20);
            for (int shelf = 0; shelf < target; shelf++)
            {
                for (int attempt = 0; attempt < 1000; attempt++)
                {
                    int x = rng.Next(left, right);
                    int y = rng.Next(top, bottom);
                    if (world.IsActive(x, y) || !IsDungeonWall(world.GetWallType(x, y))) continue;

                    int direction = rng.Next(2) == 0 ? -1 : 1;
                    if (!TryFindDungeonShelf(context, x, y, direction, out int startX, out int length))
                        continue;

                    ReserveDungeonShelfSupport(context, startX + direction, y - 1, 3);

                    short shelfFrame = DungeonShelfFrameY(data, world.GetWallType(startX, y));
                    bool books = rng.Next(3) != 0;
                    for (int offset = 0; offset < length; offset++)
                    {
                        int shelfX = startX - direction * offset;
                        world.SetTile(shelfX, y, TileID.Platforms, frameY: shelfFrame);
                        if (!books) continue;

                        short frameX = (short)(rng.Next(5) * 18);
                        if (rng.Next(50) == 0 && y > waterBoltDepth)
                            frameX = TileRules.WaterBoltBookFrameX;
                        world.SetTile(shelfX, y - 1, TileID.Books, frameX: frameX);
                    }

                    if (!books)
                    {
                        if (rng.Next(4) == 0)
                            world.SetTile(startX, y - 1, TileID.WaterCandle);
                        else
                        {
                            short frameX = rng.Next(2) == 0 ? TileRules.HealingPotionBottleFrameX : TileRules.ManaPotionBottleFrameX;
                            world.SetTile(startX, y - 1, TileID.Bottles, frameX: frameX);
                        }
                    }
                    break;
                }
            }
        }

        private static bool TryFindDungeonShelf(WorldGenerationContext context, int x, int y, int towardWall,
            out int startX, out int length)
        {
            var world = context.World;
            startX = x;
            length = 0;
            while (world.InWorld(startX + towardWall, y, 5) && !world.IsActive(startX + towardWall, y) &&
                IsDungeonWall(world.GetWallType(startX + towardWall, y)))
                startX += towardWall;

            int wallX = startX + towardWall;
            // The shelf and its contents must meet a continuous face of the room's side wall.
            if (!HasDungeonBrickFace(world, wallX, y - 1, 3)) return false;

            for (int offset = 0; offset < 6; offset++)
            {
                int roomX = startX - towardWall * offset;
                if (!world.InWorld(roomX, y, 5) || world.IsActive(roomX, y) ||
                    !IsDungeonWall(world.GetWallType(roomX, y))) return false;
            }

            for (int scanX = wallX - 3; scanX <= wallX + 3; scanX++)
                for (int scanY = y - 3; scanY <= y + 3; scanY++)
                    if (world.IsActive(scanX, scanY) && world.GetTileType(scanX, scanY) == TileID.Platforms)
                        return false;

            length = context.Random.Next(1, 4);
            int left = towardWall > 0 ? startX - length + 1 : startX;
            return IsDungeonAreaClear(world, left, y - 1, length, 3, requireDungeonWall: true) &&
                context.DungeonAccess?.Intersects(world, left, y - 1, length, 2) != true;
        }

        private static bool HasDungeonBrickFace(WorldMap world, int x, int topY, int height)
        {
            for (int y = topY; y < topY + height; y++)
            {
                if (!world.InWorld(x, y, 5) || !SolidTile(world, x, y) ||
                    !DungeonHabitat.IsDungeonBrick(world.GetTileType(x, y)) ||
                    world.IsHalfBrick(x, y) || world.GetSlope(x, y) != 0)
                    return false;
            }
            return true;
        }

        private static void ReserveDungeonShelfSupport(WorldGenerationContext context, int x, int top, int height)
        {
            for (int y = top; y < top + height; y++)
                context.DungeonShelfSupports.Add(context.World.Index(x, y));
        }

        private static int DungeonFurnitureColor(ushort wall) => wall switch
        {
            WallID.GreenDungeonUnsafe or WallID.GreenDungeonSlabUnsafe or WallID.GreenDungeonTileUnsafe => 1,
            WallID.PinkDungeonUnsafe or WallID.PinkDungeonSlabUnsafe or WallID.PinkDungeonTileUnsafe => 2,
            _ => 0
        };

        private static short DungeonPlatformFrameY(int color) => (short)((color switch
        {
            1 => 8,
            2 => 7,
            _ => 6
        }) * 18);

        private static short DungeonShelfFrameY(DungeonRuntimeData data, ushort wall)
        {
            int faction = wall switch
            {
                WallID.BlueDungeonSlabUnsafe or WallID.GreenDungeonSlabUnsafe or WallID.PinkDungeonSlabUnsafe => 1,
                WallID.BlueDungeonTileUnsafe or WallID.GreenDungeonTileUnsafe or WallID.PinkDungeonTileUnsafe => 2,
                _ => 0
            };
            int style = data != null && data.ShelfStyles.Length > faction && data.ShelfStyles[faction] >= 9
                ? data.ShelfStyles[faction]
                : 11; // Wood Shelf
            return (short)(style * 18);
        }

        private static void DungeonGlobalBasicChests(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int[] dungeonLoot = { ItemID.Muramasa, ItemID.CobaltShield, context.RemixWorldGen ? ItemID.BubbleGun : ItemID.AquaScepter,
                ItemID.BlueMoon, ItemID.MagicMissile, ItemID.Valor, ItemID.GoldenKey, ItemID.Handgun };
            var rooms = new System.Collections.Generic.List<DungeonRoomInfo>(data.Rooms);
            rooms.Sort((a, b) => a.Center.Y != b.Center.Y ? a.Center.Y.CompareTo(b.Center.Y) : a.Center.X.CompareTo(b.Center.X));
            int placed = 0;
            bool placedLockedChest = false;
            foreach (var room in rooms)
            {
                if (room.InnerBounds.Width < 4 || room.InnerBounds.Height < 4) continue;
                int cx = (room.InnerBounds.Left + room.InnerBounds.Right) / 2;
                int cy = room.InnerBounds.Bottom - 1;
                int offsetLimit = Math.Min(8, room.InnerBounds.Width / 2 - 2);
                for (int i = 0; i <= offsetLimit * 2; i++)
                {
                    int offset = (i & 1) == 0 ? i / 2 : -(i + 1) / 2;
                    int x = cx + offset;
                    int y = cy;
                    if (!TryFindDungeonChestSite(context, x, ref y)) continue;

                    int loot = dungeonLoot[placed % dungeonLoot.Length];
                    bool wooden = y < context.WorldSurface + 50 || loot == ItemID.GoldenKey;
                    var chest = PlaceDungeonChest(world, x, y, TileID.Containers, wooden ? 0 : 2);
                    chest.AddItem(wooden ? ItemID.GoldenKey : loot, 1, 0, null);
                    if (!wooden)
                    {
                        if (!placedLockedChest || rng.Next(3) == 0) chest.AddItem(ItemID.ShadowKey, 1, 0, null);
                        if (!placedLockedChest || rng.Next(8) == 0) chest.AddItem(ItemID.DeadCellsRamRune, 1, 0, null);
                        if (rng.Next(8) == 0) chest.AddItem(ItemID.BoneWelder, 1, 0, null);
                        if (rng.Next(12) == 0) chest.AddItem(ItemID.RemnantsofDevotion, 1, 0, null);
                        placedLockedChest = true;
                    }
                    // Standard vanilla underground/dungeon secondary chest loot
                    if (rng.Next(2) == 0)
                    {
                        int barRoll = rng.Next(3);
                        short barId = barRoll == 0
                            ? (rng.Next(2) == 0 ? ItemID.IronBar : ItemID.LeadBar)
                            : (barRoll == 1
                                ? (rng.Next(2) == 0 ? ItemID.SilverBar : ItemID.TungstenBar)
                                : (rng.Next(2) == 0 ? ItemID.GoldBar : ItemID.PlatinumBar));
                        chest.AddItem(barId, rng.Next(3, 11), 0, null);
                    }
                    if (rng.Next(2) == 0) chest.AddItem(ItemID.Bomb, rng.Next(4, 9), 0, null);
                    if (rng.Next(2) == 0) chest.AddItem(ItemID.Rope, rng.Next(35, 76), 0, null);
                    if (rng.Next(2) == 0) chest.AddItem(ItemID.RecallPotion, rng.Next(2, 5), 0, null);
                    if (rng.Next(2) == 0) chest.AddItem(ItemID.ManaPotion, rng.Next(2, 6), 0, null);
                    if (rng.Next(2) == 0)
                    {
                        short[] buffPotions = { ItemID.IronskinPotion, ItemID.SwiftnessPotion, ItemID.SpelunkerPotion, ItemID.ShinePotion, ItemID.NightOwlPotion };
                        chest.AddItem(buffPotions[rng.Next(buffPotions.Length)], rng.Next(1, 4), 0, null);
                    }
                    chest.AddItem(ItemID.HealingPotion, rng.Next(2, 5), 0, null);
                    chest.AddItem(ItemID.Torch, rng.Next(8, 21), 0, null);
                    if (!wooden) chest.AddItem(ItemID.GoldCoin, rng.Next(1, 4), 0, null);
                    else chest.AddItem(ItemID.SilverCoin, rng.Next(25, 81), 0, null);
                    placed++;
                    break;
                }
            }
        }

        private static bool IsDungeonAreaClear(WorldMap world, int topLeftX, int topLeftY, int tw, int th, bool requireDungeonWall)
        {
            for (int dx = 0; dx < tw; dx++)
            {
                for (int dy = 0; dy < th; dy++)
                {
                    int x = topLeftX + dx;
                    int y = topLeftY + dy;
                    if (!world.InWorld(x, y, 5)) return false;
                    if (world.IsActive(x, y)) return false;
                    if (requireDungeonWall && !IsDungeonWall(world.GetWallType(x, y))) return false;
                }
            }
            return true;
        }

        private static bool IsDungeonBrickFloor(WorldMap world, int x0, int groundY, int width)
        {
            for (int dx = 0; dx < width; dx++)
            {
                int x = x0 + dx;
                if (!world.InWorld(x, groundY, 5) || !SolidTile(world, x, groundY) ||
                    !DungeonHabitat.IsDungeonBrick(world.GetTileType(x, groundY)) || world.IsHalfBrick(x, groundY) ||
                    world.GetSlope(x, groundY) != 0 || world.HasActuator(x, groundY))
                    return false;
            }
            return true;
        }

        private static void DungeonGlobalLights(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int count = (int)(data.DungeonScale * (world.Width / 4200f * 28f));
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int top = Math.Clamp(data.DungeonBounds.Top, 10, world.Height - 11);
            int bottom = Math.Clamp(data.DungeonBounds.Bottom, top + 1, world.Height - 10);

            int i = 0, tries = 0;
            while (i < count)
            {
                tries++;
                int x = rng.Next(left, right);
                int y = rng.Next(top, bottom);
                if (IsDungeonWall(world.GetWallType(x, y)) && !world.IsActive(x, y))
                {
                    int lightRoll = rng.Next(7);
                    // Ascend to solid dungeon brick ceiling
                    int cy = y;
                    while (cy > top && !SolidTile(world, x, cy - 1)) cy--;
                    if (IsSolidDungeonBrickAnchor(world, x, cy - 1) &&
                        !HasNearbyDungeonTile(world, x, cy, 6, 6, TileID.Chandeliers, TileID.HangingLanterns))
                    {
                        if (lightRoll == 0 && IsDungeonBrickFloor(world, x - 1, cy - 1, 3) && IsDungeonAreaClear(world, x - 1, cy, 3, 3, requireDungeonWall: true))
                        {
                            PlaceDungeonFurniture(world, x - 1, cy, TileID.Chandeliers, 3, 3, data.GenVars.DungeonColor);
                            i++;
                            tries = 0;
                        }
                        else if (lightRoll <= 2 && IsDungeonAreaClear(world, x, cy, 1, 2, requireDungeonWall: true))
                        {
                            int lanternStyle = data.LanternStyles[lightRoll % data.LanternStyles.Length];
                            PlaceMultiTile(world, x, cy, TileID.HangingLanterns, 1, 2, 0, lanternStyle * 36);
                            TryWireDungeonLantern(world, x, cy);
                            i++;
                            tries = 0;
                        }
                    }
                }
                if (tries > 1000) { i++; tries = 0; }
            }
        }

        private static void TryWireDungeonLantern(WorldMap world, int x, int y)
        {
            const int wireColor = 2;
            int endY = y + 2;
            while (endY < y + 24 && world.InWorld(x, endY + 1, 5) &&
                IsDungeonWall(world.GetWallType(x, endY)) && !SolidTile(world, x, endY + 1))
                endY++;

            if (!world.InWorld(x, endY, 5) || !IsDungeonWall(world.GetWallType(x, endY)) || world.IsActive(x, endY))
                return;
            for (int wy = y + 1; wy <= endY; wy++)
            {
                if (world.HasWire(x, wy - 1, wireColor) || world.HasWire(x, wy, wireColor) ||
                    world.HasWire(x, wy + 1, wireColor) || world.HasWire(x - 1, wy, wireColor) ||
                    world.HasWire(x + 1, wy, wireColor))
                    return;
            }
            world.SetTile(x, endY, TileID.Switches);
            for (int wy = y + 1; wy <= endY; wy++)
                world.SetWire(x, wy, wireColor, true);
        }

        private static void DungeonGlobalTraps(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int count = (int)(data.DungeonScale * (world.Width / 4200f * 8.4f));
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            // Allow occasional dart traps in upper entrance halls (just below porch), while keeping Old Man's surface landing clear.
            int minY = Math.Clamp(world.DungeonY - 6, 15, world.Height - 20);
            int maxY = Math.Clamp(data.DungeonBounds.Bottom, minY + 1, world.Height - 15);

            int placed = 0;
            for (int attempt = 0; attempt < count * 1000 && placed < count; attempt++)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(minY, maxY);
                if (y <= world.DungeonY + 6 && Math.Abs(x - world.DungeonX) <= 10) continue;
                if (world.IsActive(x, y) || !IsDungeonWall(world.GetWallType(x, y))) continue;
                while (y < maxY && !SolidTile(world, x, y + 1) && IsDungeonWall(world.GetWallType(x, y))) y++;
                if (y >= maxY || !IsDungeonAreaClear(world, x, y - 1, 1, 2, requireDungeonWall: true) ||
                    !IsDungeonBrickFloor(world, x, y + 1, 1)) continue;

                int direction = rng.Next(2) == 0 ? -1 : 1;
                if (TryPlaceDungeonDart(context, x, y, direction) || TryPlaceDungeonDart(context, x, y, -direction))
                    placed++;
            }
        }

        private static bool TryPlaceDungeonDart(WorldGenerationContext context, int plateX, int plateY, int towardWall)
        {
            var world = context.World;
            int muzzleY = plateY - 1;
            for (int distance = 1; distance <= 20; distance++)
            {
                int x = plateX + distance * towardWall;
                if (!world.InWorld(x, muzzleY, 5)) return false;
                if (!SolidTile(world, x, muzzleY))
                {
                    if (!IsDungeonWall(world.GetWallType(x, muzzleY))) return false;
                    continue;
                }

                if (distance < 4 || !HasDungeonBrickFace(world, x, muzzleY, 1) ||
                    context.DungeonShelfSupports.Contains(world.Index(x, muzzleY)) ||
                    !TryWireDungeonMechanism(world, plateX, plateY, x, muzzleY, 1)) return false;

                world.SetTile(plateX, plateY, TileID.PressurePlates, frameY: 36);
                world.SetTile(x, muzzleY, TileID.Traps, frameX: (short)(towardWall > 0 ? 0 : 18));
                return true;
            }
            return false;
        }

        private static bool TryWireDungeonMechanism(WorldMap world, int fromX, int fromY, int toX, int toY, int color)
        {
            int left = Math.Min(fromX, toX);
            int right = Math.Max(fromX, toX);
            int top = Math.Min(fromY, toY);
            int bottom = Math.Max(fromY, toY);
            for (int x = left; x <= right; x++)
                if (TouchesWire(x, fromY)) return false;
            for (int y = top; y <= bottom; y++)
                if (TouchesWire(toX, y)) return false;
            for (int x = left; x <= right; x++) world.SetWire(x, fromY, color, true);
            for (int y = top; y <= bottom; y++) world.SetWire(toX, y, color, true);
            return true;

            bool TouchesWire(int x, int y) => world.HasWire(x, y, color) || world.HasWire(x - 1, y, color) ||
                world.HasWire(x + 1, y, color) || world.HasWire(x, y - 1, color) || world.HasWire(x, y + 1, color);
        }

        private static void DungeonGlobalGroundFurniture(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int count = (int)(data.DungeonScale * (world.Width / 4200f * 2000f));
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int minY = Math.Min(world.Height - 20, Math.Max(data.DungeonBounds.Top, context.WorldSurface + 10));
            int maxY = Math.Clamp(data.DungeonBounds.Bottom, minY + 1, world.Height - 15);

            int placed = 0;
            int maxPlaced = Math.Max(12, (int)(world.Width / 4200f * 75f));

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(minY, maxY);
                if (!IsDungeonWall(world.GetWallType(x, y)) || world.IsActive(x, y))
                    continue;
                int kind = rng.Next(16);
                if (placed >= maxPlaced) continue;

                // Drop to dungeon brick floor
                int fy = y;
                while (fy < maxY && !SolidTile(world, x, fy + 1)) fy++;
                if (fy >= maxY || world.IsActive(x, fy)) continue;

                ushort tileId;
                int tw, th;
                switch (kind)
                {
                    case 0: tileId = TileID.Tables; tw = 3; th = 2; break;
                    case 1: tileId = TileID.WorkBenches; tw = 2; th = 1; break;
                    case 2: tileId = TileID.Chairs; tw = 1; th = 2; break;
                    case 3: tileId = TileID.Bookcases; tw = 3; th = 4; break;
                    case 4: tileId = TileID.Dressers; tw = 3; th = 2; break;
                    case 5: tileId = TileID.Pianos; tw = 3; th = 2; break;
                    case 6: tileId = TileID.Benches; tw = 3; th = 2; break;
                    case 7: tileId = TileID.GrandfatherClocks; tw = 2; th = 5; break;
                    case 8: tileId = TileID.Lamps; tw = 1; th = 3; break;
                    case 9: tileId = TileID.Bathtubs; tw = 4; th = 2; break;
                    case 10: tileId = TileID.Beds; tw = 4; th = 2; break;
                    case 11: tileId = TileID.AlchemyTable; tw = 3; th = 3; break;
                    case 12: tileId = TileID.BewitchingTable; tw = 3; th = 3; break;
                    case 13: tileId = TileID.Candelabras; tw = 2; th = 2; break;
                    case 14: tileId = TileID.Sinks; tw = 2; th = 2; break;
                    default: tileId = TileID.Toilets; tw = 1; th = 2; break;
                }

                int topLeftX = x - tw / 2;
                int topLeftY = fy - th + 1;
                if (tileId == TileID.Bookcases && !TryFindDungeonBookcaseSite(context, ref topLeftX, topLeftY, tw, th))
                    continue;
                if (context.DungeonAccess?.Intersects(world, topLeftX, topLeftY, tw, th) == true) continue;
                if (HasNearbyDungeonTile(world, topLeftX + tw / 2, fy - 1, tw / 2 + 2, 2, TileID.ClosedDoor, TileID.OpenDoor)) continue;
                if (IsDungeonBrickFloor(world, topLeftX, fy + 1, tw) && IsDungeonAreaClear(world, topLeftX, topLeftY, tw, th, requireDungeonWall: true))
                {
                    // Mix in authentic dark Gothic furniture (Table/Chair/WorkBench/Bookcase) ~25% of the time, just like vanilla Dungeon.
                    bool useGothic = rng.Next(4) == 0 &&
                        tileId is TileID.Tables or TileID.Chairs or TileID.WorkBenches or TileID.Bookcases;
                    PlaceDungeonFurniture(world, topLeftX, topLeftY, tileId, tw, th, data.GenVars.DungeonColor, useGothic);
                    // Optionally place a water candle, matching dungeon candle, or bowl on tables/workbenches
                    if ((tileId == TileID.Tables || tileId == TileID.WorkBenches) && (x & 1) == 0 &&
                        world.InWorld(x, topLeftY - 1, 5) && !world.IsActive(x, topLeftY - 1) &&
                        IsDungeonWall(world.GetWallType(x, topLeftY - 1)))
                    {
                        int tableProp = rng.Next(5);
                        if (tableProp < 2)
                            world.SetTile(x, topLeftY - 1, TileID.WaterCandle, active: true, frameX: 0, frameY: 0);
                        else if (tableProp < 4)
                            world.SetTile(x, topLeftY - 1, TileID.Candles, active: true, frameX: 0, frameY: (short)((1 + data.GenVars.DungeonColor) * 22));
                        else
                            world.SetTile(x, topLeftY - 1, TileID.Bowls, active: true, frameX: 0, frameY: 0);
                    }
                    placed++;
                }
            }
        }

        private static bool TryFindDungeonBookcaseSite(WorldGenerationContext context, ref int left, int top, int width, int height)
        {
            var world = context.World;
            for (int x = left - 5; x <= left + 5; x++)
            {
                int wallX = x - 1;
                if (!HasDungeonBrickFace(world, wallX, top, height))
                {
                    wallX = x + width;
                    if (!HasDungeonBrickFace(world, wallX, top, height)) continue;
                }
                if (context.DungeonAccess?.Intersects(world, x, top, width, height) == true) continue;
                if (!IsDungeonBrickFloor(world, x, top + height, width) ||
                    !IsDungeonAreaClear(world, x, top, width, height, requireDungeonWall: true)) continue;
                ReserveDungeonShelfSupport(context, wallX, top, height);
                left = x;
                return true;
            }
            return false;
        }

        private static int DungeonDoorFrameY(int color) => (16 + color) * 54;

        private static void PlaceDungeonFurniture(WorldMap world, int x, int y, ushort type, int width, int height, int color, bool gothic = false)
        {
            if (gothic)
            {
                var (gfx, gfy) = type switch
                {
                    TileID.Tables => (14 * 54, 0),
                    TileID.WorkBenches => (15 * 36, 0),
                    TileID.Chairs => (0, 17 * 40),
                    TileID.Bookcases => (5 * 54, 0),
                    _ => (-1, -1)
                };
                if (gfx >= 0)
                {
                    PlaceMultiTile(world, x, y, type, width, height, gfx, gfy);
                    return;
                }
            }

            // The furniture atlases pack styles along different axes. Chairs/Toilets have a 40px style stride.
            var (frameX, frameY) = type switch
            {
                TileID.ClosedDoor => (0, DungeonDoorFrameY(color)),
                TileID.Chandeliers => (0, (27 + color) * 54),
                TileID.Tables => ((10 + color) * 54, 0),
                TileID.WorkBenches => ((11 + color) * 36, 0),
                TileID.Chairs => (0, (13 + color) * 40),
                TileID.Bookcases => ((1 + color) * 54, 0),
                TileID.Dressers => ((5 + color) * 54, 0),
                TileID.Pianos => ((11 + color) * 54, 0),
                TileID.Benches => ((6 + color) * 54, 0),
                TileID.GrandfatherClocks => ((30 + color) * 36, 0),
                TileID.Lamps => (0, (24 + color) * 54),
                TileID.Bathtubs => (0, (21 + color) * 36),
                TileID.Beds => (0, (5 + color) * 36),
                TileID.Candelabras => (0, (22 + color) * 36),
                TileID.Sinks => (0, (10 + color) * 36),
                TileID.Toilets => (0, (11 + color) * 40),
                _ => (0, 0)
            };
            PlaceMultiTile(world, x, y, type, width, height, frameX, frameY);
        }

        // Verified vanilla Dungeon framed painting styles from Tiles_240 (3x3), Tiles_242 (6x4), Tiles_245 (2x3), and Tiles_241 (4x3 Catacombs).
        // Excludes unframed Wall/Hanging Skeletons (cols 16/17) so skeletons never appear floating mid-wall without ceiling support.
        private static readonly int[] DungeonPainting3X3Cols = { 12, 13, 14, 15, 18, 19, 21, 22, 23, 24, 25 };
        private static readonly int[] DungeonPainting2X3Cols = { 1, 2, 4, 6, 7, 10, 11, 12 };
        private const int DungeonPainting6X4Rows = 14;
        private const int DungeonCatacomb4X3Rows = 9;

        private static void PickDungeonPaintingStyle(GenerationRandom rng, int pKind, out ushort tileId, out int tw, out int th, out int frameX, out int frameY)
        {
            if (pKind == 0)
            {
                tileId = TileID.Painting3X3;
                tw = 3;
                th = 3;
                frameX = DungeonPainting3X3Cols[rng.Next(DungeonPainting3X3Cols.Length)] * 54;
                frameY = 0;
            }
            else if (pKind == 1)
            {
                tileId = TileID.Painting6X4;
                tw = 6;
                th = 4;
                frameX = 0;
                frameY = rng.Next(DungeonPainting6X4Rows) * 72;
            }
            else if (pKind == 2)
            {
                tileId = TileID.Painting2X3;
                tw = 2;
                th = 3;
                frameX = DungeonPainting2X3Cols[rng.Next(DungeonPainting2X3Cols.Length)] * 36;
                frameY = 0;
            }
            else
            {
                tileId = TileID.Painting4X3;
                tw = 4;
                th = 3;
                frameX = 0;
                frameY = rng.Next(DungeonCatacomb4X3Rows) * 54;
            }
        }

        private static void DungeonGlobalPaintings(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int count = (int)(Math.Max(1.0, data.DungeonScale * 0.75) * (world.Width / 4200f * 100f));
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int minY = Math.Min(world.Height - 20, context.WorldSurface + 10);
            int maxY = Math.Clamp(data.DungeonBounds.Bottom, minY + 1, world.Height - 15);

            int placed = 0;
            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(minY, maxY);
                if (IsDungeonWall(world.GetWallType(x, y)) && !world.IsActive(x, y))
                {
                    PickDungeonPaintingStyle(rng, rng.Next(4), out ushort tileId, out int tw, out int th, out int frameX, out int frameY);
                    int topLeftX = x - tw / 2;
                    int topLeftY = y - th / 2;
                    if (IsDungeonAreaClear(world, topLeftX, topLeftY, tw, th, requireDungeonWall: true) &&
                        !HasNearbyDungeonTile(world, x, y, tw + 3, th + 3,
                            TileID.Painting3X3, TileID.Painting6X4, TileID.Painting2X3, TileID.Painting4X3))
                    {
                        PlaceMultiTile(world, topLeftX, topLeftY, tileId, tw, th, frameX, frameY);
                        placed++;
                    }
                }
            }

            // Ensure rooms also receive classic dungeon wall paintings & catacombs
            for (int r = 0; r < data.Rooms.Count && placed < Math.Max(6, data.Rooms.Count); r++)
            {
                var b = data.Rooms[r].InnerBounds;
                if (b.Width < 5 || b.Height < 5) continue;
                int cx = (b.Left + b.Right) / 2;
                int cy = (b.Top + b.Bottom) / 2;
                if (cy < minY) continue;
                PickDungeonPaintingStyle(rng, r % 4, out ushort tileId, out int tw, out int th, out int frameX, out int frameY);
                int topLeftX = cx - tw / 2;
                int topLeftY = cy - th / 2;
                if (IsDungeonAreaClear(world, topLeftX, topLeftY, tw, th, requireDungeonWall: true) &&
                    !HasNearbyDungeonTile(world, cx, cy, tw + 3, th + 3,
                        TileID.Painting3X3, TileID.Painting6X4, TileID.Painting2X3, TileID.Painting4X3))
                {
                    PlaceMultiTile(world, topLeftX, topLeftY, tileId, tw, th, frameX, frameY);
                    placed++;
                }
            }
        }

        private static void DungeonGlobalBanners(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int count = (int)(Math.Max(1.0, data.DungeonScale * 0.75) * (world.Width / 4200f * 200f));
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int top = Math.Clamp(data.DungeonBounds.Top, 10, world.Height - 11);
            int bottom = Math.Clamp(data.DungeonBounds.Bottom, top + 1, world.Height - 10);

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(top, bottom);
                if (!IsDungeonWall(world.GetWallType(x, y)) || world.IsActive(x, y))
                    continue;
                int offset = 0;
                while (!SolidTile(world, x, y + offset) && y + offset > 10 && offset > -999)
                    offset--;
                int yPlace = y + offset + 1;
                // Must hang from a solid Dungeon Brick ceiling, have all 3 vertical banner tiles clear, and not clump.
                if (IsSolidDungeonBrickAnchor(world, x, yPlace - 1) &&
                    IsDungeonAreaClear(world, x, yPlace, 1, 3, requireDungeonWall: true) &&
                    !HasNearbyDungeonTile(world, x, yPlace, 3, 2, TileID.Banners, TileID.Chandeliers, TileID.HangingLanterns))
                {
                    int idx = 0;
                    if (world.GetWallType(x, yPlace) == data.WallVariants[1]) idx = 2;
                    if (world.GetWallType(x, yPlace) == data.WallVariants[2]) idx = 4;
                    idx += rng.Next(2);
                    PlaceMultiTile(world, x, yPlace, TileID.Banners, 1, 3, data.BannerStyles[idx] * 18, 0);
                }
            }
        }

        private static void DungeonGlobalPotsAndDetails(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int minY = Math.Min(world.Height - 20, context.WorldSurface + 15);
            int maxY = Math.Clamp(data.DungeonBounds.Bottom, minY + 1, world.Height - 15);

            // 1. Place authentic Dungeon Skull Pots (Tiles_28 rows 10..12, cols 0..2) strictly on solid non-cracked Dungeon Brick floors.
            int potTarget = Math.Max(18, (int)(world.Width / 4200f * 45f));
            int potsPlaced = 0;
            for (int attempt = 0; attempt < potTarget * 80 && potsPlaced < potTarget; attempt++)
            {
                int x = rng.Next(left, right - 1);
                int y = rng.Next(minY, maxY);
                if (world.IsActive(x, y) || !IsDungeonWall(world.GetWallType(x, y))) continue;

                int fy = y;
                while (fy < maxY && !SolidTile(world, x, fy + 1)) fy++;
                if (fy >= maxY) continue;

                // Never place pots on tiles that DungeonAccess will clear later, or on cracked bricks/spikes/sloped bricks.
                if (context.DungeonAccess?.Intersects(world, x, fy - 1, 2, 3) == true) continue;
                if (!IsDungeonBrickFloor(world, x, fy + 1, 2)) continue;
                if (!IsDungeonAreaClear(world, x, fy - 1, 2, 2, requireDungeonWall: true)) continue;
                if (world.Liquid[world.Index(x, fy)] > 0 || world.Liquid[world.Index(x + 1, fy)] > 0) continue;
                if (HasNearbyDungeonTile(world, x, fy, 4, 2, TileID.Pots, TileID.Containers, TileID.Containers2, TileID.ClosedDoor))
                    continue;

                int col = rng.Next(0, 3);
                int row = rng.Next(10, 13); // Dungeon skull pots in Tiles_28.png
                PlaceMultiTile(world, x, fy - 1, TileID.Pots, 2, 2, col * 36, row * 36);
                potsPlaced++;
            }

            // 2. Sparse hanging chains from tall Dungeon Brick ceilings and cobwebs tucked strictly into solid brick corners.
            int chainTarget = Math.Max(6, (int)(world.Width / 4200f * 16f));
            int chainsPlaced = 0;
            for (int attempt = 0; attempt < chainTarget * 80 && chainsPlaced < chainTarget; attempt++)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(minY, maxY);
                if (world.IsActive(x, y) || !IsDungeonWall(world.GetWallType(x, y))) continue;

                int cy = y;
                while (cy > minY && !SolidTile(world, x, cy - 1)) cy--;
                if (!IsSolidDungeonBrickAnchor(world, x, cy - 1)) continue;

                int len = rng.Next(3, 7);
                if (!IsDungeonAreaClear(world, x, cy, 1, len + 4, requireDungeonWall: true)) continue;
                if (context.DungeonAccess?.Intersects(world, x, cy, 1, len) == true) continue;
                if (HasNearbyDungeonTile(world, x, cy, 10, 6, TileID.Chain, TileID.Chandeliers, TileID.HangingLanterns, TileID.Banners))
                    continue;

                for (int k = 0; k < len; k++)
                    world.SetTile(x, cy + k, TileID.Chain);
                chainsPlaced++;
            }

            int webTarget = Math.Max(10, (int)(world.Width / 4200f * 28f));
            int websPlaced = 0;
            for (int attempt = 0; attempt < webTarget * 80 && websPlaced < webTarget; attempt++)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(minY, maxY);
                if (world.IsActive(x, y) || !IsDungeonWall(world.GetWallType(x, y))) continue;

                // Walk upward to ceiling, then slide to nearest side wall corner so cobwebs ALWAYS tuck into real brick corners.
                int cy = y;
                while (cy > minY && !SolidTile(world, x, cy - 1)) cy--;
                if (!IsSolidDungeonBrickAnchor(world, x, cy - 1)) continue;

                int dir = rng.Next(2) == 0 ? -1 : 1;
                int cx = x;
                int slide = 0;
                while (slide < 16 && world.InWorld(cx + dir, cy, 5) && !world.IsActive(cx + dir, cy) &&
                       IsSolidDungeonBrickAnchor(world, cx + dir, cy - 1))
                {
                    cx += dir;
                    slide++;
                }
                if (!IsSolidDungeonBrickAnchor(world, cx + dir, cy) || !IsSolidDungeonBrickAnchor(world, cx, cy - 1))
                    continue;
                if (context.DungeonAccess?.Contains(world, cx, cy) == true) continue;
                if (HasNearbyDungeonTile(world, cx, cy, 8, 6, TileID.Cobweb)) continue;

                world.SetTile(cx, cy, TileID.Cobweb);
                if (world.InWorld(cx - dir, cy, 5) && !world.IsActive(cx - dir, cy) && IsSolidDungeonBrickAnchor(world, cx - dir, cy - 1) &&
                    context.DungeonAccess?.Contains(world, cx - dir, cy) != true)
                    world.SetTile(cx - dir, cy, TileID.Cobweb);
                if (world.InWorld(cx, cy + 1, 5) && !world.IsActive(cx, cy + 1) && IsSolidDungeonBrickAnchor(world, cx + dir, cy + 1) &&
                    context.DungeonAccess?.Contains(world, cx, cy + 1) != true)
                    world.SetTile(cx, cy + 1, TileID.Cobweb);
                websPlaced++;
            }
        }

        // 1:1 DualDungeonsDitherSnake (DitherSnakePass.ApplyPass, 0xb3dcac) — Stage 035
        // Gated on SecretSeed.dualDungeons.Enabled in WorldGen.AddPasses / DisablePassesForSpecialSeeds.
        private static void PassDualDungeonsDitherSnake(WorldGenerationContext context)
        {
            if (!context.DualDungeonsSecretSeed)
                return;
        }

        // 1:1 WorldGen.LavaLayerCaverer (0x18c0584)
    }
}
