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
    /// Vanilla-aligned enemy spawner + combat sprite cache:
    /// - Daytime: Green / Blue Slimes on surface
    /// - Nighttime: Zombies & Demon Eyes around player
    /// - Press M to spawn a test enemy on demand.
    /// </summary>
    public class EnemyManager : MonoBehaviour
    {
        public int maxActiveEnemies = 5;
        public float spawnIntervalSeconds = 4.5f;
        public bool AutoSpawnEnabled { get; set; } = true;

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
        private readonly RuntimeSpriteCache _runtimeSprites = new RuntimeSpriteCache();
        private float _spawnTimer = 2f;

        private static readonly Dictionary<int, int> KnownNpcFrameCounts = new Dictionary<int, int>
        {
            { NPCID.BlueSlime, 2 }, { NPCID.DemonEye, 2 }, { NPCID.Zombie, 3 }, { NPCID.EyeofCthulhu, 6 },
            { NPCID.ServantofCthulhu, 2 }, { NPCID.EaterofSouls, 2 }, { NPCID.Skeleton, 15 },
            { NPCID.CaveBat, 5 }, { NPCID.KingSlime, 6 }, { NPCID.JungleBat, 5 }, { NPCID.Antlion, 5 },
            { NPCID.IceSlime, 2 }, { NPCID.SpikedIceSlime, 2 }, { NPCID.ZombieEskimo, 3 },
            { NPCID.Crimera, 2 }, { NPCID.FaceMonster, 15 }, { NPCID.Hellbat, 5 }, { NPCID.LavaSlime, 2 }
        };

        public void Initialize(
            WorldMap world,
            TerrariaWorldController worldCtrl,
            PlayerController2D player,
            GameContentCatalog catalog)
        {
            _world = world;
            _worldCtrl = worldCtrl;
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
            TerrariaMod.Core.SoundManager.PlayBossRoar();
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
                 bossNpcId == NPCID.Retinazer || bossNpcId == NPCID.TheDestroyer || bossNpcId == NPCID.SkeletronPrime) && _world.DayTime)
                return false;
            if (EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive) return false;

            if (bossNpcId == NPCID.EyeofCthulhu)
                return TrySummonEyeOfCthulhu();

            Vector2 offset = new Vector2(14f, 8f);
            Color? tint = bossNpcId == NPCID.KingSlime ? new Color(0.28f, 0.56f, 0.98f, 0.90f) : (Color?)null;
            SpawnNpcById(bossNpcId, _player.Center + offset, tint);
            TerrariaMod.Core.SoundManager.PlayBossRoar();

            // Companion parts for multi-part bosses (Twins / Skeletron Hands / Brain Creepers)
            if (bossNpcId == NPCID.Retinazer)
                SpawnNpcById(NPCID.Spazmatism, _player.Center + new Vector2(-14f, 8f));
            else if (bossNpcId == NPCID.SkeletronHead)
            {
                SpawnNpcById(NPCID.SkeletronHand, _player.Center + new Vector2(10f, 4f));
                SpawnNpcById(NPCID.SkeletronHand, _player.Center + new Vector2(18f, 4f));
            }
            else if (bossNpcId == NPCID.BrainofCthulhu)
            {
                for (int i = 0; i < 6; i++)
                {
                    float ang = i * Mathf.PI * 2f / 6f;
                    SpawnNpcById(NPCID.Creeper, _player.Center + offset + new Vector2(Mathf.Cos(ang) * 4f, Mathf.Sin(ang) * 4f));
                }
            }

            TerrariaMod.Core.SoundManager.PlayNpcKilled();
            return true;
        }

        public void SpawnHostileProjectile(int projId, Vector2 pos, Vector2 velocity, int damage)
        {
            if (_world == null || _player == null) return;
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

            Sprite sp = LoadSingleSprite($"Projectile_{projId}", $"Assets/Sprites/Projectile/Projectile_{projId}.png");
            _projSpriteCache[projId] = sp;
            return sp != null ? sp : _arrowSprite;
        }

        public Sprite[] GetNpcFrames(int npcId)
        {
            if (_npcFrameCache.TryGetValue(npcId, out var cached))
                return cached;

            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.NPCs.GetById(npcId) : null;
            int spriteNpcId = (def != null && def.baseNpcId > 0) ? def.baseNpcId : npcId;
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

            Sprite[] frames = LoadVerticalFrames(key, path, Mathf.Max(1, framesCount));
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
            return count;
        }

        private void Update()
        {
            if (_world == null || _player == null) return;

            if (TerrariaInput.GetKeyDown(Key.F7))
                SpawnEnemyNearPlayer(forceNear: true);
            if (TerrariaInput.GetKeyDown(Key.F8))
            {
                if (_world.DayTime) { _world.DayTime = false; _world.Time = 0; }
                TrySummonEyeOfCthulhu();
            }

            if (!AutoSpawnEnabled)
                return;

            float activeSlots = 0f;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e != null && e.IsAlive)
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
                }
                _spawnTimer = spawnIntervalSeconds * mult;
                SpawnEnemyNearPlayer(forceNear: false);
            }
        }

        public void SpawnEnemyNearPlayer(bool forceNear)
        {
            if (_world == null || _player == null) return;

            int ptx = WorldMap.WorldToTileX(_player.Center.x);
            int pty = WorldMap.WorldToTileY(_player.Center.y);
            int dir = Random.value < 0.5f ? -1 : 1;
            int dist = forceNear ? Random.Range(10, 16) : Random.Range(22, 36);
            int sx = Mathf.Clamp(ptx + dir * dist, 5, _world.Width - 6);

            // Find ground surface near pty with at least 3 tiles of vertical headroom
            int groundY = -1;
            for (int y = Mathf.Max(5, pty - 14); y <= Mathf.Min(_world.Height - 4, pty + 18); y++)
            {
                if (!TileRules.IsSolid(_world, sx, y - 1) &&
                    !TileRules.IsSolid(_world, sx, y - 2) &&
                    !TileRules.IsSolid(_world, sx, y - 3) &&
                    TileRules.IsSolid(_world, sx, y))
                {
                    groundY = y;
                    break;
                }
            }
            if (groundY < 0) return;

            // Biome + depth + day/night data-driven spawn pool (NPCs.json)
            string env = EvaluateEnvironment(_world, sx, groundY);
            bool underworld = groundY >= _world.Height - 40;
            bool underground = groundY >= _world.SurfaceLayer + 16;

            int npcId;
            Color? tintOverride = null;
            bool isFlyingSpawn = false;
            var ev = WorldEventManager.Instance;

            if (ev != null && ev.IsGoblinArmy && !underground && !underworld)
            {
                int[] gobs = { NPCID.GoblinPeon, NPCID.GoblinThief, NPCID.GoblinWarrior, NPCID.GoblinSorcerer };
                npcId = gobs[Random.Range(0, gobs.Length)];
            }
            else if (ev != null && ev.IsSlimeRain && !underground && !underworld)
            {
                npcId = Random.value < 0.25f ? NPCID.PurpleSlime : NPCID.BlueSlime;
                groundY = Mathf.Max(6, groundY - 12); // drop from sky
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

            SpawnNpcById(npcId, new Vector2(sx + 0.5f, -groundY), tintOverride);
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

        private Sprite[] LoadVerticalFrames(string key, string editorAssetPath, int frameCount)
        {
            Texture2D tex = ResolveTexture(key, editorAssetPath);
            if (tex == null) return null;
            int fh = tex.height / frameCount;
            var arr = new Sprite[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                int yFromBot = tex.height - (i + 1) * fh;
                arr[i] = _runtimeSprites.GetOrCreate(tex, new Rect(0, yFromBot, tex.width, fh), new Vector2(0.5f, 0f), 16f);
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
