using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class EnemyManager
    {
        private static readonly int[] RitualCultistOffsets = { -9, -4, 4, 9 };
        private readonly List<EnemyEntity> _ritualCultists = new List<EnemyEntity>(4);
        private EnemyEntity _ritualTablet;
        private float _ritualRetryTime;
        internal bool DungeonRitualAngered { get; private set; }

        private void ResetDungeonRitual()
        {
            foreach (var cultist in _ritualCultists)
            {
                if (cultist != null) Destroy(cultist.gameObject);
            }
            if (_ritualTablet != null) Destroy(_ritualTablet.gameObject);
            _ritualCultists.Clear();
            _ritualTablet = null;
            DungeonRitualAngered = false;
        }

        private void UpdateDungeonRitual()
        {
            if (!_world.HardMode || !_world.DownedSkeletron || !_world.DownedGolem ||
                !_world.InWorld(_world.DungeonX, _world.DungeonY, 12))
                return;

            var entrance = new Vector2(WorldMap.TileToWorldX(_world.DungeonX), -_world.DungeonY);
            Vector2 delta = _player.Center - entrance;
            if (_ritualCultists.Count > 0)
            {
                if (_ritualTablet == null || _ritualCultists.Exists(cultist => cultist == null) ||
                    (DungeonRitualAngered && (_player.IsDead || delta.sqrMagnitude > 150f * 150f)))
                {
                    ResetDungeonRitual();
                    _ritualRetryTime = Time.time + 720f;
                }
                return;
            }

            var worldEvent = WorldEventManager.Instance;
            if (_player.IsDead || Time.time < _ritualRetryTime || EnemyEntity.ActiveBoss != null ||
                (worldEvent != null && (worldEvent.IsBloodMoon || worldEvent.IsGoblinArmy ||
                    worldEvent.IsSlimeRain || worldEvent.IsLunarEventActive)) ||
                (Mathf.Abs(delta.x) <= 72f && Mathf.Abs(delta.y) <= 40.5f))
                return;

            _ritualRetryTime = Time.time + 5f;
            TrySpawnDungeonRitual(entrance);
        }

        private void TrySpawnDungeonRitual(Vector2 entrance)
        {
            int tabletY = _world.DungeonY - 6;
            if (TileRules.IsSolid(_world, _world.DungeonX, tabletY) ||
                TileRules.IsSolid(_world, _world.DungeonX, tabletY + 1))
                return;

            var feet = new Vector2[RitualCultistOffsets.Length];
            for (int i = 0; i < feet.Length; i++)
            {
                if (!TryFindRitualCultistPosition(RitualCultistOffsets[i], out feet[i])) return;
            }

            _ritualTablet = SpawnNpcById(NPCID.CultistTablet, new Vector2(entrance.x, -tabletY));
            if (_ritualTablet == null) return;
            _ritualTablet.IsDungeonRitualParticipant = true;
            _ritualTablet.DontTakeDamage = true;
            for (int i = 0; i < feet.Length; i++)
            {
                int type = i == 0 || i == feet.Length - 1 ? NPCID.CultistArcherBlue : NPCID.CultistDevote;
                var cultist = SpawnNpcById(type, feet[i]);
                if (cultist == null)
                {
                    ResetDungeonRitual();
                    return;
                }
                cultist.IsDungeonRitualParticipant = true;
                _ritualCultists.Add(cultist);
            }
        }

        private bool TryFindRitualCultistPosition(int offset, out Vector2 feet)
        {
            feet = default;
            int direction = offset < 0 ? -1 : 1;
            int minimum = Mathf.Abs(offset) > 6 ? 6 : 2;
            for (int distance = Mathf.Abs(offset); distance >= minimum; distance--)
            {
                int x = _world.DungeonX + direction * distance;
                if (!DungeonHabitat.TryFindFloor(_world, x, _world.DungeonY + 1, 5, out int floorY)) continue;
                feet = new Vector2(WorldMap.TileToWorldX(x), -floorY);
                return true;
            }
            return false;
        }

        internal bool TrySummonTempleGuardian(Vector2 spawn, InventoryModel inventory)
        {
            if (_world == null || !_world.HardMode || !_world.DownedPlantera || _player == null ||
                _player.IsDead || EnemyEntity.ActiveBoss != null ||
                inventory?.ConsumeItem(ItemID.LihzahrdPowerCell, 1) != true)
                return false;

            SpawnNpcById(NPCID.Golem, spawn);
            SoundManager.PlayBossRoar();
            return true;
        }

        private bool TryHandleTempleSpawn(int x, int y, bool forceNear)
        {
            if (!_world.HardMode || !_world.DownedPlantera || _world.GetWallType(x, y) != WallID.LihzahrdBrickUnsafe)
                return false;

            for (int attempt = 0; attempt < 20; attempt++)
            {
                int distance = forceNear ? Random.Range(8, 13) : Random.Range(15, 28);
                int spawnX = x + distance * (Random.value < 0.5f ? -1 : 1);
                int spawnY = y + Random.Range(-12, 12);
                if (!_world.InWorld(spawnX, spawnY, 5) ||
                    _world.GetWallType(spawnX, spawnY - 1) != WallID.LihzahrdBrickUnsafe ||
                    !TileRules.IsSolid(_world, spawnX, spawnY) ||
                    TileRules.IsSolid(_world, spawnX, spawnY - 1) ||
                    TileRules.IsSolid(_world, spawnX, spawnY - 2) ||
                    TileRules.IsSolid(_world, spawnX, spawnY - 3) ||
                    _world.Liquid[_world.Index(spawnX, spawnY - 1)] > 32)
                    continue;

                int npc = Random.Range(0, 3) == 0 ? NPCID.FlyingSnake : NPCID.Lihzahrd;
                SpawnNpcById(npc, new Vector2(WorldMap.TileToWorldX(spawnX), -spawnY));
                return true;
            }
            return true;
        }

        internal void OnRitualCultistDamaged(EnemyEntity cultist)
        {
            if (_ritualCultists.Contains(cultist))
                DungeonRitualAngered = true;
        }

        internal void OnRitualCultistKilled(EnemyEntity cultist)
        {
            if (!_ritualCultists.Remove(cultist)) return;
            DungeonRitualAngered = true;
            if (_ritualCultists.Count > 0) return;

            Vector2 position = _ritualTablet != null ? _ritualTablet.Center : cultist.Center + Vector2.up * 5f;
            ResetDungeonRitual();
            _ritualRetryTime = Time.time + 720f;
            if (_player.IsDead || EnemyEntity.ActiveBoss != null) return;
            if (SpawnNpcById(NPCID.CultistBoss, position) != null)
                SoundManager.PlayBossRoar();
        }
    }
}
