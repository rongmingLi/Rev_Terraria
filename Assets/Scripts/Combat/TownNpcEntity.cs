using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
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
    public class TownNpcEntity : MonoBehaviour
    {
        public static readonly List<TownNpcEntity> ActiveTownNpcs = new List<TownNpcEntity>();

        private static readonly string[] GuideNames = { "安德鲁", "杰克", "斯科特", "布莱恩", "康纳", "卢克", "马修" };
        private static readonly string[] MerchantNames = { "阿瑟", "弗兰克", "乔治", "哈罗德", "霍华德", "沃尔特" };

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
        public string NpcName { get; private set; }
        public bool HasHome { get; private set; }
        public int HomeX { get; private set; }
        public int HomeY { get; private set; }
        public Vector2 Center => new Vector2(transform.position.x, transform.position.y + Height * 0.5f);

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
            var pool = NpcId == NPCID.Merchant ? MerchantNames : GuideNames;
            NpcName = pool[Random.Range(0, pool.Length)];
            _aiTimer = Random.Range(1f, 3f);
            _moveDir = Random.value < 0.5f ? -1 : 1;

            BuildVisuals();
            PlaceNearSpawn(spawnOffsetX);
        }

        public List<ShopEntry> GetShopStock()
        {
            var list = new List<ShopEntry>();
            if (GameDataRegistry.IsInitialized)
            {
                var shop = GameDataRegistry.GetShopForNpc(NpcId);
                if (shop != null && shop.items != null && shop.items.Count > 0)
                {
                    for (int i = 0; i < shop.items.Count; i++)
                    {
                        var it = shop.items[i];
                        list.Add(new ShopEntry { ItemId = it.itemId, PriceCopper = System.Math.Max(1, it.price) });
                    }
                    return list;
                }
            }
            if (Kind == TownNpcKind.Merchant)
                list.AddRange(MerchantStock);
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
            if (NpcId == NPCID.GoblinTinkerer)
                return "你好！我是哥布林工匠。手里拿着武器或饰品，点击下方「重铸手持」就能为你刷新词缀，我的商店里还有工匠作坊和火箭靴！";
            if (NpcId == NPCID.Nurse)
                return "受伤了就来找我吧！点击「治疗回满」我可以立刻帮你恢复全部生命并清除所有负面状态。";
            if (NpcId != NPCID.Guide && NpcId != NPCID.Merchant && HasShop)
                return $"你好！我是{RoleTitle}，欢迎随时点击「打开商店」挑选原版补给品与装备。";

            var pool = Kind == TownNpcKind.Merchant ? MerchantTips : GuideTips;
            string tip = pool[_tipIndex % pool.Length];
            _tipIndex++;
            return tip;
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

            UpdateTownAi(dt);
            UpdatePhysics(dt);
            UpdateVisuals(dt);
        }

        private void UpdateTownAi(float dt)
        {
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

        private void UpdatePhysics(float dt)
        {
            float npcGrav = TerrariaPhysics.NpcDefaultGravity;
            float npcMaxFall = TerrariaPhysics.NpcMaxFallSpeed;
            if (_world != null)
            {
                float liqGravMult = TerrariaPhysics.SampleLiquidGravityMultiplier(
                    _world,
                    WorldMap.WorldToTileX(transform.position.x),
                    WorldMap.WorldToTileY(transform.position.y + 0.5f),
                    out float liqCapScale);
                npcGrav *= liqGravMult;
                npcMaxFall *= liqCapScale;
            }
            _velocity.y = Mathf.Max(-npcMaxFall, _velocity.y - npcGrav * dt);
            Vector2 pos = transform.position;

            float targetX = pos.x + _velocity.x * dt;
            if (!OverlapsSolid(new Vector2(targetX, pos.y)))
            {
                pos.x = targetX;
            }
            else if (_isGrounded && !OverlapsSolid(new Vector2(targetX, pos.y + 1.05f)))
            {
                pos.x = targetX;
                pos.y = Mathf.Ceil(pos.y + 0.01f);
            }
            else
            {
                _velocity.x = 0f;
                if (_moveDir != 0)
                    _moveDir = -_moveDir;
            }

            float targetY = pos.y + _velocity.y * dt;
            if (_velocity.y <= 0f)
            {
                if (CheckGroundSupport(pos.x, pos.y, targetY, out float snapY))
                {
                    pos.y = snapY;
                    _velocity.y = 0f;
                    _isGrounded = true;
                }
                else
                {
                    pos.y = targetY;
                    _isGrounded = false;
                }
            }
            else
            {
                if (!OverlapsSolid(new Vector2(pos.x, targetY)))
                    pos.y = targetY;
                else
                    _velocity.y = 0f;
                _isGrounded = false;
            }

            pos.x = Mathf.Clamp(pos.x, 2f, _world.Width - 2f);
            pos.y = Mathf.Clamp(pos.y, -(_world.Height - 3f), -2f);
            transform.position = new Vector3(pos.x, pos.y, -0.08f);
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
                _hairSr.sprite = SliceCell(_catalog.GetPlayerTexture("Player_Hair_1"), 0, 0);

                _frontArmGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_7"), 9, 4);
                _frontSleeveGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_4"), 9, 4);
                _frontHandGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_5"), 9, 4);
                _backSleeveGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_8"), 9, 4);
                _backHandGrid = SliceGrid(_catalog.GetPlayerTexture("Player_0_9"), 9, 4);
            }

            // Classic Terraria Guide / Merchant color palette
            bool isMerchant = Kind == TownNpcKind.Merchant;
            Color skin = new Color(1f, 0.84f, 0.72f, 1f);
            Color hair = isMerchant ? new Color(0.86f, 0.86f, 0.90f, 1f) : new Color(0.56f, 0.36f, 0.20f, 1f);
            Color shirt = isMerchant ? new Color(0.32f, 0.45f, 0.62f, 1f) : new Color(0.55f, 0.39f, 0.29f, 1f);
            Color under = isMerchant ? new Color(0.24f, 0.34f, 0.48f, 1f) : new Color(0.42f, 0.28f, 0.20f, 1f);
            Color pants = isMerchant ? new Color(0.28f, 0.30f, 0.35f, 1f) : new Color(0.24f, 0.32f, 0.56f, 1f);
            Color shoes = new Color(0.24f, 0.17f, 0.14f, 1f);

            _backHandSr.color = skin;
            _backSleeveSr.color = under;
            _legsSr.color = pants;
            _shoesSr.color = shoes;
            _underTorsoSr.color = under;
            _torsoSr.color = shirt;
            _headSr.color = skin;
            _eyeWhiteSr.color = Color.white;
            _eyeIrisSr.color = new Color(0.18f, 0.20f, 0.24f, 1f);
            _hairSr.color = hair;
            _frontArmSr.color = skin;
            _frontSleeveSr.color = shirt;
            _frontHandSr.color = skin;
        }

        private void UpdateVisuals(float dt)
        {
            if (_visualRoot == null) return;
            _visualRoot.localScale = new Vector3(_facing, 1f, 1f);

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
