using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TerrariaMod.Data
{
    public interface IIdentifiableDefinition
    {
        int Id { get; }
        string InternalName { get; }
    }

    #region NPCs
    [Serializable]
    public class NpcDefinition : IIdentifiableDefinition
    {
        public int id;
        public string internalName;
        public string nameZh;
        public string nameEn;

        public int width;
        public int height;
        public int rarity;
        public float npcSlots = 1f;
        public int aiStyle;
        public int damage;
        public int defense;
        public int lifeMax;
        public float knockBackResist = 1f;
        public bool noGravity;
        public bool noTileCollide;
        public bool boss;
        public float value;
        public int netID;
        public int baseNpcId;
        public int frameCount = 1;
        public float scale = 1f;
        public List<int> colorRgba;
        public bool townNPC;
        public bool friendly;
        public bool usesNetIdDefaults;

        public int Id => id;
        public string InternalName => internalName;
    }

    [Serializable]
    public class NpcDatabaseRoot
    {
        public int count;
        public int netVariantCount;
        public List<NpcDefinition> npcs = new List<NpcDefinition>();
        public List<NpcDefinition> netVariants = new List<NpcDefinition>();
    }
    #endregion

    #region Projectiles
    [Serializable]
    public class ProjectileDefinition : IIdentifiableDefinition
    {
        public int id;
        public string internalName;
        public string nameZh;
        public string nameEn;

        public int width;
        public int height;
        public int frameCount = 1;
        public float scale = 1f;
        public int alpha;
        public bool sentry;
        public int aiStyle;
        public int timeLeft = 3600;
        public bool hostile;
        public bool friendly;
        public int penetrate = 1;
        public bool usesLocalNPCImmunity;
        public float light;
        public bool minion;
        public bool tileCollide = true;
        public int extraUpdates;
        public bool ignoreWater;
        public bool melee;
        public bool ranged;
        public bool magic;
        public int localNPCHitCooldown;

        public int Id => id;
        public string InternalName => internalName;
    }

    [Serializable]
    public class ProjectileDatabaseRoot
    {
        public int count;
        public List<ProjectileDefinition> projectiles = new List<ProjectileDefinition>();
    }
    #endregion

    #region Buffs
    [Serializable]
    public class BuffDefinition : IIdentifiableDefinition
    {
        public int id;
        public string internalName;
        public string nameZh;
        public string nameEn;
        public string descriptionZh;
        public string descriptionEn;
        public bool isDebuff;
        public bool noSave;
        public bool noTimeDisplay;
        public bool vanityPet;
        public bool lightPet;
        public int manaPotionDurationTicks;
        public int stackDurationCapTicks;
        public float magicDamagePenaltyPerSecond;

        public float ExtendedDuration(float current, float added)
        {
            return stackDurationCapTicks > 0
                ? Math.Min(stackDurationCapTicks / 60f, current + added)
                : Math.Max(current, added);
        }

        public int Id => id;
        public string InternalName => internalName;
    }

    [Serializable]
    public class BuffDatabaseRoot
    {
        public int count;
        public List<BuffDefinition> buffs = new List<BuffDefinition>();
    }
    #endregion

    #region Prefixes
    [Serializable]
    public class PrefixDefinition : IIdentifiableDefinition
    {
        public int id;
        public string internalName;
        public string nameZh;
        public string nameEn;
        public string category;

        public float damageMult = 1f;
        public float knockBackMult = 1f;
        public float useTimeMult = 1f;
        public float scaleMult = 1f;
        public float shootSpeedMult = 1f;
        public float manaMult = 1f;
        public int critBonus;
        public int tagDamageBonus;
        public int armorPenetrationBonus;

        public int defenseBonus;
        public int manaBonus;
        public float damageBonus;
        public float moveSpeedBonus;
        public float meleeSpeedBonus;

        public int Id => id;
        public string InternalName => internalName;
    }

    [Serializable]
    public class PrefixDatabaseRoot
    {
        public int count;
        public List<PrefixDefinition> prefixes = new List<PrefixDefinition>();
    }
    #endregion

    #region Tiles & Walls
    [Serializable]
    public class TileDefinition : IIdentifiableDefinition
    {
        public int id;
        // 0 leaves the drop to the tile's handler. -1 marks an explicit no-drop result.
        public int blastDropItem;
        public string internalName;
        public string nameZh;
        public string nameEn;

        public bool solid;
        public bool solidTop;
        public bool frameImportant;
        public bool noAttach;
        public bool table;
        public bool blockLight;
        public bool lighted;
        public bool cut;
        public bool lavaDeath;
        public bool waterDeath;
        public bool mergeDirt;
        public bool hammer;
        public bool axe;
        public bool noFail;
        public bool spelunker;
        public int shine;
        public int oreFinderPriority;

        public int Id => id;
        public string InternalName => internalName;
    }

    [Serializable]
    public class TileDatabaseRoot
    {
        public int count;
        public List<TileDefinition> tiles = new List<TileDefinition>();
    }

    [Serializable]
    public class WallDefinition : IIdentifiableDefinition
    {
        public int id;
        public int blastDropItem;
        public string internalName;
        public bool house;
        public bool light;
        public int blend;

        public int Id => id;
        public string InternalName => internalName;
    }

    [Serializable]
    public class WallDatabaseRoot
    {
        public int count;
        public List<WallDefinition> walls = new List<WallDefinition>();
    }
    #endregion

    #region Mounts
    [Serializable]
    public class MountDefinition : IIdentifiableDefinition
    {
        public int id;
        public string internalName;
        public string nameZh;
        public string nameEn;

        public int textureWidth;
        public int textureHeight;
        public int heightBoost;
        public int buff;
        public int flightTimeMax;
        public bool usesHover;
        public float runSpeed;
        public float dashSpeed;
        public float swimSpeed;
        public float acceleration;
        public float jumpSpeed;
        public int jumpHeight;
        public float fallDamage = 1f;
        public int extraFall;
        public int fatigueMax;
        public bool constantJump;
        public bool blockExtraJumps;
        public int abilityChargeMax;
        public int abilityDuration;
        public int abilityCooldown;
        public bool dismountsOnItemUse;
        public int totalFrames;
        public bool minecart;
        public bool canRideMinecartTracks;
        public bool canUseWings;
        public bool emitsLight;

        // Recovered from Mount.Initialize (Android 1.4.5.6); frame indices are not interchangeable.
        public bool hasAnimationData;
        public int xOffset;
        public int yOffset;
        public int playerXOffset;
        public int playerHeadOffset;
        public int bodyFrame;
        public int[] playerYOffsets = Array.Empty<int>();
        public int standingFrameStart, standingFrameCount, standingFrameDelay;
        public int runningFrameStart, runningFrameCount, runningFrameDelay;
        public int flyingFrameStart, flyingFrameCount, flyingFrameDelay;
        public int inAirFrameStart, inAirFrameCount, inAirFrameDelay;
        public int idleFrameStart, idleFrameCount, idleFrameDelay;
        public bool idleFrameLoop;
        public int swimFrameStart, swimFrameCount, swimFrameDelay;
        public int dashingFrameStart, dashingFrameCount, dashingFrameDelay;

        public int Id => id;
        public string InternalName => internalName;
    }

    [Serializable]
    public class MountDatabaseRoot
    {
        public int count;
        public List<MountDefinition> mounts = new List<MountDefinition>();
    }
    #endregion

    #region NPC Drops
    [Serializable]
    public class NpcDropItemOption
    {
        public int itemId;
        public string nameZh;
        public string nameEn;
    }

    [Serializable]
    public class NpcDropRuleDefinition
    {
        public string rule;
        public string condition;
        public int itemId;
        public string itemNameZh;
        public string itemNameEn;
        public int chanceDenominator = 1;
        public int chanceDenominatorNormal = 1;
        public int chanceDenominatorExpert = 1;
        public int chanceNumeratorExpert = 1;
        public int minStack = 1;
        public int maxStack = 1;
        public string source;
        public List<int> itemOptions;
        public List<NpcDropItemOption> itemOptionsNamed;
    }

    [Serializable]
    public class NpcDropEntry
    {
        public int npcId;
        public string internalName;
        public string nameZh;
        public string nameEn;
        public List<NpcDropRuleDefinition> drops = new List<NpcDropRuleDefinition>();
    }

    [Serializable]
    public class NpcDropDatabaseRoot
    {
        public int npcCount;
        public int globalRuleCount;
        public List<NpcDropRuleDefinition> globalDrops = new List<NpcDropRuleDefinition>();
        public List<NpcDropEntry> npcDrops = new List<NpcDropEntry>();
    }
    #endregion

    #region Wings, ArmorSets, Shops, TileObjects
    [Serializable]
    public class WingDefinition : IIdentifiableDefinition
    {
        public int wingSlot;
        public string internalName;
        public int flyTime;
        public float accRunSpeedOverride;
        public float accRunAccelerationMult = 1f;
        public bool hasDownHoverStats;
        public float downHoverSpeedOverride = -1f;
        public float downHoverAccelerationMult = 1f;

        public int Id => wingSlot;
        public string InternalName => internalName;
    }

    [Serializable]
    public class WingDatabaseRoot
    {
        public int count;
        public List<WingDefinition> wings = new List<WingDefinition>();
    }

    [Serializable]
    public class ArmorSetEffects
    {
        public int defense;
        public int maxTurrets;
        public int maxMana;
        public int rangedCrit;
        public float ammoSaveChance;
        public bool coldImmune;
        public bool freeSpaceGun;
    }

    [Serializable]
    public class ArmorSetDefinition
    {
        public ArmorSetEffects effects;
        public string benefit;
        public string descriptionKey;
        public string descriptionZh;
        public string descriptionEn;
        public List<int> headIds = new List<int>();
        public List<int> bodyIds = new List<int>();
        public List<int> legIds = new List<int>();

        public string ShortBenefitName
        {
            get
            {
                if (string.IsNullOrEmpty(benefit)) return string.Empty;
                int dot = benefit.LastIndexOf('.');
                string s = dot >= 0 ? benefit.Substring(dot + 1) : benefit;
                int paren = s.IndexOf('(');
                return paren >= 0 ? s.Substring(0, paren) : s;
            }
        }
    }

    [Serializable]
    public class ArmorSetDatabaseRoot
    {
        public int count;
        public List<ArmorSetDefinition> armorSets = new List<ArmorSetDefinition>();
    }

    [Serializable]
    public class ShopItemDefinition
    {
        public string condition;
        public int requiredItem;
        public int itemId;
        public string nameZh;
        public string nameEn;
        public int price;
    }

    [Serializable]
    public class ShopDefinition : IIdentifiableDefinition
    {
        public int shopId;
        public int npcId;
        public string internalName;
        public string nameZh;
        public int itemCount;
        public List<ShopItemDefinition> items = new List<ShopItemDefinition>();

        public int Id => shopId;
        public string InternalName => internalName;
    }

    [Serializable]
    public class ShopDatabaseRoot
    {
        public int count;
        public int totalItems;
        public List<ShopDefinition> shops = new List<ShopDefinition>();
    }

    [Serializable]
    public class TileObjectDefinition : IIdentifiableDefinition
    {
        public int tileId;
        public string internalName;
        public int width = 1;
        public int height = 1;
        public int originX;
        public int originY;
        public bool styleHorizontal;
        public int styleWrapLimit;

        public int Id => tileId;
        public string InternalName => internalName;
    }

    [Serializable]
    public class TileObjectDatabaseRoot
    {
        public int count;
        public List<TileObjectDefinition> tileObjects = new List<TileObjectDefinition>();
    }
    #endregion

    #region ShimmerTransforms
    [Serializable]
    public class ShimmerTransformEntry
    {
        public int fromId;
        public int toId;
        public string fromName;
        public string toName;
    }

    [Serializable]
    public class ShimmerCountsAsEntry
    {
        public int itemId;
        public int countsAsId;
    }

    [Serializable]
    public class ShimmerDatabaseRoot
    {
        public string version;
        public int transformCount;
        public List<ShimmerTransformEntry> transforms = new List<ShimmerTransformEntry>();
        public List<ShimmerCountsAsEntry> countsAsItem = new List<ShimmerCountsAsEntry>();
        public List<ShimmerCountsAsEntry> countsAsItemForDecraft = new List<ShimmerCountsAsEntry>();
    }

    public class ShimmerCatalog
    {
        private readonly Dictionary<int, int> _transforms = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _countsAs = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _decraftCountsAs = new Dictionary<int, int>();

        public int Count => _transforms.Count;

        public void LoadFromJson(string jsonText)
        {
            _transforms.Clear();
            _countsAs.Clear();
            _decraftCountsAs.Clear();
            if (string.IsNullOrEmpty(jsonText)) return;

            var root = JsonUtility.FromJson<ShimmerDatabaseRoot>(jsonText);
            if (root == null) return;

            if (root.transforms != null)
                for (int i = 0; i < root.transforms.Count; i++)
                    if (root.transforms[i].fromId > 0 && root.transforms[i].toId > 0)
                        _transforms[root.transforms[i].fromId] = root.transforms[i].toId;

            if (root.countsAsItem != null)
                for (int i = 0; i < root.countsAsItem.Count; i++)
                    if (root.countsAsItem[i].itemId > 0 && root.countsAsItem[i].countsAsId > 0)
                        _countsAs[root.countsAsItem[i].itemId] = root.countsAsItem[i].countsAsId;

            if (root.countsAsItemForDecraft != null)
                for (int i = 0; i < root.countsAsItemForDecraft.Count; i++)
                    if (root.countsAsItemForDecraft[i].itemId > 0 && root.countsAsItemForDecraft[i].countsAsId > 0)
                        _decraftCountsAs[root.countsAsItemForDecraft[i].itemId] = root.countsAsItemForDecraft[i].countsAsId;
        }

        public int GetTransformTarget(int itemId)
        {
            int key = _countsAs.TryGetValue(itemId, out int mapped) ? mapped : itemId;
            return _transforms.TryGetValue(key, out int target) ? target : 0;
        }

        public int GetDecraftLookupId(int itemId) =>
            _decraftCountsAs.TryGetValue(itemId, out int mapped) ? mapped : itemId;
    }
    #endregion

    /// <summary>
    /// Generic O(1) lookup catalog keyed by integer ID and internal name.
    /// </summary>
    public class IdNameCatalog<TDef> where TDef : class, IIdentifiableDefinition
    {
        private readonly Dictionary<int, TDef> _byId = new Dictionary<int, TDef>();
        private readonly Dictionary<string, TDef> _byName = new Dictionary<string, TDef>(StringComparer.OrdinalIgnoreCase);
        private readonly List<TDef> _all = new List<TDef>();

        public int Count => _byId.Count;
        public IReadOnlyList<TDef> All => _all;

        public void Populate(IList<TDef> items)
        {
            _byId.Clear();
            _byName.Clear();
            _all.Clear();
            if (items == null) return;

            for (int i = 0; i < items.Count; i++)
            {
                TDef def = items[i];
                if (def == null) continue;
                _byId[def.Id] = def;
                _all.Add(def);
                if (!string.IsNullOrEmpty(def.InternalName))
                    _byName[def.InternalName] = def;
            }
        }

        public TDef GetById(int id) => _byId.TryGetValue(id, out var def) ? def : null;
        public TDef GetByName(string internalName) =>
            !string.IsNullOrEmpty(internalName) && _byName.TryGetValue(internalName, out var def) ? def : null;
    }

    public class NpcDropCatalog
    {
        private readonly Dictionary<int, List<NpcDropRuleDefinition>> _byNpcId = new Dictionary<int, List<NpcDropRuleDefinition>>();
        private readonly List<NpcDropRuleDefinition> _globalDrops = new List<NpcDropRuleDefinition>();

        public int NpcCount => _byNpcId.Count;
        public int GlobalCount => _globalDrops.Count;
        public IReadOnlyList<NpcDropRuleDefinition> GlobalDrops => _globalDrops;

        public void LoadFromJson(string jsonText)
        {
            _byNpcId.Clear();
            _globalDrops.Clear();
            if (string.IsNullOrEmpty(jsonText)) return;

            var root = JsonUtility.FromJson<NpcDropDatabaseRoot>(jsonText);
            if (root == null) return;

            if (root.globalDrops != null)
                _globalDrops.AddRange(root.globalDrops);

            if (root.npcDrops != null)
            {
                for (int i = 0; i < root.npcDrops.Count; i++)
                {
                    var entry = root.npcDrops[i];
                    if (entry != null && entry.drops != null)
                        _byNpcId[entry.npcId] = entry.drops;
                }
            }
        }

        public IReadOnlyList<NpcDropRuleDefinition> GetDropsForNpc(int npcId) =>
            _byNpcId.TryGetValue(npcId, out var list) ? list : null;
    }

    /// <summary>
    /// Central runtime registry exposing all 10 extracted vanilla Terraria JSON databases.
    /// </summary>
    public static class GameDataRegistry
    {
        public static ItemDatabase Items { get; private set; }
        public static RecipeDatabase Recipes { get; private set; }
        public static IdNameCatalog<NpcDefinition> NPCs { get; } = new IdNameCatalog<NpcDefinition>();
        public static IdNameCatalog<ProjectileDefinition> Projectiles { get; } = new IdNameCatalog<ProjectileDefinition>();
        public static IdNameCatalog<BuffDefinition> Buffs { get; } = new IdNameCatalog<BuffDefinition>();
        public static IdNameCatalog<PrefixDefinition> Prefixes { get; } = new IdNameCatalog<PrefixDefinition>();
        public static IdNameCatalog<TileDefinition> Tiles { get; } = new IdNameCatalog<TileDefinition>();
        public static IdNameCatalog<WallDefinition> Walls { get; } = new IdNameCatalog<WallDefinition>();
        public static IdNameCatalog<MountDefinition> Mounts { get; } = new IdNameCatalog<MountDefinition>();
        public static NpcDropCatalog NpcDrops { get; } = new NpcDropCatalog();
        public static IdNameCatalog<WingDefinition> Wings { get; } = new IdNameCatalog<WingDefinition>();
        public static IdNameCatalog<ShopDefinition> Shops { get; } = new IdNameCatalog<ShopDefinition>();
        public static IdNameCatalog<TileObjectDefinition> TileObjects { get; } = new IdNameCatalog<TileObjectDefinition>();
        public static ShimmerCatalog Shimmer { get; } = new ShimmerCatalog();

        private static readonly List<ArmorSetDefinition> _armorSets = new List<ArmorSetDefinition>();
        public static IReadOnlyList<ArmorSetDefinition> ArmorSets => _armorSets;

        private static readonly Dictionary<int, ShopDefinition> _shopByNpcId = new Dictionary<int, ShopDefinition>();
        public static ShopDefinition GetShopForNpc(int npcId) =>
            _shopByNpcId.TryGetValue(npcId, out var s) ? s : null;

        public static bool IsInitialized { get; private set; }

        public static void Initialize(ItemDatabase itemDb, RecipeDatabase recipeDb, GameContentCatalog catalog)
        {
            Items = itemDb;
            Recipes = recipeDb;

            // Load NPCs + negative netID variants together into NPCs catalog
            string npcJson = ReadJsonText(catalog != null ? catalog.npcsJson : null, "Data/NPCs.json");
            if (!string.IsNullOrEmpty(npcJson))
            {
                var npcRoot = JsonUtility.FromJson<NpcDatabaseRoot>(npcJson);
                var merged = new List<NpcDefinition>();
                if (npcRoot != null && npcRoot.npcs != null) merged.AddRange(npcRoot.npcs);
                if (npcRoot != null && npcRoot.netVariants != null) merged.AddRange(npcRoot.netVariants);
                NPCs.Populate(merged);
            }
            else
            {
                NPCs.Populate(null);
            }

            LoadCatalog<ProjectileDefinition, ProjectileDatabaseRoot>(Projectiles, catalog != null ? catalog.projectilesJson : null, "Data/Projectiles.json", r => r.projectiles);
            LoadCatalog<BuffDefinition, BuffDatabaseRoot>(Buffs, catalog != null ? catalog.buffsJson : null, "Data/Buffs.json", r => r.buffs);
            LoadCatalog<PrefixDefinition, PrefixDatabaseRoot>(Prefixes, catalog != null ? catalog.prefixesJson : null, "Data/Prefixes.json", r => r.prefixes);
            LoadCatalog<TileDefinition, TileDatabaseRoot>(Tiles, catalog != null ? catalog.tilesJson : null, "Data/Tiles.json", r => r.tiles);
            LoadCatalog<WallDefinition, WallDatabaseRoot>(Walls, catalog != null ? catalog.wallsJson : null, "Data/Walls.json", r => r.walls);
            LoadCatalog<MountDefinition, MountDatabaseRoot>(Mounts, catalog != null ? catalog.mountsJson : null, "Data/Mounts.json", r => r.mounts);
            LoadCatalog<WingDefinition, WingDatabaseRoot>(Wings, catalog != null ? catalog.wingsJson : null, "Data/Wings.json", r => r.wings);
            LoadCatalog<ShopDefinition, ShopDatabaseRoot>(Shops, catalog != null ? catalog.shopsJson : null, "Data/Shops.json", r => r.shops);
            LoadCatalog<TileObjectDefinition, TileObjectDatabaseRoot>(TileObjects, catalog != null ? catalog.tileObjectsJson : null, "Data/TileObjects.json", r => r.tileObjects);

            _shopByNpcId.Clear();
            for (int i = 0; i < Shops.All.Count; i++)
            {
                var sh = Shops.All[i];
                if (sh != null && sh.npcId > 0 && !_shopByNpcId.ContainsKey(sh.npcId))
                    _shopByNpcId[sh.npcId] = sh;
            }

            _armorSets.Clear();
            string armorJson = ReadJsonText(catalog != null ? catalog.armorSetsJson : null, "Data/ArmorSets.json");
            if (!string.IsNullOrEmpty(armorJson))
            {
                var aRoot = JsonUtility.FromJson<ArmorSetDatabaseRoot>(armorJson);
                if (aRoot != null && aRoot.armorSets != null)
                    _armorSets.AddRange(aRoot.armorSets);
            }

            string dropsJson = ReadJsonText(catalog != null ? catalog.npcDropsJson : null, "Data/NPCDrops.json");
            NpcDrops.LoadFromJson(dropsJson);

            string shimmerJson = ReadJsonText(catalog != null ? catalog.shimmerTransformsJson : null, "Data/ShimmerTransforms.json");
            Shimmer.LoadFromJson(shimmerJson);

            IsInitialized = true;
            Debug.Log($"[GameDataRegistry] Loaded 15 vanilla DBs: Items={Items?.Count ?? 0}, Recipes={Recipes?.Count ?? 0}, " +
                      $"NPCs={NPCs.Count}, Projectiles={Projectiles.Count}, Buffs={Buffs.Count}, " +
                      $"Prefixes={Prefixes.Count}, Tiles={Tiles.Count}, Walls={Walls.Count}, " +
                      $"Mounts={Mounts.Count}, Wings={Wings.Count}, ArmorSets={_armorSets.Count}, " +
                      $"Shops={Shops.Count}, TileObjects={TileObjects.Count}, NpcDrops={NpcDrops.NpcCount}, " +
                      $"Shimmer={Shimmer.Count}");
        }

        private static string ReadJsonText(TextAsset asset, string fallbackRelativePath)
        {
            if (asset != null)
                return asset.text;

            string fullPath = Path.Combine(Application.dataPath, fallbackRelativePath);
            return File.Exists(fullPath) ? File.ReadAllText(fullPath) : null;
        }

        private static void LoadCatalog<TDef, TRoot>(
            IdNameCatalog<TDef> target,
            TextAsset asset,
            string fallbackRelativePath,
            Func<TRoot, List<TDef>> listSelector)
            where TDef : class, IIdentifiableDefinition
            where TRoot : class
        {
            string jsonText = ReadJsonText(asset, fallbackRelativePath);
            if (string.IsNullOrEmpty(jsonText))
            {
                target.Populate(null);
                return;
            }

            TRoot root = JsonUtility.FromJson<TRoot>(jsonText);
            target.Populate(root != null ? listSelector(root) : null);
        }
    }
}
