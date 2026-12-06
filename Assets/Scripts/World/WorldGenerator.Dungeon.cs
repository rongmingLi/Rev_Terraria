using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private sealed class DungeonRoomInfo
        {
            public GenerationBounds InnerBounds { get; } = new GenerationBounds();
            public GenerationBounds OuterBounds { get; } = new GenerationBounds();
            public (int X, int Y) Center { get; set; }
            public int RandomSeed { get; set; }
            public int Strength { get; set; }
        }

        private sealed class DungeonHallInfo
        {
            public GenerationBounds Bounds { get; } = new GenerationBounds();
            public int RandomSeed { get; set; }
            public bool CrackedBrick { get; set; }
            public int StartX { get; set; }
            public int StartY { get; set; }
            public int EndX { get; set; }
            public int EndY { get; set; }
        }

        private sealed class DungeonRuntimeData
        {
            public DungeonGenVars GenVars { get; set; }
            public GenerationBounds DungeonBounds { get; } = new GenerationBounds();
            public int[] WallVariants { get; set; } = new int[] { 7, 94, 95 };
            public int[] ShelfStyles { get; } = new int[3];
            public int[] LanternStyles { get; } = new int[3];
            public int[] BannerStyles { get; } = new int[] { 10, 11, 12, 13, 14, 15 };
            public bool UseSkewedEntranceHalls { get; set; }
            public int EntranceStrengthX { get; set; }
            public int EntranceStrengthY { get; set; }
            public int EntranceStrengthX2 { get; set; }
            public int EntranceStrengthY2 { get; set; }
            public double RoomSizeScalar { get; } = 1.0;
            public double RoomStepScalar { get; } = 1.0;
            public double RoomSlantVariantScalar { get; } = 1.0;
            public double HallSizeScalar { get; } = 1.0;
            public double HallStepScalar { get; } = 1.0;
            public double DungeonScale { get; } = 1.0;
            public double GlobalFeatureScalar { get; } = 1.0;
            public double LastHallDirX { get; set; }
            public double LastHallDirY { get; set; }
            public int GeneratingX { get; set; }
            public int GeneratingY { get; set; }
            public bool CreatedEntranceOnSurface { get; set; }
            public GenerationBounds BodyLimits { get; set; }
            public List<DungeonRoomInfo> Rooms { get; } = new List<DungeonRoomInfo>();
            public List<DungeonHallInfo> Halls { get; } = new List<DungeonHallInfo>();
            public List<(int X, int Y)> PlatformSpots { get; } = new List<(int, int)>();
            public List<(int X, int Y)> DoorSpots { get; } = new List<(int, int)>();
        }

        private static int FindDungeonSurfaceY(WorldGenerationContext context, int x)
        {
            var world = context.World;
            int cx = Math.Clamp(x, 10, world.Width - 11);
            int terrainGround = context.Terrain != null ? context.Terrain.GroundAt(cx) : (int)context.WorldSurfaceLow;
            int scanStart = Math.Clamp(terrainGround - 40, 20, Math.Max(21, world.Height - 60));
            int scanEnd = Math.Clamp(Math.Max(context.WorldSurface + 15, terrainGround + 40), scanStart + 10, world.Height - 40);

            for (int y = scanStart; y <= scanEnd; y++)
            {
                if (!world.IsActive(cx, y)) continue;
                ushort t = world.GetTileType(cx, y);
                if (t == TileID.Cloud || t == TileID.RainCloud || t == TileID.Sunplate || IsDungeonBrick(t))
                    continue;
                if (SolidTile(world, cx, y))
                    return y;
            }
            return Math.Clamp(terrainGround, 40, world.Height - 40);
        }

        private static bool IsDungeonWall(ushort wall) => DungeonHabitat.IsUnsafeWall(wall);

        private static bool IsDungeonBrick(ushort tile) => DungeonHabitat.IsDungeonBrick(tile) || DungeonHabitat.IsCrackedBrick(tile);

        // Pass 036: Dungeon (WorldGen.<AddPasses>b__306_31, 0x193b708)
        private static void PassDungeon(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            var rng = context.Random;

            var genVars = context.CurrentDungeonGenVars;
            var data = SetupDungeonData(genVars, rng);

            int dungeonLocation = genVars.DungeonLocation;
            int y = (int)((context.WorldSurface + context.RockLayer) / 2.0) + rng.Next(-200, 200);
            int maxY = (int)((context.WorldSurface + context.RockLayer) / 2.0) + 200;
            y = Math.Clamp(y, 40, Math.Max(41, world.Height - 250));
            maxY = Math.Clamp(maxY, y, Math.Max(y + 1, world.Height - 200));

            bool hitSolid = false;
            for (int j = 0; j < 10; j++)
            {
                if (world.InWorld(dungeonLocation, y + j, 5) && SolidTile(world, dungeonLocation, y + j))
                {
                    hitSolid = true;
                    break;
                }
            }

            if (!hitSolid)
            {
                while (y < maxY && world.InWorld(dungeonLocation, y + 10, 5) && !SolidTile(world, dungeonLocation, y + 10))
                    y++;
            }
            else
            {
                int k = 0;
                while (k > -60 && world.InWorld(dungeonLocation, y + k, 5) && SolidTile(world, dungeonLocation, y + k))
                    k--;
                if (-k <= 59)
                    y = y + k + 60;
            }

            if (context.DrunkWorldGen && !context.NoSurfaceSecretSeed)
                y = (int)context.WorldSurface + 70;

            y = Math.Clamp(y, 40, Math.Max(41, world.Height - 150));

            MakeDungeon(context, data, dungeonLocation, y);

            if (context.DontStarveWorldGen && !context.TenthAnniversaryWorldGen && !context.RemixWorldGen)
                LavaLayerCaverer(context);
        }

        private static DungeonRuntimeData SetupDungeonData(DungeonGenVars genVars, GenerationRandom rng)
        {
            var data = new DungeonRuntimeData { GenVars = genVars };
            switch (genVars.BrickWallType)
            {
                case 8: data.WallVariants = new int[] { 8, 98, 99 }; break;
                case 9: data.WallVariants = new int[] { 9, 96, 97 }; break;
                default: data.WallVariants = new int[] { 7, 94, 95 }; break;
            }

            data.ShelfStyles[0] = 11; // Wood Shelf (primary dungeon brick wall)
            data.ShelfStyles[1] = rng.Next(9, 13);
            while (data.ShelfStyles[1] == data.ShelfStyles[0])
                data.ShelfStyles[1] = rng.Next(9, 13);
            data.ShelfStyles[2] = rng.Next(9, 13);
            while (data.ShelfStyles[2] == data.ShelfStyles[0] || data.ShelfStyles[2] == data.ShelfStyles[1])
                data.ShelfStyles[2] = rng.Next(9, 13);

            data.LanternStyles[0] = rng.Next(7);
            data.LanternStyles[1] = rng.Next(7);
            while (data.LanternStyles[1] == data.LanternStyles[0])
                data.LanternStyles[1] = rng.Next(7);
            data.LanternStyles[2] = rng.Next(7);
            while (data.LanternStyles[2] == data.LanternStyles[0] || data.LanternStyles[2] == data.LanternStyles[1])
                data.LanternStyles[2] = rng.Next(7);

            data.UseSkewedEntranceHalls = rng.Next(4) == 0;
            return data;
        }

        private static void MakeDungeon(WorldGenerationContext context, DungeonRuntimeData data, int x, int y)
        {
            var world = context.World;
            var rng = context.Random;
            var genVars = data.GenVars;

            ushort brickTile = genVars.BrickTileType != 0 ? genVars.BrickTileType : TileID.BlueDungeonBrick;
            ushort crackedTile = genVars.BrickCrackedTileType != 0 ? genVars.BrickCrackedTileType : (ushort)481;
            ushort brickWall = genVars.BrickWallType != 0 ? genVars.BrickWallType : (ushort)7;

            bool undergroundEntranceSeed = context.DrunkWorldGen || context.NoSurfaceSecretSeed || context.RemixWorldGen;
            bool planSurfaceRoute = !undergroundEntranceSeed && !context.DualDungeonsSecretSeed;
            int surfaceY = y;
            if (planSurfaceRoute)
            {
                surfaceY = FindDungeonSurfaceY(context, x);
                int deepest = GetDungeonHallDepthLimit(context, data);
                int rockStart = (int)Math.Ceiling(context.RockLayer) + 24;
                int minimumStart = Math.Min(deepest, Math.Max(rockStart, surfaceY + 58));
                y = Math.Clamp(y, minimumStart, deepest);
                int reach = Math.Clamp(world.Width / 17, 100, 380);
                data.BodyLimits = new GenerationBounds();
                data.BodyLimits.SetBounds(Math.Max(50, x - reach), Math.Min(y, rockStart - 10),
                    Math.Min(world.Width - 51, x + reach), deepest);
            }

            data.GeneratingX = x;
            data.GeneratingY = y;
            data.DungeonBounds.SetBounds(x, y, x, y);

            data.EntranceStrengthX = rng.Next(25, 30);
            data.EntranceStrengthY = rng.Next(20, 25);
            data.EntranceStrengthX2 = rng.Next(35, 50);
            data.EntranceStrengthY2 = rng.Next(10, 15);

            int baseSteps = world.Width / 60;
            int steps = baseSteps + rng.Next(0, Math.Max(1, world.Width / 180));
            int roomLock = 5;

            // LegacyDungeonLayoutProvider.LegacyDungeonLayout (0xaf8c48)
            var startRoom = GenerateLegacyRoom(context, data, brickTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), startingRoom: true);
            data.Rooms.Add(startRoom);

            while (steps > 0)
            {
                data.DungeonBounds.UpdateBounds(data.GeneratingX, data.GeneratingY);
                if (roomLock > 0) roomLock--;

                if (rng.Next(3) == 0 && roomLock == 0)
                {
                    roomLock = 5;
                    if (rng.Next(2) == 0)
                    {
                        data.Rooms.Add(GenerateLegacyRoom(context, data, brickTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), startingRoom: false));
                    }
                    else
                    {
                        int origX = data.GeneratingX;
                        int origY = data.GeneratingY;
                        data.Halls.Add(GenerateLegacyHall(context, data, brickTile, crackedTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), isEntranceHall: false));
                        if (rng.Next(2) == 0)
                            data.Halls.Add(GenerateLegacyHall(context, data, brickTile, crackedTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), isEntranceHall: false));
                        data.Rooms.Add(GenerateLegacyRoom(context, data, brickTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), startingRoom: false));
                        data.GeneratingX = origX;
                        data.GeneratingY = origY;
                    }
                }
                else
                {
                    data.Halls.Add(GenerateLegacyHall(context, data, brickTile, crackedTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), isEntranceHall: false));
                }

                steps--;
            }

            data.Rooms.Add(GenerateLegacyRoom(context, data, brickTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), startingRoom: false));

            // The starting room is carved around this point. Its bounding box can include solid corners.
            data.GeneratingX = x;
            data.GeneratingY = y;
            data.CreatedEntranceOnSurface = undergroundEntranceSeed || planSurfaceRoute;
            roomLock = 5;
            int tries = 100;
            while (!data.CreatedEntranceOnSurface && tries > 0)
            {
                tries--;
                if (roomLock > 0) roomLock--;
                if (roomLock == 0 && rng.Next(5) == 0 && data.GeneratingY > context.WorldSurface + 100)
                {
                    roomLock = 10;
                    int origX = data.GeneratingX;
                    int origY = data.GeneratingY;
                    data.Halls.Add(GenerateLegacyHall(context, data, brickTile, crackedTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), isEntranceHall: false));
                    data.Rooms.Add(GenerateLegacyRoom(context, data, brickTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), startingRoom: false));
                    data.GeneratingX = origX;
                    data.GeneratingY = origY;
                }

                data.Halls.Add(GenerateLegacyHall(context, data, brickTile, crackedTile, brickWall, data.GeneratingX, data.GeneratingY, rng.Next(), isEntranceHall: true));
                int surfaceTargetY = FindDungeonSurfaceY(context, data.GeneratingX);
                if (data.GeneratingY <= surfaceTargetY + 2)
                    data.CreatedEntranceOnSurface = true;
            }

            DungeonAccessPath access = null;
            if (planSurfaceRoute)
            {
                access = new DungeonAccessPath(brickWall);
                int entranceSeed = rng.Next();
                var junction = GenerateDungeonEntrance(context, data, brickTile, brickWall, x, surfaceY, entranceSeed, access);
                CarveDungeonRoute(world, data, access, brickTile, brickWall, junction, startRoom.Center,
                    new GenerationRandom(entranceSeed), isMainDescent: true);
                EnsureDungeonRoomSpread(context, data, brickTile, brickWall);
                PrepareDungeonAccess(context, data, brickTile, brickWall, access, entranceSeed);
                context.DungeonAccess = access;
            }
            else
            {
                GenerateDungeonEntrance(context, data, brickTile, brickWall, data.GeneratingX, data.GeneratingY,
                    rng.Next(), access);
            }

            // Global features (exact order from MakeDungeon 0xacb954)
            DungeonGlobalSpikes(context, data);
            DungeonGlobalPits(context, data, brickTile, brickWall);
            DungeonGlobalDoors(context, data);
            DungeonGlobalWallVariants(context, data);
            DungeonGlobalPlatforms(context, data);
            DungeonGlobalBiomeChests(context, data);
            DungeonGlobalBookshelves(context, data);
            DungeonGlobalBasicChests(context, data);

            data.DungeonBounds.SetBounds(
                Math.Max(1, data.DungeonBounds.Left - 25),
                Math.Max(1, data.DungeonBounds.Top - 25),
                Math.Min(world.Width - 2, data.DungeonBounds.Right + 25),
                Math.Min(world.Height - 2, data.DungeonBounds.Bottom + 25));

            DungeonGlobalLights(context, data);
            DungeonGlobalTraps(context, data);
            DungeonGlobalGroundFurniture(context, data);
            DungeonGlobalPaintings(context, data);
            DungeonGlobalBanners(context, data);
            DungeonGlobalPotsAndDetails(context, data);
            access?.KeepOpen(world);

            context.Structures.AddProtectedStructure(
                data.DungeonBounds.Left,
                data.DungeonBounds.Top,
                Math.Max(1, data.DungeonBounds.Width),
                Math.Max(1, data.DungeonBounds.Height));
        }

        private static DungeonRoomInfo GenerateLegacyRoom(WorldGenerationContext context, DungeonRuntimeData data,
            ushort brickTile, ushort brickWall, int i, int j, int seed, bool startingRoom)
        {
            var world = context.World;
            var roomRng = new GenerationRandom(seed);
            var room = new DungeonRoomInfo { Center = (i, j), RandomSeed = seed };

            double baseRadius = startingRoom ? 15.0 : 15.0 * data.RoomSizeScalar;
            int radius = (int)baseRadius + roomRng.Next(15);

            double vx = roomRng.Next(-10, 11) * 0.1f * data.RoomSlantVariantScalar;
            double vy = roomRng.Next(-10, 11) * 0.1f * data.RoomSlantVariantScalar;
            if (vx == 0.0 && vy == 0.0)
            {
                int axis = roomRng.Next(2);
                double val = roomRng.Next(2) == 0 ? -1.0 : 1.0;
                if (axis == 0) vx = val;
                else vy = val;
            }

            double px = i;
            double py = j;
            int stepsRand = roomRng.Next(10);
            double baseSteps = startingRoom ? 10.0 : data.RoomStepScalar * 10.0;
            int steps = (int)baseSteps + stepsRand;

            double strength = radius;
            double innerRadius = strength * 0.4;
            double outerRadius = strength * 0.8;

            room.InnerBounds.SetBounds((int)px, (int)py, (int)px, (int)py);
            room.OuterBounds.SetBounds((int)px, (int)py, (int)px, (int)py);
            room.Strength = (int)strength;

            while (steps > 0)
            {
                int minX = Math.Clamp((int)(px - outerRadius - 5.0), 1, world.Width - 2);
                int maxX = Math.Clamp((int)(px + outerRadius + 5.0), 1, world.Width - 2);
                int minY = Math.Clamp((int)(py - outerRadius - 5.0), 1, world.Height - 2);
                int maxY = Math.Clamp((int)(py + outerRadius + 5.0), 1, world.Height - 2);

                data.DungeonBounds.UpdateBounds(minX, minY, maxX - 1, maxY - 1);
                room.OuterBounds.UpdateBounds(minX, minY, maxX - 1, maxY - 1);

                int innerMinX = Math.Clamp((int)(px - innerRadius), 1, world.Width - 2);
                int innerMaxX = Math.Clamp((int)(px + innerRadius), 1, world.Width - 2);
                int innerMinY = Math.Clamp((int)(py - innerRadius), 1, world.Height - 2);
                int innerMaxY = Math.Clamp((int)(py + innerRadius), 1, world.Height - 2);
                room.InnerBounds.UpdateBounds(innerMinX, innerMinY, innerMaxX - 1, innerMaxY - 1);

                for (int x = minX; x < maxX; x++)
                {
                    for (int y = minY; y < maxY; y++)
                    {
                        int idx = world.Index(x, y);
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        if (!IsDungeonWall(world.WallType[idx]))
                            world.SetTile(x, y, brickTile);
                    }
                }

                for (int x = minX + 1; x < maxX - 1; x++)
                {
                    for (int y = minY + 1; y < maxY - 1; y++)
                    {
                        world.SetWall(x, y, brickWall);
                    }
                }

                for (int x = innerMinX; x < innerMaxX; x++)
                {
                    for (int y = innerMinY; y < innerMaxY; y++)
                    {
                        world.ClearTile(x, y);
                        world.SetWall(x, y, brickWall);
                    }
                }

                px += vx;
                py += vy;
                vx = Math.Max(-1.0, Math.Min(1.0, vx + roomRng.Next(-10, 11) * 0.05f * data.RoomSlantVariantScalar));
                vy = Math.Max(-1.0, Math.Min(1.0, vy + roomRng.Next(-10, 11) * 0.05f * data.RoomSlantVariantScalar));
                steps--;
            }

            return room;
        }

        private static void LavaLayerCaverer(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;
            int waterLine = context.WaterLine;
            int mid = waterLine - 30;
            int top = waterLine - 1;
            int bot = waterLine + 1;
            int prevWall = 0;

            for (int x = 10; x < world.Width - 10; x++)
            {
                if (rng.Next(4) == 0)
                {
                    mid += rng.Next(-4, 5);
                    if (mid < waterLine - 60) mid = waterLine - 60;
                    if (mid > waterLine) mid = waterLine;
                }
                if (rng.Next(3) == 0)
                {
                    top += rng.Next(-4, 5);
                    if (top < mid - 8) top = mid - 8;
                    if (top > mid - 2) top = mid - 2;
                }
                if (rng.Next(3) == 0)
                {
                    bot += rng.Next(-4, 5);
                    if (bot < mid + 2) bot = mid + 2;
                    if (bot > mid + 8) bot = mid + 8;
                }

                for (int y = Math.Max(1, top); y <= Math.Min(world.Height - 2, bot); y++)
                {
                    world.ClearTile(x, y);
                    ushort w = world.GetWallType(x, y);
                    bool dungeonWall = w == WallID.BlueDungeonUnsafe || w == WallID.GreenDungeonUnsafe || w == WallID.PinkDungeonUnsafe;
                    if (!world.IsActive(x, y) && !dungeonWall && rng.Next(15) == 0)
                    {
                        int liqIdx = world.Index(x, y);
                        world.Liquid[liqIdx] = 255;
                        world.LiquidType[liqIdx] = 1;
                    }
                }

                for (int y = Math.Max(1, top - 1); y <= Math.Min(world.Height - 2, bot + 1); y++)
                {
                    ushort w = world.GetWallType(x, y);
                    if (w == WallID.BlueDungeonUnsafe || w == WallID.GreenDungeonUnsafe || w == WallID.PinkDungeonUnsafe)
                        prevWall = w;
                    else if (prevWall != 0)
                        world.SetWall(x, y, (ushort)prevWall);
                }

                for (int y = Math.Max(1, top); y < world.Height - 50; y++)
                {
                    int idx = world.Index(x, y);
                    ushort w = world.WallType[idx];
                    if (w == WallID.BlueDungeonUnsafe || w == WallID.GreenDungeonUnsafe || w == WallID.PinkDungeonUnsafe)
                    {
                        if (world.TileType[idx] == TileID.IceBlock) world.TileType[idx] = TileID.Stone;
                        else if (world.TileType[idx] == TileID.SnowBlock) world.TileType[idx] = TileID.Dirt;
                    }
                    else if (world.Liquid[idx] > 0)
                    {
                        world.LiquidType[idx] = 1;
                    }
                }
            }

            for (int x = 10; x < world.Width - 10; x++)
            {
                for (int y = Math.Max(1, waterLine - 70); y < Math.Min(world.Height - 10, waterLine + 10); y++)
                {
                    ushort w = world.GetWallType(x, y);
                    if (w != WallID.BlueDungeonUnsafe && w != WallID.GreenDungeonUnsafe && w != WallID.PinkDungeonUnsafe)
                        continue;
                    for (int nx = x + 11; nx < Math.Min(world.Width - 10, x + 21); nx++)
                    {
                        ushort nw = world.GetWallType(nx, y);
                        if (nw == WallID.BlueDungeonUnsafe || nw == WallID.GreenDungeonUnsafe || nw == WallID.PinkDungeonUnsafe)
                        {
                            for (int fx = x + 1; fx < nx; fx++)
                            {
                                ushort fw = world.GetWallType(fx, y);
                                if (fw != WallID.BlueDungeonUnsafe && fw != WallID.GreenDungeonUnsafe && fw != WallID.PinkDungeonUnsafe)
                                    world.SetWall(fx, y, w);
                            }
                            break;
                        }
                    }
                }
            }
        }
    }
}
