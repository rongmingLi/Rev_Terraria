using System;
using System.Collections.Generic;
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
                    existing.npcsJson == null ||
                    existing.projectilesJson == null ||
                    existing.buffsJson == null ||
                    existing.prefixesJson == null ||
                    existing.tilesJson == null ||
                    existing.wallsJson == null ||
                    existing.mountsJson == null ||
                    existing.npcDropsJson == null ||
                    existing.wingsJson == null ||
                    existing.armorSetsJson == null ||
                    existing.shopsJson == null ||
                    existing.tileObjectsJson == null ||
                    existing.shimmerTransformsJson == null ||
                    existing.GetPlayerTexture("Player_Hair_1") == null ||
                    existing.GetPlayerTexture("Tree_Tops_0") == null ||
                    existing.GetPlayerTexture("Background_7") == null ||
                    existing.GetPlayerTexture("TileCracks") == null ||
                    existing.GetPlayerTexture("Mount_Minecart") == null ||
                    existing.GetPlayerTexture("Wires") == null ||
                    existing.GetPlayerTexture("Wires4") == null ||
                    existing.GetPlayerTexture("Actuator") == null ||
                    existing.GetPlayerTexture("Chain") == null ||
                    existing.GetPlayerTexture("Armor_Head_1") == null ||
                    existing.GetPlayerTexture("Armor_Legs_1") == null ||
                    existing.GetPlayerTexture("Buff_353") == null ||
                    existing.GetPlayerTexture("NPC_50") == null)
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
            catalog.npcsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/NPCs.json");
            catalog.projectilesJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Projectiles.json");
            catalog.buffsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Buffs.json");
            catalog.prefixesJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Prefixes.json");
            catalog.tilesJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Tiles.json");
            catalog.wallsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Walls.json");
            catalog.mountsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Mounts.json");
            catalog.npcDropsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/NPCDrops.json");
            catalog.wingsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Wings.json");
            catalog.armorSetsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/ArmorSets.json");
            catalog.shopsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Shops.json");
            catalog.tileObjectsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/TileObjects.json");
            catalog.shimmerTransformsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/ShimmerTransforms.json");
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
            var addedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddNamedTexture(string key, string assetPath)
            {
                if (string.IsNullOrEmpty(key) || !addedKeys.Add(key)) return;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath.Replace('\\', '/'));
                if (tex != null)
                    catalog.playerTextures.Add(new NamedTextureEntry { key = key, texture = tex });
                else
                    addedKeys.Remove(key);
            }

            void AddDirectoryPattern(string dir, string searchPattern, string keyRegex = null)
            {
                if (!Directory.Exists(dir)) return;
                string[] files = Directory.GetFiles(dir, searchPattern);
                Array.Sort(files, StringComparer.Ordinal);
                for (int i = 0; i < files.Length; i++)
                {
                    string key = Path.GetFileNameWithoutExtension(files[i]);
                    if (keyRegex != null && !Regex.IsMatch(key, keyRegex)) continue;
                    AddNamedTexture(key, files[i]);
                }
            }

            AddDirectoryPattern("Assets/Sprites/Player", "Player_0_*.png");
            AddDirectoryPattern("Assets/Sprites/Player", "Player_0x*.png");
            AddDirectoryPattern("Assets/Sprites/Player", "Player_Hair_*.png", @"^Player_Hair_([1-9]|1[0-9])$");
            AddDirectoryPattern("Assets/Sprites/Player", "Mount_*.png");
            AddDirectoryPattern("Assets/Sprites/Player", "Wings_*.png", @"^Wings_\d+$");
            AddDirectoryPattern("Assets/Sprites/Player", "Armor_Head_*.png", @"^Armor_Head_\d+$");
            AddDirectoryPattern("Assets/Sprites/Player", "Armor_Legs_*.png", @"^Armor_Legs_\d+$");
            AddDirectoryPattern("Assets/Sprites/Trees", "Tree_*.png");

            if (Directory.Exists("Assets/Sprites/Background"))
            {
                int[] bgIds = { 0, 1, 2, 3, 4, 5, 7, 9, 11, 55 };
                for (int i = 0; i < bgIds.Length; i++)
                {
                    string key = $"Background_{bgIds[i]}";
                    AddNamedTexture(key, $"Assets/Sprites/Background/{key}.png");
                }
            }

            AddNamedTexture("TileCracks", "Assets/Sprites/Standalone/TileCracks.png");

            string[] liquidKeys = { "Liquid_0", "Liquid_1", "Liquid_11", "Liquid_14" };
            for (int i = 0; i < liquidKeys.Length; i++)
                AddNamedTexture(liquidKeys[i], $"Assets/Sprites/Standalone/{liquidKeys[i]}.png");

            string[] wiringKeys = { "Wires", "Wires2", "Wires3", "Wires4", "WiresNew", "Actuator" };
            for (int i = 0; i < wiringKeys.Length; i++)
                AddNamedTexture(wiringKeys[i], $"Assets/Sprites/Standalone/{wiringKeys[i]}.png");

            AddNamedTexture("Chain", "Assets/Sprites/Projectile/Chain.png");
            AddDirectoryPattern("Assets/Sprites/NPC", "NPC_*.png", @"^NPC_\d+$");
            AddDirectoryPattern("Assets/Sprites/Projectile", "Projectile_*.png", @"^Projectile_\d+$");
            AddDirectoryPattern("Assets/Sprites/Buff", "Buff_*.png", @"^Buff_\d+$");

            string[] uiAndExtraPaths =
            {
                "Dust|Assets/Sprites/Standalone/Dust.png",
                "Extra_37|Assets/Sprites/Standalone/Extra_37.png",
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
                "NPC_Head_Boss_0|Assets/Sprites/MiniMap/NPC_Head_Boss_0.png"
            };
            for (int i = 0; i < uiAndExtraPaths.Length; i++)
            {
                var parts = uiAndExtraPaths[i].Split('|');
                AddNamedTexture(parts[0], parts[1]);
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TerrariaMod] Catalog indexed: tiles={catalog.tileTextures.Count}, walls={catalog.wallTextures.Count}, items={catalog.itemSprites.Count}, namedTextures={catalog.playerTextures.Count}");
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
