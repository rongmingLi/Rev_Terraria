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
        public bool IsHeldChannelTool { get; private set; }

        private int _vilethornSegmentIndex;
        private bool _vilethornSpawnedNext;
        private float _crimsonRainTimer;
        private bool _crimsonCloudArrived;
        private SpriteRenderer _heldToolSr;
        private Sprite[] _heldToolFrames;
        private float _heldToolSoundTimer;
        private LineRenderer _laserDrillBeam;
        private bool _spritePointsRight;

        // Ranged ammo & special projectile state
        private bool _flareEmbedded;
        private bool _nailPinned;
        private EnemyEntity _pinnedEnemy;
        private Vector2 _pinnedOffset;
        private bool _ichorDartSplitDone;
        private bool _luminiteTrailSpawned;
        private float _cursedDartDripTimer;
        private EnemyEntity _latchedPiranhaTarget;

        public static bool IsDrillOrChainsawProjId(int projId)
        {
            switch (projId)
            {
                case 57: case 58: case 59: case 60: case 61: case 62:
                case 213: case 214: case 216: case 217: case 219: case 220:
                case 223: case 224: case 252: case 369: case 427: case 428:
                case 445: case 509: case 651:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsHeldRangedLauncherProjId(int projId) =>
            projId == 615 || projId == 630 || projId == 705 || projId == 714;

        private static bool IsFlareProjectile(int projId) =>
            projId == 163 || projId == 310 || (projId >= 1008 && projId <= 1011);

        private static bool IsProximityMineProjectile(int projId) =>
            projId == 135 || projId == 138 || projId == 141 || projId == 144 ||
            projId == 778 || projId == 782 || projId == 786 || projId == 789 ||
            projId == 792 || projId == 795 || projId == 798 || projId == 801;

        private int GetEffectiveArmorPenetration()
        {
            int pen = BonusArmorPenetration;
            if (_player != null)
                pen += _player.GetArmorPenetration(0);
            return pen;
        }

        private void InitializeExpandedWeaponDefaults(ProjectileDefinition def)
        {
            if (_aiStyle == 20 || _aiStyle == 75 || _aiStyle == 125 || IsDrillOrChainsawProjId(_projId))
            {
                if (_aiStyle != 75 && _aiStyle != 125) _aiStyle = 20;
                IsHeldChannelTool = true;
                _life = 3600f;
                _maxLife = 3600f;
                _penetrate = -1;
                _tileCollide = false;
                _usesGravity = false;
                _extraUpdates = 0;
                _heldToolSr = GetComponent<SpriteRenderer>();
                if (_heldToolSr != null)
                {
                    _heldToolSr.sortingOrder = 17;
                    Sprite sp = _heldToolSr.sprite;
                    if (_frames != null && _frames.Length > 1)
                    {
                        _heldToolFrames = _frames;
                        sp = _heldToolFrames[0];
                        _heldToolSr.sprite = sp;
                    }
                    else if (sp != null && sp.texture != null)
                    {
                        Texture2D tex = sp.texture;
                        int frameCount = _projId == 252 ? 4 : (_projId == 509 ? 2 : (_projId == 615 || _projId == 714 ? 7 : 1));
                        if (frameCount > 1 && tex.height >= frameCount * 16)
                        {
                            _heldToolFrames = new Sprite[frameCount];
                            int fh = tex.height / frameCount;
                            for (int i = 0; i < frameCount; i++)
                            {
                                int yBot = tex.height - (i + 1) * fh;
                                _heldToolFrames[i] = Sprite.Create(tex, new Rect(0, yBot, tex.width, fh), new Vector2(0.5f, 0.5f), 16f);
                            }
                            _ownedRuntimeFrames = _heldToolFrames;
                            sp = _heldToolFrames[0];
                            _heldToolSr.sprite = sp;
                        }
                    }
                    if (sp != null)
                    {
                        // Held bows (630 Phantasm, 705 DD2PhoenixBow) & horizontal guns (615 VortexBeater, 714 Celeb2) face +X in Terraria!
                        _spritePointsRight = IsHeldRangedLauncherProjId(_projId) || (sp.rect.width > sp.rect.height);
                    }
                }
                if (_projId == 445)
                {
                    var beamGo = new GameObject("LaserDrillBeam");
                    beamGo.transform.SetParent(transform, false);
                    _laserDrillBeam = beamGo.AddComponent<LineRenderer>();
                    _laserDrillBeam.positionCount = 2;
                    _laserDrillBeam.startWidth = 0.14f;
                    _laserDrillBeam.endWidth = 0.08f;
                    _laserDrillBeam.useWorldSpace = true;
                    _laserDrillBeam.sortingOrder = 16;
                    var sh = Shader.Find("Sprites/Default");
                    if (sh != null) _laserDrillBeam.material = new Material(sh);
                    _laserDrillBeam.startColor = new Color(0.35f, 1f, 0.65f, 0.9f);
                    _laserDrillBeam.endColor = new Color(0.2f, 0.95f, 1f, 0.75f);
                }
                return;
            }

            // Ranged Ammo & Special Projectile initialization
            switch (_projId)
            {
                case 5: // Jester's Arrow: straight flight, ~0.42s range
                    _usesGravity = false;
                    _life = 0.45f;
                    _maxLife = 0.45f;
                    _penetrate = -1;
                    break;
                case 36: // Meteor Shot: 1 bounce or 1 pierce
                    _bouncesLeft = 1;
                    _penetrate = 2;
                    break;
                case 85: // Flamethrower Flames: 7-frame expanding stream
                    _life = 0.45f;
                    _maxLife = 0.45f;
                    _penetrate = 4;
                    _usesGravity = false;
                    _hitRadius = 0.85f;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = 10;
                    break;
                case 90: // Crystal Bullet Shard
                    _life = 0.38f;
                    _maxLife = 0.38f;
                    _usesGravity = false;
                    _penetrate = 1;
                    break;
                case 117: // Marrow Bone Arrow
                    _penetrate = 2;
                    break;
                case 190: // Piranha Gun Mechanical Piranha
                    _life = 30f;
                    _maxLife = 30f;
                    _penetrate = -1;
                    _usesGravity = false;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = 8;
                    break;
                case 225: // Chlorophyte Arrow: 1 smart bounce
                    _bouncesLeft = 1;
                    break;
                case 311: // Candy Corn: 4 bounces
                    _bouncesLeft = 4;
                    _penetrate = 3;
                    break;
                case 312: // Jack 'O Lantern: 2 bounces then explode
                    _bouncesLeft = 2;
                    _penetrate = 1;
                    break;
                case 357: // Pulse Bow Bolt: zero gravity, 5 wall bounces, pierces
                    _usesGravity = false;
                    _bouncesLeft = 5;
                    _penetrate = 6;
                    break;
                case 443: // Electrosphere stationary AoE field
                    _vel = Vector2.zero;
                    _usesGravity = false;
                    _tileCollide = false;
                    _penetrate = -1;
                    _life = 4.0f;
                    _maxLife = 4.0f;
                    _hitRadius = 2.6f;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = 8;
                    break;
                case 444: // Xenopopper bubble: decelerates & pops after 0.38s
                    _usesGravity = false;
                    _tileCollide = false;
                    _penetrate = -1;
                    _friendly = false;
                    _life = 0.38f;
                    _maxLife = 0.38f;
                    break;
                case 477: // Crystal Dart: zero gravity, 5 smart ricochets
                    _usesGravity = false;
                    _bouncesLeft = 5;
                    _penetrate = 6;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = 10;
                    break;
                case 706: // Phantom Phoenix giant firebird
                    _usesGravity = false;
                    _tileCollide = false;
                    _penetrate = -1;
                    _life = 1.6f;
                    _maxLife = 1.6f;
                    _hitRadius = 1.8f;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = 10;
                    break;
                case 728: // Super Star Cannon star
                case 955: // Star Cannon star
                case 92:  // Holy Arrow HallowStar
                    _usesGravity = false;
                    _penetrate = _projId == 92 ? 2 : -1;
                    _tileCollide = _projId != 92;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = 10;
                    break;
                case 729: // Super Star Slash
                    _vel = Vector2.zero;
                    _usesGravity = false;
                    _tileCollide = false;
                    _penetrate = -1;
                    _life = 0.25f;
                    _maxLife = 0.25f;
                    _hitRadius = 2.0f;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = -1;
                    break;
                case 932: // Eventide Twilight Lance
                    _usesGravity = false;
                    _tileCollide = false;
                    _penetrate = 5;
                    _life = 0.65f;
                    _maxLife = 0.65f;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = 10;
                    break;
            }

            if (IsFlareProjectile(_projId))
            {
                _life = 600f; // 10 minutes lit on wall
                _maxLife = 600f;
                _penetrate = -1;
                _usesGravity = true;
                UsesLocalImmunity = true;
                LocalHitCooldownTicks = 20;
                return;
            }

            if (IsProximityMineProjectile(_projId))
            {
                _life = 60f;
                _maxLife = 60f;
                _bouncesLeft = 3;
                _usesGravity = true;
                return;
            }

            if (RangedCombatRules.IsRocketStyleExplosive(_projId) && _usesGravity)
            {
                // Grenade Launcher grenades bounce before exploding
                _bouncesLeft = 3;
                _life = Mathf.Clamp(_life, 2.2f, 3.5f);
                _maxLife = _life;
                return;
            }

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

            // 1:1 Vanilla AI_020 / AI_075 Held Drills, Chainsaws, Jackhammers & Channeled Ranged Launchers (Phantasm/VortexBeater/DD2PhoenixBow/Celeb2)
            if (IsHeldChannelTool)
            {
                if (_player == null || !_player.IsChannelingTool(SourceItemId))
                {
                    Destroy(gameObject);
                    simResult = false;
                    return true;
                }

                _life = 3600f;
                Vector2 aimTarget = TargetWorldPos;
                if (_camera == null) _camera = Camera.main;
                if (_camera != null)
                {
                    Vector2 mp = TerrariaInput.MousePosition;
                    aimTarget = _camera.ScreenToWorldPoint(new Vector3(mp.x, mp.y, -_camera.transform.position.z));
                }
                Vector2 aimDir = aimTarget - _player.Center;
                if (aimDir.sqrMagnitude < 0.001f) aimDir = new Vector2(_player.Facing, 0f);
                aimDir.Normalize();
                _initialDir = aimDir;

                bool isRangedHeld = IsHeldRangedLauncherProjId(_projId);
                float holdOutTiles = isRangedHeld
                    ? ((_projId == 630 || _projId == 705) ? 0.55f : 0.72f)
                    : (_projId == 445 ? (9.5f / 16f) : (_projId == 651 ? 0.65f : (19f / 16f)));
                Vector2 jitter = (_projId == 651 || _projId == 630 || _projId == 705)
                    ? Vector2.zero
                    : new Vector2(Random.Range(-0.04f, 0.04f), Random.Range(-0.04f, 0.04f));
                Vector2 pos = _player.Center + new Vector2(0f, 0.06f * _player.GravDir) + aimDir * holdOutTiles + jitter;
                transform.position = new Vector3(pos.x, pos.y, -0.18f);

                float angleDeg = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;
                if (_spritePointsRight)
                {
                    if (_heldToolSr != null)
                    {
                        _heldToolSr.flipX = false;
                        _heldToolSr.flipY = aimDir.x < 0f;
                    }
                    transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
                }
                else
                {
                    if (_heldToolSr != null)
                        _heldToolSr.flipX = _player.Facing < 0;
                    transform.rotation = Quaternion.Euler(0f, 0f, angleDeg - 90f);
                }

                if (_heldToolFrames != null && _heldToolFrames.Length > 1 && _heldToolSr != null)
                {
                    int frameIdx = ((int)(_elapsed * 18f)) % _heldToolFrames.Length;
                    _heldToolSr.sprite = _heldToolFrames[frameIdx];
                }

                if (_laserDrillBeam != null)
                {
                    _laserDrillBeam.SetPosition(0, pos + aimDir * 0.45f);
                    _laserDrillBeam.SetPosition(1, aimTarget);
                }

                if (!isRangedHeld && _projId != 651)
                {
                    _heldToolSoundTimer -= dt;
                    if (_heldToolSoundTimer <= 0f)
                    {
                        _heldToolSoundTimer = 20f / 60f;
                        SoundManager.Play(_projId == 445 ? "Item_15" : "Item_22", 0.45f, 0.05f);
                    }
                    simResult = CheckHitsAt(transform.position);
                }
                return true;
            }

            // Nail Gun (514) pinned to enemy or tile waiting to detonate!
            if (_projId == 514 && _nailPinned)
            {
                _vel = Vector2.zero;
                if (_pinnedEnemy != null && _pinnedEnemy.IsAlive)
                    transform.position = new Vector3(_pinnedEnemy.Center.x + _pinnedOffset.x, _pinnedEnemy.Center.y + _pinnedOffset.y, -0.15f);
                return true;
            }

            // Flare Gun flares embedded in solid tiles: stay lit, emit colored sparks, burn touching enemies
            if (IsFlareProjectile(_projId) && _flareEmbedded)
            {
                _vel = Vector2.zero;
                if (Random.value < dt * 14f)
                {
                    Color fc = _projId == 310 ? new Color(0.3f, 0.65f, 1f, 0.95f)
                             : (_projId == 1009 ? new Color(0.45f, 1f, 0.3f, 0.95f)
                             : (_projId == 1011 ? new Color(0.9f, 0.55f, 1f, 0.95f)
                             : new Color(1f, 0.35f, 0.25f, 0.95f)));
                    DustManager.SpawnColorBurst(cur, fc, 1, 2.2f);
                }
                simResult = CheckHitsAt(cur);
                return true;
            }

            // Xenopopper bubble (444): smoothly decelerates in air before popping into a bullet
            if (_projId == 444)
            {
                _vel *= Mathf.Pow(0.86f, dt * 60f);
                return true;
            }

            // Stationary AoE fields: Electrosphere (443) & Super Star Slash (729)
            if (_projId == 443 || _projId == 729)
            {
                _vel = Vector2.zero;
                if (_projId == 443) transform.Rotate(0f, 0f, 240f * dt);
                simResult = CheckHitsAt(cur);
                return true;
            }

            // Piranha Gun (190): latches onto enemy while mouse button held, switches to next enemy if target dies!
            if (_projId == 190)
            {
                if (_player == null || !TerrariaInput.GetAction(InputActionId.UseItem))
                {
                    if (_player != null)
                    {
                        Vector2 toP = _player.Center - (Vector2)cur;
                        if (toP.magnitude < 1.3f) { Destroy(gameObject); simResult = false; return true; }
                        _vel = toP.normalized * 32f;
                        _tileCollide = false;
                        UpdateRotation();
                        return false;
                    }
                    Destroy(gameObject);
                    simResult = false;
                    return true;
                }
                _life = 10f;
                if (_latchedPiranhaTarget != null && !_latchedPiranhaTarget.IsAlive)
                {
                    _latchedPiranhaTarget = FindNearestEnemy(cur, 18f);
                }
                if (_latchedPiranhaTarget != null && _latchedPiranhaTarget.IsAlive)
                {
                    transform.position = new Vector3(_latchedPiranhaTarget.Center.x, _latchedPiranhaTarget.Center.y, -0.16f);
                    _vel = Vector2.zero;
                    simResult = CheckHitsAt(transform.position);
                    return true;
                }
                UpdateRotation();
                return false;
            }

            // Luminite Arrow (639): spawns delayed ghostly trail arrow (640) along exact original trajectory!
            if (_projId == 639 && !_luminiteTrailSpawned && _elapsed >= 0.14f && _player != null)
            {
                _luminiteTrailSpawned = true;
                Vector2 spawnBack = (Vector2)cur - _initialDir * 4.5f;
                _player.SpawnSubProjectile(640, spawnBack, _vel * 0.95f, Mathf.Max(1, _damage / 2), _knockBack * 0.5f);
            }

            // Cursed Dart (478): drips CursedDartFlame (480) downward while flying!
            if (_projId == 478 && _player != null)
            {
                _cursedDartDripTimer += dt;
                if (_cursedDartDripTimer >= 0.12f)
                {
                    _cursedDartDripTimer = 0f;
                    _player.SpawnSubProjectile(480, cur, new Vector2(_vel.x * 0.15f, -10f), Mathf.Max(1, _damage / 2), 0.5f);
                }
            }

            // Ichor Dart (479): splits into 3 golden darts mid-flight after 0.22s!
            if (_projId == 479 && !_ichorDartSplitDone && _elapsed >= 0.22f && _player != null)
            {
                _ichorDartSplitDone = true;
                Vector2 baseVel = _vel;
                for (int s = -1; s <= 1; s += 2)
                {
                    float rad = s * 11f * Mathf.Deg2Rad;
                    float c = Mathf.Cos(rad), sn = Mathf.Sin(rad);
                    Vector2 sv = new Vector2(baseVel.x * c - baseVel.y * sn, baseVel.x * sn + baseVel.y * c);
                    var child = _player.SpawnSubProjectile(479, cur, sv, Mathf.Max(1, Mathf.RoundToInt(_damage * 0.75f)), _knockBack);
                    if (child != null) child._ichorDartSplitDone = true;
                }
            }

            // Homing ranged projectiles: Chlorophyte Bullet (207), Vortex Beater Rocket (616), Phantasm Arrow (631)
            if (_projId == 207 || _projId == 616 || _projId == 631)
            {
                EnemyEntity target = FindNearestEnemy(cur, _projId == 207 ? 24f : 32f);
                if (target != null && CanHitLine(cur, target.Center))
                {
                    float curSpd = Mathf.Max(18f, _vel.magnitude);
                    Vector2 desired = (target.Center - (Vector2)cur).normalized * curSpd;
                    float turnRate = _projId == 207 ? 14f : 9f;
                    _vel = Vector2.Lerp(_vel, desired, Mathf.Clamp01(dt * turnRate));
                }
                UpdateRotation();
                return false;
            }

            // Hellwing Bat (485): sinusoidal bat flight wave
            if (_projId == 485)
            {
                Vector2 perp = new Vector2(-_initialDir.y, _initialDir.x);
                _vel = _initialDir * Mathf.Max(14f, _vel.magnitude) + perp * (Mathf.Cos(_elapsed * 18f) * 4.5f);
                UpdateRotation();
                return false;
            }

            // Proximity Mines (135, 138, 141, 144): decelerate to rest & cloak until enemy steps near!
            if (IsProximityMineProjectile(_projId))
            {
                _vel.x *= Mathf.Pow(0.92f, dt * 60f);
                if (_vel.sqrMagnitude < 0.8f && _sr != null)
                    _sr.color = new Color(1f, 1f, 1f, 0.35f);
                simResult = CheckExplosiveEnemyDetonation(cur);
                if (!simResult) return true;
                return false;
            }

            // Spear thrust & retract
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

            // Crimson Rod cloud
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

            // Demon Scythe
            if (_aiStyle == 18)
            {
                float accel = _elapsed < 0.35f ? 2.5f : 28f;
                float spd = Mathf.Min(30f, _vel.magnitude + accel * dt);
                Vector2 dir = _vel.sqrMagnitude > 0.001f ? _vel.normalized : _initialDir;
                _vel = dir * spd;
                transform.Rotate(0f, 0f, 1080f * dt);
                return false;
            }

            // Spiky Balls & Molotov Fire (aiStyle 14)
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

            if (_aiStyle == 16 && IsExplosiveStuck)
            {
                _vel = Vector2.zero;
                simResult = CheckExplosiveEnemyDetonation(cur);
                return true;
            }

            return false;
        }

        private void OnFriendlyProjectileHitEnemy(EnemyEntity enemy, Vector3 hitPos)
        {
            if (enemy == null) return;

            // 1. Apply 1:1 ranged/ammo debuffs (OnFire, Frostburn, CursedInferno, Ichor, Venom, ShadowFlame, BetsysCurse, Midas, Confused)
            if (RangedCombatRules.TryGetProjectileDebuff(_projId, out int buffId, out float durSec))
            {
                enemy.ApplyDebuff(buffId, durSec);
            }

            // 2. Piranha Gun (190) latches onto struck enemy
            if (_projId == 190 && enemy.IsAlive)
            {
                _latchedPiranhaTarget = enemy;
            }

            // 3. Holy Arrow (91) summons 2 falling HallowStars (92) from the sky!
            if (_projId == 91 && _player != null)
            {
                for (int s = 0; s < 2; s++)
                {
                    Vector2 sky = new Vector2(hitPos.x + Random.Range(-4.5f, 4.5f), hitPos.y + Random.Range(24f, 30f));
                    Vector2 toHit = ((Vector2)hitPos + new Vector2(Random.Range(-1f, 1f), 0f) - sky).normalized * 42f;
                    _player.SpawnSubProjectile(92, sky, toHit, Mathf.Max(1, _damage / 2), 1f);
                }
            }
            // 4. Super Star Cannon (728) spawns SuperStarSlash (729) on hit!
            else if (_projId == 728 && _player != null)
            {
                _player.SpawnSubProjectile(729, enemy.Center, Vector2.zero, Mathf.Max(1, Mathf.RoundToInt(_damage * 0.75f)), 1f);
            }
            // 5. Phantasm volley flag (Ai1 == 3540): spawns homing PhantasmArrow (631) toward struck target!
            else if (Mathf.Approximately(Ai1, 3540f) && _player != null)
            {
                Ai1 = 0f;
                Vector2 dir = (enemy.Center - _player.Center).normalized;
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
                _player.SpawnSubProjectile(631, _player.Center, dir * 48f, Mathf.Max(1, _damage / 3), 1f);
            }
            // 6. Party Bullet (284): confetti burst
            else if (_projId == 284)
            {
                DustManager.SpawnColorBurst(hitPos, new Color(1f, 0.45f, 0.85f, 0.95f), 10, 6f);
            }
        }

        private void PinNailToEnemy(EnemyEntity enemy)
        {
            _nailPinned = true;
            _friendly = false;
            _tileCollide = false;
            _usesGravity = false;
            _pinnedEnemy = enemy;
            _pinnedOffset = (Vector2)transform.position - enemy.Center;
            _life = 1.0f;
            _vel = Vector2.zero;
        }

        private void SteerRicochetTowardNextEnemy(EnemyEntity justHit)
        {
            EnemyEntity best = null;
            float bestD = 24f * 24f;
            Vector2 cur = transform.position;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive || e == justHit) continue;
                float d2 = (e.Center - cur).sqrMagnitude;
                if (d2 < bestD && CanHitLine(cur, e.Center)) { bestD = d2; best = e; }
            }
            if (best != null)
                _vel = (best.Center - cur).normalized * Mathf.Max(18f, _vel.magnitude);
            else
                _vel = -_vel;
        }

        private void PopXenopopperBubble()
        {
            if (_player == null) return;
            int bulletProj = Mathf.RoundToInt(Ai1) > 0 ? Mathf.RoundToInt(Ai1) : ProjectileID.Bullet;
            float spd = Ai0 > 1f ? Ai0 : 42f;
            Vector2 cur = transform.position;
            Vector2 dir = (TargetWorldPos - cur);
            if (dir.sqrMagnitude < 0.01f) dir = new Vector2(_player.Facing, 0f);
            dir.Normalize();
            SoundManager.Play("Item_96", 0.5f, 0.06f);
            DustManager.SpawnColorBurst(cur, new Color(0.55f, 0.9f, 1f, 0.9f), 5, 3f);
            _player.SpawnSubProjectile(bulletProj, cur, dir * spd, _damage, _knockBack);
        }

        private void SpawnElectrosphereField(Vector2 pos)
        {
            if (_player == null) return;
            SoundManager.Play("Item_94", 0.55f, 0.05f);
            _player.SpawnSubProjectile(443, pos, Vector2.zero, _damage, 0.5f);
        }

        private void OnRangedProjectileTerminatedAt(Vector3 pos)
        {
            if (_projId == 89 && _player != null) // Crystal Bullet -> 3 Crystal Shards (90)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector2 v = Random.insideUnitCircle.normalized * Random.Range(10f, 16f);
                    _player.SpawnSubProjectile(90, pos, v, Mathf.Max(1, _damage / 2), 0f);
                }
            }
            else if (_projId == 469 && _player != null) // The Bee's Knees BeeArrow -> 2..3 homing Bees
            {
                int count = Random.Range(2, 4);
                for (int i = 0; i < count; i++)
                {
                    Vector2 v = new Vector2(Random.Range(-7f, 7f), Random.Range(-4f, 7f));
                    _player.SpawnSubProjectile(ProjectileID.Bee, pos, v, Mathf.Max(1, _damage / 2), 0.5f);
                }
            }
            else if (_projId == 442) // Electrosphere Missile -> stationary Electrosphere (443)
            {
                SpawnElectrosphereField(pos);
            }
            else if (_projId == 284) // Party Bullet confetti
            {
                DustManager.SpawnColorBurst(pos, new Color(1f, 0.5f, 0.85f, 0.95f), 8, 5f);
            }
            else if (RangedCombatRules.IsRocketStyleExplosive(_projId))
            {
                ExplodeExpandedWeapon();
            }
        }

        private bool CheckExplosiveEnemyDetonation(Vector3 pos)
        {
            if (!IsGrenadeStyleProjectile(_projId) && !IsProximityMineProjectile(_projId)) return true;
            float triggerDist = IsProximityMineProjectile(_projId) ? 2.2f : _hitRadius;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive) continue;
                if (Vector2.Distance(pos, e.Center) <= triggerDist + Mathf.Max(e.HalfWidth, e.Height * 0.5f))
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

            // Flares embed into solid tiles on contact!
            if (IsFlareProjectile(_projId))
            {
                _flareEmbedded = true;
                _vel = Vector2.zero;
                transform.position = new Vector3(Mathf.Lerp(cur.x, next.x, 0.65f), Mathf.Lerp(cur.y, next.y, 0.65f), -0.15f);
                return true;
            }

            // Nail Gun (514) sticks into solid tiles and explodes after 1.0s!
            if (_projId == 514)
            {
                _nailPinned = true;
                _friendly = false;
                _tileCollide = false;
                _usesGravity = false;
                _vel = Vector2.zero;
                _life = 1.0f;
                return true;
            }

            // Sandgun & Falling Gravity Sand/Silt/Slush projectiles place their block on landing (or drop item if obstructed)
            if (_projId is ProjectileID.SandBallGun or ProjectileID.EbonsandBallGun or ProjectileID.PearlSandBallGun or ProjectileID.CrimsandBallGun or
                ProjectileID.SandBallFalling or ProjectileID.EbonsandBallFalling or ProjectileID.PearlSandBallFalling or ProjectileID.CrimsandBallFalling or
                ProjectileID.SiltBall or ProjectileID.SlushBall)
            {
                ushort sandTile = _projId switch
                {
                    ProjectileID.EbonsandBallGun or ProjectileID.EbonsandBallFalling => TileID.Ebonsand,
                    ProjectileID.PearlSandBallGun or ProjectileID.PearlSandBallFalling => TileID.Pearlsand,
                    ProjectileID.CrimsandBallGun or ProjectileID.CrimsandBallFalling => TileID.Crimsand,
                    ProjectileID.SiltBall => TileID.Silt,
                    ProjectileID.SlushBall => TileID.Slush,
                    _ => TileID.Sand
                };
                int placeTx = WorldMap.WorldToTileX(cur.x);
                int placeTy = WorldMap.WorldToTileY(cur.y);
                if (_world != null && _world.InBounds(placeTx, placeTy))
                {
                    // If landing spot is solid, step up 1 tile to settle on top of the hit surface
                    if (_world.IsActive(placeTx, placeTy) && TileRules.IsSolid(_world, placeTx, placeTy) && placeTy > 2)
                        placeTy--;

                    bool canPlace = !_world.IsActive(placeTx, placeTy) ||
                                    TileRules.IsCuttablePlant(_world.GetTileType(placeTx, placeTy));
                    if (canPlace)
                    {
                        _world.SetTile(placeTx, placeTy, sandTile, active: true);
                        TileFraming.FrameNeighborhood(_world, placeTx, placeTy);
                        _worldCtrl?.NotifyLightingChangedAround(placeTx, placeTy);
                    }
                    else
                    {
                        // Vanilla behavior: sand falling onto torches/tracks/chests breaks into its item drop
                        int dropItem = TileRules.GetDropItemForTile(sandTile);
                        if (dropItem > 0)
                            _worldCtrl?.SpawnDrop(dropItem, 1, new Vector2(WorldMap.TileToWorldX(placeTx), WorldMap.TileToWorldY(placeTy)));
                    }
                }
                Destroy(gameObject);
                colResult = false;
                return true;
            }

            // Rolling Cactus (727): bounces and rolls along desert floors/slopes, shattering into 8 RollingCactusSpike (763) on wall impact or after 4 bounces
            if (_projId == ProjectileID.RollingCactus)
            {
                int curTx = WorldMap.WorldToTileX(cur.x);
                int curTy = WorldMap.WorldToTileY(cur.y);
                bool hitWall = curTx != tx && TileRules.IsSolid(_world, tx, curTy);
                bool hitFloorOrCeil = curTy != ty && TileRules.IsSolid(_world, curTx, ty);

                if (hitFloorOrCeil && !hitWall && _bouncesLeft > 0)
                {
                    _bouncesLeft--;
                    _vel.y = Mathf.Max(5.5f, Mathf.Abs(_vel.y) * 0.58f);
                    if (Mathf.Abs(_vel.x) < 4.5f)
                        _vel.x = (_vel.x >= 0f ? 1f : -1f) * 8.5f;
                    DustManager.SpawnTileDust(curTx, curTy, TileID.Cactus, 5);
                    colResult = true;
                    return true;
                }

                // Shatter into radial RollingCactusSpike burst (vanilla RollingCactus shatter)
                DustManager.SpawnTileDust(curTx, curTy, TileID.Cactus, 14);
                if (WiringSystem.TrapProjectileManager != null)
                {
                    int spikeDmg = Mathf.Max(15, _damage / 2);
                    for (int s = 0; s < 8; s++)
                    {
                        float ang = (s * 45f + UnityEngine.Random.Range(-10f, 10f)) * Mathf.Deg2Rad;
                        Vector2 sDir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                        WiringSystem.TrapProjectileManager.SpawnHostileProjectile(
                            ProjectileID.RollingCactusSpike, cur, sDir * UnityEngine.Random.Range(11f, 16f), spikeDmg);
                    }
                }
                Destroy(gameObject);
                colResult = false;
                return true;
            }

            // Rockets (non-grenade, non-mine) detonate immediately on solid tile impact!
            if (RangedCombatRules.IsRocketStyleExplosive(_projId) && !_usesGravity)
            {
                ExplodeExpandedWeapon();
                Destroy(gameObject);
                colResult = false;
                return true;
            }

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
                if (IsLiquidBomb(_projId))
                {
                    ExplodeExpandedWeapon();
                    Destroy(gameObject);
                    colResult = false;
                    return true;
                }
                if (IsStickyExplosive(_projId))
                {
                    _vel = Vector2.zero;
                    IsExplosiveStuck = true;
                    return true;
                }
                // Grenade Launcher grenades & Proximity Mines bounce; Rocket projectiles explode immediately
                if (_bouncesLeft > 0)
                {
                    _bouncesLeft--;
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
                ExplodeExpandedWeapon();
                Destroy(gameObject);
                colResult = false;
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

        private static bool IsGrenadeStyleProjectile(int projId) =>
            projId == ProjectileID.Grenade || projId == ProjectileID.StickyGrenade ||
            projId == ProjectileID.BouncyGrenade || projId == ProjectileID.Beenade ||
            projId == 133 || projId == 136 || projId == 139 || projId == 142 ||
            projId == 777 || projId == 781 || projId == 794 || projId == 797;

        private static bool ExplosiveBreaksTiles(int projId, out int radius)
        {
            if (RangedCombatRules.RocketBreaksTiles(projId, out radius))
                return true;
            if (projId == ProjectileID.Dynamite || projId == ProjectileID.StickyDynamite || projId == ProjectileID.BouncyDynamite)
            {
                radius = 7;
                return true;
            }
            if (projId == ProjectileID.Bomb || projId == ProjectileID.StickyBomb || projId == ProjectileID.BouncyBomb ||
                projId == ProjectileID.ScarabBomb || projId == ProjectileID.BombFish)
            {
                radius = 4;
                return true;
            }
            radius = 3;
            return false;
        }

        private void ExplodeExpandedWeapon()
        {
            Vector2 center = transform.position;
            if (IsLiquidBomb(_projId))
            {
                Color liquidBurst = _projId switch
                {
                    ProjectileID.LavaBomb => new Color(1f, 0.42f, 0.12f, 1f),
                    ProjectileID.HoneyBomb => new Color(0.98f, 0.72f, 0.16f, 1f),
                    ProjectileID.DryBomb => new Color(0.85f, 0.85f, 0.88f, 0.9f),
                    _ => new Color(0.38f, 0.72f, 1f, 1f)
                };
                DustManager.SpawnColorBurst(center, liquidBurst, 16, 6.5f);
                SoundManager.PlaySplash(_projId != ProjectileID.DryBomb);
                if (_world != null)
                    ApplyRocketLiquidEffect(WorldMap.WorldToTileX(center.x), WorldMap.WorldToTileY(center.y));
                return;
            }
            bool breaksTiles = ExplosiveBreaksTiles(_projId, out int blastRadius);
            bool isMiniNuke = _projId >= 793 && _projId <= 798 || _projId == 808 || _projId == 809;
            if (isMiniNuke) blastRadius = 7;
            float dmgRadius = (_projId == 286 || _projId == 41 || _projId == 514) ? 2.6f : (blastRadius + 1.5f);

            Color burstCol = (_projId >= 715 && _projId <= 718)
                ? new Color(1f, 0.45f, 0.9f, 1f)
                : new Color(1f, 0.55f, 0.15f, 1f);
            if (_projId == ProjectileID.PartyGirlGrenade) SpawnConfettiBurst(center);
            else if (IsHandGrenade(_projId)) DustManager.SpawnExplosion(center, 8f, burstCol, new Color(0.44f, 0.44f, 0.44f, 0.85f));
            else DustManager.SpawnColorBurst(center, burstCol, 18, 8.5f);
            SoundManager.Play("Item_14", 0.6f, 0.07f);

            // Beenade releases homing friendly Bees
            if (_projId == ProjectileID.Beenade && _player != null)
            {
                int beeCount = Random.Range(8, 13);
                for (int i = 0; i < beeCount; i++)
                {
                    Vector2 v = new Vector2(Random.Range(-9f, 9f), Random.Range(-4f, 9f));
                    _player.SpawnSubProjectile(ProjectileID.Bee, center, v, Mathf.Max(12, _damage / 2), 0.5f);
                }
            }
            // Stynger (246) spawns 3..5 explosive Stynger Shrapnel (249)!
            else if (_projId == 246 && _player != null)
            {
                int shrapnel = Random.Range(3, 6);
                for (int i = 0; i < shrapnel; i++)
                {
                    Vector2 v = new Vector2(Random.Range(-8f, 8f), Random.Range(3f, 10f));
                    _player.SpawnSubProjectile(249, center, v, Mathf.Max(1, Mathf.RoundToInt(_damage * 0.7f)), _knockBack * 0.5f);
                }
            }
            // Cluster Rockets (776..778, 780..782, 803, 804) spawn 6 ClusterFragments!
            else if ((_projId >= 776 && _projId <= 778 || _projId >= 780 && _projId <= 782 || _projId == 803 || _projId == 804) && _player != null)
            {
                int fragId = (_projId >= 780 && _projId <= 782 || _projId == 804) ? 783 : 779;
                for (int i = 0; i < 6; i++)
                {
                    Vector2 v = new Vector2(Random.Range(-9f, 9f), Random.Range(4f, 11f));
                    _player.SpawnSubProjectile(fragId, center, v, Mathf.Max(1, _damage / 2), _knockBack * 0.5f);
                }
            }

            // AOE enemy damage
            int armorPen = GetEffectiveArmorPenetration();
            int aoeBase = (IsHandGrenade(_projId) || _projId == 286 || _projId == 41 || _projId == 514 || RangedCombatRules.IsRocketStyleExplosive(_projId))
                ? _damage
                : Mathf.Max(60, _damage);
            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive) continue;
                if (IsHandGrenade(_projId) ? IsInBombBlast(center, e.Center, e.HalfWidth, e.Height) :
                    Vector2.Distance(center, e.Center) <= dmgRadius)
                {
                    float kbDir = e.Center.x >= center.x ? 1f : -1f;
                    e.TakeDamage(aoeBase, kbDir, Mathf.Max(4f, _knockBack), false, armorPen);
                }
            }

            if (_world == null) return;
            int cx = WorldMap.WorldToTileX(center.x);
            int cy = WorldMap.WorldToTileY(center.y);

            ApplyRocketLiquidEffect(cx, cy);

            if (!breaksTiles) { DungeonHabitat.BreakCrackedBricksInGrenadeBlast(_world, _projId, cx, cy); return; }

            if (_projId == ProjectileID.ScarabBomb)
            {
                Vector2 dir = _player != null ? (center - _player.Center) : _initialDir;
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.down;
                dir.Normalize();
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
            if (DungeonHabitat.TryBreakCrackedBrick(_world, x, y) || TileRules.GetRequiredPickPower(t) >= 65) return;
            if (!TileRules.CanKillTile(_world, x, y)) return;
            var interaction = _player != null ? _player.GetComponent<PlayerInteraction>() : null;
            BlastTerrainCell(_world, x, y, false, false, interaction, _worldCtrl);
        }
    }
}
