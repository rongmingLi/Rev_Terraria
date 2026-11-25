using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public enum EnemyKind
    {
        GreenSlime, BlueSlime, Zombie, DemonEye, Skeleton, CaveBat, ServantOfCthulhu, EyeOfCthulhu
    }

    public enum BossDawnBehavior
    {
        None = 0,
        FleeUpward = 1,            // Eye of Cthulhu (4), Twins (125/126)
        BurrowAway = 2,            // The Destroyer (134)
        DungeonGuardianEnrage = 3  // Skeletron (35), Skeletron Prime (127)
    }

    /// <summary>
    /// Vanilla-aligned enemy entity (Terraria v1.4.5.6.4):
    /// - Continuous difficulty scaling via GameDifficultyService.ScaleStats
    /// - Multi-part architecture: RealLifeHost shared HP pool, ParentPart/ChildPart worm chain, CompanionParts
    /// - Accurate dawn behaviors (peaceful flee vs Dungeon Guardian 9999/9999 enrage) & CheckActive despawn timer.
    /// </summary>
    public partial class EnemyEntity : MonoBehaviour
    {
        public static readonly List<EnemyEntity> ActiveEnemies = new List<EnemyEntity>();
        public static readonly List<EnemyEntity> ActiveBosses = new List<EnemyEntity>();
        private static EnemyEntity _activeBossPrimary;

        public static EnemyEntity ActiveBoss
        {
            get
            {
                if (_activeBossPrimary != null && _activeBossPrimary.IsAlive)
                    return _activeBossPrimary.RealLifeHost != null && _activeBossPrimary.RealLifeHost.IsAlive
                        ? _activeBossPrimary.RealLifeHost : _activeBossPrimary;

                for (int i = ActiveBosses.Count - 1; i >= 0; i--)
                {
                    var b = ActiveBosses[i];
                    if (b == null || !b.IsAlive) { ActiveBosses.RemoveAt(i); continue; }
                    _activeBossPrimary = b.RealLifeHost != null && b.RealLifeHost.IsAlive ? b.RealLifeHost : b;
                    return _activeBossPrimary;
                }
                return _activeBossPrimary = null;
            }
            internal set => _activeBossPrimary = value;
        }

        public static EnemyEntity WofMouthInstance { get; internal set; }
        public static string LastEndedBossName { get; internal set; }
        public static bool LastEndedBossDefeated { get; internal set; }

        private EnemyManager _manager;
        private WorldMap _world;
        private TerrariaWorldController _worldCtrl;
        private PlayerController2D _player;
        private SpriteRenderer _sr;
        private Sprite[] _frames;

        private EnemyKind _kind;
        private int _npcId;
        private int _aiStyle = 1;
        private int _hp, _maxHp, _damage, _defense;
        private int _defDamage, _defDefense, _defMaxHp;
        private float _difficulty = GameDifficultyLevel.Classic;
        private int _scaledPlayerCount = 1;
        private float _scale = 1f, _baseHalfW = 0.75f, _baseHeight = 1.5f;
        private float _knockBackResist = 1f;
        private bool _noGravity, _noTileCollide, _isBoss;
        private float _coinValue, _npcSlots = 1f;
        private string _displayName;
        private float _halfW = 0.75f, _height = 1.5f;
        private Color _baseTint = Color.white;

        private Vector2 _vel;
        private bool _grounded;
        private int _facing = 1;
        private float _aiTimer, _animTimer, _hitFlashTimer, _immuneTimer, _knockbackTimer, _stuckTimer, _unstickTimer;
        private int _unstickDir;

        private int _timeLeft = 750; // 12.5s @ 60Hz (NPC.activeTime)
        private bool _despawnEncouraged;
        private bool _isDungeonGuardianEnraged;
        private int _enrageLevel;

        private readonly float[] _ai = new float[4];
        private readonly float[] _localAI = new float[4];
        private int _bossPhase = 1, _bossState;
        private float _bossSummonTimer;

        // Vanilla ranged/elemental NPC debuff timers (seconds)
        private float _onFireTimer;
        private float _frostburnTimer;
        private float _poisonedTimer;
        private float _cursedInfernoTimer;
        private float _ichorTimer;
        private float _venomTimer;
        private float _shadowFlameTimer;
        private float _betsysCurseTimer;
        private float _confusedTimer;
        private float _midasTimer;
        private float _debuffTickAccum;

        // Multi-part & shared health pool references (Terraria.NPC.realLife / ai[0..3])
        public EnemyEntity RealLifeHost { get; set; }
        public EnemyEntity ParentPart { get; set; }
        public EnemyEntity ChildPart { get; set; }
        public readonly List<EnemyEntity> CompanionParts = new List<EnemyEntity>();
        public bool DontTakeDamage { get; set; }
        public bool ReflectsProjectiles { get; set; }
        public int PartFlag { get; set; }
        public float ArmSide { get; set; } = 1f;
        public float[] AI => _ai;
        public float[] LocalAI => _localAI;

        public int EntityId => GetHashCode();
        public int NpcId => _npcId;
        public int AiStyle => _aiStyle;
        public float NpcSlots => _npcSlots;
        public bool IsAlive => _hp > 0;
        public bool IsBoss => _isBoss;
        public string DisplayName => !string.IsNullOrEmpty(_displayName) ? _displayName : _kind.ToString();
        public int Hp => RealLifeHost != null && RealLifeHost != this ? RealLifeHost._hp : _hp;
        public int MaxHp => RealLifeHost != null && RealLifeHost != this ? RealLifeHost._maxHp : _maxHp;
        public int Defense => _defense;
        public int DefDamage => _defDamage;
        public int DefDefense => _defDefense;
        public int DefMaxHp => _defMaxHp;
        public float Difficulty => _difficulty;
        public bool IsExpertMode => _difficulty >= GameDifficultyLevel.Expert;
        public bool IsMasterMode => _difficulty >= GameDifficultyLevel.Master;
        public int EnrageLevel => _enrageLevel;
        public float CoinValue => _coinValue;
        public Vector2 Center => new Vector2(transform.position.x, transform.position.y + _height * 0.5f);
        public Vector2 Velocity => _vel;
        public float HalfWidth => _halfW;
        public float Height => _height;

        private void OnEnable()
        {
            if (!ActiveEnemies.Contains(this)) ActiveEnemies.Add(this);
        }

        private void OnDisable()
        {
            ActiveEnemies.Remove(this);
            ActiveBosses.Remove(this);
            if (_activeBossPrimary == this) _activeBossPrimary = null;
            if (WofMouthInstance == this) WofMouthInstance = null;
            CleanupBrainCloneRenderers();
        }

        public void InitializeFromNpcId(
            int npcId, WorldMap world, TerrariaWorldController worldCtrl,
            PlayerController2D player, Sprite[] frames, EnemyManager manager = null, Color? tintOverride = null)
        {
            _npcId = npcId;
            _world = world;
            _worldCtrl = worldCtrl;
            _player = player;
            _frames = frames;
            _manager = manager;

            int rawHp = 30, rawDmg = 10, rawDef = 2;
            float rawKb = 1f, rawVal = 0f;

            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.NPCs.GetById(npcId) : null;
            if (def != null)
            {
                rawHp = Mathf.Max(1, def.lifeMax);
                rawDmg = Mathf.Max(0, def.damage);
                rawDef = def.defense;
                _aiStyle = def.aiStyle;
                rawKb = def.knockBackResist;
                _noGravity = def.noGravity;
                _noTileCollide = def.noTileCollide;
                _isBoss = def.boss || IsCoreBossId(npcId);
                rawVal = def.value;
                _npcSlots = def.npcSlots > 0f ? def.npcSlots : 1f;
                _displayName = !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : def.internalName;
                _baseHalfW = def.width > 0 ? Mathf.Clamp(def.width / 32f, 0.35f, 4.5f) : 0.75f;
                _baseHeight = def.height > 0 ? Mathf.Clamp(def.height / 16f, 0.75f, 8f) : 1.5f;
            }
            else
            {
                ApplyFallbackStatsForKnownNpc(npcId, ref rawHp, ref rawDmg, ref rawDef, ref rawKb);
            }

            float worldDiff = GameDifficultyLevel.FromWorldGameMode(_world != null ? _world.GameMode : 0);
            NpcScaledStats scaled = GameDifficultyService.ScaleStats(
                npcId, rawHp, rawDmg, rawDef, rawKb, rawVal, worldDiff, activePlayersCount: 1, isHardMode: false);

            _difficulty = scaled.Difficulty;
            _scaledPlayerCount = scaled.ScaledPlayerCount;
            _defMaxHp = _maxHp = _hp = scaled.MaxHp;
            _defDamage = _damage = scaled.Damage;
            _defDefense = _defense = scaled.Defense;
            _knockBackResist = scaled.KnockBackResist;
            _coinValue = scaled.CoinValue;
            _scale = scaled.ScaleMultiplier;
            _halfW = _baseHalfW * _scale;
            _height = _baseHeight * _scale;
            _timeLeft = 750;
            _despawnEncouraged = false;

            _kind = MapNpcIdToKind(npcId);
            _baseTint = tintOverride ?? (npcId == NPCID.BlueSlime ? new Color(0.28f, 0.56f, 0.98f, 0.92f) : Color.white);
            SetupVisuals();
            InitializeBossSpecificState();
        }

        private static bool IsCoreBossId(int npcId) =>
            npcId == NPCID.EyeofCthulhu || npcId == NPCID.KingSlime || npcId == NPCID.EaterofWorldsHead ||
            npcId == NPCID.BrainofCthulhu || npcId == NPCID.QueenBee || npcId == NPCID.SkeletronHead ||
            npcId == NPCID.WallofFlesh || npcId == NPCID.TheDestroyer || npcId == NPCID.Retinazer ||
            npcId == NPCID.Spazmatism || npcId == NPCID.SkeletronPrime;

        private void ApplyFallbackStatsForKnownNpc(int npcId, ref int hp, ref int dmg, ref int def, ref float kb)
        {
            _displayName = $"NPC #{npcId}";
            _aiStyle = 3;
            if (npcId == NPCID.VileSpitEaterOfWorlds || npcId == NPCID.VileSpit)
            {
                hp = 1; dmg = 30; def = 0; kb = 1f;
                _noGravity = true; _noTileCollide = false; _aiStyle = 9;
                _baseHalfW = 0.35f; _baseHeight = 0.7f; _displayName = "魔唾";
            }
            else if (npcId == NPCID.Probe)
            {
                hp = 200; dmg = 50; def = 20; kb = 0.5f;
                _noGravity = true; _noTileCollide = true; _aiStyle = 5; _displayName = "探针";
            }
        }

        private static EnemyKind MapNpcIdToKind(int npcId) => npcId switch
        {
            NPCID.BlueSlime => EnemyKind.BlueSlime,
            NPCID.DemonEye => EnemyKind.DemonEye,
            NPCID.Zombie => EnemyKind.Zombie,
            NPCID.EyeofCthulhu => EnemyKind.EyeOfCthulhu,
            NPCID.ServantofCthulhu => EnemyKind.ServantOfCthulhu,
            NPCID.Skeleton => EnemyKind.Skeleton,
            NPCID.CaveBat => EnemyKind.CaveBat,
            _ => EnemyKind.Zombie
        };

        private static int MapKindToNpcId(EnemyKind kind) => kind switch
        {
            EnemyKind.GreenSlime or EnemyKind.BlueSlime => NPCID.BlueSlime,
            EnemyKind.Zombie => NPCID.Zombie,
            EnemyKind.DemonEye => NPCID.DemonEye,
            EnemyKind.Skeleton => NPCID.Skeleton,
            EnemyKind.CaveBat => NPCID.CaveBat,
            EnemyKind.ServantOfCthulhu => NPCID.ServantofCthulhu,
            EnemyKind.EyeOfCthulhu => NPCID.EyeofCthulhu,
            _ => NPCID.BlueSlime
        };

        public BossDawnBehavior GetDawnBehavior() => _npcId switch
        {
            NPCID.EyeofCthulhu or NPCID.Retinazer or NPCID.Spazmatism => BossDawnBehavior.FleeUpward,
            NPCID.TheDestroyer => BossDawnBehavior.BurrowAway,
            NPCID.SkeletronHead or NPCID.SkeletronPrime => BossDawnBehavior.DungeonGuardianEnrage,
            _ => BossDawnBehavior.None
        };

        public void Initialize(
            EnemyKind kind, WorldMap world, TerrariaWorldController worldCtrl,
            PlayerController2D player, Sprite[] frames, EnemyManager manager = null)
        {
            int mappedId = MapKindToNpcId(kind);
            Color? tint = kind == EnemyKind.GreenSlime
                ? new Color(0.25f, 0.88f, 0.28f, 0.92f)
                : (kind == EnemyKind.BlueSlime ? new Color(0.28f, 0.56f, 0.98f, 0.92f) : (Color?)null);
            InitializeFromNpcId(mappedId, world, worldCtrl, player, frames, manager, tint);
            _kind = kind;

            if (kind == EnemyKind.GreenSlime)
            {
                var scaled = GameDifficultyService.ScaleStats(NPCID.BlueSlime, 14, 6, 0, 1f, 3f, _difficulty);
                _defMaxHp = _maxHp = _hp = scaled.MaxHp;
                _defDamage = _damage = scaled.Damage;
                _defDefense = _defense = scaled.Defense;
                _halfW = 0.75f; _height = 1.25f;
                _displayName = "绿史莱姆";
                _coinValue = scaled.CoinValue;
            }
        }

        private void SetupVisuals()
        {
            _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            _sr.sortingOrder = _isBoss ? 15 : 12;
            _sr.color = _baseTint;
            transform.localScale = Vector3.one * _scale;
            if (_frames != null && _frames.Length > 0) _sr.sprite = _frames[0];
            _aiTimer = _isBoss ? 4.2f : UnityEngine.Random.Range(0.4f, 1.4f);
        }

        public void EncourageDespawn(int despawnTicks)
        {
            if (_timeLeft > despawnTicks) _timeLeft = despawnTicks;
            _despawnEncouraged = true;
        }

        private bool CheckActiveAndDawn(float dt)
        {
            float distToPlayer = Vector2.Distance(Center, _player.Center);
            bool onScreen = Mathf.Abs(Center.x - _player.Center.x) <= 64f &&
                            Mathf.Abs(Center.y - _player.Center.y) <= 38f;

            if (onScreen && !_despawnEncouraged) _timeLeft = 750;

            if (!_isBoss && RealLifeHost == null && ParentPart == null)
            {
                if (distToPlayer > 85f) { Destroy(gameObject); return false; }
                return true;
            }

            if (_world.DayTime)
            {
                BossDawnBehavior dawn = GetDawnBehavior();
                if (dawn == BossDawnBehavior.FleeUpward || dawn == BossDawnBehavior.BurrowAway)
                {
                    float targetVy = dawn == BossDawnBehavior.FleeUpward ? 24f : -24f;
                    _vel.y = Mathf.MoveTowards(_vel.y, targetVy, 36f * dt);
                    _vel.x *= (1f - 1.5f * dt);
                    transform.position += (Vector3)(_vel * dt);
                    EncourageDespawn(10);
                    if (!onScreen || distToPlayer > 95f) DespawnBossPart(cascade: true);
                    return false;
                }
                if (dawn == BossDawnBehavior.DungeonGuardianEnrage && !_isDungeonGuardianEnraged)
                {
                    _isDungeonGuardianEnraged = true;
                    _ai[1] = 2f;
                    _damage = 9999;
                    _defense = 9999;
                    SoundManager.PlayBossRoar();
                }
            }

            if (_player.IsDead && _npcId != NPCID.WallofFlesh)
            {
                EncourageDespawn(20);
                _vel.y += (_npcId == NPCID.SkeletronHead || _npcId == NPCID.SkeletronPrime ? -18f : 18f) * dt;
                transform.position += (Vector3)(_vel * dt);
            }

            if (_despawnEncouraged && !onScreen)
            {
                _timeLeft -= Mathf.Max(1, Mathf.RoundToInt(dt * 60f));
                if (_timeLeft <= 0) { DespawnBossPart(cascade: true); return false; }
            }
            else if (distToPlayer > 220f && _npcId != NPCID.WallofFlesh)
            {
                DespawnBossPart(cascade: true);
                return false;
            }
            return true;
        }

        private void DespawnBossPart(bool cascade)
        {
            if (_isBoss)
            {
                LastEndedBossName = DisplayName;
                LastEndedBossDefeated = false;
            }
            if (cascade) DestroyLinkedParts();
            Destroy(gameObject);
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
                if (_sr != null)
                    _sr.color = _hitFlashTimer > 0f ? new Color(1f, 0.35f, 0.35f, _sr.color.a) : _baseTint;
            }

            if (!CheckActiveAndDawn(dt)) return;
            UpdateEnemyDebuffs(dt);
            if (!IsAlive) return;
            if (DispatchBossOrPartAI(dt)) { CheckPlayerContact(); return; }

            switch (_aiStyle)
            {
                case 8: UpdateCasterAI(dt); break;
                case 16: UpdateSwimmingAI(dt); break;
                case 19: UpdateTurretAI(dt); break;
                case 25: UpdateMimicAI(dt); break;
                case 1: UpdateSlimeAI(dt); break;
                case 2: case 5: case 10: case 14: case 17: case 22: case 44: case 63: case 69: case 74: case 117:
                    UpdateFlyerAI(dt); break;
                case 3: case 26: case 38: case 107:
                    UpdateFighterAI(dt); break;
                default:
                    if (_noGravity || _noTileCollide) UpdateFlyerAI(dt);
                    else UpdateFighterAI(dt);
                    break;
            }
            CheckPlayerContact();
        }

        private void UpdateCasterAI(float dt)
        {
            ApplyNpcGravity(dt);
            _vel.x = Mathf.MoveTowards(_vel.x, 0f, 25f * dt);
            MoveWithTiles(dt, autoStep: false);

            _aiTimer -= dt;
            if (_aiTimer <= 0f)
            {
                _bossState = (_bossState + 1) % 4;
                if (_bossState == 3)
                {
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

        private void UpdateSwimmingAI(float dt)
        {
            int tx = WorldMap.WorldToTileX(Center.x), ty = WorldMap.WorldToTileY(Center.y);
            bool inWater = _world.InBounds(tx, ty) && _world.Liquid[_world.Index(tx, ty)] > 32;
            if (inWater)
            {
                _vel = Vector2.MoveTowards(_vel, (_player.Center - Center).normalized * 9f, 20f * dt);
                MoveWithTiles(dt, autoStep: false);
            }
            else UpdateSlimeAI(dt);
        }

        private void UpdateTurretAI(float dt)
        {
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
                if (_hp < _maxHp || Vector2.Distance(Center, _player.Center) < 10f) _bossState = 1;
                return;
            }
            UpdateSlimeAI(dt);
        }

        private void ApplyNpcGravity(float dt)
        {
            float grav = TerrariaPhysics.NpcDefaultGravity;
            float maxFall = TerrariaPhysics.NpcMaxFallSpeed;
            if (_world != null)
            {
                float liqGravMult = TerrariaPhysics.SampleLiquidGravityMultiplier(
                    _world, WorldMap.WorldToTileX(Center.x), WorldMap.WorldToTileY(Center.y), out float liqCapScale);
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
            if (_frames != null && _frames.Length >= 2) _sr.sprite = _frames[((int)_animTimer) % 2];
        }

        private void UpdateFighterAI(float dt)
        {
            ApplyNpcGravity(dt);
            if (_unstickTimer > 0f) _unstickTimer = Mathf.Max(0f, _unstickTimer - dt);

            if (_knockbackTimer <= 0f)
            {
                _facing = _unstickTimer > 0f ? _unstickDir : (_player.Center.x >= transform.position.x ? 1 : -1);
                float moveSpd = _kind == EnemyKind.Skeleton ? 5.2f : 4.2f;
                _vel.x = Mathf.MoveTowards(_vel.x, _facing * moveSpd, 22f * dt);
            }

            float prevX = transform.position.x;
            if (MoveWithTiles(dt, autoStep: true))
            {
                if (WorldEventManager.Instance != null && WorldEventManager.Instance.IsBloodMoon && !_world.DayTime)
                    TryOpenBlockingDoor(_facing);
                if (_grounded) { _vel.y = 18.8f; _grounded = false; }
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
            else _stuckTimer = 0f;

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
            if (_unstickTimer > 0f) _unstickTimer = Mathf.Max(0f, _unstickTimer - dt);

            if (_knockbackTimer <= 0f)
            {
                float spdX = isBat ? 10.2f : 8.5f, spdY = isBat ? 7.8f : 6.5f;
                Vector2 steer = _unstickTimer > 0f ? new Vector2(_unstickDir, toPlayer.y < 0f ? -0.8f : 0.8f).normalized : dir;
                _vel.x = Mathf.MoveTowards(_vel.x, steer.x * spdX, 16f * dt);
                _vel.y = Mathf.MoveTowards(_vel.y, steer.y * spdY + Mathf.Sin(Time.time * (isBat ? 10f : 4f)) * 1.6f, 14f * dt);
            }

            Vector3 pos = transform.position, oldPos = pos;
            float nextX = pos.x + _vel.x * dt;
            if (_noTileCollide || !OverlapsSolid(new Vector2(nextX, pos.y))) pos.x = nextX;
            else { _vel.x = -_vel.x * 0.6f; _vel.y = (toPlayer.y < -0.25f ? -1f : 1f) * 5.8f; }

            float nextY = pos.y + _vel.y * dt;
            if (_noTileCollide || !OverlapsSolid(new Vector2(pos.x, nextY))) pos.y = nextY;
            else { _vel.y = -_vel.y * 0.6f; if (Mathf.Abs(_vel.x) < 2f) _vel.x = (toPlayer.x >= 0f ? 1f : -1f) * 5.2f; }

            if (Vector2.SqrMagnitude(pos - oldPos) < 0.0004f && _unstickTimer <= 0f)
            {
                _stuckTimer += dt;
                if (_stuckTimer > 0.4f) { _stuckTimer = 0f; _unstickDir = toPlayer.x >= 0f ? -1 : 1; _unstickTimer = 0.45f; }
            }
            else _stuckTimer = 0f;

            pos.x = Mathf.Clamp(pos.x, 1f, _world.Width - 1f);
            transform.position = new Vector3(pos.x, pos.y, -0.08f);

            if (_npcId == NPCID.Probe)
            {
                _aiTimer -= dt;
                if (_aiTimer <= 0f && Vector2.Distance(Center, _player.Center) < 34f)
                {
                    _aiTimer = UnityEngine.Random.Range(1.8f, 3.0f);
                    int laserDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(25f, 22f, _difficulty);
                    _manager?.SpawnHostileProjectile(ProjectileID.PinkLaser, Center, dir * 14f, laserDmg);
                }
            }

            if (isBat)
            {
                if (_sr != null) _sr.flipX = (_vel.x >= 0f);
                transform.rotation = Quaternion.identity;
                _animTimer += dt * 14f;
                if (_frames != null && _frames.Length >= 4) _sr.sprite = _frames[((int)_animTimer) % 4];
            }
            else
            {
                Vector2 look = _knockbackTimer > 0f ? toPlayer : _vel;
                if (look.sqrMagnitude > 0.05f)
                    transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(look.y, look.x) * Mathf.Rad2Deg + 180f);
                _animTimer += dt * 8f;
                if (_frames != null && _frames.Length >= 2) _sr.sprite = _frames[((int)_animTimer) % 2];
            }
        }

        private bool MoveWithTiles(float dt, bool autoStep)
        {
            Vector3 pos = transform.position;
            bool hitWall = false;
            float targetX = pos.x + _vel.x * dt;
            if (!OverlapsSolid(new Vector2(targetX, pos.y))) pos.x = targetX;
            else if (autoStep && _grounded && !OverlapsSolid(new Vector2(targetX, pos.y + 1.05f)))
            {
                pos.x = targetX;
                pos.y = Mathf.Ceil(pos.y + 0.01f);
            }
            else { _vel.x = 0f; hitWall = true; }

            float targetY = pos.y + _vel.y * dt;
            int minX = WorldMap.WorldToTileX(pos.x - _halfW + 0.04f);
            int maxX = WorldMap.WorldToTileX(pos.x + _halfW - 0.04f);

            if (_vel.y <= 0f)
            {
                bool hitFloor = false;
                int startTy = WorldMap.WorldToTileY(pos.y - 0.002f), endTy = WorldMap.WorldToTileY(targetY - 0.002f);
                for (int ty = startTy; ty <= endTy && !hitFloor; ty++)
                    for (int tx = minX; tx <= maxX; tx++)
                        if (TileRules.IsSolid(_world, tx, ty) || (pos.y >= -ty - 0.12f && TileRules.IsSolidTop(_world, tx, ty)))
                        {
                            pos.y = -ty; _vel.y = 0f; _grounded = true; hitFloor = true; break;
                        }
                if (!hitFloor) { pos.y = targetY; _grounded = false; }
            }
            else
            {
                bool hitCeil = false;
                int startTy = WorldMap.WorldToTileY(pos.y + _height - 0.002f), endTy = WorldMap.WorldToTileY(targetY + _height + 0.002f);
                for (int ty = startTy; ty >= endTy && !hitCeil; ty--)
                    for (int tx = minX; tx <= maxX; tx++)
                        if (TileRules.IsSolid(_world, tx, ty))
                        {
                            pos.y = -(ty + 1) - _height; _vel.y = 0f; hitCeil = true; break;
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
            int minX = WorldMap.WorldToTileX(feet.x - _halfW + 0.04f), maxX = WorldMap.WorldToTileX(feet.x + _halfW - 0.04f);
            int topTy = WorldMap.WorldToTileY(feet.y + _height - 0.05f), botTy = WorldMap.WorldToTileY(feet.y + 0.05f);
            for (int ty = topTy; ty <= botTy; ty++)
                for (int tx = minX; tx <= maxX; tx++)
                    if (TileRules.IsSolid(_world, tx, ty)) return true;
            return false;
        }

        private bool HasLineOfSight(Vector2 from, Vector2 to)
        {
            float dist = Vector2.Distance(from, to);
            if (dist < 1f) return true;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dist), 2, 48);
            for (int i = 1; i < steps; i++)
            {
                Vector2 p = Vector2.Lerp(from, to, i / (float)steps);
                if (TileRules.IsSolid(_world, WorldMap.WorldToTileX(p.x), WorldMap.WorldToTileY(p.y))) return false;
            }
            return true;
        }

        private void CheckPlayerContact()
        {
            if (_damage <= 0 || DontTakeDamage) return;
            Vector2 pc = _player.Center, ec = Center;
            if (Mathf.Abs(pc.x - ec.x) < (_halfW + PlayerController2D.HalfWidth - 0.1f) &&
                Mathf.Abs(pc.y - ec.y) < (_height * 0.5f + PlayerController2D.Height * 0.5f - 0.1f))
            {
                _player.HurtPlayer(_damage, (pc.x >= ec.x ? 1f : -1f) * 7f, 7f, PlayerDeathReason.ByNpc(DisplayName));
                if (GameDifficultyService.IsProjectileNpc(_npcId)) Destroy(gameObject);
            }
        }

        public void ApplyDebuff(int buffId, float durationSec)
        {
            if (!IsAlive || durationSec <= 0f) return;
            EnemyEntity host = (RealLifeHost != null && RealLifeHost != this) ? RealLifeHost : this;
            switch (buffId)
            {
                case BuffID.OnFire: host._onFireTimer = Mathf.Max(host._onFireTimer, durationSec); break;
                case BuffID.Frostburn: host._frostburnTimer = Mathf.Max(host._frostburnTimer, durationSec); break;
                case BuffID.Poisoned: host._poisonedTimer = Mathf.Max(host._poisonedTimer, durationSec); break;
                case BuffID.CursedInferno: host._cursedInfernoTimer = Mathf.Max(host._cursedInfernoTimer, durationSec); break;
                case BuffID.Ichor: host._ichorTimer = Mathf.Max(host._ichorTimer, durationSec); break;
                case BuffID.Venom: host._venomTimer = Mathf.Max(host._venomTimer, durationSec); break;
                case BuffID.ShadowFlame: host._shadowFlameTimer = Mathf.Max(host._shadowFlameTimer, durationSec); break;
                case BuffID.BetsysCurse: host._betsysCurseTimer = Mathf.Max(host._betsysCurseTimer, durationSec); break;
                case BuffID.Confused: if (!host._isBoss) host._confusedTimer = Mathf.Max(host._confusedTimer, durationSec); break;
                case BuffID.Midas: host._midasTimer = Mathf.Max(host._midasTimer, durationSec); break;
            }
        }

        private void UpdateEnemyDebuffs(float dt)
        {
            if (_onFireTimer > 0f) _onFireTimer = Mathf.Max(0f, _onFireTimer - dt);
            if (_frostburnTimer > 0f) _frostburnTimer = Mathf.Max(0f, _frostburnTimer - dt);
            if (_poisonedTimer > 0f) _poisonedTimer = Mathf.Max(0f, _poisonedTimer - dt);
            if (_cursedInfernoTimer > 0f) _cursedInfernoTimer = Mathf.Max(0f, _cursedInfernoTimer - dt);
            if (_ichorTimer > 0f) _ichorTimer = Mathf.Max(0f, _ichorTimer - dt);
            if (_venomTimer > 0f) _venomTimer = Mathf.Max(0f, _venomTimer - dt);
            if (_shadowFlameTimer > 0f) _shadowFlameTimer = Mathf.Max(0f, _shadowFlameTimer - dt);
            if (_betsysCurseTimer > 0f) _betsysCurseTimer = Mathf.Max(0f, _betsysCurseTimer - dt);
            if (_confusedTimer > 0f) _confusedTimer = Mathf.Max(0f, _confusedTimer - dt);
            if (_midasTimer > 0f) _midasTimer = Mathf.Max(0f, _midasTimer - dt);

            if (_sr != null && _hitFlashTimer <= 0f)
            {
                if (_ichorTimer > 0f) _sr.color = new Color(1f, 0.92f, 0.35f, _baseTint.a);
                else if (_venomTimer > 0f) _sr.color = new Color(0.78f, 0.42f, 1f, _baseTint.a);
                else if (_cursedInfernoTimer > 0f) _sr.color = new Color(0.62f, 1f, 0.38f, _baseTint.a);
                else if (_frostburnTimer > 0f) _sr.color = new Color(0.55f, 0.92f, 1f, _baseTint.a);
                else _sr.color = _baseTint;
            }

            if (RealLifeHost != null && RealLifeHost != this) return;

            int dps = 0;
            if (_onFireTimer > 0f) dps += 4;
            if (_frostburnTimer > 0f) dps += 8;
            if (_poisonedTimer > 0f) dps += 6;
            if (_cursedInfernoTimer > 0f) dps += 24;
            if (_venomTimer > 0f) dps += 30;
            if (_shadowFlameTimer > 0f) dps += 15;
            if (dps <= 0) return;

            _debuffTickAccum += dt;
            if (_debuffTickAccum >= 0.5f)
            {
                int tickDmg = Mathf.Max(1, Mathf.RoundToInt(dps * 0.5f));
                _debuffTickAccum -= 0.5f;
                _hp -= tickDmg;
                for (int i = 0; i < CompanionParts.Count; i++)
                {
                    var part = CompanionParts[i];
                    if (part != null && part.RealLifeHost == this) part._hp = _hp;
                }
                SpawnDamagePopup(tickDmg, false);
                Color dc = _cursedInfernoTimer > 0f ? new Color(0.45f, 1f, 0.25f, 0.9f)
                         : (_frostburnTimer > 0f ? new Color(0.35f, 0.9f, 1f, 0.9f)
                         : (_venomTimer > 0f || _shadowFlameTimer > 0f ? new Color(0.72f, 0.3f, 1f, 0.9f)
                         : new Color(1f, 0.55f, 0.15f, 0.9f)));
                DustManager.SpawnColorBurst(Center, dc, 3, 2.5f);
                if (_hp <= 0)
                {
                    SoundManager.PlayNpcKilled();
                    HandleEntityDeath();
                }
            }
        }

        public bool TakeDamage(int rawDamage, float kbDirX, float knockBack, bool isCrit, int armorPenetration = 0)
        {
            if (!IsAlive || _immuneTimer > 0f || DontTakeDamage) return false;

            EnemyEntity pool = (RealLifeHost != null && RealLifeHost != this) ? RealLifeHost : this;
            int debuffDefReduction = (pool._ichorTimer > 0f ? 15 : 0) + (pool._betsysCurseTimer > 0f ? 40 : 0);
            int effDef = Mathf.Max(0, _defense - debuffDefReduction - Mathf.Max(0, armorPenetration));
            int dmg = Mathf.Max(1, rawDamage - Mathf.CeilToInt(effDef * 0.5f));
            pool._hp -= dmg;
            _hp = pool._hp;
            _maxHp = pool._maxHp;

            for (int i = 0; i < pool.CompanionParts.Count; i++)
            {
                var part = pool.CompanionParts[i];
                if (part != null && part.RealLifeHost == pool) { part._hp = pool._hp; part._maxHp = pool._maxHp; }
            }

            _immuneTimer = 0.18f;
            _hitFlashTimer = 0.16f;
            if ((!IsBoss || _npcId == NPCID.BrainofCthulhu) && _knockBackResist > 0.01f)
            {
                float kbScale = Mathf.Clamp(_knockBackResist, 0.1f, 1.5f);
                _knockbackTimer = 0.25f;
                _vel.x = kbDirX * Mathf.Clamp(knockBack * 1.8f * kbScale, 2f, 12f);
                _vel.y = Mathf.Clamp(knockBack * 1.4f * kbScale, 3f, 10f);
                _grounded = false;
            }

            if (_npcId == NPCID.TheDestroyerBody && pool._hp > 0 && PartFlag == 0 && UnityEngine.Random.Range(0, 25) == 0)
            {
                PartFlag = 1;
                _baseTint = new Color(0.68f, 0.68f, 0.72f, 1f);
                _manager?.SpawnNpcById(NPCID.Probe, Center);
            }

            SpawnDamagePopup(dmg, isCrit);
            Color bloodCol = (_kind == EnemyKind.GreenSlime || _kind == EnemyKind.BlueSlime || _npcId == NPCID.KingSlime)
                ? _baseTint : new Color(0.82f, 0.14f, 0.14f, 1f);
            DustManager.SpawnColorBurst(Center, bloodCol, pool._hp > 0 ? 7 : 18, pool._hp > 0 ? 5f : 7.5f);
            if (pool._hp > 0) SoundManager.PlayNpcHit();
            else { SoundManager.PlayNpcKilled(); pool.HandleEntityDeath(); }
            return true;
        }

        private void TryOpenBlockingDoor(int dirX)
        {
            if (_world == null) return;
            int tx = WorldMap.WorldToTileX(Center.x + dirX * (_halfW + 0.55f)), ty = WorldMap.WorldToTileY(Center.y);
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty) || _world.GetTileType(tx, ty) != TileID.ClosedDoor) return;
            int topY = ty;
            while (topY > 0 && _world.IsActive(tx, topY - 1) && _world.GetTileType(tx, topY - 1) == TileID.ClosedDoor) topY--;
            int openDir = dirX >= 0 ? 1 : -1, doorSideX = tx + openDir;
            if (!_world.InBounds(doorSideX, topY + 2)) return;
            for (int dy = 0; dy < 3; dy++) if (_world.IsActive(doorSideX, topY + dy)) return;
            int leftX = Math.Min(tx, doorSideX);
            for (int dy = 0; dy < 3; dy++)
            {
                _world.SetTile(leftX, topY + dy, TileID.OpenDoor, active: true, frameX: (short)(openDir > 0 ? 0 : 36), frameY: (short)(dy * 18));
                _world.SetTile(leftX + 1, topY + dy, TileID.OpenDoor, active: true, frameX: (short)(openDir > 0 ? 18 : 54), frameY: (short)(dy * 18));
            }
            SoundManager.PlayDoor(true);
        }

        private void DropLoot(bool broadcastBossDefeat = true)
        {
            if (_isBoss && broadcastBossDefeat)
            {
                LastEndedBossName = DisplayName;
                LastEndedBossDefeated = true;
            }
            WorldEventManager.Instance?.OnEnemyKilled(_npcId, DisplayName, _manager);
            TownNpcManager.NotifyNpcDefeated(_world, _npcId, _isBoss && broadcastBossDefeat);
            if (_worldCtrl != null)
            {
                float coinVal = _midasTimer > 0f ? _coinValue * 1.3f : _coinValue;
                NpcDropResolver.ResolveAndSpawnDrops(_npcId, _aiStyle, _isBoss && broadcastBossDefeat, coinVal, Center, _worldCtrl, IsExpertMode, IsMasterMode);
            }
        }

        private void SpawnDamagePopup(int dmg, bool isCrit) =>
            PopupTextManager.SpawnCombatDamage(dmg, isCrit, new Vector2(Center.x, Center.y + _height * 0.5f));
    }

    public class FloatingDamagePopup : MonoBehaviour
    {
        private float _life = 0.65f, _vy = 3.2f;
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
