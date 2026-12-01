using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.World;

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
    }
}
