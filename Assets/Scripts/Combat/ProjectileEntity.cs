using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// 1:1 Data-driven Terraria projectile engine backed by Assets/Data/Projectiles.json (1,110 projectiles):
    /// - aiStyle 1: Arrows / Bullets / Thrown
    /// - aiStyle 3: Boomerangs
    /// - aiStyle 8: Bouncing magic bolts (Ball of Fire / Water Bolt / Cursed Flame)
    /// - aiStyle 9: Mouse-guided magic missiles
    /// - aiStyle 15: Flails (extend + gravity + retract to player)
    /// - aiStyle 16: Explosives (Grenades / Bombs / Dynamite with AOE damage &amp; tile blast)
    /// - aiStyle 19: Spears (thrust + retract along aim axis)
    /// - aiStyle 26 / 62 / 66: Summoned minions (orbit player + auto-target nearby enemies)
    /// - aiStyle 27: Sword beams
    /// - aiStyle 99: Yoyos (follow cursor within tether range, multi-hit)
    /// - aiStyle 165: Whips (arc swing + multi-hit)
    /// </summary>
    public class ProjectileEntity : MonoBehaviour
    {
        public static readonly List<ProjectileEntity> ActiveProjectiles = new List<ProjectileEntity>();

        private WorldMap _world;
        private TerrariaWorldController _worldCtrl;
        private PlayerController2D _player;
        private Camera _camera;

        private int _projId = ProjectileID.WoodenArrowFriendly;
        private int _aiStyle = 1;
        private Vector2 _vel;
        private Vector2 _initialDir = Vector2.right;
        private int _damage;
        private float _knockBack;
        private int _critChance = 4;
        private int _dropItemId;

        private float _life = 6f;
        private float _maxLife = 6f;
        private float _elapsed;
        private int _penetrate = 1;
        private float _hitRadius = 0.4f;
        private bool _tileCollide = true;
        private bool _friendly = true;
        private bool _hostile;
        private int _extraUpdates;
        private float _hitCooldownSec = 0.17f;
        private int _bouncesLeft;
        private bool _returning;
        private bool _usesGravity = true;

        private readonly Dictionary<int, float> _hitTimers = new Dictionary<int, float>();
        private static readonly List<int> TempKeys = new List<int>();

        private void OnEnable()
        {
            if (!ActiveProjectiles.Contains(this))
                ActiveProjectiles.Add(this);
        }

        private void OnDisable()
        {
            ActiveProjectiles.Remove(this);
        }

        public void Initialize(
            WorldMap world,
            TerrariaWorldController worldCtrl,
            Sprite sprite,
            Vector2 startPos,
            Vector2 velocity,
            int damage,
            float knockBack,
            int dropItemId)
        {
            InitializeFromDef(
                ProjectileID.WoodenArrowFriendly,
                world,
                worldCtrl,
                null,
                sprite,
                startPos,
                velocity,
                damage,
                knockBack,
                4,
                dropItemId,
                forceFriendly: true);
        }

        public void InitializeFromDef(
            int projId,
            WorldMap world,
            TerrariaWorldController worldCtrl,
            PlayerController2D player,
            Sprite sprite,
            Vector2 startPos,
            Vector2 velocity,
            int damage,
            float knockBack,
            int critChance = 4,
            int dropItemId = 0,
            bool forceFriendly = false,
            bool forceHostile = false)
        {
            _projId = projId > 0 ? projId : ProjectileID.WoodenArrowFriendly;
            _world = world;
            _worldCtrl = worldCtrl;
            _player = player;
            _camera = Camera.main;
            _vel = velocity;
            _initialDir = velocity.sqrMagnitude > 0.001f ? velocity.normalized : Vector2.right;
            _damage = Mathf.Max(1, damage);
            _knockBack = knockBack;
            _critChance = Mathf.Clamp(critChance, 0, 100);
            _dropItemId = dropItemId;

            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.Projectiles.GetById(_projId) : null;
            if (def != null)
            {
                _aiStyle = def.aiStyle;
                _penetrate = def.penetrate != 0 ? def.penetrate : 1;
                _tileCollide = def.tileCollide;
                _friendly = forceFriendly || def.friendly;
                _hostile = forceHostile || (!forceFriendly && def.hostile);
                _extraUpdates = Mathf.Clamp(def.extraUpdates, 0, 3);
                _life = def.timeLeft > 0 ? Mathf.Clamp(def.timeLeft / 60f, 0.25f, 30f) : 6f;
                float wTiles = def.width > 0 ? def.width / 16f : 0.6f;
                float hTiles = def.height > 0 ? def.height / 16f : 0.6f;
                _hitRadius = Mathf.Clamp(Mathf.Max(wTiles, hTiles) * 0.5f, 0.28f, 2.0f);
                if (def.usesLocalNPCImmunity && def.localNPCHitCooldown > 0)
                    _hitCooldownSec = def.localNPCHitCooldown / 60f;
            }
            else
            {
                _aiStyle = 1;
                _penetrate = 1;
                _tileCollide = true;
                _friendly = !forceHostile;
                _hostile = forceHostile;
                _life = 6f;
            }

            if (_aiStyle == 19) { _life = 0.35f; _penetrate = -1; _tileCollide = false; }
            else if (_aiStyle == 165) { _life = 0.28f; _penetrate = -1; _tileCollide = false; _hitRadius = Mathf.Max(_hitRadius, 1.3f); }
            else if (_aiStyle == 99) { _life = 7f; _penetrate = -1; }
            else if (_aiStyle == 26 || _aiStyle == 62 || _aiStyle == 66) { _life = 60f; _penetrate = -1; _tileCollide = false; }
            else if (_aiStyle == 16) { _life = Mathf.Clamp(_life, 1.8f, 4f); _bouncesLeft = 4; }

            _maxLife = _life;
            if (_aiStyle == 8) _bouncesLeft = 5;
            _usesGravity = (_aiStyle == 1 && _extraUpdates == 0 && _projId != ProjectileID.Bullet && _projId != ProjectileID.MeteorShot && _projId != ProjectileID.CrystalBullet)
                           || _aiStyle == 2 || _aiStyle == 14 || _aiStyle == 15 || _aiStyle == 16;

            transform.position = new Vector3(startPos.x, startPos.y, -0.15f);
            if (def != null && def.scale > 0f && !Mathf.Approximately(def.scale, 1f))
                transform.localScale = Vector3.one * Mathf.Clamp(def.scale, 0.5f, 2.5f);

            var sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 15;
            if (def != null && def.alpha > 0 && def.alpha < 255)
            {
                float a = Mathf.Clamp(1f - def.alpha / 255f, 0.25f, 1f);
                sr.color = new Color(1f, 1f, 1f, a);
            }
            UpdateRotation();
        }

        private void Update()
        {
            if (_world == null)
            {
                Destroy(gameObject);
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            _life -= dt;
            _elapsed += dt;
            if (_life <= 0f)
            {
                if (_aiStyle == 16)
                    Explode();
                Destroy(gameObject);
                return;
            }

            TickHitCooldowns(dt);

            int subSteps = 1 + _extraUpdates;
            float subDt = dt / subSteps;
            for (int s = 0; s < subSteps; s++)
            {
                if (!StepSimulation(subDt))
                    return;
            }
        }

        private bool StepSimulation(float dt)
        {
            Vector3 cur = transform.position;

            if (_aiStyle == 3) // Boomerang
            {
                if (!_returning && _elapsed >= 0.45f) _returning = true;
                if (_returning && _player != null)
                {
                    Vector2 toP = _player.Center - (Vector2)cur;
                    if (toP.magnitude < 1.1f) { Destroy(gameObject); return false; }
                    float spd = Mathf.Max(18f, _vel.magnitude);
                    _vel = Vector2.MoveTowards(_vel, toP.normalized * spd, 65f * dt);
                }
                transform.Rotate(0f, 0f, 720f * dt);
            }
            else if (_aiStyle == 8) // Bouncing magic bolt
            {
                if (_projId == ProjectileID.BallofFire || _projId == ProjectileID.CursedFlameFriendly)
                    _vel.y = Mathf.Max(-22f, _vel.y - 14f * dt);
                transform.Rotate(0f, 0f, 480f * dt);
            }
            else if (_aiStyle == 9) // Mouse-guided Magic Missile
            {
                if (_camera == null) _camera = Camera.main;
                if (TerrariaInput.GetMouseButton(0) && _camera != null)
                {
                    Vector2 mousePos = TerrariaInput.MousePosition;
                    Vector3 mp = _camera.ScreenToWorldPoint(new Vector3(mousePos.x, mousePos.y, -_camera.transform.position.z));
                    Vector2 toM = (Vector2)mp - (Vector2)cur;
                    if (toM.sqrMagnitude > 0.25f)
                        _vel = Vector2.MoveTowards(_vel, toM.normalized * 18f, 55f * dt);
                }
                UpdateRotation();
            }
            else if (_aiStyle == 15) // Flail
            {
                if (!_returning && (_elapsed > 0.45f || (_player != null && Vector2.Distance(cur, _player.Center) > 12f)))
                    _returning = true;
                if (_returning && _player != null)
                {
                    Vector2 toP = _player.Center - (Vector2)cur;
                    if (toP.magnitude < 1.2f) { Destroy(gameObject); return false; }
                    _vel = toP.normalized * 24f;
                }
                else
                {
                    _vel.y = Mathf.Max(-24f, _vel.y - 26f * dt);
                }
                transform.Rotate(0f, 0f, 540f * dt);
            }
            else if (_aiStyle == 19) // Spear thrust & retract
            {
                if (_player != null)
                {
                    float frac = Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, _maxLife));
                    float ext = (1f - Mathf.Abs(frac * 2f - 1f)) * 4.2f;
                    transform.position = new Vector3(_player.Center.x + _initialDir.x * (0.9f + ext), _player.Center.y + _initialDir.y * (0.9f + ext), -0.15f);
                    UpdateRotation();
                    CheckHitsAt(transform.position);
                    return true;
                }
            }
            else if (_aiStyle == 165) // Whip arc swing
            {
                if (_player != null)
                {
                    float frac = Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, _maxLife));
                    float ext = Mathf.Sin(frac * Mathf.PI) * 7.5f;
                    float arcY = Mathf.Sin(frac * Mathf.PI * 2f) * 1.1f;
                    transform.position = new Vector3(_player.Center.x + _initialDir.x * ext, _player.Center.y + _initialDir.y * ext + arcY, -0.15f);
                    UpdateRotation();
                    CheckHitsAt(transform.position);
                    return true;
                }
            }
            else if (_aiStyle == 99) // Yoyo
            {
                if (_player == null) { Destroy(gameObject); return false; }
                if (!TerrariaInput.GetMouseButton(0) || _elapsed > 6f) _returning = true;
                if (_returning)
                {
                    Vector2 toP = _player.Center - (Vector2)cur;
                    if (toP.magnitude < 1.1f) { Destroy(gameObject); return false; }
                    _vel = toP.normalized * 26f;
                }
                else
                {
                    if (_camera == null) _camera = Camera.main;
                    if (_camera != null)
                    {
                        Vector2 mousePos = TerrariaInput.MousePosition;
                        Vector3 mp = _camera.ScreenToWorldPoint(new Vector3(mousePos.x, mousePos.y, -_camera.transform.position.z));
                        Vector2 target = mp;
                        Vector2 offset = target - _player.Center;
                        if (offset.magnitude > 14f) target = _player.Center + offset.normalized * 14f;
                        Vector2 delta = target - (Vector2)cur;
                        _vel = Vector2.ClampMagnitude(delta * 10f, 22f);
                    }
                }
                transform.Rotate(0f, 0f, 900f * dt);
            }
            else if (_aiStyle == 26 || _aiStyle == 62 || _aiStyle == 66) // Summon minion
            {
                if (_player == null) { Destroy(gameObject); return false; }
                EnemyEntity nearest = FindNearestEnemy(_player.Center, 26f);
                Vector2 targetPos = nearest != null
                    ? nearest.Center
                    : _player.Center + new Vector2(-_player.Facing * 2.2f, 2.5f + Mathf.Sin(Time.time * 4f) * 0.6f);
                Vector2 delta = targetPos - (Vector2)cur;
                float maxSpd = nearest != null ? 16f : 11f;
                _vel = Vector2.MoveTowards(_vel, delta.sqrMagnitude > 0.2f ? delta.normalized * maxSpd : Vector2.zero, 42f * dt);
                if (Vector2.Distance(cur, _player.Center) > 45f)
                    transform.position = new Vector3(_player.Center.x, _player.Center.y + 2f, -0.15f);
            }
            else
            {
                if (_usesGravity)
                {
                    float projGrav = 0f;
                    if (_aiStyle == 1)
                    {
                        // Vanilla arrows fly straight for 15 ticks (0.25s) before 0.1 px/tick^2 gravity kicks in
                        if (_elapsed >= TerrariaPhysics.ArrowGravityDelaySec)
                            projGrav = TerrariaPhysics.ArrowGravity;
                    }
                    else if (_aiStyle == 2)
                    {
                        if (_elapsed >= TerrariaPhysics.ArrowGravityDelaySec)
                            projGrav = TerrariaPhysics.ThrownGravity;
                    }
                    else if (_aiStyle == 16)
                    {
                        projGrav = TerrariaPhysics.ExplosiveGravity;
                    }
                    else if (_aiStyle == 15)
                    {
                        projGrav = TerrariaPhysics.FlailGravity;
                    }
                    else
                    {
                        projGrav = TerrariaPhysics.ArrowGravity;
                    }

                    if (projGrav > 0f)
                        _vel.y = Mathf.Max(-TerrariaPhysics.ProjectileMaxFallSpeed, _vel.y - projGrav * dt);
                }
                UpdateRotation();
            }

            Vector3 next = transform.position + new Vector3(_vel.x * dt, _vel.y * dt, 0f);
            if (!CheckHitsAt(next))
                return false;

            // Solid tile collision
            if (_tileCollide)
            {
                int tx = WorldMap.WorldToTileX(next.x);
                int ty = WorldMap.WorldToTileY(next.y);
                if (!_world.InBounds(tx, ty))
                {
                    Destroy(gameObject);
                    return false;
                }
                if (TileRules.IsSolid(_world, tx, ty))
                {
                    if (_aiStyle == 3 || _aiStyle == 15)
                    {
                        _returning = true;
                        _vel = -_vel * 0.6f;
                        return true;
                    }
                    if (_aiStyle == 99)
                    {
                        _vel = -_vel * 0.4f;
                        return true;
                    }
                    if (_aiStyle == 16) // Explosive bounce & friction
                    {
                        int curTx = WorldMap.WorldToTileX(cur.x);
                        int curTy = WorldMap.WorldToTileY(cur.y);
                        if (curTx != tx && TileRules.IsSolid(_world, tx, curTy)) _vel.x = -_vel.x * 0.5f;
                        if (curTy != ty && TileRules.IsSolid(_world, curTx, ty)) { _vel.y = -_vel.y * 0.4f; _vel.x *= 0.72f; }
                        return true;
                    }
                    if (_bouncesLeft > 0)
                    {
                        _bouncesLeft--;
                        int curTx = WorldMap.WorldToTileX(cur.x);
                        int curTy = WorldMap.WorldToTileY(cur.y);
                        if (curTx != tx && TileRules.IsSolid(_world, tx, curTy)) _vel.x = -_vel.x;
                        if (curTy != ty && TileRules.IsSolid(_world, curTx, ty)) _vel.y = -_vel.y;
                        DustManager.SpawnColorBurst(cur, new Color(0.55f, 0.85f, 1f, 0.9f), 5, 3.5f);
                        return true;
                    }

                    if (_dropItemId > 0 && _worldCtrl != null)
                    {
                        float dropChance = _dropItemId == ItemID.WoodenArrow ? 0.25f : 0.12f;
                        if (Random.value < dropChance)
                            _worldCtrl.SpawnDrop(_dropItemId, 1, transform.position);
                    }
                    Destroy(gameObject);
                    return false;
                }
            }

            transform.position = next;
            return true;
        }

        private bool CheckHitsAt(Vector3 pos)
        {
            if (_friendly)
            {
                for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
                {
                    var enemy = EnemyEntity.ActiveEnemies[i];
                    if (enemy == null || !enemy.IsAlive) continue;
                    if (_hitTimers.ContainsKey(enemy.EntityId)) continue;

                    Vector2 ec = enemy.Center;
                    if (Mathf.Abs(pos.x - ec.x) <= enemy.HalfWidth + _hitRadius &&
                        Mathf.Abs(pos.y - ec.y) <= enemy.Height * 0.5f + _hitRadius)
                    {
                        if (_aiStyle == 16)
                        {
                            Explode();
                            Destroy(gameObject);
                            return false;
                        }
                        bool isCrit = Random.value < (_critChance * 0.01f);
                        int finalDmg = Mathf.Max(1, Mathf.RoundToInt(_damage * Random.Range(0.85f, 1.15f))) * (isCrit ? 2 : 1);
                        float kbDir = _vel.x >= 0f ? 1f : -1f;
                        enemy.TakeDamage(finalDmg, kbDir, _knockBack, isCrit);
                        _hitTimers[enemy.EntityId] = _hitCooldownSec;

                        if (_aiStyle == 3)
                            _returning = true;

                        if (_penetrate > 0)
                        {
                            _penetrate--;
                            if (_penetrate <= 0)
                            {
                                Destroy(gameObject);
                                return false;
                            }
                        }
                    }
                }
            }

            if (_hostile && _player != null)
            {
                Vector2 pc = _player.Center;
                if (Mathf.Abs(pos.x - pc.x) <= PlayerController2D.HalfWidth + _hitRadius &&
                    Mathf.Abs(pos.y - pc.y) <= PlayerController2D.Height * 0.5f + _hitRadius)
                {
                    float kbDir = _vel.x >= 0f ? 1f : -1f;
                    string projName = null;
                    if (GameDataRegistry.IsInitialized)
                    {
                        var pdef = GameDataRegistry.Projectiles.GetById(_projId);
                        if (pdef != null)
                            projName = !string.IsNullOrEmpty(pdef.nameZh) ? pdef.nameZh : pdef.internalName;
                    }
                    _player.HurtPlayer(_damage, kbDir * 6f, 5f, PlayerDeathReason.ByProjectile(projName));
                    if (_penetrate > 0)
                    {
                        _penetrate--;
                        if (_penetrate <= 0)
                        {
                            Destroy(gameObject);
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        private void Explode()
        {
            Vector2 center = transform.position;
            bool breaksTiles = _projId == ProjectileID.Bomb || _projId == ProjectileID.StickyBomb || _projId == ProjectileID.Dynamite;
            int blastRadius = _projId == ProjectileID.Dynamite ? 7 : 4;
            float dmgRadius = blastRadius + 1.5f;

            DustManager.SpawnColorBurst(center, new Color(1f, 0.55f, 0.15f, 1f), 22, 9f);
            SoundManager.PlayNpcKilled();

            // AOE enemy damage
            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive) continue;
                if (Vector2.Distance(center, e.Center) <= dmgRadius)
                {
                    float kbDir = e.Center.x >= center.x ? 1f : -1f;
                    e.TakeDamage(Mathf.Max(60, _damage), kbDir, 8f, false);
                }
            }

            // Tile blast for Bombs & Dynamite (respecting blast-resistant blocks)
            if (breaksTiles && _world != null)
            {
                int cx = WorldMap.WorldToTileX(center.x);
                int cy = WorldMap.WorldToTileY(center.y);
                for (int y = cy - blastRadius; y <= cy + blastRadius; y++)
                {
                    for (int x = cx - blastRadius; x <= cx + blastRadius; x++)
                    {
                        if (!_world.InBounds(x, y) || !_world.IsActive(x, y)) continue;
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > blastRadius * blastRadius) continue;
                        ushort t = _world.GetTileType(x, y);
                        if (TileRules.GetRequiredPickPower(t) >= 65) continue;
                        if (!TileRules.CanKillTile(_world, x, y)) continue;
                        int dropId = TileRules.GetDropItemForTile(t);
                        _world.ClearTile(x, y);
                        TileFraming.FrameNeighborhood(_world, x, y);
                        if (dropId > 0 && _worldCtrl != null)
                            _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(x), -y));
                    }
                }
                _worldCtrl?.NotifyLightingChangedAround(cx, cy);
            }
        }

        private static EnemyEntity FindNearestEnemy(Vector2 origin, float maxDist)
        {
            EnemyEntity best = null;
            float bestD = maxDist * maxDist;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive) continue;
                float d2 = (e.Center - origin).sqrMagnitude;
                if (d2 < bestD) { bestD = d2; best = e; }
            }
            return best;
        }

        private void TickHitCooldowns(float dt)
        {
            if (_hitTimers.Count == 0) return;
            TempKeys.Clear();
            foreach (var k in _hitTimers.Keys) TempKeys.Add(k);
            for (int i = 0; i < TempKeys.Count; i++)
            {
                int k = TempKeys[i];
                float rem = _hitTimers[k] - dt;
                if (rem <= 0f) _hitTimers.Remove(k);
                else _hitTimers[k] = rem;
            }
        }

        private void UpdateRotation()
        {
            Vector2 dir = _vel.sqrMagnitude > 0.01f ? _vel : _initialDir;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }
    }
}
