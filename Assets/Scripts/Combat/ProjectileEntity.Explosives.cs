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
        private Vector2Int _attachedExplosiveTile;
        private bool _checkedLaunchLiquid;
        private bool _hasTraveledOutsideLiquid;
        private float _smokeTimer;
        private float _fuseParticleTimer;
        private Color _fuseColor;

        internal static bool IsThrownExplosive(int projectile) =>
            IsHandGrenade(projectile) || IsLiquidBomb(projectile) || projectile is
                ProjectileID.Bomb or ProjectileID.StickyBomb or ProjectileID.BouncyBomb or
                ProjectileID.Dynamite or ProjectileID.StickyDynamite or ProjectileID.BouncyDynamite or
                ProjectileID.BombFish or ProjectileID.ScarabBomb or ProjectileID.DirtBomb or ProjectileID.DirtStickyBomb or
                ProjectileID.FreezeBomb or ProjectileID.SuperBomb or ProjectileID.SuperStickyBomb or ProjectileID.SmokeBomb;

        private static bool IsHandGrenade(int projectile) => projectile is
            ProjectileID.Grenade or ProjectileID.StickyGrenade or ProjectileID.BouncyGrenade or
            ProjectileID.Beenade or ProjectileID.PartyGirlGrenade;

        private static bool IsStickyExplosive(int projId) =>
            projId == ProjectileID.StickyBomb || projId == ProjectileID.StickyDynamite || projId == ProjectileID.StickyGrenade;

        private static bool IsBouncyExplosive(int projId) =>
            projId == ProjectileID.BouncyBomb || projId == ProjectileID.BouncyDynamite || projId == ProjectileID.BouncyGrenade;

        private bool IsAdhesiveBomb => IsStickyExplosive(_projId) || _projId is
            ProjectileID.BombFish or ProjectileID.ScarabBomb or ProjectileID.DirtStickyBomb or ProjectileID.SuperStickyBomb;
        private bool IsPowerBomb => _projId is ProjectileID.SuperBomb or ProjectileID.SuperStickyBomb;
        private bool IsDynamite => _projId is ProjectileID.Dynamite or ProjectileID.StickyDynamite or ProjectileID.BouncyDynamite;
        private bool HasVisibleFuse => _projId != ProjectileID.SmokeBomb && !IsHandGrenade(_projId);
        // PrepareBombToBlow expands the damage box separately from the terrain radius.
        private float ExplosionHalfWidth => IsPowerBomb ? 8.75f : IsDynamite ? 250f / 32f :
            IsLiquidBomb(_projId) || _projId is ProjectileID.DirtBomb or ProjectileID.DirtStickyBomb ? 1.5f : 4f;

        internal static Vector2 GetThrownExplosiveSpritePivot(int projectile, int collisionHeight, int frameHeight)
        {
            if (!IsThrownExplosive(projectile) || projectile is ProjectileID.SmokeBomb or ProjectileID.BombFish)
                return new Vector2(0.5f, 0.5f);
            if (projectile is ProjectileID.Dynamite or ProjectileID.StickyDynamite or ProjectileID.BouncyDynamite)
                return new Vector2(0.5f, 0.4375f);

            // The longer sprites include a fuse above their body. Keep the body on the contact plane.
            int bodyHeight = projectile is ProjectileID.FreezeBomb or ProjectileID.SuperBomb or ProjectileID.SuperStickyBomb
                ? 22 : collisionHeight > 0 ? collisionHeight : 14;
            return new Vector2(0.5f, Mathf.Clamp(bodyHeight * 0.5f / Mathf.Max(1, frameHeight), 0.3f, 0.5f));
        }

        private void InitializeThrownExplosive(Vector2 spawn)
        {
            bool smoke = _projId == ProjectileID.SmokeBomb;
            _aiStyle = smoke ? 14 : 16;
            _life = _maxLife = smoke ? 60f : IsDynamite || IsPowerBomb ? 5f : 3f;
            _tileCollide = true;
            _usesGravity = true;
            if (smoke)
            {
                _friendly = false;
                _hostile = false;
                _damage = 0;
            }
            else if (!IsHandGrenade(_projId))
            {
                bool nonDamagingUtility = IsLiquidBomb(_projId) ||
                    _projId is ProjectileID.FreezeBomb or ProjectileID.DirtBomb or ProjectileID.DirtStickyBomb;
                _damage = IsDynamite ? 250 : IsPowerBomb ? 200 : nonDamagingUtility ? 0 : 100;
            }

            if (_projId == ProjectileID.StickyGrenade)
                _liquidCollisionSize = Vector2.one * (14f / 16f);
            if (HasVisibleFuse)
            {
                _fuseColor = _projId switch
                {
                    ProjectileID.FreezeBomb => new Color(0.64f, 0.89f, 1f),
                    ProjectileID.HoneyBomb => new Color(1f, 0.79f, 0.2f),
                    ProjectileID.WetBomb => new Color(0.5f, 0.79f, 1f),
                    _ => new Color(1f, 0.62f, 0.22f)
                };
                SoundManager.StartBombFuse(gameObject);
            }

            if (_world != null && _player != null && TryGetBombContact(spawn, out _))
                transform.position = new Vector3(_player.Center.x, _player.Center.y, transform.position.z);
        }

        private bool StepThrownExplosive(Vector3 position, float dt)
        {
            if (TryDetonateBombInLiquid(position)) return false;
            if (HasVisibleFuse) UpdateBombFuse(dt);
            if (_projId == ProjectileID.SmokeBomb)
            {
                _smokeTimer -= dt;
                if (_smokeTimer <= 0f)
                {
                    DustManager.SpawnSmokePuff(position);
                    _smokeTimer = 0.055f;
                }
            }

            if (!UpdateProjectileLiquid(position, dt, out float travelScale)) return false;
            if (IsExplosiveStuck)
            {
                if (TileRules.IsSolid(_world, _attachedExplosiveTile.x, _attachedExplosiveTile.y))
                    return CheckThrownGrenadeContact(position);
                IsExplosiveStuck = false;
            }

            _vel.y = Mathf.Max(-TerrariaPhysics.ProjectileMaxFallSpeed, _vel.y - TerrariaPhysics.ExplosiveGravity * dt);
            float stepTime = dt * travelScale;
            int steps = Mathf.Max(1, Mathf.CeilToInt(_vel.magnitude * stepTime / 0.2f));
            for (int i = 0; i < steps; i++)
            {
                Vector3 previous = transform.position;
                if (!MoveThrownExplosive(stepTime / steps) || TryDetonateBombInLiquid(transform.position, previous))
                    return false;
                if (IsExplosiveStuck) break;
            }

            float rotationRate = _projId == ProjectileID.BombFish ? 55f : 92f;
            transform.Rotate(0f, 0f, -_vel.x * dt * rotationRate);
            return true;
        }

        private void UpdateBombFuse(float dt)
        {
            _fuseParticleTimer -= dt;
            if (_fuseParticleTimer > 0f || _sr == null || _sr.sprite == null) return;

            Sprite sprite = _sr.sprite;
            Vector2 fusePixel = _projId switch
            {
                ProjectileID.BombFish => new Vector2(19f, 4f),
                ProjectileID.ScarabBomb => new Vector2(11f, 10f),
                ProjectileID.BouncyBomb => new Vector2(13f, 1f),
                ProjectileID.SuperBomb or ProjectileID.SuperStickyBomb => new Vector2(12f, 1f),
                ProjectileID.WetBomb or ProjectileID.LavaBomb or ProjectileID.HoneyBomb or ProjectileID.DryBomb => new Vector2(11f, 1f),
                _ => new Vector2(IsDynamite ? 7f : 15f, 1f)
            };
            Vector2 offset = new Vector2(fusePixel.x, sprite.rect.height - fusePixel.y) - sprite.pivot;
            Vector2 tip = transform.TransformPoint(offset / sprite.pixelsPerUnit);
            if (TerrariaPhysics.GetLiquidContacts(_world, tip, Vector2.one * 0.08f) == 0)
                DustManager.SpawnFuseSpark(tip, _vel, _fuseColor);
            _fuseParticleTimer = _life <= 0.5f ? 0.035f : 0.075f;
        }

        private bool TryDetonateBombInLiquid(Vector2 position, Vector3? previous = null)
        {
            bool liquidBomb = IsLiquidBomb(_projId);
            bool freeze = _projId == ProjectileID.FreezeBomb;
            if (!liquidBomb && !freeze) return false;

            int contacts = TerrariaPhysics.GetLiquidContacts(_world, position, _liquidCollisionSize);
            const int blastLiquids = (1 << LiquidSim.LiquidWater) | (1 << LiquidSim.LiquidLava) | (1 << LiquidSim.LiquidHoney);
            const int shimmer = 1 << LiquidSim.LiquidShimmer;
            if (contacts == 0) _hasTraveledOutsideLiquid = true;
            bool detonate = (contacts & blastLiquids) != 0 && (liquidBomb || _hasTraveledOutsideLiquid);
            if ((contacts & shimmer) != 0)
            {
                if (freeze && !_checkedLaunchLiquid)
                    detonate = true;
                else if (previous.HasValue && _vel.y <= 0f &&
                    (TerrariaPhysics.GetLiquidContacts(_world, previous.Value, _liquidCollisionSize) & shimmer) == 0)
                {
                    transform.position = previous.Value;
                    _vel.y = Mathf.Max(4f, -_vel.y * 0.8f);
                    if (freeze)
                    {
                        _life -= 1f;
                        detonate |= _life <= 0f;
                    }
                }
            }
            _checkedLaunchLiquid = true;
            if (detonate) DetonateThrownExplosive();
            return detonate;
        }

        private bool MoveThrownExplosive(float dt)
        {
            Vector3 position = transform.position;
            Vector3 horizontal = position + Vector3.right * (_vel.x * dt);
            if (_vel.x != 0f && TryGetBombContact(horizontal, out Vector2Int contact))
            {
                if (IsAdhesiveBomb) return AttachExplosive(contact, position);
                _vel.x *= IsBouncyExplosive(_projId) ? -0.90f : -0.45f;
            }
            else
            {
                position = horizontal;
            }
            Vector3 vertical = position + Vector3.up * (_vel.y * dt);
            if (TryGetBombContact(vertical, out contact))
            {
                if (IsAdhesiveBomb) return AttachExplosive(contact, position);
                bool bouncy = IsBouncyExplosive(_projId);
                _vel.y = bouncy || Mathf.Abs(_vel.y) > 2.5f ? -_vel.y * (bouncy ? 0.90f : 0.40f) : 0f;
                _vel.x *= bouncy ? 0.96f : IsDynamite ? 0.65f : 0.82f;
                if (Mathf.Abs(_vel.x) < 0.15f) _vel.x = 0f;
            }
            else
            {
                position = vertical;
            }
            transform.position = position;
            return CheckThrownGrenadeContact(position);
        }

        private bool TryGetBombContact(Vector2 center, out Vector2Int contact)
        {
            Vector2 radius = Vector2.Max(_liquidCollisionSize * 0.5f - Vector2.one * 0.02f, Vector2.one * 0.13f);
            int minX = WorldMap.WorldToTileX(center.x - radius.x);
            int maxX = WorldMap.WorldToTileX(center.x + radius.x);
            int minY = WorldMap.WorldToTileY(center.y + radius.y);
            int maxY = WorldMap.WorldToTileY(center.y - radius.y);
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                if (!TileRules.IsSolid(_world, x, y)) continue;
                contact = new Vector2Int(x, y);
                return true;
            }
            contact = default;
            return false;
        }

        private bool AttachExplosive(Vector2Int contact, Vector3 position)
        {
            transform.position = position;
            _attachedExplosiveTile = contact;
            _vel = Vector2.zero;
            IsExplosiveStuck = true;
            return CheckThrownGrenadeContact(position);
        }

        private bool CheckThrownGrenadeContact(Vector2 pos)
        {
            if (!IsHandGrenade(_projId)) return true;
            foreach (var enemy in EnemyEntity.ActiveEnemies)
            {
                if (enemy != null && enemy.IsAlive &&
                    Mathf.Abs(pos.x - enemy.Center.x) <= enemy.HalfWidth + _hitRadius &&
                    Mathf.Abs(pos.y - enemy.Center.y) <= enemy.Height * 0.5f + _hitRadius)
                    return DetonateThrownExplosive();
            }
            return true;
        }

        private bool DetonateThrownExplosive()
        {
            ExplodeThrownExplosive();
            Destroy(gameObject);
            return false;
        }

        private static void SpawnConfettiBurst(Vector2 center)
        {
            DustManager.SpawnColorBurst(center, new Color(1f, 0.42f, 0.76f), 7, 8.5f);
            DustManager.SpawnColorBurst(center, new Color(1f, 0.88f, 0.3f), 7, 8.5f);
            DustManager.SpawnColorBurst(center, new Color(0.36f, 0.89f, 1f), 7, 8.5f);
        }

        private void Explode()
        {
            if (IsThrownExplosive(_projId)) ExplodeThrownExplosive();
            else ExplodeExpandedWeapon();
        }

        private void ExplodeThrownExplosive()
        {
            if (IsHandGrenade(_projId))
            {
                ExplodeExpandedWeapon();
                return;
            }

            Vector2 center = transform.position;
            bool freeze = _projId == ProjectileID.FreezeBomb;
            bool dirt = _projId is ProjectileID.DirtBomb or ProjectileID.DirtStickyBomb;
            bool liquid = IsLiquidBomb(_projId);
            bool throwerOnDirtBomb = dirt && OverlapsThrower(center, 0.3f);
            float radius = IsPowerBomb ? 9f : IsDynamite ? 7f : freeze || dirt ? 4.2f : 4f;
            int tileX = WorldMap.WorldToTileX(center.x);
            int tileY = WorldMap.WorldToTileY(center.y);
            if (liquid)
                ExplodeExpandedWeapon();
            else
            {
                Color spark = freeze ? new Color(0.65f, 0.9f, 1f) : dirt ? new Color(0.68f, 0.47f, 0.25f) : new Color(1f, 0.55f, 0.15f);
                Color smoke = freeze ? new Color(0.63f, 0.76f, 0.83f, 0.74f) : new Color(0.42f, 0.42f, 0.42f, 0.88f);
                DustManager.SpawnExplosion(center, IsPowerBomb || IsDynamite ? radius * 2f : ExplosionHalfWidth * 2f, spark, smoke);
                SoundManager.Play("Item_14", 0.6f, 0.07f);
            }

            if ((_damage > 0 || freeze) && _player != null && IsInBombBlast(center, _player.Center, PlayerController2D.HalfWidth, PlayerController2D.Height))
            {
                string name = GameDataRegistry.IsInitialized ? GameDataRegistry.Projectiles.GetById(_projId)?.nameZh : null;
                float side = _player.Center.x >= center.x ? 1f : -1f;
                float impact = Mathf.Max(6f, _knockBack);
                _player.HurtPlayer(freeze ? 1 : _damage, side * impact, impact * 0.75f, PlayerDeathReason.ByProjectile(name ?? "炸弹"));
            }
            if (_damage > 0)
            {
                int armorPen = GetEffectiveArmorPenetration();
                for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
                {
                    var enemy = EnemyEntity.ActiveEnemies[i];
                    if (enemy == null || !enemy.IsAlive || !IsInBombBlast(center, enemy.Center, enemy.HalfWidth, enemy.Height)) continue;
                    float side = enemy.Center.x >= center.x ? 1f : -1f;
                    enemy.TakeDamage(_damage, side, Mathf.Max(4f, _knockBack), false, armorPen);
                }
            }

            if (liquid || throwerOnDirtBomb) return;
            if (freeze || dirt)
                BuildTilesFromBlast(tileX, tileY, radius, freeze);
            else if (_projId == ProjectileID.ScarabBomb)
                BlastScarabShaft(tileX, tileY, center);
            else
                BlastTerrain(_world, center, radius, _player, _worldCtrl, IsPowerBomb);
            _worldCtrl?.NotifyLightingChangedAround(tileX, tileY);
        }

        private void BuildTilesFromBlast(int x, int y, float radius, bool freeze)
        {
            int extent = Mathf.CeilToInt(radius);
            for (int dy = -extent; dy <= extent; dy++)
            for (int dx = -extent; dx <= extent; dx++)
            {
                int tx = x + dx, ty = y + dy;
                if (dx * dx + dy * dy > radius * radius || !_world.InWorld(tx, ty, 1) || _world.IsActive(tx, ty)) continue;
                if (!freeze && OverlapsThrower(new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)), 0.5f)) continue;
                int index = _world.Index(tx, ty);
                if (freeze && (_world.Liquid[index] == 0 || _world.LiquidType[index] != LiquidSim.LiquidWater)) continue;
                if (freeze) _world.SetLiquid(tx, ty, 0, LiquidSim.LiquidWater);
                _world.SetTile(tx, ty, freeze ? TileID.IceBlock : TileID.Dirt);
                TileFraming.FrameNeighborhood(_world, tx, ty);
            }
        }

        private bool OverlapsThrower(Vector2 point, float halfExtent)
        {
            if (_player == null || _player.IsDead) return false;
            Vector2 offset = point - _player.Center;
            return Mathf.Abs(offset.x) < PlayerController2D.HalfWidth + halfExtent &&
                Mathf.Abs(offset.y) < PlayerController2D.Height * 0.5f + halfExtent;
        }

        private bool IsInBombBlast(Vector2 center, Vector2 target, float halfWidth, float height)
        {
            Vector2 offset = target - center;
            float extent = ExplosionHalfWidth;
            return Mathf.Abs(offset.x) < extent + halfWidth && Mathf.Abs(offset.y) < extent + height * 0.5f;
        }

        private void BlastScarabShaft(int x, int y, Vector2 center)
        {
            Vector2 direction = _player != null ? center - _player.Center : _initialDir;
            if (direction.sqrMagnitude < 0.01f) direction = _initialDir;
            float angle = Mathf.Round(Mathf.Atan2(-direction.y, direction.x) / (Mathf.PI / 4f)) * (Mathf.PI / 4f);
            Vector2 along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 across = new Vector2(-along.y, along.x);
            var interaction = _player != null ? _player.GetComponent<PlayerInteraction>() : null;
            for (int dy = -22; dy <= 22; dy++)
            for (int dx = -22; dx <= 22; dx++)
            {
                Vector2 offset = new Vector2(dx, dy);
                float distance = Vector2.Dot(offset, along);
                if (distance < -0.5f || distance > 20.5f || Mathf.Abs(Vector2.Dot(offset, across)) > 1.5f) continue;
                BlastTerrainCell(_world, x + dx, y + dy, false, true, interaction, _worldCtrl);
            }
        }

        internal static void BlastTerrain(WorldMap world, Vector2 center, float radius, PlayerController2D player,
            TerrariaWorldController worldController, bool allowEarlyHardmodeOres = false)
        {
            var interaction = player != null ? player.GetComponent<PlayerInteraction>() : null;
            int minX = Mathf.Max(1, Mathf.FloorToInt(center.x - radius));
            int maxX = Mathf.Min(world.Width - 2, Mathf.CeilToInt(center.x + radius));
            int minY = Mathf.Max(1, Mathf.FloorToInt(-center.y - radius));
            int maxY = Mathf.Min(world.Height - 2, Mathf.CeilToInt(-center.y + radius));
            float radiusSquared = radius * radius;
            bool openWall = false;
            for (int y = minY; y <= maxY && !openWall; y++)
            for (int x = minX; x <= maxX && !openWall; x++)
                if (world.GetWallType(x, y) == 0 && InBlastRadius(x, y))
                    openWall = true;
            for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
                if (InBlastRadius(x, y))
                    BlastTerrainCell(world, x, y, allowEarlyHardmodeOres, openWall, interaction, worldController);

            bool InBlastRadius(int x, int y) => (new Vector2(x, -y) - center).sqrMagnitude < radiusSquared;
        }

        private static void BlastTerrainCell(WorldMap world, int x, int y, bool allowEarlyHardmodeOres, bool clearWalls,
            PlayerInteraction interaction, TerrariaWorldController worldController)
        {
            if (!world.InWorld(x, y, 1)) return;
            Vector2 position = new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y));
            if (world.IsActive(x, y))
            {
                ushort tile = world.GetTileType(x, y);
                if (!DungeonHabitat.TryBreakCrackedBrick(world, x, y) &&
                    CanBlastTerrainTile(world, tile, allowEarlyHardmodeOres) && TileRules.CanKillTile(world, x, y) &&
                    interaction?.BreakTileFromExplosion(world, x, y) != true)
                {
                    int index = world.Index(x, y);
                    int item = TileRules.GetExplosionDropItemForTile(tile, world.FrameX[index], world.FrameY[index]);
                    world.ClearTile(x, y);
                    TileFraming.FrameNeighborhood(world, x, y);
                    DustManager.SpawnTileDust(x, y, tile, 3);
                    if (item > 0) worldController?.SpawnDrop(item, 1, position);
                }
            }

            ushort wall = world.GetWallType(x, y);
            if (clearWalls && wall != 0 && !DungeonHabitat.IsUnsafeWall(wall) &&
                wall is not (>= WallID.BlueDungeon and <= WallID.PinkDungeon) &&
                wall is not (>= WallID.BlueDungeonSlab and <= WallID.GreenDungeonTile) &&
                wall is not (WallID.LihzahrdBrick or WallID.LihzahrdBrickUnsafe))
            {
                world.SetWall(x, y, 0);
                world.InvalidateWallFrameNeighborhood(x, y);
                DustManager.SpawnWallDust(position, wall);
                int item = TileRules.GetExplosionDropItemForWall(wall);
                if (item > 0) worldController?.SpawnDrop(item, 1, position);
            }
        }

        private static bool CanBlastTerrainTile(WorldMap world, ushort tile, bool allowEarlyHardmodeOres)
        {
            if (DungeonHabitat.IsDungeonBrick(tile) ||
                tile is TileID.DemonAltar or TileID.LihzahrdAltar or TileID.LihzahrdBrick or TileID.Chlorophyte)
                return false;
            if (tile is TileID.Cobalt or TileID.Palladium or TileID.Mythril or TileID.Orichalcum or TileID.Adamantite or TileID.Titanium)
                return allowEarlyHardmodeOres;
            if (tile is TileID.Hellstone or TileID.Meteorite) return world.HardMode;
            if (tile is TileID.Ebonstone or TileID.Crimstone or TileID.Pearlstone or TileID.Obsidian or TileID.DesertFossil)
                return true;
            return TileRules.GetRequiredPickPower(tile) < 65;
        }
    }
}
