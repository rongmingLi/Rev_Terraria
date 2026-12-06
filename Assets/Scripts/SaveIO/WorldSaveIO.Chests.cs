using System.Collections.Generic;
using System.IO;
using TerrariaMod.World;

namespace TerrariaMod.SaveIO
{
    public static partial class WorldSaveIO
    {
        private static void LoadWorldChests(BinaryReader reader, WorldMap world)
        {
            world.Chests.Clear();
            short count = reader.ReadInt16();
            short maxItems = reader.ReadInt16();
            for (int i = 0; i < count; i++)
            {
                var chest = new WorldChest
                {
                    X = reader.ReadInt32(),
                    Y = reader.ReadInt32(),
                    Name = reader.ReadString() ?? string.Empty
                };
                for (int slot = 0; slot < maxItems; slot++)
                {
                    short stack = reader.ReadInt16();
                    if (stack > 0)
                    {
                        int netId = reader.ReadInt32();
                        byte prefix = reader.ReadByte();
                        if (slot < WorldChest.MaxSlots)
                            chest.Items[slot] = new TerrariaMod.Player.InventorySlot { itemId = netId, stack = stack, prefix = prefix };
                    }
                }
                world.Chests.Add(chest);
            }
        }

        private static List<WorldChest> GetSerializableChests(WorldMap world) =>
            world.Chests.FindAll(chest => HasSavedContainerTiles(world, chest));

        private static bool HasSavedContainerTiles(WorldMap world, WorldChest chest)
        {
            // SaveChests (0x1a20234) skips records without a live 2x2 container footprint of the same container tile type.
            if (chest == null || (uint)chest.X >= (uint)(world.Width - 1) ||
                (uint)chest.Y >= (uint)(world.Height - 1))
                return false;

            if (!world.IsActive(chest.X, chest.Y))
                return false;
            ushort baseType = world.GetTileType(chest.X, chest.Y);
            if (!TileRules.IsContainerTile(baseType))
                return false;

            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                {
                    int x = chest.X + dx, y = chest.Y + dy;
                    if (!world.IsActive(x, y) || world.GetTileType(x, y) != baseType)
                        return false;
                }
            return true;
        }

        private static void SaveWorldChests(BinaryWriter writer, IReadOnlyList<WorldChest> chests)
        {
            writer.Write((short)chests.Count);
            writer.Write((short)WorldChest.MaxSlots);
            for (int i = 0; i < chests.Count; i++)
            {
                var c = chests[i];
                writer.Write(c.X);
                writer.Write(c.Y);
                writer.Write(c.Name ?? string.Empty);
                for (int slot = 0; slot < WorldChest.MaxSlots; slot++)
                {
                    var item = c.Items[slot];
                    if (item.IsEmpty)
                    {
                        writer.Write((short)0);
                    }
                    else
                    {
                        writer.Write((short)item.stack);
                        writer.Write(item.itemId);
                        writer.Write(item.prefix);
                    }
                }
            }
        }
    }
}
