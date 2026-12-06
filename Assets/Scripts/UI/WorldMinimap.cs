using System;
using TerrariaMod.Core;
using TerrariaMod.Data;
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
    /// - Top-right minimap centered on player + Full-screen map toggle (M key or button)
    /// - Renders live markers for Player, Town NPCs, Active Boss, and Spawn Point.
    /// </summary>
    public partial class WorldMinimap : MonoBehaviour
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

        private GameObject _miniPanel;
        private RawImage _miniImage;

        private RectTransform _miniPlayerDot;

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

        private RectTransform _miniPanelRt;
        private float _revealTimer;
        private bool _dirtyTex;
        private bool _miniVisible = true;
        private float _miniZoomTiles = 88f;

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
            CloseFullMap();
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

        private void OnDisable() => CloseFullMap();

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

            BuildFullMapUI(canvasRoot, panelBg, accentColor);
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
