using System;
using System.Collections.Generic;
using UnityEngine;

namespace TerrariaMod.Data
{
    [Serializable]
    public struct SpriteSliceDefinition
    {
        public string name;
        public Rect rect;
        public Vector2 pivot;
        public float pixelsPerUnit;
        public Vector4 border;
        public SpriteMeshType meshType;
    }

    /// <summary>Imported shared slices of one texture. Consumers borrow these sprites.</summary>
    public sealed class SpriteSliceSet : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public SpriteSliceDefinition definition;
            public Sprite sprite;
        }

        public Texture2D source;
        public List<Entry> entries = new List<Entry>();
        [NonSerialized] private Dictionary<(Rect, Vector2, float, Vector4, SpriteMeshType), Sprite> _index;

        private void OnEnable() => _index = null;

        public Sprite Find(Rect rect, Vector2 pivot, float pixelsPerUnit, Vector4 border, SpriteMeshType meshType)
        {
            if (_index == null)
            {
                _index = new Dictionary<(Rect, Vector2, float, Vector4, SpriteMeshType), Sprite>(entries.Count);
                foreach (var entry in entries)
                {
                    var def = entry.definition;
                    _index.Add((def.rect, def.pivot, def.pixelsPerUnit, def.border, def.meshType), entry.sprite);
                }
            }
            return _index.TryGetValue((rect, pivot, pixelsPerUnit, border, meshType), out var sprite) ? sprite : null;
        }
    }
}
