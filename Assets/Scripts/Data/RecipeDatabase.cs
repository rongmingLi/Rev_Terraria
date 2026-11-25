using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Data
{
    [Serializable]
    public class RecipeIngredient
    {
        public int id;
        public int stack = 1;
    }

    [Serializable]
    public class RecipeDefinition
    {
        public int result;
        public int stack = 1;
        public List<RecipeIngredient> ingredients = new List<RecipeIngredient>();
        public List<int> tiles = new List<int>();
        public List<string> groups = new List<string>();
        public bool needWater;
        public bool needHoney;
        public bool needLava;
    }

    [Serializable]
    public class RecipeDatabaseRoot
    {
        public string version;
        public int count;
        [Newtonsoft.Json.JsonProperty] public Dictionary<string, int[]> groups { get; set; }
        [Newtonsoft.Json.JsonProperty] public Dictionary<string, string> groupNamesZh { get; set; }
        public List<RecipeDefinition> recipes = new List<RecipeDefinition>();
    }

    /// <summary>
    /// Vanilla-aligned crafting recipe catalog + Player.AdjTiles / liquid environment scanner.
    /// Loads Assets/Data/Recipes.json (extracted 1:1 from Terraria v1.4.5.6.4 Recipe.SetupRecipes).
    /// </summary>
    public class RecipeDatabase
    {
        public const int AdjRangeX = 4;
        public const int AdjRangeY = 3;

        private Dictionary<string, int[]> _groups;
        private Dictionary<string, string> _groupNamesZh;
        private readonly HashSet<int> _materialIds = new HashSet<int>();
        public bool IsMaterial(int itemId) => _materialIds.Contains(itemId);
        private readonly List<RecipeDefinition> _recipes = new List<RecipeDefinition>();
        private readonly Dictionary<int, int> _tempCounts = new Dictionary<int, int>();

        public IReadOnlyList<RecipeDefinition> AllRecipes => _recipes;
        public int Count => _recipes.Count;
        public string Version { get; private set; } = "unknown";

        public void LoadFromFile(string path)
        {
            if (!File.Exists(path))
            {
                Debug.LogError($"[RecipeDatabase] File not found: {path}");
                return;
            }
            LoadFromJson(File.ReadAllText(path));
        }

        public void LoadFromJson(string json)
        {
            _recipes.Clear();
            _materialIds.Clear();
            var root = JsonConvert.DeserializeObject<RecipeDatabaseRoot>(json);
            if (root == null || root.recipes == null)
            {
                Debug.LogError("[RecipeDatabase] Failed to parse Recipes.json");
                return;
            }
            _groups = root.groups;
            _groupNamesZh = root.groupNamesZh;
            Version = root.version;
            _recipes.AddRange(root.recipes);
            foreach (var recipe in _recipes)
            {
                if (recipe?.ingredients == null) continue;
                foreach (var ingredient in recipe.ingredients)
                {
                    if (ingredient == null || ingredient.id <= 0) continue;
                    _materialIds.Add(ingredient.id);
                    var group = GetGroupIdsForIngredient(recipe, ingredient.id);
                    if (group != null) _materialIds.UnionWith(group);
                }
            }
        }

        public static void UpdateCraftingEnvironment(
            WorldMap world,
            Vector2 playerCenter,
            HashSet<int> adjTiles,
            out bool nearWater,
            out bool nearHoney,
            out bool nearLava)
        {
            adjTiles.Clear();
            nearWater = false;
            nearHoney = false;
            nearLava = false;

            if (world == null) return;

            int cx = WorldMap.WorldToTileX(playerCenter.x);
            int cy = WorldMap.WorldToTileY(playerCenter.y);

            for (int y = cy - AdjRangeY; y <= cy + AdjRangeY; y++)
            {
                for (int x = cx - AdjRangeX; x <= cx + AdjRangeX; x++)
                {
                    if (!world.InBounds(x, y)) continue;

                    int idx = world.Index(x, y);
                    if (world.Liquid[idx] > 0)
                    {
                        byte lt = world.LiquidType[idx];
                        if (lt == LiquidSim.LiquidWater) nearWater = true;
                        else if (lt == LiquidSim.LiquidLava) nearLava = true;
                        else if (lt == LiquidSim.LiquidHoney) nearHoney = true;
                    }

                    if (!world.IsActive(x, y)) continue;
                    ushort type = world.TileType[idx];
                    adjTiles.Add(type);

                    // Vanilla station equivalences (Player.AdjTiles)
                    if (type == TileID.Hellforge)
                    {
                        adjTiles.Add(TileID.Furnaces);
                    }
                    else if (type == TileID.AdamantiteForge)
                    {
                        adjTiles.Add(TileID.Hellforge);
                        adjTiles.Add(TileID.Furnaces);
                    }
                    else if (type == TileID.MythrilAnvil)
                    {
                        adjTiles.Add(TileID.Anvils);
                    }
                    else if (type == TileID.HeavyWorkBench)
                    {
                        adjTiles.Add(TileID.WorkBenches);
                    }
                    else if (type == TileID.AlchemyTable)
                    {
                        adjTiles.Add(TileID.Bottles);
                    }
                    else if (type == TileID.Sinks)
                    {
                        nearWater = true;
                    }
                }
            }
        }

        private string GetIngredientGroup(RecipeDefinition recipe, int ingredientId)
        {
            if (recipe.groups == null || _groups == null) return null;
            foreach (string group in recipe.groups)
                if (_groups.TryGetValue(group, out var ids) && ids != null && Array.IndexOf(ids, ingredientId) >= 0)
                    return group;
            return null;
        }

        public int[] GetGroupIdsForIngredient(RecipeDefinition recipe, int ingredientId)
        {
            string group = GetIngredientGroup(recipe, ingredientId);
            return group == null ? null : _groups[group];
        }

        public string GetGroupDisplayName(RecipeDefinition recipe, int ingredientId)
        {
            string group = GetIngredientGroup(recipe, ingredientId);
            return group != null && _groupNamesZh != null && _groupNamesZh.TryGetValue(group, out var name) ? name : group;
        }

        public int GetAvailableIngredientCount(RecipeDefinition recipe, RecipeIngredient ing, Dictionary<int, int> invCounts)
        {
            int[] groupIds = GetGroupIdsForIngredient(recipe, ing.id);
            if (groupIds != null)
            {
                int sum = 0;
                for (int i = 0; i < groupIds.Length; i++)
                {
                    if (invCounts.TryGetValue(groupIds[i], out int c))
                        sum += c;
                }
                return sum;
            }
            return invCounts.TryGetValue(ing.id, out int count) ? count : 0;
        }

        public bool MeetsConditions(RecipeDefinition recipe, HashSet<int> adjTiles, bool nearWater, bool nearHoney, bool nearLava)
        {
            if (recipe.needWater && !nearWater) return false;
            if (recipe.needHoney && !nearHoney) return false;
            if (recipe.needLava && !nearLava) return false;

            if (recipe.tiles != null)
            {
                for (int i = 0; i < recipe.tiles.Count; i++)
                {
                    if (!adjTiles.Contains(recipe.tiles[i]))
                        return false;
                }
            }
            return true;
        }

        public bool CanCraft(RecipeDefinition recipe, Dictionary<int, int> invCounts, HashSet<int> adjTiles, bool nearWater, bool nearHoney, bool nearLava)
        {
            if (recipe == null || !MeetsConditions(recipe, adjTiles, nearWater, nearHoney, nearLava))
                return false;

            if (recipe.ingredients == null || recipe.ingredients.Count == 0)
                return false;

            for (int i = 0; i < recipe.ingredients.Count; i++)
            {
                var ing = recipe.ingredients[i];
                if (ing == null || ing.stack <= 0) return false;
                int[] group = GetGroupIdsForIngredient(recipe, ing.id);
                long required = ing.stack;
                for (int j = 0; j < i; j++)
                {
                    var previous = recipe.ingredients[j];
                    if (previous.id == ing.id || (group != null && Array.IndexOf(group, previous.id) >= 0))
                        required += previous.stack;
                }
                if (GetAvailableIngredientCount(recipe, ing, invCounts) < required) return false;
            }
            return true;
        }

        public void FindRecipes(
            InventoryModel inventory,
            HashSet<int> adjTiles,
            bool nearWater,
            bool nearHoney,
            bool nearLava,
            List<int> outAvailableIndices)
        {
            outAvailableIndices.Clear();
            if (inventory == null) return;

            inventory.PopulateCounts(_tempCounts);
            for (int i = 0; i < _recipes.Count; i++)
            {
                if (CanCraft(_recipes[i], _tempCounts, adjTiles, nearWater, nearHoney, nearLava))
                    outAvailableIndices.Add(i);
            }
        }

        public bool CraftRecipe(int recipeIndex, InventoryModel inventory, HashSet<int> adjTiles, bool nearWater, bool nearHoney, bool nearLava)
        {
            if (inventory == null || recipeIndex < 0 || recipeIndex >= _recipes.Count)
                return false;

            var recipe = _recipes[recipeIndex];
            inventory.PopulateCounts(_tempCounts);
            if (!CanCraft(recipe, _tempCounts, adjTiles, nearWater, nearHoney, nearLava))
                return false;

            return inventory.TryCraft(this, recipe);
        }

        public static string FormatRequirements(RecipeDefinition recipe)
        {
            if (recipe == null) return "徒手";
            var parts = new List<string>();
            if (recipe.tiles != null)
            {
                for (int i = 0; i < recipe.tiles.Count; i++)
                    parts.Add(GetTileStationName(recipe.tiles[i]));
            }
            if (recipe.needWater) parts.Add("水边");
            if (recipe.needHoney) parts.Add("蜂蜜旁");
            if (recipe.needLava) parts.Add("熔岩旁");
            return parts.Count > 0 ? string.Join(" + ", parts) : "徒手";
        }

        private static string GetTileStationName(int tileId)
        {
            switch (tileId)
            {
                case TileID.WorkBenches: return "工作台";
                case TileID.Furnaces: return "熔炉";
                case TileID.Anvils: return "铁/铅砧";
                case TileID.Bottles: return "放置的瓶子/炼药桌";
                case TileID.Tables: return "桌子";
                case TileID.Chairs: return "椅子";
                case TileID.Sawmill: return "锯木机";
                case TileID.Loom: return "织布机";
                case TileID.CookingPots: return "烹饪锅";
                case TileID.DemonAltar: return "恶魔/猩红祭坛";
                case TileID.Hellforge: return "地狱熔炉";
                case TileID.MythrilAnvil: return "秘银/山铜砧";
                case TileID.AdamantiteForge: return "精金/钛金熔炉";
                case TileID.TinkerersWorkbench: return "工匠作坊";
                case TileID.HeavyWorkBench: return "重型工作台";
                case TileID.DyeVat: return "染缸";
                case TileID.Kegs: return "酒桶";
                default: return $"制作台#{tileId}";
            }
        }
    }
}
