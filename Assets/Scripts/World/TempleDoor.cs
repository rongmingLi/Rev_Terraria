using TerrariaMod.ID;
using TerrariaMod.Player;

namespace TerrariaMod.World
{
    internal static class TempleDoor
    {
        internal const int LockedStyle = 11;
        internal const int UnlockedStyle = 12;
        internal const int StyleHeight = 54;

        internal static bool IsLocked(WorldMap world, int x, int y) =>
            world.IsActive(x, y) && world.GetTileType(x, y) == TileID.ClosedDoor &&
            world.FrameY[world.Index(x, y)] / StyleHeight == LockedStyle;

        internal static bool TryUnlock(WorldMap world, int x, int top, InventoryModel inventory)
        {
            for (int row = 0; row < 3; row++)
            {
                int y = top + row;
                if (!IsLocked(world, x, y) || world.FrameY[world.Index(x, y)] != LockedStyle * StyleHeight + row * 18)
                    return false;
            }

            if (inventory?.ConsumeItem(ItemID.TempleKey, 1) != true) return false;
            for (int row = 0; row < 3; row++)
                world.SetTile(x, top + row, TileID.ClosedDoor, frameY: (short)(UnlockedStyle * StyleHeight + row * 18));
            return true;
        }
    }
}
