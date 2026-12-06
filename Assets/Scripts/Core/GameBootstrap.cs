using System.IO;
using TerrariaMod.Combat;
using TerrariaMod.Data;
using TerrariaMod.Player;
using TerrariaMod.SaveIO;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Core
{
    /// <summary>
    /// Single-entry Phase 3 runtime orchestrator:
    /// loads ItemDatabase & GameContentCatalog, initializes WorldMap from persistent save or
    /// bundled tutorial/World.bytes, wires PlayerController2D + Interaction + GameHUD + SaveIO.
    /// </summary>
    public partial class GameBootstrap : MonoBehaviour
    {
        public GameContentCatalog catalog;
        public Camera mainCamera;

        [Header("Camera")]
        public float defaultOrthoSize = 14f;
        public float minOrthoSize = 7f;
        public float maxOrthoSize = 26f;
        public float cameraSmooth = 10f;

        private ItemDatabase _itemDb;
        private RecipeDatabase _recipeDb;
        private InventoryModel _inventory;
        private WorldMap _world;
        private PlayerSaveData _playerSave;

        private TerrariaWorldController _worldCtrl;
        private TerrariaParallaxBackground _parallaxBg;
        private PlayerController2D _player;
        private PlayerInteraction _interaction;
        private EnemyManager _enemyMgr;
        private TownNpcEntity _guideNpc;
        private TownNpcManager _townNpcMgr;
        private float _metricsTimer;
        private readonly SceneMetrics _sceneMetrics = new SceneMetrics();
        private WorldEventManager _eventMgr;
        private GameHUD _hud;
        private bool _waitForCameraZoomRelease;
        private const string PlayerInvincibilityPrefKey = "TerrariaMod.PlayerInvincibility";

        public WorldMap ActiveWorld => _world;
        public PlayerSaveData ActivePlayerSave => _playerSave;
        public PlayerInteraction ActiveInteraction => _interaction;
        public TerrariaWorldController WorldController => _worldCtrl;
        public SceneMetrics ActiveMetrics => _sceneMetrics;
        public bool TryDungeonNpcAction(TownNpcEntity npc) => _townNpcMgr?.TryDungeonNpcAction(npc, _enemyMgr) == true;
        public bool CanUsePlayerInvincibility => Application.isEditor || Debug.isDebugBuild || IsDevelopmentSession;
        public bool PlayerInvincibilityEnabled => CanUsePlayerInvincibility &&
            PlayerPrefs.GetInt(PlayerInvincibilityPrefKey, 0) != 0;

        public void SetPlayerInvincibility(bool enabled)
        {
            if (!CanUsePlayerInvincibility) return;
            PlayerPrefs.SetInt(PlayerInvincibilityPrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            _player?.SetInvincible(enabled);
            _hud?.RefreshInvincibilityButtonLabel();
            _hud?.ShowToast(enabled ? "无敌已开启" : "无敌已关闭", 2f);
        }

        private string SaveRoot => Path.Combine(Application.persistentDataPath, "TerrariaModSaves");
        private string WorldsDir => Path.Combine(SaveRoot, "Worlds");
        private string DevWorldsDir => Path.Combine(SaveRoot, "DevWorlds");
        private string LastWorldPointerPath => Path.Combine(SaveRoot, "LastWorld.txt");
        private string WorldSavePath => Path.Combine(SaveRoot, "ActiveWorld.wld");
        private string PlayerSavePath => _selectedPlayerPath ?? Path.Combine(SaveRoot, "ActivePlayer.plr");
        private string _activeWorldFileName = "Tutorial.wld";

        private string ResolveWorldFileName(WorldMap world)
        {
            string raw = world != null && !string.IsNullOrWhiteSpace(world.WorldName) ? world.WorldName.Trim() : "ActiveWorld";
            foreach (char c in Path.GetInvalidFileNameChars())
                raw = raw.Replace(c, '_');
            raw = raw.Replace(' ', '_');
            if (world != null && world.WorldName != "Tutorial" && world.WorldId != 0)
                return $"{raw}_{world.WorldId}.wld";
            return $"{raw}.wld";
        }

        private string ActiveWorldSavePath => _selectedWorldPath ?? Path.Combine(IsDevelopmentSession ? DevWorldsDir : WorldsDir, _activeWorldFileName);

        private void Start()
        {
            if (catalog == null)
                catalog = Resources.Load<GameContentCatalog>("GameContentCatalog");

            if (mainCamera == null)
                mainCamera = Camera.main;
            if (mainCamera != null)
            {
                mainCamera.orthographic = true;
                mainCamera.orthographicSize = defaultOrthoSize;
                mainCamera.backgroundColor = new Color(0.39f, 0.62f, 0.94f, 1f);
            }

            InitializeItemDatabase();
            _sessionLibrary = new SessionLibrary(SaveRoot);
            _sessionLibrary.ImportPreviousSession();
            var menu = new GameObject("StartupMenu").AddComponent<StartupMenu>();
            menu.Initialize(this, _sessionLibrary, catalog);
        }

        private void Update()
        {
            TerrariaInput.Tick();
        }

        private void LateUpdate()
        {
            if (mainCamera == null || _player == null) return;

            UpdateCameraZoom();

            Vector3 target = new Vector3(_player.transform.position.x, _player.transform.position.y + 1.5f, -10f);
            if (_world != null)
            {
                float halfH = mainCamera.orthographicSize;
                float halfW = halfH * mainCamera.aspect;
                target.x = Mathf.Clamp(target.x, halfW, Mathf.Max(halfW, _world.Width - halfW));
                target.y = Mathf.Clamp(target.y, -(_world.Height - halfH), -halfH);
            }
            mainCamera.transform.position = Vector3.Lerp(mainCamera.transform.position, target, 1f - Mathf.Exp(-cameraSmooth * Time.deltaTime));
            _worldCtrl?.SyncToCamera();

            _eventMgr?.Step(_world, Time.deltaTime, _player, _enemyMgr, _sceneMetrics);

            _metricsTimer -= Time.deltaTime;
            if (_metricsTimer <= 0f && _world != null)
            {
                _metricsTimer = 0.25f;
                int ptx = WorldMap.WorldToTileX(_player.Center.x);
                int pty = WorldMap.WorldToTileY(_player.Center.y);
                _sceneMetrics.Evaluate(_world, ptx, pty);
                bool raining = _eventMgr != null && _eventMgr.IsRaining;
                bool blood = _eventMgr != null && _eventMgr.IsBloodMoon;
                bool slime = _eventMgr != null && _eventMgr.IsSlimeRain;
                bool goblin = _eventMgr != null && _eventMgr.IsGoblinArmy;
                _sceneMetrics.ResolveWaterStyle(blood && !_world.DayTime, out int waterLiquidId, out int waterWaterfallId);
                _worldCtrl?.SetWaterStyle(waterLiquidId, waterWaterfallId);
                SoundManager.Instance?.UpdateMusic(_sceneMetrics, _world, raining, blood, slime, goblin);
            }
            _parallaxBg?.SyncToCamera();
        }

        private void UpdateCameraZoom()
        {
            float touchZoom = TerrariaInput.ConsumeZoomDelta();
            bool zoomIn = TerrariaInput.GetAction(InputActionId.ViewZoomIn);
            bool zoomOut = TerrariaInput.GetAction(InputActionId.ViewZoomOut);
            if ((_hud != null && _hud.IsMapHandlingZoom) || _waitForCameraZoomRelease)
            {
                _waitForCameraZoomRelease = zoomIn || zoomOut;
                return;
            }

            float zoomInput = touchZoom;
            if (zoomIn) zoomInput += 12f * Time.deltaTime;
            if (zoomOut) zoomInput -= 12f * Time.deltaTime;
            if (Mathf.Abs(zoomInput) > 0.001f)
                mainCamera.orthographicSize = Mathf.Clamp(mainCamera.orthographicSize - zoomInput, minOrthoSize, maxOrthoSize);
        }

        public void SaveSession()
        {
            if (_world == null || _playerSave == null) return;
            Directory.CreateDirectory(SaveRoot);
            Directory.CreateDirectory(IsDevelopmentSession ? DevWorldsDir : WorldsDir);
            _activeWorldFileName = _selectedWorldPath != null ? Path.GetFileName(_selectedWorldPath) : ResolveWorldFileName(_world);
            _inventory.ExportToSave(_playerSave);
            WorldSaveIO.SaveWorld(_world, ActiveWorldSavePath);
            if (!IsDevelopmentSession && _selectedWorldPath == null) WorldSaveIO.SaveWorld(_world, WorldSavePath);
            if (IsDevelopmentSession) File.WriteAllText(LastWorldPointerPath, _activeWorldFileName);
            PlayerSaveIO.SaveFullPlayer(_playerSave, PlayerSavePath);
            _hud?.ShowToast($"已保存存档 ({_world.WorldName})");
        }

        public void ReloadSession()
        {
            string targetWld = File.Exists(ActiveWorldSavePath) ? ActiveWorldSavePath : WorldSavePath;
            if (!File.Exists(targetWld) || !File.Exists(PlayerSavePath))
            {
                _hud?.ShowToast("尚无本地存档，已为你先保存当前状态");
                SaveSession();
                return;
            }
            _world = WorldSaveIO.LoadWorld(targetWld);
            _playerSave = PlayerSaveIO.LoadFullPlayer(PlayerSavePath);
            _inventory.ImportFromSave(_playerSave);
            BindLoadedWorldToSystems(buildTestPool: false);
            _hud?.ShowToast($"已从存档重读「{_world.WorldName}」");
        }

        public void ResetToTutorial()
        {
            if (!IsDevelopmentSession) return;
            _selectedWorldPath = null;
            _activeWorldFileName = "Tutorial.wld";
            LoadOrCreateSession(preferPersistentSave: false);
            _hud?.ShowToast("已重置为原版 Tutorial 初始测试区");
        }

        public void SwitchToSavedTutorial()
        {
            if (!IsDevelopmentSession) return;
            _selectedWorldPath = null;
            string tutPath = Path.Combine(DevWorldsDir, "Tutorial.wld");
            if (File.Exists(tutPath))
            {
                _world = WorldSaveIO.LoadWorld(tutPath);
                _activeWorldFileName = "Tutorial.wld";
                File.WriteAllText(LastWorldPointerPath, _activeWorldFileName);
                BindLoadedWorldToSystems(buildTestPool: _world.FindChest(_world.SpawnX + 2, _world.SpawnY - 1) == null);
                _hud?.ShowToast("已切回已保存的 Tutorial 世界存档");
            }
            else
            {
                ResetToTutorial();
            }
        }

        public void GenerateNewWorld(WorldGenConfig config)
        {
            if (!IsDevelopmentSession) return;
            _selectedWorldPath = null;
            if (_playerSave == null)
                _playerSave = new PlayerSaveData { Name = "ModPlayer", StatLife = 100, StatLifeMax = 100, StatMana = 20, StatManaMax = 20 };

            _world = WorldGenerator.Generate(config);
            Directory.CreateDirectory(SaveRoot);
            Directory.CreateDirectory(DevWorldsDir);
            _activeWorldFileName = ResolveWorldFileName(_world);
            WorldSaveIO.SaveWorld(_world, ActiveWorldSavePath);
            File.WriteAllText(LastWorldPointerPath, _activeWorldFileName);
            BindLoadedWorldToSystems(buildTestPool: false);
            _hud?.ShowToast($"已生成新世界「{_world.WorldName}」({config.Size}) · 种子 {config.SeedText}", 3.5f);
        }

        public void ToggleDayNight()
        {
            if (_world == null) return;
            _world.DayTime = !_world.DayTime;
            _world.Time = _world.DayTime ? 27000.0 : 8100.0; // Noon (12:00) <-> Night (21:45)
            if (_worldCtrl != null && _worldCtrl.Lighting != null)
                _worldCtrl.Lighting.TimeStepDirty = true;
            _hud?.ShowToast(_world.DayTime ? "已切换至白天 (12:00)" : "已切换至夜晚 (21:45)");
        }

        private void OnPlayerDied(string message)
        {
            _hud?.AddVanillaMessage(message, VanillaChatColors.Death, 10f);
            ApplyCharacterDeathRules();
        }
        private void OnChestOpened(WorldChest chest) => _hud?.OpenChest(chest);
        private void OnActionToast(string message) => _hud?.ShowToast(message, 2.8f);

        public void BuildTestWaterPoolNearPlayer()
        {
            if (!IsDevelopmentSession) return;
            if (_world == null || _player == null) return;
            int ptx = WorldMap.WorldToTileX(_player.Center.x);
            int feetY = WorldMap.WorldToTileY(_player.transform.position.y + 0.1f);
            var (_, _, _, _) = Phase6TestArenaBuilder.BuildArenaAround(_world, ptx, feetY, _itemDb);
            _worldCtrl?.ForceRebuildVisibleNow();
            _worldCtrl?.NotifyLightingChangedAround(ptx + 15, feetY);
            _hud?.ShowToast("已在出生点旁生成 Phase 6 验收区（斜坡/微光池/电路/晶塔/双测试箱）", 3.5f);
        }

        public void GrantPhase6TestKitToPlayer()
        {
            if (!IsDevelopmentSession) return;
            if (_inventory == null) return;
            Phase6TestArenaBuilder.GrantPhase6TestInventory(_inventory);
            _hud?.ShowToast("已发放 Phase 6 全套验收道具至背包/钱币/弹药栏", 3f);
        }

        public void SwitchToMinecartTestWorld()
        {
            if (!IsDevelopmentSession) return;
            if (_playerSave == null)
                _playerSave = new PlayerSaveData { Name = "ModPlayer", StatLife = 100, StatLifeMax = 100, StatMana = 20, StatManaMax = 20 };

            _world = MinecartTestWorldBuilder.Build(_itemDb);
            Directory.CreateDirectory(SaveRoot);
            Directory.CreateDirectory(DevWorldsDir);
            _activeWorldFileName = "MinecartTest.wld";
            WorldSaveIO.SaveWorld(_world, ActiveWorldSavePath);
            File.WriteAllText(LastWorldPointerPath, _activeWorldFileName);
            MinecartTestWorldBuilder.GrantTestKit(_inventory);
            BindLoadedWorldToSystems(buildTestPool: false);
            _hud?.ShowToast("已切换至「矿车专项测试地图 (MinecartTest)」· 已发放木锤/抓钩/铁轨", 3.5f);
        }

        public void SwitchToPCVerifyTestWorld()
        {
            if (!IsDevelopmentSession) return;
            if (_playerSave == null)
                _playerSave = new PlayerSaveData { Name = "ModPlayer", StatLife = 100, StatLifeMax = 100, StatMana = 20, StatManaMax = 20 };

            _world = PCVerifyTestWorldBuilder.Build(_itemDb);
            Directory.CreateDirectory(SaveRoot);
            Directory.CreateDirectory(DevWorldsDir);
            _activeWorldFileName = "PCVerifyTest.wld";
            WorldSaveIO.SaveWorld(_world, ActiveWorldSavePath);
            File.WriteAllText(LastWorldPointerPath, _activeWorldFileName);
            PCVerifyTestWorldBuilder.GrantTestKit(_inventory);
            BindLoadedWorldToSystems(buildTestPool: false);
            _hud?.ShowToast("已切换至「综合验收测试图 (PCVerifyTest)」· 全套道具与 6 大测试区已就绪", 4.0f);
        }

        public void TriggerSlimeRainForTest()
        {
            if (!IsDevelopmentSession) return;
            if (_eventMgr == null) return;
            if (!_eventMgr.StartSlimeRain())
                _hud?.ShowToast("史莱姆雨正在进行中", 1.8f);
        }

        public void ApplyStonedBuffForTest()
        {
            if (!IsDevelopmentSession) return;
            if (_player == null) return;
            _player.AddBuff(ID.BuffID.Stoned, 8.0f);
            _hud?.ShowToast("已施加石化状态 (8秒)：双倍重力与高额坠落伤害", 2.5f);
        }

        public bool IsEnemySpawnEnabled => _enemyMgr == null || _enemyMgr.AutoSpawnEnabled;

        public bool ToggleEnemySpawn()
        {
            if (!IsDevelopmentSession) return IsEnemySpawnEnabled;
            if (_enemyMgr == null) return false;
            _enemyMgr.AutoSpawnEnabled = !_enemyMgr.AutoSpawnEnabled;
            _hud?.ShowToast(_enemyMgr.AutoSpawnEnabled ? "自动刷怪：已开启" : "自动刷怪：已关闭（不会自然刷怪）", 2.5f);
            return _enemyMgr.AutoSpawnEnabled;
        }

        public int ClearAllEnemies()
        {
            if (!IsDevelopmentSession) return 0;
            int cleared = _enemyMgr != null ? _enemyMgr.ClearAllEnemies() : 0;
            _hud?.ShowToast($"已清除 {cleared} 只怪物", 2.2f);
            return cleared;
        }

        private void InitializeItemDatabase()
        {
            _itemDb = new ItemDatabase();
            if (catalog != null && catalog.itemsJson != null)
            {
                _itemDb.LoadFromJson(catalog.itemsJson.text);
            }
            else
            {
                string fallback = Path.Combine(Application.dataPath, "Data/Items.json");
                if (File.Exists(fallback))
                    _itemDb.LoadFromFile(fallback);
            }
            TileRules.BuildDropMappings(_itemDb);

            _recipeDb = new RecipeDatabase();
            if (catalog != null && catalog.recipesJson != null)
            {
                _recipeDb.LoadFromJson(catalog.recipesJson.text);
            }
            else
            {
                string recipeFallback = Path.Combine(Application.dataPath, "Data/Recipes.json");
                if (File.Exists(recipeFallback))
                    _recipeDb.LoadFromFile(recipeFallback);
            }

            GameDataRegistry.Initialize(_itemDb, _recipeDb, catalog);

            _inventory = new InventoryModel(_itemDb);
        }

        private void CreateSubSystems()
        {
            var worldGo = new GameObject("WorldController");
            _worldCtrl = worldGo.AddComponent<TerrariaWorldController>();

            var bgGo = new GameObject("ParallaxBackground");
            _parallaxBg = bgGo.AddComponent<TerrariaParallaxBackground>();

            var playerGo = new GameObject("Player");
            _player = playerGo.AddComponent<PlayerController2D>();
            _interaction = playerGo.AddComponent<PlayerInteraction>();

            var enemyGo = new GameObject("EnemyManager");
            _enemyMgr = enemyGo.AddComponent<EnemyManager>();

            var guideGo = new GameObject("GuideNPC");
            _guideNpc = guideGo.AddComponent<TownNpcEntity>();

            var townMgrGo = new GameObject("TownNpcManager");
            _townNpcMgr = townMgrGo.AddComponent<TownNpcManager>();

            var hudGo = new GameObject("HUD");
            _hud = hudGo.AddComponent<GameHUD>();

            var sfxGo = new GameObject("SoundManager");
            sfxGo.AddComponent<SoundManager>();

            var dustGo = new GameObject("DustManager");
            dustGo.AddComponent<DustManager>();

            var evGo = new GameObject("WorldEventManager");
            _eventMgr = evGo.AddComponent<WorldEventManager>();
            _eventMgr.StatusMessage += (msg, col) =>
            {
                _hud?.AddVanillaMessage(msg, col, 10f);
            };
        }

        private void LoadOrCreateSession(bool preferPersistentSave)
        {
            string sourceLabel;
            string selectedWld = null;
            if (preferPersistentSave)
            {
                if (File.Exists(LastWorldPointerPath))
                {
                    string ptr = File.ReadAllText(LastWorldPointerPath).Trim();
                    string p = Path.Combine(DevWorldsDir, ptr);
                    if (!File.Exists(p)) p = Path.Combine(WorldsDir, ptr);
                    if (File.Exists(p)) { selectedWld = p; _activeWorldFileName = ptr; }
                }
                if (selectedWld == null && File.Exists(WorldSavePath))
                    selectedWld = WorldSavePath;
            }

            if (selectedWld != null)
            {
                _world = WorldSaveIO.LoadWorld(selectedWld);
                _activeWorldFileName = ResolveWorldFileName(_world);
                sourceLabel = selectedWld;
            }
            else if (catalog != null && catalog.tutorialWorldBytes != null)
            {
                _world = WorldSaveIO.LoadWorld(catalog.tutorialWorldBytes.bytes);
                _activeWorldFileName = "Tutorial.wld";
                sourceLabel = "GameContentCatalog.tutorialWorldBytes";
            }
            else
            {
                var tutRes = Resources.Load<TextAsset>("tutorial/World");
                _world = tutRes != null ? WorldSaveIO.LoadWorld(tutRes.bytes) : WorldMap.CreateStarterSurface();
                _activeWorldFileName = "Tutorial.wld";
                sourceLabel = tutRes != null ? "Resources/tutorial/World" : "StarterSurface";
            }
            Debug.Log($"[GameBootstrap] Loaded world '{_world.WorldName}' from {sourceLabel}");

            if (preferPersistentSave && File.Exists(PlayerSavePath))
            {
                _playerSave = PlayerSaveIO.LoadFullPlayer(PlayerSavePath);
            }
            else if (catalog != null && catalog.tutorialPlayerBytes != null)
            {
                _playerSave = PlayerSaveIO.LoadFullPlayer(catalog.tutorialPlayerBytes.bytes);
            }
            else
            {
                var plrRes = Resources.Load<TextAsset>("tutorial/Player");
                _playerSave = plrRes != null
                    ? PlayerSaveIO.LoadFullPlayer(plrRes.bytes)
                    : new PlayerSaveData { Name = "ModPlayer", StatLife = 100, StatLifeMax = 100, StatMana = 20, StatManaMax = 20 };
            }

            _inventory.ImportFromSave(_playerSave);
            if (!_inventory.HasAnyItems())
                _inventory.GrantStarterKit();
            if (!preferPersistentSave)
                Phase6TestArenaBuilder.GrantPhase6TestInventory(_inventory);

            bool needArena = !preferPersistentSave ||
                             (_world.WorldName == "Tutorial" && _world.FindChest(_world.SpawnX + 2, _world.SpawnY - 1) == null);
            BindLoadedWorldToSystems(buildTestPool: needArena);
        }

        private void ClearTransientEntities()
        {
            _enemyMgr?.ClearAllEnemies();
            _worldCtrl?.ClearAllDrops();
            WiringSystem.ClearTimers();
            for (int i = ProjectileEntity.ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                var proj = ProjectileEntity.ActiveProjectiles[i];
                if (proj != null) Destroy(proj.gameObject);
            }
            ProjectileEntity.ActiveProjectiles.Clear();
            _hud?.CloseChest();
        }

        private void BindLoadedWorldToSystems(bool buildTestPool)
        {
            ClearTransientEntities();
            WorldEvolution.RepairLegacyTreeStumps(_world);
            WorldEvolution.RepairLegacySurfaceSlopeWalls(_world);
            _worldCtrl.Initialize(_world, catalog, _itemDb, mainCamera);
            _player.Initialize(_world, _inventory, catalog);
            _player.BindSaveData(_playerSave);
            _player.SetInvincible(PlayerInvincibilityEnabled);
            _player.Died -= OnPlayerDied;
            _player.Died += OnPlayerDied;
            _worldCtrl.SetPlayerLightSource(_player.transform, _inventory);
            _enemyMgr.Initialize(_world, _worldCtrl, _player, catalog);
            WiringSystem.TrapProjectileManager = _enemyMgr;
            _enemyMgr.DebugShortcutsEnabled = IsDevelopmentSession;
            _townNpcMgr?.ClearSpawnedTownNpcs(_guideNpc);
            if (_guideNpc == null) _guideNpc = new GameObject("GuideNPC").AddComponent<TownNpcEntity>();
            _guideNpc.Initialize(_world, catalog);
            _interaction.Initialize(_world, _worldCtrl, _inventory, _player, mainCamera, catalog, _enemyMgr);
            _interaction.ChestOpened -= OnChestOpened;
            _interaction.ChestOpened += OnChestOpened;
            _interaction.ActionToast -= OnActionToast;
            _interaction.ActionToast += OnActionToast;
            _interaction.TryDropCarriedItemOverride = () => _hud != null && _hud.TryDropCarriedItemToWorld();
            _interaction.IsWorldInputBlocked = () => _hud != null && _hud.IsGamepadOrModalBlockingWorld;
            _hud.Initialize(this, _inventory, _itemDb, _recipeDb, catalog, _player, _world);
            _townNpcMgr?.Initialize(_world, catalog, _player, _inventory, _hud, _enemyMgr);

            if (mainCamera != null)
                mainCamera.transform.position = new Vector3(_player.transform.position.x, _player.transform.position.y + 1.5f, -10f);

            _sceneMetrics.Evaluate(_world, WorldMap.WorldToTileX(_player.Center.x), WorldMap.WorldToTileY(_player.Center.y));
            _sceneMetrics.ResolveWaterStyle(false, out int initWaterLiquidId, out int initWaterWaterfallId);
            _worldCtrl.SetWaterStyle(initWaterLiquidId, initWaterWaterfallId);
            _parallaxBg?.Initialize(_world, catalog, mainCamera, _sceneMetrics, _eventMgr);
            _eventMgr?.ResetForWorld(_world);
            if (buildTestPool)
            {
                Phase6TestArenaBuilder.BuildArenaAround(_world, _world.SpawnX, _world.SpawnY, _itemDb);
                _worldCtrl.NotifyLightingChangedAround(_world.SpawnX + 15, _world.SpawnY);
                _worldCtrl.SpawnDrop(ID.ItemID.SilverCoin, 2, new Vector2(_world.SpawnX - 3.5f, -(_world.SpawnY) + 0.5f));
                _worldCtrl.SpawnDrop(ID.ItemID.CopperCoin, 25, new Vector2(_world.SpawnX - 4.5f, -(_world.SpawnY) + 0.5f));
            }
            _worldCtrl.ForceRebuildVisibleNow();
        }
    }
}
