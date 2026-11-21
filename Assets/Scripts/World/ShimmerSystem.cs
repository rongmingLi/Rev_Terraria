using System.Collections.Generic;
using TerrariaMod.Data;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla-aligned Shimmer transmutation & recipe decrafting (Terraria.GameContent.ShimmerTransforms).
    /// </summary>
    public static class ShimmerSystem
    {
        public static bool TryTransformOrDecraft(
            int itemId,
            int stack,
            out int directResultId,
            out int directResultStack,
            out int consumedStack,
            List<(int itemId, int stack)> decraftOutputs)
        {
            directResultId = 0;
            directResultStack = 0;
            consumedStack = 0;
            decraftOutputs?.Clear();

            if (!GameDataRegistry.IsInitialized || itemId <= 0 || stack <= 0)
                return false;

            int direct = GameDataRegistry.Shimmer.GetTransformTarget(itemId);
            if (direct > 0)
            {
                directResultId = direct;
                directResultStack = stack;
                consumedStack = stack;
                return true;
            }

            if (GameDataRegistry.Recipes == null || decraftOutputs == null)
                return false;

            int lookupId = GameDataRegistry.Shimmer.GetDecraftLookupId(itemId);
            var recipes = GameDataRegistry.Recipes.AllRecipes;
            for (int i = 0; i < recipes.Count; i++)
            {
                var r = recipes[i];
                if (r == null || r.result != lookupId || r.stack <= 0 || r.ingredients == null || r.ingredients.Count == 0)
                    continue;
                if (stack < r.stack)
                    continue;

                int batches = stack / r.stack;
                consumedStack = batches * r.stack;
                for (int k = 0; k < r.ingredients.Count; k++)
                {
                    var ing = r.ingredients[k];
                    if (ing.id > 0 && ing.stack > 0)
                        decraftOutputs.Add((ing.id, ing.stack * batches));
                }
                return decraftOutputs.Count > 0;
            }

            return false;
        }
    }
}
