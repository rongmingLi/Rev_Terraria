using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public enum TownNpcKind
    {
        Guide,
        Merchant
    }

    public struct ShopEntry
    {
        public int ItemId;
        public long PriceCopper;
    }

    /// <summary>
    /// Town NPC entity (Guide &amp; Merchant) with vanilla town AI:
    /// - Daytime wandering near spawn/home, cliff/wall avoidance, 1-tile auto-step
    /// - Nighttime homing into assigned valid house (via WorldRoomChecker)
    /// - Interactive dialogue tips, housing assignment, and shop inventory.
    /// </summary>
    public partial class TownNpcEntity : MonoBehaviour
    {
        public static readonly List<TownNpcEntity> ActiveTownNpcs = new List<TownNpcEntity>();

        private static readonly string[] GuideNames = { "安德鲁", "杰克", "斯科特", "布莱恩", "康纳", "卢克", "马修" };
        private static readonly string[] MerchantNames = { "阿瑟", "弗兰克", "乔治", "哈罗德", "霍华德", "沃尔特" };
        private static readonly string[] NurseNames = { "阿比盖尔", "凯特琳", "克莱尔", "艾米丽", "汉娜", "莫莉" };
        private static readonly string[] DemolitionistNames = { "巴兹", "吉姆利", "多林", "奥因", "巴林", "杜林" };
        private static readonly string[] ArmsDealerNames = { "安德烈", "丹特", "多米尼克", "达柳斯", "布里姆" };
        private static readonly string[] DryadNames = { "阿莱西亚", "塞莱斯特", "菲娜", "席尔瓦", "塔莉娅" };
        private static readonly string[] GoblinNames = { "克努特", "尼兹", "佩尔特", "萨格", "廷克斯" };
        private static readonly string[] MechanicNames = { "艾米", "凯拉", "南希", "金杰", "塔拉" };
        private static readonly string[] AnglerNames = { "内森", "萨米", "吉米", "比利", "提米" };
        private static readonly string[] DyeTraderNames = { "阿齐兹", "哈桑", "阿米尔", "赛义德" };
        private static readonly string[] PainterNames = { "达芬奇", "马可", "卡洛斯", "布鲁诺" };
        private static readonly string[] ZoologistNames = { "莉莉丝", "奥利维亚", "贝卡", "罗宾" };

        private static readonly string[] GuideTips =
        {
            "你好！我是向导。你可以用铜斧砍伐树木获得木材，再用工作台合成木平台、木门与火把。",
            "想要让我搬进你的房子？房子需要至少 60 格内部空间、完全封闭、铺满背景墙，并放置火把、工作台（或桌子）、椅子与木门。",
            "天黑之后僵尸和恶魔眼会出没，记得回到有门和背景墙的屋子里躲避！",
            "把铁矿石和石块带到熔炉旁可以炼成铁锭，再做成铁砧就能打造铁剑和铁镐了。",
            "按 Ctrl 可以开启智能光标（黄框吸附），右键点击门或箱子即可交互，按 E 可射出抓钩。"
        };

        private static readonly string[] MerchantTips =
        {
            "欢迎光临！只要你的钱袋够鼓，我这里有矿工头盔、猪猪存钱罐、火把和各种补给品。",
            "在地下挖矿别忘了多带火把和弱效治疗药水，按 H 键就能快速回血。",
            "你身上有至少 50 银币时我就会慕名而来，点击下方的「打开商店」看看吧！"
        };

        public static readonly ShopEntry[] MerchantStock =
        {
            new ShopEntry { ItemId = ItemID.MiningHelmet, PriceCopper = 40000 },
            new ShopEntry { ItemId = ItemID.PiggyBank, PriceCopper = 10000 },
            new ShopEntry { ItemId = ItemID.IronAnvil, PriceCopper = 5000 },
            new ShopEntry { ItemId = ItemID.BugNet, PriceCopper = 2500 },
            new ShopEntry { ItemId = ItemID.CopperPickaxe, PriceCopper = 500 },
            new ShopEntry { ItemId = ItemID.CopperAxe, PriceCopper = 400 },
            new ShopEntry { ItemId = ItemID.LesserHealingPotion, PriceCopper = 300 },
            new ShopEntry { ItemId = ItemID.LesserManaPotion, PriceCopper = 100 },
            new ShopEntry { ItemId = ItemID.Torch, PriceCopper = 50 },
            new ShopEntry { ItemId = ItemID.Shuriken, PriceCopper = 15 },
            new ShopEntry { ItemId = ItemID.Rope, PriceCopper = 10 },
            new ShopEntry { ItemId = ItemID.Glowstick, PriceCopper = 10 },
            new ShopEntry { ItemId = ItemID.WoodenArrow, PriceCopper = 5 },
        };

        public const float HalfWidth = 0.625f;
        public const float Height = 2.625f;

        private WorldMap _world;
        private GameContentCatalog _catalog;
        private Vector2 _velocity;
        private bool _isGrounded;
        private int _facing = 1;
        private float _aiTimer;
        private int _moveDir;
        private float _walkAnimTime;
        private int _tipIndex;

        private Transform _visualRoot;
        private Transform _bobRoot;
        private SpriteRenderer _vanillaSheetSr;
        private readonly List<Sprite> _vanillaFrames = new List<Sprite>();
        private SpriteRenderer _headSr, _eyeWhiteSr, _eyeIrisSr, _hairSr;
        private SpriteRenderer _torsoSr, _underTorsoSr, _legsSr, _shoesSr;
        private SpriteRenderer _frontArmSr, _frontSleeveSr, _frontHandSr, _backSleeveSr, _backHandSr;

        private readonly List<Sprite> _headFrames = new List<Sprite>();
        private readonly RuntimeSpriteCache _runtimeSprites = new RuntimeSpriteCache();
        private readonly List<Sprite> _eyeWhiteFrames = new List<Sprite>();
        private readonly List<Sprite> _eyeIrisFrames = new List<Sprite>();
        private readonly List<Sprite> _legFrames = new List<Sprite>();
        private readonly List<Sprite> _shoeFrames = new List<Sprite>();
        private Sprite[,] _frontArmGrid, _frontSleeveGrid, _frontHandGrid, _backSleeveGrid, _backHandGrid;

        public TownNpcKind Kind { get; private set; } = TownNpcKind.Guide;
        public int NpcId { get; private set; } = NPCID.Guide;
        public string RoleTitle
        {
            get
            {
                if (GameDataRegistry.IsInitialized)
                {
                    var def = GameDataRegistry.NPCs.GetById(NpcId);
                    if (def != null && !string.IsNullOrEmpty(def.nameZh))
                        return def.nameZh;
                }
                return Kind == TownNpcKind.Merchant ? "商人" : "向导";
            }
        }
        public bool HasShop => GameDataRegistry.IsInitialized
            ? GameDataRegistry.GetShopForNpc(NpcId) != null
            : Kind == TownNpcKind.Merchant;
        public bool CanReforge => NpcId == NPCID.GoblinTinkerer;
        public bool CanHeal => NpcId == NPCID.Nurse;
        public bool CanQueryRecipes => NpcId == NPCID.Guide;
        public bool CanAnglerQuest => NpcId == NPCID.Angler;
        public bool IsDungeonEncounterNpc => NpcId is NPCID.OldMan or NPCID.BoundMechanic;
        public bool CanBreakDungeonCurse => NpcId == NPCID.OldMan && _world?.DayTime == false;
        public string NpcName { get; private set; }
        public bool HasHome { get; private set; }
        public int HomeX { get; private set; }
        public int HomeY { get; private set; }
        public Vector2 Center => new Vector2(transform.position.x, transform.position.y + Height * 0.5f);

        public static int GetHeadIconIndex(int npcId)
        {
            switch (npcId)
            {
                case NPCID.Guide: return 1;
                case NPCID.Merchant: return 2;
                case NPCID.Nurse: return 3;
                case NPCID.Demolitionist: return 4;
                case NPCID.Dryad: return 5;
                case NPCID.ArmsDealer: return 6;
                case NPCID.Clothier: return 7;
                case NPCID.Mechanic: return 8;
                case NPCID.GoblinTinkerer: return 9;
                case NPCID.Wizard: return 10;
                case NPCID.DyeTrader: return 14;
                case NPCID.Painter: return 17;
                case NPCID.Angler: return 22;
                case NPCID.BestiaryGirl: return 26;
                default: return 1;
            }
        }

        private void OnEnable()
        {
            if (!ActiveTownNpcs.Contains(this))
                ActiveTownNpcs.Add(this);
        }

        private void OnDisable()
        {
            ActiveTownNpcs.Remove(this);
        }

        private void OnDestroy()
        {
            _runtimeSprites.Dispose();
        }

        public void Initialize(WorldMap world, GameContentCatalog catalog, TownNpcKind kind = TownNpcKind.Guide, int spawnOffsetX = 4)
        {
            int id = kind == TownNpcKind.Merchant ? NPCID.Merchant : NPCID.Guide;
            InitializeByNpcId(world, catalog, id, spawnOffsetX);
        }

        public void InitializeByNpcId(WorldMap world, GameContentCatalog catalog, int npcId, int spawnOffsetX = 4)
        {
            _world = world;
            _catalog = catalog;
            NpcId = npcId > 0 ? npcId : NPCID.Guide;
            Kind = NpcId == NPCID.Merchant ? TownNpcKind.Merchant : TownNpcKind.Guide;
            var pool = PickNamePool(NpcId);
            NpcName = IsDungeonEncounterNpc ? RoleTitle : pool[Random.Range(0, pool.Length)];
            _aiTimer = Random.Range(1f, 3f);
            _moveDir = Random.value < 0.5f ? -1 : 1;

            _townLife = GameDataRegistry.IsInitialized ? GameDataRegistry.NPCs.GetById(NpcId)?.lifeMax ?? 250 : 250;
            _townLavaHitAfter = _townFireUntil = _townFireTickAfter = 0f;
            if (IsShimmered)
            {
                foreach (var renderer in _visualRoot.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    Color color = renderer.color;
                    renderer.color = new Color(color.r / TownShimmerTint.r, color.g / TownShimmerTint.g, color.b / TownShimmerTint.b, color.a);
                }
                IsShimmered = false;
            }
            BuildVisuals();
            if (_world.ShimmeredTownNpcIds.Contains(NpcId)) ApplyTownShimmerAppearance();
            PlaceNearSpawn(spawnOffsetX);
        }

        private static string[] PickNamePool(int npcId)
        {
            switch (npcId)
            {
                case NPCID.Merchant: return MerchantNames;
                case NPCID.Nurse: return NurseNames;
                case NPCID.Demolitionist: return DemolitionistNames;
                case NPCID.ArmsDealer: return ArmsDealerNames;
                case NPCID.Dryad: return DryadNames;
                case NPCID.GoblinTinkerer: return GoblinNames;
                case NPCID.Mechanic: return MechanicNames;
                case NPCID.Angler: return AnglerNames;
                case NPCID.DyeTrader: return DyeTraderNames;
                case NPCID.Painter: return PainterNames;
                case NPCID.BestiaryGirl: return ZoologistNames;
                default: return GuideNames;
            }
        }

        public TownNpcHappinessReport GetHappinessReport()
        {
            return TownNpcHappiness.Evaluate(_world, this);
        }

        public static bool CanOffer(ShopItemDefinition item, InventoryModel inventory, SceneMetrics biome, WorldMap world, bool bloodMoon)
        {
            if (item == null || (item.requiredItem > 0 && (inventory == null || !inventory.HasItemInInventory(item.requiredItem))))
                return false;
            switch (item.condition)
            {
                case null:
                case "": return true;
                case "Night": return world != null && !world.DayTime;
                case "BloodMoon": return bloodMoon;
                case "Snow": return biome != null && biome.ZoneSnow;
                case "NotTheBeesOutsideRemix": return world != null && world.NotTheBeesWorld && !world.RemixWorld;
                case "JungleOrAnniversaryNotTheBees": return (biome != null && biome.ZoneJungle) ||
                    (world != null && world.TenthAnniversaryWorld && world.NotTheBeesWorld && !world.RemixWorld);
                case "Hardmode": return world?.HardMode == true;
                case "SkeletronDefeated": return TownNpcManager.DownedSkeletron;
                case "EvilBossOrSkeletronOrHardmode": return TownNpcManager.DownedEvilBoss || TownNpcManager.DownedSkeletron || world?.HardMode == true;
                default: return false;
            }
        }

        public static List<ShopEntry> GetListedStock(ShopDefinition shop, InventoryModel inventory,
            SceneMetrics biome, WorldMap world, bool bloodMoon, float priceMultiplier)
        {
            var list = new List<ShopEntry>();
            if (shop?.items == null) return list;
            foreach (var item in shop.items)
            {
                if (!CanOffer(item, inventory, biome, world, bloodMoon)) continue;
                long basePrice = System.Math.Max(1L, item.price);
                long price = System.Math.Max(1L, (long)System.Math.Round(basePrice * priceMultiplier));
                list.Add(new ShopEntry { ItemId = item.itemId, PriceCopper = price });
            }
            return list;
        }

        public List<ShopEntry> GetShopStock(InventoryModel inventory = null, SceneMetrics biome = null)
        {
            var happy = GetHappinessReport();
            float mult = happy.PriceMultiplier;
            var shop = GameDataRegistry.IsInitialized ? GameDataRegistry.GetShopForNpc(NpcId) : null;
            var list = GetListedStock(shop, inventory, biome, _world,
                WorldEventManager.Instance != null && WorldEventManager.Instance.IsBloodMoon, mult);
            if (!GameDataRegistry.IsInitialized && Kind == TownNpcKind.Merchant)
            {
                for (int i = 0; i < MerchantStock.Length; i++)
                {
                    var s = MerchantStock[i];
                    long adjPrice = System.Math.Max(1L, (long)System.Math.Round(s.PriceCopper * mult));
                    list.Add(new ShopEntry { ItemId = s.ItemId, PriceCopper = adjPrice });
                }
            }

            if (happy.PylonItemId > 0 && HasShop)
            {
                bool alreadyHas = false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].ItemId == happy.PylonItemId) { alreadyHas = true; break; }
                }
                if (!alreadyHas)
                {
                    long pylonPrice = System.Math.Max(1L, (long)System.Math.Round(100000L * mult));
                    list.Add(new ShopEntry { ItemId = happy.PylonItemId, PriceCopper = pylonPrice });
                }
            }
            return list;
        }

        public void AssignHome(int homeX, int homeY)
        {
            HasHome = true;
            HomeX = homeX;
            HomeY = homeY;
        }

        public string NextDialogueTip()
        {
            if (NpcId == NPCID.OldMan)
                return _world.DayTime ? "天黑之后再来找我。" : "诅咒困住了我。你准备好迎战了吗？";
            if (NpcId == NPCID.BoundMechanic)
                return "你能帮我解开绳子吗？";
            if (NpcId == NPCID.GoblinTinkerer)
                return "你好！我是哥布林工匠。点击下方「重铸工坊」可以把武器或饰品放入重铸槽刷新词缀，商店里还有工匠作坊和火箭靴！";
            if (NpcId == NPCID.Nurse)
                return "受伤了就来找我吧！点击「治疗回满」我可以立刻帮你恢复全部生命并清除所有负面状态。";
            if (NpcId == NPCID.Angler)
                return TownNpcManager.GetAnglerQuestStatusText(null);
            if (NpcId == NPCID.Dryad)
                return BuildDryadStatusQuote();
            if (NpcId == NPCID.Demolitionist)
                return "需要爆破开路？我这里有手榴弹、炸弹、粘性炸弹和雷管，小心别炸到自己！";
            if (NpcId == NPCID.ArmsDealer)
                return "火器与弹药才是硬道理！天黑之后别忘了备足火枪子弹或银子弹。";
            if (NpcId == NPCID.Mechanic)
                return "红蓝绿黄电线、扳手、致动器和计时器我这儿应有尽有，快去搭建你的机关电路吧！";
            if (NpcId != NPCID.Guide && NpcId != NPCID.Merchant && HasShop)
                return $"你好！我是{RoleTitle}，欢迎随时点击「打开商店」挑选原版补给品与装备。";

            var pool = Kind == TownNpcKind.Merchant ? MerchantTips : GuideTips;
            string tip = pool[_tipIndex % pool.Length];
            _tipIndex++;
            return tip;
        }

        private string BuildDryadStatusQuote()
        {
            if (_world == null)
                return "自然之力守护着这片大地，请小心腐化与猩红的蔓延。";

            int total = 0, evil = 0, crimson = 0, hallow = 0;
            int step = 8;
            for (int x = 0; x < _world.Width; x += step)
            {
                for (int y = 0; y < _world.Height; y += step)
                {
                    if (!_world.IsActive(x, y)) continue;
                    total++;
                    ushort t = _world.GetTileType(x, y);
                    if (t == TileID.CorruptGrass || t == TileID.Ebonstone || t == TileID.Ebonsand || t == TileID.CorruptIce) evil++;
                    else if (t == TileID.CrimsonGrass || t == TileID.Crimstone || t == TileID.Crimsand || t == TileID.FleshIce) crimson++;
                    else if (t == TileID.HallowedGrass || t == TileID.Pearlstone || t == TileID.Pearlsand || t == TileID.HallowedIce) hallow++;
                }
            }
            total = System.Math.Max(1, total);
            int pEvil = Mathf.RoundToInt(evil * 100f / total);
            int pCrim = Mathf.RoundToInt(crimson * 100f / total);
            int pHal = Mathf.RoundToInt(hallow * 100f / total);
            return $"当前世界状态：腐化 {pEvil}% · 猩红 {pCrim}% · 神圣 {pHal}%。你可以从我这里购买净化粉或向日葵来守护家园！";
        }

        private void PlaceNearSpawn(int offsetX)
        {
            if (_world == null) return;
            int spawnTx = Mathf.Clamp(_world.SpawnX + offsetX, 4, _world.Width - 5);
            int groundY = Mathf.Clamp(_world.SpawnY, 4, _world.Height - 5);
            while (groundY < _world.Height - 5 && !TileRules.IsSolid(_world, spawnTx, groundY))
                groundY++;

            float sx = WorldMap.TileToWorldX(spawnTx);
            float sy = -(groundY);
            for (int step = 0; step < 24; step++)
            {
                if (!OverlapsSolid(new Vector2(sx, sy + step)))
                {
                    sy += step;
                    break;
                }
            }
            transform.position = new Vector3(sx, sy, -0.08f);
        }

        private void Update()
        {
            if (_world == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.04f);

            if (!UpdateTownLiquid()) return;
            UpdateTownAi(dt);
            UpdatePhysics(dt);
            UpdateVisuals(dt);
        }

        private void UpdateTownAi(float dt)
        {
            if (IsDungeonEncounterNpc) return;
            _aiTimer -= dt;

            int anchorTx = HasHome ? HomeX : _world.SpawnX;
            int myTx = WorldMap.WorldToTileX(transform.position.x);
            int distFromAnchor = myTx - anchorTx;
            bool isNight = !_world.DayTime;

            if (HasHome && isNight && Mathf.Abs(distFromAnchor) > 1)
            {
                _moveDir = distFromAnchor > 0 ? -1 : 1;
            }
            else if (_aiTimer <= 0f)
            {
                _aiTimer = Random.Range(1.4f, 3.8f);
                if (Mathf.Abs(distFromAnchor) > 18)
                    _moveDir = distFromAnchor > 0 ? -1 : 1;
                else
                    _moveDir = Random.Range(-1, 2); // -1, 0, +1
            }

            if (_moveDir != 0)
                _facing = _moveDir > 0 ? 1 : -1;

            float speed = 3.2f;
            _velocity.x = Mathf.MoveTowards(_velocity.x, _moveDir * speed, 24f * dt);
        }

        private bool OverlapsSolid(Vector2 feetPos)
        {
            int minX = WorldMap.WorldToTileX(feetPos.x - HalfWidth + 0.06f);
            int maxX = WorldMap.WorldToTileX(feetPos.x + HalfWidth - 0.06f);
            int minY = WorldMap.WorldToTileY(feetPos.y + Height - 0.04f);
            int maxY = WorldMap.WorldToTileY(feetPos.y + 0.04f);

            for (int ty = minY; ty <= maxY; ty++)
                for (int tx = minX; tx <= maxX; tx++)
                    if (TileRules.IsSolid(_world, tx, ty))
                        return true;
            return false;
        }

        private bool CheckGroundSupport(float x, float oldY, float newY, out float snapY)
        {
            snapY = newY;
            int minX = WorldMap.WorldToTileX(x - HalfWidth + 0.06f);
            int maxX = WorldMap.WorldToTileX(x + HalfWidth - 0.06f);
            int startTy = WorldMap.WorldToTileY(oldY + 0.01f);
            int endTy = WorldMap.WorldToTileY(newY - 0.01f);
            if (endTy < startTy) endTy = startTy;

            for (int ty = startTy; ty <= endTy; ty++)
            {
                float tileTop = -ty;
                if (oldY >= tileTop - 0.08f && newY <= tileTop)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        if (TileRules.IsSolid(_world, tx, ty) || TileRules.IsSolidTop(_world, tx, ty))
                        {
                            snapY = tileTop;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private void BuildVisuals()
        {
            if (_visualRoot == null)
            {
                _visualRoot = new GameObject("Visuals").transform;
                _visualRoot.SetParent(transform, false);

                Texture2D vanillaTex = _catalog?.GetPlayerTexture($"NPC_{NpcId}");
                if (vanillaTex != null && vanillaTex.width > 0 && vanillaTex.height > 0)
                {
                    int frameCount = ResolveVanillaFrameCount(NpcId, vanillaTex);
                    SliceVanillaFrames(vanillaTex, frameCount, _vanillaFrames);
                    if (_vanillaFrames.Count > 0)
                    {
                        _vanillaSheetSr = CreateLayer($"TownNpc_{NpcId}", _visualRoot, 8);
                        _vanillaSheetSr.sprite = _vanillaFrames[0];
                        transform.localScale = Vector3.one;
                        return;
                    }
                }

                _bobRoot = new GameObject("BobRoot").transform;
                _bobRoot.SetParent(_visualRoot, false);

                _backHandSr = CreateLayer("BackHand", _bobRoot, 4);
                _backSleeveSr = CreateLayer("BackSleeve", _bobRoot, 5);
                _legsSr = CreateLayer("Legs", _visualRoot, 6);
                _shoesSr = CreateLayer("Shoes", _visualRoot, 6);
                _underTorsoSr = CreateLayer("UnderTorso", _bobRoot, 7);
                _torsoSr = CreateLayer("Torso", _bobRoot, 7);
                _headSr = CreateLayer("Head", _visualRoot, 8);
                _eyeWhiteSr = CreateLayer("EyeWhite", _visualRoot, 8);
                _eyeIrisSr = CreateLayer("EyeIris", _visualRoot, 8);
                _hairSr = CreateLayer("Hair", _bobRoot, 9);
                _frontArmSr = CreateLayer("FrontArm", _bobRoot, 9);
                _frontSleeveSr = CreateLayer("FrontSleeve", _bobRoot, 9);
                _frontHandSr = CreateLayer("FrontHand", _bobRoot, 9);
            }

            if (_catalog != null)
            {
                SliceVertical(_catalog.GetPlayerTexture("Player_0_0"), _headFrames);
                SliceVertical(_catalog.GetPlayerTexture("Player_0_1"), _eyeWhiteFrames);
                SliceVertical(_catalog.GetPlayerTexture("Player_0_2"), _eyeIrisFrames);
                SliceVertical(_catalog.GetPlayerTexture("Player_0_10"), _legFrames);
                SliceVertical(_catalog.GetPlayerTexture("Player_0_12"), _shoeFrames);

                _underTorsoSr.sprite = SliceCell(_catalog.GetPlayerTexture("Player_0_6"), 0, 0);
                _torsoSr.sprite = SliceCell(_catalog.GetPlayerTexture("Player_0_3"), 0, 0);

                string hairKey = ResolveNpcHairKey(NpcId);
                Texture2D hairTex = string.IsNullOrEmpty(hairKey) ? null : _catalog.GetPlayerTexture(hairKey);
                _hairSr.sprite = hairTex != null ? SliceCell(hairTex, 0, 0) : null;
                _hairSr.enabled = _hairSr.sprite != null;

                _frontArmGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_7"), 9, 4);
                _frontSleeveGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_4"), 9, 4);
                _frontHandGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_5"), 9, 4);
                _backSleeveGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_8"), 9, 4);
                _backHandGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_9"), 9, 4);
            }

            ResolveNpcPalette(NpcId, out Color skin, out Color hair, out Color shirt, out Color under, out Color pants, out Color shoes, out float bodyScale);
            transform.localScale = Vector3.one * bodyScale;

            _backHandSr.color = skin;
            _backSleeveSr.color = under;
            _legsSr.color = pants;
            _shoesSr.color = shoes;
            _underTorsoSr.color = under;
            _torsoSr.color = shirt;
            _headSr.color = skin;
            _eyeWhiteSr.color = Color.white;
            _eyeIrisSr.color = NpcId == NPCID.GoblinTinkerer ? new Color(0.86f, 0.25f, 0.20f, 1f) : new Color(0.18f, 0.20f, 0.24f, 1f);
            _hairSr.color = hair;
            _frontArmSr.color = skin;
            _frontSleeveSr.color = shirt;
            _frontHandSr.color = skin;
        }

        private static string ResolveNpcHairKey(int npcId)
        {
            switch (npcId)
            {
                case NPCID.GoblinTinkerer: return string.Empty;
                case NPCID.Nurse: return "Player_Hair_12";
                case NPCID.Dryad: return "Player_Hair_16";
                case NPCID.BoundMechanic:
                case NPCID.Mechanic: return "Player_Hair_14";
                case NPCID.Demolitionist: return "Player_Hair_2";
                case NPCID.Angler: return "Player_Hair_6";
                case NPCID.BestiaryGirl: return "Player_Hair_22";
                default: return "Player_Hair_1";
            }
        }

        private static void ResolveNpcPalette(int npcId, out Color skin, out Color hair, out Color shirt, out Color under, out Color pants, out Color shoes, out float bodyScale)
        {
            skin = new Color(1f, 0.84f, 0.72f, 1f);
            hair = new Color(0.56f, 0.36f, 0.20f, 1f);
            shirt = new Color(0.55f, 0.39f, 0.29f, 1f);
            under = new Color(0.42f, 0.28f, 0.20f, 1f);
            pants = new Color(0.24f, 0.32f, 0.56f, 1f);
            shoes = new Color(0.24f, 0.17f, 0.14f, 1f);
            bodyScale = 1f;

            switch (npcId)
            {
                case NPCID.OldMan:
                    hair = new Color(0.82f, 0.82f, 0.84f, 1f);
                    shirt = new Color(0.32f, 0.24f, 0.29f, 1f);
                    under = new Color(0.21f, 0.17f, 0.22f, 1f);
                    break;
                case NPCID.Clothier:
                    hair = new Color(0.79f, 0.78f, 0.74f, 1f);
                    shirt = new Color(0.57f, 0.22f, 0.23f, 1f);
                    under = new Color(0.27f, 0.22f, 0.24f, 1f);
                    break;
                case NPCID.Merchant:
                    hair = new Color(0.86f, 0.86f, 0.90f, 1f);
                    shirt = new Color(0.32f, 0.45f, 0.62f, 1f);
                    under = new Color(0.24f, 0.34f, 0.48f, 1f);
                    pants = new Color(0.28f, 0.30f, 0.35f, 1f);
                    break;
                case NPCID.Nurse:
                    hair = new Color(0.95f, 0.82f, 0.34f, 1f);
                    shirt = new Color(0.94f, 0.94f, 0.96f, 1f);
                    under = new Color(0.90f, 0.52f, 0.62f, 1f);
                    pants = new Color(0.90f, 0.90f, 0.94f, 1f);
                    shoes = new Color(0.75f, 0.26f, 0.34f, 1f);
                    break;
                case NPCID.Demolitionist:
                    hair = new Color(0.42f, 0.26f, 0.16f, 1f);
                    shirt = new Color(0.46f, 0.32f, 0.22f, 1f);
                    under = new Color(0.28f, 0.24f, 0.22f, 1f);
                    pants = new Color(0.28f, 0.26f, 0.30f, 1f);
                    bodyScale = 0.92f;
                    break;
                case NPCID.ArmsDealer:
                    skin = new Color(0.68f, 0.48f, 0.36f, 1f);
                    hair = new Color(0.18f, 0.16f, 0.18f, 1f);
                    shirt = new Color(0.24f, 0.26f, 0.30f, 1f);
                    under = new Color(0.36f, 0.38f, 0.42f, 1f);
                    pants = new Color(0.20f, 0.20f, 0.24f, 1f);
                    break;
                case NPCID.Dryad:
                    hair = new Color(0.20f, 0.72f, 0.32f, 1f);
                    shirt = new Color(0.32f, 0.68f, 0.38f, 1f);
                    under = new Color(0.44f, 0.32f, 0.22f, 1f);
                    pants = new Color(0.26f, 0.56f, 0.32f, 1f);
                    break;
                case NPCID.GoblinTinkerer:
                    skin = new Color(0.46f, 0.64f, 0.56f, 1f);
                    shirt = new Color(0.90f, 0.90f, 0.92f, 1f);
                    under = new Color(0.42f, 0.32f, 0.24f, 1f);
                    pants = new Color(0.34f, 0.28f, 0.24f, 1f);
                    break;
                case NPCID.BoundMechanic:
                case NPCID.Mechanic:
                    hair = new Color(0.88f, 0.42f, 0.18f, 1f);
                    shirt = new Color(0.72f, 0.26f, 0.26f, 1f);
                    under = new Color(0.32f, 0.40f, 0.54f, 1f);
                    pants = new Color(0.28f, 0.36f, 0.52f, 1f);
                    break;
                case NPCID.Angler:
                    hair = new Color(0.62f, 0.40f, 0.24f, 1f);
                    shirt = new Color(0.42f, 0.64f, 0.78f, 1f);
                    under = new Color(0.78f, 0.74f, 0.58f, 1f);
                    pants = new Color(0.34f, 0.46f, 0.38f, 1f);
                    bodyScale = 0.88f;
                    break;
                case NPCID.DyeTrader:
                    skin = new Color(0.82f, 0.64f, 0.48f, 1f);
                    hair = new Color(0.18f, 0.16f, 0.20f, 1f);
                    shirt = new Color(0.52f, 0.26f, 0.68f, 1f);
                    under = new Color(0.84f, 0.68f, 0.24f, 1f);
                    pants = new Color(0.40f, 0.20f, 0.54f, 1f);
                    break;
                case NPCID.Painter:
                    hair = new Color(0.36f, 0.24f, 0.16f, 1f);
                    shirt = new Color(0.88f, 0.88f, 0.90f, 1f);
                    under = new Color(0.32f, 0.50f, 0.76f, 1f);
                    pants = new Color(0.30f, 0.34f, 0.42f, 1f);
                    break;
                case NPCID.BestiaryGirl:
                    hair = new Color(0.82f, 0.30f, 0.22f, 1f);
                    shirt = new Color(0.32f, 0.56f, 0.38f, 1f);
                    under = new Color(0.54f, 0.40f, 0.28f, 1f);
                    pants = new Color(0.26f, 0.30f, 0.38f, 1f);
                    break;
            }
        }

        private void UpdateVisuals(float dt)
        {
            if (_visualRoot == null) return;

            if (_vanillaSheetSr != null && _vanillaFrames.Count > 0)
            {
                // Vanilla Terraria NPC sheets face left by default
                _visualRoot.localScale = new Vector3(-_facing, 1f, 1f);
                int frame = 0;
                if (_vanillaFrames.Count > 1)
                {
                    if (!_isGrounded)
                    {
                        frame = 1;
                    }
                    else if (Mathf.Abs(_velocity.x) > 0.25f)
                    {
                        if (_vanillaFrames.Count >= 16)
                        {
                            _walkAnimTime += dt * Mathf.Abs(_velocity.x) * 1.45f;
                            frame = 2 + ((int)_walkAnimTime % 14);
                        }
                        else if (_vanillaFrames.Count >= 10)
                        {
                            _walkAnimTime += dt * Mathf.Abs(_velocity.x) * 1.25f;
                            frame = 2 + ((int)_walkAnimTime % 8);
                        }
                        else
                        {
                            _walkAnimTime += dt * Mathf.Abs(_velocity.x) * 1.25f;
                            frame = 1 + ((int)_walkAnimTime % (_vanillaFrames.Count - 1));
                        }
                    }
                    else
                    {
                        _walkAnimTime = 0f;
                        frame = 0;
                    }
                }
                SetFrame(_vanillaSheetSr, _vanillaFrames, frame);
                return;
            }

            _visualRoot.localScale = new Vector3(_facing, 1f, 1f);
            if (_bobRoot == null) return;

            int bodyRow = 0;
            int frontCol = 2, backCol = 2;
            if (Mathf.Abs(_velocity.x) > 0.25f)
            {
                _walkAnimTime += dt * Mathf.Abs(_velocity.x) * 1.45f;
                bodyRow = 6 + ((int)_walkAnimTime % 14);
                if (bodyRow >= 7 && bodyRow <= 9) { frontCol = 7; backCol = 8; }
                else if (bodyRow >= 14 && bodyRow <= 16) { frontCol = 8; backCol = 7; }
            }
            else
            {
                _walkAnimTime = 0f;
            }

            bool bob = (bodyRow >= 7 && bodyRow <= 9) || (bodyRow >= 14 && bodyRow <= 16);
            _bobRoot.localPosition = new Vector3(0f, bob ? (2f / 16f) : 0f, 0f);

            SetFrame(_headSr, _headFrames, bodyRow);
            SetFrame(_eyeWhiteSr, _eyeWhiteFrames, bodyRow);
            SetFrame(_eyeIrisSr, _eyeIrisFrames, bodyRow);
            SetFrame(_legsSr, _legFrames, bodyRow);
            SetFrame(_shoesSr, _shoeFrames, bodyRow);

            SetGrid(_frontArmSr, _frontArmGrid, frontCol, 0);
            SetGrid(_frontSleeveSr, _frontSleeveGrid, frontCol, 0);
            SetGrid(_frontHandSr, _frontHandGrid, frontCol, 0);
            SetGrid(_backSleeveSr, _backSleeveGrid, backCol, 0);
            SetGrid(_backHandSr, _backHandGrid, backCol, 0);
        }

        private static SpriteRenderer CreateLayer(string n, Transform parent, int order)
        {
            var go = new GameObject(n);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = order;
            return sr;
        }

        private static int ResolveVanillaFrameCount(int npcId, Texture2D tex)
        {
            if (npcId == NPCID.BoundMechanic) return 1;
            if (GameDataRegistry.IsInitialized)
            {
                var def = GameDataRegistry.NPCs.GetById(npcId);
                if (def != null && def.frameCount > 0 && tex.height % def.frameCount == 0)
                    return def.frameCount;
            }
            if (tex.height <= 64) return 1;
            if (tex.height % 56 == 0) return tex.height / 56;
            if (tex.height % 58 == 0) return tex.height / 58;
            if (tex.height % 64 == 0) return tex.height / 64;
            if (tex.height % 60 == 0) return tex.height / 60;
            if (tex.height % 54 == 0) return tex.height / 54;
            if (tex.height % 40 == 0) return tex.height / 40;
            return Mathf.Max(1, Mathf.RoundToInt(tex.height / 56f));
        }

        private void SliceVanillaFrames(Texture2D tex, int frameCount, List<Sprite> dst)
        {
            dst.Clear();
            if (tex == null || frameCount <= 0) return;
            int frameH = tex.height / frameCount;
            if (frameH <= 0) return;
            float footPad = frameH >= 64 ? 4f : (frameH > 20 ? 2f : 0f);
            float pivotY = Mathf.Clamp01(footPad / frameH);
            for (int r = 0; r < frameCount; r++)
            {
                int yFromBot = tex.height - (r + 1) * frameH;
                if (yFromBot < 0) break;
                dst.Add(_runtimeSprites.GetOrCreate(tex, new Rect(0, yFromBot, tex.width, frameH), new Vector2(0.5f, pivotY), 16f));
            }
        }

        private void SliceVertical(Texture2D tex, List<Sprite> dst)
        {
            dst.Clear();
            if (tex == null) return;
            int rows = (tex.height + 55) / 56;
            for (int r = 0; r < rows; r++)
                dst.Add(SliceCell(tex, 0, r));
        }

        private Sprite[,] SliceGrid(Texture2D tex, int cols, int rows)
        {
            var grid = new Sprite[cols, rows];
            if (tex == null) return grid;
            for (int c = 0; c < cols; c++)
                for (int r = 0; r < rows; r++)
                    grid[c, r] = SliceCell(tex, c, r);
            return grid;
        }

        private Sprite SliceCell(Texture2D tex, int col, int row)
        {
            if (tex == null) return null;
            int x = col * 40;
            int yFromTop = row * 56;
            if (x < 0 || x + 40 > tex.width || yFromTop >= tex.height) return null;
            int h = Mathf.Min(56, tex.height - yFromTop);
            int yFromBot = tex.height - yFromTop - h;
            if (yFromBot < 0 || h <= 0) return null;
            float pivotY = Mathf.Clamp01((h - 54f) / h);
            return _runtimeSprites.GetOrCreate(tex, new Rect(x, yFromBot, 40, h), new Vector2(0.5f, pivotY), 16f);
        }

        private static void SetFrame(SpriteRenderer sr, List<Sprite> frames, int idx)
        {
            if (sr != null && frames != null && frames.Count > 0)
                sr.sprite = frames[Mathf.Clamp(idx, 0, frames.Count - 1)];
        }

        private static void SetGrid(SpriteRenderer sr, Sprite[,] grid, int c, int r)
        {
            if (sr != null && grid != null && c >= 0 && c < grid.GetLength(0) && r >= 0 && r < grid.GetLength(1))
                sr.sprite = grid[c, r];
        }
    }
}
