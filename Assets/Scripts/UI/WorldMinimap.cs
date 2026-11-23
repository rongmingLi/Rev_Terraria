using System;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;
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
        private RectTransform _fullShimmerBadge;
        private RectTransform _fullLeftOceanBadge;
        private RectTransform _fullRightOceanBadge;
        private Vector2 _shimmerTilePos;
        private Vector2 _leftOceanTilePos;
        private Vector2 _rightOceanTilePos;
        private Vector2 _nearestLakeTilePos;
        private bool _hasShimmerPos;
        private bool _hasOceanPos;
        private bool _hasNearestLake;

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
            _hasShimmerPos = false;
            _hasOceanPos = false;
            _hasNearestLake = false;
            if (_world == null) return;

            long shimSumX = 0, shimSumY = 0, shimCount = 0;
            int shimMinX = int.MaxValue;
            float bestLakeDist = float.MaxValue;
            int w = _world.Width, h = _world.Height;
            int oceanW = Mathf.Max(70, (int)(w * 0.065f));
            for (int x = 0; x < w; x += 2)
            {
                int col = x * h;
                for (int y = 0; y < h; y += 2)
                {
                    int idx = col + y;
                    if (_world.Liquid[idx] >= 32)
                    {
                        byte lt = _world.LiquidType[idx];
                        if (lt == 3)
                        {
                            shimSumX += x;
                            shimSumY += y;
                            shimCount++;
                            if (x < shimMinX) shimMinX = x;
                        }
                        else if (lt == 0 && x > oceanW + 10 && x < w - oceanW - 10 && y < _world.SurfaceLayer + 16)
                        {
                            float d = Mathf.Abs(x - _world.SpawnX);
                            if (d < bestLakeDist)
                            {
                                bestLakeDist = d;
                                _hasNearestLake = true;
                                _nearestLakeTilePos = new Vector2(x, y);
                            }
                        }
                    }
                }
            }
            if (shimCount > 0)
            {
                _hasShimmerPos = true;
                float cy = shimSumY / (float)shimCount;
                float cx = shimSumX / (float)shimCount;
                // Place teleport target cleanly near the left shoreline inside the dome so player lands beside Shimmer safely
                _shimmerTilePos = new Vector2(Mathf.Max(cx - 22f, shimMinX + 2f), cy - 6f);
            }

            if (w >= 600)
            {
                int waterLine = (int)(h * 0.28f) + 2;
                _hasOceanPos = true;
                _leftOceanTilePos = new Vector2(Mathf.Min(45f, w * 0.03f), waterLine - 2f);
                _rightOceanTilePos = new Vector2(Mathf.Max(w - 45f, w * 0.97f), waterLine - 2f);
            }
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
                    case TileID.Stone: return new Color32(118, 122, 130, 255);
                    case TileID.Ebonstone: return new Color32(84, 72, 112, 255);
                    case TileID.Crimstone: return new Color32(142, 52, 58, 255);
                    case TileID.Sand: return new Color32(218, 198, 118, 255);
                    case TileID.SnowBlock: return new Color32(212, 230, 240, 255);
                    case TileID.IceBlock: return new Color32(142, 206, 238, 255);
                    case TileID.Mud: return new Color32(106, 78, 72, 255);
                    case TileID.Ash: return new Color32(68, 62, 70, 255);
                    case TileID.Copper: return new Color32(196, 118, 68, 255);
                    case TileID.Iron: return new Color32(162, 140, 128, 255);
                    case TileID.Silver: return new Color32(192, 204, 214, 255);
                    case TileID.Gold: return new Color32(236, 198, 56, 255);
                    case TileID.Demonite: return new Color32(128, 98, 210, 255);
                    case TileID.Crimtane: return new Color32(210, 56, 72, 255);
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

            if (_world.GetWallType(tx, ty) > 0)
                return new Color32(68, 52, 44, 255);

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
                _fullStatsText.text = $"{_world.WorldName} ({_world.Width}×{_world.Height})  {modeStr} {pct:F1}%  (M开全图 / Tab切小地图 / Esc关闭)";
            }

            PlaceNormalizedDot(_fullPlayerDot, _player.Center.x, -_player.Center.y, visible: true);
            PlaceNormalizedDot(_fullSpawnDot, _world.SpawnX + 0.5f, _world.SpawnY, visible: true);
            PlaceNormalizedBadge(_fullShimmerBadge, _shimmerTilePos.x, _shimmerTilePos.y, new Vector2(0f, -18f), visible: _fullPreviewAll && _hasShimmerPos);
            PlaceNormalizedBadge(_fullLeftOceanBadge, _leftOceanTilePos.x, _leftOceanTilePos.y, new Vector2(0f, 18f), visible: _fullPreviewAll && _hasOceanPos);
            PlaceNormalizedBadge(_fullRightOceanBadge, _rightOceanTilePos.x, _rightOceanTilePos.y, new Vector2(0f, 18f), visible: _fullPreviewAll && _hasOceanPos);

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

            var fullRawGo = new GameObject("FullMapImg", typeof(RectTransform), typeof(RawImage), typeof(Button));
            fullRawGo.transform.SetParent(_fullPanel.transform, false);
            var frRt = fullRawGo.GetComponent<RectTransform>();
            frRt.anchorMin = Vector2.zero;
            frRt.anchorMax = Vector2.one;
            frRt.offsetMin = new Vector2(10f, 10f);
            frRt.offsetMax = new Vector2(-10f, -36f);
            _fullImage = fullRawGo.GetComponent<RawImage>();
            _fullImage.texture = _mapTex;
            fullRawGo.GetComponent<Button>().onClick.AddListener(ToggleFullMap);

            var titleGo = new GameObject("FullMapStats", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(_fullPanel.transform, false);
            var tRt = titleGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 1f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.pivot = new Vector2(0.5f, 1f);
            tRt.anchoredPosition = new Vector2(0f, -6f);
            tRt.sizeDelta = new Vector2(-16f, 24f);
            _fullStatsText = titleGo.GetComponent<Text>();
            _fullStatsText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _fullStatsText.fontSize = 13;
            _fullStatsText.color = accentColor;
            _fullStatsText.alignment = TextAnchor.MiddleCenter;

            CreateFullMapActionBtn("GotoLeftOceanBtn", _fullPanel.transform, new Vector2(-334f, -6f), 62f, "去左海洋", () => TeleportPlayerToLandmark(_leftOceanTilePos.x, _leftOceanTilePos.y - 4f));
            CreateFullMapActionBtn("GotoLakeBtn", _fullPanel.transform, new Vector2(-266f, -6f), 62f, "去近水池", () => { if (_hasNearestLake) TeleportPlayerToLandmark(_nearestLakeTilePos.x, _nearestLakeTilePos.y - 4f); });
            CreateFullMapActionBtn("GotoShimmerBtn", _fullPanel.transform, new Vector2(-196f, -6f), 66f, "去微光湖", () => TeleportPlayerToLandmark(_shimmerTilePos.x, _shimmerTilePos.y));
            CreateFullMapActionBtn("GotoRightOceanBtn", _fullPanel.transform, new Vector2(-124f, -6f), 62f, "去右海洋", () => TeleportPlayerToLandmark(_rightOceanTilePos.x, _rightOceanTilePos.y - 4f));

            var previewBtnGo = new GameObject("PreviewAllBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            previewBtnGo.transform.SetParent(_fullPanel.transform, false);
            var pbRt = previewBtnGo.GetComponent<RectTransform>();
            pbRt.anchorMin = new Vector2(1f, 1f);
            pbRt.anchorMax = new Vector2(1f, 1f);
            pbRt.pivot = new Vector2(1f, 1f);
            pbRt.anchoredPosition = new Vector2(-12f, -6f);
            pbRt.sizeDelta = new Vector2(106f, 24f);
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

            _fullSpawnDot = CreateMarker("SpawnDot", fullRawGo.transform, _spawnIconSp, Color.white, _spawnIconSp != null ? 16f : 8f);
            _fullPlayerDot = CreateMarker("PlayerDot", fullRawGo.transform, _guideHeadSp, Color.white, _guideHeadSp != null ? 18f : 10f);
            _fullBossDot = CreateMarker("BossDot", fullRawGo.transform, _bossHeadSp, Color.white, _bossHeadSp != null ? 20f : 12f);
            _fullShimmerBadge = CreateMapLabelBadge("ShimmerBadge", fullRawGo.transform, "▲ 以太微光湖", new Color(0.86f, 0.45f, 1f, 1f));
            _fullLeftOceanBadge = CreateMapLabelBadge("LeftOceanBadge", fullRawGo.transform, "▼ 左海洋", new Color(0.28f, 0.72f, 1f, 1f));
            _fullRightOceanBadge = CreateMapLabelBadge("RightOceanBadge", fullRawGo.transform, "▼ 右海洋", new Color(0.28f, 0.72f, 1f, 1f));
            _fullPanel.SetActive(false);
        }

        private void TeleportPlayerToLandmark(float tileX, float tileY)
        {
            if (_player == null || _world == null) return;
            int tx = Mathf.Clamp(Mathf.RoundToInt(tileX), 4, _world.Width - 5);
            int ty = Mathf.Clamp(Mathf.RoundToInt(tileY), 4, _world.Height - 6);
            while (ty > 4 && (TileRules.IsSolid(_world, tx, ty) || TileRules.IsSolid(_world, tx, ty - 1)))
                ty--;
            _player.transform.position = new Vector3(tx + 0.5f, -ty, -0.1f);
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

        private static RectTransform CreateMapLabelBadge(string name, Transform parent, string text, Color textColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(96f, 18f);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.14f, 0.86f);
            bg.raycastTarget = false;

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
