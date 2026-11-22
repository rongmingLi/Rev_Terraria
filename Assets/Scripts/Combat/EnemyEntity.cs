using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public enum EnemyKind
    {
        GreenSlime,
        BlueSlime,
        Zombie,
        DemonEye,
        Skeleton,
        CaveBat,
        ServantOfCthulhu,
        EyeOfCthulhu
    }

    /// <summary>
    /// Vanilla-aligned enemy entity supporting:
    /// - aiStyle 1 (Slime hopping), aiStyle 3 (Zombie walking + obstacle jump), aiStyle 2 (Demon Eye flying)
    /// - Swept tile collision, knockback, hit flash, floating damage numbers, contact damage, and drops.
    /// </summary>
    public class EnemyEntity : MonoBehaviour
    {
        public static readonly List<EnemyEntity> ActiveEnemies = new List<EnemyEntity>();
        public static EnemyEntity ActiveBoss { get; private set; }
        public static string LastEndedBossName { get; private set; }
        public static bool LastEndedBossDefeated { get; private set; }

        private EnemyManager _manager;

        private WorldMap _world;
        private TerrariaWorldController _worldCtrl;
        private PlayerController2D _player;
        private SpriteRenderer _sr;
        private Sprite[] _frames;

        private EnemyKind _kind;
        private int _npcId;
        private int _aiStyle = 1;
        private int _hp;
        private int _maxHp;
        private int _damage;
        private int _defense;
        private float _knockBackResist = 1f;
        private bool _noGravity;
        private bool _noTileCollide;
        private bool _isBoss;
        private float _coinValue;
        private float _npcSlots = 1f;
        private string _displayName;
        private float _halfW = 0.75f;
        private float _height = 1.5f;
        private Color _baseTint = Color.white;

        private Vector2 _vel;
        private bool _grounded;
        private int _facing = 1;
        private float _aiTimer;
        private float _animTimer;
        private float _hitFlashTimer;
        private float _immuneTimer;
        private float _knockbackTimer;
        private float _stuckTimer;
        private float _unstickTimer;
        private int _unstickDir;

        private int _bossPhase = 1;
        private int _bossState; // 0: hover/summon, 1: dash, 2: flee
        private int _bossDashCount;
        private float _bossSummonTimer;
        private Vector2 _bossDashDir;

        public int EntityId => GetHashCode();
        public int NpcId => _npcId;
        public int AiStyle => _aiStyle;
        public float NpcSlots => _npcSlots;
        public bool IsAlive => _hp > 0;
        public bool IsBoss => _isBoss;
        public string DisplayName => !string.IsNullOrEmpty(_displayName) ? _displayName : _kind.ToString();
        public int Hp => _hp;
        public int MaxHp => _maxHp;
        public int Defense => _defense;
        public float CoinValue => _coinValue;
        public Vector2 Center => new Vector2(transform.position.x, transform.position.y + _height * 0.5f);
        public float HalfWidth => _halfW;
        public float Height => _height;

        private void OnEnable()
        {
            ActiveEnemies.Add(this);
        }

        private void OnDisable()
        {
            ActiveEnemies.Remove(this);
            if (ActiveBoss == this)
                ActiveBoss = null;
        }

        public void InitializeFromNpcId(
            int npcId,
            WorldMap world,
            TerrariaWorldController worldCtrl,
            PlayerController2D player,
            Sprite[] frames,
            EnemyManager manager = null,
            Color? tintOverride = null)
        {
            _npcId = npcId;
            _world = world;
            _worldCtrl = worldCtrl;
            _player = player;
            _frames = frames;
            _manager = manager;

            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.NPCs.GetById(npcId) : null;
            if (def != null)
            {
                _maxHp = _hp = Mathf.Max(1, def.lifeMax);
                _damage = Mathf.Max(0, def.damage);
                _defense = Mathf.Max(0, def.defense);
                _aiStyle = def.aiStyle;
                _knockBackResist = def.knockBackResist;
                _noGravity = def.noGravity;
                _noTileCollide = def.noTileCollide;
                _isBoss = def.boss;
                _coinValue = def.value;
                _npcSlots = def.npcSlots > 0f ? def.npcSlots : 1f;
                _displayName = !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : def.internalName;
                _halfW = def.width > 0 ? Mathf.Clamp(def.width / 32f, 0.35f, 4.5f) : 0.75f;
                _height = def.height > 0 ? Mathf.Clamp(def.height / 16f, 0.75f, 8f) : 1.5f;
            }
            else
            {
                _maxHp = _hp = 30;
                _damage = 10;
                _defense = 2;
                _aiStyle = 3;
                _displayName = $"NPC #{npcId}";
            }

            _kind = MapNpcIdToKind(npcId);
            _baseTint = tintOverride ?? (npcId == NPCID.BlueSlime ? new Color(0.28f, 0.56f, 0.98f, 0.92f) : Color.white);
            if (_isBoss)
            {
                _bossPhase = 1;
                _bossState = 0;
                _bossSummonTimer = 1.2f;
                ActiveBoss = this;
            }

            SetupVisuals();
        }

        private static EnemyKind MapNpcIdToKind(int npcId)
        {
            switch (npcId)
            {
                case NPCID.BlueSlime: return EnemyKind.BlueSlime;
                case NPCID.DemonEye: return EnemyKind.DemonEye;
                case NPCID.Zombie: return EnemyKind.Zombie;
                case NPCID.EyeofCthulhu: return EnemyKind.EyeOfCthulhu;
                case NPCID.ServantofCthulhu: return EnemyKind.ServantOfCthulhu;
                case NPCID.Skeleton: return EnemyKind.Skeleton;
                case NPCID.CaveBat: return EnemyKind.CaveBat;
                default: return EnemyKind.Zombie;
            }
        }

        private static int MapKindToNpcId(EnemyKind kind)
        {
            switch (kind)
            {
                case EnemyKind.GreenSlime:
                case EnemyKind.BlueSlime: return NPCID.BlueSlime;
                case EnemyKind.Zombie: return NPCID.Zombie;
                case EnemyKind.DemonEye: return NPCID.DemonEye;
                case EnemyKind.Skeleton: return NPCID.Skeleton;
                case EnemyKind.CaveBat: return NPCID.CaveBat;
                case EnemyKind.ServantOfCthulhu: return NPCID.ServantofCthulhu;
                case EnemyKind.EyeOfCthulhu: return NPCID.EyeofCthulhu;
                default: return NPCID.BlueSlime;
            }
        }

        public void Initialize(
            EnemyKind kind,
            WorldMap world,
            TerrariaWorldController worldCtrl,
            PlayerController2D player,
            Sprite[] frames,
            EnemyManager manager = null)
        {
            int mappedId = MapKindToNpcId(kind);
            Color? tint = kind == EnemyKind.GreenSlime
                ? new Color(0.25f, 0.88f, 0.28f, 0.92f)
                : (kind == EnemyKind.BlueSlime ? new Color(0.28f, 0.56f, 0.98f, 0.92f) : (Color?)null);
            InitializeFromNpcId(mappedId, world, worldCtrl, player, frames, manager, tint);
            _kind = kind;

            // Green Slime is a netID (-3) variant of BlueSlime (NPCID 1)
            if (kind == EnemyKind.GreenSlime)
            {
                _maxHp = _hp = 14;
                _damage = 6;
                _defense = 0;
                _halfW = 0.75f;
                _height = 1.25f;
                _displayName = "绿史莱姆";
                _coinValue = 3f;
            }
        }

        private void SetupVisuals()
        {
            _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            _sr.sortingOrder = IsBoss ? 15 : 12;
            _sr.color = _baseTint;
            if (_frames != null && _frames.Length > 0)
                _sr.sprite = _frames[0];
            _aiTimer = IsBoss ? 4.2f : UnityEngine.Random.Range(0.4f, 1.4f);
        }

        private void Update()
        {
            if (_world == null || _player == null || !IsAlive) return;

            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            if (_immuneTimer > 0f) _immuneTimer = Mathf.Max(0f, _immuneTimer - dt);
            if (_knockbackTimer > 0f) _knockbackTimer = Mathf.Max(0f, _knockbackTimer - dt);
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer -= dt;
                _sr.color = _hitFlashTimer > 0f ? new Color(1f, 0.35f, 0.35f, 1f) : _baseTint;
            }

            if (!IsBoss && Vector2.Distance(Center, _player.Center) > 75f)
            {
                Destroy(gameObject);
                return;
            }
            if (IsBoss)
            {
                bool isNightOnlyBoss = _npcId == NPCID.EyeofCthulhu || _npcId == NPCID.SkeletronHead ||
                                       _npcId == NPCID.Retinazer || _npcId == NPCID.Spazmatism ||
                                       _npcId == NPCID.TheDestroyer || _npcId == NPCID.SkeletronPrime;
                if ((isNightOnlyBoss && _world.DayTime) || Vector2.Distance(Center, _player.Center) > 145f)
                {
                    if (isNightOnlyBoss && _world.DayTime && Vector2.Distance(Center, _player.Center) <= 95f)
                    {
                        transform.position += new Vector3(0f, 22f * dt, 0f);
                        return;
                    }
                    LastEndedBossName = DisplayName;
                    LastEndedBossDefeated = false;
                    Destroy(gameObject);
                    return;
                }
            }

            // Dispatch AI by vanilla aiStyle (data-driven across all 697 NPCs.json + 65 netVariants)
            switch (_aiStyle)
            {
                case 4:
                case 30:
                case 31:
                    UpdateEyeOfCthulhuAI(dt);
                    break;
                case 15:
                    UpdateKingSlimeAI(dt);
                    break;
                case 6:
                    UpdateWormAI(dt);
                    break;
                case 8:
                    UpdateCasterAI(dt);
                    break;
                case 11:
                case 32:
                    UpdateSkeletronAI(dt);
                    break;
                case 16:
                    UpdateSwimmingAI(dt);
                    break;
                case 19:
                    UpdateTurretAI(dt);
                    break;
                case 25:
                    UpdateMimicAI(dt);
                    break;
                case 28:
                    UpdateWallOfFleshAI(dt);
                    break;
                case 43:
                    UpdateQueenBeeAI(dt);
                    break;
                case 54:
                    UpdateBrainOfCthulhuAI(dt);
                    break;
                case 1:
                    UpdateSlimeAI(dt);
                    break;
                case 2:
                case 5:
                case 10:
                case 14:
                case 17:
                case 22:
                case 44:
                case 63:
                case 74:
                    UpdateFlyerAI(dt);
                    break;
                case 3:
                case 26:
                case 38:
                    UpdateFighterAI(dt);
                    break;
                default:
                    if (_isBoss)
                        UpdateQueenBeeAI(dt);
                    else if (_noGravity || _noTileCollide)
                        UpdateFlyerAI(dt);
                    else
                        UpdateFighterAI(dt);
                    break;
            }

            CheckPlayerContact();
        }

        private void UpdateKingSlimeAI(float dt)
        {
            // Dynamic scale shrinks as HP drops (vanilla King Slime)
            float hpFrac = Mathf.Clamp01(_hp / (float)Mathf.Max(1, _maxHp));
            transform.localScale = Vector3.one * Mathf.Lerp(0.55f, 1.0f, hpFrac);

            // Spawn Blue Slimes periodically when damaged
            _bossSummonTimer -= dt;
            if (_bossSummonTimer <= 0f && _manager != null && _hp < _maxHp)
            {
                _bossSummonTimer = 3.2f;
                _manager.SpawnNpcById(NPCID.BlueSlime, Center + new Vector2(UnityEngine.Random.Range(-2f, 2f), 1.5f));
            }

            // Teleport near player if far away
            if (Vector2.Distance(Center, _player.Center) > 42f)
            {
                transform.position = new Vector3(_player.Center.x + UnityEngine.Random.Range(-8f, 8f), _player.Center.y + 4f, -0.08f);
                _vel = Vector2.zero;
                DustManager.SpawnColorBurst(Center, new Color(0.28f, 0.56f, 0.98f, 0.9f), 16, 6f);
            }

            ApplyNpcGravity(dt);
            if (_grounded)
            {
                _vel.x = Mathf.MoveTowards(_vel.x, 0f, 32f * dt);
                _aiTimer -= dt;
                if (_aiTimer <= 0f)
                {
                    _bossDashCount = (_bossDashCount + 1) % 4;
                    bool megaJump = _bossDashCount == 3;
                    _aiTimer = megaJump ? 1.4f : 0.75f;
                    _facing = _player.Center.x >= transform.position.x ? 1 : -1;
                    _vel.x = _facing * (megaJump ? 12.5f : 8.5f);
                    _vel.y = megaJump ? 28.0f : 18.8f;
                    _grounded = false;
                }
            }
            MoveWithTiles(dt, autoStep: false);
            _animTimer += dt * (_grounded ? 5f : 9f);
            if (_frames != null && _frames.Length > 0)
                _sr.sprite = _frames[((int)_animTimer) % _frames.Length];
        }

        private void UpdateWormAI(float dt)
        {
            // Burrowing serpentine worm (aiStyle 6: Devourer / Eater of Worlds / Destroyer)
            int tx = WorldMap.WorldToTileX(Center.x);
            int ty = WorldMap.WorldToTileY(Center.y);
            bool inGround = _world.InBounds(tx, ty) && (TileRules.IsSolid(_world, tx, ty) || _world.GetWallType(tx, ty) > 0);

            Vector2 toPlayer = _player.Center - Center;
            float maxSpd = _isBoss ? 17f : 12f;
            if (inGround || Vector2.Distance(Center, _player.Center) > 26f)
            {
                Vector2 desired = toPlayer.normalized * maxSpd;
                _vel = Vector2.MoveTowards(_vel, desired, (_isBoss ? 24f : 18f) * dt);
            }
            else
            {
                _vel.y = Mathf.Max(-maxSpd, _vel.y - 22f * dt);
            }

            transform.position += (Vector3)(_vel * dt);
            if (_vel.sqrMagnitude > 0.1f)
            {
                float ang = Mathf.Atan2(_vel.y, _vel.x) * Mathf.Rad2Deg - 90f;
                transform.rotation = Quaternion.Euler(0f, 0f, ang);
            }
        }

        private void UpdateCasterAI(float dt)
        {
            // Teleporting caster (aiStyle 8: Goblin Sorcerer / Dark Caster / Fire Imp)
            ApplyNpcGravity(dt);
            _vel.x = Mathf.MoveTowards(_vel.x, 0f, 25f * dt);
            MoveWithTiles(dt, autoStep: false);

            _aiTimer -= dt;
            if (_aiTimer <= 0f)
            {
                _bossState = (_bossState + 1) % 4;
                if (_bossState == 3)
                {
                    // Teleport near player
                    float nx = _player.Center.x + (UnityEngine.Random.value < 0.5f ? -12f : 12f);
                    transform.position = new Vector3(nx, _player.Center.y + 4f, -0.08f);
                    DustManager.SpawnColorBurst(Center, new Color(0.75f, 0.35f, 1f, 0.9f), 12, 5f);
                    _aiTimer = 1.4f;
                }
                else
                {
                    Vector2 dir = (_player.Center - Center).normalized;
                    _manager?.SpawnHostileProjectile(ProjectileID.EyeLaser, Center, dir * 13f, Mathf.Max(10, _damage));
                    _aiTimer = 1.0f;
                }
            }
            if (_sr != null) _sr.flipX = _player.Center.x > Center.x;
        }

        private void UpdateSkeletronAI(float dt)
        {
            // Skeletron / Skeletron Prime head (aiStyle 11/32): hover above -> spin-charge chase
            _aiTimer -= dt;
            if (_aiTimer <= 0f)
            {
                _bossState = _bossState == 0 ? 1 : 0;
                _aiTimer = _bossState == 1 ? 4.2f : 5.5f;
            }

            if (_bossState == 1)
            {
                Vector2 dir = (_player.Center - Center).normalized;
                _vel = Vector2.MoveTowards(_vel, dir * 13.5f, 22f * dt);
                transform.Rotate(0f, 0f, 540f * dt);
            }
            else
            {
                transform.rotation = Quaternion.identity;
                Vector2 target = _player.Center + new Vector2(0f, 9f);
                Vector2 delta = target - Center;
                _vel = Vector2.MoveTowards(_vel, delta.sqrMagnitude > 0.2f ? delta.normalized * 10f : Vector2.zero, 20f * dt);
            }
            transform.position += (Vector3)(_vel * dt);
        }

        private void UpdateSwimmingAI(float dt)
        {
            int tx = WorldMap.WorldToTileX(Center.x);
            int ty = WorldMap.WorldToTileY(Center.y);
            bool inWater = _world.InBounds(tx, ty) && _world.Liquid[_world.Index(tx, ty)] > 32;
            if (inWater)
            {
                Vector2 dir = (_player.Center - Center).normalized;
                _vel = Vector2.MoveTowards(_vel, dir * 9f, 20f * dt);
                MoveWithTiles(dt, autoStep: false);
            }
            else
            {
                UpdateSlimeAI(dt);
            }
        }

        private void UpdateTurretAI(float dt)
        {
            // Antlion stationary turret shooting falling sand
            ApplyNpcGravity(dt);
            _vel.x = 0f;
            MoveWithTiles(dt, autoStep: false);
            _aiTimer -= dt;
            if (_aiTimer <= 0f && Vector2.Distance(Center, _player.Center) < 28f)
            {
                _aiTimer = 2.4f;
                Vector2 dir = (_player.Center - Center + new Vector2(0f, 4f)).normalized;
                _manager?.SpawnHostileProjectile(ProjectileID.SandBallFalling, Center + Vector2.up * 0.6f, dir * 15f, Mathf.Max(8, _damage));
            }
        }

        private void UpdateMimicAI(float dt)
        {
            if (_bossState == 0)
            {
                ApplyNpcGravity(dt);
                _vel.x = 0f;
                MoveWithTiles(dt, autoStep: false);
                if (_hp < _maxHp || Vector2.Distance(Center, _player.Center) < 10f)
                    _bossState = 1;
                return;
            }
            UpdateSlimeAI(dt);
        }

        private void UpdateWallOfFleshAI(float dt)
        {
            // Relentless horizontal sweep with accelerating speed as HP drops + eye lasers
            float hpFrac = Mathf.Clamp01(_hp / (float)Mathf.Max(1, _maxHp));
            float sweepSpd = Mathf.Lerp(11.5f, 5.5f, hpFrac);
            if (_facing == 0) _facing = _player.Center.x >= Center.x ? 1 : -1;
            _vel = new Vector2(_facing * sweepSpd, (_player.Center.y - Center.y) * 2.5f);
            transform.position += (Vector3)(_vel * dt);

            _aiTimer -= dt;
            if (_aiTimer <= 0f)
            {
                _aiTimer = Mathf.Lerp(0.75f, 1.8f, hpFrac);
                Vector2 dir = (_player.Center - Center).normalized;
                _manager?.SpawnHostileProjectile(ProjectileID.EyeLaser, Center, dir * 16f, Mathf.Max(16, _damage));
            }
        }

        private void UpdateQueenBeeAI(float dt)
        {
            // Queen Bee / Generic Flying Boss: horizontal dashes -> hover & shoot stingers + summon bees
            _aiTimer -= dt;
            if (_bossState == 0)
            {
                Vector2 target = _player.Center + new Vector2(0f, 8.5f);
                Vector2 delta = target - Center;
                _vel = Vector2.MoveTowards(_vel, delta.sqrMagnitude > 0.2f ? delta.normalized * 13f : Vector2.zero, 28f * dt);

                _bossSummonTimer -= dt;
                if (_bossSummonTimer <= 0f && _manager != null)
                {
                    _bossSummonTimer = 0.85f;
                    Vector2 dir = (_player.Center - Center).normalized;
                    int projId = _npcId == NPCID.QueenBee ? ProjectileID.Stinger : ProjectileID.EyeLaser;
                    _manager.SpawnHostileProjectile(projId, Center, dir * 15f, Mathf.Max(12, _damage));
                    if (_npcId == NPCID.QueenBee && UnityEngine.Random.value < 0.35f)
                        _manager.SpawnNpcById(NPCID.Bee, Center + new Vector2(0f, -1f));
                }

                if (_aiTimer <= 0f)
                {
                    _bossState = 1;
                    _bossDashCount = 3;
                    _aiTimer = 0.1f;
                }
            }
            else
            {
                if (_aiTimer <= 0f)
                {
                    if (_bossDashCount <= 0)
                    {
                        _bossState = 0;
                        _aiTimer = 4.2f;
                    }
                    else
                    {
                        _bossDashCount--;
                        Vector2 dir = (_player.Center - Center).normalized;
                        _vel = dir * 21f;
                        _aiTimer = 0.85f;
                    }
                }
            }
            transform.position += (Vector3)(_vel * dt);
            if (_sr != null) _sr.flipX = _vel.x > 0f;
            _animTimer += dt * 10f;
            if (_frames != null && _frames.Length > 0)
                _sr.sprite = _frames[((int)_animTimer) % _frames.Length];
        }

        private void UpdateBrainOfCthulhuAI(float dt)
        {
            // Brain of Cthulhu: teleport + dash pursuit
            _aiTimer -= dt;
            if (_aiTimer <= 0f)
            {
                _aiTimer = _hp <= _maxHp / 2 ? 1.8f : 3.2f;
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                transform.position = new Vector3(_player.Center.x + Mathf.Cos(ang) * 14f, _player.Center.y + Mathf.Sin(ang) * 8f, -0.08f);
                DustManager.SpawnColorBurst(Center, new Color(0.85f, 0.25f, 0.35f, 0.9f), 14, 6f);
            }
            Vector2 dir = (_player.Center - Center).normalized;
            float spd = _hp <= _maxHp / 2 ? 13.5f : 7.5f;
            _vel = Vector2.MoveTowards(_vel, dir * spd, 18f * dt);
            transform.position += (Vector3)(_vel * dt);
            _animTimer += dt * 7f;
            if (_frames != null && _frames.Length > 0)
                _sr.sprite = _frames[((int)_animTimer) % _frames.Length];
        }

        private void UpdateEyeOfCthulhuAI(float dt)
        {
            // Phase 2 transition at 50% HP
            if (_bossPhase == 1 && _hp <= _maxHp / 2)
            {
                _bossPhase = 2;
                _damage = 23;
                _bossState = 0;
                _aiTimer = 2.0f;
                SoundManager.PlayNpcKilled();
                DustManager.SpawnColorBurst(Center, new Color(0.85f, 0.16f, 0.16f, 1f), 24, 9f);
            }

            // Flee at dawn
            if (_world.DayTime)
            {
                _bossState = 2;
                _vel = new Vector2(0f, 18f);
                transform.position += (Vector3)(_vel * dt);
                if (Vector2.Distance(Center, _player.Center) > 85f)
                {
                    LastEndedBossName = DisplayName;
                    LastEndedBossDefeated = false;
                    Destroy(gameObject);
                }
                return;
            }

            Vector2 toPlayer = _player.Center - Center;
            _aiTimer -= dt;

            if (_bossState == 0)
            {
                // Hover above player and spawn Servants in phase 1
                Vector2 target = _player.Center + new Vector2(0f, _bossPhase == 1 ? 10.5f : 8.5f);
                Vector2 delta = target - Center;
                Vector2 desired = delta.sqrMagnitude > 0.2f ? delta.normalized * (_bossPhase == 1 ? 11f : 15f) : Vector2.zero;
                _vel = Vector2.MoveTowards(_vel, desired, 26f * dt);

                if (_bossPhase == 1 && _manager != null)
                {
                    _bossSummonTimer -= dt;
                    if (_bossSummonTimer <= 0f)
                    {
                        _bossSummonTimer = 1.25f;
                        _manager.SpawnServantAt(Center + new Vector2(0f, -1.5f));
                    }
                }

                if (_aiTimer <= 0f)
                {
                    _bossState = 1;
                    _bossDashCount = _bossPhase == 1 ? 3 : 4;
                    _aiTimer = 0.05f;
                }
            }
            else if (_bossState == 1)
            {
                // Dash charges toward player
                if (_aiTimer <= 0f)
                {
                    if (_bossDashCount <= 0)
                    {
                        _bossState = 0;
                        _aiTimer = _bossPhase == 1 ? 4.2f : 2.3f;
                    }
                    else
                    {
                        _bossDashCount--;
                        _bossDashDir = toPlayer.sqrMagnitude > 0.05f ? toPlayer.normalized : Vector2.down;
                        float dashSpd = _bossPhase == 1 ? 19.5f : 26f;
                        _vel = _bossDashDir * dashSpd;
                        _aiTimer = _bossPhase == 1 ? 0.9f : 0.72f;
                        SoundManager.PlaySwing();
                    }
                }
                else
                {
                    _vel *= (1f - 0.6f * dt);
                }
            }

            transform.position += new Vector3(_vel.x * dt, _vel.y * dt, 0f);
            Vector2 look = (_bossState == 1 && _vel.sqrMagnitude > 1f) ? _vel : toPlayer;
            if (look.sqrMagnitude > 0.05f)
            {
                float angle = Mathf.Atan2(look.y, look.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angle + 90f);
            }

            _animTimer += dt * (_bossPhase == 1 ? 7f : 11f);
            if (_frames != null && _frames.Length >= 6)
            {
                int baseIdx = _bossPhase == 1 ? 0 : 3;
                _sr.sprite = _frames[baseIdx + (((int)_animTimer) % 3)];
            }
        }

        private void ApplyNpcGravity(float dt)
        {
            float grav = TerrariaPhysics.NpcDefaultGravity;
            float maxFall = TerrariaPhysics.NpcMaxFallSpeed;
            if (_world != null)
            {
                float liqGravMult = TerrariaPhysics.SampleLiquidGravityMultiplier(
                    _world,
                    WorldMap.WorldToTileX(Center.x),
                    WorldMap.WorldToTileY(Center.y),
                    out float liqCapScale);
                grav *= liqGravMult;
                maxFall *= liqCapScale;
            }
            _vel.y = Mathf.Max(-maxFall, _vel.y - grav * dt);
        }

        private void UpdateSlimeAI(float dt)
        {
            ApplyNpcGravity(dt);
            if (_grounded)
            {
                _vel.x = Mathf.MoveTowards(_vel.x, 0f, 35f * dt);
                _aiTimer -= dt;
                if (_aiTimer <= 0f)
                {
                    _aiTimer = UnityEngine.Random.Range(1.0f, 1.9f);
                    _facing = _player.Center.x >= transform.position.x ? 1 : -1;
                    bool highJump = UnityEngine.Random.value < 0.25f;
                    _vel.x = _facing * (highJump ? 8.5f : 6.0f);
                    _vel.y = highJump ? 20.6f : 15.2f;
                    _grounded = false;
                }
            }

            MoveWithTiles(dt, autoStep: false);
            _animTimer += dt * (_grounded ? 4f : 8f);
            if (_frames != null && _frames.Length >= 2)
                _sr.sprite = _frames[((int)_animTimer) % 2];
        }

        private void UpdateFighterAI(float dt)
        {
            ApplyNpcGravity(dt);
            if (_unstickTimer > 0f)
                _unstickTimer = Mathf.Max(0f, _unstickTimer - dt);

            if (_knockbackTimer <= 0f)
            {
                if (_unstickTimer > 0f)
                    _facing = _unstickDir;
                else
                    _facing = _player.Center.x >= transform.position.x ? 1 : -1;

                float moveSpd = _kind == EnemyKind.Skeleton ? 5.2f : 4.2f;
                _vel.x = Mathf.MoveTowards(_vel.x, _facing * moveSpd, 22f * dt);
            }

            float prevX = transform.position.x;
            bool blockedX = MoveWithTiles(dt, autoStep: true);
            if (blockedX)
            {
                if (WorldEventManager.Instance != null && WorldEventManager.Instance.IsBloodMoon && !_world.DayTime)
                    TryOpenBlockingDoor(_facing);
                if (_grounded)
                {
                    _vel.y = 18.8f;
                    _grounded = false;
                }
            }

            if (Mathf.Abs(transform.position.x - prevX) < 0.01f * dt * 60f && _unstickTimer <= 0f)
            {
                _stuckTimer += dt;
                if (_stuckTimer > 0.65f)
                {
                    _stuckTimer = 0f;
                    _unstickDir = -(_player.Center.x >= transform.position.x ? 1 : -1);
                    _unstickTimer = 0.55f;
                }
            }
            else
            {
                _stuckTimer = 0f;
            }

            if (_sr != null) _sr.flipX = _facing > 0;
            _animTimer += dt * (_kind == EnemyKind.Skeleton ? 9f : 7f);
            if (_frames != null && _frames.Length > 0)
            {
                int fc = _kind == EnemyKind.Skeleton && _frames.Length >= 15 ? 12 : Mathf.Min(3, _frames.Length);
                int baseOff = _kind == EnemyKind.Skeleton && _frames.Length >= 15 ? 2 : 0;
                _sr.sprite = _frames[baseOff + (((int)_animTimer) % fc)];
            }
        }

        private void UpdateFlyerAI(float dt)
        {
            bool isBat = _kind == EnemyKind.CaveBat;
            Vector2 toPlayer = _player.Center - Center;
            Vector2 dir = toPlayer.normalized;
            if (_unstickTimer > 0f)
                _unstickTimer = Mathf.Max(0f, _unstickTimer - dt);

            if (_knockbackTimer <= 0f)
            {
                float spdX = isBat ? 10.2f : 8.5f;
                float spdY = isBat ? 7.8f : 6.5f;
                float bobFreq = isBat ? 10f : 4f;
                Vector2 steer = _unstickTimer > 0f ? new Vector2(_unstickDir, toPlayer.y < 0f ? -0.8f : 0.8f).normalized : dir;
                _vel.x = Mathf.MoveTowards(_vel.x, steer.x * spdX, 16f * dt);
                _vel.y = Mathf.MoveTowards(_vel.y, steer.y * spdY + Mathf.Sin(Time.time * bobFreq) * 1.6f, 14f * dt);
            }

            Vector3 pos = transform.position;
            Vector3 oldPos = pos;
            float nextX = pos.x + _vel.x * dt;
            if (_noTileCollide || !OverlapsSolid(new Vector2(nextX, pos.y)))
            {
                pos.x = nextX;
            }
            else
            {
                _vel.x = -_vel.x * 0.6f;
                // Slide vertically toward the player's side instead of always pushing up into the cave ceiling
                float slideDir = toPlayer.y < -0.25f ? -1f : 1f;
                _vel.y = slideDir * 5.8f;
            }

            float nextY = pos.y + _vel.y * dt;
            if (_noTileCollide || !OverlapsSolid(new Vector2(pos.x, nextY)))
            {
                pos.y = nextY;
            }
            else
            {
                _vel.y = -_vel.y * 0.6f;
                if (Mathf.Abs(_vel.x) < 2f)
                    _vel.x = (toPlayer.x >= 0f ? 1f : -1f) * 5.2f;
            }

            if (Vector2.SqrMagnitude(pos - oldPos) < 0.0004f && _unstickTimer <= 0f)
            {
                _stuckTimer += dt;
                if (_stuckTimer > 0.4f)
                {
                    _stuckTimer = 0f;
                    _unstickDir = toPlayer.x >= 0f ? -1 : 1;
                    _unstickTimer = 0.45f;
                }
            }
            else
            {
                _stuckTimer = 0f;
            }

            pos.x = Mathf.Clamp(pos.x, 1f, _world.Width - 1f);
            transform.position = new Vector3(pos.x, pos.y, -0.08f);

            if (isBat)
            {
                if (_sr != null) _sr.flipX = (_vel.x >= 0f);
                transform.rotation = Quaternion.identity;
                _animTimer += dt * 14f;
                if (_frames != null && _frames.Length >= 4)
                    _sr.sprite = _frames[((int)_animTimer) % 4];
            }
            else
            {
                Vector2 look = _knockbackTimer > 0f ? toPlayer : _vel;
                if (look.sqrMagnitude > 0.05f)
                {
                    float angle = Mathf.Atan2(look.y, look.x) * Mathf.Rad2Deg;
                    transform.rotation = Quaternion.Euler(0f, 0f, angle + 180f);
                }
                _animTimer += dt * 8f;
                if (_frames != null && _frames.Length >= 2)
                    _sr.sprite = _frames[((int)_animTimer) % 2];
            }
        }

        private bool MoveWithTiles(float dt, bool autoStep)
        {
            Vector3 pos = transform.position;
            bool hitWall = false;

            float targetX = pos.x + _vel.x * dt;
            if (!OverlapsSolid(new Vector2(targetX, pos.y)))
            {
                pos.x = targetX;
            }
            else if (autoStep && _grounded && !OverlapsSolid(new Vector2(targetX, pos.y + 1.05f)))
            {
                pos.x = targetX;
                pos.y = Mathf.Ceil(pos.y + 0.01f);
            }
            else
            {
                _vel.x = 0f;
                hitWall = true;
            }

            float targetY = pos.y + _vel.y * dt;
            int minX = WorldMap.WorldToTileX(pos.x - _halfW + 0.04f);
            int maxX = WorldMap.WorldToTileX(pos.x + _halfW - 0.04f);

            if (_vel.y <= 0f)
            {
                bool hitFloor = false;
                int startTy = WorldMap.WorldToTileY(pos.y - 0.002f);
                int endTy = WorldMap.WorldToTileY(targetY - 0.002f);
                for (int ty = startTy; ty <= endTy; ty++)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        if (TileRules.IsSolid(_world, tx, ty) || (_vel.y <= 0f && pos.y >= -ty - 0.12f && TileRules.IsSolidTop(_world, tx, ty)))
                        {
                            pos.y = -ty;
                            _vel.y = 0f;
                            _grounded = true;
                            hitFloor = true;
                            break;
                        }
                    }
                    if (hitFloor) break;
                }
                if (!hitFloor)
                {
                    pos.y = targetY;
                    _grounded = false;
                }
            }
            else
            {
                bool hitCeil = false;
                int startTy = WorldMap.WorldToTileY(pos.y + _height - 0.002f);
                int endTy = WorldMap.WorldToTileY(targetY + _height + 0.002f);
                for (int ty = startTy; ty >= endTy; ty--)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        if (TileRules.IsSolid(_world, tx, ty))
                        {
                            pos.y = -(ty + 1) - _height;
                            _vel.y = 0f;
                            hitCeil = true;
                            break;
                        }
                    }
                    if (hitCeil) break;
                }
                if (!hitCeil) pos.y = targetY;
                _grounded = false;
            }

            pos.x = Mathf.Clamp(pos.x, 1f, _world.Width - 1f);
            transform.position = new Vector3(pos.x, pos.y, -0.08f);
            return hitWall;
        }

        private bool OverlapsSolid(Vector2 feet)
        {
            int minX = WorldMap.WorldToTileX(feet.x - _halfW + 0.04f);
            int maxX = WorldMap.WorldToTileX(feet.x + _halfW - 0.04f);
            int topTy = WorldMap.WorldToTileY(feet.y + _height - 0.05f);
            int botTy = WorldMap.WorldToTileY(feet.y + 0.05f);
            for (int ty = topTy; ty <= botTy; ty++)
                for (int tx = minX; tx <= maxX; tx++)
                    if (TileRules.IsSolid(_world, tx, ty))
                        return true;
            return false;
        }

        private void CheckPlayerContact()
        {
            Vector2 pc = _player.Center;
            Vector2 ec = Center;
            if (Mathf.Abs(pc.x - ec.x) < (_halfW + PlayerController2D.HalfWidth - 0.1f) &&
                Mathf.Abs(pc.y - ec.y) < (_height * 0.5f + PlayerController2D.Height * 0.5f - 0.1f))
            {
                float dirX = pc.x >= ec.x ? 1f : -1f;
                _player.HurtPlayer(_damage, dirX * 7f, 7f);
            }
        }

        public bool TakeDamage(int rawDamage, float kbDirX, float knockBack, bool isCrit)
        {
            if (!IsAlive || _immuneTimer > 0f) return false;

            int dmg = Mathf.Max(1, rawDamage - Mathf.CeilToInt(_defense * 0.5f));
            _hp -= dmg;
            _immuneTimer = 0.18f;
            _hitFlashTimer = 0.16f;
            if (!IsBoss && _knockBackResist > 0.01f)
            {
                float kbScale = Mathf.Clamp(_knockBackResist, 0.1f, 1.5f);
                _knockbackTimer = 0.25f;
                _vel.x = kbDirX * Mathf.Clamp(knockBack * 1.8f * kbScale, 2f, 12f);
                _vel.y = Mathf.Clamp(knockBack * 1.4f * kbScale, 3f, 10f);
                _grounded = false;
            }

            SpawnDamagePopup(dmg, isCrit);
            Color bloodCol = (_kind == EnemyKind.GreenSlime || _kind == EnemyKind.BlueSlime)
                ? _baseTint
                : new Color(0.82f, 0.14f, 0.14f, 1f);
            DustManager.SpawnColorBurst(Center, bloodCol, _hp > 0 ? 7 : 18, _hp > 0 ? 5f : 7.5f);
            if (_hp > 0) SoundManager.PlayNpcHit();
            else SoundManager.PlayNpcKilled();

            if (_hp <= 0)
            {
                DropLoot();
                Destroy(gameObject);
            }
            return true;
        }

        private void TryOpenBlockingDoor(int dirX)
        {
            if (_world == null) return;
            int tx = WorldMap.WorldToTileX(Center.x + dirX * (_halfW + 0.55f));
            int ty = WorldMap.WorldToTileY(Center.y);
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty) || _world.GetTileType(tx, ty) != TileID.ClosedDoor)
                return;
            int topY = ty;
            while (topY > 0 && _world.IsActive(tx, topY - 1) && _world.GetTileType(tx, topY - 1) == TileID.ClosedDoor)
                topY--;
            int openDir = dirX >= 0 ? 1 : -1;
            int doorSideX = tx + openDir;
            if (!_world.InBounds(doorSideX, topY + 2)) return;
            for (int dy = 0; dy < 3; dy++)
                if (_world.IsActive(doorSideX, topY + dy)) return;
            int leftX = Math.Min(tx, doorSideX);
            for (int dy = 0; dy < 3; dy++)
            {
                _world.SetTile(leftX, topY + dy, TileID.OpenDoor, active: true, frameX: (short)(openDir > 0 ? 0 : 36), frameY: (short)(dy * 18));
                _world.SetTile(leftX + 1, topY + dy, TileID.OpenDoor, active: true, frameX: (short)(openDir > 0 ? 18 : 54), frameY: (short)(dy * 18));
            }
            SoundManager.PlayDoor(true);
        }

        private void DropLoot()
        {
            if (_isBoss)
            {
                LastEndedBossName = DisplayName;
                LastEndedBossDefeated = true;
            }
            WorldEventManager.Instance?.OnEnemyKilled(_npcId, _manager);
            if (_worldCtrl == null) return;
            NpcDropResolver.ResolveAndSpawnDrops(
                _npcId,
                _aiStyle,
                _isBoss,
                _coinValue,
                Center,
                _worldCtrl);
        }

        private void SpawnDamagePopup(int dmg, bool isCrit)
        {
            var go = new GameObject("DmgText");
            go.transform.position = new Vector3(Center.x, Center.y + _height * 0.5f, -0.5f);
            var tm = go.AddComponent<TextMesh>();
            tm.text = dmg.ToString();
            tm.fontSize = 24;
            tm.characterSize = 0.14f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = isCrit ? new Color(1f, 0.45f, 0.15f, 1f) : new Color(1f, 0.85f, 0.35f, 1f);
            var pop = go.AddComponent<FloatingDamagePopup>();
            pop.Init();
        }
    }

    public class FloatingDamagePopup : MonoBehaviour
    {
        private float _life = 0.65f;
        private float _vy = 3.2f;
        public void Init() => _vy = UnityEngine.Random.Range(2.8f, 4.0f);
        private void Update()
        {
            _life -= Time.deltaTime;
            _vy -= 6f * Time.deltaTime;
            transform.position += new Vector3(0f, _vy * Time.deltaTime, 0f);
            if (_life <= 0f) Destroy(gameObject);
        }
    }
}
