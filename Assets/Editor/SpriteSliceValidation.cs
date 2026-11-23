using System;
using System.IO;
using TerrariaMod.Core;
using TerrariaMod.Data;
using UnityEditor;
using UnityEngine;

namespace TerrariaMod.Editor
{
    public static class SpriteSliceValidation
    {
        [MenuItem("TerrariaMod/Validation/Prebuilt Sprite Slices")]
        public static void Validate()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Run prebuilt slice validation outside Play Mode.");
            string[] paths = Directory.GetFiles("Assets/Resources/SpriteSlices", "*.spriteslices");
            Require(paths.Length > 0, "No slice recipes; run Tools/bake_sprite_slices.py first.");
            int total = 0;
            foreach (string path in paths)
            {
                var manifest = JsonUtility.FromJson<SpriteSliceImporter.Manifest>(File.ReadAllText(path));
                var set = AssetDatabase.LoadAssetAtPath<SpriteSliceSet>(path.Replace('\\', '/'));
                Require(set != null && set.source != null, $"Slice set did not import: {path}");
                Require(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(set.source)) == manifest.textureGuid,
                    $"Wrong source texture: {path}");
                Require(set.entries.Count == manifest.slices.Length && set.entries.Count > 0, $"Slice count mismatch: {path}");
                foreach (var slice in manifest.slices)
                {
                    var def = slice.ToDefinition();
                    var sprite = set.Find(def.rect, def.pivot, def.pixelsPerUnit, def.border, def.meshType);
                    Require(sprite != null && sprite.texture == set.source && sprite.name == def.name, $"Missing or wrong slice: {path}/{def.name}");
                    Require(sprite.rect == def.rect && sprite.border == def.border &&
                        Mathf.Approximately(sprite.pixelsPerUnit, def.pixelsPerUnit), $"Wrong slice geometry: {path}/{def.name}");
                    Vector2 pivotPixels = Vector2.Scale(def.pivot, def.rect.size);
                    Require((sprite.pivot - pivotPixels).sqrMagnitude < 0.000001f, $"Wrong pivot: {path}/{def.name}");
                    total++;
                }

                var first = set.entries[0];
                var a = new RuntimeSpriteCache();
                var b = new RuntimeSpriteCache();
                try
                {
                    var def = first.definition;
                    var one = a.GetOrCreate(set.source, def.rect, def.pivot, def.pixelsPerUnit, def.border, def.meshType);
                    var two = b.GetOrCreate(set.source, def.rect, def.pivot, def.pixelsPerUnit, def.border, def.meshType);
                    Require(one == first.sprite && two == first.sprite, $"Consumers created private copies: {path}");
                }
                finally
                {
                    a.Dispose();
                    b.Dispose();
                }
                Require(first.sprite != null && set.source != null, $"Disposing a consumer destroyed shared assets: {path}");
            }
            Debug.Log($"[SpriteSliceValidation] PASS: {paths.Length} imported sets, {total} sprites, shared lookup and consumer disposal.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
