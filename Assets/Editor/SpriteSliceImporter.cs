using System;
using System.Collections.Generic;
using System.IO;
using TerrariaMod.Data;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace TerrariaMod.Editor
{
    [ScriptedImporter(1, "spriteslices")]
    public sealed class SpriteSliceImporter : ScriptedImporter
    {
        [Serializable]
        public sealed class Manifest
        {
            public int version;
            public string textureGuid;
            public int width;
            public int height;
            public Slice[] slices;
        }

        [Serializable]
        public struct Slice
        {
            public string name;
            public float x, y, width, height, pivotX, pivotY, pixelsPerUnit;
            public float borderLeft, borderBottom, borderRight, borderTop;
            public SpriteMeshType meshType;

            public SpriteSliceDefinition ToDefinition() => new SpriteSliceDefinition
            {
                name = name,
                rect = new Rect(x, y, width, height),
                pivot = new Vector2(pivotX, pivotY),
                pixelsPerUnit = pixelsPerUnit,
                border = new Vector4(borderLeft, borderBottom, borderRight, borderTop),
                meshType = meshType
            };
        }

        public override void OnImportAsset(AssetImportContext context)
        {
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(context.assetPath));
            if (manifest == null || manifest.version != 1 || manifest.slices == null)
                throw new InvalidDataException($"Invalid sprite slice manifest: {context.assetPath}");

            string path = AssetDatabase.GUIDToAssetPath(manifest.textureGuid);
            if (string.IsNullOrEmpty(path)) throw new InvalidDataException($"Missing source texture GUID: {manifest.textureGuid}");
            context.DependsOnArtifact(new GUID(manifest.textureGuid));
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) throw new InvalidDataException($"Source texture is not imported: {path}");
            if (texture.width != manifest.width || texture.height != manifest.height)
                throw new InvalidDataException($"Source size changed: {path}. Regenerate with Tools/bake_sprite_slices.py.");

            var set = ScriptableObject.CreateInstance<SpriteSliceSet>();
            set.name = texture.name;
            set.source = texture;
            context.AddObjectToAsset("set", set);
            context.SetMainObject(set);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<(Rect, Vector2, float, Vector4, SpriteMeshType)>();
            foreach (var slice in manifest.slices)
            {
                var def = slice.ToDefinition();
                if (string.IsNullOrEmpty(def.name) || !names.Add(def.name) ||
                    !keys.Add((def.rect, def.pivot, def.pixelsPerUnit, def.border, def.meshType)))
                    throw new InvalidDataException($"Duplicate or unnamed slice in {context.assetPath}");
                if (def.rect.width <= 0 || def.rect.height <= 0 || def.rect.xMin < 0 || def.rect.yMin < 0 ||
                    def.rect.xMax > texture.width || def.rect.yMax > texture.height || def.pixelsPerUnit <= 0)
                    throw new InvalidDataException($"Invalid slice bounds: {def.name}");
                var sprite = Sprite.Create(texture, def.rect, def.pivot, def.pixelsPerUnit, 0, def.meshType, def.border);
                sprite.name = def.name;
                context.AddObjectToAsset(def.name, sprite);
                set.entries.Add(new SpriteSliceSet.Entry { definition = def, sprite = sprite });
            }
        }
    }
}
