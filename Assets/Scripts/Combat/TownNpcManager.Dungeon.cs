using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class TownNpcManager
    {
        private TownNpcEntity _oldMan;
        private TownNpcEntity _boundMechanic;
        private EnemyManager _dungeonEnemyManager;

        private void OnClothierKilled(TownNpcEntity npc)
        {
            _hud?.AddVanillaMessage(VanillaLocalization.FormatDeathMessage(npc.NpcName, PlayerDeathReason.Generic()),
                VanillaChatColors.Death);
            _dungeonEnemyManager?.TrySummonSkeletron(npc.Center, allowRemixDaytime: true);
        }

        private void InitializeDungeonNpcs()
        {
            _oldMan = null;
            _boundMechanic = null;
            SpawnOldMan();
        }

        private void SpawnOldMan()
        {
            if (_world == null || _world.DownedSkeletron || _oldMan != null ||
                !_world.InWorld(_world.DungeonX, _world.DungeonY, 5))
                return;

            for (int offset = 0; offset <= 16; offset++)
            {
                int x = _world.DungeonX + ((offset & 1) == 0 ? offset / 2 : -(offset + 1) / 2);
                if (!DungeonHabitat.TryFindFloor(_world, x, _world.DungeonY + 1, 10, out int floorY))
                    continue;
                _oldMan = SpawnDungeonNpc(NPCID.OldMan, x, floorY);
                return;
            }
        }

        private void UpdateDungeonNpcs(bool isDay)
        {
            if (isDay && _world.Time >= 7200 && EnemyEntity.ActiveBoss == null) SpawnOldMan();
            if (_player.IsDead || !_world.DownedSkeletron || _world.SavedMechanic) return;
            int x = WorldMap.WorldToTileX(_player.Center.x);
            int y = WorldMap.WorldToTileY(_player.Center.y);
            if (_boundMechanic != null)
            {
                if ((_boundMechanic.Center - _player.Center).sqrMagnitude <= 100f * 100f) return;
                RemoveDungeonNpc(_boundMechanic);
                _boundMechanic = null;
            }

            if (!DungeonHabitat.IsUnderground(_world, x, y) || Random.Range(0, 6) != 0) return;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                int distance = Random.Range(12, 27) * (Random.value < 0.5f ? -1 : 1);
                int spawnX = x + distance;
                if (!DungeonHabitat.TryFindFloor(_world, spawnX, y, 16, out int floorY) ||
                    floorY <= _world.SurfaceLayer)
                    continue;

                _boundMechanic = SpawnDungeonNpc(NPCID.BoundMechanic, spawnX, floorY);
                return;
            }
        }

        internal bool TryDungeonNpcAction(TownNpcEntity npc, EnemyManager enemies)
        {
            if (_world == null || _player == null || _player.IsDead || npc == null ||
                !npc.isActiveAndEnabled || (npc.Center - _player.Center).sqrMagnitude > 5.5f * 5.5f)
                return false;

            if (npc == _oldMan && !_world.DownedSkeletron && npc.CanBreakDungeonCurse)
            {
                if (enemies?.TrySummonSkeletron((Vector2)npc.transform.position + Vector2.up * 2f) != true)
                    return false;
                RemoveDungeonNpc(npc);
                _oldMan = null;
                return true;
            }

            if (npc == _boundMechanic && !_world.SavedMechanic)
            {
                var freed = SpawnTownNpc(NPCID.Mechanic, 0, null, announce: false);
                freed.transform.position = npc.transform.position;
                _world.SavedMechanic = true;
                _hud?.AddVanillaMessage("机械师获救了！", VanillaChatColors.NpcArrival);
                RemoveDungeonNpc(npc);
                _boundMechanic = null;
                return true;
            }
            return false;
        }

        private TownNpcEntity SpawnDungeonNpc(int npcId, int x, int floorY)
        {
            var npc = SpawnTownNpc(npcId, 0, null, announce: false);
            npc.transform.position = new Vector3(WorldMap.TileToWorldX(x), -floorY, -0.08f);
            return npc;
        }

        private void RemoveDungeonNpc(TownNpcEntity npc)
        {
            npc.gameObject.SetActive(false);
            Destroy(npc.gameObject);
        }
    }
}
