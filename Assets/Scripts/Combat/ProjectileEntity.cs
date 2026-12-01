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
    public partial class ProjectileEntity : MonoBehaviour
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
        private int _originalDamage;
        private float _knockBack;
        private int _critChance = 4;
        private int _dropItemId;

        private float _life = 6f;
        private float _maxLife = 6f;
        private float _elapsed;
        private int _penetrate = 1;
        private int _maxPenetrate = 1;
        private float _hitRadius = 0.4f;
        private bool _tileCollide = true;
        private bool _friendly = true;
        private bool _hostile;
        private int _extraUpdates;
        private float _hitCooldownSec = 0.17f;
        private int _bouncesLeft;
        private bool _returning;
        private bool _usesGravity = true;
        private SpriteRenderer _sr;
        private Sprite[] _frames;
        private Sprite[] _ownedRuntimeFrames;
        private int _fixedRandomFrame = -1;
        private bool _framePointsRight;

        public void SetSpriteFrames(Sprite[] frames) => _frames = frames;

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
            if (_ownedRuntimeFrames != null)
            {
                for (int i = 0; i < _ownedRuntimeFrames.Length; i++)
                    if (_ownedRuntimeFrames[i] != null) Destroy(_ownedRuntimeFrames[i]);
                _ownedRuntimeFrames = null;
            }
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
                _extraUpdates = Mathf.Clamp(def.extraUpdates, 0, 8);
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
            else if (_aiStyle == 161) { _life = 1f; _penetrate = -1; _tileCollide = false; _usesGravity = false; _extraUpdates = Mathf.Max(_extraUpdates, 1); _hitCooldownSec = 0.25f; }
            else if (_aiStyle == 165) { _life = 0.28f; _penetrate = -1; _tileCollide = false; _hitRadius = Mathf.Max(_hitRadius, 1.3f); }
            else if (_aiStyle == 99) { _life = 7f; _penetrate = -1; }
            else if (_aiStyle == 26 || _aiStyle == 62 || _aiStyle == 66) { _life = 60f; _penetrate = -1; _tileCollide = false; }
            else if (_aiStyle == 16) { _life = Mathf.Clamp(_life, 1.8f, 4f); _bouncesLeft = 4; }

            _maxLife = _life;
            if (_aiStyle == 8) _bouncesLeft = 5;
            _usesGravity = !RangedCombatRules.IsZeroGravityRangedProjectile(_projId, _aiStyle, _extraUpdates) &&
                           (_aiStyle == 1 || _aiStyle == 2 || _aiStyle == 10 || _aiStyle == 14 || _aiStyle == 15 || _aiStyle == 16 || _aiStyle == 33 || _aiStyle == 68 || _aiStyle == 93);

            transform.position = new Vector3(startPos.x, startPos.y, -0.15f);
            if (def != null && def.scale > 0f && !Mathf.Approximately(def.scale, 1f))
                transform.localScale = Vector3.one * Mathf.Clamp(def.scale, 0.5f, 2.5f);

            _sr = gameObject.AddComponent<SpriteRenderer>();
            int defFrameCount = (def != null && def.frameCount > 1) ? def.frameCount : (_projId == 85 ? 7 : 1);
            if ((_frames == null || _frames.Length == 0) && defFrameCount > 1 && sprite != null && sprite.texture != null && sprite.texture.height >= defFrameCount * 4)
            {
                Texture2D tex = sprite.texture;
                int fh = tex.height / defFrameCount;
                _ownedRuntimeFrames = new Sprite[defFrameCount];
                for (int i = 0; i < defFrameCount; i++)
                {
                    int yBot = tex.height - (i + 1) * fh;
                    _ownedRuntimeFrames[i] = Sprite.Create(tex, new Rect(0, yBot, tex.width, fh), new Vector2(0.5f, 0.5f), 16f);
                }
                _frames = _ownedRuntimeFrames;
            }
            if (_frames != null && _frames.Length > 0)
            {
                // Pew-matic Horn (968) & Cluster/Stynger shrapnel pick a random sprite variant; others animate sequentially
                if (_projId == 968 || _projId == 249 || _projId == 779 || _projId == 783 || _projId == 862 || _projId == 863)
                {
                    _fixedRandomFrame = Random.Range(0, _frames.Length);
                    sprite = _frames[_fixedRandomFrame];
                }
                else
                {
                    sprite = _frames[0];
                }
            }
            _sr.sprite = sprite;
            _sr.sortingOrder = 15;
            if (sprite != null)
                _framePointsRight = sprite.rect.width > sprite.rect.height * 1.15f;
            if (def != null && def.alpha > 0 && def.alpha < 255)
            {
                float a = Mathf.Clamp(1f - def.alpha / 255f, 0.25f, 1f);
                _sr.color = new Color(1f, 1f, 1f, a);
            }
            _originalDamage = _damage;
            _maxPenetrate = _penetrate;
            InitializeSummonDefaults(def);
            InitializeExpandedWeaponDefaults(def);
            if (_aiStyle == 161 && _sr != null)
                _sr.color = new Color(1f, 1f, 1f, 0f);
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
            if (!PreUpdateSummonAndSlots(dt))
                return;

            _life -= dt;
            _elapsed += dt;
            if (_life <= 0f)
            {
                if (_aiStyle == 16 || RangedCombatRules.IsRocketStyleExplosive(_projId) || _projId == 514)
                    Explode();
                else if (_projId == 444)
                    PopXenopopperBubble();
                else if (_projId == 442)
                    SpawnElectrosphereField(transform.position);
                Destroy(gameObject);
                return;
            }
            UpdateAnimatedProjectileSprite();

            TickHitCooldowns(dt);
            TickThreeTierImmunity(dt);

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
            if (_isBobber || IsFishingBobber(_projId, _aiStyle))
                return StepFishingBobberSimulation(dt);

            Vector3 cur = transform.position;

            if (TryStepExpandedWeaponAI(dt, cur, out bool expandedResult))
                return expandedResult;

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
            else if (_aiStyle == 161) // Rapier stab (AI_161_RapierStabs)
            {
                return StepRapierStabAI(dt);
            }
            else if (_aiStyle == 165) // Whip arc swing (AI_165_Whip)
            {
                return StepWhipAI(dt);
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
            else if (IsMinion || IsSentry || _aiStyle == 26 || _aiStyle == 62 || _aiStyle == 66 || _aiStyle == 67 || _aiStyle == 121 || _aiStyle == 130 || _aiStyle == 134 || _aiStyle == 137 || _aiStyle == 138 || _aiStyle == 53 || _aiStyle == 123)
            {
                return StepSummonOrSentryAI(dt);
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
                    {
                        // Vanilla Shimmer Arrow (1006): inverted gravity floats upward toward the sky!
                        if (_projId == 1006)
                            _vel.y = Mathf.Min(TerrariaPhysics.ProjectileMaxFallSpeed, _vel.y + projGrav * dt);
                        else
                            _vel.y = Mathf.Max(-TerrariaPhysics.ProjectileMaxFallSpeed, _vel.y - projGrav * dt);
                    }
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
                    if (HandleExpandedWeaponTileCollision(cur, next, tx, ty, out bool expandedCol))
                        return expandedCol;
                    if (_bouncesLeft > 0)
                    {
                        _bouncesLeft--;
                        int curTx = WorldMap.WorldToTileX(cur.x);
                        int curTy = WorldMap.WorldToTileY(cur.y);
                        if (curTx != tx && TileRules.IsSolid(_world, tx, curTy)) _vel.x = -_vel.x;
                        if (curTy != ty && TileRules.IsSolid(_world, curTx, ty)) _vel.y = -_vel.y;
                        // Chlorophyte Arrow (225) & Crystal Dart (477) smart-bounce toward nearest enemy!
                        if (_projId == 225 || _projId == 477)
                        {
                            var near = FindNearestEnemy(cur, 26f);
                            if (near != null && CanHitLine(cur, near.Center))
                                _vel = (near.Center - (Vector2)cur).normalized * Mathf.Max(14f, _vel.magnitude);
                        }
                        DustManager.SpawnColorBurst(cur, new Color(0.55f, 0.85f, 1f, 0.9f), 5, 3.5f);
                        return true;
                    }

                    // Terraria 1.4+: arrows/bullets/rockets shatter on solid impact without dropping ammo items back into the world
                    OnRangedProjectileTerminatedAt(cur);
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
                if (!CheckFriendlyHitsWithThreeTierImmunity(pos))
                    return false;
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
            ExplodeExpandedWeapon();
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

        private void UpdateAnimatedProjectileSprite()
        {
            if (_sr == null || _frames == null || _frames.Length <= 1 || _fixedRandomFrame >= 0 || IsHeldChannelTool)
                return;

            if (_projId == 85) // Flamethrower: progress 0..6 across lifetime with expanding scale & fade
            {
                float progress = Mathf.Clamp01(_elapsed / Mathf.Max(0.05f, _maxLife));
                int idx = Mathf.Clamp((int)(progress * _frames.Length), 0, _frames.Length - 1);
                _sr.sprite = _frames[idx];
                float sc = Mathf.Lerp(0.35f, 1.15f, progress);
                transform.localScale = Vector3.one * sc;
                _sr.color = new Color(1f, 0.85f, 0.55f, Mathf.Clamp01(1.15f - progress * 0.85f));
                return;
            }

            int frameIdx = ((int)(_elapsed * 16f)) % _frames.Length;
            _sr.sprite = _frames[frameIdx];
        }

        private void UpdateRotation()
        {
            Vector2 dir = _vel.sqrMagnitude > 0.01f ? _vel : _initialDir;
            float baseAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            if (_aiStyle == 161)
            {
                // Shortsword stab sprites point +45 deg (up-right); rotate -45 deg so tip aligns with stab direction.
                if (_sr != null) _sr.flipY = false;
                transform.rotation = Quaternion.Euler(0f, 0f, baseAngle - 45f);
                return;
            }
            if (_framePointsRight)
            {
                if (_sr != null) _sr.flipY = dir.x < 0f;
                transform.rotation = Quaternion.Euler(0f, 0f, baseAngle);
            }
            else
            {
                transform.rotation = Quaternion.Euler(0f, 0f, baseAngle - 90f);
            }
        }

        // =====================================================================
        // AI_161_RapierStabs (@ 0x1550b44)
        // =====================================================================

        private bool StepRapierStabAI(float subDt)
        {
            if (_player == null)
            {
                Destroy(gameObject);
                return false;
            }

            // StepSimulation runs (1 + _extraUpdates) times per frame with subDt = frameDt / (1 + _extraUpdates).
            // Multiplying subDt by (1 + _extraUpdates) restores frameDt so each substep advances 1 vanilla AI tick at 60Hz (120 AI ticks/s total when _extraUpdates == 1).
            Ai0 += subDt * 60f * (1 + _extraUpdates);
            if (Ai0 >= 16f)
            {
                Destroy(gameObject);
                return false;
            }

            float opacity = Mathf.Clamp01(Ai0 / 7f) * Mathf.Clamp01((16f - Ai0) / 4f);
            if (_sr != null)
                _sr.color = new Color(1f, 1f, 1f, opacity);

            Vector2 dir = _vel.sqrMagnitude > 0.001f ? _vel.normalized : _initialDir;
            float tilesPerTick = (_vel.magnitude / TerrariaPhysics.VelocityScale) / 16f;
            Vector2 center = _player.Center + dir * (tilesPerTick * Mathf.Max(0f, Ai0 - 1f));
            transform.position = new Vector3(center.x, center.y, -0.15f);
            UpdateRotation();
            CheckHitsAt(transform.position);
            return true;
        }

        // =====================================================================
        // 17.2.2 AI_165_Whip & FillWhipControlPoints (Quadratic Bezier Curve)
        // =====================================================================

        private bool StepWhipAI(float dt)
        {
            if (_player == null)
            {
                Destroy(gameObject);
                return false;
            }

            WhipTagCatalog.GetWhipSettings(_projId, out int segments, out float rangeMult);
            float timeToFlyOut = Mathf.Max(12f, (_extraUpdates + 1) * (_maxLife * 60f));
            Ai0 += dt * 60f * (_extraUpdates + 1);
            if (Ai0 >= timeToFlyOut)
            {
                Destroy(gameObject);
                return false;
            }

            FillWhipControlPoints(Ai0, timeToFlyOut, segments, rangeMult);
            Vector2 tip = _whipControlPoints.Count > 0 ? _whipControlPoints[_whipControlPoints.Count - 1] : _player.Center;
            transform.position = new Vector3(tip.x, tip.y, -0.15f);

            // Crack sound & dust burst at exact swing midpoint (@ 0x1551468)
            if (!_whipCrackPlayed && Ai0 >= timeToFlyOut * 0.5f)
            {
                _whipCrackPlayed = true;
                SoundManager.Play("Item_153", 0.65f, 0.06f);
                DustManager.SpawnColorBurst(tip, new Color(1f, 0.92f, 0.72f, 0.9f), 6, 4.5f);
            }

            UpdateRotation();
            CheckHitsAt(transform.position);
            return true;
        }

        /// <summary>
        /// Vanilla Projectile.FillWhipControlPoints (@ 0x14eaf90):
        /// Generates 3-point quadratic Bezier curve along whip swing arc scaled by player.WhipRangeMultiplier.
        /// </summary>
        public void FillWhipControlPoints(float currentTick, float timeToFlyOut, int segments, float rangeMultiplier)
        {
            _whipControlPoints.Clear();
            if (_player == null) return;

            float t = Mathf.Clamp01(currentTick / Mathf.Max(1f, timeToFlyOut));
            float effectiveRange = 8.5f * rangeMultiplier * _player.WhipRangeMultiplier;
            Vector2 origin = _player.Center;
            Vector2 forward = _initialDir.sqrMagnitude > 0.001f ? _initialDir.normalized : new Vector2(_player.Facing, 0f);
            Vector2 perp = new Vector2(-forward.y, forward.x) * _player.Facing;

            float reach = Mathf.Sin(t * Mathf.PI) * effectiveRange;
            float curlAngle = (1f - Mathf.Clamp01(t * 1.5f)) * Mathf.PI * 0.85f;
            Vector2 p0 = origin;
            Vector2 p1 = origin + forward * (reach * 0.55f) + perp * (Mathf.Sin(curlAngle) * effectiveRange * 0.32f);
            Vector2 p2 = origin + forward * reach + perp * (Mathf.Sin((t - 0.5f) * Mathf.PI) * effectiveRange * 0.18f);

            int count = Mathf.Max(6, segments);
            for (int i = 0; i <= count; i++)
            {
                float u = i / (float)count;
                float omt = 1f - u;
                Vector2 pt = omt * omt * p0 + 2f * omt * u * p1 + u * u * p2;
                _whipControlPoints.Add(pt);
            }
        }

        // 17.4.5 Paradigm 4: Sentry Turrets (AI_130 Flameburst / AI_137 Lightning Aura / AI_053 Sentry Targeting)
        private bool StepSentryAI(float dt)
        {
            _vel = Vector2.zero;
            Vector2 cur = transform.position;

            // AI_137 Lightning Aura continuous area damage (@ 0x15b1c5c)
            if (_aiStyle == 137 || (_projId >= ProjectileID.DD2LightningAuraT1 && _projId <= ProjectileID.DD2LightningAuraT3))
            {
                _hitRadius = 4.2f;
                CheckHitsAt(transform.position);
                return true;
            }

            // AI_130 Flameburst Tower T1/T2/T3 (@ 0x15acbd8 & 0x15ae514)
            bool isFlameTower = _projId == ProjectileID.DD2FlameBurstTowerT1 ||
                                _projId == ProjectileID.DD2FlameBurstTowerT2 ||
                                _projId == ProjectileID.DD2FlameBurstTowerT3;
            bool hasApprenticeSet = _player.HasApprenticeSetBonus;
            float maxRange = isFlameTower ? (hasApprenticeSet ? 84.375f : 56.25f) : 50f; // 1350px vs 900px

            EnemyEntity target = Sentry_FindTarget(cur, maxRange);
            if (Ai1 > 0f) Ai1 -= dt * 60f;
            if (target != null && Ai1 <= 0f)
            {
                float cooldownTicks = 60f;
                int shotId = ProjectileID.FrostBlastFriendly;
                float shotSpd = 34f;

                if (_projId == ProjectileID.DD2FlameBurstTowerT1)
                {
                    cooldownTicks = 80f; shotId = ProjectileID.DD2FlameBurstTowerT1Shot; shotSpd = 32f;
                }
                else if (_projId == ProjectileID.DD2FlameBurstTowerT2)
                {
                    cooldownTicks = 70f; shotId = ProjectileID.DD2FlameBurstTowerT2Shot; shotSpd = 36f;
                }
                else if (_projId == ProjectileID.DD2FlameBurstTowerT3)
                {
                    cooldownTicks = 60f; shotId = ProjectileID.DD2FlameBurstTowerT3Shot; shotSpd = 40f;
                }
                else if (_projId == ProjectileID.SpiderHiver)
                {
                    cooldownTicks = 75f; shotId = ProjectileID.SpiderEgg; shotSpd = 28f;
                }
                else if (_projId >= ProjectileID.DD2BallistraTowerT1 && _projId <= ProjectileID.DD2BallistraTowerT3)
                {
                    cooldownTicks = 96f; shotId = ProjectileID.DD2BallistraProj; shotSpd = 46f;
                }

                if (isFlameTower && hasApprenticeSet)
                    shotSpd *= 1.4f; // @ 0x15adfcc

                Ai1 = cooldownTicks;
                Vector2 dir = (target.Center - cur).normalized;
                var shot = _player.SpawnSubProjectile(shotId, cur + new Vector2(0f, 0.5f), dir * shotSpd, _damage, _knockBack);
                if (shot != null)
                    shot.IsSentryShot = true;
            }
            return true;
        }

        /// <summary>
        /// 17.4.5 Projectile.AI_053_HandleSentryNPCTargeting (@ 0x152706c):
        /// Locked target priority + Manhattan distance (|dx| + |dy|) with line-of-sight check.
        /// </summary>
        private EnemyEntity Sentry_FindTarget(Vector2 sentryPos, float maxRangeTiles)
        {
            EnemyEntity locked = _player != null ? _player.GetMinionAttackTargetEnemy() : null;
            if (locked != null && locked.IsAlive && Vector2.Distance(locked.Center, sentryPos) <= maxRangeTiles && CanHitLine(sentryPos, locked.Center))
                return locked;

            EnemyEntity best = null;
            float bestManhattan = maxRangeTiles * 1.5f;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive) continue;
                float manhattan = Mathf.Abs(e.Center.x - sentryPos.x) + Mathf.Abs(e.Center.y - sentryPos.y);
                if (manhattan < bestManhattan && Vector2.Distance(e.Center, sentryPos) <= maxRangeTiles && CanHitLine(sentryPos, e.Center))
                {
                    bestManhattan = manhattan;
                    best = e;
                }
            }
            return best;
        }

        // 17.4.4 Paradigm 3: Stardust Dragon Multi-Segment Linked Chain (AI_121_StardustDragon @ 0x1536180)
        private bool StepAI_121_StardustDragon(float dt)
        {
            _tileCollide = false;
            Vector2 cur = transform.position;
            Vector2 ownerCenter = _player.Center;

            if (_projId == ProjectileID.StardustDragon1)
            {
                // Head AI (@ 0x15367f0..0x1537144): teleport if > 2000 px (125 tiles)
                if (Vector2.Distance(cur, ownerCenter) > 125f)
                {
                    transform.position = new Vector3(ownerCenter.x, ownerCenter.y, -0.15f);
                    cur = ownerCenter;
                }

                // 3-tier targeting distances: locked <= 1400px (87.5t), auto <= 1000px (62.5t) from owner & <= 700px (43.75t) from head
                EnemyEntity target = null;
                EnemyEntity locked = _player.GetMinionAttackTargetEnemy();
                if (locked != null && Vector2.Distance(locked.Center, ownerCenter) <= 87.5f)
                {
                    target = locked;
                }
                else
                {
                    float bestD = 43.75f;
                    for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
                    {
                        var e = EnemyEntity.ActiveEnemies[i];
                        if (e == null || !e.IsAlive) continue;
                        if (Vector2.Distance(e.Center, ownerCenter) > 62.5f) continue;
                        float dHead = Vector2.Distance(e.Center, cur);
                        if (dHead < bestD) { bestD = dHead; target = e; }
                    }
                }

                Vector2 goal = target != null
                    ? target.Center
                    : ownerCenter + new Vector2(Mathf.Cos(Time.time * 2.4f) * 5.5f, 4.2f + Mathf.Sin(Time.time * 2.4f) * 2.5f);
                Vector2 toGoal = goal - cur;
                float targetSpeed = target != null ? 38f : 22f;
                _vel = Vector2.Lerp(_vel, toGoal.sqrMagnitude > 0.1f ? toGoal.normalized * targetSpeed : _vel, Mathf.Clamp01(dt * 7.5f));
                UpdateRotation();
                return true;
            }

            // Body (626/627) & Tail (628) follow predecessor by UUID in Ai0 (@ 0x1536594..0x1537204)
            int parentUuid = Mathf.RoundToInt(Ai0);
            ProjectileEntity parent = FindProjectileByUuid(parentUuid);
            if (parent == null || parent.Owner != _player ||
                parent.ProjId < ProjectileID.StardustDragon1 || parent.ProjId > ProjectileID.StardustDragon4)
            {
                Destroy(gameObject);
                return false;
            }

            ScaleMultiplier = parent.ScaleMultiplier;
            transform.localScale = Vector3.one * Mathf.Clamp(ScaleMultiplier, 0.8f, 1.8f);
            float segmentSpacing = 1.0f * ScaleMultiplier; // 16.0f * scale px = 1.0 * scale tiles
            Vector2 parentPos = parent.transform.position;
            Vector2 delta = parentPos - cur;
            float dist = delta.magnitude;
            if (dist > 0.001f)
            {
                Vector2 dir = delta / dist;
                Vector2 newPos = parentPos - dir * segmentSpacing;
                transform.position = new Vector3(newPos.x, newPos.y, -0.15f);
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }
            _vel = Vector2.zero;
            return true;
        }
    }
}
