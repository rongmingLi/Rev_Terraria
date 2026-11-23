using System;
using TerrariaMod.Core;
using TerrariaMod.Player;
using UnityEditor;
using UnityEngine;

namespace TerrariaMod.Editor
{
    /// <summary>Run after importing the worktree; does not change scene or asset files.</summary>
    public static class InteractionVisualValidation
    {
        [MenuItem("TerrariaMod/Validation/Interaction Visual Prefabs")]
        public static void Validate()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Run this validation outside Play Mode.");
            Material material = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
            Require(material != null, "Built-in sprite material is missing.");
            ValidatePrefab("TileCursorBox", 4, 0.07f, 25, true, Color.white, material);
            ValidatePrefab("GamepadCrosshair", 2, 0.08f, 46, false, new Color(0.98f, 0.88f, 0.35f, 0.92f), material);
            ValidatePrefab("LockCorner", 3, 0.11f, 45, false, Color.white, material);
            ValidateTouchSprite("Circle");
            ValidateTouchSprite("Ring");

            var root = new GameObject("InteractionVisualValidation");
            try
            {
                var interaction = root.AddComponent<PlayerInteraction>();
                for (int i = 0; i < 5; i++)
                    interaction.Initialize(null, null, null, null, null);

                var lines = root.GetComponentsInChildren<LineRenderer>(true);
                Require(lines.Length == 3, $"Five initializations created {lines.Length} lines instead of 3.");
                foreach (var line in lines)
                    Require(line.sharedMaterial == material, $"{line.name} duplicated or replaced its material.");

                var corner = InteractionVisualPrefabs.CreateLine("LockCorner", root.transform, "ValidationCorner");
                Require(corner.sharedMaterial == material, "Lock corner does not share the sprite material.");
                Require(!corner.enabled, "Lock corner should start hidden.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            Require(material != null, "Destroying indicators destroyed their shared material.");
            Debug.Log("[InteractionVisualValidation] PASS: prefab settings, touch assets, repeated initialization and shared material lifetime.");
        }

        private static void ValidateTouchSprite(string name)
        {
            string resourcePath = "TouchControls/" + name;
            var sprite = Resources.Load<Sprite>(resourcePath);
            Require(sprite != null, $"Missing touch sprite: {resourcePath}");
            Require(sprite == Resources.Load<Sprite>(resourcePath), $"Touch sprite was duplicated: {name}");
            Require(sprite.rect == new Rect(0, 0, 64, 64) && Mathf.Approximately(sprite.pixelsPerUnit, 64f),
                $"Wrong touch sprite geometry: {name}");
            Require(sprite.pivot == new Vector2(32, 32), $"Wrong touch sprite pivot: {name}");
            Require(sprite.texture.filterMode == FilterMode.Bilinear && sprite.texture.mipmapCount == 1,
                $"Wrong touch sprite filtering: {name}");
            var importer = AssetImporter.GetAtPath("Assets/Resources/" + resourcePath + ".png") as TextureImporter;
            Require(importer != null && importer.spriteImportMode == SpriteImportMode.Single &&
                importer.textureCompression == TextureImporterCompression.Uncompressed && !importer.isReadable,
                $"Wrong touch sprite import settings: {name}");
        }

        private static void ValidatePrefab(string name, int positions, float width, int order, bool loop, Color color, Material material)
        {
            var prefab = Resources.Load<GameObject>(InteractionVisualPrefabs.ResourceFolder + name);
            Require(prefab != null, $"Missing prefab: {name}");
            var line = prefab.GetComponent<LineRenderer>();
            Require(line != null, $"Missing LineRenderer: {name}");
            Require(line.positionCount == positions && line.loop == loop && line.useWorldSpace, $"Wrong geometry: {name}");
            Require(Mathf.Approximately(line.startWidth, width) && Mathf.Approximately(line.endWidth, width), $"Wrong width: {name}");
            Require(line.sortingOrder == order, $"Wrong sorting order: {name}");
            // Unity's LineRenderer gradient quantizes these channels to 8-bit, including the original setter path.
            Require(((Color32)line.startColor).Equals((Color32)color) && ((Color32)line.endColor).Equals((Color32)color),
                $"Wrong color: {name}");
            Require(line.sharedMaterial == material, $"Wrong shared material: {name}");
            Require(!line.enabled, $"Indicator should start hidden: {name}");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
