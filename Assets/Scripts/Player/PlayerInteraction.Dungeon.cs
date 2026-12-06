using TerrariaMod.ID;
using TerrariaMod.World;

namespace TerrariaMod.Player
{
    public partial class PlayerInteraction
    {
        private bool TryUnlockDungeonChest(int x, int y, ushort tileType, int style)
        {
            int key = 0;
            int unlockedStyle = style;
            bool biomeChest = false;
            if (tileType == TileID.Containers)
            {
                switch (style)
                {
                    case 2:
                    case 36:
                    case 38:
                        key = ItemID.GoldenKey;
                        unlockedStyle = style - 1;
                        break;
                    case 23: key = ItemID.JungleKey; break;
                    case 24: key = ItemID.CorruptionKey; break;
                    case 25: key = ItemID.CrimsonKey; break;
                    case 26: key = ItemID.HallowedKey; break;
                    case 27: key = ItemID.FrozenKey; break;
                }
                biomeChest = style >= 23 && style <= 27;
                if (biomeChest) unlockedStyle = style - 5;
            }
            else if (tileType == TileID.Containers2 && style == 13)
            {
                key = ItemID.DungeonDesertKey;
                unlockedStyle = 12;
                biomeChest = true;
            }

            if (key == 0) return true;
            if (biomeChest && !_world.DownedPlantera)
            {
                ActionToast?.Invoke("击败世纪之花后才能开启这个宝箱。");
                return false;
            }

            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                    if (!_world.IsActive(x + dx, y + dy) || _world.GetTileType(x + dx, y + dy) != tileType)
                        return false;

            if (!_inventory.ConsumeItem(key, 1))
            {
                ActionToast?.Invoke(biomeChest ? "需要对应的生物群系钥匙。" : "需要金钥匙。");
                return false;
            }

            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                {
                    int index = _world.Index(x + dx, y + dy);
                    _world.FrameX[index] = (short)(unlockedStyle * 36 + dx * 18);
                    _world.MarkTileAndNeighborsDirty(x + dx, y + dy);
                }
            return true;
        }
    }
}
