using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static bool AddBuriedChest(WorldGenerationContext context, int x, int y, int contain = 0,
            bool notBeforeMountainChests = false, int style = -1, bool trySlope = false, ushort chestTileType = 0)
        {
            var world = context.World;
            var rng = context.Random;
            if (!world.InWorld(x, y, 5)) return false;

            while (y < world.Height - 15 && !SolidTile(world, x, y + 1)) y++;
            if (y >= world.Height - 15 || y <= 5) return false;
            if (!CanStandOnSolid(world, x, y + 1, 2)) return false;
            if (world.GetTileType(x, y + 1) == 162 || world.GetTileType(x + 1, y + 1) == 162) return false;

            for (int dx = 0; dx < 2; dx++)
            {
                for (int dy = -2; dy <= 0; dy++)
                {
                    if (!world.InBounds(x + dx, y + dy)) return false;
                    ushort t = world.GetTileType(x + dx, y + dy);
                    if (world.IsActive(x + dx, y + dy) &&
                        (t == TileID.Containers || t == TileID.Containers2 || t == TileID.DemonAltar || t == TileID.LihzahrdAltar || t == TileID.Heart))
                        return false;
                }
            }

            for (int dx = 0; dx < 2; dx++)
                for (int dy = -1; dy <= 0; dy++)
                    world.ClearTile(x + dx, y + dy);

            ushort tileType = chestTileType == 0 ? TileID.Containers : chestTileType;
            int resolvedStyle = style >= 0 ? style : 1;
            PlaceMultiTile(world, x, y - 1, tileType, 2, 2, resolvedStyle * 36, 0);
            var chest = world.GetOrCreateChest(x, y - 1);

            if (contain > 0)
            {
                chest.AddItem(contain, 1, 0, null);
            }
            else
            {
                int[] caveLoot = { 49, ItemID.MagicMirror, 53, ItemID.HermesBoots, ItemID.SuspiciousLookingEye };
                chest.AddItem(caveLoot[rng.Next(caveLoot.Length)], 1, 0, null);
            }
            return true;
        }

        // 1:1 Pass 061: LifeCrystals (0x1951e04)
        private static void PassLifeCrystals(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            float scale = world.Width / 4200f;
            double baseCount = 20.0;
            if (context.TenthAnniversaryWorldGen && !context.RemixWorldGen) baseCount *= 1.5;
            if (context.RemixWorldGen) baseCount *= 2.0;
            int count = (int)(baseCount * scale);

            int minY = (int)(context.WorldSurface * 0.75 + context.RockLayer * 0.25);
            int maxY = Math.Max(minY + 20, context.UnderworldY);

            for (int i = 0; i < count; i++)
            {
                int tries = 0;
                while (tries <= 50000)
                {
                    int x = rng.Next(40, Math.Max(41, world.Width - 40));
                    int y = context.RemixWorldGen
                        ? rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 20, context.UnderworldY - 150))
                        : rng.Next(minY, maxY);

                    if (context.GetGoodWorldGen && world.GetWallType(x, y) == 0 && rng.Next(3) != 0)
                    {
                        tries++;
                        continue;
                    }

                    if (world.InWorld(x, y, 5) && !IsDungeonWall(world.GetWallType(x, y)) &&
                        !IsDungeonWall(world.GetWallType(x + 1, y)) && !IsDungeonWall(world.GetWallType(x, y - 1)) &&
                        !IsDungeonWall(world.GetWallType(x + 1, y - 1)) && !world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                        !world.IsActive(x, y - 1) && !world.IsActive(x + 1, y - 1) &&
                        CanStandOnSolid(world, x, y + 1, 2))
                    {
                        PlaceMultiTile(world, x, y - 1, TileID.Heart, 2, 2, 0, 0);
                        break;
                    }
                    tries++;
                }
            }
        }

        // 1:1 Pass 062: Statues (0x19526c0)
        private static void PassStatues(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int count = (int)(100.0 * (world.Width / 4200.0));
            int minY = (int)(context.WorldSurface * 0.65 + context.RockLayer * 0.35);
            int maxY = Math.Max(minY + 20, context.UnderworldY);
            int placed = 0, tries = 0;

            for (int i = 0; i < count; i++)
            {
                if (i == count - 1 && placed < 20) i--;
                if (++tries > 10000) break;

                int x = rng.Next(20, Math.Max(21, world.Width - 20));
                int y = rng.Next(minY, maxY);
                while (world.IsActive(x, y) && y < context.UnderworldY) y++;
                while (!world.IsActive(x, y) && y < context.UnderworldY) y++;
                y--;
                if (y >= context.UnderworldY - 10 || !world.InWorld(x, y, 5)) continue;

                int style = rng.Next(2, 50);
                if (!world.IsActive(x, y) && !world.IsActive(x + 1, y) && !world.IsActive(x, y - 1) &&
                    !world.IsActive(x + 1, y - 1) && !world.IsActive(x, y - 2) && !world.IsActive(x + 1, y - 2) &&
                    CanStandOnSolid(world, x, y + 1, 2))
                {
                    PlaceMultiTile(world, x, y - 2, TileID.Statues, 2, 3, style * 36, 0);
                    placed++;
                }
            }
        }

        // 1:1 Pass 063: UndergroundHousesAndBuriedChests (0x19532f4)
        private static void PassUndergroundHousesAndBuriedChests(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            int houseCount = Math.Max(2, (int)(15.0 * (world.Width / 4200.0)));
            if (context.GetGoodWorldGen) houseCount *= 2;

            int minY = (int)(context.WorldSurface + context.RockLayer) / 2;
            int maxY = Math.Max(minY + 30, context.UnderworldY - 100);

            for (int i = 0; i < houseCount; i++)
            {
                for (int tries = 0; tries < 10000; tries++)
                {
                    int x = rng.Next(40, Math.Max(41, world.Width - 40));
                    int y = context.RemixWorldGen
                        ? rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 20, context.UnderworldY - 100))
                        : rng.Next(minY, maxY);

                    if (!world.InWorld(x, y, 28) || world.IsActive(x, y) || y <= context.WorldSurface)
                        continue;
                    if (context.Structures.IntersectsAnyPotentialDungeonBounds(x, y))
                        continue;

                    // Drop to solid cave floor so houses rest naturally in caverns like vanilla HouseUtils.CreateBuilder
                    int floorY = y;
                    int drop = 0;
                    while (drop < 24 && floorY < maxY && !SolidTile(world, x, floorY + 1))
                    {
                        floorY++;
                        drop++;
                    }
                    if (!SolidTile(world, x, floorY + 1)) continue;

                    ushort w = world.GetWallType(x, floorY);
                    if (IsDungeonWall(w) || w == WallID.LihzahrdBrickUnsafe || w == WallID.HiveUnsafe)
                        continue;

                    HouseTheme theme = ResolveUndergroundHouseTheme(context, x, floorY);
                    if (TryBuildBiomeAbandonedHouse(context, x, floorY, theme, maxRooms: context.GetGoodWorldGen ? 3 : 3))
                        break;
                }
            }

            GenerateGlowingMushroomCabins(context);

            int underworldChests = Math.Max(2, (int)(5.0 * (world.Width / 4200.0)));
            int caveChests = Math.Max(4, (int)(40.0 * (world.Width / 4200.0)));
            if (context.GetGoodWorldGen) { underworldChests *= 2; caveChests *= 2; }
            int totalChests = underworldChests + caveChests;

            for (int j = 0; j < totalChests; j++)
            {
                for (int tries = 0; tries < 10000; tries++)
                {
                    int x = rng.Next(40, Math.Max(41, world.Width - 40));
                    int y = j < underworldChests
                        ? rng.Next(Math.Max(10, world.Height - 200), Math.Max(20, world.Height - 50))
                        : rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 20, context.UnderworldY - 25));

                    if (world.GetWallType(x, y) == 0 && AddBuriedChest(context, x, y, 0, false, j < underworldChests ? 4 : -1))
                        break;
                }
            }
        }

        private enum HouseBiomeKind { Wood, Ice, Jungle, Desert, Mushroom, Granite, Marble }

        private readonly struct HouseTheme
        {
            public readonly HouseBiomeKind Kind;
            public readonly ushort BlockTile;
            public readonly ushort Wall;
            public readonly ushort AltWall;
            public readonly ushort BeamTile;
            public readonly ushort ChestTile;
            public readonly int ChestStyle;
            public readonly int PlatformStyle;
            public readonly int DoorStyle;
            public readonly ushort TableTile;
            public readonly int TableStyle;
            public readonly int ChairStyle;
            public readonly int WorkBenchStyle;
            public readonly int BookcaseStyle;
            public readonly int ChandelierStyle;
            public readonly int LanternStyle;

            public HouseTheme(
                HouseBiomeKind kind, ushort blockTile, ushort wall, ushort altWall, ushort beamTile,
                ushort chestTile, int chestStyle, int platformStyle, int doorStyle,
                ushort tableTile, int tableStyle, int chairStyle, int workBenchStyle,
                int bookcaseStyle, int chandelierStyle, int lanternStyle)
            {
                Kind = kind;
                BlockTile = blockTile;
                Wall = wall;
                AltWall = altWall;
                BeamTile = beamTile;
                ChestTile = chestTile;
                ChestStyle = chestStyle;
                PlatformStyle = platformStyle;
                DoorStyle = doorStyle;
                TableTile = tableTile;
                TableStyle = tableStyle;
                ChairStyle = chairStyle;
                WorkBenchStyle = workBenchStyle;
                BookcaseStyle = bookcaseStyle;
                ChandelierStyle = chandelierStyle;
                LanternStyle = lanternStyle;
            }
        }

        private static HouseTheme GetHouseTheme(HouseBiomeKind kind)
        {
            // All tile/wall/placeStyle IDs verified against Assets/Data/Items.json and GeneratedIDs
            return kind switch
            {
                HouseBiomeKind.Ice => new HouseTheme(
                    HouseBiomeKind.Ice, TileID.BorealWood, WallID.BorealWood, WallID.BorealWood, TileID.BorealBeam,
                    TileID.Containers, 11, 19, 30, TileID.Tables, 28, 30, 23, 25, 25, 29),
                HouseBiomeKind.Jungle => new HouseTheme(
                    HouseBiomeKind.Jungle, TileID.RichMahogany, WallID.RichMaogany, WallID.RichMaogany, TileID.RichMahoganyBeam,
                    TileID.Containers, 10, 2, 2, TileID.Tables, 2, 3, 2, 12, 12, 16),
                HouseBiomeKind.Desert => new HouseTheme(
                    HouseBiomeKind.Desert, TileID.SandstoneBrick, WallID.SandstoneBrick, WallID.SandstoneBrick, TileID.SandstoneColumn,
                    TileID.Containers2, 10, 42, 43, TileID.Tables2, 7, 43, 39, 39, 44, 44),
                HouseBiomeKind.Mushroom => new HouseTheme(
                    HouseBiomeKind.Mushroom, TileID.MushroomBlock, WallID.Mushroom, WallID.Mushroom, TileID.MushroomBeam,
                    TileID.Containers, 32, 18, 6, TileID.Tables, 27, 9, 7, 24, 24, 28),
                HouseBiomeKind.Granite => new HouseTheme(
                    HouseBiomeKind.Granite, TileID.GraniteBlock, WallID.GraniteBlock, WallID.GraniteBlock, TileID.GraniteColumn,
                    TileID.Containers, 1, 28, 34, TileID.Tables, 33, 34, 29, 30, 35, 35),
                HouseBiomeKind.Marble => new HouseTheme(
                    HouseBiomeKind.Marble, TileID.MarbleBlock, WallID.MarbleBlock, WallID.MarbleBlock, TileID.MarbleColumn,
                    TileID.Containers, 1, 29, 35, TileID.Tables, 34, 35, 30, 31, 36, 36),
                _ => new HouseTheme(
                    HouseBiomeKind.Wood, TileID.WoodBlock, WallID.Wood, WallID.Planked, TileID.WoodenBeam,
                    TileID.Containers, 1, 0, 0, TileID.Tables, 0, 0, 0, 0, 2, 0),
            };
        }

        private static HouseTheme ResolveUndergroundHouseTheme(WorldGenerationContext context, int cx, int cy)
        {
            var world = context.World;

            // Check Glowing Mushroom biome centers first
            for (int m = 0; m < context.NumMushroomBiomes; m++)
            {
                var mp = context.MushroomBiomesPosition[m];
                int dx = cx - mp.X;
                int dy = cy - mp.Y;
                if (dx * dx + dy * dy * 4 < 70 * 70)
                    return GetHouseTheme(HouseBiomeKind.Mushroom);
            }

            int ice = 0, jungle = 0, desert = 0, mushroom = 0, granite = 0, marble = 0;
            for (int x = cx - 8; x <= cx + 8; x += 2)
            {
                for (int y = cy - 6; y <= cy + 6; y += 2)
                {
                    if (!world.InBounds(x, y)) continue;
                    ushort w = world.GetWallType(x, y);
                    if (w == WallID.SnowWallUnsafe || w == WallID.IceUnsafe) ice += 2;
                    else if (w == WallID.JungleUnsafe || (w >= WallID.JungleUnsafe1 && w <= WallID.JungleUnsafe4)) jungle += 2;
                    else if (w == WallID.Sandstone || w == WallID.HardenedSand) desert += 2;
                    else if (w == WallID.MushroomUnsafe) mushroom += 3;
                    else if (w == WallID.GraniteUnsafe) granite += 3;
                    else if (w == WallID.MarbleUnsafe) marble += 3;

                    if (world.IsActive(x, y))
                    {
                        ushort t = world.GetTileType(x, y);
                        if (t == TileID.SnowBlock || t == TileID.IceBlock || t == TileID.Slush) ice += 2;
                        else if (t == TileID.JungleGrass || t == TileID.Mud) jungle++;
                        else if (t == TileID.Sandstone || t == TileID.HardenedSand || t == TileID.DesertFossil) desert += 2;
                        else if (t == TileID.MushroomGrass) mushroom += 4;
                        else if (t == TileID.Granite) granite += 3;
                        else if (t == TileID.Marble) marble += 3;
                    }
                }
            }

            if (mushroom >= 6) return GetHouseTheme(HouseBiomeKind.Mushroom);
            if (granite >= 8) return GetHouseTheme(HouseBiomeKind.Granite);
            if (marble >= 8) return GetHouseTheme(HouseBiomeKind.Marble);
            if (desert >= 8) return GetHouseTheme(HouseBiomeKind.Desert);
            if (ice >= 8) return GetHouseTheme(HouseBiomeKind.Ice);
            if (jungle >= 10) return GetHouseTheme(HouseBiomeKind.Jungle);
            return GetHouseTheme(HouseBiomeKind.Wood);
        }

        private readonly struct HouseRoomRect
        {
            public readonly int X;
            public readonly int Y;
            public readonly int Width;
            public readonly int Height;
            public HouseRoomRect(int x, int y, int w, int h) { X = x; Y = y; Width = w; Height = h; }
        }

        private static bool TryBuildBiomeAbandonedHouse(WorldGenerationContext context, int cx, int floorY, HouseTheme theme, int maxRooms)
        {
            var world = context.World;
            var rng = context.Random;

            // Vanilla HouseUtils.CreateRooms: 1..3 stacked/offset rooms sharing overlapping floors
            int roll = rng.Next(100);
            int targetRooms = maxRooms <= 1 ? 1 : (roll < 25 ? 1 : (roll < 80 || maxRooms < 3 ? 2 : 3));
            const int rh = 7; // 5 interior height + floor + ceiling

            var rooms = new HouseRoomRect[targetRooms];
            int rw0 = rng.Next(13, 19);
            int x0 = cx - rw0 / 2;
            int y0 = floorY + 1 - (rh - 1);
            rooms[0] = new HouseRoomRect(x0, y0, rw0, rh);

            int minX = x0, maxX = x0 + rw0;
            int minY = y0, maxY = y0 + rh;

            for (int r = 1; r < targetRooms; r++)
            {
                var prev = rooms[r - 1];
                int rw = rng.Next(12, 18);
                int maxOffset = Math.Max(1, Math.Min(prev.Width, rw) - 7);
                int offset = rng.Next(-Math.Min(4, maxOffset), Math.Min(4, maxOffset) + 1);
                int rx = prev.X + (prev.Width - rw) / 2 + offset;
                // Share the ceiling/floor row cleanly with the room below
                int ry = prev.Y - (rh - 1);
                rooms[r] = new HouseRoomRect(rx, ry, rw, rh);
                if (rx < minX) minX = rx;
                if (rx + rw > maxX) maxX = rx + rw;
                if (ry < minY) minY = ry;
                if (ry + rh > maxY) maxY = ry + rh;
            }

            int padW = (maxX - minX) + 4;
            int padH = (maxY - minY) + 4;
            var totalArea = new GenerationArea(minX - 2, minY - 2, padW, padH);
            if (!context.Structures.CanPlace(totalArea, 2)) return false;
            if (context.Structures.IntersectsAnyProtected(minX - 2, minY - 2, padW, padH)) return false;

            // Validate bounds, dungeon/temple/hive/lava safety across entire multi-room footprint
            for (int sx = minX - 1; sx <= maxX; sx++)
            {
                for (int sy = minY - 1; sy <= maxY; sy++)
                {
                    if (!world.InWorld(sx, sy, 14)) return false;
                    if (sy <= context.WorldSurface + 4) return false;
                    ushort w = world.GetWallType(sx, sy);
                    if (IsDungeonWall(w) || w == WallID.LihzahrdBrickUnsafe || w == WallID.HiveUnsafe)
                        return false;
                    if (world.IsActive(sx, sy))
                    {
                        ushort t = world.GetTileType(sx, sy);
                        if (IsDungeonBrick(t) || t == TileID.LihzahrdBrick || t == TileID.Hive ||
                            t == TileID.Containers || t == TileID.Containers2 || t == TileID.DemonAltar ||
                            t == TileID.LihzahrdAltar || t == TileID.Heart)
                            return false;
                    }
                    int idx = world.Index(sx, sy);
                    if (world.Liquid[idx] > 0 && world.LiquidType[idx] == 1)
                        return false;
                }
            }

            // 1. Build each room shell, weathered interior walls, and support beams
            for (int r = 0; r < rooms.Length; r++)
                BuildHouseRoomShell(world, rng, rooms[r], theme);

            // 2. Connect stacked rooms via a 3-tile biome platform stairwell in the shared floor/ceiling
            TileRules.GetPlacementBaseFrame(TileID.Platforms, theme.PlatformStyle, 1, out int platFx, out int platFy);
            for (int r = 1; r < rooms.Length; r++)
            {
                var lower = rooms[r - 1];
                var upper = rooms[r];
                int overlapMin = Math.Max(lower.X + 2, upper.X + 2);
                int overlapMax = Math.Min(lower.X + lower.Width - 3, upper.X + upper.Width - 3);
                if (overlapMax - overlapMin >= 2)
                {
                    int stairX = rng.Next(overlapMin, overlapMax - 1);
                    int sharedRow = lower.Y; // same as upper.Y + upper.Height - 1
                    for (int dx = 0; dx < 3; dx++)
                    {
                        world.SetTile(stairX + dx, sharedRow, TileID.Platforms, active: true, frameX: (short)platFx, frameY: (short)platFy);
                        world.SetTileShape(stairX + dx, sharedRow, false, 0);
                        world.SetWall(stairX + dx, sharedRow, theme.Wall);
                    }
                }
            }

            // 3. Place biome doors, chest (in primary room), furniture, lighting, and cobwebs
            int chestRoomIdx = rng.Next(rooms.Length);
            for (int r = 0; r < rooms.Length; r++)
                FurnishHouseRoom(world, rng, rooms[r], theme, placeChest: r == chestRoomIdx);

            context.Structures.AddStructure(totalArea);
            context.Structures.AddProtectedStructure(minX - 2, minY - 2, padW, padH);
            return true;
        }

        private static void BuildHouseRoomShell(WorldMap world, GenerationRandom rng, HouseRoomRect room, HouseTheme theme)
        {
            int x0 = room.X;
            int y0 = room.Y;
            int rw = room.Width;
            int floorRow = y0 + room.Height - 1;

            for (int x = x0; x < x0 + rw; x++)
            {
                for (int y = y0; y <= floorRow; y++)
                {
                    int idx = world.Index(x, y);
                    world.Liquid[idx] = 0;
                    world.LiquidType[idx] = 0;

                    bool border = x == x0 || x == x0 + rw - 1 || y == y0 || y == floorRow;
                    if (border)
                    {
                        world.SetTile(x, y, theme.BlockTile, active: true);
                        world.SetTileShape(x, y, false, 0);
                    }
                    else
                    {
                        world.ClearTile(x, y);
                        bool nearEdge = x == x0 + 1 || x == x0 + rw - 2 || y == y0 + 1;
                        if (!nearEdge || rng.Next(5) != 0)
                        {
                            // Vanilla WoodHouseBuilder uses a Planked Wall dado band along the lower interior row
                            ushort wallToUse = (theme.AltWall != theme.Wall && y == floorRow - 1) ? theme.AltWall : theme.Wall;
                            world.SetWall(x, y, wallToUse);
                        }
                    }
                }

                // Vanilla HouseBuilder.PlaceSupportBeams: extend biome beams/columns below overhanging room ends
                if (x == x0 + 1 || x == x0 + rw - 2)
                {
                    for (int py = floorRow + 1; py < Math.Min(world.Height - 20, floorRow + 14); py++)
                    {
                        if (SolidTile(world, x, py)) break;
                        world.SetTile(x, py, theme.BeamTile, active: true);
                        world.SetTileShape(x, py, false, 0);
                    }
                }
            }
        }

        private static void FurnishHouseRoom(WorldMap world, GenerationRandom rng, HouseRoomRect room, HouseTheme theme, bool placeChest)
        {
            int x0 = room.X;
            int y0 = room.Y;
            int rw = room.Width;
            int floorRow = y0 + room.Height - 1;

            // 1. Biome Doors on left & right walls + 2-tile exterior clearance
            PlaceBiomeDoor(world, x0, floorRow - 3, theme.DoorStyle, outwardDir: -1);
            PlaceBiomeDoor(world, x0 + rw - 1, floorRow - 3, theme.DoorStyle, outwardDir: +1);

            int cursorX = x0 + 2;

            // 2. Biome Chest (guaranteed in the selected primary room)
            if (placeChest)
            {
                int chestX = FindFlatSolidRun(world, x0 + 2, x0 + rw - 3, floorRow, 2);
                if (chestX >= 0)
                {
                    int chestY = floorRow - 2;
                    TileRules.GetPlacementBaseFrame(theme.ChestTile, theme.ChestStyle, 2, out int chestFx, out int chestFy);
                    PlaceMultiTile(world, chestX, chestY, theme.ChestTile, 2, 2, chestFx, chestFy);
                    var chest = world.GetOrCreateChest(chestX, chestY);
                    PopulateBiomeHouseChest(chest, rng, theme.Kind);
                    cursorX = chestX + 3;
                }
            }

            // 3. Biome Furniture (Table + Chair + Bookcase/Piano/WorkBench)
            if (cursorX + 4 <= x0 + rw - 2 && CanStandOnSolidNoPlatform(world, cursorX, floorRow, 4))
            {
                TileRules.GetPlacementBaseFrame(theme.TableTile, theme.TableStyle, 3, out int tfx, out int tfy);
                PlaceMultiTile(world, cursorX, floorRow - 2, theme.TableTile, 3, 2, tfx, tfy);
                TileRules.GetPlacementBaseFrame(TileID.Chairs, theme.ChairStyle, 1, out int cfx, out int cfy);
                PlaceMultiTile(world, cursorX + 3, floorRow - 2, TileID.Chairs, 1, 2, cfx, cfy);
                cursorX += 5;
            }
            if (cursorX + 3 <= x0 + rw - 2 && CanStandOnSolidNoPlatform(world, cursorX, floorRow, 3))
            {
                int accent = rng.Next(theme.Kind == HouseBiomeKind.Mushroom ? 3 : 2);
                if (accent == 0)
                {
                    TileRules.GetPlacementBaseFrame(TileID.Bookcases, theme.BookcaseStyle, 3, out int bfx, out int bfy);
                    PlaceMultiTile(world, cursorX, floorRow - 4, TileID.Bookcases, 3, 4, bfx, bfy);
                }
                else if (accent == 1)
                {
                    TileRules.GetPlacementBaseFrame(TileID.WorkBenches, theme.WorkBenchStyle, 2, out int wfx, out int wfy);
                    PlaceMultiTile(world, cursorX, floorRow - 1, TileID.WorkBenches, 2, 1, wfx, wfy);
                }
                else
                {
                    TileRules.GetPlacementBaseFrame(TileID.Pianos, 22, 3, out int pfx, out int pfy);
                    PlaceMultiTile(world, cursorX, floorRow - 2, TileID.Pianos, 3, 2, pfx, pfy);
                }
            }
            else if (theme.Kind == HouseBiomeKind.Mushroom && cursorX + 1 <= x0 + rw - 2 && CanStandOnSolidNoPlatform(world, cursorX, floorRow, 1))
            {
                TileRules.GetPlacementBaseFrame(TileID.Lamps, 19, 1, out int lfx, out int lfy);
                PlaceMultiTile(world, cursorX, floorRow - 3, TileID.Lamps, 1, 3, lfx, lfy);
            }
            else if (theme.Kind == HouseBiomeKind.Desert && rng.Next(5) < 3 &&
                     cursorX + 2 <= x0 + rw - 2 && CanStandOnSolidNoPlatform(world, cursorX, floorRow, 2) &&
                     !world.IsActive(cursorX, floorRow - 3) && !world.IsActive(cursorX + 1, floorRow - 3))
            {
                // Vanilla Underground Desert houses frequently feature a Bast Statue (TileID.CatBast = 506, 2x3)
                PlaceMultiTile(world, cursorX, floorRow - 3, TileID.CatBast, 2, 3, 0, 0);
            }

            // 4. Ceiling Chandelier or Hanging Lantern (skip if ceiling has platform stairwell directly above)
            int midX = x0 + rw / 2;
            bool solidCeiling3 = SolidTile(world, midX - 1, y0) && SolidTile(world, midX, y0) && SolidTile(world, midX + 1, y0);
            if (solidCeiling3 && rng.Next(2) == 0 &&
                !world.IsActive(midX - 1, y0 + 1) && !world.IsActive(midX, y0 + 1) && !world.IsActive(midX + 1, y0 + 1) &&
                !world.IsActive(midX - 1, y0 + 2) && !world.IsActive(midX, y0 + 2) && !world.IsActive(midX + 1, y0 + 2))
            {
                TileRules.GetPlacementBaseFrame(TileID.Chandeliers, theme.ChandelierStyle, 3, out int chFx, out int chFy);
                PlaceMultiTile(world, midX - 1, y0 + 1, TileID.Chandeliers, 3, 3, chFx, chFy);
            }
            else if (SolidTile(world, midX, y0) && !world.IsActive(midX, y0 + 1) && !world.IsActive(midX, y0 + 2))
            {
                TileRules.GetPlacementBaseFrame(TileID.HangingLanterns, theme.LanternStyle, 1, out int laFx, out int laFy);
                PlaceMultiTile(world, midX, y0 + 1, TileID.HangingLanterns, 1, 2, laFx, laFy);
            }

            // 5. Cobwebs in upper corners
            if (!world.IsActive(x0 + 1, y0 + 1) && rng.Next(4) != 0)
                world.SetTile(x0 + 1, y0 + 1, TileID.Cobweb, active: true);
            if (!world.IsActive(x0 + rw - 2, y0 + 1) && rng.Next(4) != 0)
                world.SetTile(x0 + rw - 2, y0 + 1, TileID.Cobweb, active: true);
        }

        private static bool CanStandOnSolidNoPlatform(WorldMap world, int startX, int floorRow, int width)
        {
            for (int dx = 0; dx < width; dx++)
            {
                int x = startX + dx;
                if (!SolidTile(world, x, floorRow) || world.GetTileType(x, floorRow) == TileID.Platforms)
                    return false;
                if (world.IsActive(x, floorRow - 1) || world.IsActive(x, floorRow - 2))
                    return false;
            }
            return true;
        }

        private static int FindFlatSolidRun(WorldMap world, int minX, int maxX, int floorRow, int width)
        {
            for (int x = minX; x <= maxX - width + 1; x++)
            {
                if (CanStandOnSolidNoPlatform(world, x, floorRow, width))
                    return x;
            }
            return -1;
        }

        private static void PopulateBiomeHouseChest(WorldChest chest, GenerationRandom rng, HouseBiomeKind kind)
        {
            switch (kind)
            {
                case HouseBiomeKind.Mushroom:
                {
                    int mainRoll = rng.Next(4);
                    if (mainRoll == 0)
                        chest.AddItem(ItemID.ShroomMinecart, 1, 0, null);
                    else if (mainRoll == 1)
                    {
                        chest.AddItem(ItemID.MushroomHat, 1, 0, null);
                        chest.AddItem(ItemID.MushroomVest, 1, 0, null);
                        chest.AddItem(ItemID.MushroomPants, 1, 0, null);
                    }
                    else if (mainRoll == 2)
                        chest.AddItem(ItemID.MushroomCap, 1, 0, null);
                    else
                        chest.AddItem(ItemID.MushroomStatue, 1, 0, null);
                    chest.AddItem(ItemID.GlowingMushroom, rng.Next(12, 29), 0, null);
                    break;
                }
                case HouseBiomeKind.Ice:
                {
                    short[] icePrimary = { ItemID.IceBoomerang, ItemID.IceBlade, ItemID.IceSkates, ItemID.SnowballCannon, ItemID.BlizzardinaBottle, ItemID.FlurryBoots };
                    chest.AddItem(icePrimary[rng.Next(icePrimary.Length)], 1, 0, null);
                    break;
                }
                case HouseBiomeKind.Jungle:
                {
                    short[] junglePrimary = { ItemID.FeralClaws, ItemID.AnkletoftheWind, ItemID.StaffofRegrowth, ItemID.Boomstick };
                    chest.AddItem(junglePrimary[rng.Next(junglePrimary.Length)], 1, 0, null);
                    break;
                }
                case HouseBiomeKind.Desert:
                {
                    short[] desertPrimary = { ItemID.AncientChisel, ItemID.ThunderSpear, ItemID.ThunderStaff, ItemID.SandBoots, ItemID.MagicConch, ItemID.CatBast };
                    chest.AddItem(desertPrimary[rng.Next(desertPrimary.Length)], 1, 0, null);
                    chest.AddItem(ItemID.ScarabBomb, rng.Next(4, 10), 0, null);
                    break;
                }
                default:
                {
                    short[] goldPrimary = { ItemID.BandofRegeneration, ItemID.MagicMirror, ItemID.CloudinaBottle, ItemID.HermesBoots, ItemID.ShoeSpikes, ItemID.FlareGun, ItemID.Extractinator, ItemID.Mace };
                    chest.AddItem(goldPrimary[rng.Next(goldPrimary.Length)], 1, 0, null);
                    if (rng.Next(4) == 0)
                        chest.AddItem(ItemID.SuspiciousLookingEye, 1, 0, null);
                    break;
                }
            }

            chest.AddItem(rng.Next(2) == 0 ? ItemID.GoldBar : ItemID.PlatinumBar, rng.Next(4, 12), 0, null);
            chest.AddItem(ItemID.HealingPotion, rng.Next(3, 6), 0, null);
            chest.AddItem(ItemID.RecallPotion, rng.Next(2, 5), 0, null);
            chest.AddItem(rng.Next(2) == 0 ? ItemID.Torch : ItemID.Glowstick, rng.Next(12, 26), 0, null);
            if (rng.Next(2) == 0)
                chest.AddItem(ItemID.Bomb, rng.Next(5, 11), 0, null);
            else
                chest.AddItem(ItemID.Rope, rng.Next(30, 75), 0, null);
            chest.AddItem(ItemID.GoldCoin, rng.Next(1, 5), 0, null);
        }

        private static void GenerateGlowingMushroomCabins(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            if (context.NumMushroomBiomes <= 0) return;

            HouseTheme mushroomTheme = GetHouseTheme(HouseBiomeKind.Mushroom);
            for (int m = 0; m < context.NumMushroomBiomes; m++)
            {
                var center = context.MushroomBiomesPosition[m];
                for (int tries = 0; tries < 400; tries++)
                {
                    int cx = center.X + rng.Next(-55, 56);
                    int cy = center.Y + rng.Next(-22, 23);
                    if (!world.InWorld(cx, cy, 24)) continue;
                    if (world.IsActive(cx, cy) || world.Liquid[world.Index(cx, cy)] > 0) continue;

                    int floorY = cy;
                    int drop = 0;
                    while (drop < 24 && floorY < world.Height - 40 && !SolidTile(world, cx, floorY + 1))
                    {
                        floorY++;
                        drop++;
                    }
                    if (!SolidTile(world, cx, floorY + 1)) continue;
                    if (world.GetTileType(cx, floorY + 1) != TileID.MushroomGrass) continue;

                    if (TryBuildBiomeAbandonedHouse(context, cx, floorY, mushroomTheme, maxRooms: 2))
                        break;
                }
            }
        }

        private static void PlaceBiomeDoor(WorldMap world, int doorX, int topY, int doorStyle, int outwardDir)
        {
            // Clear doorway & 2 tiles outside so players can enter cleanly
            for (int dy = 0; dy < 3; dy++)
            {
                world.ClearTile(doorX, topY + dy);
                for (int step = 1; step <= 2; step++)
                {
                    int ox = doorX + outwardDir * step;
                    if (world.InWorld(ox, topY + dy, 6) && !IsDungeonBrick(world.GetTileType(ox, topY + dy)))
                        world.ClearTile(ox, topY + dy);
                }
            }
            TileRules.GetPlacementBaseFrame(TileID.ClosedDoor, doorStyle, 1, out int dfx, out int dfy);
            PlaceMultiTile(world, doorX, topY, TileID.ClosedDoor, 1, 3, dfx, dfy);
        }

        // 1:1 Pass 064: SurfaceChests (0x195438c)
        private static void PassSurfaceChests(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed) return;
            var world = context.World;
            var rng = context.Random;
            int maxAttempts = 2000;
            int targetCount = (int)(world.Width * 0.005);

            for (int i = 0; i < targetCount; i++)
            {
                int num = 0;
                while (num < maxAttempts)
                {
                    int x = rng.Next(200, Math.Max(201, world.Width - 200));
                    int y = context.RemixWorldGen
                        ? rng.Next(Math.Max(10, world.Height - 400), Math.Max(20, world.Height - 150))
                        : rng.Next((int)context.WorldSurfaceLow, Math.Max((int)context.WorldSurfaceLow + 5, context.WorldSurface));

                    if (!context.RemixWorldGen)
                    {
                        int guard = 0;
                        while (OceanDepths(world, x, y) && guard++ < 50)
                        {
                            x = rng.Next(300, Math.Max(301, world.Width - 300));
                            y = rng.Next((int)context.WorldSurfaceLow, Math.Max((int)context.WorldSurfaceLow + 5, context.WorldSurface));
                        }
                    }

                    if (!world.IsActive(x, y))
                    {
                        ushort wall = world.GetWallType(x, y);
                        if (wall == 2 || wall == 59 || wall == 244 || context.RemixWorldGen)
                        {
                            int style = wall == 244 ? 12 : 0;
                            if (AddBuriedChest(context, x, y, 0, true, style)) break;
                        }
                    }
                    num++;
                }
            }
        }

        // 1:1 Pass 065: ChestsInJungleShrines (0x1954e94)
        private static void PassChestsInJungleShrines(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            for (int i = 0; i < context.NumJChests; i++)
            {
                int contain = GetNextJungleChestItem(context);
                int jx = context.JChestX[i], jy = context.JChestY[i];
                if (!AddBuriedChest(context, jx + rng.Next(2), jy, contain, false, 10))
                {
                    for (int x = jx - 1; x <= jx + 1; x++)
                        for (int y = jy; y <= jy + 2; y++)
                            if (world.InWorld(x, y, 2))
                            {
                                ushort ct = world.IsActive(x, y) ? world.GetTileType(x, y) : (ushort)0;
                                ushort at = world.IsActive(x, y - 1) ? world.GetTileType(x, y - 1) : (ushort)0;
                                if (ct != TileID.Containers && ct != TileID.Containers2 && at != TileID.Containers && at != TileID.Containers2)
                                    world.ClearTile(x, y);
                            }
                    AddBuriedChest(context, jx, jy, contain, false, 10);
                }
            }
        }

        private static int GetNextJungleChestItem(WorldGenerationContext context)
        {
            var rng = context.Random;
            int result = (context.JChestItemCount % 4) switch
            {
                1 => 212,
                2 => 213,
                3 => 964,
                _ => 211
            };
            if (rng.Next(50) == 0) result = 753;
            else if (rng.Next(15) == 0) result = 2292;
            else if (rng.Next(20) == 0) result = 3017;
            context.JChestItemCount++;
            return result;
        }

        // 1:1 Pass 066: UnderwaterChests (0x1955448)
        private static void PassUnderwaterChests(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            short[] pool = { 863, 186, 277, 187, 4404 };
            for (int i = 0; i < context.NumOceanCaveTreasure; i++)
            {
                short contain = pool[rng.Next(pool.Length)];
                double range = 2.0;
                while (range < 50.0)
                {
                    range += 0.1;
                    int r = (int)range;
                    int tx = context.OceanCaveTreasure[i].X;
                    int ty = context.OceanCaveTreasure[i].Y;
                    int x = rng.Next(tx - r, tx + r + 1);
                    int y = rng.Next(ty - r / 2, ty + r / 2 + 1);
                    x = (int)(x - range * 0.5);

                    if (world.InWorld(x, y, 5) && world.Liquid[world.Index(x, y)] >= 251 &&
                        (world.LiquidType[world.Index(x, y)] == 0 || context.NotTheBeesWorldGen || context.RemixWorldGen))
                    {
                        if (AddBuriedChest(context, x, y, contain, false, 17, true)) break;
                    }
                }
            }

            double worldScale = world.Width / 4200.0 * 9.0;
            int lootSeq = 0;
            for (int j = 0; j < worldScale; j++)
            {
                int bootsChance = context.TenthAnniversaryWorldGen ? 7 : 10;
                int contain2;
                if (rng.Next(bootsChance) == 0) { contain2 = 863; lootSeq++; }
                else if (lootSeq < 3) { contain2 = new int[] { 186, 4404, 277 }[lootSeq]; lootSeq++; }
                else { contain2 = 187; lootSeq = 0; }

                for (int k = 0; k < 10001; k++)
                {
                    int x = rng.Next(50, Math.Max(51, world.Width - 50));
                    int y = rng.Next(1, Math.Max(2, context.UnderworldY));
                    int idx = world.Index(x, y);
                    if (world.Liquid[idx] >= 250 && (world.LiquidType[idx] == 0 || context.NotTheBeesWorldGen || context.RemixWorldGen))
                    {
                        if (AddBuriedChest(context, x, y, contain2, false, 17)) break;
                    }
                }

                for (int l = 0; l < 10001; l++)
                {
                    int x = rng.Next(50, Math.Max(51, world.Width - 50));
                    int y = rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 2, context.UnderworldY));
                    int idx = world.Index(x, y);
                    if (world.Liquid[idx] >= 250 && (world.LiquidType[idx] == 0 || context.NotTheBeesWorldGen))
                    {
                        if (AddBuriedChest(context, x, y, contain2, false, 17)) break;
                    }
                }
            }
        }
    }
}
