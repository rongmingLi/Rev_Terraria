using TerrariaMod.ID;

namespace TerrariaMod.World
{
    internal static class TempleEncounter
    {
        internal static bool CanGrowBulbs(WorldMap world) => world.HardMode &&
            world.MechanicalBosses.Destroyer && world.MechanicalBosses.Twins && world.MechanicalBosses.SkeletronPrime;

        internal static bool TryGrowBulb(WorldMap world, int x, int floorY)
        {
            if (!CanGrowBulbs(world) || floorY <= world.RockLayer || !world.InWorld(x, floorY, 4)) return false;
            int top = floorY - 2;
            for (int column = x; column <= x + 1; column++)
            {
                if (!world.IsActive(column, floorY) || world.GetTileType(column, floorY) != TileID.JungleGrass ||
                    world.IsHalfBrick(column, floorY) || world.GetSlope(column, floorY) != 0) return false;
                for (int y = top; y < floorY; y++)
                    if (world.IsActive(column, y) || world.Liquid[world.Index(column, y)] > 0 ||
                        world.GetWallType(column, y) == WallID.LihzahrdBrickUnsafe) return false;
            }

            // Keep separate bulbs far enough apart to leave space for the encounter.
            for (int bx = System.Math.Max(0, x - 36); bx <= System.Math.Min(world.Width - 1, x + 36); bx++)
                for (int by = System.Math.Max(0, top - 24); by <= System.Math.Min(world.Height - 1, top + 24); by++)
                    if (world.IsActive(bx, by) && world.GetTileType(bx, by) == TileID.PlanteraBulb) return false;

            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                    world.SetTile(x + dx, top + dy, TileID.PlanteraBulb, frameX: (short)(dx * 18), frameY: (short)(dy * 18));
            return true;
        }

        internal static bool TryFindBulbOrigin(WorldMap world, int x, int y, out int left, out int top)
        {
            int index = world.Index(x, y);
            left = x - world.FrameX[index] / 18 % 2;
            top = y - world.FrameY[index] / 18 % 2;
            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                    if (!world.IsActive(left + dx, top + dy) || world.GetTileType(left + dx, top + dy) != TileID.PlanteraBulb)
                        return false;
            return true;
        }
    }
}
