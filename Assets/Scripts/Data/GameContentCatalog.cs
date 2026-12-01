using System;
using System.Collections.Generic;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Data
{
    [Serializable]
    public struct IntTextureEntry
    {
        public int id;
        public Texture2D texture;
    }

    [Serializable]
    public struct IntSpriteEntry
    {
        public int id;
        public Sprite sprite;
    }

    [Serializable]
    public struct NamedTextureEntry
    {
        public string key;
        public Texture2D texture;
    }

    [Serializable]
    public sealed class BiomeBackgroundTextures
    {
        public WorldBiome biome;
        public Texture2D farSurface;
        public Texture2D middleSurface;
        public Texture2D nearSurface;
        public Texture2D foregroundSurface;
        public Texture2D underground;
        public Texture2D cavern;
        public Texture2D undergroundEdge;
        public Texture2D cavernEdge;
    }

    [Serializable]
    public struct BackdropTextureLayout
    {
        public Texture2D texture;
        public Vector2 visibleRows;
        public Color baseColor;
    }

    [Serializable]
    public sealed class TreeTextures
    {
        public int soilTile;
        public Texture2D trunk;
        public Texture2D crown;
        public Texture2D branches;
        [Tooltip("Crown frame size in pixels. Frames have a two-pixel gutter.")]
        public Vector2Int crownSize = new Vector2Int(80, 80);
        [Tooltip("Branch frame size in pixels. Columns and rows have a two-pixel gutter.")]
        public Vector2Int branchSize = new Vector2Int(40, 40);
    }

    /// <summary>
    /// Pre-indexed runtime asset catalog built by Editor tooling (Phase3Setup).
    /// Allows runtime access to Assets/Sprites/* and Assets/Data/Items.json across Editor & builds
    /// without relocating 16,000+ sprites into Resources/.
    /// </summary>
    [CreateAssetMenu(fileName = "GameContentCatalog", menuName = "TerrariaMod/Content Catalog")]
    public class GameContentCatalog : ScriptableObject
    {
        public TextAsset itemsJson;
        public TextAsset recipesJson;
        public TextAsset npcsJson;
        public TextAsset projectilesJson;
        public TextAsset buffsJson;
        public TextAsset prefixesJson;
        public TextAsset tilesJson;
        public TextAsset wallsJson;
        public TextAsset mountsJson;
        public TextAsset npcDropsJson;
        public TextAsset wingsJson;
        public TextAsset armorSetsJson;
        public TextAsset shopsJson;
        public TextAsset tileObjectsJson;
        public TextAsset shimmerTransformsJson;
        public TextAsset tutorialWorldBytes;
        public TextAsset tutorialPlayerBytes;

        public List<IntTextureEntry> tileTextures = new List<IntTextureEntry>();
        public List<IntTextureEntry> wallTextures = new List<IntTextureEntry>();
        public List<IntSpriteEntry> itemSprites = new List<IntSpriteEntry>();
        public List<NamedTextureEntry> playerTextures = new List<NamedTextureEntry>();
        public List<BiomeBackgroundTextures> biomeBackgrounds = new List<BiomeBackgroundTextures>();
        [HideInInspector] public List<BackdropTextureLayout> backdropTextureLayouts = new List<BackdropTextureLayout>();
        public List<TreeTextures> treeTextures = new List<TreeTextures>();

        [NonSerialized] private Dictionary<int, Texture2D> _tileMap;
        [NonSerialized] private Dictionary<int, Texture2D> _wallMap;
        [NonSerialized] private Dictionary<int, Sprite> _itemMap;
        [NonSerialized] private Dictionary<string, Texture2D> _playerMap;
        [NonSerialized] private Dictionary<Texture2D, BackdropTextureLayout> _backdropLayouts;
        [NonSerialized] private Dictionary<int, Sprite[]> _animatedItemFrames;

        // Exact Main.InitializeItemAnimations (@ 0x10322bc): (frameCount, ticksPerFrame)
        private static readonly Dictionary<int, (int frames, int ticks)> AnimatedItems = new Dictionary<int, (int, int)>
        {
            [75] = (8, 5),    // Fallen Star (Star Cannon ammo: 22x208 -> 8 frames of 22x26)
            [520] = (4, 6),   // Soul of Light
            [521] = (4, 6),   // Soul of Night
            [547] = (4, 6),   // Soul of Fright
            [548] = (4, 6),   // Soul of Might
            [549] = (4, 6),   // Soul of Sight
            [575] = (4, 6),   // Soul of Flight
            [3453] = (4, 6),  // Vortex Booster / Fragment
            [3454] = (4, 6),
            [3455] = (4, 6),
            [3580] = (4, 6),
            [3581] = (4, 4),
            [4068] = (4, 6),
            [4069] = (4, 6),
            [4070] = (3, 60)
        };

        public void EnsureIndex()
        {
            if (_tileMap != null) return;

            _tileMap = new Dictionary<int, Texture2D>(tileTextures.Count);
            for (int i = 0; i < tileTextures.Count; i++)
                if (tileTextures[i].texture != null)
                    _tileMap[tileTextures[i].id] = tileTextures[i].texture;

            _wallMap = new Dictionary<int, Texture2D>(wallTextures.Count);
            for (int i = 0; i < wallTextures.Count; i++)
                if (wallTextures[i].texture != null)
                    _wallMap[wallTextures[i].id] = wallTextures[i].texture;

            _itemMap = new Dictionary<int, Sprite>(itemSprites.Count);
            for (int i = 0; i < itemSprites.Count; i++)
                if (itemSprites[i].sprite != null)
                    _itemMap[itemSprites[i].id] = itemSprites[i].sprite;

            _playerMap = new Dictionary<string, Texture2D>(playerTextures.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < playerTextures.Count; i++)
                if (!string.IsNullOrEmpty(playerTextures[i].key) && playerTextures[i].texture != null)
                    _playerMap[playerTextures[i].key] = playerTextures[i].texture;
        }

        public Texture2D GetTileTexture(int tileId)
        {
            EnsureIndex();
            return _tileMap.TryGetValue(tileId, out var tex) ? tex : null;
        }

        public Texture2D GetWallTexture(int wallId)
        {
            EnsureIndex();
            return _wallMap.TryGetValue(wallId, out var tex) ? tex : null;
        }

        public Sprite GetItemSprite(int itemId)
        {
            EnsureIndex();
            if (!_itemMap.TryGetValue(itemId, out var sp) || sp == null)
                return null;

            if (AnimatedItems.TryGetValue(itemId, out var anim) && anim.frames > 1 && sp.texture != null)
            {
                if (_animatedItemFrames == null)
                    _animatedItemFrames = new Dictionary<int, Sprite[]>();
                if (!_animatedItemFrames.TryGetValue(itemId, out var frames))
                {
                    Texture2D tex = sp.texture;
                    if (tex.height >= anim.frames * 8)
                    {
                        int fh = tex.height / anim.frames;
                        frames = new Sprite[anim.frames];
                        float ppu = sp.pixelsPerUnit > 0f ? sp.pixelsPerUnit : 16f;
                        for (int i = 0; i < anim.frames; i++)
                        {
                            int yFromBottom = tex.height - (i + 1) * fh;
                            frames[i] = Sprite.Create(tex, new Rect(0, yFromBottom, tex.width, fh), new Vector2(0.5f, 0.5f), ppu);
                        }
                    }
                    _animatedItemFrames[itemId] = frames;
                }
                if (frames != null && frames.Length > 0)
                {
                    int idx = anim.ticks > 0 && Application.isPlaying
                        ? ((int)(Time.time * (60f / anim.ticks)) % frames.Length)
                        : 0;
                    return frames[idx];
                }
            }
            return sp;
        }

        public Texture2D GetPlayerTexture(string key)
        {
            EnsureIndex();
            return _playerMap.TryGetValue(key, out var tex) ? tex : null;
        }

        public BiomeBackgroundTextures GetBiomeBackground(WorldBiome biome)
        {
            foreach (var entry in biomeBackgrounds)
                if (entry != null && entry.biome == biome)
                    return entry;
            return null;
        }

        public bool TryGetBackdropLayout(Texture2D texture, out BackdropTextureLayout layout)
        {
            layout = default;
            if (texture == null) return false;
            if (_backdropLayouts == null)
            {
                _backdropLayouts = new Dictionary<Texture2D, BackdropTextureLayout>();
                foreach (var entry in backdropTextureLayouts)
                    if (entry.texture != null)
                        _backdropLayouts[entry.texture] = entry;
            }
            return _backdropLayouts.TryGetValue(texture, out layout);
        }

#if UNITY_EDITOR
        public void SetBackdropTextureLayouts(List<BackdropTextureLayout> layouts)
        {
            backdropTextureLayouts = layouts;
            _backdropLayouts = null;
        }
#endif

        public TreeTextures GetTreeTextures(int soilTile)
        {
            foreach (var entry in treeTextures)
                if (entry != null && entry.soilTile == soilTile)
                    return entry;
            return null;
        }
    }
}
