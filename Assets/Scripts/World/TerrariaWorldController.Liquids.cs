using UnityEngine;

namespace TerrariaMod.World
{
    public partial class TerrariaWorldController
    {
        private Material _baseLavaMat;
        private float _lavaOpacity = 1f;
        private float _liquidFrame;
        private float _liquidSlowFrame;
        private static readonly int LavaOpacityId = Shader.PropertyToID("_TerrariaLavaOpacity");
        private static readonly int LiquidFramesId = Shader.PropertyToID("_TerrariaLiquidFrames");
        private static readonly int LavaIsWaterfallId = Shader.PropertyToID("_IsWaterfall");
        private static readonly int LavaIsTerrainId = Shader.PropertyToID("_IsTerrainLiquid");
        private static readonly int LavaUsesAtlasId = Shader.PropertyToID("_UseLavaAtlas");
        private static readonly int LavaPaletteId = Shader.PropertyToID("_LavaPalette");
        private static readonly int WaterPaletteRowId = Shader.PropertyToID("_TerrariaWaterPaletteRow");
        private static readonly int LiquidUsesAtlasId = Shader.PropertyToID("_UseLiquidAtlas");
        private static readonly int LiquidPaletteRowId = Shader.PropertyToID("_LiquidPaletteRow");
        private static readonly int LiquidPalettesId = Shader.PropertyToID("_LiquidPalettes");
        private static readonly int LiquidRefractionId = Shader.PropertyToID("_UseRefraction");
        private static readonly int ShimmerVertexColorsId = Shader.PropertyToID("_UseShimmerVertexColors");
        private Texture2D _liquidPalettes;
        private Texture2D _lavaPalette;

        private void UpdateLiquidRendering(float elapsed)
        {
            float wind = (WorldEventManager.Instance?.WindSpeed ?? 0f) * 25f;
            _liquidFrame = Mathf.Repeat(_liquidFrame + (wind + (wind < 0f ? -6f : 6f)) * elapsed, 16f);
            _liquidSlowFrame = Mathf.Repeat(_liquidSlowFrame + elapsed * 0.5f, 16f);
            Shader.SetGlobalVector(LiquidFramesId, new Vector4((int)_liquidFrame, (int)_liquidSlowFrame, 0f, 0f));

            var player = _playerController;
            // The lava-vision transition moves 0.04 per simulation tick between 1 and 0.4.
            float target = player != null && player.CanSeeThroughLava ? 0.4f : 1f;
            float next = Mathf.MoveTowards(_lavaOpacity, target, elapsed * (0.04f * 60f));
            if (next == _lavaOpacity) return;
            _lavaOpacity = next;
            Shader.SetGlobalFloat(LavaOpacityId, next);
        }

        private Texture2D LoadLiquidAtlas(string key)
        {
            if (key == TerrariaChunkRenderer.LavaAtlasKey)
            {
                if (_baseLavaMat == null) return null;
                _lavaPalette = Resources.Load<Texture2D>(TerrariaChunkRenderer.LavaPalettePath);
                return _lavaPalette != null ? Resources.Load<Texture2D>("content/packedimages/Misc25") : null;
            }

            string atlas = key switch
            {
                TerrariaChunkRenderer.WaterAtlasKey => "Misc24",
                TerrariaChunkRenderer.HoneyAtlasKey => "Misc27",
                TerrariaChunkRenderer.ShimmerAtlasKey => "Misc20",
                _ => null
            };
            if (atlas == null || _baseWaterDistortMat == null) return null;
            if (_liquidPalettes == null)
                _liquidPalettes = Resources.Load<Texture2D>("Shaders/LiquidFlowPalettes");
            return _liquidPalettes != null ? Resources.Load<Texture2D>($"content/packedimages/{atlas}") : null;
        }

        private Material GetMaterialForTexture(Texture2D tex, int renderQueue)
        {
            var key = new MaterialKey(tex, renderQueue);
            if (_materialCache.TryGetValue(key, out var cached)) return cached;

            bool front = renderQueue == 3025;
            bool liquidLayer = front || renderQueue == 2995;
            bool lavaFall = renderQueue == 2996 && tex == GetSpecialTex("Waterfall_1");
            bool lavaAtlas = front && tex == GetSpecialTex(TerrariaChunkRenderer.LavaAtlasKey);
            bool lavaTerrain = renderQueue == 2995 &&
                (tex == GetSpecialTex("LiquidSlope_1") || tex == GetSpecialTex("Liquid_1"));
            bool lava = lavaAtlas || lavaFall || lavaTerrain || (front && tex == GetSpecialTex("Liquid_1"));
            int paletteRow = -2;
            if (liquidLayer && !lava)
            {
                if (tex == GetSpecialTex(TerrariaChunkRenderer.WaterAtlasKey)) paletteRow = -1;
                else if (tex == GetSpecialTex(TerrariaChunkRenderer.HoneyAtlasKey)) paletteRow = 11;
                else if (tex == GetSpecialTex(TerrariaChunkRenderer.ShimmerAtlasKey)) paletteRow = 14;
            }

            bool indexed = paletteRow >= -1;
            bool shimmer = paletteRow == 14 || liquidLayer &&
                (tex == GetSpecialTex("Liquid_14") || tex == GetSpecialTex("LiquidSlope_14"));
            Material template = lava ? _baseLavaMat : (front || indexed || shimmer) ? _baseWaterDistortMat : _baseSpriteMat;
            var material = new Material(template != null ? template : _baseSpriteMat)
            {
                mainTexture = tex,
                renderQueue = renderQueue
            };
            if (lavaFall && _baseLavaMat != null)
                material.SetFloat(LavaIsWaterfallId, 1f);
            if (lavaTerrain && _baseLavaMat != null)
                material.SetFloat(LavaIsTerrainId, 1f);
            if (lavaAtlas)
            {
                material.SetFloat(LavaUsesAtlasId, 1f);
                material.SetTexture(LavaPaletteId, _lavaPalette);
            }
            if (indexed)
            {
                material.SetFloat(LiquidUsesAtlasId, 1f);
                material.SetFloat(LiquidPaletteRowId, paletteRow);
                material.SetTexture(LiquidPalettesId, _liquidPalettes);
            }
            if (indexed || shimmer)
                material.SetFloat(LiquidRefractionId, front ? 1f : 0f);
            if (shimmer)
                material.SetFloat(ShimmerVertexColorsId, 1f);
            _materialCache[key] = material;
            return material;
        }
    }
}
