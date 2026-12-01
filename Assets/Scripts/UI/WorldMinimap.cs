using System;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    /// <summary>
    /// Terraria-aligned Minimap &amp; Full-screen Exploration Map with Fog of War:
    /// - Incrementally reveals explored tiles around the player into a point-filtered Texture2D
    /// - Top-right minimap centered on player + Full-screen map toggle (N key or button)
    /// - Renders live markers for Player, Town NPCs, Active Boss, and Spawn Point.
    /// </summary>
    public class WorldMinimap : MonoBehaviour
    {
        private WorldMap _world;
        private PlayerController2D _player;
        private GameContentCatalog _catalog;
        private readonly UISpriteAssets _spriteAssets = new UISpriteAssets();

        private Texture2D _mapTex;
        private Color32[] _pixels;
        private bool[] _explored;
        private int _exploredCount;

        private Sprite _spawnIconSp;
        private Sprite _guideHeadSp;
        private Sprite _bossHeadSp;
        private Sprite _frameSp;
        private Sprite _slicedChatSp;

        private GameObject _miniPanel;
        private RawImage _miniImage;
        private GameObject _fullPanel;
        private RawImage _fullImage;
        private Text _fullStatsText;

        private RectTransform _miniPlayerDot;
        private RectTransform _fullPlayerDot;
        private RectTransform _fullBossDot;
        private RectTransform _fullSpawnDot;

        private sealed class MapLandmark
        {
            public string Key;
            public string DockLabel;
            public string BadgeLabel;
            public Color Color;
            public Vector2Int SafeGroundTile; // (tx, groundY): feet stand on (tx, groundY) & (tx+1, groundY)
            public bool Available;
            public RectTransform BadgeRt;
            public GameObject DockBtnGo;
        }

        private readonly System.Collections.Generic.List<MapLandmark> _landmarks = new System.Collections.Generic.List<MapLandmark>();
        private Transform _fullDockContainer;
        private Transform _fullMapOverlayParent;

        private RectTransform _miniPanelRt;
        private float _revealTimer;
        private bool _dirtyTex;
        private bool _fullOpen;
        private bool _fullPreviewAll;
        private bool _miniVisible = true;
        private float _miniZoomTiles = 88f;
        private float _fullMapZoom = 1f;
        private Vector2 _fullMapCenterUV = new Vector2(0.5f, 0.5f);

        public bool IsFullMapOpen => _fullOpen;
        public bool IsMinimapVisible => _miniVisible;
        public float MinimapBottomY => _miniPanelRt != null && _miniVisible
            ? _miniPanelRt.anchoredPosition.y - _miniPanelRt.sizeDelta.y
            : 0f;

        public void ToggleMinimap()
        {
            _miniVisible = !_miniVisible;
            if (_miniPanel != null)
                _miniPanel.SetActive(_miniVisible);
        }

        public void SetMinimapTopY(float topY)
        {
            if (_miniPanelRt != null && Mathf.Abs(_miniPanelRt.anchoredPosition.y - topY) > 0.5f)
                _miniPanelRt.anchoredPosition = new Vector2(-56f, topY);
        }

        public void Initialize(WorldMap world, PlayerController2D player, GameContentCatalog catalog, Transform canvasRoot, Color panelBg, Color accentColor)
        {
            _world = world;
            _player = player;
            _catalog = catalog != null ? catalog : Resources.Load<GameContentCatalog>("GameContentCatalog");
            if (_world == null || canvasRoot == null) return;

            int total = _world.Width * _world.Height;
            if (_pixels == null || _pixels.Length != total)
                _pixels = new Color32[total];
            if (_explored == null || _explored.Length != total)
                _explored = new bool[total];
            else
                Array.Clear(_explored, 0, _explored.Length);
            _exploredCount = 0;

            Color32 fog = new Color32(10, 13, 20, 225);
            for (int i = 0; i < total; i++)
                _pixels[i] = fog;

            if (_mapTex != null && (_mapTex.width != _world.Width || _mapTex.height != _world.Height))
            {
                if (_miniImage != null) _miniImage.texture = null;
                if (_fullImage != null) _fullImage.texture = null;
                Destroy(_mapTex);
                _mapTex = null;
            }
            if (_mapTex == null)
            {
                _mapTex = new Texture2D(_world.Width, _world.Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
            _mapTex.SetPixels32(_pixels);
            _mapTex.Apply(false);

            BuildUI(canvasRoot, panelBg, accentColor);
            ScanWorldLandmarks();
            RevealAroundPlayer();
        }

        private void OnDestroy()
        {
            _spriteAssets.Dispose();
            if (_miniImage != null) _miniImage.texture = null;
            if (_fullImage != null) _fullImage.texture = null;
            if (_mapTex != null)
            {
                Destroy(_mapTex);
                _mapTex = null;
            }
        }

        private void ScanWorldLandmarks()
        {
            _landmarks.Clear();
            if (_world == null) return;

            int w = _world.Width, h = _world.Height;
            int surfY = Mathf.Clamp((int)_world.SurfaceLayer, 40, h - 100);
            int oceanW = Mathf.Max(70, Mathf.Min(380, (int)(w * 0.085f)));

            // Single fast stride-2 pass to locate all major biomes & structures
            long shimSumX = 0, shimSumY = 0, shimCount = 0; int shimMinX = int.MaxValue;
            long desertSumX = 0, desertCount = 0;
            long snowSumX = 0, snowCount = 0;
            long jungleSumX = 0, jungleCount = 0;
            long evilSumX = 0, evilCount = 0;
            long templeSumX = 0, templeSumY = 0, templeCount = 0;
            int bestIslandX = -1, bestIslandY = -1, bestIslandDist = int.MaxValue;
            int bestCloudX = -1, bestCloudY = -1, bestCloudDist = int.MaxValue;
            int bestHellX = -1, bestHellY = -1, bestHellDist = int.MaxValue;
            int bestMushroomX = -1, bestMushroomY = -1, bestMushroomDist = int.MaxValue;
            int bestAshX = -1, bestAshY = -1, bestAshDist = int.MaxValue;
            int leftShoreX = -1, rightShoreX = -1;

            for (int x = 10; x < w - 10; x += 2)
            {
                int col = x * h;
                bool inOcean = x < oceanW || x > w - oceanW;
                for (int y = 10; y < h - 10; y += 2)
                {
                    int idx = col + y;
                    if (_world.Liquid[idx] >= 32 && _world.LiquidType[idx] == 3)
                    {
                        shimSumX += x; shimSumY += y; shimCount++;
                        if (x < shimMinX) shimMinX = x;
                    }

                    if ((_world.Flags[idx] & 1) == 0) continue;
                    ushort t = _world.TileType[idx];

                    if (y < surfY + 30)
                    {
                        if (inOcean && t == TileID.Sand && _world.Liquid[idx] == 0)
                        {
                            if (x < oceanW && x > leftShoreX) leftShoreX = x;
                            if (x > w - oceanW && (rightShoreX < 0 || x < rightShoreX)) rightShoreX = x;
                        }
                        else if (!inOcean)
                        {
                            if (t == TileID.SnowBlock || t == TileID.IceBlock) { snowSumX += x; snowCount++; }
                            else if (t == TileID.JungleGrass) { jungleSumX += x; jungleCount++; }
                            else if (t == TileID.Ebonstone || t == TileID.CorruptGrass || t == TileID.Crimstone || t == TileID.CrimsonGrass) { evilSumX += x; evilCount++; }
                            else if (t == TileID.Sandstone || t == TileID.HardenedSand) { desertSumX += x; desertCount++; }
                            else if (t == TileID.Sunplate)
                            {
                                int d = Math.Abs(x - _world.SpawnX);
                                if (d < bestIslandDist) { bestIslandDist = d; bestIslandX = x; bestIslandY = y; }
                            }
                            else if ((t == TileID.Cloud || t == 196) && y < surfY - 40)
                            {
                                int d = Math.Abs(x - _world.SpawnX);
                                if (d < bestCloudDist) { bestCloudDist = d; bestCloudX = x; bestCloudY = y; }
                            }
                        }
                    }
                    else
                    {
                        if (t == TileID.Sandstone || t == TileID.HardenedSand)
                        {
                            if (!inOcean && y < h - 240) { desertSumX += x; desertCount++; }
                        }
                        else if (t == TileID.LihzahrdBrick) { templeSumX += x; templeSumY += y; templeCount++; }
                        else if (t == TileID.MushroomGrass && y < h - 220)
                        {
                            int d = Math.Abs(x - w / 2);
                            if (d < bestMushroomDist) { bestMushroomDist = d; bestMushroomX = x; bestMushroomY = y; }
                        }
                        else if (t == TileID.AshGrass && y > h - 220)
                        {
                            int d = Math.Abs(x - _world.SpawnX);
                            if (d < bestAshDist) { bestAshDist = d; bestAshX = x; bestAshY = y; }
                        }
                        else if ((t == 75 || t == 76) && y > h - 220)
                        {
                            int d = Math.Abs(x - w / 2);
                            if (d < bestHellDist) { bestHellDist = d; bestHellX = x; bestHellY = y; }
                        }
                    }
                }
            }

            void AddLandmark(string key, string dock, string badge, Color col, int tx, int ty, int rx, int ry, bool surface)
            {
                if (TryFindSafeLandingSpot(_world, tx, ty, rx, ry, surface, out Vector2Int safe))
                {
                    _landmarks.Add(new MapLandmark
                    {
                        Key = key, DockLabel = dock, BadgeLabel = badge, Color = col,
                        SafeGroundTile = safe, Available = true
                    });
                }
            }

            // 1. Spawn
            AddLandmark("Spawn", "出生点", "★ 出生点", new Color(0.98f, 0.88f, 0.42f, 1f),
                _world.SpawnX, _world.SpawnY, 24, 30, true);

            // 2-3. Left & Right Oceans (dry inner beach shore, never inside water)
            if (w >= 600)
            {
                int lx = leftShoreX > 20 ? leftShoreX : Mathf.Min(oceanW + 10, (int)(w * 0.08f));
                int rx = rightShoreX > 0 ? rightShoreX : Mathf.Max(w - oceanW - 10, (int)(w * 0.92f));
                AddLandmark("LeftOcean", "左海洋", "▼ 左海洋", new Color(0.32f, 0.78f, 1f, 1f), lx, surfY - 20, 80, 40, true);
                AddLandmark("RightOcean", "右海洋", "▼ 右海洋", new Color(0.32f, 0.78f, 1f, 1f), rx, surfY - 20, 80, 40, true);
            }

            // 4. Desert
            if (desertCount > 20)
                AddLandmark("Desert", "沙漠", "▲ 沙漠", new Color(0.95f, 0.82f, 0.45f, 1f), (int)(desertSumX / desertCount), surfY - 20, 90, 40, true);

            // 5. Snow
            if (snowCount > 20)
                AddLandmark("Snow", "雪原", "❄ 雪原", new Color(0.75f, 0.92f, 1f, 1f), (int)(snowSumX / snowCount), surfY - 20, 90, 40, true);

            // 6. Jungle
            if (jungleCount > 20)
                AddLandmark("Jungle", "丛林", "♣ 丛林", new Color(0.42f, 0.88f, 0.40f, 1f), (int)(jungleSumX / jungleCount), surfY - 20, 90, 40, true);

            // 7. Corruption / Crimson
            if (evilCount > 20)
            {
                string evilDock = _world.IsCrimson ? "猩红" : "腐化";
                string evilBadge = _world.IsCrimson ? "♦ 猩红之地" : "♦ 腐化之地";
                Color evilCol = _world.IsCrimson ? new Color(0.98f, 0.42f, 0.42f, 1f) : new Color(0.72f, 0.52f, 1f, 1f);
                AddLandmark("Evil", evilDock, evilBadge, evilCol, (int)(evilSumX / evilCount), surfY - 20, 90, 40, true);
            }

            // 8. Dungeon
            if (_world.DungeonX > 20 && _world.DungeonX < w - 20)
                AddLandmark("Dungeon", "地牢", "■ 地牢", new Color(0.72f, 0.78f, 0.92f, 1f), _world.DungeonX, Mathf.Max(20, _world.DungeonY), 60, 40, true);

            // 9. Lihzahrd Temple (dry interior floor)
            if (templeCount > 20)
                AddLandmark("Temple", "神庙", "▲ 丛林神庙", new Color(0.92f, 0.62f, 0.30f, 1f), (int)(templeSumX / templeCount), (int)(templeSumY / templeCount), 60, 45, false);

            // 10. Floating Island (prefer nearest Sunplate house island over sky lake)
            if (bestIslandX > 0)
                AddLandmark("SkyIsland", "浮空岛", "☁ 浮空岛", new Color(0.65f, 0.92f, 1f, 1f), bestIslandX, bestIslandY, 30, 20, false);
            else if (bestCloudX > 0)
                AddLandmark("SkyIsland", "浮空岛", "☁ 浮空岛", new Color(0.65f, 0.92f, 1f, 1f), bestCloudX, bestCloudY, 40, 20, false);

            // 11. Underworld (dry obsidian house or ash ledge above lava)
            int hellX = bestHellX > 0 ? bestHellX : w / 2;
            int hellY = bestHellY > 0 ? bestHellY : h - 135;
            AddLandmark("Underworld", "地狱", "🔥 地狱", new Color(1f, 0.50f, 0.25f, 1f), hellX, hellY, 120, 45, false);

            // 12. Aether / Shimmer (dry stone shore right beside Shimmer pool)
            if (shimCount > 0)
            {
                int scx = (int)(shimSumX / shimCount);
                int scy = (int)(shimSumY / shimCount);
                int shoreX = Mathf.Max(20, Mathf.Min(scx - 16, shimMinX - 3));
                AddLandmark("Shimmer", "微光湖", "✦ 以太微光湖", new Color(0.88f, 0.52f, 1f, 1f), shoreX, scy - 4, 55, 35, false);
            }

            // 13. Underground Glowing Mushroom Biome
            if (bestMushroomX > 0)
                AddLandmark("Mushroom", "发光蘑菇", "❖ 发光蘑菇", new Color(0.42f, 0.72f, 1f, 1f), bestMushroomX, bestMushroomY, 60, 35, false);

            // 14. Underworld Ash Forest
            if (bestAshX > 0)
                AddLandmark("AshForest", "灰烬林", "❖ 灰烬森林", new Color(0.98f, 0.54f, 0.36f, 1f), bestAshX, bestAshY, 60, 35, false);

            RebuildFullMapLandmarkUI();
        }

        private static bool IsHazardTile(ushort t)
        {
            return t == 48 || t == 232 || t == 58 || t == 37 || t == 162 || t == 137 || t == 135 || t == 138 || t == 141;
        }

        public static bool IsSafeStandingSpot(WorldMap world, int tx, int groundY)
        {
            if (world == null) return false;
            if (tx < 6 || tx > world.Width - 8 || groundY < 10 || groundY > world.Height - 8)
                return false;

            // Both floor tiles directly under the player's 2-wide feet must be solid and non-hazardous
            if (!TileRules.IsSolid(world, tx, groundY) || !TileRules.IsSolid(world, tx + 1, groundY))
                return false;
            if (IsHazardTile(world.GetTileType(tx, groundY)) || IsHazardTile(world.GetTileType(tx + 1, groundY)))
                return false;

            // 2x3 body headspace above groundY must be clear of solids, hazards, and ALL liquids (water/lava/honey/shimmer)
            for (int dx = 0; dx < 2; dx++)
            {
                if (world.Liquid[world.Index(tx + dx, groundY)] > 0) return false;
                for (int dy = 1; dy <= 3; dy++)
                {
                    int cy = groundY - dy;
                    int idx = world.Index(tx + dx, cy);
                    if (world.Liquid[idx] > 0) return false;
                    if (TileRules.IsSolid(world, tx + dx, cy)) return false;
                    if (world.IsActive(tx + dx, cy) && IsHazardTile(world.TileType[idx])) return false;
                }
            }
            return true;
        }

        public static bool TryFindSafeLandingSpot(WorldMap world, int targetX, int targetY, int radiusX, int radiusY, bool preferSurface, out Vector2Int safeGround)
        {
            safeGround = new Vector2Int(Mathf.Clamp(targetX, 6, world.Width - 8), Mathf.Clamp(targetY, 10, world.Height - 8));
            if (world == null) return false;

            int minX = 6, maxX = world.Width - 8;
            int minY = 10, maxY = world.Height - 8;
            targetX = Mathf.Clamp(targetX, minX, maxX);
            targetY = Mathf.Clamp(targetY, minY, maxY);

            if (preferSurface)
            {
                int scanMaxY = Mathf.Min(maxY, (int)world.SurfaceLayer + 50);
                for (int dx = 0; dx <= radiusX; dx++)
                {
                    int tries = dx == 0 ? 1 : 2;
                    for (int s = 0; s < tries; s++)
                    {
                        int x = s == 0 ? targetX + dx : targetX - dx;
                        if (x < minX || x > maxX) continue;
                        for (int y = 12; y <= scanMaxY; y++)
                        {
                            if (TileRules.IsSolid(world, x, y))
                            {
                                if (IsSafeStandingSpot(world, x, y))
                                {
                                    safeGround = new Vector2Int(x, y);
                                    return true;
                                }
                                break; // hit water-covered or obstructed surface on this column, try next column
                            }
                            if (world.Liquid[world.Index(x, y)] > 0)
                                break; // surface column is underwater, skip to dry land!
                        }
                    }
                }
            }

            // General outward search (underground, islands, underworld, shimmer, or surface fallback)
            int maxR = Mathf.Max(radiusX, radiusY);
            for (int r = 0; r <= maxR; r++)
            {
                int rx = Mathf.Min(r, radiusX);
                int ry = Mathf.Min(r, radiusY);
                for (int dx = -rx; dx <= rx; dx++)
                {
                    int x = targetX + dx;
                    if (x < minX || x > maxX) continue;
                    for (int dy = -ry; dy <= ry; dy++)
                    {
                        if (Mathf.Abs(dx) != rx && Mathf.Abs(dy) != ry) continue;
                        int y = targetY + dy;
                        if (y < minY || y > maxY) continue;
                        if (IsSafeStandingSpot(world, x, y))
                        {
                            safeGround = new Vector2Int(x, y);
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        public void OpenFullMapWithPreview()
        {
            _fullPreviewAll = true;
            RefreshFullMapPixels();
            _fullOpen = true;
            if (_fullPanel != null)
                _fullPanel.SetActive(true);
            RefreshFullMarkers();
        }

        public void CloseFullMap()
        {
            if (!_fullOpen) return;
            _fullOpen = false;
            if (_fullPanel != null)
                _fullPanel.SetActive(false);
        }

        public void ToggleFullMap()
        {
            _fullOpen = !_fullOpen;
            if (_fullPanel != null)
                _fullPanel.SetActive(_fullOpen);
            if (_fullOpen)
            {
                _fullMapZoom = 1f;
                _fullMapCenterUV = new Vector2(0.5f, 0.5f);
                ApplyFullMapViewport();
                RefreshFullMarkers();
            }
        }

        public void PanFullMap(Vector2 deltaUV)
        {
            if (!_fullOpen || _fullMapZoom <= 1.01f) return;
            float half = 0.5f / _fullMapZoom;
            _fullMapCenterUV.x = Mathf.Clamp(_fullMapCenterUV.x + deltaUV.x, half, 1f - half);
            _fullMapCenterUV.y = Mathf.Clamp(_fullMapCenterUV.y + deltaUV.y, half, 1f - half);
            ApplyFullMapViewport();
        }

        public void ZoomFullMap(float deltaZoom)
        {
            if (!_fullOpen) return;
            _fullMapZoom = Mathf.Clamp(_fullMapZoom + deltaZoom, 1f, 6f);
            float half = 0.5f / _fullMapZoom;
            _fullMapCenterUV.x = Mathf.Clamp(_fullMapCenterUV.x, half, 1f - half);
            _fullMapCenterUV.y = Mathf.Clamp(_fullMapCenterUV.y, half, 1f - half);
            ApplyFullMapViewport();
        }

        private void ApplyFullMapViewport()
        {
            if (_fullImage == null) return;
            float size = 1f / Mathf.Max(1f, _fullMapZoom);
            float x = Mathf.Clamp(_fullMapCenterUV.x - size * 0.5f, 0f, 1f - size);
            float y = Mathf.Clamp(_fullMapCenterUV.y - size * 0.5f, 0f, 1f - size);
            _fullImage.uvRect = new Rect(x, y, size, size);
        }

        public void ToggleFullWorldPreview()
        {
            _fullPreviewAll = !_fullPreviewAll;
            RefreshFullMapPixels();
            RefreshFullMarkers();
        }

        private void RefreshFullMapPixels()
        {
            if (_world == null || _mapTex == null || _pixels == null) return;
            Color32 fog = new Color32(10, 13, 20, 225);
            for (int ty = 0; ty < _world.Height; ty++)
            {
                int texY = _world.Height - 1 - ty;
                int rowOffset = texY * _world.Width;
                for (int tx = 0; tx < _world.Width; tx++)
                {
                    int wIdx = _world.Index(tx, ty);
                    int pIdx = rowOffset + tx;
                    _pixels[pIdx] = (_fullPreviewAll || _explored[wIdx])
                        ? SampleTileMapColor(tx, ty, wIdx)
                        : fog;
                }
            }
            _mapTex.SetPixels32(_pixels);
            _mapTex.Apply(false);
        }

        private void Update()
        {
            if (_world == null || _player == null || _mapTex == null) return;

            if (TerrariaInput.GetActionDown(InputActionId.MapFull))
                ToggleFullMap();
            if (TerrariaInput.GetActionDown(InputActionId.MapStyle))
                ToggleMinimap();

            _revealTimer -= Time.deltaTime;
            if (_revealTimer <= 0f)
            {
                _revealTimer = 0.22f;
                RevealAroundPlayer();
            }

            UpdateMiniViewport();
            if (_fullOpen)
            {
                HandleFullMapNavigation(Time.deltaTime);
                RefreshFullMarkers();
            }
        }

        private void HandleFullMapNavigation(float dt)
        {
            // Zoom via +/- keys, mouse wheel, or Gamepad LT/RT
            float zoomDelta = 0f;
            if (TerrariaInput.GetAction(InputActionId.ViewZoomIn)) zoomDelta += 2.2f * dt;
            if (TerrariaInput.GetAction(InputActionId.ViewZoomOut)) zoomDelta -= 2.2f * dt;
            float wheel = TerrariaInput.MouseScrollDeltaY;
            if (Mathf.Abs(wheel) > 0.05f) zoomDelta += wheel * 0.45f;
            var gp = Gamepad.current;
            if (gp != null)
            {
                float rt = gp.rightTrigger.ReadValue();
                float lt = gp.leftTrigger.ReadValue();
                if (rt > 0.2f) zoomDelta += rt * 2.5f * dt;
                if (lt > 0.2f) zoomDelta -= lt * 2.5f * dt;
            }
            if (Mathf.Abs(zoomDelta) > 0.0005f)
                ZoomFullMap(zoomDelta);

            // Pan when zoomed in via MoveAxis (Left Stick / WASD) or single-finger touch drag
            if (_fullMapZoom > 1.01f)
            {
                float mx = TerrariaInput.MoveAxisX;
                float my = TerrariaInput.MoveAxisY;
                if (Mathf.Abs(mx) > 0.15f || Mathf.Abs(my) > 0.15f)
                {
                    float speed = (0.45f / _fullMapZoom) * dt;
                    PanFullMap(new Vector2(mx * speed, my * speed));
                }

                var ts = Touchscreen.current;
                if (ts != null)
                {
                    int activeTouches = 0;
                    Vector2 deltaPx = Vector2.zero;
                    var touches = ts.touches;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        if (!touches[i].press.isPressed) continue;
                        activeTouches++;
                        if (activeTouches == 1)
                            deltaPx = touches[i].delta.ReadValue();
                    }
                    if (activeTouches == 1 && deltaPx.sqrMagnitude > 0.25f)
                    {
                        float denom = Mathf.Max(240f, Mathf.Min(Screen.width, Screen.height));
                        PanFullMap(new Vector2(-deltaPx.x / (denom * _fullMapZoom), -deltaPx.y / (denom * _fullMapZoom)));
                    }
                }
            }
        }

        private void RevealAroundPlayer()
        {
            int ptx = WorldMap.WorldToTileX(_player.Center.x);
            int pty = WorldMap.WorldToTileY(_player.Center.y);

            const int radX = 64;
            const int radY = 64;
            int minX = Mathf.Max(0, ptx - radX);
            int maxX = Mathf.Min(_world.Width - 1, ptx + radX);
            int minY = Mathf.Max(0, pty - radY);
            int maxY = Mathf.Min(_world.Height - 1, pty + radY);

            bool changed = false;
            for (int ty = minY; ty <= maxY; ty++)
            {
                int texY = _world.Height - 1 - ty;
                int rowOffset = texY * _world.Width;
                for (int tx = minX; tx <= maxX; tx++)
                {
                    int wIdx = _world.Index(tx, ty);
                    Color32 col = SampleTileMapColor(tx, ty, wIdx);
                    int pIdx = rowOffset + tx;
                    if (!_explored[wIdx])
                    {
                        _explored[wIdx] = true;
                        _exploredCount++;
                        _pixels[pIdx] = col;
                        changed = true;
                    }
                    else if (!ColorEquals(_pixels[pIdx], col))
                    {
                        _pixels[pIdx] = col;
                        changed = true;
                    }
                }
            }

            if (changed)
                _dirtyTex = true;

            if (_dirtyTex)
            {
                _dirtyTex = false;
                _mapTex.SetPixels32(_pixels);
                _mapTex.Apply(false);
            }
        }

        private Color32 SampleTileMapColor(int tx, int ty, int idx)
        {
            byte liq = _world.Liquid[idx];
            if (liq >= 32)
            {
                byte lt = _world.LiquidType[idx];
                if (lt == 1) return new Color32(235, 92, 28, 255);  // Lava
                if (lt == 2) return new Color32(226, 176, 36, 255); // Honey
                if (lt == 3) return new Color32(218, 108, 255, 255);// Shimmer (bright luminous violet)
                return new Color32(16, 92, 214, 255);               // Water (deep Terraria blue vs lighter sky)
            }

            if (_world.IsActive(tx, ty))
            {
                ushort t = _world.GetTileType(tx, ty);
                switch (t)
                {
                    case TileID.Dirt: return new Color32(151, 107, 75, 255);
                    case TileID.Grass: return new Color32(58, 182, 64, 255);
                    case TileID.CorruptGrass: return new Color32(118, 92, 168, 255);
                    case TileID.CrimsonGrass: return new Color32(196, 56, 62, 255);
                    case TileID.JungleGrass: return new Color32(94, 172, 46, 255);
                    case TileID.MushroomGrass: return new Color32(58, 126, 255, 255);
                    case TileID.MushroomTrees:
                    case TileID.MushroomPlants: return new Color32(106, 178, 255, 255);
                    case TileID.HallowedGrass: return new Color32(78, 193, 227, 255);
                    case TileID.AshGrass: return new Color32(182, 74, 54, 255);
                    case TileID.TreeAsh: return new Color32(120, 56, 48, 255);
                    case TileID.Stone: return new Color32(118, 122, 130, 255);
                    case TileID.Ebonstone: return new Color32(84, 72, 112, 255);
                    case TileID.Crimstone: return new Color32(142, 52, 58, 255);
                    case TileID.Sand: return new Color32(218, 198, 118, 255);
                    case TileID.HardenedSand: return new Color32(198, 152, 92, 255);
                    case TileID.Sandstone: return new Color32(174, 112, 68, 255);
                    case TileID.SandstoneBrick: return new Color32(204, 182, 116, 255);
                    case TileID.DesertFossil: return new Color32(154, 136, 102, 255);
                    case TileID.SnowBlock: return new Color32(212, 230, 240, 255);
                    case TileID.IceBlock: return new Color32(142, 206, 238, 255);
                    case TileID.Mud: return new Color32(106, 78, 72, 255);
                    case TileID.Ash: return new Color32(68, 62, 70, 255);
                    case TileID.Granite: return new Color32(46, 52, 86, 255);
                    case TileID.Marble: return new Color32(224, 228, 236, 255);
                    case TileID.Hive: return new Color32(214, 152, 34, 255);
                    case TileID.LihzahrdBrick: return new Color32(118, 68, 36, 255);
                    case TileID.BlueDungeonBrick: return new Color32(62, 78, 108, 255);
                    case TileID.GreenDungeonBrick: return new Color32(62, 96, 82, 255);
                    case TileID.PinkDungeonBrick: return new Color32(118, 68, 96, 255);
                    case TileID.Copper:
                    case TileID.Tin: return new Color32(196, 118, 68, 255);
                    case TileID.Iron:
                    case TileID.Lead: return new Color32(162, 140, 128, 255);
                    case TileID.Silver:
                    case TileID.Tungsten: return new Color32(192, 204, 214, 255);
                    case TileID.Gold:
                    case TileID.Platinum: return new Color32(236, 198, 56, 255);
                    case TileID.Demonite: return new Color32(128, 98, 210, 255);
                    case TileID.Crimtane: return new Color32(210, 56, 72, 255);
                    case TileID.Hellstone: return new Color32(188, 62, 42, 255);
                    case TileID.WoodBlock:
                    case TileID.Platforms:
                    case TileID.WorkBenches:
                    case TileID.Tables:
                    case TileID.Chairs:
                    case TileID.ClosedDoor:
                        return new Color32(174, 128, 86, 255);
                    case TileID.Trees:
                    case TileID.PalmTree:
                        return new Color32(118, 86, 56, 255);
                    case TileID.VanityTreeSakura:
                        return new Color32(236, 142, 186, 255);
                    case TileID.VanityTreeYellowWillow:
                        return new Color32(226, 206, 88, 255);
                    case TileID.Containers:
                    case TileID.Containers2:
                        return new Color32(236, 194, 48, 255);
                    case TileID.Torches:
                        return new Color32(255, 224, 96, 255);
                    case TileID.TeleportationPylon:
                        return new Color32(95, 232, 255, 255);
                    case TileID.Teleporter:
                        return new Color32(198, 120, 255, 255);
                    default:
                        return new Color32(138, 138, 148, 255);
                }
            }

            ushort wall = _world.GetWallType(tx, ty);
            if (wall > 0)
            {
                if (wall == WallID.MushroomUnsafe || wall == WallID.Mushroom)
                    return new Color32(26, 54, 132, 255);
                if (wall == WallID.BlueDungeonUnsafe || wall == WallID.BlueDungeonSlabUnsafe || wall == WallID.BlueDungeonTileUnsafe)
                    return new Color32(36, 46, 68, 255);
                if (wall == WallID.GreenDungeonUnsafe || wall == WallID.GreenDungeonSlabUnsafe || wall == WallID.GreenDungeonTileUnsafe)
                    return new Color32(36, 58, 48, 255);
                if (wall == WallID.PinkDungeonUnsafe || wall == WallID.PinkDungeonSlabUnsafe || wall == WallID.PinkDungeonTileUnsafe)
                    return new Color32(72, 38, 58, 255);
                if (wall == WallID.GraniteUnsafe)
                    return new Color32(24, 28, 52, 255);
                if (wall == WallID.MarbleUnsafe)
                    return new Color32(142, 146, 158, 255);
                if (wall == WallID.HiveUnsafe)
                    return new Color32(118, 78, 20, 255);
                if (wall == WallID.LihzahrdBrickUnsafe)
                    return new Color32(64, 34, 18, 255);
                if (wall == WallID.Sandstone || wall == WallID.HardenedSand)
                    return new Color32(114, 72, 42, 255);
                return new Color32(68, 52, 44, 255);
            }

            return ty < _world.SurfaceLayer
                ? new Color32(134, 194, 248, 255)
                : new Color32(32, 26, 24, 255);
        }

        private void UpdateMiniViewport()
        {
            if (_miniImage == null || _world == null || _player == null) return;
            float u = Mathf.Clamp01(_player.Center.x / _world.Width);
            float v = Mathf.Clamp01(1f - (-_player.Center.y / _world.Height));
            float viewW = Mathf.Clamp(_miniZoomTiles / _world.Width, 0.02f, 1f);
            float viewH = Mathf.Clamp(_miniZoomTiles / _world.Height, 0.02f, 1f);

            float uvX = Mathf.Clamp(u - viewW * 0.5f, 0f, 1f - viewW);
            float uvY = Mathf.Clamp(v - viewH * 0.5f, 0f, 1f - viewH);
            _miniImage.uvRect = new Rect(uvX, uvY, viewW, viewH);

            if (_miniPlayerDot != null)
            {
                float nx = (u - uvX) / viewW;
                float ny = (v - uvY) / viewH;
                _miniPlayerDot.anchorMin = new Vector2(nx, ny);
                _miniPlayerDot.anchorMax = new Vector2(nx, ny);
                _miniPlayerDot.anchoredPosition = Vector2.zero;
            }
        }

        private void RefreshFullMarkers()
        {
            if (_world == null) return;
            if (_fullStatsText != null)
            {
                float pct = _fullPreviewAll ? 100f : (_exploredCount * 100f) / Mathf.Max(1, _world.Width * _world.Height);
                string modeStr = _fullPreviewAll ? "[全图预览中]" : "[探索迷雾]";
                _fullStatsText.text = $"{_world.WorldName} ({_world.Width}×{_world.Height})  {modeStr} {pct:F1}%  (点击任意位置传送 / 滚轮缩放 / M或Esc关闭)";
            }

            PlaceNormalizedDot(_fullPlayerDot, _player.Center.x, -_player.Center.y, visible: true);
            PlaceNormalizedDot(_fullSpawnDot, _world.SpawnX + 0.5f, _world.SpawnY, visible: true);
            for (int i = 0; i < _landmarks.Count; i++)
            {
                var lm = _landmarks[i];
                if (!lm.Available || lm.BadgeRt == null || lm.Key == "Spawn") continue;
                int idx = _world.Index(lm.SafeGroundTile.x, lm.SafeGroundTile.y);
                bool show = _fullPreviewAll || (_explored != null && idx >= 0 && idx < _explored.Length && _explored[idx]);
                PlaceNormalizedBadge(lm.BadgeRt, lm.SafeGroundTile.x + 0.5f, lm.SafeGroundTile.y, new Vector2(0f, 14f), show);
            }

            var boss = EnemyEntity.ActiveBoss;
            if (boss != null && boss.IsAlive)
                PlaceNormalizedDot(_fullBossDot, boss.Center.x, -boss.Center.y, visible: true);
            else if (_fullBossDot != null)
                _fullBossDot.gameObject.SetActive(false);
        }

        private void PlaceNormalizedBadge(RectTransform badge, float tileX, float tileY, Vector2 pixelOffset, bool visible)
        {
            if (badge == null || _world == null) return;
            if (!visible) { badge.gameObject.SetActive(false); return; }
            Vector2 uv = MapTileToFullViewport(tileX, tileY);
            bool inView = uv.x >= 0f && uv.x <= 1f && uv.y >= 0f && uv.y <= 1f;
            badge.gameObject.SetActive(inView);
            if (!inView) return;
            badge.anchorMin = uv;
            badge.anchorMax = uv;
            badge.anchoredPosition = pixelOffset;
        }

        private void PlaceNormalizedDot(RectTransform dot, float tileX, float tileY, bool visible)
        {
            if (dot == null || _world == null) return;
            if (!visible) { dot.gameObject.SetActive(false); return; }
            Vector2 uv = MapTileToFullViewport(tileX, tileY);
            bool inView = uv.x >= 0f && uv.x <= 1f && uv.y >= 0f && uv.y <= 1f;
            dot.gameObject.SetActive(inView);
            if (!inView) return;
            dot.anchorMin = uv;
            dot.anchorMax = uv;
            dot.anchoredPosition = Vector2.zero;
        }

        private Vector2 MapTileToFullViewport(float tileX, float tileY)
        {
            float nx = Mathf.Clamp01(tileX / _world.Width);
            float ny = Mathf.Clamp01(1f - (tileY / _world.Height));
            if (_fullImage == null || _fullMapZoom <= 1.001f)
                return new Vector2(nx, ny);
            Rect r = _fullImage.uvRect;
            return new Vector2((nx - r.x) / Mathf.Max(0.001f, r.width), (ny - r.y) / Mathf.Max(0.001f, r.height));
        }

        private void BuildUI(Transform canvasRoot, Color panelBg, Color accentColor)
        {
            var oldMini = canvasRoot.Find("MinimapPanel");
            if (oldMini != null) Destroy(oldMini.gameObject);
            var oldFull = canvasRoot.Find("FullMapPanel");
            if (oldFull != null) Destroy(oldFull.gameObject);

            // Top-right minimap directly below Hearts & left of Mana columns (exact 252:256 square aspect ratio of MiniMapFrame.png)
            _miniPanel = new GameObject("MinimapPanel", typeof(RectTransform));
            _miniPanel.transform.SetParent(canvasRoot, false);
            var mRt = _miniPanel.GetComponent<RectTransform>();
            _miniPanelRt = mRt;
            mRt.anchorMin = new Vector2(1f, 1f);
            mRt.anchorMax = new Vector2(1f, 1f);
            mRt.pivot = new Vector2(1f, 1f);
            mRt.anchoredPosition = new Vector2(-56f, -48f);
            mRt.sizeDelta = new Vector2(180f, 183f);

            // 1. Inner map viewport (drawn first, behind the gold frame)
            var miniRawGo = new GameObject("MiniMapImg", typeof(RectTransform), typeof(RawImage), typeof(Button));
            miniRawGo.transform.SetParent(_miniPanel.transform, false);
            var mrRt = miniRawGo.GetComponent<RectTransform>();
            mrRt.anchorMin = Vector2.zero;
            mrRt.anchorMax = Vector2.one;
            mrRt.offsetMin = new Vector2(7f, 11f);
            mrRt.offsetMax = new Vector2(-7f, -7f);
            _miniImage = miniRawGo.GetComponent<RawImage>();
            _miniImage.texture = _mapTex;
            miniRawGo.GetComponent<Button>().onClick.AddListener(ToggleFullMap);

            if (_spawnIconSp == null)
                _spawnIconSp = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x03e64688", "Assets/Sprites/UI/UI_0x03e64688.png");
            if (_guideHeadSp == null)
                _guideHeadSp = _spriteAssets.LoadSpriteAsset(_catalog, "NPC_Head_1", "Assets/Sprites/MiniMap/NPC_Head_1.png");
            if (_bossHeadSp == null)
                _bossHeadSp = _spriteAssets.LoadSpriteAsset(_catalog, "NPC_Head_Boss_0", "Assets/Sprites/MiniMap/NPC_Head_Boss_0.png");

            _miniPlayerDot = CreateMarker("PlayerDot", miniRawGo.transform, _guideHeadSp, new Color(1f, 1f, 1f, 1f), _guideHeadSp != null ? 14f : 7f);

            // 2. Gold MiniMapFrame overlay (drawn ON TOP of MiniMapImg so bottom-right button rings are never covered)
            var frameGo = new GameObject("MiniMapFrameOverlay", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(_miniPanel.transform, false);
            var fOverlayRt = frameGo.GetComponent<RectTransform>();
            fOverlayRt.anchorMin = Vector2.zero;
            fOverlayRt.anchorMax = Vector2.one;
            fOverlayRt.offsetMin = Vector2.zero;
            fOverlayRt.offsetMax = Vector2.zero;
            var bgImg = frameGo.GetComponent<Image>();
            bgImg.raycastTarget = false;
            if (_frameSp == null)
                _frameSp = _spriteAssets.LoadSpriteAsset(_catalog, "MiniMapFrame", "Assets/Sprites/Standalone/MiniMapFrame.png");
            if (_frameSp != null)
            {
                bgImg.sprite = _frameSp;
                bgImg.color = Color.white;
            }
            else
            {
                bgImg.enabled = false;
            }

            // 3. Interactive Zoom Buttons (-, =, +) aligned over the 3 bottom-right gold button rings of MiniMapFrame.png
            CreateMiniZoomBtn("ZoomOutBtn", _miniPanel.transform, new Vector2(-52f, 2f), () => _miniZoomTiles = Mathf.Clamp(_miniZoomTiles + 24f, 48f, 160f));
            CreateMiniZoomBtn("ZoomResetBtn", _miniPanel.transform, new Vector2(-34f, 2f), () => _miniZoomTiles = 88f);
            CreateMiniZoomBtn("ZoomInBtn", _miniPanel.transform, new Vector2(-16f, 2f), () => _miniZoomTiles = Mathf.Clamp(_miniZoomTiles - 24f, 48f, 160f));

            // Full-screen exploration map overlay
            _fullPanel = new GameObject("FullMapPanel", typeof(RectTransform), typeof(Image));
            _fullPanel.transform.SetParent(canvasRoot, false);
            var fRt = _fullPanel.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = new Vector2(48f, 48f);
            fRt.offsetMax = new Vector2(-48f, -48f);
            var fullBgImg = _fullPanel.GetComponent<Image>();
            if (_slicedChatSp == null)
                _slicedChatSp = _spriteAssets.LoadSlicedSpriteAsset(_catalog, "Chat_Back", "Assets/Sprites/UI/Chat_Back.png", new Vector4(8f, 8f, 8f, 8f));
            if (_slicedChatSp != null)
            {
                fullBgImg.sprite = _slicedChatSp;
                fullBgImg.type = Image.Type.Sliced;
                fullBgImg.color = new Color(0.75f, 0.80f, 0.94f, 0.96f);
            }
            else
            {
                fullBgImg.color = panelBg;
            }

            var fullRawGo = new GameObject("FullMapImg", typeof(RectTransform), typeof(RawImage), typeof(FullMapClickReceiver));
            fullRawGo.transform.SetParent(_fullPanel.transform, false);
            var frRt = fullRawGo.GetComponent<RectTransform>();
            frRt.anchorMin = Vector2.zero;
            frRt.anchorMax = Vector2.one;
            frRt.offsetMin = new Vector2(10f, 44f);
            frRt.offsetMax = new Vector2(-10f, -38f);
            _fullImage = fullRawGo.GetComponent<RawImage>();
            _fullImage.texture = _mapTex;
            fullRawGo.GetComponent<FullMapClickReceiver>().OnMapClick = OnFullMapClicked;
            _fullMapOverlayParent = fullRawGo.transform;

            var titleGo = new GameObject("FullMapStats", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(_fullPanel.transform, false);
            var tRt = titleGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 1f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.pivot = new Vector2(0f, 1f);
            tRt.offsetMin = new Vector2(14f, -32f);
            tRt.offsetMax = new Vector2(-206f, -6f);
            _fullStatsText = titleGo.GetComponent<Text>();
            _fullStatsText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _fullStatsText.fontSize = 13;
            _fullStatsText.color = accentColor;
            _fullStatsText.alignment = TextAnchor.MiddleLeft;

            var previewBtnGo = new GameObject("PreviewAllBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            previewBtnGo.transform.SetParent(_fullPanel.transform, false);
            var pbRt = previewBtnGo.GetComponent<RectTransform>();
            pbRt.anchorMin = new Vector2(1f, 1f);
            pbRt.anchorMax = new Vector2(1f, 1f);
            pbRt.pivot = new Vector2(1f, 1f);
            pbRt.anchoredPosition = new Vector2(-84f, -6f);
            pbRt.sizeDelta = new Vector2(110f, 26f);
            previewBtnGo.GetComponent<Image>().color = new Color(0.22f, 0.30f, 0.48f, 0.95f);
            previewBtnGo.GetComponent<Button>().onClick.AddListener(ToggleFullWorldPreview);
            var pbTxtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            pbTxtGo.transform.SetParent(previewBtnGo.transform, false);
            var pbTxtRt = pbTxtGo.GetComponent<RectTransform>();
            pbTxtRt.anchorMin = Vector2.zero; pbTxtRt.anchorMax = Vector2.one;
            pbTxtRt.offsetMin = Vector2.zero; pbTxtRt.offsetMax = Vector2.zero;
            var pbTxt = pbTxtGo.GetComponent<Text>();
            pbTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            pbTxt.fontSize = 12;
            pbTxt.color = Color.white;
            pbTxt.alignment = TextAnchor.MiddleCenter;
            pbTxt.text = "切换全图预览";
            pbTxt.raycastTarget = false;

            CreateFullMapActionBtn("CloseFullMapBtn", _fullPanel.transform, new Vector2(-12f, -7f), 64f, "× 关闭", CloseFullMap);

            // Bottom quick-teleport dock bar (auto-spaced, zero overlap)
            var dockGo = new GameObject("LandmarkTeleportDock", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            dockGo.transform.SetParent(_fullPanel.transform, false);
            var dockRt = dockGo.GetComponent<RectTransform>();
            dockRt.anchorMin = new Vector2(0f, 0f);
            dockRt.anchorMax = new Vector2(1f, 0f);
            dockRt.pivot = new Vector2(0.5f, 0f);
            dockRt.offsetMin = new Vector2(10f, 8f);
            dockRt.offsetMax = new Vector2(-10f, 38f);
            dockGo.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.20f, 0.92f);
            var hlg = dockGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.padding = new RectOffset(8, 8, 3, 3);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            _fullDockContainer = dockGo.transform;

            _fullSpawnDot = CreateMarker("SpawnDot", fullRawGo.transform, _spawnIconSp, Color.white, _spawnIconSp != null ? 16f : 8f);
            _fullPlayerDot = CreateMarker("PlayerDot", fullRawGo.transform, _guideHeadSp, Color.white, _guideHeadSp != null ? 18f : 10f);
            _fullBossDot = CreateMarker("BossDot", fullRawGo.transform, _bossHeadSp, Color.white, _bossHeadSp != null ? 20f : 12f);
            _fullPanel.SetActive(false);
        }

        private void RebuildFullMapLandmarkUI()
        {
            if (_fullDockContainer != null)
            {
                for (int i = _fullDockContainer.childCount - 1; i >= 0; i--)
                    Destroy(_fullDockContainer.GetChild(i).gameObject);
            }

            if (_fullMapOverlayParent != null)
            {
                for (int i = _fullMapOverlayParent.childCount - 1; i >= 0; i--)
                {
                    var child = _fullMapOverlayParent.GetChild(i);
                    if (child.name.StartsWith("LandmarkBadge_"))
                        Destroy(child.gameObject);
                }
            }

            foreach (var lm in _landmarks)
            {
                if (!lm.Available) continue;
                var captured = lm;

                if (_fullDockContainer != null)
                {
                    var btnGo = new GameObject("TpBtn_" + lm.Key, typeof(RectTransform), typeof(Image), typeof(Button));
                    btnGo.transform.SetParent(_fullDockContainer, false);
                    btnGo.GetComponent<Image>().color = new Color(0.16f, 0.23f, 0.38f, 0.95f);
                    btnGo.GetComponent<Button>().onClick.AddListener(() => TeleportPlayerToLandmark(captured));

                    var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
                    txtGo.transform.SetParent(btnGo.transform, false);
                    var txtRt = txtGo.GetComponent<RectTransform>();
                    txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
                    txtRt.offsetMin = Vector2.zero; txtRt.offsetMax = Vector2.zero;
                    var txt = txtGo.GetComponent<Text>();
                    txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    txt.fontSize = 11;
                    txt.fontStyle = FontStyle.Bold;
                    txt.color = lm.Color;
                    txt.alignment = TextAnchor.MiddleCenter;
                    txt.text = lm.DockLabel;
                    txt.raycastTarget = false;
                    lm.DockBtnGo = btnGo;
                }

                if (_fullMapOverlayParent != null && lm.Key != "Spawn")
                {
                    lm.BadgeRt = CreateMapLabelBadge("LandmarkBadge_" + lm.Key, _fullMapOverlayParent, lm.BadgeLabel, lm.Color, () => TeleportPlayerToLandmark(captured));
                }
            }
        }

        private sealed class FullMapClickReceiver : MonoBehaviour, IPointerClickHandler
        {
            public Action<PointerEventData> OnMapClick;
            public void OnPointerClick(PointerEventData eventData) => OnMapClick?.Invoke(eventData);
        }

        private void OnFullMapClicked(PointerEventData eventData)
        {
            if (!_fullOpen || _fullImage == null || _world == null || _player == null) return;
            if (eventData.button != PointerEventData.InputButton.Left && eventData.button != PointerEventData.InputButton.Right)
                return;

            var rt = _fullImage.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return;

            Rect rect = rt.rect;
            if (rect.width <= 1f || rect.height <= 1f) return;

            float nx = Mathf.Clamp01((local.x - rect.xMin) / rect.width);
            float ny = Mathf.Clamp01((local.y - rect.yMin) / rect.height);
            Rect uv = _fullImage.uvRect;
            float u = Mathf.Clamp01(uv.x + nx * uv.width);
            float v = Mathf.Clamp01(uv.y + ny * uv.height);

            int tx = Mathf.Clamp(Mathf.RoundToInt(u * (_world.Width - 1)), 10, _world.Width - 11);
            int ty = Mathf.Clamp(Mathf.RoundToInt((1f - v) * (_world.Height - 1)), 10, _world.Height - 11);

            if (!TryFindSafeLandingSpot(_world, tx, ty, 24, 24, false, out Vector2Int safe))
                safe = FindNearestOpenAirTile(_world, tx, ty, 24);

            _player.TeleportToTile(safe.x, safe.y);
            RevealAroundPlayer();
            CloseFullMap();
        }

        private static Vector2Int FindNearestOpenAirTile(WorldMap world, int tx, int ty, int radius)
        {
            for (int r = 0; r <= radius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int cx = tx + dx;
                        int cy = ty + dy;
                        if (cx < 6 || cx >= world.Width - 6 || cy < 6 || cy >= world.Height - 6) continue;
                        if (!TileRules.IsSolid(world, cx, cy) && !TileRules.IsSolid(world, cx, cy - 1) && !TileRules.IsSolid(world, cx, cy - 2))
                            return new Vector2Int(cx, cy);
                    }
                }
            }
            return new Vector2Int(tx, ty);
        }

        private void TeleportPlayerToLandmark(MapLandmark lm)
        {
            if (lm == null || !lm.Available || _player == null || _world == null) return;
            Vector2Int safe = lm.SafeGroundTile;
            // Re-validate in case the player mined or flooded the landmark after world load
            if (!IsSafeStandingSpot(_world, safe.x, safe.y))
                TryFindSafeLandingSpot(_world, safe.x, safe.y, 40, 24, false, out safe);

            _player.TeleportToTile(safe.x, safe.y);
            RevealAroundPlayer();
            ToggleFullMap();
        }

        private static void CreateFullMapActionBtn(string name, Transform parent, Vector2 anchoredPos, float width, string label, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(width, 24f);
            go.GetComponent<Image>().color = new Color(0.18f, 0.28f, 0.44f, 0.95f);
            go.GetComponent<Button>().onClick.AddListener(onClick);
            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero; txtRt.offsetMax = Vector2.zero;
            var txt = txtGo.GetComponent<Text>();
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 11;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.text = label;
            txt.raycastTarget = false;
        }

        private static RectTransform CreateMapLabelBadge(string name, Transform parent, string text, Color textColor, UnityEngine.Events.UnityAction onClick = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(Mathf.Max(74f, text.Length * 11f + 16f), 18f);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.09f, 0.16f, 0.88f);
            bg.raycastTarget = onClick != null;
            var btn = go.GetComponent<Button>();
            if (onClick != null) btn.onClick.AddListener(onClick);
            else btn.interactable = false;

            var tGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            tGo.transform.SetParent(go.transform, false);
            var tRt = tGo.GetComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = Vector2.zero;
            tRt.offsetMax = Vector2.zero;
            var txt = tGo.GetComponent<Text>();
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 11;
            txt.fontStyle = FontStyle.Bold;
            txt.color = textColor;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.text = text;
            txt.raycastTarget = false;
            return rt;
        }

        private static void CreateMiniZoomBtn(string name, Transform parent, Vector2 bottomRightOffset, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = bottomRightOffset;
            rt.sizeDelta = new Vector2(16f, 16f);
            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.01f); // invisible hitbox over the MiniMapFrame's built-in gold button ring
            go.GetComponent<Button>().onClick.AddListener(onClick);
        }

        private static RectTransform CreateMarker(string name, Transform parent, Sprite sp, Color col, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(size, size);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            if (sp != null)
            {
                img.sprite = sp;
                img.preserveAspect = true;
                img.color = Color.white;
            }
            else
            {
                img.color = col;
            }
            return rt;
        }

        private static bool ColorEquals(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        }
    }
}
