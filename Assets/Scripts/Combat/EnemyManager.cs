using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// Vanilla-aligned enemy spawner + multi-part Boss assembler + combat sprite cache:
    /// - Assembles full ParentPart/ChildPart worm chains (EoW 65/70 segments, Destroyer 80 segments with RealLifeHost)
    /// - Assembles Brain of Cthulhu + 20 Creepers, Skeletron + 2 Hands, Skeletron Prime + 4 Arms, Wall of Flesh + 2 Eyes + Tethered Hungry
    /// - Daytime/Nighttime/Biome data-driven regular enemy spawning.
    /// </summary>
    public partial class EnemyManager : MonoBehaviour
    {
        public int maxActiveEnemies = 5;
        public float spawnIntervalSeconds = 4.5f;
        public bool AutoSpawnEnabled { get; set; } = true;
        public bool DebugShortcutsEnabled { get; set; }

        private WorldMap _world;
        private TerrariaWorldController _worldCtrl;
        private PlayerController2D _player;
        private GameContentCatalog _catalog;

        private Sprite[] _slimeFrames;
        private Sprite[] _eyeFrames;
        private Sprite[] _zombieFrames;
        private Sprite[] _skeletonFrames;
        private Sprite[] _batFrames;
        private Sprite[] _servantFrames;
        private Sprite[] _eyeBossFrames;
        private Sprite _arrowSprite;
        private readonly Dictionary<int, Sprite[]> _npcFrameCache = new Dictionary<int, Sprite[]>();
        private readonly Dictionary<int, Sprite> _projSpriteCache = new Dictionary<int, Sprite>();
        private readonly Dictionary<int, Sprite[]> _projFramesCache = new Dictionary<int, Sprite[]>();
        private readonly RuntimeSpriteCache _runtimeSprites = new RuntimeSpriteCache();
        private float _spawnTimer = 2f;

        private static readonly Dictionary<int, int> KnownNpcFrameCounts = new Dictionary<int, int>
        {
            { NPCID.BlueSlime, 2 }, { NPCID.DemonEye, 2 }, { NPCID.Zombie, 3 }, { NPCID.EyeofCthulhu, 6 },
            { NPCID.ServantofCthulhu, 2 }, { NPCID.EaterofSouls, 2 }, { NPCID.Skeleton, 15 },
            { NPCID.CaveBat, 5 }, { NPCID.KingSlime, 6 }, { NPCID.JungleBat, 5 }, { NPCID.Antlion, 5 },
            { NPCID.IceSlime, 2 }, { NPCID.SpikedIceSlime, 2 }, { NPCID.ZombieEskimo, 3 },
            { NPCID.Crimera, 2 }, { NPCID.FaceMonster, 15 }, { NPCID.Hellbat, 5 }, { NPCID.LavaSlime, 2 },
            { NPCID.QueenBee, 12 }, { NPCID.BrainofCthulhu, 8 }, { NPCID.SkeletronHead, 2 },
            { NPCID.SkeletronHand, 2 }, { NPCID.WallofFlesh, 2 }, { NPCID.WallofFleshEye, 2 },
            { NPCID.TheHungry, 6 }, { NPCID.TheHungryII, 3 }, { NPCID.Retinazer, 6 },
            { NPCID.Spazmatism, 6 }, { NPCID.SkeletronPrime, 6 }, { NPCID.Probe, 1 },
            { NPCID.ZombieMerman, 14 }, { NPCID.EyeballFlyingFish, 4 }, { NPCID.BloodNautilus, 4 },
            { NPCID.BloodSquid, 6 }, { NPCID.GoblinShark, 21 }, { NPCID.BloodEelHead, 1 },
            { NPCID.DukeFishron, 8 }
        };

        public void Initialize(
            WorldMap world,
            TerrariaWorldController worldCtrl,
            PlayerController2D player,
            GameContentCatalog catalog)
        {
            ResetDungeonRitual();
            _ritualRetryTime = 0f;
            _world = world;
            _worldCtrl = worldCtrl;
            if (_worldCtrl != null) _worldCtrl.Enemies = this;
            _player = player;
            _catalog = catalog;

            _slimeFrames = LoadVerticalFrames("NPC_1", "Assets/Sprites/NPC/NPC_1.png", 2);
            _eyeFrames = LoadVerticalFrames("NPC_2", "Assets/Sprites/NPC/NPC_2.png", 2);
            _zombieFrames = LoadVerticalFrames("NPC_3", "Assets/Sprites/NPC/NPC_3.png", 3);
            _skeletonFrames = LoadVerticalFrames("NPC_21", "Assets/Sprites/NPC/NPC_21.png", 15);
            _batFrames = LoadVerticalFrames("NPC_49", "Assets/Sprites/NPC/NPC_49.png", 5);
            _servantFrames = LoadVerticalFrames("NPC_5", "Assets/Sprites/NPC/NPC_5.png", 2);
            _eyeBossFrames = LoadVerticalFrames("NPC_4", "Assets/Sprites/NPC/NPC_4.png", 6);
            _arrowSprite = LoadSingleSprite("Projectile_1", "Assets/Sprites/Projectile/Projectile_1.png");
        }

        private void OnDestroy()
        {
            _runtimeSprites.Dispose();
        }

        private static readonly SceneMetrics SharedMetrics = new SceneMetrics();

        public static string EvaluateEnvironment(WorldMap world, int tx, int ty)
        {
            if (world == null) return "森林";
            SharedMetrics.Evaluate(world, tx, ty);
            return SharedMetrics.FormatLocation();
        }

        public bool TrySummonEyeOfCthulhu()
        {
            if (_world == null || _player == null) return false;
            if (_world.DayTime) return false;
            if (EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive) return false;

            var go = new GameObject("Boss_EyeOfCthulhu");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(_player.Center.x + 12f, _player.Center.y + 18f, -0.08f);
            var boss = go.AddComponent<EnemyEntity>();
            boss.Initialize(EnemyKind.EyeOfCthulhu, _world, _worldCtrl, _player, _eyeBossFrames, this);
            SoundManager.PlayBossRoar();
            return true;
        }

        public bool TrySummonKingSlime()
        {
            return TrySummonBoss(NPCID.KingSlime);
        }

        public bool TrySummonBoss(int bossNpcId)
        {
            if (_world == null || _player == null) return false;
            if ((bossNpcId == NPCID.EyeofCthulhu || bossNpcId == NPCID.SkeletronHead ||
                 bossNpcId == NPCID.Retinazer || bossNpcId == NPCID.Spazmatism ||
                 bossNpcId == NPCID.TheDestroyer || bossNpcId == NPCID.SkeletronPrime) && _world.DayTime)
                return false;
            if (EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive) return false;

            if (bossNpcId == NPCID.EyeofCthulhu)
                return TrySummonEyeOfCthulhu();

            Vector2 spawnPos = _player.Center + new Vector2(14f, 8f);
            bool isExpert = GameDifficultyLevel.FromWorldGameMode(_world.GameMode) >= GameDifficultyLevel.Expert;

            if (bossNpcId == NPCID.EaterofWorldsHead)
            {
                // GetEaterOfWorldsSegmentsCount @ RVA 0x12CFAE8: Classic 65 body segments, Expert/Master 70 body segments
                int bodyCount = isExpert ? 70 : 65;
                SpawnWormChain(NPCID.EaterofWorldsHead, NPCID.EaterofWorldsBody, NPCID.EaterofWorldsTail, bodyCount, spawnPos, sharedRealLife: false);
            }
            else if (bossNpcId == NPCID.TheDestroyer)
            {
                // GetDestroyerSegmentsCount @ RVA 0x12CFA1C: 1 Head + 80 Body + 1 Tail sharing RealLifeHost = head
                SpawnWormChain(NPCID.TheDestroyer, NPCID.TheDestroyerBody, NPCID.TheDestroyerTail, 80, spawnPos, sharedRealLife: true);
            }
            else if (bossNpcId == NPCID.BrainofCthulhu)
            {
                // Brain + 20 Creepers (GetBrainOfCthuluCreepersCount @ RVA 0x124E7B8)
                var brain = SpawnNpcById(NPCID.BrainofCthulhu, spawnPos);
                if (brain != null)
                {
                    brain.DontTakeDamage = true;
                    for (int i = 0; i < 20; i++)
                    {
                        float ang = i * Mathf.PI * 2f / 20f;
                        var creeper = SpawnNpcById(NPCID.Creeper, spawnPos + new Vector2(Mathf.Cos(ang) * 4.5f, Mathf.Sin(ang) * 4.5f));
                        if (creeper != null)
                        {
                            creeper.ParentPart = brain;
                            creeper.AI[0] = i * 0.35f;
                            brain.CompanionParts.Add(creeper);
                        }
                    }
                }
            }
            else if (bossNpcId == NPCID.SkeletronHead)
            {
                return TrySummonSkeletron(spawnPos);
            }
            else if (bossNpcId == NPCID.SkeletronPrime)
            {
                var head = SpawnNpcById(NPCID.SkeletronPrime, spawnPos);
                if (head != null)
                {
                    int[] armTypes = { NPCID.PrimeCannon, NPCID.PrimeSaw, NPCID.PrimeVice, NPCID.PrimeLaser };
                    float[] armSides = { -1f, -1f, 1f, 1f };
                    for (int i = 0; i < armTypes.Length; i++)
                    {
                        var arm = SpawnNpcById(armTypes[i], spawnPos + new Vector2(armSides[i] * 6f, (i % 2 == 0) ? 3f : -3f));
                        if (arm != null)
                        {
                            arm.ParentPart = head;
                            arm.ArmSide = armSides[i];
                            head.CompanionParts.Add(arm);
                        }
                    }
                }
            }
            else if (bossNpcId == NPCID.WallofFlesh)
            {
                SpawnWallOfFleshBoss(_player.Center);
            }
            else if (bossNpcId == NPCID.Retinazer || bossNpcId == NPCID.Spazmatism)
            {
                var ret = SpawnNpcById(NPCID.Retinazer, _player.Center + new Vector2(-14f, 8f));
                var spaz = SpawnNpcById(NPCID.Spazmatism, _player.Center + new Vector2(14f, 8f));
                if (ret != null && spaz != null)
                {
                    ret.CompanionParts.Add(spaz);
                    spaz.CompanionParts.Add(ret);
                }
            }
            else
            {
                Color? tint = bossNpcId == NPCID.KingSlime ? new Color(0.28f, 0.56f, 0.98f, 0.90f) : (Color?)null;
                SpawnNpcById(bossNpcId, spawnPos, tint);
            }

            SoundManager.PlayBossRoar();
            return true;
        }

        public EnemyEntity SpawnWormChain(int headId, int bodyId, int tailId, int bodyCount, Vector2 headPos, bool sharedRealLife)
        {
            EnemyEntity head = SpawnNpcById(headId, headPos);
            if (head == null) return null;

            EnemyEntity prev = head;
            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 segPos = headPos - new Vector2(0f, (i + 1) * 0.85f);
                EnemyEntity body = SpawnNpcById(bodyId, segPos);
                if (body == null) continue;
                body.ParentPart = prev;
                prev.ChildPart = body;
                if (sharedRealLife)
                {
                    body.RealLifeHost = head;
                    head.CompanionParts.Add(body);
                }
                prev = body;
            }

            Vector2 tailPos = headPos - new Vector2(0f, (bodyCount + 1) * 0.85f);
            EnemyEntity tail = SpawnNpcById(tailId, tailPos);
            if (tail != null)
            {
                tail.ParentPart = prev;
                prev.ChildPart = tail;
                if (sharedRealLife)
                {
                    tail.RealLifeHost = head;
                    head.CompanionParts.Add(tail);
                }
            }
            return head;
        }

        internal void SacrificeGuide(Vector2 dollCenter, int dollCount)
        {
            var town = TownNpcEntity.ActiveTownNpcs;
            TownNpcEntity guide = null;
            for (int i = 0; i < town.Count; i++)
                if (town[i] != null && town[i].NpcId == NPCID.Guide && town[i].BelongsToWorld(_world))
                {
                    guide = town[i];
                    break;
                }
            if (guide == null) return;

            guide.KillTownNpc();
            if (WorldMap.WorldToTileY(dollCenter.y) >= _world.Height - 200 &&
                (EnemyEntity.WofMouthInstance == null || !EnemyEntity.WofMouthInstance.IsAlive) &&
                SpawnWallOfFleshBoss(dollCenter))
                SoundManager.PlayBossRoar();

            if (dollCount <= 1) return;
            var additionalVictims = new List<TownNpcEntity>();
            for (int i = 0; i < town.Count; i++)
                if (town[i] != null && town[i].CanBeGuideDollCollateral(_world))
                    additionalVictims.Add(town[i]);
            for (int i = 1; i < dollCount && additionalVictims.Count > 0; i++)
            {
                int victim = Random.Range(0, additionalVictims.Count);
                additionalVictims[victim].KillTownNpc();
                additionalVictims.RemoveAt(victim);
            }
        }

        private bool SpawnWallOfFleshBoss(Vector2 anchor)
        {
            float sideDir = anchor.x > (_world.Width * 0.5f) ? 1f : -1f;
            Vector2 mouthPos = new Vector2(
                Mathf.Clamp(anchor.x - sideDir * 22f, 44f, _world.Width - 44f),
                anchor.y);

            var mouth = SpawnNpcById(NPCID.WallofFlesh, mouthPos);
            if (mouth == null) return false;

            // Upper & lower eyes sharing RealLifeHost = mouth with independent eye defense (0 Classic / 6 Expert)
            float[] eyeSides = { 1f, -1f };
            for (int i = 0; i < eyeSides.Length; i++)
            {
                var eye = SpawnNpcById(NPCID.WallofFleshEye, mouthPos + new Vector2(0f, eyeSides[i] * 5.5f));
                if (eye != null)
                {
                    eye.RealLifeHost = mouth;
                    eye.ParentPart = mouth;
                    eye.ArmSide = eyeSides[i];
                    mouth.CompanionParts.Add(eye);
                }
            }

            // Spawn 8 tethered TheHungry (115) along the wall
            for (int i = 0; i < 8; i++)
            {
                float yOff = -10.5f + i * 3.0f;
                var hungry = SpawnNpcById(NPCID.TheHungry, mouthPos + new Vector2(sideDir * 2f, yOff));
                if (hungry != null)
                {
                    hungry.ParentPart = mouth;
                    hungry.ArmSide = yOff;
                    mouth.CompanionParts.Add(hungry);
                }
            }
            return true;
        }

        public void SpawnHostileProjectile(int projId, Vector2 pos, Vector2 velocity, int damage)
        {
            if (_world == null || _player == null || _player.IsDead) return;
            var go = new GameObject($"HostileProj_{projId}");
            var proj = go.AddComponent<ProjectileEntity>();
            proj.InitializeFromDef(projId, _world, _worldCtrl, _player, GetProjectileSprite(projId), pos, velocity, damage, 2f, 0, 0, forceFriendly: false, forceHostile: true);
        }

        public void SpawnServantAt(Vector2 worldPos)
        {
            if (_world == null || _player == null) return;
            var go = new GameObject("Enemy_ServantOfCthulhu");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, -0.08f);
            var minion = go.AddComponent<EnemyEntity>();
            minion.Initialize(EnemyKind.ServantOfCthulhu, _world, _worldCtrl, _player, _servantFrames, this);
        }

        public Sprite GetArrowSprite() => _arrowSprite;

        public Sprite GetProjectileSprite(int projId)
        {
            if (projId <= 0) return _arrowSprite;
            if (_projSpriteCache.TryGetValue(projId, out var cached))
                return cached != null ? cached : _arrowSprite;

            Sprite[] frames = GetProjectileFrames(projId);
            Sprite sp = (frames != null && frames.Length > 0) ? frames[0] : null;
            _projSpriteCache[projId] = sp;
            return sp != null ? sp : _arrowSprite;
        }

        public Sprite[] GetProjectileFrames(int projId)
        {
            if (projId <= 0) return _arrowSprite != null ? new[] { _arrowSprite } : null;
            if (_projFramesCache.TryGetValue(projId, out var cached))
                return cached;

            string key = $"Projectile_{projId}";
            string path = $"Assets/Sprites/Projectile/{key}.png";
            Texture2D tex = ResolveTexture(key, path);
            if (tex == null)
            {
                _projFramesCache[projId] = null;
                return null;
            }

            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.Projectiles.GetById(projId) : null;
            int frameCount = (def != null && def.frameCount > 1) ? def.frameCount : 1;
            if (projId == 85) frameCount = 7; // Flamethrower (98x686 -> 7 frames of 98x98)
            Vector2 pivot = ProjectileEntity.GetThrownExplosiveSpritePivot(projId, def?.height ?? 0,
                tex.height / frameCount);
            if (frameCount <= 1 || tex.height < frameCount * 4)
            {
                var single = new[] { _runtimeSprites.GetOrCreate(tex, new Rect(0, 0, tex.width, tex.height), pivot, 16f) };
                _projFramesCache[projId] = single;
                return single;
            }

            int fh = tex.height / frameCount;
            var arr = new Sprite[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                int yFromBot = tex.height - (i + 1) * fh;
                arr[i] = _runtimeSprites.GetOrCreate(tex, new Rect(0, yFromBot, tex.width, fh), pivot, 16f);
            }
            _projFramesCache[projId] = arr;
            return arr;
        }

        public Sprite[] GetNpcFrames(int npcId)
        {
            if (_npcFrameCache.TryGetValue(npcId, out var cached))
                return cached;

            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.NPCs.GetById(npcId) : null;
            int spriteNpcId = (def != null && def.baseNpcId > 0) ? def.baseNpcId : npcId;
            if (spriteNpcId == NPCID.VileSpitEaterOfWorlds) spriteNpcId = NPCID.VileSpit;
            if (spriteNpcId == NPCID.TownSlimeRed) spriteNpcId = NPCID.BlueSlime;

            string key = $"NPC_{spriteNpcId}";
            string path = $"Assets/Sprites/NPC/{key}.png";
            Texture2D tex = ResolveTexture(key, path);
            if (tex == null)
            {
                _npcFrameCache[npcId] = null;
                return null;
            }

            int framesCount = (def != null && def.frameCount > 0) ? def.frameCount : 1;
            if (framesCount <= 1 && KnownNpcFrameCounts.TryGetValue(spriteNpcId, out int knownFc))
                framesCount = knownFc;

            bool isCenteredPivot =
                npcId is NPCID.SpikeBall or NPCID.BlazingWheel or
                    NPCID.EaterofWorldsHead or NPCID.EaterofWorldsBody or NPCID.EaterofWorldsTail or
                    NPCID.TheDestroyer or NPCID.TheDestroyerBody or NPCID.TheDestroyerTail or
                    NPCID.DevourerHead or NPCID.DevourerBody or NPCID.DevourerTail or
                    NPCID.BloodEelHead or NPCID.BloodEelBody or NPCID.BloodEelTail ||
                (def != null && (def.aiStyle == 6 || def.aiStyle == 37));
            var pivot = isCenteredPivot ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 0f);
            Sprite[] frames = LoadVerticalFrames(key, path, Mathf.Max(1, framesCount), pivot);
            _npcFrameCache[npcId] = frames;
            return frames;
        }

        public EnemyEntity SpawnNpcById(int npcId, Vector2 worldPos, Color? tintOverride = null)
        {
            if (_world == null || _player == null || npcId <= 0) return null;
            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.NPCs.GetById(npcId) : null;
            string goName = def != null && !string.IsNullOrEmpty(def.internalName) ? $"NPC_{def.internalName}" : $"NPC_{npcId}";
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, -0.08f);
            var enemy = go.AddComponent<EnemyEntity>();
            enemy.InitializeFromNpcId(npcId, _world, _worldCtrl, _player, GetNpcFrames(npcId), this, tintOverride);
            return enemy;
        }

        /// <summary>
        /// Routes fished enemies (Blood Moon ZombieMerman/EyeballFlyingFish/GoblinShark/BloodEelHead/Dreadnautilus/SurlySlime &amp; Duke Fishron).
        /// </summary>
        public EnemyEntity SpawnFishedEnemyById(int npcId, Vector2 worldPos)
        {
            if (_world == null || _player == null || npcId <= 0) return null;
            if (npcId == NPCID.BloodEelHead)
                return SpawnWormChain(NPCID.BloodEelHead, NPCID.BloodEelBody, NPCID.BloodEelTail, 14, worldPos, sharedRealLife: true);
            if (npcId == NPCID.TownSlimeRed)
                return SpawnNpcById(npcId, worldPos, new Color(0.86f, 0.22f, 0.25f, 0.92f));
            return SpawnNpcById(npcId, worldPos);
        }

        public int ClearAllEnemies()
        {
            int count = EnemyEntity.ActiveEnemies.Count;
            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e != null)
                {
                    e.gameObject.SetActive(false);
                    Destroy(e.gameObject);
                }
            }
            EnemyEntity.ActiveEnemies.Clear();
            EnemyEntity.ActiveBosses.Clear();
            WorldEventManager.Instance?.ResetLunarEvent();
            return count;
        }

        private void Update()
        {
            if (_world == null || _player == null) return;

            if (DebugShortcutsEnabled && TerrariaInput.GetKeyDown(Key.F7))
                SpawnEnemyNearPlayer(forceNear: true);
            if (DebugShortcutsEnabled && TerrariaInput.GetKeyDown(Key.F8))
            {
                if (_world.DayTime) { _world.DayTime = false; _world.Time = 0; }
                TrySummonEyeOfCthulhu();
            }

            if (!AutoSpawnEnabled)
                return;

            UpdateDungeonRitual();
            if (UpdateDungeonGuardian()) return;

            float activeSlots = 0f;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e != null && e.IsAlive && !e.IsLunarEventPillar)
                    activeSlots += e.NpcSlots;
            }
            var ev = WorldEventManager.Instance;
            bool isBloodMoon = ev != null && ev.IsBloodMoon && !_world.DayTime;
            int effMaxEnemies = isBloodMoon ? Mathf.Max(maxActiveEnemies * 2, 10) : maxActiveEnemies;
            if (activeSlots >= effMaxEnemies)
                return;

            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer <= 0f)
            {
                float mult = 1f;
                if (ev != null)
                {
                    if (ev.IsGoblinArmy) mult = 0.38f;
                    else if (ev.IsSlimeRain) mult = 0.45f;
                    else if (isBloodMoon) mult = 0.40f;
                    else if (ev.GetLunarSectorAt(_player.Center) >= 0) mult = 0.45f;
                }
                _spawnTimer = spawnIntervalSeconds * mult * GetDungeonSpawnIntervalMultiplier();
                SpawnEnemyNearPlayer(forceNear: false);
            }
        }

        public void SpawnEnemyNearPlayer(bool forceNear)
        {
            if (_world == null || _player == null || _player.IsDead) return;

            int ptx = WorldMap.WorldToTileX(_player.Center.x);
            int pty = WorldMap.WorldToTileY(_player.Center.y);
            if (TryHandleDungeonSpawn(ptx, pty, forceNear)) return;
            if (DungeonHabitat.IsUnsafeWall(_world.GetWallType(ptx, pty))) return;
            if (TryHandleTempleSpawn(ptx, pty, forceNear)) return;
            if (_world.GetWallType(ptx, pty) == WallID.LihzahrdBrickUnsafe) return;
            int dir = Random.value < 0.5f ? -1 : 1;
            int dist = forceNear ? Random.Range(10, 16) : Random.Range(22, 36);
            int sx = Mathf.Clamp(ptx + dir * dist, 5, _world.Width - 6);

            int groundY = -1;
            for (int y = Mathf.Max(5, pty - 14); y <= Mathf.Min(_world.Height - 4, pty + 18); y++)
            {
                if (!TileRules.IsSolid(_world, sx, y - 1) &&
                    !TileRules.IsSolid(_world, sx, y - 2) &&
                    !TileRules.IsSolid(_world, sx, y - 3) &&
                    TileRules.IsSolid(_world, sx, y) &&
                    _world.Liquid[_world.Index(sx, y - 1)] <= 32 &&
                    _world.Liquid[_world.Index(sx, y - 2)] <= 32)
                {
                    groundY = y;
                    break;
                }
            }
            if (groundY < 0) return;

            // Never spawn outdoor/cave enemies onto Dungeon/Temple structures or in front of player-safe house walls
            ushort floorTile = _world.GetTileType(sx, groundY);
            ushort airWall1 = _world.GetWallType(sx, groundY - 1);
            ushort airWall2 = _world.GetWallType(sx, groundY - 2);
            ushort floorWall = _world.GetWallType(sx, groundY);
            if (DungeonHabitat.IsDungeonBrick(floorTile) ||
                DungeonHabitat.IsUnsafeWall(airWall1) ||
                DungeonHabitat.IsUnsafeWall(floorWall) ||
                floorTile == TileID.LihzahrdBrick ||
                airWall1 == WallID.LihzahrdBrickUnsafe ||
                floorWall == WallID.LihzahrdBrickUnsafe ||
                TileRules.IsValidHouseWall(airWall1) ||
                TileRules.IsValidHouseWall(airWall2))
                return;

            string env = EvaluateEnvironment(_world, sx, groundY);
            bool underworld = groundY >= _world.Height - 40;
            bool underground = groundY >= _world.SurfaceLayer + 16;

            int npcId;
            Color? tintOverride = null;
            bool isFlyingSpawn = false;
            var ev = WorldEventManager.Instance;
            int lunarSector = ev?.GetLunarSectorAt(new Vector2(sx + 0.5f, -groundY)) ?? -1;

            if (lunarSector >= 0 && ev.GetLunarSectorAt(_player.Center) == lunarSector)
            {
                var enemy = SpawnNpcById(ev.PickLunarEnemy(lunarSector), new Vector2(sx + 0.5f, -groundY));
                if (enemy != null) enemy.LunarSectorIndex = lunarSector;
                return;
            }
            if (ev != null && ev.IsGoblinArmy && !underground && !underworld)
            {
                int[] gobs = { NPCID.GoblinPeon, NPCID.GoblinThief, NPCID.GoblinWarrior, NPCID.GoblinSorcerer };
                npcId = gobs[Random.Range(0, gobs.Length)];
            }
            else if (ev != null && ev.IsSlimeRain && !underground && !underworld)
            {
                npcId = Random.value < 0.25f ? NPCID.PurpleSlime : NPCID.BlueSlime;
                groundY = Mathf.Max(6, groundY - 12);
            }
            else if (ev != null && ev.IsBloodMoon && !_world.DayTime && !underground && !underworld && Random.value < 0.72f)
            {
                float bmRoll = Random.value;
                if (bmRoll < 0.42f) npcId = NPCID.BloodZombie;
                else if (bmRoll < 0.78f) { npcId = NPCID.Drippler; isFlyingSpawn = true; }
                else if (bmRoll < 0.90f) npcId = NPCID.TheGroom;
                else npcId = NPCID.TheBride;
            }
            else if (ev != null && ev.IsRaining && _world.DayTime && !underground && !underworld && Random.value < 0.35f)
            {
                npcId = NPCID.UmbrellaSlime;
            }
            else if (underworld)
            {
                float r = Random.value;
                if (r < 0.40f) { npcId = NPCID.Hellbat; isFlyingSpawn = true; }
                else if (r < 0.75f) { npcId = NPCID.LavaSlime; }
                else { npcId = NPCID.Demon; isFlyingSpawn = true; }
            }
            else if (env.StartsWith("腐化"))
            {
                npcId = Random.value < 0.72f ? NPCID.EaterofSouls : NPCID.DevourerHead;
                isFlyingSpawn = npcId == NPCID.EaterofSouls;
            }
            else if (env.StartsWith("猩红"))
            {
                npcId = Random.value < 0.55f ? NPCID.Crimera : NPCID.FaceMonster;
                isFlyingSpawn = npcId == NPCID.Crimera;
            }
            else if (env.StartsWith("丛林"))
            {
                float r = Random.value;
                if (r < 0.40f) { npcId = NPCID.JungleSlime; }
                else if (r < 0.75f) { npcId = NPCID.JungleBat; isFlyingSpawn = true; }
                else { npcId = NPCID.Hornet; isFlyingSpawn = true; }
            }
            else if (env.StartsWith("雪原"))
            {
                if (!_world.DayTime && !underground)
                    npcId = NPCID.ZombieEskimo;
                else
                    npcId = underground ? NPCID.SpikedIceSlime : NPCID.IceSlime;
            }
            else if (env.StartsWith("沙漠"))
            {
                float r = Random.value;
                if (r < 0.40f) { npcId = NPCID.Vulture; isFlyingSpawn = true; }
                else if (r < 0.75f) { npcId = NPCID.WalkingAntlion; }
                else { npcId = NPCID.Antlion; }
            }
            else if (underground)
            {
                float r = Random.value;
                if (r < 0.42f) { npcId = NPCID.Skeleton; }
                else if (r < 0.78f) { npcId = NPCID.CaveBat; isFlyingSpawn = true; }
                else { npcId = Random.value < 0.35f ? NPCID.MotherSlime : NPCID.BlueSlime; }
            }
            else if (_world.DayTime)
            {
                if (Random.value < 0.65f)
                {
                    var go = new GameObject("Enemy_GreenSlime");
                    go.transform.SetParent(transform, false);
                    go.transform.position = new Vector3(sx + 0.5f, -groundY, -0.08f);
                    go.AddComponent<EnemyEntity>().Initialize(EnemyKind.GreenSlime, _world, _worldCtrl, _player, _slimeFrames, this);
                    return;
                }
                npcId = NPCID.BlueSlime;
            }
            else
            {
                if (Random.value < 0.38f) { npcId = NPCID.DemonEye; isFlyingSpawn = true; }
                else { npcId = NPCID.Zombie; }
            }

            if (isFlyingSpawn)
                groundY = Mathf.Max(6, groundY - 5);

            Vector2 pos = new Vector2(sx + 0.5f, -groundY);
            if (npcId == NPCID.DevourerHead)
                SpawnWormChain(NPCID.DevourerHead, NPCID.DevourerBody, NPCID.DevourerTail, 8, pos, sharedRealLife: true);
            else
                SpawnNpcById(npcId, pos, tintOverride);
        }

        private Texture2D ResolveTexture(string key, string editorAssetPath)
        {
            Texture2D tex = _catalog != null ? _catalog.GetPlayerTexture(key) : null;
#if UNITY_EDITOR
            if (tex == null)
                tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(editorAssetPath);
#endif
            return tex;
        }

        private Sprite[] LoadVerticalFrames(string key, string editorAssetPath, int frameCount, Vector2? pivot = null)
        {
            Texture2D tex = ResolveTexture(key, editorAssetPath);
            if (tex == null) return null;
            int fh = tex.height / frameCount;
            var arr = new Sprite[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                int yFromBot = tex.height - (i + 1) * fh;
                arr[i] = _runtimeSprites.GetOrCreate(tex, new Rect(0, yFromBot, tex.width, fh), pivot ?? new Vector2(0.5f, 0f), 16f);
            }
            return arr;
        }

        private Sprite LoadSingleSprite(string key, string editorAssetPath)
        {
            Texture2D tex = ResolveTexture(key, editorAssetPath);
            if (tex == null) return null;
            return _runtimeSprites.GetOrCreate(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 16f);
        }
    }
}
