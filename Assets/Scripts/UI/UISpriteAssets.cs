using System;
using TerrariaMod.Core;
using TerrariaMod.Data;
using UnityEngine;

namespace TerrariaMod.UI
{
    /// <summary>One UI owner's generated sprites; imported sprites and textures are borrowed.</summary>
    public sealed class UISpriteAssets : IDisposable
    {
        private readonly RuntimeSpriteCache _sprites = new RuntimeSpriteCache();

        public Sprite LoadSpriteAsset(GameContentCatalog catalog, string key, string editorAssetPath)
        {
#if UNITY_EDITOR
            var sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(editorAssetPath);
            if (sprite != null) return sprite;
#endif
            Texture2D texture = LoadTextureAsset(catalog, key, editorAssetPath);
            if (texture == null) return null;
            return _sprites.GetOrCreate(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 16f);
        }

        public Sprite LoadSlicedSpriteAsset(GameContentCatalog catalog, string key, string editorAssetPath, Vector4 border)
        {
            Texture2D texture = LoadTextureAsset(catalog, key, editorAssetPath);
            if (texture == null) return null;
            return _sprites.GetOrCreate(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f),
                100f, border, SpriteMeshType.FullRect);
        }

        public Sprite LoadSubSpriteAsset(GameContentCatalog catalog, string key, string editorAssetPath, int x, int yFromTop, int w, int h)
        {
            Texture2D texture = LoadTextureAsset(catalog, key, editorAssetPath);
            if (texture == null) return null;
            int y = Mathf.Clamp(texture.height - (yFromTop + h), 0, Mathf.Max(0, texture.height - h));
            return _sprites.GetOrCreate(texture, new Rect(x, y, w, h), new Vector2(0.5f, 0.5f), 16f);
        }

        public void Dispose() => _sprites.Dispose();

        private static Texture2D LoadTextureAsset(GameContentCatalog catalog, string key, string editorAssetPath)
        {
            Texture2D texture = catalog != null ? catalog.GetPlayerTexture(key) : null;
#if UNITY_EDITOR
            if (texture == null)
                texture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(editorAssetPath);
#endif
            return texture;
        }
    }
}
