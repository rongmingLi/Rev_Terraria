using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TerrariaMod.Data;
using UnityEditor;
using UnityEngine;

namespace TerrariaMod.Editor
{
    [InitializeOnLoad]
    internal sealed class BackdropTextureLayoutBaker : AssetPostprocessor
    {
        private const string CatalogPath = "Assets/Resources/GameContentCatalog.asset";
        private static readonly HashSet<string> TrackedSources = new(StringComparer.Ordinal);
        private static bool _refreshQueued;

        static BackdropTextureLayoutBaker() => QueueRefresh();

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Any(AffectsLayout) || deleted.Any(AffectsLayout) || moved.Any(AffectsLayout) || movedFrom.Any(AffectsLayout))
                QueueRefresh();
        }

        private static bool AffectsLayout(string path) => path == CatalogPath || TrackedSources.Contains(path);

        private static void QueueRefresh()
        {
            if (_refreshQueued) return;
            _refreshQueued = true;
            EditorApplication.delayCall += Refresh;
        }

        private static void Refresh()
        {
            _refreshQueued = false;
            var catalog = AssetDatabase.LoadAssetAtPath<GameContentCatalog>(CatalogPath);
            if (catalog == null) return;

            var textures = new HashSet<Texture2D>();
            void TryAdd(Texture2D tex) { if (tex != null) textures.Add(tex); }
            foreach (var profile in catalog.biomeBackgrounds)
            {
                if (profile == null) continue;
                TryAdd(profile.farSurface);
                TryAdd(profile.middleSurface);
                TryAdd(profile.nearSurface);
                TryAdd(profile.foregroundSurface);
                TryAdd(profile.underground);
                TryAdd(profile.cavern);
            }

            TrackedSources.Clear();
            var layouts = new List<BackdropTextureLayout>(textures.Count);
            foreach (var texture in textures.OrderBy(tex => AssetDatabase.GetAssetPath(tex), StringComparer.Ordinal))
            {
                if (texture == null) continue;
                string path = AssetDatabase.GetAssetPath(texture);
                TrackedSources.Add(path);
                if (TryInspect(texture, path, out var layout))
                    layouts.Add(layout);
            }

            if (catalog.backdropTextureLayouts.SequenceEqual(layouts)) return;
            catalog.SetBackdropTextureLayouts(layouts);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        private static bool TryInspect(Texture2D source, string path, out BackdropTextureLayout layout)
        {
            layout = default;
            if (source == null) return false;
            if (source.isReadable)
            {
                layout = Measure(source, source.width, source.height, source.GetPixels32());
                return true;
            }
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return false;

            var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(decoded, File.ReadAllBytes(path))) return false;
                layout = Measure(source, decoded.width, decoded.height, decoded.GetPixels32());
                return true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(decoded);
            }
        }

        private static BackdropTextureLayout Measure(Texture2D source, int width, int height, Color32[] pixels)
        {
            int lower = height;
            int upper = 0;
            int minimumInk = Math.Max(1, width / 200);
            for (int y = 0; y < height; y++)
            {
                int ink = 0;
                for (int i = y * width, end = i + width; i < end && ink < minimumInk; i++)
                    if (pixels[i].a >= 16) ink++;
                if (ink < minimumInk) continue;
                lower = Math.Min(lower, y);
                upper = y + 1;
            }

            int red = 0, green = 0, blue = 0, opaque = 0;
            for (int x = 0; x < width; x++)
            {
                var pixel = pixels[x];
                if (pixel.a < 244) continue;
                red += pixel.r;
                green += pixel.g;
                blue += pixel.b;
                opaque++;
            }
            return new BackdropTextureLayout
            {
                texture = source,
                visibleRows = upper > lower ? new Vector2(lower / (float)height, upper / (float)height) : new Vector2(0f, 1f),
                baseColor = opaque > 0 && opaque * 100 >= width * 98
                    ? new Color((red / opaque) / 255f, (green / opaque) / 255f, (blue / opaque) / 255f)
                    : Color.clear
            };
        }
    }
}
