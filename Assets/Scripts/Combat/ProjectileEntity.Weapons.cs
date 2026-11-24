using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class ProjectileEntity
    {
        public int BonusArmorPenetration { get; set; }
        public Vector2 TargetWorldPos { get; set; }
        public bool IsExplosiveStuck { get; private set; }

        private int _vilethornSegmentIndex;
        private bool _vilethornSpawnedNext;
        private float _crimsonRainTimer;
        private bool _crimsonCloudArrived;

        private int GetEffectiveArmorPenetration()
        {
            int pen = BonusArmorPenetration;
            if (_player != null)
                pen += _player.GetArmorPenetration(0);
            return pen;
        }

        private void InitializeExpandedWeaponDefaults(ProjectileDefinition def)
        {
            if (_aiStyle == 14) // Spiky Ball & Molotov Fire
            {
                _life = Mathf.Clamp(_life, 4f, 15f);
                _penetrate = _penetrate == 1 ? 6 : _penetrate;
                _usesGravity = true;
            }
            else if (_aiStyle == 18) // Demon Scythe
            {
                _life = 4.5f;
                _penetrate = 5;
                _usesGravity = false;
                if (_vel.sqrMagnitude > 0.01f)
                    _vel = _vel.normalized * 1.2f;
            }
            else if (_aiStyle == 4) // Vilethorn
            {
                _life = 0.65f;
                _penetrate = -1;
                _tileCollide = false;
                _usesGravity = false;
                _vel = Vector2.zero;
            }
            else if (_projId == ProjectileID.BloodCloudMoving || _projId == ProjectileID.BloodCloudRaining)
            {
                _life = 60f;
                _penetrate = -1;
                _tileCollide = false;
                _usesGravity = false;
                _crimsonCloudArrived = _projId == ProjectileID.BloodCloudRaining;
                if (_projId == ProjectileID.BloodCloudMoving && _player != null)
                    ReplaceExistingCrimsonCloud();
            }
            else if (_projId == ProjectileID.BloodRain || _projId == ProjectileID.StarVeilStar || _projId == ProjectileID.StarCloakStar)
            {
                _usesGravity = false;
                _tileCollide = _projId == ProjectileID.BloodRain;
            }
            else if (_projId == ProjectileID.Bee || _projId == ProjectileID.GiantBee || _projId == ProjectileID.BookOfSkullsSkull)
            {
                _usesGravity = false;
                _life = _projId == ProjectileID.BookOfSkullsSkull ? 4f : 5f;
                if (_projId == ProjectileID.BookOfSkullsSkull) _penetrate = 3;
            }
            else if (_projId == ProjectileID.MolotovCocktail)
            {
                _usesGravity = true;
                _life = 4f;
                _penetrate = 1;
            }
        }

        private void ReplaceExistingCrimsonCloud()
        {
            for (int i = ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                var p = ActiveProjectiles[i];
                if (p == null || ReferenceEquals(p, this) || p.Owner != _player) continue;
                if (p._projId == ProjectileID.BloodCloudMoving || p._projId == ProjectileID.BloodCloudRaining)
                    Destroy(p.gameObject);
            }
        }

        private bool TryStepExpandedWeaponAI(float dt, Vector3 cur, out bool simResult)
        {
            simResult = true;

            // Spear thrust & retract with proper melee speed scaling & diagonal sprite orientation
            if (_aiStyle == 19)
            {
                if (_player == null)
                {
                    Destroy(gameObject);
                    simResult = false;
                    return true;
                }
                float frac = Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, _maxLife));
                float reach = 4.4f;
                float ext = (1f - Mathf.Abs(frac * 2f - 1f)) * reach;
                Vector2 pos = _player.Center + _initialDir * (0.85f + ext);
                transform.position = new Vector3(pos.x, pos.y, -0.15f);
                float angle = Mathf.Atan2(_initialDir.y, _initialDir.x) * Mathf.Rad2Deg - 135f;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
                simResult = CheckHitsAt(transform.position);
                return true;
            }

            // Vilethorn chain expansion (aiStyle 4)
            if (_aiStyle == 4 && (_projId == ProjectileID.VilethornBase || _projId == ProjectileID.VilethornTip))
            {
                _vel = Vector2.zero;
                if (!_vilethornSpawnedNext && _elapsed >= 0.04f && _vilethornSegmentIndex < 6)
                {
                    _vilethornSpawnedNext = true;
                    int nextId = _vilethornSegmentIndex == 5 ? ProjectileID.VilethornTip : ProjectileID.VilethornBase;
                    Vector2 nextPos = (Vector2)cur + _initialDir * 1.65f;
                    var child = _player != null
                        ? _player.SpawnSubProjectile(nextId, nextPos, _initialDir * 0.01f, _damage, _knockBack)
                        : null;
                    if (child != null)
                    {
                        child._initialDir = _initialDir;
                        child._vilethornSegmentIndex = _vilethornSegmentIndex + 1;
                    }
                }
                UpdateRotation();
                simResult = CheckHitsAt(cur);
                return true;
            }

            // Crimson Rod cloud (moving -> stationary raining)
            if (_projId == ProjectileID.BloodCloudMoving || _projId == ProjectileID.BloodCloudRaining)
            {
                if (!_crimsonCloudArrived)
                {
                    Vector2 goal = TargetWorldPos != Vector2.zero ? TargetWorldPos : (Vector2)cur;
                    Vector2 toGoal = goal - (Vector2)cur;
                    if (toGoal.magnitude <= 0.65f || _elapsed >= 1.2f)
                    {
                        _crimsonCloudArrived = true;
                        _vel = Vector2.zero;
                        _projId = ProjectileID.BloodCloudRaining;
                    }
                    else
                    {
                        _vel = toGoal.normalized * 16f;
                        transform.position += new Vector3(_vel.x * dt, _vel.y * dt, 0f);
                    }
                }
                else
                {
                    _vel = Vector2.zero;
                    _crimsonRainTimer += dt;
                    if (_crimsonRainTimer >= 0.18f)
                    {
                        _crimsonRainTimer = 0f;
                        if (_player != null)
                        {
                            Vector2 dropPos = (Vector2)transform.position + new Vector2(Random.Range(-1.1f, 1.1f), -0.4f);
                            _player.SpawnSubProjectile(ProjectileID.BloodRain, dropPos, new Vector2(0f, -20f), _damage, 0f);
                        }
                    }
                }
                return true;
            }

            // Demon Scythe: spin in place then accelerate exponentially
            if (_aiStyle == 18)
            {
                float accel = _elapsed < 0.35f ? 2.5f : 28f;
                float spd = Mathf.Min(30f, _vel.magnitude + accel * dt);
                Vector2 dir = _vel.sqrMagnitude > 0.001f ? _vel.normalized : _initialDir;
                _vel = dir * spd;
                transform.Rotate(0f, 0f, 1080f * dt);
                return false;
            }

            // Spiky Balls & Molotov Fire lingering ground traps (aiStyle 14)
            if (_aiStyle == 14)
            {
                _vel.y = Mathf.Max(-TerrariaPhysics.ProjectileMaxFallSpeed, _vel.y - TerrariaPhysics.ThrownGravity * dt);
                _vel.x *= (1f - Mathf.Clamp01(dt * 1.8f));
                if (Mathf.Abs(_vel.x) > 0.2f)
                    transform.Rotate(0f, 0f, -_vel.x * 45f * dt);
                return false;
            }

            // Homing friendly Bees & Book of Skulls
            if (_projId == ProjectileID.Bee || _projId == ProjectileID.GiantBee || _projId == ProjectileID.BookOfSkullsSkull)
            {
                EnemyEntity target = FindNearestEnemy(cur, 28f);
                if (target != null && CanHitLine(cur, target.Center))
                {
                    float speed = _projId == ProjectileID.BookOfSkullsSkull ? 18f : 16f;
                    Vector2 desired = (target.Center - (Vector2)cur).normalized * speed;
                    _vel = Vector2.Lerp(_vel, desired, Mathf.Clamp01(dt * 7f));
                }
                UpdateRotation();
                return false;
            }

            // Sticky explosives stay pinned once attached
            if (_aiStyle == 16 && IsExplosiveStuck)
            {
                _vel = Vector2.zero;
                simResult = CheckExplosiveEnemyDetonation(cur);
                return true;
            }

            return false;
        }

        private bool CheckExplosiveEnemyDetonation(Vector3 pos)
        {
            if (!IsGrenadeStyleProjectile(_projId)) return true;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive) continue;
                if (Vector2.Distance(pos, e.Center) <= _hitRadius + Mathf.Max(e.HalfWidth, e.Height * 0.5f))
                {
                    ExplodeExpandedWeapon();
                    Destroy(gameObject);
                    return false;
                }
            }
            return true;
        }

        private bool HandleExpandedWeaponTileCollision(Vector3 cur, Vector3 next, int tx, int ty, out bool colResult)
        {
            colResult = true;

            if (_projId == ProjectileID.MolotovCocktail)
            {
                SpawnMolotovFlames(cur);
                Destroy(gameObject);
                colResult = false;
                return true;
            }

            if (_aiStyle == 14) // Spiky Ball / Molotov Fire bounce & rest
            {
                int curTx = WorldMap.WorldToTileX(cur.x);
                int curTy = WorldMap.WorldToTileY(cur.y);
                if (curTx != tx && TileRules.IsSolid(_world, tx, curTy)) _vel.x = -_vel.x * 0.45f;
                if (curTy != ty && TileRules.IsSolid(_world, curTx, ty))
                {
                    _vel.y = Mathf.Abs(_vel.y) > 3f ? -_vel.y * 0.35f : 0f;
                    _vel.x *= 0.65f;
                }
                return true;
            }

            if (_aiStyle == 16)
            {
                if (IsStickyExplosive(_projId))
                {
                    _vel = Vector2.zero;
                    IsExplosiveStuck = true;
                    return true;
                }
                float rest = IsBouncyExplosive(_projId) ? 0.92f : 0.45f;
                float xDamp = IsBouncyExplosive(_projId) ? 0.94f : 0.72f;
                int curTx = WorldMap.WorldToTileX(cur.x);
                int curTy = WorldMap.WorldToTileY(cur.y);
                if (curTx != tx && TileRules.IsSolid(_world, tx, curTy)) _vel.x = -_vel.x * rest;
                if (curTy != ty && TileRules.IsSolid(_world, curTx, ty))
                {
                    _vel.y = -_vel.y * rest;
                    _vel.x *= xDamp;
                }
                return true;
            }

            return false;
        }

        private void SpawnMolotovFlames(Vector3 center)
        {
            DustManager.SpawnColorBurst(center, new Color(1f, 0.55f, 0.15f, 1f), 14, 7f);
            SoundManager.PlayNpcKilled();
            if (_player == null) return;
            for (int i = 0; i < 4; i++)
            {
                int fireId = ProjectileID.MolotovFire + (i % 3);
                Vector2 v = new Vector2(Random.Range(-7f, 7f), Random.Range(3f, 8f));
                _player.SpawnSubProjectile(fireId, center, v, Mathf.Max(15, _damage / 2), 0.5f);
            }
        }

        private static bool IsStickyExplosive(int projId) =>
            projId == ProjectileID.StickyBomb || projId == ProjectileID.StickyDynamite || projId == ProjectileID.StickyGrenade;

        private static bool IsBouncyExplosive(int projId) =>
            projId == ProjectileID.BouncyBomb || projId == ProjectileID.BouncyDynamite || projId == ProjectileID.BouncyGrenade;

        private static bool IsGrenadeStyleProjectile(int projId) =>
            projId == ProjectileID.Grenade || projId == ProjectileID.StickyGrenade ||
            projId == ProjectileID.BouncyGrenade || projId == ProjectileID.Beenade;

        private static bool ExplosiveBreaksTiles(int projId) =>
            projId == ProjectileID.Bomb || projId == ProjectileID.StickyBomb || projId == ProjectileID.BouncyBomb ||
            projId == ProjectileID.Dynamite || projId == ProjectileID.StickyDynamite || projId == ProjectileID.BouncyDynamite ||
            projId == ProjectileID.ScarabBomb || projId == ProjectileID.BombFish;

        private void ExplodeExpandedWeapon()
        {
            Vector2 center = transform.position;
            bool breaksTiles = ExplosiveBreaksTiles(_projId);
            int blastRadius = (_projId == ProjectileID.Dynamite || _projId == ProjectileID.StickyDynamite || _projId == ProjectileID.BouncyDynamite) ? 7 : 4;
            float dmgRadius = blastRadius + 1.5f;

            DustManager.SpawnColorBurst(center, new Color(1f, 0.55f, 0.15f, 1f), 22, 9f);
            SoundManager.PlayNpcKilled();

            // Beenade releases homing friendly Bees!
            if (_projId == ProjectileID.Beenade && _player != null)
            {
                int beeCount = Random.Range(8, 13);
                for (int i = 0; i < beeCount; i++)
                {
                    Vector2 v = new Vector2(Random.Range(-9f, 9f), Random.Range(-4f, 9f));
                    _player.SpawnSubProjectile(ProjectileID.Bee, center, v, Mathf.Max(12, _damage / 2), 0.5f);
                }
            }

            // AOE enemy damage
            int armorPen = GetEffectiveArmorPenetration();
            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive) continue;
                if (Vector2.Distance(center, e.Center) <= dmgRadius)
                {
                    float kbDir = e.Center.x >= center.x ? 1f : -1f;
                    e.TakeDamage(Mathf.Max(60, _damage), kbDir, 8f, false, armorPen);
                }
            }

            if (!breaksTiles || _world == null) return;

            int cx = WorldMap.WorldToTileX(center.x);
            int cy = WorldMap.WorldToTileY(center.y);

            if (_projId == ProjectileID.ScarabBomb)
            {
                Vector2 dir = _player != null ? (center - _player.Center) : _initialDir;
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.down;
                dir.Normalize();
                // World tile Y is inverted relative to Unity world Y
                Vector2 tileDir = new Vector2(dir.x, -dir.y).normalized;
                for (int step = 0; step <= 20; step++)
                {
                    int bx = Mathf.RoundToInt(cx + tileDir.x * step);
                    int by = Mathf.RoundToInt(cy + tileDir.y * step);
                    for (int oy = -1; oy <= 1; oy++)
                        for (int ox = -1; ox <= 1; ox++)
                            TryBlastTile(bx + ox, by + oy);
                }
            }
            else
            {
                for (int y = cy - blastRadius; y <= cy + blastRadius; y++)
                {
                    for (int x = cx - blastRadius; x <= cx + blastRadius; x++)
                    {
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > blastRadius * blastRadius) continue;
                        TryBlastTile(x, y);
                    }
                }
            }
            _worldCtrl?.NotifyLightingChangedAround(cx, cy);
        }

        private void TryBlastTile(int x, int y)
        {
            if (_world == null || !_world.InBounds(x, y) || !_world.IsActive(x, y)) return;
            ushort t = _world.GetTileType(x, y);
            if (TileRules.GetRequiredPickPower(t) >= 65) return;
            if (!TileRules.CanKillTile(_world, x, y)) return;
            int dropId = TileRules.GetDropItemForTile(t);
            _world.ClearTile(x, y);
            TileFraming.FrameNeighborhood(_world, x, y);
            if (dropId > 0 && _worldCtrl != null)
                _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(x), -y));
        }
    }
}
