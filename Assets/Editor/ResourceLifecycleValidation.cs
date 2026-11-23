using System;
using System.Collections;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.Player;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TerrariaMod.Editor
{
    public static class ResourceLifecycleValidation
    {
        private static bool _running;

        [MenuItem("TerrariaMod/Validation/Runtime Resource Lifecycle (Play Mode)")]
        public static void Validate()
        {
            var host = Object.FindAnyObjectByType<GameBootstrap>();
            Require(Application.isPlaying && host != null, "Open PlayableLoop and enter Play Mode first.");
            Require(!_running, "Resource lifecycle validation is already running.");
            host.StartCoroutine(Run());
        }

        private static IEnumerator Run()
        {
            _running = true;
            var texture = new Texture2D(108, 72) { name = "LifecycleValidationTexture" };
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var cache = new RuntimeSpriteCache();
            var uiSprites = new UISpriteAssets();
            var otherUiSprites = new UISpriteAssets();
            var root = new GameObject("ResourceLifecycleValidation");
            try
            {
                var rect = new Rect(0, 0, 16, 16);
                var sprite = cache.GetOrCreate(texture, rect, Vector2.zero, 16f);
                Require(cache.GetOrCreate(texture, rect, Vector2.zero, 16f) == sprite, "Identical slices were duplicated.");
                var otherPivot = cache.GetOrCreate(texture, rect, Vector2.one, 16f);
                Require(otherPivot != sprite, "Different pivots must have distinct sprites.");
                var otherScale = cache.GetOrCreate(texture, rect, Vector2.zero, 32f);
                Require(otherScale != sprite, "Different pixel scales must have distinct sprites.");
                var border = new Vector4(1, 1, 1, 1);
                var bordered = cache.GetOrCreate(texture, rect, Vector2.zero, 16f, border, SpriteMeshType.FullRect);
                Require(bordered != sprite && bordered.border == border, "Sliced sprite border was lost or reused incorrectly.");
                Require(cache.GetOrCreate(texture, rect, Vector2.zero, 16f, border, SpriteMeshType.FullRect) == bordered,
                    "Identical bordered slices were duplicated.");
                var otherMesh = cache.GetOrCreate(texture, rect, Vector2.zero, 16f, default, SpriteMeshType.FullRect);
                Require(otherMesh != sprite, "Mesh type must be part of the sprite cache key.");
                cache.Dispose();
                cache.Dispose();
                yield return null;
                yield return null;
                Require(sprite == null && otherPivot == null && otherScale == null && bordered == null && otherMesh == null,
                    "Disposed slices survived.");
                Require(texture != null, "Disposing slices destroyed the borrowed texture.");

                foreach (string key in new[] { "LifecycleUI", "NPC_1", "NPC_2", "NPC_3", "NPC_21", "NPC_49", "NPC_5", "NPC_4", "Projectile_1", "Background_0", "Player_0_0", "Player_0_1", "Player_0_2", "Player_0_3", "Player_0_4", "Player_0_5", "Player_0_6", "Player_0_7", "Player_0_8", "Player_0_9", "Player_0_10", "Player_0_12", "Player_Hair_1" })
                    catalog.playerTextures.Add(new NamedTextureEntry { key = key, texture = texture });

                const string missingPath = "Assets/Resources/LifecycleValidationMissing.png";
                var uiFull = uiSprites.LoadSpriteAsset(catalog, "LifecycleUI", missingPath);
                var uiSlice = uiSprites.LoadSlicedSpriteAsset(catalog, "LifecycleUI", missingPath, border);
                var uiOtherBorder = uiSprites.LoadSlicedSpriteAsset(catalog, "LifecycleUI", missingPath, Vector4.zero);
                var uiSub = uiSprites.LoadSubSpriteAsset(catalog, "LifecycleUI", missingPath, 2, 4, 8, 10);
                var otherOwner = otherUiSprites.LoadSlicedSpriteAsset(catalog, "LifecycleUI", missingPath, border);
                var borrowed = uiSprites.LoadSpriteAsset(null, "Circle", "Assets/Resources/TouchControls/Circle.png");
                Require(borrowed != null, "Touch sprite asset is missing.");
                for (int i = 0; i < 5; i++)
                {
                    Require(uiSprites.LoadSpriteAsset(catalog, "LifecycleUI", missingPath) == uiFull, "UI whole sprite was duplicated.");
                    Require(uiSprites.LoadSlicedSpriteAsset(catalog, "LifecycleUI", missingPath, border) == uiSlice, "UI panel sprite was duplicated.");
                    Require(uiSprites.LoadSubSpriteAsset(catalog, "LifecycleUI", missingPath, 2, 4, 8, 10) == uiSub, "UI sub-sprite was duplicated.");
                }
                Require(uiSlice != uiOtherBorder && uiSlice.border == border, "UI borders did not remain distinct.");
                Require(uiSub.rect == new Rect(2, 58, 8, 10), "Top-origin UI sub-sprite coordinates changed.");
                uiSprites.Dispose();
                yield return null;
                yield return null;
                Require(uiFull == null && uiSlice == null && uiSub == null && uiOtherBorder == null, "UI generated sprites survived disposal.");
                Require(otherOwner != null && borrowed != null && texture != null, "UI disposal destroyed borrowed or another owner's resources.");
                otherUiSprites.Dispose();
                yield return null;
                yield return null;
                var enemies = root.AddComponent<EnemyManager>();
                enemies.Initialize(null, null, null, catalog);
                var enemySprites = FindSprites(texture);
                Require(enemySprites.Count > 0, "Enemy initialization did not create any slices.");
                for (int i = 0; i < 5; i++) enemies.Initialize(null, null, null, catalog);
                Require(FindSprites(texture).SetEquals(enemySprites), "World rebinding duplicated enemy slices.");

                var townObject = new GameObject("ValidationTownNpc");
                townObject.transform.SetParent(root.transform, false);
                var townNpc = townObject.AddComponent<TownNpcEntity>();
                var playerObject = new GameObject("ValidationPlayer");
                playerObject.transform.SetParent(root.transform, false);
                var player = playerObject.AddComponent<PlayerController2D>();
                var world = new WorldMap(32, 64);
                townNpc.Initialize(world, catalog);
                player.Initialize(null, null, catalog);
                var allSprites = FindSprites(texture);
                for (int i = 0; i < 5; i++)
                {
                    townNpc.Initialize(world, catalog);
                    player.Initialize(null, null, catalog);
                }
                Require(FindSprites(texture).SetEquals(allSprites), "Character rebinding duplicated slices.");
                Require(townObject.transform.childCount == 1 && playerObject.transform.childCount == 1,
                    "Character rebinding duplicated the visual hierarchy.");

                var chunkObject = new GameObject("ValidationChunk");
                chunkObject.transform.SetParent(root.transform, false);
                var chunk = chunkObject.AddComponent<TerrariaChunkRenderer>();
                chunk.Initialize();
                var filters = chunkObject.GetComponentsInChildren<MeshFilter>(true);
                Require(filters.Length == 6, "Chunk did not create all six layers.");
                var meshes = new List<Mesh>();
                foreach (var filter in filters) meshes.Add(filter.sharedMesh);
                chunk.Recycle();
                foreach (var mesh in meshes) Require(mesh != null, "Recycling destroyed a reusable mesh.");

                var background = root.AddComponent<TerrariaParallaxBackground>();
                background.Initialize(new WorldMap(32, 64), catalog, null);
                var materials = new List<Material>();
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                    if (!meshes.Contains(filter.sharedMesh)) meshes.Add(filter.sharedMesh);
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    if (renderer.sharedMaterial != null) materials.Add(renderer.sharedMaterial);
                Require(materials.Count > 0, "Background did not create materials.");

                var previousMaterials = new HashSet<Material>(Resources.FindObjectsOfTypeAll<Material>());
                var controller = root.AddComponent<TerrariaWorldController>();
                controller.Initialize(new WorldMap(32, 64), catalog, null, null);
                foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
                    if (!previousMaterials.Contains(material)) materials.Add(material);

                Object.Destroy(root);
                yield return null;
                yield return null;
                foreach (var generated in allSprites) Require(generated == null, "Character or enemy slice survived owner destruction.");
                foreach (var mesh in meshes) Require(mesh == null, "Dynamic mesh survived owner destruction.");
                foreach (var material in materials) Require(material == null, "Dynamic material survived owner destruction.");
                Require(texture != null && Texture2D.whiteTexture != null, "Shared textures were destroyed.");
                Debug.Log("[ResourceLifecycleValidation] PASS: sprite reuse, UI ownership, repeated character initialization, mesh recycling and owned-resource destruction.");
            }
            finally
            {
                cache.Dispose();
                uiSprites.Dispose();
                otherUiSprites.Dispose();
                if (root != null) Object.Destroy(root);
                Object.Destroy(catalog);
                Object.Destroy(texture);
                _running = false;
            }
        }

        private static HashSet<Sprite> FindSprites(Texture2D texture)
        {
            var sprites = new HashSet<Sprite>();
            foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>())
                if (sprite.texture == texture) sprites.Add(sprite);
            return sprites;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
