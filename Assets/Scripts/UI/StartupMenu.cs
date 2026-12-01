using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.SaveIO;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public partial class StartupMenu : MonoBehaviour
    {
        private GameBootstrap _bootstrap;
        private SessionLibrary _library;
        private GameContentCatalog _catalog;
        private RectTransform _page;
        private Text _message;
        private Font _font;
        private string _playerPath;
        private PlayerSummary _selectedPlayer;
        private PlayerSaveData _draft;
        private InputField _name;
        private InputField _seed;
        private int _size = 1, _worldMode, _evil;
        private int _playerPage, _worldPage;
        private int _worldTab;
        private string _worldNameDraft = "";
        private string _seedTextDraft = "";
        private string _pendingDeletePath;
        private string _renameTargetPath;
        private bool _renameIsWorld;
        private bool _busy;
        private readonly object _progressLock = new object();
        private string _progressText;
        private float _progress;
        private StartupCharacterPreview _preview;

        private static readonly Color Panel = new Color(0.12f, 0.18f, 0.36f, 0.97f);
        private static readonly Color CardBg = new Color(0.17f, 0.25f, 0.47f, 0.96f);
        private static readonly Color CardBorder = new Color(0.06f, 0.09f, 0.20f, 1f);
        private static readonly Color Accent = new Color(1f, 0.82f, 0.34f);
        private static readonly Color GoldBorder = new Color(0.92f, 0.78f, 0.30f, 1f);
        private static readonly string[] PlayerModes = { "经典", "中核", "硬核", "旅行" };
        private static readonly string[] WorldModes = { "经典", "专家", "大师", "旅行" };
        private static readonly string[] WorldSizeNames = { "小世界", "中世界", "大世界" };
        private static readonly string[] RandomAdjectives = { "犹豫的", "不朽的", "愤怒的", "沉睡的", "担心的", "寂静的", "闪耀的", "遥远的" };
        private static readonly string[] RandomNouns = { "僵尸遗憾", "蜜蜂省", "山谷", "地洞监牢", "森林海湾", "微光之渊", "星辰高地", "红木林地" };
        private static readonly (string Label, string Seed)[] SecretSeeds =
        {
            ("常规", ""),
            ("蜜蜂", "not the bees"),
            ("醉酒", "05162020"),
            ("十周年", "celebrationmk10"),
            ("饥荒", "the constant"),
            ("陷阱", "no traps"),
            ("值得", "for the worthy"),
            ("颠倒", "don't dig up"),
            ("天顶", "get fixed boi"),
            ("空岛", "skyblock")
        };

        public void Initialize(GameBootstrap bootstrap, SessionLibrary library, GameContentCatalog catalog)
        {
            _bootstrap = bootstrap;
            _library = library;
            _catalog = catalog;
            _font = Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 20);
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem");
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>();
            }
            ShowHome();
        }

        private void Page(string title)
        {
            if (_preview != null) { _preview.gameObject.SetActive(false); Destroy(_preview.gameObject); _preview = null; }
            if (_page != null) { _page.gameObject.SetActive(false); Destroy(_page.gameObject); }
            _page = Rect("MenuPage", transform, 0, 0, 920, 620);
            var outer = _page.gameObject.AddComponent<UnityEngine.UI.Image>();
            outer.color = CardBorder;
            var inner = Rect("PanelBody", _page, 0, 0, 912, 612).gameObject.AddComponent<UnityEngine.UI.Image>();
            inner.color = Panel;
            inner.raycastTarget = false;
            Box(_page, "TitlePill", 0, 304, 340, 48, new Color(0.32f, 0.42f, 0.72f), CardBorder);
            Label(_page, title, 0, 304, 320, 42, 24, Color.white);
            _message = Label(_page, "", 0, -234, 820, 40, 16, new Color(1f, 0.78f, 0.62f));
        }

        private void ShowHome()
        {
            Page("Terraria");
            Button(_page, "单人游戏", 0, 95, 340, ShowPlayers);
            Button(_page, "开发测试 · Tutorial", 0, 20, 340, () => Run(() =>
            {
                _bootstrap.EnterTutorial();
                Destroy(gameObject);
            }));
            Button(_page, "退出游戏", 0, -55, 340, Application.Quit);
        }

        private void ShowPlayers()
        {
            Page("选择玩家");
            var players = _library.ListPlayers();
            int pages = Math.Max(1, (players.Count + 2) / 3);
            _playerPage = Math.Min(_playerPage, pages - 1);
            for (int i = 0; i < Math.Min(3, players.Count - _playerPage * 3); i++)
            {
                var entry = players[_playerPage * 3 + i];
                bool invalid = entry.Error != null;
                float cy = 148 - i * 136;
                bool fav = entry.Data?.Metadata?.IsFavorite == true;
                Box(_page, "PlayerCard_" + i, 0, cy, 836, 124, CardBg, fav ? GoldBorder : CardBorder);

                // Avatar frame
                byte[] cols = entry.Data?.AppearanceColors;
                Color hairCol = (cols != null && cols.Length >= 9)
                    ? new Color32(cols[0], cols[1], cols[2], 255)
                    : new Color(0.45f, 0.35f, 0.65f);
                Color shirtCol = (cols != null && cols.Length >= 12)
                    ? new Color32(cols[9], cols[10], cols[11], 255)
                    : new Color(0.55f, 0.30f, 0.35f);
                Box(_page, "AvatarBox_" + i, -348, cy, 84, 88, new Color(0.10f, 0.14f, 0.30f), CardBorder);
                Box(_page, "AvatarHair_" + i, -348, cy + 14, 34, 24, hairCol, CardBorder);
                Box(_page, "AvatarBody_" + i, -348, cy - 14, 38, 30, shirtCol, CardBorder);

                if (!invalid)
                {
                    var d = entry.Data;
                    var nameLbl = Label(_page, d.Name, -120, cy + 34, 340, 28, 20, Color.white);
                    nameLbl.alignment = TextAnchor.MiddleLeft;
                    var statsLbl = Label(_page, $"♥ {d.StatLifeMax}生命    ★ {d.StatManaMax}魔力", -120, cy + 4, 340, 24, 15, new Color(0.92f, 0.88f, 0.96f));
                    statsLbl.alignment = TextAnchor.MiddleLeft;
                    Label(_page, PlayerModes[Math.Min(3, (int)d.Difficulty)], 120, cy + 4, 100, 24, 15, d.Difficulty == 3 ? new Color(0.95f, 0.45f, 0.72f) : Color.white);
                    var span = TimeSpan.FromTicks(Math.Max(0, d.PlayTimeTicks));
                    Label(_page, $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}", 260, cy + 4, 120, 24, 15, new Color(0.80f, 0.85f, 0.96f));

                    SmallButton(_page, _pendingDeletePath == entry.Path ? "确认删" : "删", -268, cy - 34, 58, 36,
                        _pendingDeletePath == entry.Path ? new Color(0.65f, 0.18f, 0.20f) : CardBg, CardBorder, () =>
                        {
                            if (_pendingDeletePath == entry.Path) { _library.DeletePlayer(entry.Path); _pendingDeletePath = null; ShowPlayers(); }
                            else { _pendingDeletePath = entry.Path; ShowPlayers(); _message.text = $"再次点击「确认删」以删除角色 {d.Name}"; }
                        }, 13);
                    SmallButton(_page, fav ? "★" : "☆", -204, cy - 34, 48, 36, CardBg, CardBorder, () =>
                    {
                        _library.TogglePlayerFavorite(entry.Path); ShowPlayers();
                    }, 17, fav ? Accent : Color.white);
                    SmallButton(_page, "改名", -144, cy - 34, 60, 36, CardBg, CardBorder, () =>
                    {
                        _renameTargetPath = entry.Path; _renameIsWorld = false; ShowRenameModal(d.Name);
                    }, 14);
                    SmallButton(_page, "▶  开始游戏", 250, cy - 34, 240, 40, new Color(0.22f, 0.31f, 0.56f), GoldBorder, () =>
                    {
                        _pendingDeletePath = null;
                        _playerPath = entry.Path;
                        _selectedPlayer = d;
                        ShowWorlds();
                    }, 18);
                }
                else
                {
                    Label(_page, (entry.Data?.Name ?? Path.GetFileName(entry.Path)) + " · " + entry.Error, -40, cy + 12, 500, 32, 16, new Color(1f, 0.65f, 0.60f));
                    SmallButton(_page, "删", 280, cy - 30, 80, 36, new Color(0.55f, 0.18f, 0.20f), CardBorder, () =>
                    {
                        _library.DeletePlayer(entry.Path); ShowPlayers();
                    }, 15);
                }
            }
            if (players.Count == 0) _message.text = "创建一个角色，开始冒险";
            if (pages > 1) Pager(_playerPage, pages, delta => { _playerPage += delta; ShowPlayers(); });
            SmallButton(_page, "←  返回", -220, -276, 280, 44, CardBg, CardBorder, () => { _pendingDeletePath = null; ShowHome(); }, 18);
            SmallButton(_page, "+  新建", 220, -276, 280, 44, CardBg, CardBorder, () => { _pendingDeletePath = null; _draft = new PlayerSaveData(); ShowCharacter(); }, 18, new Color(0.65f, 0.96f, 0.52f));
        }

        private void ShowWorlds()
        {
            Page("选择世界");
            var worlds = _library.ListWorlds();
            int pages = Math.Max(1, (worlds.Count + 2) / 3);
            _worldPage = Math.Min(_worldPage, pages - 1);
            for (int i = 0; i < Math.Min(3, worlds.Count - _worldPage * 3); i++)
            {
                var entry = worlds[_worldPage * 3 + i];
                bool incompatible = entry.Error == null &&
                    !SessionLibrary.CanEnterWorld(_selectedPlayer.Difficulty, entry.Data.GameMode);
                float cy = 148 - i * 136;
                bool fav = entry.Data?.Metadata?.IsFavorite == true;
                Box(_page, "WorldCard_" + i, 0, cy, 836, 124, CardBg, fav ? GoldBorder : CardBorder);

                // World tree badge
                Color treeCol = entry.Data?.IsCrimson == true
                    ? new Color(0.75f, 0.25f, 0.24f)
                    : (entry.Data?.IsCrimson == false ? new Color(0.48f, 0.34f, 0.72f) : new Color(0.32f, 0.68f, 0.36f));
                Box(_page, "WorldTreeBox_" + i, -348, cy, 84, 88, new Color(0.10f, 0.14f, 0.30f), CardBorder);
                Box(_page, "WorldTreeCrown_" + i, -348, cy + 12, 42, 36, treeCol, CardBorder);
                Box(_page, "WorldTreeTrunk_" + i, -348, cy - 18, 12, 26, new Color(0.45f, 0.30f, 0.18f), CardBorder);

                if (entry.Error == null)
                {
                    var d = entry.Data;
                    var nameLbl = Label(_page, d.WorldName, -120, cy + 34, 380, 28, 20, Color.white);
                    nameLbl.alignment = TextAnchor.MiddleLeft;
                    int sizeIdx = d.MaxTilesX >= 8000 ? 2 : (d.MaxTilesX >= 6000 ? 1 : 0);
                    string created = File.GetCreationTime(entry.Path).ToString("yyyy/MM/dd");
                    Label(_page, WorldModes[Math.Clamp(d.GameMode, 0, 3)], -230, cy + 4, 110, 24, 15, d.GameMode == 3 ? new Color(0.95f, 0.45f, 0.72f) : Color.white);
                    Label(_page, WorldSizeNames[sizeIdx], -60, cy + 4, 120, 24, 15, Color.white);
                    Label(_page, "已创建：" + created, 190, cy + 4, 220, 24, 14, new Color(0.80f, 0.85f, 0.96f));

                    SmallButton(_page, _pendingDeletePath == entry.Path ? "确认删" : "删", -268, cy - 34, 58, 36,
                        _pendingDeletePath == entry.Path ? new Color(0.65f, 0.18f, 0.20f) : CardBg, CardBorder, () =>
                        {
                            if (_pendingDeletePath == entry.Path) { _library.DeleteWorld(entry.Path); _pendingDeletePath = null; ShowWorlds(); }
                            else { _pendingDeletePath = entry.Path; ShowWorlds(); _message.text = $"再次点击「确认删」以删除世界 {d.WorldName}"; }
                        }, 13);
                    SmallButton(_page, fav ? "★" : "☆", -204, cy - 34, 48, 36, CardBg, CardBorder, () =>
                    {
                        _library.ToggleWorldFavorite(entry.Path); ShowWorlds();
                    }, 17, fav ? Accent : Color.white);
                    SmallButton(_page, "改名", -144, cy - 34, 60, 36, CardBg, CardBorder, () =>
                    {
                        _renameTargetPath = entry.Path; _renameIsWorld = true; ShowRenameModal(d.WorldName);
                    }, 14);
                    SmallButton(_page, "种子", -76, cy - 34, 60, 36, CardBg, CardBorder, () =>
                    {
                        GUIUtility.systemCopyBuffer = d.SeedText ?? "";
                        _message.text = $"已复制种子：{d.SeedText}";
                    }, 14);

                    var playBtn = SmallButton(_page, incompatible ? "难度不符" : "▶  开始游戏", 250, cy - 34, 240, 40,
                        incompatible ? new Color(0.20f, 0.22f, 0.30f) : new Color(0.22f, 0.31f, 0.56f),
                        incompatible ? CardBorder : GoldBorder, () =>
                        {
                            if (incompatible) return;
                            _pendingDeletePath = null;
                            Run(() => { _bootstrap.EnterSession(_playerPath, entry.Path); Destroy(gameObject); });
                        }, 18, incompatible ? new Color(0.6f, 0.6f, 0.65f) : Color.white);
                    playBtn.interactable = !incompatible;
                }
                else
                {
                    Label(_page, Path.GetFileName(entry.Path) + " · " + entry.Error, -40, cy + 12, 500, 32, 16, new Color(1f, 0.65f, 0.60f));
                    SmallButton(_page, "删", 280, cy - 30, 80, 36, new Color(0.55f, 0.18f, 0.20f), CardBorder, () =>
                    {
                        _library.DeleteWorld(entry.Path); ShowWorlds();
                    }, 15);
                }
            }
            if (worlds.Count == 0) _message.text = "创建一个世界，开始探索";
            if (pages > 1) Pager(_worldPage, pages, delta => { _worldPage += delta; ShowWorlds(); });
            SmallButton(_page, "←  返回", -220, -276, 280, 44, CardBg, CardBorder, () => { _pendingDeletePath = null; ShowPlayers(); }, 18);
            SmallButton(_page, "+  新建", 220, -276, 280, 44, CardBg, CardBorder, () =>
            {
                _pendingDeletePath = null;
                _worldMode = _selectedPlayer.Difficulty == 3 ? 3 : 0;
                _worldTab = 0;
                _worldNameDraft = GenerateRandomWorldName();
                _seedTextDraft = "";
                ShowWorldCreation();
            }, 18, new Color(0.65f, 0.96f, 0.52f));
        }

        private string GenerateRandomWorldName() =>
            RandomAdjectives[UnityEngine.Random.Range(0, RandomAdjectives.Length)] +
            RandomNouns[UnityEngine.Random.Range(0, RandomNouns.Length)];

        private void ShowRenameModal(string currentName)
        {
            Page(_renameIsWorld ? "重命名世界" : "重命名玩家");
            var input = Field(_page, "新名称", currentName ?? "", 40, 80, 460);
            input.characterLimit = 20;
            SmallButton(_page, "取消", -160, -120, 220, 44, CardBg, CardBorder, () =>
            {
                if (_renameIsWorld) ShowWorlds(); else ShowPlayers();
            }, 18);
            SmallButton(_page, "确定", 160, -120, 220, 44, new Color(0.22f, 0.31f, 0.56f), GoldBorder, () => Run(() =>
            {
                if (_renameIsWorld) { _library.RenameWorld(_renameTargetPath, input.text); ShowWorlds(); }
                else { _library.RenamePlayer(_renameTargetPath, input.text); ShowPlayers(); }
            }), 18);
        }

        private void ShowWorldCreation()
        {
            Page("新世界");
            TabButton(_page, "≡  通用", _worldTab == 0, -125, 224, 240, () => { SyncCreationDraft(); _worldTab = 0; ShowWorldCreation(); });
            TabButton(_page, "🌱  种子", _worldTab == 1, 125, 224, 240, () => { SyncCreationDraft(); _worldTab = 1; ShowWorldCreation(); });

            if (_worldTab == 0)
            {
                // Left preview thumbnail
                Color skyCol = _worldMode == 3 ? new Color(0.55f, 0.78f, 0.98f) : new Color(0.45f, 0.68f, 0.92f);
                Color groundCol = _evil == 1 ? new Color(0.42f, 0.30f, 0.58f) : (_evil == 2 ? new Color(0.68f, 0.25f, 0.25f) : new Color(0.32f, 0.64f, 0.34f));
                Box(_page, "WorldPreviewFrame", -300, 82, 184, 184, skyCol, GoldBorder);
                Box(_page, "WorldPreviewGround", -300, 32, 176, 80, groundCol, CardBorder);
                Label(_page, _size == 0 ? "小" : (_size == 1 ? "中" : "大"), -300, 126, 160, 32, 22, Color.white);

                // Right options (zero overlap with preview frame)
                Choice(_page, "大小：", new[] { "小 · 4200×1200", "中 · 6400×1800", "大 · 8400×2400" }, _size, 146, v => { _size = v; ShowWorldCreation(); }, -146, 92, 150, 480);
                bool journeyPlayer = _selectedPlayer?.Difficulty == 3;
                string[] modes = journeyPlayer ? new[] { "旅行" } : new[] { "经典", "专家", "大师" };
                Choice(_page, "难度：", modes, _worldMode == 3 ? 0 : _worldMode, 82, v => { _worldMode = journeyPlayer ? 3 : v; ShowWorldCreation(); }, -146, 92, 150, 480);
                Choice(_page, "邪恶：", new[] { "随机", "腐化", "猩红" }, _evil, 18, v => { _evil = v; ShowWorldCreation(); }, -146, 92, 150, 480);

                Box(_page, "NameRowBox", 0, -90, 760, 56, CardBg, GoldBorder);
                _name = Field(_page, "名字：", _worldNameDraft, -90, 120, 480);
                _name.onValueChanged.AddListener(v => _worldNameDraft = v);
                _seed = null;
                Label(_page, "给你的世界起个名字吧！如有需要，您随时可以更改它！", 0, -172, 760, 32, 16, new Color(0.88f, 0.92f, 1f));
            }
            else
            {
                for (int i = 0; i < SecretSeeds.Length; i++)
                {
                    int col = i % 5;
                    int row = i / 5;
                    float sx = -260 + col * 130;
                    float sy = 132 - row * 92;
                    var item = SecretSeeds[i];
                    bool selected = string.Equals((_seedTextDraft ?? "").Trim(), item.Seed, StringComparison.OrdinalIgnoreCase);
                    SmallButton(_page, item.Label, sx, sy, 114, 78,
                        selected ? new Color(0.28f, 0.40f, 0.72f) : CardBg,
                        selected ? GoldBorder : CardBorder, () =>
                        {
                            _seedTextDraft = item.Seed;
                            ShowWorldCreation();
                        }, 16, selected ? Accent : Color.white);
                }

                Box(_page, "SeedRowBox", 0, -90, 760, 56, CardBg, GoldBorder);
                _seed = Field(_page, "种子：", _seedTextDraft, -90, 120, 480);
                _seed.onValueChanged.AddListener(v => _seedTextDraft = v);
                _name = null;
                Label(_page, "定义了世界具体形状和特征的DNA标记（留空则随机生成）。", 0, -172, 760, 32, 16, new Color(0.88f, 0.92f, 1f));
            }

            SmallButton(_page, "←  返回", -260, -276, 220, 44, CardBg, CardBorder, ShowWorlds, 18);
            SmallButton(_page, "🎲  随机化", 0, -276, 220, 44, CardBg, CardBorder, () =>
            {
                if (_worldTab == 0) _worldNameDraft = GenerateRandomWorldName();
                else _seedTextDraft = UnityEngine.Random.Range(100000, 999999999).ToString();
                ShowWorldCreation();
            }, 18);
            SmallButton(_page, "+  创建", 260, -276, 220, 44, CardBg, CardBorder, () => Run(() =>
            {
                SyncCreationDraft();
                string worldName = SessionLibrary.ValidateName(string.IsNullOrWhiteSpace(_worldNameDraft) ? GenerateRandomWorldName() : _worldNameDraft);
                var config = new WorldGenConfig
                {
                    WorldName = worldName,
                    SeedText = _seedTextDraft ?? "",
                    Size = (WorldSizePreset)(_size + 1),
                    GameMode = _worldMode,
                    Evil = (WorldEvilOption)_evil
                };
                StartCoroutine(Generate(config));
            }), 18, new Color(0.65f, 0.96f, 0.52f));
        }

        private void SyncCreationDraft()
        {
            if (_name != null) _worldNameDraft = _name.text;
            if (_seed != null) _seedTextDraft = _seed.text;
        }

        private static readonly string[] LoadingTips =
        {
            "可以收割蛛网并将其变成丝绸。你可以用丝绸来制作床、沙发等等！",
            "在地下深处可以找到生命水晶，使用它可以永久提升你的最大生命值。",
            "按 M 键可打开全屏地图，右上角按钮可切换探索迷雾与全图预览。",
            "在丛林一侧的地下边缘可以找到神秘的以太微光湖，投入物品可触发转化！",
            "地牢位于世界一侧的海滩附近，夜晚与老人交谈前切勿贸然深入地下。"
        };

        private static string LocalizeStageName(string stage)
        {
            if (string.IsNullOrEmpty(stage)) return "正在准备生成世界";
            if (stage.Contains("Terrain") || stage.Contains("Sand") || stage.Contains("Dunes")) return "正在生成地形与地表";
            if (stage.Contains("Cave") || stage.Contains("Tunnel") || stage.Contains("Hole")) return "正在雕刻地下洞穴";
            if (stage.Contains("Ice") || stage.Contains("Snow") || stage.Contains("Slush")) return "正在生成雪原生态";
            if (stage.Contains("Jungle") || stage.Contains("Temple") || stage.Contains("Hive") || stage.Contains("Larva")) return "正在生成丛林与神庙";
            if (stage.Contains("Desert") || stage.Contains("Oasis") || stage.Contains("Pyramid")) return "正在生成沙漠与金字塔";
            if (stage.Contains("Dungeon")) return "正在生成地牢";
            if (stage.Contains("Underworld") || stage.Contains("Hell")) return "正在生成地狱";
            if (stage.Contains("Shimmer")) return "正在生成以太微光";
            if (stage.Contains("Liquid") || stage.Contains("Lake") || stage.Contains("Beach") || stage.Contains("Water")) return "正在设置液体";
            if (stage.Contains("Chest") || stage.Contains("House") || stage.Contains("Island") || stage.Contains("Shrine") || stage.Contains("Pot")) return "正在生成建筑物";
            if (stage.Contains("Tree") || stage.Contains("Grass") || stage.Contains("Flower") || stage.Contains("Vine") || stage.Contains("Plant") || stage.Contains("Herb")) return "正在种植植被";
            if (stage.Contains("Cleanup") || stage.Contains("Smooth")) return "正在清理并平滑世界";
            if (stage == "世界生成完成") return "世界生成完成";
            return "正在生成世界 · " + stage;
        }

        private IEnumerator Generate(WorldGenConfig config)
        {
            _busy = true;
            Page("正在创建世界");
            var stageTitle = Label(_page, "正在准备生成世界", 0, 96, 820, 48, 30, Color.white);
            // Dual Terraria-style progress bar (top = overall progress, bottom = sub-stage bar)
            Box(_page, "ProgressFrame", 0, 8, 720, 56, new Color(0.08f, 0.11f, 0.22f), GoldBorder);
            var mainFill = Rect("MainFill", _page, -352, 18, 0, 24).gameObject.AddComponent<UnityEngine.UI.Image>();
            mainFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            mainFill.color = new Color(0.36f, 0.45f, 0.88f);
            var subFill = Rect("SubFill", _page, -352, -4, 0, 10).gameObject.AddComponent<UnityEngine.UI.Image>();
            subFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            subFill.color = new Color(0.38f, 0.78f, 0.88f);
            var pctLabel = Label(_page, "0%", 0, -44, 240, 28, 17, Accent);
            Label(_page, LoadingTips[UnityEngine.Random.Range(0, LoadingTips.Length)], 0, -148, 800, 64, 18, new Color(0.92f, 0.94f, 1f));
            _message.text = "";

            var group = _page.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            float subPulse = 0f;
            var task = Task.Run(() =>
            {
                var world = WorldGenerator.Generate(config, (stage, value) =>
                {
                    lock (_progressLock) { _progressText = stage; _progress = value; }
                });
                return _library.SaveNewWorld(world);
            });
            while (!task.IsCompleted)
            {
                string st;
                float prog;
                lock (_progressLock) { st = _progressText; prog = _progress; }
                stageTitle.text = LocalizeStageName(st);
                pctLabel.text = $"{prog:P0}";
                mainFill.rectTransform.sizeDelta = new Vector2(704f * Mathf.Clamp01(prog), 24f);
                subPulse = (subPulse + Time.unscaledDeltaTime * 0.65f) % 1f;
                subFill.rectTransform.sizeDelta = new Vector2(704f * subPulse, 10f);
                yield return null;
            }
            _busy = false;
            if (task.IsFaulted)
            {
                ShowWorldCreation();
                _message.text = "创建失败：" + task.Exception.GetBaseException().Message;
            }
            else ShowWorlds();
        }

        private void Run(Action action)
        {
            if (_busy) return;
            try { action(); }
            catch (Exception e) { _message.text = e.Message; Debug.LogException(e); }
        }

        private void Pager(int current, int total, Action<int> change)
        {
            if (total <= 1) return;
            Button(_page, "上一页", -240, -170, 160, () => { if (current > 0) change(-1); });
            Label(_page, $"{current + 1} / {total}", 0, -170, 180, 40, 18, Color.white);
            Button(_page, "下一页", 240, -170, 160, () => { if (current + 1 < total) change(1); });
        }
    }
}
