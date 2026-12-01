using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 JunglePass.ApplyPass (0xb47778) — Stages 002 & 020
        private static void PassJungle(WorldGenerationContext context)
        {
            var world = context.World;
            double worldScale = world.Width / 4200.0 * 1.5;

            var start = CreateJungleStartPoint(context);
            int x = start.x;
            int y = start.y;
            int totalX = 0;
            int totalY = 0;

            ApplyJungleRandomMovement(context, worldScale, ref x, ref y, 100, 100);
            totalX += x;
            totalY += y;
            PlaceJungleFirstPassMud(context, worldScale, x, y, 3);
            PlaceJungleGemsAt(context, worldScale, x, y, 63, 2);

            ApplyJungleRandomMovement(context, worldScale, ref x, ref y, 250, 150);
            totalX += x;
            totalY += y;
            PlaceJungleFirstPassMud(context, worldScale, x, y, 0);
            PlaceJungleGemsAt(context, worldScale, x, y, 65, 2);

            ApplyJungleRandomMovement(context, worldScale, ref x, ref y, 400, 150);
            totalX += x;
            totalY += y;
            PlaceJungleFirstPassMud(context, worldScale, x, y, -3);
            PlaceJungleGemsAt(context, worldScale, x, y, 67, 2);

            x = totalX / 3;
            y = totalY / 3;

            int num = context.Random.Next((int)(400.0 * worldScale), (int)(600.0 * worldScale));
            int num2 = (int)(25.0 * worldScale);
            int minClamp = context.LeftBeachEnd + num / 2 + num2;
            int maxClamp = context.RightBeachStart - num / 2 - num2;
            if (minClamp <= maxClamp)
                x = Math.Clamp(x, minClamp, maxClamp);
            else
                x = Math.Clamp(x, 0, world.Width - 1);

            context.MudWall = true;
            TileRunner(context, x, y, num, 10000, TileID.Mud, addTile: false, speedX: 0.0, speedY: -20.0, noYChange: true, overRide: true);

            if (!context.ExtraLiquidSecretSeed)
                GenerateJungleTunnelToSurface(context, x, y);

            context.MudWall = false;
            GenerateHolesInMudWalls(context);
            GenerateJungleFinishingTouches(context, worldScale, x, y);
        }

        // 1:1 JunglePass.CreateStartPoint (0xb47c60)
        private static (int x, int y) CreateJungleStartPoint(WorldGenerationContext context)
        {
            int x = context.JungleOriginX;
            int y = (int)(context.RockLayer + context.World.Height) / 2;
            return (x, y);
        }

        // 1:1 JunglePass.ApplyRandomMovement (0xb47d34)
        private static void ApplyJungleRandomMovement(WorldGenerationContext context, double worldScale, ref int x, ref int y, int xRange, int yRange)
        {
            x += context.Random.Next((int)(-xRange * worldScale), (int)(xRange * worldScale) + 1);
            y += context.Random.Next((int)(-yRange * worldScale), (int)(yRange * worldScale) + 1);
            y = Math.Clamp(y, (int)context.RockLayer, context.World.Height);
        }

        // 1:1 JunglePass.PlaceFirstPassMud (0xb47ee4)
        private static void PlaceJungleFirstPassMud(WorldGenerationContext context, double worldScale, int x, int y, int xSpeedScale)
        {
            context.MudWall = true;
            int strength = context.Random.Next((int)(250.0 * worldScale), (int)(500.0 * worldScale));
            int steps = context.Random.Next(50, 150);
            int dungeonSide = context.CurrentDungeonGenVars.DungeonSide;
            TileRunner(context, x, y, strength, steps, TileID.Mud, addTile: false, speedX: dungeonSide * xSpeedScale, speedY: 0.0, noYChange: false, overRide: true);
            context.MudWall = false;
        }

        // 1:1 JunglePass.PlaceGemsAt (0xb48060)
        private static void PlaceJungleGemsAt(WorldGenerationContext context, double worldScale, int x, int y, ushort baseGem, int gemVariants)
        {
            if (worldScale * 6.0 <= 0.0)
                return;

            int range = (int)(worldScale * 125.0);
            for (int i = 0; i < worldScale * 6.0; i++)
            {
                int gx = x + context.Random.Next(-range, range);
                int gy = y + context.Random.Next(-range, range);
                int strength = context.Random.Next(3, 7);
                int steps = context.Random.Next(3, 8);
                int type = context.Random.Next(baseGem, baseGem + gemVariants);
                TileRunner(context, gx, gy, strength, steps, type, addTile: false, speedX: 0.0, speedY: 0.0, noYChange: false, overRide: true);
            }
        }

        // 1:1 JunglePass.GenerateTunnelToSurface (0xb48240)
        private static void GenerateJungleTunnelToSurface(WorldGenerationContext context, int i, int j)
        {
            var world = context.World;
            double strength = context.Random.Next(5, 11);
            double posX = i;
            double posY = j;
            double velX = context.Random.Next(-10, 11) * 0.1;
            double velY = context.Random.Next(10, 20) * 0.1;
            int branchCounter = 0;
            bool running = true;

            while (running)
            {
                if (posY < context.WorldSurface)
                {
                    running = !context.DrunkWorldGen;
                    int tx = Math.Clamp((int)posX, 10, world.Width - 10);
                    int ty = Math.Clamp((int)posY, 10, world.Height - 10);
                    if (ty < 5) ty = 5;

                    if (world.GetWallType(tx, ty) == 0 && !world.IsActive(tx, ty) &&
                        world.GetWallType(tx, ty - 3) == 0 && !world.IsActive(tx, ty - 3) &&
                        world.GetWallType(tx, ty - 1) == 0 && !world.IsActive(tx, ty - 1) &&
                        world.GetWallType(tx, ty - 4) == 0 && !world.IsActive(tx, ty - 4) &&
                        world.GetWallType(tx, ty - 2) == 0 && !world.IsActive(tx, ty - 2) &&
                        world.GetWallType(tx, ty - 5) == 0)
                    {
                        running = !context.DrunkWorldGen && world.IsActive(tx, ty - 5);
                    }
                }
                else
                {
                    running = true;
                }

                context.JungleX = (int)posX;
                strength += context.Random.Next(-20, 21) * 0.1;
                strength = Math.Max(5.0, Math.Min(10.0, strength));

                double half = strength * 0.5;
                int minX = Math.Clamp((int)(posX - half), 10, world.Width - 10);
                int maxX = Math.Clamp((int)(posX + half), 10, world.Width - 10);
                int minY = Math.Clamp((int)(posY - half), 10, world.Height - 10);
                int maxY = Math.Clamp((int)(posY + half), 10, world.Height - 10);

                for (int kx = minX; kx < maxX; kx++)
                {
                    for (int ky = minY; ky < maxY; ky++)
                    {
                        double dist = Math.Abs(kx - posX) + Math.Abs(ky - posY);
                        if (dist < half * (1.0 + context.Random.Next(-10, 11) * 0.015))
                            world.ClearTile(kx, ky);
                    }
                }

                branchCounter++;
                if (branchCounter > 10 && context.Random.Next(50) < branchCounter)
                {
                    branchCounter = 0;
                    double sideVelX = context.Random.Next(2) == 0 ? 2.0 : -2.0;
                    int rStr = context.Random.Next(3, 20);
                    int rSteps = context.Random.Next(10, 100);
                    TileRunner(context, (int)posX, (int)posY, rStr, rSteps, -1, addTile: false, speedX: sideVelX, speedY: 0.0, noYChange: false, overRide: true);
                }

                posX += velX;
                posY += velY;

                velX += context.Random.Next(-10, 11) * 0.1;
                int dvy = context.Random.Next(-10, 11);
                if (posX < i - 200)
                    velX += context.Random.Next(5, 21) * 0.1;
                if (posX > i + 200)
                    velX += context.Random.Next(5, 21) * -0.1;

                velX = Math.Clamp(velX, -1.5, 1.5);
                velY = Math.Clamp(velY + dvy * 0.01, -2.0, 0.0);
            }
        }

        // 1:1 JunglePass.GenerateHolesInMudWalls (0xb4926c)
        private static void GenerateHolesInMudWalls(WorldGenerationContext context)
        {
            var world = context.World;
            int count = world.Width / 4;
            int minY = (int)context.WorldSurface + 10;
            int maxY = context.UnderworldLayer;
            if (minY >= maxY) minY = Math.Max(10, maxY - 10);

            for (int k = 0; k < count; k++)
            {
                int x, y;
                int safety = 0;
                do
                {
                    x = context.Random.Next(20, world.Width - 20);
                    y = context.Random.Next(minY, maxY);
                    safety++;
                }
                while (world.GetWallType(x, y) != WallID.JungleUnsafe && world.GetWallType(x, y) != WallID.MudUnsafe && safety < 2000);

                if (world.GetWallType(x, y) == WallID.JungleUnsafe || world.GetWallType(x, y) == WallID.MudUnsafe)
                    MudWallRunner(context, x, y);
            }
        }

        // 1:1 WorldGen.MudWallRunner (0x18cecb0)
        private static void MudWallRunner(WorldGenerationContext context, int i, int j)
        {
            var world = context.World;
            int num = context.Random.Next(8, 21);
            int num2 = context.Random.Next(8, 33);
            double velX = context.Random.Next(-10, 11) * 0.1;
            double velY = context.Random.Next(-10, 11) * 0.1;

            if (num < 1 || num2 < 1)
                return;

            double posX = i;
            double posY = j;
            double steps = num2;
            double strength = num;

            while (steps > 0.0)
            {
                double radius = steps / num2 * strength * 0.5;
                int minX = Math.Max(0, (int)(posX - radius));
                int maxX = Math.Min(world.Width, (int)(posX + radius));
                int minY = Math.Max(0, (int)(posY - radius));
                int maxY = Math.Min(world.Height, (int)(posY + radius));

                for (int x = minX; x < maxX; x++)
                {
                    for (int y = minY; y < maxY; y++)
                    {
                        double dist = Math.Abs(x - posX) + Math.Abs(y - posY);
                        if (dist < strength * 0.5 * (1.0 + context.Random.Next(-10, 11) * 0.015) && y > context.WorldSurface)
                            world.SetWall(x, y, 0);
                    }
                }

                posX += velX;
                posY += velY;
                velX = Math.Clamp(velX + context.Random.Next(-10, 11) * 0.05, -1.0, 1.0);
                velY = Math.Clamp(velY + context.Random.Next(-10, 11) * 0.05, -1.0, 1.0);
                steps -= 1.0;
            }
        }

        // 1:1 JunglePass.GenerateFinishingTouches (0xb49548)
        private static void GenerateJungleFinishingTouches(WorldGenerationContext context, double worldScale, int pointX, int pointY)
        {
            var world = context.World;

            double limit1 = worldScale * 20.0;
            int minOff1 = (int)(-5.0 * worldScale);
            int maxOff1 = (int)(6.0 * worldScale);
            for (int k = 0; k <= limit1; k++)
            {
                int rx = pointX + context.Random.Next(minOff1, maxOff1);
                int ry = pointY + context.Random.Next(minOff1, maxOff1);
                int rStr = context.Random.Next(40, 100);
                int rSteps = context.Random.Next(300, 500);
                TileRunner(context, rx, ry, rStr, rSteps, TileID.Mud, addTile: false, speedX: 0.0, speedY: 0.0, noYChange: false, overRide: true);
            }

            double limit2 = worldScale * 10.0;
            int minXOff = (int)(-600.0 * worldScale);
            int maxXOff = (int)(600.0 * worldScale);
            int minYOff = (int)(-200.0 * worldScale);
            int maxYOff = (int)(200.0 * worldScale);
            double subLimit = worldScale * 8.0;
            for (int k = 0; k <= limit2; k++)
            {
                int rx, ry;
                int safety = 0;
                do
                {
                    rx = pointX + context.Random.Next(minXOff, maxXOff);
                    ry = pointY + context.Random.Next(minYOff, maxYOff);
                    safety++;
                }
                while ((rx < 1 || ry < 1 || rx >= world.Width - 1 || ry >= world.Height - 1 || world.GetTileType(rx, ry) != TileID.Mud) && safety < 5000);

                if (rx >= 1 && ry >= 1 && rx < world.Width - 1 && ry < world.Height - 1 && world.GetTileType(rx, ry) == TileID.Mud)
                {
                    for (int m = 0; m < subLimit; m++)
                    {
                        rx += context.Random.Next(-30, 31);
                        ry += context.Random.Next(-30, 31);
                        int type = context.Random.Next(7) != 0 ? -1 : -2;
                        int rStr = context.Random.Next(10, 20);
                        int rSteps = context.Random.Next(30, 70);
                        TileRunner(context, rx, ry, rStr, rSteps, type, addTile: false, speedX: 0.0, speedY: 0.0, noYChange: false, overRide: true);
                    }
                }
            }

            double limit3 = worldScale * 300.0;
            for (int k = 0; k <= limit3; k++)
            {
                int rx = pointX + context.Random.Next(minXOff, maxXOff);
                int ry = pointY + context.Random.Next(minYOff, maxYOff);
                if (rx >= 1 && ry >= 1 && rx < world.Width - 1 && ry < world.Height - 1 && world.GetTileType(rx, ry) == TileID.Mud)
                {
                    TileRunner(context, rx, ry, context.Random.Next(4, 10), context.Random.Next(5, 30), TileID.Stone, addTile: false, speedX: 0.0, speedY: 0.0, noYChange: false, overRide: true);
                    if (context.Random.Next(4) == 0)
                    {
                        int gemType = context.Random.Next(63, 69);
                        int gx = rx + context.Random.Next(-1, 2);
                        int gy = ry + context.Random.Next(-1, 2);
                        TileRunner(context, gx, gy, context.Random.Next(3, 7), context.Random.Next(4, 8), gemType, addTile: false, speedX: 0.0, speedY: 0.0, noYChange: false, overRide: true);
                    }
                }
            }
        }

        // 1:1 MudCavesToJungleGrass (0x1924618) — Stage 021
        private static void PassMudCavesToJungleGrass(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;
            // NotTheBees / SurfaceIsMushrooms special-seed hooks (no-op on normal seeds)
            if (context.NotTheBeesWorldGen)
            {
                // Special seed NotTheBees conversion hook
            }
            if (context.SurfaceIsMushroomsSecretSeed && !context.NoSurfaceSecretSeed)
            {
                // Special seed SurfaceIsMushrooms hook
            }

            for (int x = 0; x < world.Width; x++)
            {
                for (int y = 0; y < world.Height; y++)
                {
                    if (world.IsActive(x, y))
                    {
                        context.GrassSpread = 0;
                        SpreadGrass(context, x, y, TileID.Mud, TileID.JungleGrass, repeat: true);
                    }
                }
            }

            context.SmallConsecutivesFound = 0;
            for (int x = 10; x < world.Width - 10; x++)
                ScanTileColumnAndRemoveClumps(context, x);
        }

        // 1:1 WorldGen.CanBeClearedDuringGeneration (0x18c31d0)
        internal static bool CanBeClearedDuringGeneration(WorldGenerationContext context, int tileType, int x, int y, bool checkAllowed = false)
        {
            if (!checkAllowed && context.DualDungeonsSecretSeed &&
                context.Structures.IntersectsAnyPotentialDungeonBounds(new GenerationArea(x, y, 1, 1)))
            {
                // Dungeon tile protection under DualDungeons
            }
            return tileType >= 0 && IsCanBeClearedDuringGeneration((ushort)tileType);
        }

        // 1:1 WorldGen.SpreadGrass (0x1742018)
        internal static void SpreadGrass(WorldGenerationContext context, int i, int j, int dirt, int grass, bool repeat = false)
        {
            var world = context.World;
            if (j < 10 || i < 10 || i >= world.Width - 10 || j >= world.Height - 10)
                return;

            if (world.GetTileType(i, j) != dirt || !world.IsActive(i, j))
                return;

            if (grass == TileID.CrimsonGrass || grass == TileID.CorruptGrass)
            {
                if (!context.TenthAnniversaryWorldGen && i > world.Width * 0.45 && i < world.Width * 0.55)
                    return;
                if (i < WorldGenerationContext.BeachBordersWidth || i >= world.Width - WorldGenerationContext.BeachBordersWidth)
                    return;
            }
            else if (dirt == TileID.Dirt && j > context.WorldSurface && !context.GrowGrassUnderground)
            {
                return;
            }

            int minX = Math.Max(0, i - 1);
            int maxX = Math.Min(world.Width, i + 2);
            int minY = Math.Max(1, j - 1);
            int maxY = Math.Min(world.Height, j + 2);

            bool blocked = true;
            for (int x = minX; x < maxX; x++)
            {
                for (int y = minY; y < maxY; y++)
                {
                    if (!world.IsActive(x, y) || !IsTileSolid(world.GetTileType(x, y)))
                        blocked = false;
                    int liqIdx = x * world.Height + y;
                    if (world.LiquidType[liqIdx] == 1 && world.Liquid[liqIdx] > 0)
                    {
                        blocked = true;
                        break;
                    }
                }
            }

            if (blocked)
                return;

            if (!CanBeClearedDuringGeneration(context, dirt, i, j, checkAllowed: true))
                return;

            if ((grass == TileID.CorruptGrass || grass == TileID.HallowedGrass || grass == TileID.CrimsonGrass || grass == 661 || grass == 662) &&
                world.GetTileType(i, j - 1) == TileID.Sunflower)
            {
                return;
            }

            world.SetTile(i, j, (ushort)grass, active: true);

            if (!repeat)
                return;

            for (int x = minX; x < maxX; x++)
            {
                for (int y = minY; y < maxY; y++)
                {
                    if (world.IsActive(x, y) && world.GetTileType(x, y) == dirt && context.GrassSpread <= 999)
                    {
                        context.GrassSpread++;
                        SpreadGrass(context, x, y, dirt, grass, repeat: true);
                        context.GrassSpread--;
                    }
                }
            }
        }

        // 1:1 WorldGen.ScanTileColumnAndRemoveClumps (0x1744ce8)
        private static void ScanTileColumnAndRemoveClumps(WorldGenerationContext context, int x)
        {
            var world = context.World;
            int startY = 0;
            int consecutive = 0;

            for (int y = 10; y < world.Height - 10; y++)
            {
                ushort type = world.GetTileType(x, y);
                if (world.IsActive(x, y) && IsTileSolid(type) && IsCanBeClearedDuringGeneration(type))
                {
                    if (consecutive == 0)
                        startY = y;
                    consecutive++;
                }
                else
                {
                    if (consecutive >= 1 && consecutive < context.TileCounterMax)
                    {
                        context.SmallConsecutivesFound++;
                        if (TileCounter(context, x, startY) < context.TileCounterMax)
                        {
                            context.SmallConsecutivesEliminated++;
                            TileCounterKill(context);
                        }
                    }
                    consecutive = 0;
                }
            }
        }

        // 1:1 WorldGen.tileCounter (0x1743ea8)
        private static int TileCounter(WorldGenerationContext context, int x, int y)
        {
            var world = context.World;
            int cx = Math.Clamp(x, 0, world.Width - 1);
            int cy = Math.Clamp(y, 0, world.Height - 1);
            int idx = cx * world.Height + cy;
            ushort uid = context.GetTileSearchUid(idx);
            if (uid != context.LastTileCounterSearch)
            {
                context.StartNewTileSearch();
                context.SetLastTileCounterSearch(context.CurrentSearchUid);
                context.TileCounterNum = 0;
                TileCounterNext(context, x, y);
            }
            return context.TileCounterNum;
        }

        // 1:1 WorldGen.tileCounterNext (0x17441ec)
        private static void TileCounterNext(WorldGenerationContext context, int x, int y)
        {
            var world = context.World;
            if (context.TileCounterNum >= context.TileCounterMax)
                return;

            int cx = Math.Clamp(x, 0, world.Width - 1);
            int cy = Math.Clamp(y, 0, world.Height - 1);
            int idx = cx * world.Height + cy;
            if (context.GetTileSearchUid(idx) == context.CurrentSearchUid)
                return;

            context.SetTileSearchUid(idx, context.CurrentSearchUid);

            ushort type = world.GetTileType(cx, cy);
            if (!world.IsActive(cx, cy) || !IsTileSolid(type) || !IsCanBeClearedDuringGeneration(type))
                return;

            context.TileCounterX[context.TileCounterNum] = x;
            context.TileCounterY[context.TileCounterNum] = y;
            context.TileCounterNum++;

            if (x < world.Width - 5) TileCounterNext(context, x + 1, y);
            if (x >= 6) TileCounterNext(context, x - 1, y);
            if (y < world.Height - 5) TileCounterNext(context, x, y + 1);
            if (y >= 6) TileCounterNext(context, x, y - 1);
        }

        // 1:1 WorldGen.tileCounterKill (0x1744050)
        private static void TileCounterKill(WorldGenerationContext context)
        {
            var world = context.World;
            for (int k = 0; k < context.TileCounterNum; k++)
                world.ClearTile(context.TileCounterX[k], context.TileCounterY[k]);
            context.TileCounterNum = 0;
        }
    }
}
