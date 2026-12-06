using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private enum DungeonEntranceStyle { Classic, Dome, Tower }

        private static (int X, int Y) GenerateDungeonEntrance(WorldGenerationContext context, DungeonRuntimeData data,
            ushort brick, ushort wall, int shaftX, int shaftY, int seed, DungeonAccessPath access)
        {
            var settings = access == null ? null : data.GenVars.PreGenDungeonEntranceSettings;
            var style = settings?.EntranceType switch
            {
                1 => DungeonEntranceStyle.Dome,
                2 => DungeonEntranceStyle.Tower,
                _ => DungeonEntranceStyle.Classic
            };
            seed = settings?.RandomSeed ?? seed;
            if (style == DungeonEntranceStyle.Classic)
                return GenerateLegacyEntrance(context, data, brick, wall, shaftX, shaftY, seed, access);

            var random = new GenerationRandom(seed);
            bool domed = style == DungeonEntranceStyle.Dome;
            int halfWidth = domed ? random.Next(21, 27) : random.Next(15, 19);
            var world = context.World;
            int center = Math.Clamp(shaftX, halfWidth + 12, world.Width - halfWidth - 13);
            int floor = FindDungeonSurfaceY(context, center);
            int direction = center <= world.Width / 2 ? 1 : -1;
            if (context.GetGoodWorldGen) direction = -direction;
            int left = center - halfWidth;
            int right = center + halfWidth;
            int roof = Math.Max(8, floor - (domed ? random.Next(24, 30) : random.Next(42, 52)));

            // Each entrance builds its own shell and interior around the surface landing.
            ClearDungeonEntranceSite(context, left, right, roof, floor);
            ushort glass = data.GenVars.WindowGlassWallType;
            int windowVariant = random.Next(3); // 0 = Regular, 1 = Skeletron Mosaic, 2 = Moon Lord Mosaic
            if (domed)
                BuildDomedDungeonHall(world, center, halfWidth, roof, floor, brick, wall, glass, windowVariant);
            else
                BuildDungeonTower(world, center, halfWidth, roof, floor, -direction, brick, wall, glass, windowVariant);

            for (int x = left; x <= right; x++)
            for (int y = floor; y < floor + 4 && world.InWorld(x, y, 4); y++)
            {
                if (y > floor && IsOpenDungeonTile(world, x, y)) continue;
                world.SetTile(x, y, brick);
                world.Liquid[world.Index(x, y)] = 0;
            }

            int edge = direction > 0 ? right : left;
            BuildDungeonEntrancePortal(world, access, brick, wall, edge, floor, direction, style);
            BuildDungeonSurfaceApproach(context, data, access, brick, edge, floor, direction);

            // A rear stairwell leaves the landing clear for the Old Man and the later entrance encounter.
            int stairX = center - direction * (halfWidth - 6);
            int joinY = Math.Clamp(Math.Max(floor + 9, shaftY + 5), floor + 5, world.Height - 10);
            LinkDungeonEntranceStairwell(world, data, access, stairX, shaftX, floor, joinY, wall);
            if (direction > 0)
                access.PreserveEntranceFloor(world, stairX + 3, right, floor);
            else
                access.PreserveEntranceFloor(world, left, stairX - 3, floor);
            int portal = edge - direction;
            int stepStart = Math.Min(stairX - 1, portal);
            int stepEnd = Math.Max(stairX, portal);
            for (int x = stepStart; x <= stepEnd; x++)
                access.AddStep(world, x, floor - 1);

            world.DungeonX = center;
            world.DungeonY = floor - 1;
            PlaceDungeonEntranceLamp(world, center - 4 * direction, floor, data.GenVars.DungeonColor);
            PlaceDungeonEntranceLamp(world, center + 4 * direction, floor, data.GenVars.DungeonColor);
            PlaceDungeonEntranceLamp(world, edge - 6 * direction, floor, data.GenVars.DungeonColor);
            data.DungeonBounds.UpdateBounds(Math.Min(left, shaftX - 2), roof - 2,
                Math.Max(right, shaftX + 2), joinY + 1);
            return (shaftX, joinY);
        }

        private static void BuildDungeonEntrancePortal(WorldMap world, DungeonAccessPath access, ushort brick, ushort wall,
            int edge, int floor, int direction, DungeonEntranceStyle style)
        {
            int color = DungeonFurnitureColor(wall);
            ushort trimWall = color switch
            {
                1 => WallID.GreenDungeonSlabUnsafe,
                2 => WallID.PinkDungeonSlabUnsafe,
                _ => WallID.BlueDungeonSlabUnsafe
            };
            int openingHeight = style == DungeonEntranceStyle.Tower ? 6 : 5;
            int lintelY = floor - openingHeight - 1;
            bool hasDoor = style != DungeonEntranceStyle.Classic;

            for (int inset = 0; inset <= 3; inset++)
            {
                int x = edge - inset * direction;
                // The cap projects past the inner throat, with a raised shoulder on the dome.
                if (inset < 3)
                {
                    world.SetTile(x, lintelY, brick);
                    if (style != DungeonEntranceStyle.Dome || inset == 1)
                        world.SetTile(x, lintelY - 1, brick);
                }
                for (int y = lintelY + 1; y < floor; y++)
                {
                    ClearDungeonEntranceTile(world, x, y, inset == 0 ? (ushort)0 : inset == 3 ? wall : trimWall);
                    if (hasDoor && inset == 1 && y <= floor - 4)
                        world.SetTile(x, y, brick);
                }
            }

            access?.AddExteriorColumn(world, edge, lintelY + 1, floor);
            if (hasDoor)
            {
                // Swing into the hall so the whole outside landing stays clear.
                int left = Math.Min(edge - direction, edge - 2 * direction);
                PlaceMultiTile(world, left, floor - 3, TileID.OpenDoor, 2, 3,
                    direction > 0 ? 36 : 0, DungeonDoorFrameY(color));
            }
        }

        private static void PlaceDungeonEntranceLamp(WorldMap world, int x, int floor, int color)
        {
            if (IsDungeonBrickFloor(world, x, floor, 1) && IsDungeonAreaClear(world, x, floor - 3, 1, 3, requireDungeonWall: true))
                PlaceDungeonFurniture(world, x, floor - 3, TileID.Lamps, 1, 3, color);
        }

        private static void ClearDungeonEntranceSite(WorldGenerationContext context, int left, int right, int roof, int floor)
        {
            var world = context.World;
            for (int x = left - 2; x <= right + 2; x++)
            {
                int top = Math.Max(4, Math.Min(roof - 3, FindDungeonSurfaceY(context, x) - 4));
                for (int y = top; y < floor; y++)
                    ClearDungeonEntranceTile(world, x, y, 0);
            }
        }

        private static void BuildDungeonTower(WorldMap world, int center, int radius, int roof, int floor, int stairSide,
            ushort brick, ushort wall, ushort glass, int windowVariant)
        {
            const int shell = 3;
            int left = center - radius;
            int right = center + radius;
            int mosaicCenterY = (roof + shell + floor - 8) / 2;
            for (int y = roof; y < floor; y++)
            for (int x = left; x <= right; x++)
            {
                int offset = Math.Abs(x - center);
                if (y < roof + shell || offset > radius - shell)
                    world.SetTile(x, y, brick);
                else
                {
                    ushort mosaic = ResolveDungeonWindowMosaic(x - center, y - mosaicCenterY, floor - y, radius, wall, glass, windowVariant, isDome: false);
                    world.SetWall(x, y, mosaic);
                }
            }

            for (int x = left - 1; x <= right + 1; x++)
            {
                world.SetTile(x, roof, brick);
                if ((x - left + 1) % 5 < 3)
                    world.SetTile(x, roof - 1, brick);
            }

            short platformFrame = DungeonPlatformFrameY(DungeonFurnitureColor(wall));
            for (int y = floor - 4; y > roof + 5; y -= 4)
            {
                bool balcony = y <= floor - 12 && (floor - y) % 8 == 4;
                int length = balcony ? radius + 3 : 5;
                for (int dx = 0; dx < length; dx++)
                {
                    int x = center + (radius - shell - dx) * stairSide;
                    world.SetTile(x, y, TileID.Platforms, frameY: platformFrame);
                    if (balcony && world.GetWallType(x, y - 1) == wall)
                        world.SetWall(x, y - 1, WallID.WroughtIronFence);
                }
            }
        }

        private static void BuildDomedDungeonHall(WorldMap world, int center, int radius, int roof, int floor,
            ushort brick, ushort wall, ushort glass, int windowVariant)
        {
            int spring = floor - 10;
            int mosaicCenterY = floor - 13;
            for (int y = roof; y < floor; y++)
            {
                int span = GetDungeonDomeSpan(y, roof, spring, radius);
                int inside = Math.Min(span - 3, GetDungeonDomeSpan(y - 3, roof, spring, radius));
                for (int dx = -span; dx <= span; dx++)
                {
                    int offset = Math.Abs(dx);
                    int x = center + dx;
                    if (offset > inside)
                    {
                        world.SetTile(x, y, brick);
                        continue;
                    }

                    ushort mosaic = ResolveDungeonWindowMosaic(dx, y - mosaicCenterY, floor - y, radius, wall, glass, windowVariant, isDome: true);
                    world.SetWall(x, y, mosaic);
                }
            }
        }

        private static ushort ResolveDungeonWindowMosaic(int dx, int dy, int windowHeight, int radius,
            ushort wall, ushort glass, int windowVariant, bool isDome)
        {
            int ax = Math.Abs(dx);
            if (windowVariant == 1)
            {
                // Skeletron stained-glass mosaic: central skull with dark eye sockets & jaw teeth, plus flanking bony hands.
                bool inSkull = (ax <= 3 && dy >= -4 && dy <= 1) || (ax <= 2 && dy >= 2 && dy <= 3);
                if (inSkull)
                {
                    bool eye = (ax == 2 || ax == 1) && dy == -2;
                    bool nose = ax == 0 && dy == 0;
                    bool toothGap = dy == 3 && (ax == 1);
                    return (eye || nose || toothGap) ? wall : WallID.YellowStainedGlass;
                }
                int handX = isDome ? 8 : Math.Max(6, radius / 2 + 1);
                if (Math.Abs(ax - handX) <= 1 && dy >= -1 && dy <= 3 && !(dy == -1 && ax == handX))
                    return glass;
                return wall;
            }

            if (windowVariant == 2)
            {
                // Moon Lord stained-glass mosaic: forehead eye + flanking eyes, plus 4 Celestial Pillar bands in Dome halls.
                if (ax <= 1 && dy >= -6 && dy <= -3)
                    return (ax == 0 && dy == -5) ? WallID.YellowStainedGlass : WallID.BlueStainedGlass;
                if (ax >= 3 && ax <= 5 && dy >= -2 && dy <= 0)
                    return (ax == 4 && dy == -1) ? WallID.YellowStainedGlass : WallID.BlueStainedGlass;
                if (isDome && dy >= 2 && dy <= 6)
                {
                    if (dx is >= -11 and <= -9) return WallID.OrangeStainedGlass;  // Solar
                    if (dx is >= -6 and <= -4) return WallID.GreenStainedGlass;    // Vortex
                    if (dx is >= 4 and <= 6) return WallID.PurpleStainedGlass;     // Nebula
                    if (dx is >= 9 and <= 11) return WallID.BlueStainedGlass;      // Stardust
                }
                return wall;
            }

            // Regular stained-glass lancet windows
            if (isDome)
            {
                bool window = ax <= 1 && windowHeight is >= 8 and <= 17 ||
                    Math.Abs(ax - radius / 2) <= 1 && windowHeight is >= 8 and <= 13;
                return window ? glass : wall;
            }
            else
            {
                bool window = windowHeight > 11 && windowHeight % 11 is >= 3 and <= 7 &&
                    Math.Abs(ax - radius / 2) <= 1;
                return window ? glass : wall;
            }
        }

        private static int GetDungeonDomeSpan(int y, int roof, int spring, int radius)
        {
            if (y < roof) return -1;
            if (y >= spring) return radius;
            double rise = (spring - y) / (double)(spring - roof);
            return Math.Max(2, (int)Math.Round(radius * Math.Sqrt(1.0 - rise * rise)));
        }

        private static void LinkDungeonEntranceStairwell(WorldMap world, DungeonRuntimeData data, DungeonAccessPath access,
            int stairX, int shaftX, int floor, int joinY, ushort wall)
        {
            int stairwellHeight = joinY - floor;
            for (int y = floor; y <= joinY; y++)
            {
                for (int x = stairX - 2; x <= stairX + 2; x++)
                    ClearDungeonEntranceTile(world, x, y, wall);
                access.AddStep(world, stairX - 1, y);
                if (stairwellHeight >= 18 && y == floor + stairwellHeight / 2)
                    data.PlatformSpots.Add((stairX, y));
            }

            for (int x = Math.Min(stairX, shaftX) - 1; x <= Math.Max(stairX, shaftX) + 1; x++)
            {
                for (int y = joinY - 3; y <= joinY; y++)
                    ClearDungeonEntranceTile(world, x, y, wall);
                access.AddStep(world, x, joinY);
                if (!world.IsActive(x, joinY + 1))
                    data.PlatformSpots.Add((x, joinY));
            }
        }

        private static void ClearDungeonEntranceTile(WorldMap world, int x, int y, ushort wall)
        {
            world.ClearTile(x, y);
            world.SetWall(x, y, wall);
            int index = world.Index(x, y);
            world.Liquid[index] = 0;
            world.LiquidType[index] = 0;
        }
    }
}
