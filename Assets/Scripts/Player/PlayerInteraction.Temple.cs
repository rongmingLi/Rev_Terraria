using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerInteraction
    {
        private void TryActivateJungleBulb(int x, int y)
        {
            if (!TempleEncounter.CanGrowBulbs(_world) || !TempleEncounter.TryFindBulbOrigin(_world, x, y, out int left, out int top))
                return;
            if (_enemyMgr?.TrySummonBoss(NPCID.Plantera) != true) return;

            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                    _world.ClearTile(left + dx, top + dy);
            _worldCtrl.NotifyLightingChangedAround(left, top);
            SoundManager.PlayDig(false);
        }

        private bool TryActivateTempleAltar(int x, int y)
        {
            int index = _world.Index(x, y);
            int left = x - (_world.FrameX[index] / 18) % 3;
            int top = y - (_world.FrameY[index] / 18) % 2;
            Vector2 spawn = new Vector2(WorldMap.TileToWorldX(left + 1), -top + 1.5f);
            return _enemyMgr?.TrySummonTempleGuardian(spawn, _inventory) == true;
        }
    }
}
