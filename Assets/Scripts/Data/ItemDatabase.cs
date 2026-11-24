using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace TerrariaMod.Data
{
    [Serializable]
    public struct HeldItemGrip
    {
        // Normalized sprite coordinates from the lower left. (0, 0) uses the category default.
        public float x;
        public float y;
    }

    [Serializable]
    public class OpenItemReward
    {
        public int[] items;
        public int[] weights;
        public int chanceNumerator = 1;
        public int chanceDenominator = 1;
        public int minRolls = 1;
        public int maxRolls = 1;
        public int extraRollChance;
        public int minStack = 1;
        public int maxStack = 1;
        public int extraStackChance;
        public int extraStackMax;
        public int crimsonItemId;
        public int bonusStackRolls;
        public int bonusStackMax;
    }

    [Serializable]
    public class ItemDefinition
    {
        public int id;
        public OpenItemReward[] openRewards;
        public int openCoinNpcId;
        public string internalName;
        public string nameZh;
        public string nameEn;
        public string tooltipZh;

        public int holdStyle;
        public int useStyle;
        public bool channel;
        public bool accessory;
        public int useAnimation;
        public int useTime;
        public int maxStack = 1;

        public int pick;
        public int axe;
        public int hammer;
        public int tileBoost;
        public int createTile = -1;
        public int createWall;
        public int placeStyle;

        public int damage;
        public float knockBack;
        public int healLife;
        public int healMana;
        public bool potion;
        public bool consumable;
        public bool autoReuse;
        public bool useTurn;
        public float scale = 1f;

        public int defense;
        public int headSlot = -1;
        public int bodySlot = -1;
        public int legSlot = -1;
        public int wingSlot;
        public int shieldSlot;
        public int shoeSlot;
        public int mountType = -1;

        public int rare;
        public int shoot;
        public float shootSpeed;
        public int ammo;
        public int useAmmo;
        public int mana;
        public bool noUseGraphic;
        public bool noMelee;
        public int value;
        public bool vanity;
        public bool material;

        public int buffType;
        public int buffTime;
        public int crit;
        public int armorPenetration;

        public bool melee;
        public bool magic;
        public bool ranged;
        public bool summon;
        public bool sentry;

        public HeldItemGrip heldGrip;

        public bool UsesBowPose => internalName != null &&
            (internalName.EndsWith("Bow", StringComparison.OrdinalIgnoreCase) ||
             internalName.EndsWith("Repeater", StringComparison.OrdinalIgnoreCase) ||
             internalName == "BeesKnees");

        public bool UsesStaffPose => useStyle == 5 && (magic || summon || sentry) &&
            internalName != null && internalName.IndexOf("Staff", StringComparison.OrdinalIgnoreCase) >= 0;

        public bool UsesFirearmPose => useStyle == 5 && !UsesBowPose && !UsesStaffPose &&
            (useAmmo > 0 || (internalName != null &&
                internalName.EndsWith("Gun", StringComparison.OrdinalIgnoreCase)));
    }

    [Serializable]
    public class ItemDatabaseRoot
    {
        public string version;
        public int count;
        public List<ItemDefinition> items = new List<ItemDefinition>();
    }

    /// <summary>
    /// Data-driven item catalog loaded from Assets/Data/Items.json.
    /// Replaces hardcoded SetDefaults1-5 switch tables for easy gameplay modding.
    /// </summary>
    public class ItemDatabase
    {
        private readonly Dictionary<int, ItemDefinition> _byId = new Dictionary<int, ItemDefinition>();
        private readonly Dictionary<string, ItemDefinition> _byName = new Dictionary<string, ItemDefinition>(StringComparer.OrdinalIgnoreCase);

        public string SourceVersion { get; private set; }
        public int Count => _byId.Count;

        public void LoadFromJson(string jsonText)
        {
            _byId.Clear();
            _byName.Clear();

            ItemDatabaseRoot root = JsonConvert.DeserializeObject<ItemDatabaseRoot>(jsonText);
            if (root == null || root.items == null)
                return;

            SourceVersion = root.version;
            for (int i = 0; i < root.items.Count; i++)
            {
                ItemDefinition item = root.items[i];
                if (item == null || item.id <= 0)
                    continue;

                // Items.json omits maxStack for most items; Terraria 1.4.4+ uses 9999 for stackables and 1 for gear.
                NormalizeLoadedDefaults(item);

                _byId[item.id] = item;
                if (!string.IsNullOrEmpty(item.internalName))
                    _byName[item.internalName] = item;
            }
        }

        /// <summary>
        /// Applies vanilla 1.4.4+ default stack caps omitted from compact JSON entries.
        /// </summary>
        public static void NormalizeLoadedDefaults(ItemDefinition item)
        {
            if (item == null) return;
            if (item.id == ID.ItemID.MinecartTrack && item.createTile < 0)
                item.createTile = ID.TileID.MinecartTrack;
            if (item.id == ID.ItemID.UmbrellaHat)
                item.vanity = false;

            // Fill vanilla potion flags & buff bindings omitted from compact Items.json entries
            switch (item.id)
            {
                case ID.ItemID.LesserHealingPotion:
                case ID.ItemID.HealingPotion:
                    item.potion = true;
                    item.consumable = true;
                    break;
                case ID.ItemID.RegenerationPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.Regeneration; item.buffTime = 28800; }
                    break;
                case ID.ItemID.SwiftnessPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.Swiftness; item.buffTime = 28800; }
                    break;
                case ID.ItemID.GillsPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.Gills; item.buffTime = 14400; }
                    break;
                case ID.ItemID.IronskinPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.Ironskin; item.buffTime = 28800; }
                    break;
                case ID.ItemID.ManaRegenerationPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.ManaRegeneration; item.buffTime = 28800; }
                    break;
                case ID.ItemID.FeatherfallPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.Featherfall; item.buffTime = 36000; }
                    break;
                case ID.ItemID.ShinePotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.Shine; item.buffTime = 36000; }
                    break;
                case ID.ItemID.NightOwlPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.NightOwl; item.buffTime = 36000; }
                    break;
                case ID.ItemID.ArcheryPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.Archery; item.buffTime = 28800; }
                    break;
                case ID.ItemID.GravitationPotion:
                    item.consumable = true;
                    if (item.buffType <= 0) { item.buffType = ID.BuffID.Gravitation; item.buffTime = 10800; }
                    break;
            }
            if (item.headSlot < 0)
            {
                switch (item.id)
                {
                    case ID.ItemID.CopperHelmet: item.headSlot = 1; item.defense = Math.Max(item.defense, 1); break;
                    case ID.ItemID.IronHelmet: item.headSlot = 2; item.defense = Math.Max(item.defense, 2); break;
                    case ID.ItemID.SilverHelmet: item.headSlot = 3; item.defense = Math.Max(item.defense, 3); break;
                    case ID.ItemID.GoldHelmet: item.headSlot = 4; item.defense = Math.Max(item.defense, 4); break;
                    case ID.ItemID.TinHelmet: item.headSlot = 51; item.defense = Math.Max(item.defense, 2); break;
                    case ID.ItemID.LeadHelmet: item.headSlot = 52; item.defense = Math.Max(item.defense, 3); break;
                    case ID.ItemID.TungstenHelmet: item.headSlot = 53; item.defense = Math.Max(item.defense, 4); break;
                    case ID.ItemID.PlatinumHelmet: item.headSlot = 54; item.defense = Math.Max(item.defense, 5); break;
                }
            }
            if (item.maxStack > 1) return;
            bool nonStackableGear =
                (item.damage > 0 && !item.consumable) ||
                item.pick > 0 || item.axe > 0 || item.hammer > 0 ||
                item.accessory || item.headSlot >= 0 || item.bodySlot >= 0 || item.legSlot >= 0;
            if (!nonStackableGear)
                item.maxStack = 9999;
        }

        public void LoadFromFile(string filePath)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("Items.json not found", filePath);

            LoadFromJson(File.ReadAllText(filePath));
        }

        public bool TryGet(int id, out ItemDefinition def) => _byId.TryGetValue(id, out def);

        public bool TryGetByInternalName(string internalName, out ItemDefinition def)
        {
            if (string.IsNullOrEmpty(internalName))
            {
                def = null;
                return false;
            }
            return _byName.TryGetValue(internalName, out def);
        }

        public void RegisterOrOverride(ItemDefinition customItem)
        {
            if (customItem == null || customItem.id <= 0)
                throw new ArgumentException("ItemDefinition must have a positive id.");

            _byId[customItem.id] = customItem;
            if (!string.IsNullOrEmpty(customItem.internalName))
                _byName[customItem.internalName] = customItem;
        }
    }
}
