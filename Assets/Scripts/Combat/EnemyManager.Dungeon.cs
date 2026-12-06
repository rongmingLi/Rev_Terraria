using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class EnemyManager
    {
        private static readonly int[] DungeonSkeletons =
        {
            NPCID.AngryBones, NPCID.AngryBonesBig, NPCID.AngryBonesBigMuscle, NPCID.AngryBonesBigHelmet
        };
        private readonly SceneMetrics _biomeKeyMetrics = new SceneMetrics();
        private Sprite _dungeonChainSprite;

        internal Sprite GetDungeonChainSprite() => _dungeonChainSprite != null ? _dungeonChainSprite :
            (_dungeonChainSprite = LoadSingleSprite("Chain", "Assets/Sprites/Projectile/Chain.png"));

        internal bool TrySummonSkeletron(Vector2 position, bool allowRemixDaytime = false)
        {
            if (_world == null || _player == null || _player.IsDead ||
                (_world.DayTime && !(_world.RemixWorld && allowRemixDaytime)) ||
                EnemyEntity.ActiveBoss != null)
                return false;

            var head = SpawnNpcById(NPCID.SkeletronHead, position);
            if (head == null) return false;

            for (int side = -1; side <= 1; side += 2)
            {
                var hand = SpawnNpcById(NPCID.SkeletronHand, position + new Vector2(side * -6f, -3f));
                if (hand == null) continue;
                hand.ParentPart = head;
                hand.ArmSide = side;
                head.CompanionParts.Add(hand);
            }
            SoundManager.PlayBossRoar();
            return true;
        }

        private bool UpdateDungeonGuardian()
        {
            int x = WorldMap.WorldToTileX(_player.Center.x);
            int y = WorldMap.WorldToTileY(_player.Center.y);
            if (!DungeonHabitat.IsIntruding(_world, x, y)) return false;
            if (EnemyEntity.ActiveBoss != null) return true;

            foreach (var enemy in EnemyEntity.ActiveEnemies)
                if (enemy != null && enemy.IsAlive && enemy.NpcId == NPCID.DungeonGuardian)
                    return true;

            float offset = x < _world.Width / 2 ? 32f : -32f;
            SpawnNpcById(NPCID.DungeonGuardian, _player.Center + new Vector2(offset, 5f));
            return true;
        }

        private bool TryHandleDungeonSpawn(int playerX, int playerY, bool forceNear)
        {
            if (!DungeonHabitat.IsUnderground(_world, playerX, playerY)) return false;
            if (!_world.DownedSkeletron)
            {
                UpdateDungeonGuardian();
                return true;
            }

            for (int attempt = 0; attempt < 20; attempt++)
            {
                int distance = forceNear ? Random.Range(8, 16) : Random.Range(17, 34);
                int x = playerX + distance * (Random.value < 0.5f ? -1 : 1);
                if (!DungeonHabitat.TryFindFloor(_world, x, playerY, 23, out int floorY) ||
                    floorY <= _world.SurfaceLayer)
                    continue;

                ushort wall = _world.GetWallType(x, floorY - 1);
                int npcId = _world.HardMode && _world.DownedPlantera
                    ? PickPostPlanteraEnemy(wall, x, floorY)
                    : PickDungeonEnemy(wall, x, floorY);
                Vector2 spawn = new Vector2(WorldMap.TileToWorldX(x), -floorY);
                if (npcId == NPCID.LibrarianSkeleton || npcId == NPCID.WaterBoltMimic)
                {
                    if (!TryFindDungeonBook(x, floorY, out var book, outsidePlayerRange: true)) continue;
                    spawn = book + Vector2.down * (npcId == NPCID.WaterBoltMimic ? 1.375f : 0.5f);
                }
                SpawnNpcById(npcId, spawn);
                return true;
            }

            return true;
        }

        private int PickDungeonEnemy(ushort wall, int x, int floorY)
        {
            int faction = GetDungeonWallFaction(wall);
            if (Random.Range(0, 35) == 0) return NPCID.DungeonSlime;

            int hazard = faction switch
            {
                1 when Random.Range(0, 3) == 0 => NPCID.SpikeBall,
                2 when Random.Range(0, 5) == 0 => NPCID.BlazingWheel,
                _ => 0
            };
            if (hazard > 0 && HasDungeonHazardSpawnSpace(x, floorY) &&
                !HasDungeonEnemyNearby(hazard, new Vector2(x + 0.5f, -floorY), 19f))
                return hazard;
            if (faction == 0 && Random.Range(0, 7) == 0) return NPCID.CursedSkull;
            if (Random.Range(0, 7) == 0) return NPCID.DarkCaster;
            bool mimic = Random.Range(0, 8) == 0;
            bool librarian = Random.Range(0, 10) == 0;
            if ((mimic || librarian) && TryFindDungeonBook(x, floorY, out var book, outsidePlayerRange: true))
            {
                if (mimic && !HasDungeonEnemyNearby(NPCID.WaterBoltMimic, book, 3f)) return NPCID.WaterBoltMimic;
                if (librarian) return NPCID.LibrarianSkeleton;
            }
            return DungeonSkeletons[Random.Range(0, DungeonSkeletons.Length)];
        }

        private bool HasDungeonHazardSpawnSpace(int x, int floorY)
        {
            for (int tx = x - 1; tx <= x + 1; tx++)
            for (int y = floorY - 3; y < floorY; y++)
                if (TileRules.IsSolid(_world, tx, y)) return false;
            return true;
        }

        private static bool HasDungeonEnemyNearby(int npcId, Vector2 position, float radius)
        {
            foreach (var enemy in EnemyEntity.ActiveEnemies)
                if (enemy != null && enemy.IsAlive && enemy.NpcId == npcId &&
                    Mathf.Abs(enemy.Center.x - position.x) <= radius &&
                    Mathf.Abs(enemy.Center.y - position.y) <= radius)
                    return true;
            return false;
        }

        internal bool TryFindDungeonBook(int x, int y, out Vector2 book, bool outsidePlayerRange = false)
        {
            book = default;
            float bestDistance = float.PositiveInfinity;
            for (int by = Mathf.Max(2, y - 16); by <= Mathf.Min(_world.Height - 3, y + 15); by++)
            for (int bx = Mathf.Max(2, x - 16); bx <= Mathf.Min(_world.Width - 3, x + 15); bx++)
            {
                if (!_world.IsActive(bx, by) || _world.GetTileType(bx, by) != TileID.Books ||
                    !DungeonHabitat.IsUnsafeWall(_world.GetWallType(bx, by)))
                    continue;
                var location = new Vector2(WorldMap.TileToWorldX(bx), WorldMap.TileToWorldY(by));
                if (outsidePlayerRange && (location - _player.Center).sqrMagnitude < 16f * 16f) continue;
                float distance = (bx - x) * (bx - x) + (by - y) * (by - y);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                book = location;
            }
            return bestDistance < float.PositiveInfinity;
        }

        private float GetDungeonSpawnIntervalMultiplier()
        {
            int x = WorldMap.WorldToTileX(_player.Center.x);
            int y = WorldMap.WorldToTileY(_player.Center.y);
            if (!DungeonHabitat.IsUnderground(_world, x, y)) return 1f;
            float depthMultiplier = y < _world.RockLayer ? 0.5f : 0.3f;
            _biomeKeyMetrics.Evaluate(_world, x, y);
            return _player.HasBuff(BuffID.WaterCandle) || _biomeKeyMetrics.WaterCandleCount > 0
                ? depthMultiplier * 0.75f : depthMultiplier;
        }

        internal void OnDungeonLoot(int npcId, int maxLife, float coinValue, int baseDamage, Vector2 position)
        {
            if (_worldCtrl == null || _world == null || _player == null) return;
            if (npcId == NPCID.DungeonSpirit)
            {
                _worldCtrl.SpawnDrop(ItemID.Ectoplasm, Random.Range(1, 3), position);
                return;
            }
            if (coinValue <= 0f) return;

            int x = WorldMap.WorldToTileX(position.x);
            int y = WorldMap.WorldToTileY(position.y);
            int playerX = WorldMap.WorldToTileX(_player.Center.x);
            int playerY = WorldMap.WorldToTileY(_player.Center.y);
            if (_world.DownedSkeletron && npcId != NPCID.DungeonSlime &&
                DungeonHabitat.IsUnderground(_world, x, y) && Random.Range(0, 65) == 0)
                _worldCtrl.SpawnDrop(ItemID.GoldenKey, 1, position);

            if (!_world.HardMode) return;
            if (_world.DownedPlantera && maxLife > 100 && baseDamage < 255 &&
                DungeonHabitat.IsUnderground(_world, x, y) && DungeonHabitat.IsUnderground(_world, playerX, playerY) &&
                Random.Range(0, _world.GameMode is 1 or 2 ? 9 : 13) == 0)
                SpawnNpcById(NPCID.DungeonSpirit, position);

            int keyRoll = Random.Range(0, 2500);
            if (keyRoll >= 6) return;
            _biomeKeyMetrics.Evaluate(_world, playerX, playerY);
            int key = keyRoll switch
            {
                0 when _biomeKeyMetrics.ZoneJungle => ItemID.JungleKey,
                1 when _biomeKeyMetrics.ZoneCorrupt => ItemID.CorruptionKey,
                2 when _biomeKeyMetrics.ZoneCrimson => ItemID.CrimsonKey,
                3 when _biomeKeyMetrics.ZoneHallow => ItemID.HallowedKey,
                4 when _biomeKeyMetrics.ZoneSnow => ItemID.FrozenKey,
                5 when _biomeKeyMetrics.ZoneDesert => ItemID.DungeonDesertKey,
                _ => 0
            };
            if (key > 0) _worldCtrl.SpawnDrop(key, 1, position);
        }

        private static int GetDungeonWallFaction(ushort wall) => wall switch
        {
            WallID.BlueDungeonSlabUnsafe or WallID.GreenDungeonSlabUnsafe or WallID.PinkDungeonSlabUnsafe => 1,
            WallID.BlueDungeonTileUnsafe or WallID.GreenDungeonTileUnsafe or WallID.PinkDungeonTileUnsafe => 2,
            _ => 0
        };

        private int PickPostPlanteraEnemy(ushort wall, int x, int floorY)
        {
            int roll = Random.Range(0, 20);
            if (roll == 0) return NPCID.BoneLee;
            if (roll == 1) return NPCID.GiantCursedSkull;
            if (roll < 4) return PickDungeonEnemy(wall, x, floorY);

            int faction = Random.Range(0, 7) == 0 ? Random.Range(0, 3) : GetDungeonWallFaction(wall);
            if (faction == 1)
            {
                if (roll == 4) return NPCID.SkeletonSniper;
                if (roll < 8) return NPCID.RaggedCaster;
                return Random.Range(NPCID.RustyArmoredBonesAxe, NPCID.RustyArmoredBonesSwordNoArmor + 1);
            }
            if (faction == 2)
            {
                if (roll == 4) return NPCID.TacticalSkeleton;
                if (roll < 8) return Random.value < 0.5f ? NPCID.DiabolistRed : NPCID.DiabolistWhite;
                return Random.Range(NPCID.HellArmoredBones, NPCID.HellArmoredBonesSword + 1);
            }

            if (roll == 4) return NPCID.Paladin;
            if (roll == 5) return NPCID.SkeletonCommando;
            if (roll < 8) return Random.value < 0.5f ? NPCID.Necromancer : NPCID.NecromancerArmored;
            return Random.Range(NPCID.BlueArmoredBones, NPCID.BlueArmoredBonesSword + 1);
        }
    }
}
