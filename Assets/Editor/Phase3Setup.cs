using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.World;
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
                    existing.GetPlayerTexture("Background_42") == null ||
                    existing.GetPlayerTexture("Background_217") == null ||
                    existing.GetPlayerTexture("Cloud_0") == null ||
                    existing.GetPlayerTexture("Cloud_40") == null ||
                    existing.GetPlayerTexture("Star_0") == null ||
                    existing.GetPlayerTexture("Moon_8") == null ||
                    existing.GetPlayerTexture("Rain") == null ||
                    existing.GetPlayerTexture("Extra_286") == null ||
                    existing.GetPlayerTexture("Extra_287") == null ||
                    existing.biomeBackgrounds == null ||
                    existing.biomeBackgrounds.Count < 10 ||
                    existing.GetBiomeBackground(WorldBiome.Snow)?.farSurface?.name != "Background_35" ||
                    existing.GetBiomeBackground(WorldBiome.Mushroom)?.underground?.name != "Background_63" ||
                    existing.GetBiomeBackground(WorldBiome.Jungle)?.underground?.name != "Background_154" ||
                    existing.treeTextures == null ||
                    existing.treeTextures.Count < 7 ||
                    existing.GetPlayerTexture("TileCracks") == null ||
                    existing.GetPlayerTexture("Mount_Minecart") == null ||
                    existing.GetPlayerTexture("Wires") == null ||
                    existing.GetPlayerTexture("Wires4") == null ||
                    existing.GetPlayerTexture("Actuator") == null ||
                    existing.GetPlayerTexture("Chain") == null ||
                    existing.GetPlayerTexture("Armor_Head_1") == null ||
                    existing.GetPlayerTexture("Armor_Legs_1") == null ||
                    existing.GetPlayerTexture("Buff_353") == null ||
                    existing.GetPlayerTexture("NPC_50") == null ||
                    existing.GetPlayerTexture("NPC_22") == null ||
                    existing.GetPlayerTexture("NPC_Head_2") == null ||
                    existing.GetPlayerTexture("Arm_Bone") == null ||
                    existing.GetPlayerTexture("Waterfall_10") == null)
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

            AddDirectoryPattern("Assets/Sprites/Player", "Player_*_*.png", @"^Player_\d+_\d+$");
            AddDirectoryPattern("Assets/Sprites/Player", "Player_0x*.png");
            AddDirectoryPattern("Assets/Sprites/Player", "Player_Hair_*.png");
            AddDirectoryPattern("Assets/Sprites/Player", "Mount_*.png");
            AddDirectoryPattern("Assets/Sprites/Player", "Wings_*.png", @"^Wings_\d+$");
            AddDirectoryPattern("Assets/Sprites/Player", "Armor_Head_*.png", @"^Armor_Head_\d+$");
            AddDirectoryPattern("Assets/Sprites/Player", "Armor_Legs_*.png", @"^Armor_Legs_\d+$");
            AddDirectoryPattern("Assets/Sprites/Trees", "Tree_*.png");
            AddNamedTexture("Tiles_5_6", "Assets/Sprites/Tiles/Tiles_5_6.png");

            AddDirectoryPattern("Assets/Sprites/Background", "Background_*.png", @"^Background_\d+$");
            AddDirectoryPattern("Assets/Sprites/Clouds", "Cloud_*.png", @"^Cloud_\d+$");

            AddNamedTexture("TileCracks", "Assets/Sprites/Standalone/TileCracks.png");

            string[] liquidKeys = { "Liquid_0", "Liquid_1", "Liquid_11", "Liquid_14" };
            for (int i = 0; i < liquidKeys.Length; i++)
                AddNamedTexture(liquidKeys[i], $"Assets/Sprites/Standalone/{liquidKeys[i]}.png");

            AddDirectoryPattern("Assets/Sprites/Waterfall", "Waterfall_*.png", @"^Waterfall_\d+$");

            string[] wiringKeys = { "Wires", "Wires2", "Wires3", "Wires4", "WiresNew", "Actuator" };
            for (int i = 0; i < wiringKeys.Length; i++)
                AddNamedTexture(wiringKeys[i], $"Assets/Sprites/Standalone/{wiringKeys[i]}.png");

            AddNamedTexture("Chain", "Assets/Sprites/Projectile/Chain.png");
            AddDirectoryPattern("Assets/Sprites/NPC", "*.png");
            AddDirectoryPattern("Assets/Sprites/MiniMap", "NPC_Head_*.png");
            AddDirectoryPattern("Assets/Sprites/Projectile", "Projectile_*.png", @"^Projectile_\d+$");
            AddDirectoryPattern("Assets/Sprites/Buff", "Buff_*.png", @"^Buff_\d+$");

            // Map canonical NPC_<id> keys for all 40 Town NPCs, Town Pets, and Town Slimes
            // whose extracted sheets use hashed filenames (NPC_0x*.png).
            string[] townNpcAliases =
            {
                "NPC_17|Assets/Sprites/NPC/NPC_0x4a256a7c.png",  // Merchant
                "NPC_18|Assets/Sprites/NPC/NPC_0x4798d1b0.png",  // Nurse
                "NPC_19|Assets/Sprites/NPC/NPC_0xda10673d.png",  // Arms Dealer
                "NPC_20|Assets/Sprites/NPC/NPC_0x0cf37126.png",  // Dryad
                "NPC_22|Assets/Sprites/NPC/NPC_0xbfc7fa70.png",  // Guide
                "NPC_37|Assets/Sprites/NPC/NPC_0x4fe4e910.png",  // Old Man
                "NPC_38|Assets/Sprites/NPC/NPC_0xeb1acbb1.png",  // Demolitionist
                "NPC_54|Assets/Sprites/NPC/NPC_0xf2915874.png",  // Clothier
                "NPC_107|Assets/Sprites/NPC/NPC_0x1e6d5af7.png", // Goblin Tinkerer
                "NPC_108|Assets/Sprites/NPC/NPC_0xb27997b1.png", // Wizard
                "NPC_124|Assets/Sprites/NPC/NPC_0xae84e95e.png", // Mechanic
                "NPC_142|Assets/Sprites/NPC/NPC_0xd4826f3b.png", // Santa Claus
                "NPC_160|Assets/Sprites/NPC/NPC_0x66628b65.png", // Truffle
                "NPC_178|Assets/Sprites/NPC/NPC_0x756e65a9.png", // Steampunker
                "NPC_207|Assets/Sprites/NPC/NPC_0xc112014b.png", // Dye Trader
                "NPC_208|Assets/Sprites/NPC/NPC_0xebe5e9fe.png", // Party Girl
                "NPC_209|Assets/Sprites/NPC/NPC_0x3eccd5a4.png", // Cyborg
                "NPC_227|Assets/Sprites/NPC/NPC_0x31b31882.png", // Painter
                "NPC_228|Assets/Sprites/NPC/NPC_0xc5943cd5.png", // Witch Doctor
                "NPC_229|Assets/Sprites/NPC/NPC_0x051090a9.png", // Pirate
                "NPC_353|Assets/Sprites/NPC/NPC_0xa247fae3.png", // Stylist
                "NPC_368|Assets/Sprites/NPC/NPC_0x2cdce6ae.png", // Traveling Merchant
                "NPC_369|Assets/Sprites/NPC/NPC_0xb6caea07.png", // Angler
                "NPC_441|Assets/Sprites/NPC/NPC_0x1bb2d877.png", // Tax Collector
                "NPC_453|Assets/Sprites/NPC/NPC_0x24c042da.png", // Skeleton Merchant
                "NPC_550|Assets/Sprites/NPC/NPC_0x2376a678.png", // Tavernkeep
                "NPC_588|Assets/Sprites/NPC/NPC_0x02c4cb6a.png", // Golfer
                "NPC_633|Assets/Sprites/NPC/NPC_0xbeed2648.png", // Zoologist
                "NPC_637|Assets/Sprites/NPC/NPC_0xbfa75f29.png", // Cat
                "NPC_638|Assets/Sprites/NPC/NPC_0x511a0706.png", // Dog
                "NPC_656|Assets/Sprites/NPC/NPC_0x58f1e331.png", // Bunny
                "NPC_663|Assets/Sprites/NPC/NPC_0x4d0845a0.png", // Princess
                "NPC_670|Assets/Sprites/NPC/NPC_0x6070bbfa.png", // Nerdy Slime
                "NPC_678|Assets/Sprites/NPC/NPC_0xa0009861.png", // Cool Slime
                "NPC_679|Assets/Sprites/NPC/NPC_0xfbc84298.png", // Elder Slime
                "NPC_680|Assets/Sprites/NPC/NPC_0x34f7af6e.png", // Clumsy Slime
                "NPC_681|Assets/Sprites/NPC/NPC_0xedf2509b.png", // Diva Slime
                "NPC_682|Assets/Sprites/NPC/NPC_0x184855bf.png", // Surly Slime
                "NPC_683|Assets/Sprites/NPC/NPC_0xb4ade62a.png", // Mystic Slime
                "NPC_684|Assets/Sprites/NPC/NPC_0x352d1291.png"  // Squire Slime
            };
            for (int i = 0; i < townNpcAliases.Length; i++)
            {
                var parts = townNpcAliases[i].Split('|');
                AddNamedTexture(parts[0], parts[1]);
            }

            string[] uiAndExtraPaths =
            {
                "Dust|Assets/Sprites/Standalone/Dust.png",
                "Extra_37|Assets/Sprites/Standalone/Extra_37.png",
                "Extra_286|Assets/Sprites/Standalone/Extra_286.png",
                "Extra_287|Assets/Sprites/Standalone/Extra_287.png",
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
                "Sun2|Assets/Sprites/Standalone/Sun2.png",
                "Sun3|Assets/Sprites/Standalone/Sun3.png",
                "SunOrb|Assets/Sprites/Standalone/SunOrb.png",
                "Moon_0|Assets/Sprites/Standalone/Moon_0.png",
                "Moon_1|Assets/Sprites/Standalone/Moon_1.png",
                "Moon_2|Assets/Sprites/Standalone/Moon_2.png",
                "Moon_3|Assets/Sprites/Standalone/Moon_3.png",
                "Moon_4|Assets/Sprites/Standalone/Moon_4.png",
                "Moon_5|Assets/Sprites/Standalone/Moon_5.png",
                "Moon_6|Assets/Sprites/Standalone/Moon_6.png",
                "Moon_7|Assets/Sprites/Standalone/Moon_7.png",
                "Moon_8|Assets/Sprites/Standalone/Moon_8.png",
                "Moon_Pumpkin|Assets/Sprites/Standalone/Moon_Pumpkin.png",
                "Moon_Snow|Assets/Sprites/Standalone/Moon_Snow.png",
                "Moon_Smiley|Assets/Sprites/Standalone/Moon_Smiley.png",
                "Star_0|Assets/Sprites/Standalone/Star_0.png",
                "Star_1|Assets/Sprites/Standalone/Star_1.png",
                "Star_2|Assets/Sprites/Standalone/Star_2.png",
                "Star_3|Assets/Sprites/Standalone/Star_3.png",
                "Star_4|Assets/Sprites/Standalone/Star_4.png",
                "Rain|Assets/Sprites/Standalone/Rain.png",
                "Shroom_Tops|Assets/Sprites/Standalone/Shroom_Tops.png",
                "Evil_Cactus|Assets/Sprites/Standalone/Evil_Cactus.png",
                "Crimson_Cactus|Assets/Sprites/Standalone/Crimson_Cactus.png",
                "Good_Cactus|Assets/Sprites/Standalone/Good_Cactus.png",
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

            Texture2D LoadBg(int id) => id >= 0 ? AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Background/Background_{id}.png") : null;
            void AddBiomeBg(WorldBiome biome, int far, int mid, int near, int fg, int ug, int cav, int ugEdge, int cavEdge)
            {
                catalog.biomeBackgrounds.Add(new BiomeBackgroundTextures
                {
                    biome = biome,
                    farSurface = LoadBg(far),
                    middleSurface = LoadBg(mid),
                    nearSurface = LoadBg(near),
                    foregroundSurface = LoadBg(fg),
                    underground = LoadBg(ug),
                    cavern = LoadBg(cav),
                    undergroundEdge = LoadBg(ugEdge),
                    cavernEdge = LoadBg(cavEdge)
                });
            }

            catalog.biomeBackgrounds.Clear();
            AddBiomeBg(WorldBiome.Forest,      7,   9,  11,  55,   2,   5,   1,   4);
            AddBiomeBg(WorldBiome.Snow,       35,  37,  39,  31, 165, 167, 164, 166);
            AddBiomeBg(WorldBiome.Desert,     22,  20,  21,  21,  84, 122,  83, 121);
            AddBiomeBg(WorldBiome.Jungle,     15,  16,  17,  17, 154, 156, 153, 155);
            AddBiomeBg(WorldBiome.Corrupt,    25,  12,  13,  14, 194, 195, 121, 123);
            AddBiomeBg(WorldBiome.Crimson,    42,  43,  44,  45, 189, 190, 121, 123);
            AddBiomeBg(WorldBiome.Hallow,     51,  52,  53,  54, 200, 206,  75,   4);
            AddBiomeBg(WorldBiome.Mushroom,  180, 181, 182, 183,  63,  65,  62,  64);
            AddBiomeBg(WorldBiome.Ocean,     177, 178, 177, 178, 291,   5, 290,   4);
            AddBiomeBg(WorldBiome.Underworld,125, 126, 125,  -1, 125, 127,   4,   4);

            void AddTreeStyle(int soilTile, string trunkPath, string crownPath, string branchesPath, int crownW, int crownH, int branchW = 40, int branchH = 40)
            {
                catalog.treeTextures.Add(new TreeTextures
                {
                    soilTile = soilTile,
                    trunk = AssetDatabase.LoadAssetAtPath<Texture2D>(trunkPath),
                    crown = AssetDatabase.LoadAssetAtPath<Texture2D>(crownPath),
                    branches = AssetDatabase.LoadAssetAtPath<Texture2D>(branchesPath),
                    crownSize = new Vector2Int(crownW, crownH),
                    branchSize = new Vector2Int(branchW, branchH)
                });
            }

            catalog.treeTextures.Clear();
            AddTreeStyle(TerrariaMod.ID.TileID.Grass,        "Assets/Sprites/Tiles/Tiles_5.png",   "Assets/Sprites/Trees/Tree_Tops_0.png", "Assets/Sprites/Trees/Tree_Branches_0.png",  80,  80);
            AddTreeStyle(TerrariaMod.ID.TileID.CorruptGrass, "Assets/Sprites/Tiles/Tiles_5_0.png", "Assets/Sprites/Trees/Tree_Tops_1.png", "Assets/Sprites/Trees/Tree_Branches_1.png",  80,  80);
            AddTreeStyle(TerrariaMod.ID.TileID.JungleGrass,  "Assets/Sprites/Tiles/Tiles_5_1.png", "Assets/Sprites/Trees/Tree_Tops_2.png", "Assets/Sprites/Trees/Tree_Branches_2.png", 114,  96);
            AddTreeStyle(TerrariaMod.ID.TileID.HallowedGrass,"Assets/Sprites/Tiles/Tiles_5_2.png", "Assets/Sprites/Trees/Tree_Tops_3.png", "Assets/Sprites/Trees/Tree_Branches_3.png",  80, 140);
            AddTreeStyle(TerrariaMod.ID.TileID.SnowBlock,    "Assets/Sprites/Tiles/Tiles_5_3.png", "Assets/Sprites/Trees/Tree_Tops_4.png", "Assets/Sprites/Trees/Tree_Branches_4.png",  80,  80);
            AddTreeStyle(TerrariaMod.ID.TileID.CrimsonGrass, "Assets/Sprites/Tiles/Tiles_5_4.png", "Assets/Sprites/Trees/Tree_Tops_5.png", "Assets/Sprites/Trees/Tree_Branches_5.png",  80,  80);
            AddTreeStyle(TerrariaMod.ID.TileID.MushroomGrass,"Assets/Sprites/Tiles/Tiles_5_6.png", "Assets/Sprites/Trees/Tree_Tops_14.png","Assets/Sprites/Trees/Tree_Branches_14.png", 80,  80);
            AddTreeStyle(TerrariaMod.ID.TileID.AshGrass,     "Assets/Sprites/Tiles/Tiles_634.png", "Assets/Sprites/Trees/Tree_Tops_31.png","Assets/Sprites/Trees/Tree_Branches_31.png",116,  96);

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TerrariaMod] Catalog indexed: tiles={catalog.tileTextures.Count}, walls={catalog.wallTextures.Count}, items={catalog.itemSprites.Count}, namedTextures={catalog.playerTextures.Count}, biomeBackgrounds={catalog.biomeBackgrounds.Count}, treeTextures={catalog.treeTextures.Count}");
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
