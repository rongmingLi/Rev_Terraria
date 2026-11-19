using System;
using System.IO;
using System.Text.RegularExpressions;
using TerrariaMod.Core;
using TerrariaMod.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TerrariaMod.Editor
{
    /// <summary>
    /// Builds Assets/Resources/GameContentCatalog.asset and Assets/Scenes/PlayableLoop.unity
    /// cleanly for Phase 3 playable loop verification in Editor and runtime builds.
    /// </summary>
    [InitializeOnLoad]
    public static class Phase3Setup
    {
        private const string CatalogPath = "Assets/Resources/GameContentCatalog.asset";
        private const string ScenePath = "Assets/Scenes/PlayableLoop.unity";

        static Phase3Setup()
        {
            EditorApplication.delayCall += EnsureSetupOnFirstOpen;
        }

        private static void EnsureSetupOnFirstOpen()
        {
            if (Application.isBatchMode) return;
            bool needCatalog = !File.Exists(CatalogPath);
            if (!needCatalog)
            {
                var existing = AssetDatabase.LoadAssetAtPath<GameContentCatalog>(CatalogPath);
                if (existing == null ||
                    existing.GetPlayerTexture("Player_Hair_1") == null ||
                    existing.GetPlayerTexture("Tree_Tops_0") == null ||
                    existing.GetPlayerTexture("Background_7") == null ||
                    existing.GetPlayerTexture("TileCracks") == null)
                    needCatalog = true;
            }
            bool needScene = !File.Exists(ScenePath);
            if (!needCatalog && !needScene) return;

            if (needCatalog) BuildCatalog();
            if (needScene)
            {
                BuildPlayableScene();
                EditorSceneManager.OpenScene(ScenePath);
            }
        }

        [MenuItem("TerrariaMod/Build Phase 3 Scene & Catalog")]
        public static void BuildAllMenu()
        {
            BuildCatalog();
            BuildPlayableScene();
            Debug.Log("[TerrariaMod] Phase 3 Catalog and PlayableLoop scene built successfully.");
        }

        public static void BuildAllBatch()
        {
            BuildCatalog();
            BuildPlayableScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[TerrariaMod] Batchmode Phase 3 setup completed.");
        }

        public static GameContentCatalog BuildCatalog()
        {
            if (!Directory.Exists("Assets/Resources"))
                Directory.CreateDirectory("Assets/Resources");

            var catalog = AssetDatabase.LoadAssetAtPath<GameContentCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            catalog.itemsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Items.json");
            catalog.recipesJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Recipes.json");
            catalog.tutorialWorldBytes = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/tutorial/World.bytes");
            catalog.tutorialPlayerBytes = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/tutorial/Player.bytes");

            catalog.tileTextures.Clear();
            foreach (string path in Directory.GetFiles("Assets/Sprites/Tiles", "Tiles_*.png"))
            {
                string file = Path.GetFileName(path);
                var m = Regex.Match(file, @"^Tiles_(\d+)\.png$");
                if (!m.Success) continue;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path.Replace('\\', '/'));
                if (tex != null)
                    catalog.tileTextures.Add(new IntTextureEntry { id = int.Parse(m.Groups[1].Value), texture = tex });
            }

            catalog.wallTextures.Clear();
            foreach (string path in Directory.GetFiles("Assets/Sprites/Walls", "Wall_*.png"))
            {
                string file = Path.GetFileName(path);
                var m = Regex.Match(file, @"^Wall_(\d+)\.png$");
                if (!m.Success) continue;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path.Replace('\\', '/'));
                if (tex != null)
                    catalog.wallTextures.Add(new IntTextureEntry { id = int.Parse(m.Groups[1].Value), texture = tex });
            }

            catalog.itemSprites.Clear();
            foreach (string path in Directory.GetFiles("Assets/Sprites/Item", "Item_*.png"))
            {
                string file = Path.GetFileName(path);
                var m = Regex.Match(file, @"^Item_(\d+)(?:_.*)?\.png$");
                if (!m.Success) continue;
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path.Replace('\\', '/'));
                if (sprite != null)
                    catalog.itemSprites.Add(new IntSpriteEntry { id = int.Parse(m.Groups[1].Value), sprite = sprite });
            }

            catalog.playerTextures.Clear();
            foreach (string path in Directory.GetFiles("Assets/Sprites/Player", "Player_0_*.png"))
            {
                string key = Path.GetFileNameWithoutExtension(path);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path.Replace('\\', '/'));
                if (tex != null)
                    catalog.playerTextures.Add(new NamedTextureEntry { key = key, texture = tex });
            }
            foreach (string path in Directory.GetFiles("Assets/Sprites/Player", "Player_Hair_*.png"))
            {
                string key = Path.GetFileNameWithoutExtension(path);
                if (!Regex.IsMatch(key, @"^Player_Hair_([1-9]|1[0-9])$")) continue;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path.Replace('\\', '/'));
                if (tex != null)
                    catalog.playerTextures.Add(new NamedTextureEntry { key = key, texture = tex });
            }
            if (Directory.Exists("Assets/Sprites/Trees"))
            {
                foreach (string path in Directory.GetFiles("Assets/Sprites/Trees", "Tree_*.png"))
                {
                    string key = Path.GetFileNameWithoutExtension(path);
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path.Replace('\\', '/'));
                    if (tex != null)
                        catalog.playerTextures.Add(new NamedTextureEntry { key = key, texture = tex });
                }
            }
            if (Directory.Exists("Assets/Sprites/Background"))
            {
                int[] bgIds = { 0, 1, 2, 3, 4, 5, 7, 9, 11, 55 };
                for (int i = 0; i < bgIds.Length; i++)
                {
                    string key = $"Background_{bgIds[i]}";
                    string path = $"Assets/Sprites/Background/{key}.png";
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (tex != null)
                        catalog.playerTextures.Add(new NamedTextureEntry { key = key, texture = tex });
                }
            }
            var cracksTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sprites/Standalone/TileCracks.png");
            if (cracksTex != null)
                catalog.playerTextures.Add(new NamedTextureEntry { key = "TileCracks", texture = cracksTex });

            string[] liquidKeys = { "Liquid_0", "Liquid_1", "Liquid_11", "Liquid_14" };
            for (int i = 0; i < liquidKeys.Length; i++)
            {
                var ltex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Standalone/{liquidKeys[i]}.png");
                if (ltex != null)
                    catalog.playerTextures.Add(new NamedTextureEntry { key = liquidKeys[i], texture = ltex });
            }

            string[] combatPaths =
            {
                "NPC_1|Assets/Sprites/NPC/NPC_1.png",
                "NPC_2|Assets/Sprites/NPC/NPC_2.png",
                "NPC_3|Assets/Sprites/NPC/NPC_3.png",
                "NPC_4|Assets/Sprites/NPC/NPC_4.png",
                "NPC_5|Assets/Sprites/NPC/NPC_5.png",
                "NPC_17|Assets/Sprites/NPC/NPC_17.png",
                "NPC_21|Assets/Sprites/NPC/NPC_21.png",
                "NPC_22|Assets/Sprites/NPC/NPC_22.png",
                "NPC_49|Assets/Sprites/NPC/NPC_49.png",
                "Projectile_1|Assets/Sprites/Projectile/Projectile_1.png",
                "Projectile_13|Assets/Sprites/Projectile/Projectile_13.png",
                "Dust|Assets/Sprites/Standalone/Dust.png",
                "Bubble|Assets/Sprites/Standalone/Bubble.png",
                "Trash|Assets/Sprites/Standalone/Trash.png",
                "RecLeft|Assets/Sprites/Standalone/RecLeft.png",
                "RecRight|Assets/Sprites/Standalone/RecRight.png",
                "MiniMapFrame|Assets/Sprites/Standalone/MiniMapFrame.png",
                "Heart|Assets/Sprites/UI/Heart.png",
                "Heart2|Assets/Sprites/UI/Heart2.png",
                "Mana|Assets/Sprites/UI/Mana.png",
                "Extra_54|Assets/Sprites/UI/Extra_54.png",
                "Inventory_Back|Assets/Sprites/UI/Inventory_Back.png",
                "Inventory_Back3|Assets/Sprites/UI/Inventory_Back3.png",
                "Inventory_Back4|Assets/Sprites/UI/Inventory_Back4.png",
                "Inventory_Back5|Assets/Sprites/UI/Inventory_Back5.png",
                "Inventory_Back6|Assets/Sprites/UI/Inventory_Back6.png",
                "Inventory_Back7|Assets/Sprites/UI/Inventory_Back7.png",
                "Inventory_Back9|Assets/Sprites/UI/Inventory_Back9.png",
                "Inventory_Back10|Assets/Sprites/UI/Inventory_Back10.png",
                "Inventory_Back14|Assets/Sprites/UI/Inventory_Back14.png",
                "Inventory_Back17|Assets/Sprites/UI/Inventory_Back17.png",
                "UI_0x1b435035|Assets/Sprites/UI/UI_0x1b435035.png",
                "UI_0xd47e48ab|Assets/Sprites/UI/UI_0xd47e48ab.png",
                "UI_0xffee35bd|Assets/Sprites/UI/UI_0xffee35bd.png",
                "UI_0x7ae39604|Assets/Sprites/UI/UI_0x7ae39604.png",
                "UI_0x495a0dc1|Assets/Sprites/UI/UI_0x495a0dc1.png",
                "UI_0x53053df2|Assets/Sprites/UI/UI_0x53053df2.png",
                "UI_0xb99c0d31|Assets/Sprites/UI/UI_0xb99c0d31.png",
                "UI_0x0fbe0f5a|Assets/Sprites/UI/UI_0x0fbe0f5a.png",
                "UI_0x8ce2d91d|Assets/Sprites/UI/UI_0x8ce2d91d.png",
                "UI_0xdf41ab13|Assets/Sprites/UI/UI_0xdf41ab13.png",
                "UI_0x11486bd0|Assets/Sprites/UI/UI_0x11486bd0.png",
                "UI_0x33996138|Assets/Sprites/UI/UI_0x33996138.png",
                "UI_0xf1c173ae|Assets/Sprites/UI/UI_0xf1c173ae.png",
                "UI_0x2d636196|Assets/Sprites/UI/UI_0x2d636196.png",
                "UI_0xc6518b7d|Assets/Sprites/UI/UI_0xc6518b7d.png",
                "UI_0x381208f5|Assets/Sprites/UI/UI_0x381208f5.png",
                "Chat_Back|Assets/Sprites/UI/Chat_Back.png",
                "UI_0xb98f6ae3|Assets/Sprites/UI/UI_0xb98f6ae3.png",
                "UI_0x1a50b7ce|Assets/Sprites/UI/UI_0x1a50b7ce.png",
                "UI_0x03e64688|Assets/Sprites/UI/UI_0x03e64688.png",
                "UI_0x06cc406f|Assets/Sprites/UI/UI_0x06cc406f.png",
                "UI_0x21c812e0|Assets/Sprites/UI/UI_0x21c812e0.png",
                "UI_0xeb3fce89|Assets/Sprites/UI/UI_0xeb3fce89.png",
                "UI_0x494cb7d6|Assets/Sprites/UI/UI_0x494cb7d6.png",
                "UI_0x0eeccd06|Assets/Sprites/UI/UI_0x0eeccd06.png",
                "UI_0xbccc1116|Assets/Sprites/UI/UI_0xbccc1116.png",
                "Sun|Assets/Sprites/Standalone/Sun.png",
                "Moon_0|Assets/Sprites/Standalone/Moon_0.png",
                "MapBG1|Assets/Sprites/MapBG/MapBG1.png",
                "MapBG2|Assets/Sprites/MapBG/MapBG2.png",
                "NPC_Head_1|Assets/Sprites/MiniMap/NPC_Head_1.png",
                "NPC_Head_Boss_0|Assets/Sprites/MiniMap/NPC_Head_Boss_0.png",
                "Buff_2|Assets/Sprites/Buff/Buff_2.png",
                "Buff_3|Assets/Sprites/Buff/Buff_3.png",
                "Buff_5|Assets/Sprites/Buff/Buff_5.png",
                "Buff_6|Assets/Sprites/Buff/Buff_6.png",
                "Buff_11|Assets/Sprites/Buff/Buff_11.png",
                "Buff_12|Assets/Sprites/Buff/Buff_12.png",
                "Buff_20|Assets/Sprites/Buff/Buff_20.png",
                "Buff_21|Assets/Sprites/Buff/Buff_21.png",
                "Buff_24|Assets/Sprites/Buff/Buff_24.png",
                "Buff_26|Assets/Sprites/Buff/Buff_26.png",
                "Buff_87|Assets/Sprites/Buff/Buff_87.png",
                "Buff_89|Assets/Sprites/Buff/Buff_89.png",
                "Buff_94|Assets/Sprites/Buff/Buff_94.png",
                "Buff_113|Assets/Sprites/Buff/Buff_113.png",
                "Buff_206|Assets/Sprites/Buff/Buff_206.png",
                "Buff_207|Assets/Sprites/Buff/Buff_207.png"
            };
            for (int i = 0; i < combatPaths.Length; i++)
            {
                var parts = combatPaths[i].Split('|');
                var ctex = AssetDatabase.LoadAssetAtPath<Texture2D>(parts[1]);
                if (ctex != null)
                    catalog.playerTextures.Add(new NamedTextureEntry { key = parts[0], texture = ctex });
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TerrariaMod] Catalog indexed: tiles={catalog.tileTextures.Count}, walls={catalog.wallTextures.Count}, items={catalog.itemSprites.Count}, playerLayers={catalog.playerTextures.Count}");
            return catalog;
        }

        public static void BuildPlayableScene()
        {
            if (!Directory.Exists("Assets/Scenes"))
                Directory.CreateDirectory("Assets/Scenes");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 14f;
            cam.backgroundColor = new Color(0.39f, 0.62f, 0.94f, 1f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            var bootGo = new GameObject("GameBootstrap");
            var boot = bootGo.AddComponent<GameBootstrap>();
            boot.catalog = AssetDatabase.LoadAssetAtPath<GameContentCatalog>(CatalogPath);
            boot.mainCamera = cam;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log($"[TerrariaMod] Saved scene to {ScenePath} and registered in Build Settings.");
        }
    }
}
