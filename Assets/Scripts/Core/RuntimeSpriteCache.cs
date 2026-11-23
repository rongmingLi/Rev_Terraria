using System;
using System.Collections.Generic;
using TerrariaMod.Data;
using UnityEngine;

namespace TerrariaMod.Core
{
    /// <summary>Borrows imported slices first; owns only dynamically generated fallback slices.</summary>
    public sealed class RuntimeSpriteCache : IDisposable
    {
        private readonly Dictionary<(Texture2D, Rect, Vector2, float, Vector4, SpriteMeshType), Sprite> _sprites =
            new Dictionary<(Texture2D, Rect, Vector2, float, Vector4, SpriteMeshType), Sprite>();
        private readonly Dictionary<Texture2D, SpriteSliceSet> _sliceSets = new Dictionary<Texture2D, SpriteSliceSet>();

        public Sprite GetOrCreate(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit,
            Vector4 border = default, SpriteMeshType meshType = SpriteMeshType.Tight)
        {
            if (texture != null)
            {
                if (!_sliceSets.TryGetValue(texture, out var set))
                {
                    set = Resources.Load<SpriteSliceSet>("SpriteSlices/" + texture.name);
                    _sliceSets.Add(texture, set);
                }
                if (set != null && set.source == texture)
                {
                    var shared = set.Find(rect, pivot, pixelsPerUnit, border, meshType);
                    if (shared != null) return shared;
                }
            }
            var key = (texture, rect, pivot, pixelsPerUnit, border, meshType);
            if (_sprites.TryGetValue(key, out var sprite) && sprite != null)
                return sprite;

            sprite = Sprite.Create(texture, rect, pivot, pixelsPerUnit, 0, meshType, border);
            _sprites[key] = sprite;
            return sprite;
        }

        public void Dispose()
        {
            foreach (var sprite in _sprites.Values)
            {
                if (sprite == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(sprite);
                else UnityEngine.Object.DestroyImmediate(sprite);
            }
            _sprites.Clear();
            _sliceSets.Clear();
        }
    }
}
