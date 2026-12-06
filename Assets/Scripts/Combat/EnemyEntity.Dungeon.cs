using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class EnemyEntity
    {
        private bool IsDungeonCaster => _npcId is NPCID.DarkCaster
            or NPCID.RaggedCaster or NPCID.RaggedCasterOpenCoat
            or NPCID.Necromancer or NPCID.NecromancerArmored
            or NPCID.DiabolistRed or NPCID.DiabolistWhite;

        private Vector2 _librarianBookOrigin;
        private bool _librarianCharging;
        private int _librarianShots;

        private bool TryUpdateDungeonEnemyAI(float dt)
        {
            switch (_npcId)
            {
                case NPCID.LibrarianSkeleton:
                    UpdateDungeonLibrarian(dt);
                    CheckPlayerContact();
                    return true;
                case NPCID.WaterBoltMimic:
                    if (_hp < _maxHp || _bossState != 0)
                    {
                        _bossState = 1;
                        UpdateWaterBoltMimic(dt);
                        CheckPlayerContact();
                    }
                    return true;
                case NPCID.SpikeBall:
                    UpdateDungeonSpikeBall(dt);
                    CheckPlayerContact();
                    return true;
                case NPCID.BlazingWheel:
                    UpdateDungeonBlazingWheel(dt);
                    CheckPlayerContact();
                    return true;
                default:
                    return false;
            }
        }

        private bool TryGetNearbyBook(Vector2 origin, out Vector2 book)
        {
            book = default;
            return _manager != null && _manager.TryFindDungeonBook(
                WorldMap.WorldToTileX(origin.x), WorldMap.WorldToTileY(origin.y), out book);
        }

        private void UpdateDungeonLibrarian(float dt)
        {
            ApplyNpcGravity(dt);
            MoveWithTiles(dt, autoStep: false);
            if (_sr != null) _sr.flipX = _player.Center.x > Center.x;
            if (_bossState == 0)
            {
                _bossState = 1;
                _aiTimer = 2.5f;
            }
            if ((_aiTimer -= dt) > 0f) return;

            if (_librarianShots == 0)
            {
                if (TryGetNearbyBook(_player.Center, out var book))
                    transform.position = new Vector3(book.x, book.y - 0.5f, -0.08f);
                else
                    TryTeleportDungeonCaster();
                _librarianShots = 3;
            }

            if (!_librarianCharging)
            {
                _librarianBookOrigin = TryGetNearbyBook(Center, out var book) ? book : Center;
                _librarianCharging = true;
                _aiTimer = 1.67f;
                return;
            }

            Vector2 origin = _librarianBookOrigin + Vector2.up;
            Vector2 target = _player.Center - origin;
            _manager?.SpawnHostileProjectile(ProjectileID.LibrarianSkeletonBook, origin, target.normalized * 17f,
                GameDifficultyService.GetAttackDamage_ForProjectiles(26f, 52f, _difficulty));
            _librarianCharging = false;
            _librarianShots--;
            _aiTimer = _librarianShots == 0 ? 5.2f : 0.2f;
        }

        private void UpdateWaterBoltMimic(float dt)
        {
            UpdateFlyerAI(dt);
            if ((_aiTimer -= dt) > 0f) return;
            Vector2 direction = (_player.Center - Center).normalized;
            switch (Random.Range(0, 3))
            {
                case 0:
                    var sphere = _manager?.SpawnNpcById(NPCID.WaterSphere, Center);
                    if (sphere != null) sphere._vel = direction * 13f;
                    break;
                case 1: _vel = -direction * 15f; break;
                default: _vel = direction * 24f; break;
            }
            _aiTimer = 1.7f;
        }

        private bool TryTeleportDungeonCaster()
        {
            if (!IsDungeonCaster && _npcId != NPCID.LibrarianSkeleton) return false;

            int playerX = WorldMap.WorldToTileX(_player.Center.x);
            int playerY = WorldMap.WorldToTileY(_player.Center.y);
            for (int attempt = 0; attempt < 12; attempt++)
            {
                int x = playerX + Random.Range(7, 17) * (Random.value < 0.5f ? -1 : 1);
                if (!DungeonHabitat.TryFindFloor(_world, x, playerY, 16, out int y) ||
                    y <= _world.SurfaceLayer) continue;
                transform.position = new Vector3(WorldMap.TileToWorldX(x), -y, -0.08f);
                break;
            }
            return true;
        }

        private void FireCasterAttack(Vector2 direction)
        {
            if (_manager == null) return;
            if (_npcId == NPCID.DarkCaster)
            {
                var sphere = _manager.SpawnNpcById(NPCID.WaterSphere, Center);
                if (sphere != null) sphere._vel = direction * 13f;
                return;
            }

            int projectile = _npcId switch
            {
                NPCID.RaggedCaster or NPCID.RaggedCasterOpenCoat => ProjectileID.LostSoulHostile,
                NPCID.Necromancer or NPCID.NecromancerArmored => ProjectileID.ShadowBeamHostile,
                NPCID.DiabolistRed or NPCID.DiabolistWhite => ProjectileID.InfernoHostileBolt,
                _ => ProjectileID.EyeLaser
            };
            _manager.SpawnHostileProjectile(projectile, Center, direction * 13f, Mathf.Max(10, _damage));
        }

        private void UpdateDungeonRangedAttack(float dt)
        {
            if (_manager == null) return;
            int projectile = _npcId switch
            {
                NPCID.Paladin => ProjectileID.PaladinsHammerHostile,
                NPCID.SkeletonSniper => ProjectileID.SniperBullet,
                NPCID.TacticalSkeleton => ProjectileID.BulletDeadeye,
                NPCID.SkeletonCommando => ProjectileID.RocketSkeleton,
                _ => 0
            };
            if (projectile == 0) return;

            _aiTimer -= dt;
            Vector2 delta = _player.Center - Center;
            if (_aiTimer > 0f || delta.sqrMagnitude > 34f * 34f || !HasLineOfSight(Center, _player.Center)) return;
            _aiTimer = _npcId == NPCID.SkeletonSniper ? 3f : 1.8f;
            if (_npcId == NPCID.TacticalSkeleton)
            {
                for (int shot = -1; shot <= 1; shot++)
                    _manager.SpawnHostileProjectile(projectile, Center,
                        (Quaternion.Euler(0f, 0f, shot * 9f) * delta.normalized) * 22f, _damage);
            }
            else
            {
                float speed = _npcId == NPCID.SkeletonSniper ? 36f : 18f;
                _manager.SpawnHostileProjectile(projectile, Center, delta.normalized * speed, _damage);
            }
        }
    }
}
