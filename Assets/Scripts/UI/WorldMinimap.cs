using TerrariaMod.Combat;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;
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

        private Texture2D _mapTex;
        private Color32[] _pixels;
        private bool[] _explored;
        private int _exploredCount;

        private GameObject _miniPanel;
        private RawImage _miniImage;
        private GameObject _fullPanel;
        private RawImage _fullImage;
        private Text _fullStatsText;

        private RectTransform _miniPlayerDot;
        private RectTransform _fullPlayerDot;
        private RectTransform _fullBossDot;
        private RectTransform _fullSpawnDot;

        private RectTransform _miniPanelRt;
        private float _revealTimer;
        private bool _dirtyTex;
        private bool _fullOpen;
        private bool _miniVisible = true;
        private float _miniZoomTiles = 88f;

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

        public void Initialize(WorldMap world, PlayerController2D player, Transform canvasRoot, Color panelBg, Color accentColor)
        {
            _world = world;
            _player = player;
            if (_world == null || canvasRoot == null) return;

            int total = _world.Width * _world.Height;
            _pixels = new Color32[total];
            _explored = new bool[total];
            _exploredCount = 0;

            Color32 fog = new Color32(10, 13, 20, 225);
            for (int i = 0; i < total; i++)
                _pixels[i] = fog;

            _mapTex = new Texture2D(_world.Width, _world.Height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _mapTex.SetPixels32(_pixels);
            _mapTex.Apply(false);

            BuildUI(canvasRoot, panelBg, accentColor);
            RevealAroundPlayer();
        }

        public void ToggleFullMap()
        {
            _fullOpen = !_fullOpen;
            if (_fullPanel != null)
                _fullPanel.SetActive(_fullOpen);
            if (_fullOpen)
                RefreshFullMarkers();
        }

        private void Update()
        {
            if (_world == null || _player == null || _mapTex == null) return;

            if (Input.GetKeyDown(KeyCode.N))
                ToggleFullMap();
            if (Input.GetKeyDown(KeyCode.M))
                ToggleMinimap();

            _revealTimer -= Time.deltaTime;
            if (_revealTimer <= 0f)
            {
                _revealTimer = 0.22f;
                RevealAroundPlayer();
            }

            UpdateMiniViewport();
            if (_fullOpen)
                RefreshFullMarkers();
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
                if (lt == 3) return new Color32(198, 128, 245, 255);// Shimmer
                return new Color32(42, 118, 214, 255);              // Water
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
                    default:
                        return new Color32(138, 138, 148, 255);
                }
            }

            if (_world.GetWallType(tx, ty) > 0)
                return new Color32(68, 52, 44, 255);

            return ty < _world.SurfaceLayer
                ? new Color32(92, 152, 232, 255)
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
                float pct = (_exploredCount * 100f) / Mathf.Max(1, _world.Width * _world.Height);
                _fullStatsText.text = $"{_world.WorldName}   已探索 {pct:F1}%   (按 N 键或点击关闭)";
            }

            PlaceNormalizedDot(_fullPlayerDot, _player.Center.x, -_player.Center.y, visible: true);
            PlaceNormalizedDot(_fullSpawnDot, _world.SpawnX + 0.5f, _world.SpawnY, visible: true);

            var boss = EnemyEntity.ActiveBoss;
            if (boss != null && boss.IsAlive)
                PlaceNormalizedDot(_fullBossDot, boss.Center.x, -boss.Center.y, visible: true);
            else if (_fullBossDot != null)
                _fullBossDot.gameObject.SetActive(false);
        }

        private void PlaceNormalizedDot(RectTransform dot, float tileX, float tileY, bool visible)
        {
            if (dot == null || _world == null) return;
            dot.gameObject.SetActive(visible);
            if (!visible) return;
            float nx = Mathf.Clamp01(tileX / _world.Width);
            float ny = Mathf.Clamp01(1f - (tileY / _world.Height));
            dot.anchorMin = new Vector2(nx, ny);
            dot.anchorMax = new Vector2(nx, ny);
            dot.anchoredPosition = Vector2.zero;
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

            var spawnIconSp = TerrariaResourceAndTooltipUI.LoadSpriteAsset(null, "UI_0x03e64688", "Assets/Sprites/UI/UI_0x03e64688.png");
            var guideHeadSp = TerrariaResourceAndTooltipUI.LoadSpriteAsset(null, "NPC_Head_1", "Assets/Sprites/MiniMap/NPC_Head_1.png");
            var bossHeadSp = TerrariaResourceAndTooltipUI.LoadSpriteAsset(null, "NPC_Head_Boss_0", "Assets/Sprites/MiniMap/NPC_Head_Boss_0.png");

            _miniPlayerDot = CreateMarker("PlayerDot", miniRawGo.transform, guideHeadSp, new Color(1f, 1f, 1f, 1f), guideHeadSp != null ? 14f : 7f);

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
            var frameSp = TerrariaResourceAndTooltipUI.LoadSpriteAsset(null, "MiniMapFrame", "Assets/Sprites/Standalone/MiniMapFrame.png");
            if (frameSp != null)
            {
                bgImg.sprite = frameSp;
                bgImg.color = Color.white;
            }
            else
            {
                bgImg.color = panelBg;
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
            var slicedChat = TerrariaResourceAndTooltipUI.LoadSlicedSpriteAsset(null, "Chat_Back", "Assets/Sprites/UI/Chat_Back.png", new Vector4(8f, 8f, 8f, 8f));
            if (slicedChat != null)
            {
                fullBgImg.sprite = slicedChat;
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

            _fullSpawnDot = CreateMarker("SpawnDot", fullRawGo.transform, spawnIconSp, Color.white, spawnIconSp != null ? 16f : 8f);
            _fullPlayerDot = CreateMarker("PlayerDot", fullRawGo.transform, guideHeadSp, Color.white, guideHeadSp != null ? 18f : 10f);
            _fullBossDot = CreateMarker("BossDot", fullRawGo.transform, bossHeadSp, Color.white, bossHeadSp != null ? 20f : 12f);
            _fullPanel.SetActive(false);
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
