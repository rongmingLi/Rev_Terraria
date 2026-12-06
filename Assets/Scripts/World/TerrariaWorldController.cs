using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Manages chunk visibility pooling synchronized with the camera:
    /// rebuilds all on-screen chunks immediately (zero pop-in/holes on fast travel or zoom)
    /// and prewarms a 1-chunk outer ring smoothly across frames.
    /// </summary>
    public partial class TerrariaWorldController : MonoBehaviour
    {
        public int maxPrewarmRebuildsPerFrame = 4;

        private WorldMap _world;
        private GameContentCatalog _catalog;
        private ItemDatabase _itemDb;
        private Camera _camera;
        private Transform _chunkRoot;
        private Transform _dropRoot;

        private struct MaterialKey : System.IEquatable<MaterialKey>
        {
            public readonly Texture2D Texture;
            public readonly int RenderQueue;

            public MaterialKey(Texture2D texture, int renderQueue)
            {
                Texture = texture;
                RenderQueue = renderQueue;
            }

            public bool Equals(MaterialKey other) => Texture == other.Texture && RenderQueue == other.RenderQueue;
            public override bool Equals(object obj) => obj is MaterialKey other && Equals(other);
            public override int GetHashCode() => ((Texture != null ? Texture.GetHashCode() : 0) * 397) ^ RenderQueue;
        }

        private readonly Dictionary<long, TerrariaChunkRenderer> _activeChunks = new Dictionary<long, TerrariaChunkRenderer>();
        private readonly Stack<TerrariaChunkRenderer> _chunkPool = new Stack<TerrariaChunkRenderer>();
        private readonly Dictionary<MaterialKey, Material> _materialCache = new Dictionary<MaterialKey, Material>();
        private readonly List<long> _recycleScratch = new List<long>();
        private readonly List<TerrariaChunkRenderer> _prewarmQueue = new List<TerrariaChunkRenderer>();
        private Material _baseSpriteMat;
        private bool _ownsBaseSpriteMat;

        private int _lastPoolMinCx = int.MinValue, _lastPoolMaxCx, _lastPoolMinCy, _lastPoolMaxCy;
        private int _viewMinCx, _viewMaxCx, _viewMinCy, _viewMaxCy;
        private bool _syncedThisFrame;

        private readonly WorldLighting _lighting = new WorldLighting();
        private readonly WindGrid _windGrid = new WindGrid();
        private readonly TerrariaChunkRenderer.Waterfalls _waterfalls = new TerrariaChunkRenderer.Waterfalls();
        private readonly WaterWaveField _waterWaveField = new WaterWaveField();
        private Material _baseWaterDistortMat;
        private Transform _playerTransform;
        private bool _highlightDanger;
        private PlayerController2D _playerController;
        private InventoryModel _inventory;
        private System.Func<int, Texture2D> _getTileTexDelegate;
        private System.Func<int, Texture2D> _getWallTexDelegate;
        private System.Func<string, Texture2D> _getSpecialTexDelegate;
        private System.Func<Texture2D, int, Material> _getMaterialDelegate;
        private System.Action<int, int> _notifyLightingDelegate;
        private System.Action<int, int, ushort> _onTileWashedDelegate;
        private System.Comparison<TerrariaChunkRenderer> _prewarmSortComparison;
        private int _sortCenterCx, _sortCenterCy;
        private LiquidSim.Runtime _liquids;
        private bool _liquidLightingDirty;
        private int _waterLiquidStyle;
        private int _waterWaterfallStyle;
        private float _dripTimer;
        private float _evolutionTimer;
        private float _lastWindPlayerX;
        private int _lastPlayerTorchTx = int.MinValue;
        private int _lastPlayerTorchTy = int.MinValue;
        private bool _lastHoldingTorch;
        private bool _showWires;
        private readonly BiomeTreeArt _treeArt = new();
        private readonly Dictionary<string, Texture2D> _specialTexCache = new Dictionary<string, Texture2D>();
        private System.Func<int, TreeTextures> _getTreeArtDelegate;

        public WorldMap World => _world;
        internal EnemyManager Enemies { get; set; }
        internal ItemDatabase ItemDefinitions => _itemDb ?? GameDataRegistry.Items;
        public WorldLighting Lighting => _lighting;
        public bool ShowWires => _showWires;

        public void Initialize(WorldMap world, GameContentCatalog catalog, ItemDatabase itemDb, Camera cam)
        {
            if (_getTileTexDelegate == null)
            {
                _getTileTexDelegate = GetTileTex;
                _getWallTexDelegate = GetWallTex;
                _getSpecialTexDelegate = GetSpecialTex;
                _getTreeArtDelegate = _treeArt.Get;
                _getMaterialDelegate = GetMaterialForTexture;
                _notifyLightingDelegate = NotifyLightingChangedAround;
                _onTileWashedDelegate = OnTileWashedByLiquid;
                _prewarmSortComparison = ComparePrewarmChunks;
            }
            if (_world != null)
            {
                _world.ChunkDirty -= OnChunkDirty;
                _world.LiquidLightingChanged -= OnLiquidLightingChanged;
            }

            _liquids?.Dispose();
            _world = world;
            if (TerrariaMod.Core.DustManager.Instance != null)
                TerrariaMod.Core.DustManager.Instance.ActiveWorld = world;
            _liquidLightingDirty = false;
            _liquids = world == null ? null : new LiquidSim.Runtime(world);
            _catalog = catalog;
            _itemDb = itemDb;
            _camera = cam;

            if (_chunkRoot == null)
            {
                _chunkRoot = new GameObject("Chunks").transform;
                _chunkRoot.SetParent(transform, false);
            }
            if (_dropRoot == null)
            {
                _dropRoot = new GameObject("ItemDrops").transform;
                _dropRoot.SetParent(transform, false);
            }

            if (_baseSpriteMat == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("UI/Default");
                if (shader == null) shader = Shader.Find("Unlit/Transparent");
                _baseSpriteMat = shader != null
                    ? new Material(shader)
                    : Resources.GetBuiltinResource<Material>("Sprites-Default.mat");
                _ownsBaseSpriteMat = shader != null;
            }
            if (_baseWaterDistortMat == null)
            {
                Shader waterShader = Resources.Load<Shader>("Shaders/TerrariaWaterDistort")
                                     ?? Shader.Find("Custom/TerrariaWaterDistort");
                if (waterShader != null && waterShader.isSupported)
                    _baseWaterDistortMat = new Material(waterShader);
            }
            if (_baseLavaMat == null)
            {
                Shader lavaShader = Resources.Load<Shader>("Shaders/TerrariaLava");
                if (lavaShader != null && lavaShader.isSupported)
                    _baseLavaMat = new Material(lavaShader);
            }
            _lavaOpacity = 1f;
            Shader.SetGlobalFloat(LavaOpacityId, _lavaOpacity);
            _liquidFrame = _liquidSlowFrame = 0f;
            Shader.SetGlobalVector(LiquidFramesId, Vector4.zero);
            Shader.SetGlobalFloat(WaterPaletteRowId, 0f);
            _waterWaveField.Initialize();

            ClearActiveChunks();
            ClearDrops();
            _specialTexCache.Clear();
            _waterLiquidStyle = 0;
            _waterWaterfallStyle = 0;
            _dripTimer = 0f;
            TerrariaChunkRenderer.ActiveWaterLiquidTextureId = 0;
            _waterfalls.Initialize(transform, _getSpecialTexDelegate);

            _lastPoolMinCx = int.MinValue;
            if (_world != null)
            {
                _world.ChunkDirty += OnChunkDirty;
                _world.LiquidLightingChanged += OnLiquidLightingChanged;
            }
        }

        private void OnDestroy()
        {
            _liquids?.Dispose();
            if (_world != null)
            {
                _world.ChunkDirty -= OnChunkDirty;
                _world.LiquidLightingChanged -= OnLiquidLightingChanged;
            }
            foreach (var material in _materialCache.Values)
                if (material != null) Destroy(material);
            _materialCache.Clear();
            _treeArt.Dispose();
            _waterfalls.Dispose();
            _waterWaveField.Dispose();
            if (_baseWaterDistortMat != null) Destroy(_baseWaterDistortMat);
            _baseWaterDistortMat = null;
            if (_baseLavaMat != null) Destroy(_baseLavaMat);
            _baseLavaMat = null;
            if (_ownsBaseSpriteMat && _baseSpriteMat != null) Destroy(_baseSpriteMat);
            _baseSpriteMat = null;
        }

        public void SetPlayerLightSource(Transform playerTransform, InventoryModel inventory)
        {
            _playerTransform = playerTransform;
            _playerController = playerTransform != null ? playerTransform.GetComponent<PlayerController2D>() : null;
            _inventory = inventory;
            if (playerTransform == null) TerrariaMod.Core.SoundManager.Instance?.StopLiquidAmbience();
        }

        private void OnDisable() => TerrariaMod.Core.SoundManager.Instance?.StopLiquidAmbience();

        public void NotifyLightingChangedAround(int tx, int ty) =>
            NotifyLightingChangedRange(tx, tx, ty, ty);

        public void NotifyLightingChangedRange(int minTx, int maxTx, int minTy, int maxTy)
        {
            if (_world == null) return;
            RecomputeVisibleLighting();
            int minCx = Mathf.Max(0, (minTx - 16) / WorldMap.ChunkSize);
            int maxCx = Mathf.Min(_world.ChunksX - 1, (maxTx + 16) / WorldMap.ChunkSize);
            int minCy = Mathf.Max(0, (minTy - 16) / WorldMap.ChunkSize);
            int maxCy = Mathf.Min(_world.ChunksY - 1, (maxTy + 16) / WorldMap.ChunkSize);
            for (int cx = minCx; cx <= maxCx; cx++)
                for (int cy = minCy; cy <= maxCy; cy++)
                    OnChunkDirty(cx, cy);
        }

        private void LateUpdate()
        {
            if (_world != null)
            {
                UpdateLiquidRendering(Time.deltaTime);
                bool bloodNow = WorldEventManager.Instance != null && WorldEventManager.Instance.IsBloodMoon && !_world.DayTime;
                WorldLighting.IsBloodMoonActive = bloodNow;
                _lighting.AdvanceTime(_world, Time.deltaTime);
                if (_camera != null)
                {
                    Color sky = _lighting.AmbientSkyColor;
                    _camera.backgroundColor = bloodNow
                        ? new Color(0.28f, 0.04f, 0.06f, 1f)
                        : new Color(0.39f * sky.r, 0.62f * sky.g, 0.94f * sky.b, 1f);
                }

                int simMinX = _viewMinCx * WorldMap.ChunkSize - 8;
                int simMaxX = (_viewMaxCx + 1) * WorldMap.ChunkSize + 8;
                int simMinY = _viewMinCy * WorldMap.ChunkSize - 8;
                int simMaxY = (_viewMaxCy + 1) * WorldMap.ChunkSize + 8;

                _liquids?.Advance(Time.deltaTime, _onTileWashedDelegate);
                Vector2 waveCamCenter = _camera != null
                    ? (Vector2)_camera.transform.position
                    : (_playerTransform != null ? (Vector2)_playerTransform.position : Vector2.zero);
                _waterWaveField.Step(_world, waveCamCenter, Time.deltaTime);

                var lightingCb = _notifyLightingDelegate ?? NotifyLightingChangedAround;
                WiringSystem.UpdateTimers(_world, Time.deltaTime, _playerController, lightingCb);
                WiringSystem.UpdateLogicSensors(_world, simMinX, simMaxX, simMinY, simMaxY, Time.deltaTime, _playerController, lightingCb);
                WiringSystem.UpdatePressurePlates(_world, _playerController, lightingCb);

                _evolutionTimer += Time.deltaTime;
                if (_evolutionTimer >= 0.4f)
                {
                    _evolutionTimer = 0f;
                    int eMinX = _viewMinCx * WorldMap.ChunkSize - 8;
                    int eMaxX = (_viewMaxCx + 1) * WorldMap.ChunkSize + 8;
                    int eMinY = _viewMinCy * WorldMap.ChunkSize - 8;
                    int eMaxY = (_viewMaxCy + 1) * WorldMap.ChunkSize + 8;
                    WorldEvolution.StepRegion(_world, eMinX, eMaxX, eMinY, eMaxY, samples: 16);
                }

                _dripTimer += Time.deltaTime;
                if (_dripTimer >= 0.10f)
                {
                    _dripTimer = 0f;
                    SpawnVisibleCeilingDrips();
                }

                bool holdingTorch = IsPlayerHoldingLight();
                int ptx = _playerTransform != null ? WorldMap.WorldToTileX(_playerTransform.position.x) : int.MinValue;
                int pty = _playerTransform != null ? WorldMap.WorldToTileY(_playerTransform.position.y + 1.2f) : int.MinValue;
                if (holdingTorch != _lastHoldingTorch || ptx != _lastPlayerTorchTx || pty != _lastPlayerTorchTy)
                {
                    _lastHoldingTorch = holdingTorch;
                    _lastPlayerTorchTx = ptx;
                    _lastPlayerTorchTy = pty;
                    if (_playerTransform != null)
                        NotifyLightingChangedAround(ptx, pty);
                }

                bool showWires = IsPlayerHoldingWireTool();
                if (showWires != _showWires)
                {
                    _showWires = showWires;
                    foreach (var kv in _activeChunks)
                        kv.Value.IsDirty = true;
                }

                if (_lighting.TimeStepDirty || _liquidLightingDirty)
                {
                    _lighting.TimeStepDirty = false;
                    RecomputeVisibleLighting(refreshChunks: true);
                }
            }

            if (!_syncedThisFrame)
                SyncToCamera();
            _syncedThisFrame = false;

            if (_world != null)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.04f);
                _windGrid.Step(dt);

                if (_playerTransform != null)
                {
                    float dx = _playerTransform.position.x - _lastWindPlayerX;
                    if (Mathf.Abs(dx) > 0.12f)
                    {
                        float force = Mathf.Sign(dx) * Mathf.Clamp(Mathf.Abs(dx) / Mathf.Max(0.005f, dt) * 0.035f, 0.22f, 0.45f);
                        int fx = WorldMap.WorldToTileX(_playerTransform.position.x);
                        int fy = WorldMap.WorldToTileY(_playerTransform.position.y + 0.3f);
                        _windGrid.AddPush(fx, fy, force, 1.05f);
                        _windGrid.AddPush(fx, fy - 1, force * 0.85f, 1.05f);
                        _windGrid.AddPush(fx, fy - 2, force * 0.70f, 1.05f);
                        _lastWindPlayerX = _playerTransform.position.x;
                    }
                }

                float now = Time.time;
                foreach (var chunk in _activeChunks.Values)
                {
                    if (chunk.ChunkX >= _viewMinCx && chunk.ChunkX <= _viewMaxCx &&
                        chunk.ChunkY >= _viewMinCy && chunk.ChunkY <= _viewMaxCy)
                    {
                        chunk.UpdateWind(_windGrid, now);
                    }
                }
            }
        }

        private void OnTileWashedByLiquid(int tx, int ty, ushort tileType)
        {
            int dropId = TileRules.GetDropItemForTile(tileType);
            if (dropId > 0)
                SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
            TerrariaMod.Core.DustManager.SpawnTileDust(tx, ty, tileType, 5);
            NotifyLightingChangedAround(tx, ty);
        }

        private bool IsPlayerHoldingLight()
        {
            if (_playerController != null && _playerController.HasUnderwaterLight)
                return true;
            if (_inventory == null) return false;
            var def = _inventory.GetSelectedItemDef();
            return def != null && def.createTile == TerrariaMod.ID.TileID.Torches;
        }

        private bool IsPlayerHoldingWireTool()
        {
            if (_inventory == null) return false;
            for (int i = 3; i < TerrariaMod.Player.InventoryModel.EquipSlotCount; i++)
            {
                if (_inventory.GetEquipSlot(i).itemId == TerrariaMod.ID.ItemID.MechanicalLens)
                    return true;
            }
            var def = _inventory.GetSelectedItemDef();
            if (def == null) return false;
            int id = def.id;
            return id == TerrariaMod.ID.ItemID.Wrench ||
                   id == TerrariaMod.ID.ItemID.BlueWrench ||
                   id == TerrariaMod.ID.ItemID.GreenWrench ||
                   id == TerrariaMod.ID.ItemID.YellowWrench ||
                   id == TerrariaMod.ID.ItemID.MulticolorWrench ||
                   id == TerrariaMod.ID.ItemID.WireCutter ||
                   id == TerrariaMod.ID.ItemID.WireKite ||
                   id == TerrariaMod.ID.ItemID.Wire ||
                   id == TerrariaMod.ID.ItemID.Actuator ||
                   def.createTile == TerrariaMod.ID.TileID.Switches ||
                   def.createTile == TerrariaMod.ID.TileID.PressurePlates ||
                   def.createTile == TerrariaMod.ID.TileID.Timers ||
                   def.createTile == TerrariaMod.ID.TileID.Teleporter;
        }

        private void OnLiquidLightingChanged(int tx, int ty)
        {
            if (!_liquidLightingDirty && _lighting.CoversTileRect(tx, tx, ty, ty))
                _liquidLightingDirty = true;
        }

        private void RecomputeVisibleLighting(bool refreshChunks = false)
        {
            if (_world == null) return;
            int minX = Mathf.Max(0, (_viewMinCx - 1) * WorldMap.ChunkSize - 16);
            int maxX = Mathf.Min(_world.Width - 1, (_viewMaxCx + 2) * WorldMap.ChunkSize + 16);
            int minY = Mathf.Max(0, (_viewMinCy - 1) * WorldMap.ChunkSize - 16);
            int maxY = Mathf.Min(_world.Height - 1, (_viewMaxCy + 2) * WorldMap.ChunkSize + 16);
            Vector2? pPos = _playerTransform != null ? (Vector2?)new Vector2(_playerTransform.position.x, _playerTransform.position.y + 1.2f) : null;
            _lighting.ComputeRegion(_world, minX, maxX, minY, maxY, pPos, IsPlayerHoldingLight());
            _waterfalls.Invalidate();
            if (refreshChunks || _liquidLightingDirty)
            {
                _liquidLightingDirty = false;
                foreach (var chunk in _activeChunks.Values)
                    chunk.IsDirty = true;
            }
        }

        private void EnsureLightingCoversChunk(TerrariaChunkRenderer chunk)
        {
            int cMinX = chunk.ChunkX * WorldMap.ChunkSize;
            int cMaxX = Mathf.Min(_world.Width - 1, cMinX + WorldMap.ChunkSize - 1);
            int cMinY = chunk.ChunkY * WorldMap.ChunkSize;
            int cMaxY = Mathf.Min(_world.Height - 1, cMinY + WorldMap.ChunkSize - 1);
            if (!_lighting.CoversTileRect(cMinX, cMaxX, cMinY, cMaxY))
                RecomputeVisibleLighting();
        }

        public void SyncToCamera()
        {
            _syncedThisFrame = true;
            if (_world == null || _camera == null) return;
            if (UpdateVisibleChunks())
                RecomputeVisibleLighting(refreshChunks: true);
            UpdateDangerHighlight();
            RebuildDirtyChunks(forceAllOnScreen: true);
            UpdateWaterfalls();
        }

        private void UpdateDangerHighlight()
        {
            bool active = _playerController != null && _playerController.HasBuff(BuffID.Dangersense);
            if (_highlightDanger == active) return;
            _highlightDanger = active;
            foreach (var chunk in _activeChunks.Values)
                chunk.IsDirty = true;
        }

        public void ForceRebuildVisibleNow()
        {
            if (_world == null || _camera == null) return;
            bool boundsChanged = UpdateVisibleChunks();
            UpdateDangerHighlight();
            RecomputeVisibleLighting(refreshChunks: boundsChanged);
            foreach (var chunk in _activeChunks.Values)
            {
                if (!chunk.IsDirty) continue;
                chunk.Rebuild(_world, _getTileTexDelegate ?? GetTileTex, _getWallTexDelegate ?? GetWallTex, _getSpecialTexDelegate ?? GetSpecialTex, _getMaterialDelegate ?? GetMaterialForTexture, _lighting, _showWires, _catalog, _getTreeArtDelegate ?? _treeArt.Get, _highlightDanger);
            }
            UpdateWaterfalls(force: true);
        }

        private void UpdateWaterfalls(bool force = false)
        {
            int size = WorldMap.ChunkSize;
            var view = new RectInt(_viewMinCx * size, _viewMinCy * size,
                (_viewMaxCx - _viewMinCx + 1) * size, (_viewMaxCy - _viewMinCy + 1) * size);
            Vector2? listener = _playerTransform != null ? (Vector2?)_playerTransform.position : null;
            _waterfalls.Update(_world, _lighting, view, _getMaterialDelegate, listener, Time.time, force);
        }

        public void SpawnDrop(int itemId, int stack, Vector2 worldPos, byte prefix = 0)
        {
            CreateDrop(itemId, stack, worldPos, prefix);
        }

        internal void SpawnShimmeredDrop(int itemId, int stack, Vector2 worldPos)
        {
            CreateDrop(itemId, stack, worldPos, 0)?.BeginShimmerRise();
        }

        private WorldItemDrop CreateDrop(int itemId, int stack, Vector2 worldPos, byte prefix)
        {
            if (_catalog == null || itemId <= 0 || stack <= 0) return null;
            Sprite sprite = _catalog.GetItemSprite(itemId);
            if (sprite == null) return null;

            WorldItemDrop.MakeRoomForDrop(_world);
            var go = new GameObject($"Drop_{itemId}");
            go.transform.SetParent(_dropRoot, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, -0.2f);
            var drop = go.AddComponent<WorldItemDrop>();
            drop.Setup(_world, itemId, stack, sprite, this, prefix);
            return drop;
        }

        public void ThrowDrop(int itemId, int stack, Vector2 worldPos, Vector2 velocity, float pickupDelay = 1.0f)
        {
            CreateDrop(itemId, stack, worldPos, 0)?.SetThrowKinematics(velocity, pickupDelay);
        }

        public void ClearAllDrops()
        {
            if (_dropRoot == null) return;
            for (int i = _dropRoot.childCount - 1; i >= 0; i--)
                Destroy(_dropRoot.GetChild(i).gameObject);
        }

        private bool UpdateVisibleChunks()
        {
            float halfH = _camera.orthographic ? _camera.orthographicSize : 15f;
            float halfW = halfH * _camera.aspect;
            Vector3 camPos = _camera.transform.position;

            int minTx = WorldMap.WorldToTileX(camPos.x - halfW) - 2;
            int maxTx = WorldMap.WorldToTileX(camPos.x + halfW) + 2;
            int minTy = WorldMap.WorldToTileY(camPos.y + halfH) - 2;
            int maxTy = WorldMap.WorldToTileY(camPos.y - halfH) + 2;

            _viewMinCx = Mathf.Clamp(Mathf.FloorToInt(minTx / (float)WorldMap.ChunkSize), 0, _world.ChunksX - 1);
            _viewMaxCx = Mathf.Clamp(Mathf.FloorToInt(maxTx / (float)WorldMap.ChunkSize), 0, _world.ChunksX - 1);
            _viewMinCy = Mathf.Clamp(Mathf.FloorToInt(minTy / (float)WorldMap.ChunkSize), 0, _world.ChunksY - 1);
            _viewMaxCy = Mathf.Clamp(Mathf.FloorToInt(maxTy / (float)WorldMap.ChunkSize), 0, _world.ChunksY - 1);

            // Keep 1-chunk prewarm margin around the active viewport
            int poolMinCx = Mathf.Max(0, _viewMinCx - 1);
            int poolMaxCx = Mathf.Min(_world.ChunksX - 1, _viewMaxCx + 1);
            int poolMinCy = Mathf.Max(0, _viewMinCy - 1);
            int poolMaxCy = Mathf.Min(_world.ChunksY - 1, _viewMaxCy + 1);

            if (poolMinCx == _lastPoolMinCx && poolMaxCx == _lastPoolMaxCx &&
                poolMinCy == _lastPoolMinCy && poolMaxCy == _lastPoolMaxCy)
                return false;

            _lastPoolMinCx = poolMinCx;
            _lastPoolMaxCx = poolMaxCx;
            _lastPoolMinCy = poolMinCy;
            _lastPoolMaxCy = poolMaxCy;

            _recycleScratch.Clear();
            foreach (var kv in _activeChunks)
            {
                var c = kv.Value;
                if (c.ChunkX < poolMinCx || c.ChunkX > poolMaxCx || c.ChunkY < poolMinCy || c.ChunkY > poolMaxCy)
                    _recycleScratch.Add(kv.Key);
            }

            for (int i = 0; i < _recycleScratch.Count; i++)
            {
                long key = _recycleScratch[i];
                var chunk = _activeChunks[key];
                _activeChunks.Remove(key);
                chunk.Recycle();
                _chunkPool.Push(chunk);
            }

            for (int cx = poolMinCx; cx <= poolMaxCx; cx++)
            {
                for (int cy = poolMinCy; cy <= poolMaxCy; cy++)
                {
                    long key = ChunkKey(cx, cy);
                    if (_activeChunks.ContainsKey(key)) continue;

                    TerrariaChunkRenderer chunk = AcquireChunk();
                    chunk.Assign(cx, cy);
                    _activeChunks[key] = chunk;
                }
            }

            return true;
        }

        private void RebuildDirtyChunks(bool forceAllOnScreen)
        {
            _prewarmQueue.Clear();

            foreach (var chunk in _activeChunks.Values)
            {
                if (!chunk.IsDirty) continue;

                bool inView =
                    chunk.ChunkX >= _viewMinCx && chunk.ChunkX <= _viewMaxCx &&
                    chunk.ChunkY >= _viewMinCy && chunk.ChunkY <= _viewMaxCy;

                if (inView && forceAllOnScreen)
                {
                    EnsureLightingCoversChunk(chunk);
                    chunk.Rebuild(_world, _getTileTexDelegate ?? GetTileTex, _getWallTexDelegate ?? GetWallTex, _getSpecialTexDelegate ?? GetSpecialTex, _getMaterialDelegate ?? GetMaterialForTexture, _lighting, _showWires, _catalog, _getTreeArtDelegate ?? _treeArt.Get, _highlightDanger);
                }
                else
                    _prewarmQueue.Add(chunk);
            }

            if (_prewarmQueue.Count == 0) return;

            _sortCenterCx = (_viewMinCx + _viewMaxCx) >> 1;
            _sortCenterCy = (_viewMinCy + _viewMaxCy) >> 1;
            _prewarmQueue.Sort(_prewarmSortComparison ?? ComparePrewarmChunks);

            int budget = Mathf.Min(maxPrewarmRebuildsPerFrame, _prewarmQueue.Count);
            for (int i = 0; i < budget; i++)
            {
                EnsureLightingCoversChunk(_prewarmQueue[i]);
                _prewarmQueue[i].Rebuild(_world, _getTileTexDelegate ?? GetTileTex, _getWallTexDelegate ?? GetWallTex, _getSpecialTexDelegate ?? GetSpecialTex, _getMaterialDelegate ?? GetMaterialForTexture, _lighting, _showWires, _catalog, _getTreeArtDelegate ?? _treeArt.Get, _highlightDanger);
            }
        }

        private int ComparePrewarmChunks(TerrariaChunkRenderer a, TerrariaChunkRenderer b)
        {
            int da = Mathf.Abs(a.ChunkX - _sortCenterCx) + Mathf.Abs(a.ChunkY - _sortCenterCy);
            int db = Mathf.Abs(b.ChunkX - _sortCenterCx) + Mathf.Abs(b.ChunkY - _sortCenterCy);
            return da.CompareTo(db);
        }

        private void OnChunkDirty(int cx, int cy)
        {
            _waterfalls.InvalidateChunk(cx, cy);
            WaterWaveField.MarkMaskDirty();
            if (_activeChunks.TryGetValue(ChunkKey(cx, cy), out var chunk))
                chunk.IsDirty = true;
        }

        private TerrariaChunkRenderer AcquireChunk()
        {
            if (_chunkPool.Count > 0)
                return _chunkPool.Pop();

            var go = new GameObject("Chunk");
            go.transform.SetParent(_chunkRoot, false);
            var c = go.AddComponent<TerrariaChunkRenderer>();
            c.Initialize();
            return c;
        }

        private void ClearActiveChunks()
        {
            foreach (var chunk in _activeChunks.Values)
            {
                chunk.Recycle();
                _chunkPool.Push(chunk);
            }
            _activeChunks.Clear();
        }

        private void ClearDrops()
        {
            if (_dropRoot == null) return;
            for (int i = _dropRoot.childCount - 1; i >= 0; i--)
                Destroy(_dropRoot.GetChild(i).gameObject);
        }

        public void SetWaterStyle(int liquidTextureId, int waterfallTextureId)
        {
            if (_waterLiquidStyle == liquidTextureId && _waterWaterfallStyle == waterfallTextureId)
                return;
            _waterLiquidStyle = liquidTextureId;
            _waterWaterfallStyle = waterfallTextureId;
            TerrariaChunkRenderer.ActiveWaterLiquidTextureId = liquidTextureId;
            Shader.SetGlobalFloat(WaterPaletteRowId, liquidTextureId is >= 0 and < 14 ? liquidTextureId : 0);
            _waterfalls.SetWaterStyle(waterfallTextureId);
            foreach (var chunk in _activeChunks.Values)
                chunk.IsDirty = true;
        }

        private void SpawnVisibleCeilingDrips()
        {
            if (_world == null || TerrariaMod.Core.DustManager.Instance == null) return;
            int minX = Mathf.Max(2, _viewMinCx * WorldMap.ChunkSize);
            int maxX = Mathf.Min(_world.Width - 3, (_viewMaxCx + 1) * WorldMap.ChunkSize - 1);
            int minY = Mathf.Max(2, _viewMinCy * WorldMap.ChunkSize);
            int maxY = Mathf.Min(_world.Height - 3, (_viewMaxCy + 1) * WorldMap.ChunkSize - 1);
            if (minX > maxX || minY > maxY) return;

            for (int s = 0; s < 14; s++)
            {
                int x = Random.Range(minX, maxX + 1);
                int y = Random.Range(minY, maxY + 1);
                if (!_world.IsActive(x, y)) continue;
                if (TileRules.IsSolid(_world, x, y + 1) || _world.Liquid[_world.Index(x, y + 1)] > 0)
                    continue;

                ushort tile = _world.GetTileType(x, y);
                int dripType = -1;
                if (tile == TileID.WaterDrip) dripType = LiquidSim.LiquidWater;
                else if (tile == TileID.LavaDrip) dripType = LiquidSim.LiquidLava;
                else if (tile == TileID.HoneyDrip) dripType = LiquidSim.LiquidHoney;
                else if (TileRules.IsSolid(_world, x, y) && _world.Liquid[_world.Index(x, y - 1)] >= 32)
                    dripType = _world.LiquidType[_world.Index(x, y - 1)];

                if (dripType < 0) continue;

                Color col = dripType switch
                {
                    LiquidSim.LiquidLava => new Color(1f, 0.42f, 0.10f, 0.95f),
                    LiquidSim.LiquidHoney => new Color(0.98f, 0.74f, 0.14f, 0.95f),
                    LiquidSim.LiquidShimmer => new Color(0.86f, 0.60f, 1f, 0.95f),
                    _ => GetWaterDripColor(_waterLiquidStyle)
                };
                float grav = dripType == LiquidSim.LiquidHoney ? -8f : -15f;
                Vector2 spawnPos = new Vector2(x + Random.Range(0.22f, 0.78f), -y - 1.02f);
                TerrariaMod.Core.DustManager.SpawnDrip(spawnPos, col, grav, liquidType: (byte)dripType);
            }

            // Vanilla WaterShaderData raindrop ripples on sky-exposed surface liquid.
            var ev = WorldEventManager.Instance;
            if (ev != null && ev.IsRaining)
            {
                int surfMaxY = Mathf.Min(maxY, (int)(_world.SurfaceLayer > 10 ? _world.SurfaceLayer + 10 : _world.Height * 0.30));
                int drops = Mathf.Clamp(Mathf.CeilToInt(ev.RainStrength * 5f), 1, 5);
                for (int r = 0; r < drops; r++)
                {
                    int rx = Random.Range(minX, maxX + 1);
                    for (int ry = minY; ry <= surfMaxY; ry++)
                    {
                        if (TileRules.IsSolid(_world, rx, ry)) break;
                        byte amt = _world.Liquid[_world.Index(rx, ry)];
                        if (amt > 0)
                        {
                            if (_world.GetWallType(rx, ry) == 0)
                            {
                                float surfY = -(ry + 1f) + amt / 255f;
                                float wx = rx + Random.Range(0.15f, 0.85f);
                                WaterWaveField.QueueRipple(new Vector2(wx, surfY - 0.12f), radius: 0.65f, strength: 0.12f);
                                TerrariaChunkRenderer.EmitWaterRippleImpulse(wx, surfY, amplitude: 0.025f, maxRadius: 1.5f, duration: 0.38f);
                            }
                            break;
                        }
                    }
                }
            }
        }

        private static Color GetWaterDripColor(int waterStyle) => waterStyle switch
        {
            2 => new Color(0.45f, 0.30f, 0.78f, 0.9f),  // Corrupt
            3 => new Color(0.18f, 0.78f, 0.74f, 0.9f),  // Jungle
            4 => new Color(0.82f, 0.30f, 0.92f, 0.9f),  // Hallow
            5 => new Color(0.32f, 0.78f, 0.96f, 0.9f),  // Snow
            6 => new Color(0.28f, 0.80f, 0.64f, 0.9f),  // Desert
            9 => new Color(0.90f, 0.16f, 0.22f, 0.9f),  // Blood Moon
            10 => new Color(0.82f, 0.28f, 0.40f, 0.9f), // Crimson
            12 => new Color(0.82f, 0.56f, 0.22f, 0.9f), // Underground Desert
            _ => new Color(0.26f, 0.56f, 0.96f, 0.9f)   // Forest / Ocean / Underground
        };

        private Texture2D GetTileTex(int tileId) => _catalog != null ? _catalog.GetTileTexture(tileId) : null;
        private Texture2D GetWallTex(int wallId) => _catalog != null ? _catalog.GetWallTexture(wallId) : null;
        private Texture2D GetSpecialTex(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (_specialTexCache.TryGetValue(key, out Texture2D cached))
                return cached;

            Texture2D tex = _catalog != null ? _catalog.GetPlayerTexture(key) : null;
            if (tex == null) tex = LoadLiquidAtlas(key);
            if (tex == null && (key.StartsWith("Liquid_") || key.StartsWith("LiquidSlope_")))
                tex = Resources.Load<Texture2D>($"content/images/{key}");
#if UNITY_EDITOR
            if (tex == null)
            {
                if (key.StartsWith("Liquid_") || key.StartsWith("Wires") || key == "Actuator")
                    tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Standalone/{key}.png");
                else if (key.StartsWith("Waterfall_"))
                    tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Waterfall/{key}.png");
                else if (key.StartsWith("Tree_"))
                    tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Trees/{key}.png");
                else if (key.StartsWith("Tiles_5_"))
                    tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Tiles/{key}.png");
            }
#endif
            _specialTexCache[key] = tex;
            return tex;
        }

        private static long ChunkKey(int cx, int cy) => ((long)cx << 32) | (uint)cy;
    }
}
