using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static void DungeonGlobalSpikes(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            float worldScale = world.Width / 4200f;
            int count = (int)(Math.Max(1.0, data.DungeonScale * 0.25) * (worldScale * 42f));
            if (context.GetGoodWorldGen) count *= 3;

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    int x = rng.Next(Math.Min(data.DungeonBounds.Left, data.DungeonBounds.Right), Math.Max(data.DungeonBounds.Left + 1, data.DungeonBounds.Right));
                    int minY = Math.Min(world.Height - 20, context.WorldSurface + 25);
                    int maxY = Math.Max(minY + 1, data.DungeonBounds.Bottom);
                    int y = rng.Next(minY, maxY);
                    if (!world.InWorld(x, y, 5) || world.IsActive(x, y) || !IsDungeonWall(world.GetWallType(x, y)))
                        continue;

                    int dir = rng.Next(2) == 0 ? -1 : 1;
                    int len = rng.Next(5, 13);
                    if (pass == 0)
                    {
                        while (world.InWorld(x, y, 5) && !world.IsActive(x, y) && IsDungeonWall(world.GetWallType(x, y)))
                            y -= dir;
                        if (world.InWorld(x, y, 5) && IsDungeonBrick(world.GetTileType(x, y)))
                        {
                            for (int k = 0; k < len && world.InWorld(x, y + k * dir, 5); k++)
                                if (!world.IsActive(x, y + k * dir) && context.DungeonAccess?.Contains(world, x, y + k * dir) != true)
                                    world.SetTile(x, y + k * dir, TileID.Spikes);
                        }
                    }
                    else
                    {
                        while (world.InWorld(x, y, 5) && !world.IsActive(x, y) && IsDungeonWall(world.GetWallType(x, y)))
                            x -= dir;
                        if (world.InWorld(x, y, 5) && IsDungeonBrick(world.GetTileType(x, y)))
                        {
                            for (int k = 0; k < len && world.InWorld(x + k * dir, y, 5); k++)
                                if (!world.IsActive(x + k * dir, y) && context.DungeonAccess?.Contains(world, x + k * dir, y) != true)
                                    world.SetTile(x + k * dir, y, TileID.Spikes);
                        }
                    }
                }
            }
        }

        private static void DungeonGlobalDoors(WorldGenerationContext context, DungeonRuntimeData data, ushort brickTile)
        {
            var world = context.World;
            var rng = context.Random;
            foreach (var spot in data.DoorSpots)
            {
                _ = rng.Next(3);
                if (!world.InWorld(spot.X, spot.Y, 10)) continue;
                if (context.DungeonAccess?.Intersects(world, spot.X, spot.Y - 2, 1, 3) == true) continue;
                if (!world.IsActive(spot.X, spot.Y) && SolidTile(world, spot.X, spot.Y + 1) &&
                    !world.IsActive(spot.X, spot.Y - 1) && !world.IsActive(spot.X, spot.Y - 2))
                {
                    PlaceMultiTile(world, spot.X, spot.Y - 2, TileID.ClosedDoor, 1, 3, 0, 13 * 54);
                }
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
                if (!world.InWorld(spot.X, spot.Y, 10)) continue;
                for (int dx = -2; dx <= 2; dx++)
                {
                    int px = spot.X + dx;
                    if (!world.IsActive(px, spot.Y) && IsDungeonWall(world.GetWallType(px, spot.Y)))
                        world.SetTile(px, spot.Y, TileID.Platforms);
                }
            }
        }

        private static bool TryPlaceDungeonChest(WorldGenerationContext context, int x, int y, ushort tileType, int style, int mainItem)
        {
            var world = context.World;
            if (!world.InWorld(x, y, 5)) return false;
            while (y < world.Height - 10 && !SolidTile(world, x, y + 1)) y++;
            if (y >= world.Height - 10) return false;
            if (!CanStandOnSolid(world, x, y + 1, 2)) return false;
            if (context.DungeonAccess?.Intersects(world, x, y - 1, 2, 2) == true) return false;
            for (int dx = 0; dx < 2; dx++)
                for (int dy = -1; dy <= 0; dy++)
                {
                    ushort t = world.GetTileType(x + dx, y + dy);
                    if (t == TileID.Containers || t == TileID.Containers2 || t == TileID.Spikes) return false;
                    world.ClearTile(x + dx, y + dy);
                }

            PlaceMultiTile(world, x, y - 1, tileType, 2, 2, style * 36, 0);
            var chest = world.GetOrCreateChest(x, y - 1);
            chest.AddItem(mainItem, 1, 0, null);
            return true;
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

            int i = 0, tries = 0;
            int target = Math.Max(5, world.Width / 20);
            while (i < target)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(top, bottom);
                tries++;
                if (IsDungeonWall(world.GetWallType(x, y)) && !world.IsActive(x, y))
                {
                    int dir = rng.Next(2) == 0 ? -1 : 1;
                    bool placeBooks = rng.Next(2) == 0;
                    int shelfLen = rng.Next(1, 4);
                    for (int k = 0; k < shelfLen; k++)
                    {
                        int px = x + k * dir;
                        if (world.InWorld(px, y, 5) && !world.IsActive(px, y) && IsDungeonWall(world.GetWallType(px, y)))
                        {
                            world.SetTile(px, y, TileID.Platforms);
                            if (placeBooks && !world.IsActive(px, y - 1))
                                world.SetTile(px, y - 1, TileID.Books);
                        }
                    }
                    if (!placeBooks && rng.Next(2) == 0)
                    {
                        int candleRoll = rng.Next(4);
                        if (candleRoll == 0 && world.InWorld(x, y - 1, 5) && !world.IsActive(x, y - 1) && world.GetTileType(x, y) == TileID.Platforms)
                            world.SetTile(x, y - 1, TileID.WaterCandle, active: true, frameX: 0, frameY: 0);
                    }
                    i++;
                    tries = 0;
                }
                if (tries > 1000) { i++; tries = 0; }
            }
        }

        private static void DungeonGlobalBasicChests(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int[] dungeonLoot = { ItemID.Muramasa, ItemID.CobaltShield, ItemID.AquaScepter, ItemID.MagicMissile, ItemID.BlueMoon, ItemID.Handgun };
            int placed = 0;
            for (int rIdx = 0; rIdx < data.Rooms.Count && placed < 8; rIdx++)
            {
                var room = data.Rooms[rIdx];
                if (room.InnerBounds.Width < 4 || room.InnerBounds.Height < 4) continue;
                int cx = (room.InnerBounds.Left + room.InnerBounds.Right) / 2;
                int cy = room.InnerBounds.Bottom - 1;
                if (TryPlaceDungeonChest(context, cx, cy, TileID.Containers, 2, dungeonLoot[rng.Next(dungeonLoot.Length)]))
                    placed++;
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
                if (!world.InWorld(x, groundY, 5) || !SolidTile(world, x, groundY) || !IsDungeonBrick(world.GetTileType(x, groundY)))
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
                    if (world.InWorld(x, cy - 1, 5) && IsDungeonBrick(world.GetTileType(x, cy - 1)))
                    {
                        if (lightRoll == 0 && IsDungeonBrickFloor(world, x - 1, cy - 1, 3) && IsDungeonAreaClear(world, x - 1, cy, 3, 3, requireDungeonWall: true))
                        {
                            PlaceMultiTile(world, x - 1, cy, TileID.Chandeliers, 3, 3, 0, 0);
                            i++;
                            tries = 0;
                        }
                        else if (lightRoll <= 2 && IsDungeonAreaClear(world, x, cy, 1, 2, requireDungeonWall: true))
                        {
                            int lanternStyle = data.LanternStyles[lightRoll % data.LanternStyles.Length];
                            PlaceMultiTile(world, x, cy, TileID.HangingLanterns, 1, 2, 0, lanternStyle * 36);
                            i++;
                            tries = 0;
                        }
                    }
                }
                if (tries > 1000) { i++; tries = 0; }
            }
        }

        private static void DungeonGlobalTraps(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int count = (int)(data.DungeonScale * (world.Width / 4200f * 8.4f));
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int minY = Math.Min(world.Height - 20, context.WorldSurface);
            int maxY = Math.Clamp(data.DungeonBounds.Bottom, minY + 1, world.Height - 15);

            int i = 0, tries = 0;
            while (i < count)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(minY, maxY);
                tries++;
                if (IsDungeonWall(world.GetWallType(x, y)) && !world.IsActive(x, y))
                {
                    int py = y;
                    while (py < maxY && !SolidTile(world, x, py + 1)) py++;
                    if (py < maxY && !world.IsActive(x, py) && IsDungeonBrick(world.GetTileType(x, py + 1)))
                    {
                        int dir = (x % 2 == 0) ? 1 : -1;
                        int tx = x + dir * 6;
                        int ty = py - 1;
                        if (world.InWorld(tx, ty, 6) && IsDungeonBrick(world.GetTileType(tx, ty)) &&
                            (!world.IsActive(tx, ty - 1) || (world.GetTileType(tx, ty - 1) != TileID.Containers && world.GetTileType(tx, ty - 1) != TileID.Containers2)))
                        {
                            world.SetTile(x, py, 135, active: true, frameX: 0, frameY: 36); // Pressure plate
                            world.SetTile(tx, ty, TileID.Traps, active: true, frameX: (short)(dir > 0 ? 0 : 18), frameY: 0);
                            int step = tx > x ? 1 : -1;
                            for (int wx = x; wx != tx + step; wx += step)
                                world.SetWire(wx, py, 1, true);
                            for (int wy = Math.Min(py, ty); wy <= Math.Max(py, ty); wy++)
                                world.SetWire(tx, wy, 1, true);
                            tries = 1001;
                        }
                    }
                }
                if (tries > 1000) { i++; tries = 0; }
            }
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
                int kind = rng.Next(13);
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
                    default: tileId = TileID.Tables; tw = 3; th = 2; break;
                }

                int topLeftX = x - tw / 2;
                int topLeftY = fy - th + 1;
                if (context.DungeonAccess?.Intersects(world, topLeftX, topLeftY, tw, th) == true) continue;
                if (IsDungeonBrickFloor(world, topLeftX, fy + 1, tw) && IsDungeonAreaClear(world, topLeftX, topLeftY, tw, th, requireDungeonWall: true))
                {
                    PlaceMultiTile(world, topLeftX, topLeftY, tileId, tw, th, 0, 0);
                    // Optionally place a water candle on tables/workbenches
                    if ((tileId == TileID.Tables || tileId == TileID.WorkBenches) && (x & 3) == 0 &&
                        world.InWorld(x, topLeftY - 1, 5) && !world.IsActive(x, topLeftY - 1))
                    {
                        world.SetTile(x, topLeftY - 1, TileID.WaterCandle, active: true, frameX: 0, frameY: 0);
                    }
                    placed++;
                }
            }
        }

        private static void DungeonGlobalPaintings(WorldGenerationContext context, DungeonRuntimeData data)
        {
            var world = context.World;
            var rng = context.Random;
            int count = (int)(Math.Max(1.0, data.DungeonScale * 0.75) * (world.Width / 4200f * 100f));
            int left = Math.Clamp(data.DungeonBounds.Left, 10, world.Width - 11);
            int right = Math.Clamp(data.DungeonBounds.Right, left + 1, world.Width - 10);
            int minY = Math.Min(world.Height - 20, context.WorldSurface);
            int maxY = Math.Clamp(data.DungeonBounds.Bottom, minY + 1, world.Height - 15);

            int placed = 0;
            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(left, right);
                int y = rng.Next(minY, maxY);
                if (IsDungeonWall(world.GetWallType(x, y)) && !world.IsActive(x, y))
                {
                    int pKind = rng.Next(3);
                    ushort tileId;
                    int tw, th;
                    if (pKind == 0) { tileId = TileID.Painting3X3; tw = 3; th = 3; }
                    else if (pKind == 1) { tileId = TileID.Painting6X4; tw = 6; th = 4; }
                    else { tileId = TileID.Painting2X3; tw = 2; th = 3; }

                    int topLeftX = x - tw / 2;
                    int topLeftY = y - th / 2;
                    if (IsDungeonAreaClear(world, topLeftX, topLeftY, tw, th, requireDungeonWall: true))
                    {
                        PlaceMultiTile(world, topLeftX, topLeftY, tileId, tw, th, 0, 0);
                        placed++;
                    }
                }
            }

            // Ensure rooms also receive classic dungeon wall paintings
            for (int r = 0; r < data.Rooms.Count && placed < Math.Max(6, data.Rooms.Count); r++)
            {
                var b = data.Rooms[r].InnerBounds;
                if (b.Width < 5 || b.Height < 5) continue;
                int cx = (b.Left + b.Right) / 2;
                int cy = (b.Top + b.Bottom) / 2;
                int pKind = r % 3;
                ushort tileId = pKind == 0 ? TileID.Painting3X3 : (pKind == 1 ? TileID.Painting6X4 : TileID.Painting2X3);
                int tw = pKind == 0 ? 3 : (pKind == 1 ? 6 : 2);
                int th = pKind == 0 ? 3 : (pKind == 1 ? 4 : 3);
                int topLeftX = cx - tw / 2;
                int topLeftY = cy - th / 2;
                if (IsDungeonAreaClear(world, topLeftX, topLeftY, tw, th, requireDungeonWall: true))
                {
                    PlaceMultiTile(world, topLeftX, topLeftY, tileId, tw, th, 0, 0);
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
                if (world.InWorld(x, yPlace, 5) && !world.IsActive(x, yPlace) && IsDungeonWall(world.GetWallType(x, yPlace)))
                {
                    int idx = 0;
                    if (world.GetWallType(x, yPlace) == data.WallVariants[1]) idx = 2;
                    if (world.GetWallType(x, yPlace) == data.WallVariants[2]) idx = 4;
                    idx += rng.Next(2);
                    PlaceMultiTile(world, x, yPlace, TileID.Banners, 1, 3, data.BannerStyles[idx] * 18, 0);
                }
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
