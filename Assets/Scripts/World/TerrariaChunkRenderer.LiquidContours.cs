using System;
using UnityEngine;

namespace TerrariaMod.World
{
    public partial class TerrariaChunkRenderer
    {
        internal const string WaterAtlasKey = "WaterFlowAtlas";
        internal const string LavaAtlasKey = "LavaFlowAtlas";
        internal const string HoneyAtlasKey = "HoneyFlowAtlas";
        internal const string ShimmerAtlasKey = "ShimmerFlowAtlas";
        internal const string LavaPalettePath = "content/packedimages/Misc25_P";
        internal const int LiquidContourPadding = 4;
        internal const int LiquidContourFallReach = 10 + LiquidContourPadding;
        private const float LiquidBackOpacity = 0.42f;

        private static readonly string[] LiquidAtlasKeys = { WaterAtlasKey, LavaAtlasKey, HoneyAtlasKey, ShimmerAtlasKey };
        // Chunk meshes and surface queries are built synchronously. Keep one scratch cache for each use.
        private static readonly LiquidRenderCache ContourCache = new LiquidRenderCache();
        private static readonly LiquidRenderCache SurfaceCache = new LiquidRenderCache();

        internal sealed class LiquidRenderCache
        {
            private static readonly int[] FallLength = { 10, 3, 2, 10 };

            private struct Cell
            {
                public float Amount;
                public float Level;
                public float Opacity;
                public byte Type;
                public byte VisibleType;
                public bool Solid;
                public bool HalfBrick;
                public bool Source;
                public bool Visible => Level > 0f && (!Solid || HalfBrick);
                public bool Obstructed => Visible || Solid || HalfBrick;
                public bool TopEdge, BottomEdge, LeftEdge, RightEdge;
                public float Left, Right, Top, Bottom;
                public float VisibleLeft, VisibleRight, VisibleTop, VisibleBottom;
                public int FrameX, FrameY;
            }

            private Cell[] _cells = Array.Empty<Cell>();
            private int _left, _top, _width, _height;

            private ref Cell At(int x, int y) => ref _cells[(x - _left) * _height + y - _top];

            public bool Prepare(WorldMap world, int left, int top, int right, int bottom)
            {
                bool hasLiquid = false;
                int scanTop = Math.Max(0, top - LiquidContourFallReach);
                int scanBottom = Math.Min(world.Height, bottom + LiquidContourPadding);
                for (int x = Math.Max(0, left - LiquidContourPadding);
                     x < Math.Min(world.Width, right + LiquidContourPadding) && !hasLiquid; x++)
                    for (int y = scanTop; y < scanBottom; y++)
                        if (world.Liquid[world.Index(x, y)] != 0)
                        {
                            hasLiquid = true;
                            break;
                        }
                if (!hasLiquid) return false;

                _left = left - LiquidContourPadding;
                _top = top - LiquidContourFallReach - 1;
                _width = right - _left + LiquidContourPadding;
                _height = bottom - _top + LiquidContourPadding;
                int size = _width * _height;
                if (_cells.Length < size) _cells = new Cell[size];

                // LiquidRenderer.InternalPrepareDraw: build the raw samples before deriving visible coverage.
                for (int x = _left; x < _left + _width; x++)
                    for (int y = _top; y < _top + _height; y++)
                    {
                        ref Cell cell = ref At(x, y);
                        cell = default;
                        cell.Solid = TileRules.IsSolidForLiquid(world, x, y);
                        if (!world.InBounds(x, y)) continue;
                        int index = world.Index(x, y);
                        cell.Amount = world.Liquid[index] / 255f;
                        cell.Type = world.LiquidType[index];
                        if (world.IsHalfBrick(x, y) && !TileRules.IsSolidTop(world, x, y) && y > 0)
                        {
                            int above = index - 1;
                            cell.HalfBrick = world.Liquid[above] != 0;
                            if (cell.HalfBrick && cell.Amount == 0f) cell.Type = world.LiquidType[above];
                        }
                    }

                SeedVisibleLevels();
                ExtendFalls();
                BuildEdges();
                SmoothEdges();
                AlignLedges();
                FrameNotches();
                return true;
            }

            private static bool SameLiquid(in Cell a, in Cell b) =>
                a.Amount > 0f && b.Amount > 0f && a.Type == b.Type && !a.Solid && !b.Solid;

            private void SeedVisibleLevels()
            {
                for (int x = _left + 1; x < _left + _width - 1; x++)
                    for (int y = _top + 1; y < _top + _height - 1; y++)
                    {
                        ref Cell cell = ref At(x, y);
                        ref Cell above = ref At(x, y - 1);
                        if (cell.HalfBrick && above.Amount > 0f)
                            cell.Level = 1f;
                        else if (cell.Amount > 0f)
                            cell.Level = cell.Amount;
                        else
                        {
                            ref Cell below = ref At(x, y + 1);
                            ref Cell left = ref At(x - 1, y);
                            ref Cell right = ref At(x + 1, y);
                            if (SameLiquid(above, below))
                            {
                                cell.Level = (above.Amount + below.Amount) * 0.5f;
                                cell.Type = above.Type;
                            }
                            if (SameLiquid(left, right))
                            {
                                cell.Level = Mathf.Max(cell.Level, (left.Amount + right.Amount) * 0.5f);
                                cell.Type = left.Type;
                            }
                        }
                        cell.Source = cell.Visible;
                        cell.VisibleType = cell.Type;
                    }
            }

            // 0xc65e70–0xc65edc: one visible source extends by its liquid kind's length, with no new physical liquid.
            private void ExtendFalls()
            {
                for (int x = _left + 1; x < _left + _width - 1; x++)
                    for (int y = _top + 1; y < _top + _height - 1; y++)
                    {
                        ref Cell source = ref At(x, y);
                        if (!source.Source || source.Type >= FallLength.Length) continue;
                        source.Opacity = 1f;
                        source.VisibleType = source.Type;
                        int length = FallLength[source.Type];
                        for (int step = 1; step <= length && y + step < _top + _height - 1; step++)
                        {
                            ref Cell target = ref At(x, y + step);
                            if (target.Solid) break;
                            float weight = 1f - step / (length + 1f);
                            target.Level = Mathf.Max(target.Level, source.Level * weight);
                            target.Opacity = weight;
                            target.VisibleType = source.Type;
                        }
                    }
            }

            private void BuildEdges()
            {
                for (int x = _left + 1; x < _left + _width - 1; x++)
                    for (int y = _top + 1; y < _top + _height - 1; y++)
                    {
                        ref Cell c = ref At(x, y);
                        if (!c.Visible) continue;
                        ref Cell above = ref At(x, y - 1);
                        ref Cell below = ref At(x, y + 1);
                        ref Cell left = ref At(x - 1, y);
                        ref Cell right = ref At(x + 1, y);
                        float remaining = 1f - c.Level;
                        c.Left = left.Obstructed ? 0f : right.Level * remaining;
                        c.Right = right.Obstructed ? 1f : 1f - left.Level * remaining;
                        c.Top = above.Visible ? 0f : below.Level * remaining;
                        c.Bottom = below.Obstructed ? 1f : 1f - above.Level * remaining;
                        c.LeftEdge = c.Left > 0f || (!left.Visible && !left.Solid);
                        c.RightEdge = c.Right < 1f || (!right.Visible && !right.Solid);
                        c.TopEdge = c.Top > 0f || (!above.Visible && !above.Solid);
                        c.BottomEdge = c.Bottom < 1f || (!below.Visible && !below.Solid);

                        // InternalPrepareDraw (0xc660d8–0xc66148) tests the top before the side parity.
                        c.FrameX = c.LeftEdge == c.RightEdge ? 16 : c.LeftEdge ? 0 : 32;
                        c.FrameY = (c.TopEdge, c.LeftEdge, c.RightEdge) switch
                        {
                            (true, true, true) => 16,
                            (true, _, _) => 0,
                            (false, false, false) => 48,
                            (false, true, true) => 32,
                            _ => (y & 1) == 0 ? 32 : 16
                        };
                    }
            }

            // 0xc661c0–0xc662b8: 1:2:1 weighting along an exposed edge with visible liquid at both ends.
            private void SmoothEdges()
            {
                for (int x = _left + 2; x < _left + _width - 2; x++)
                    for (int y = _top + 2; y < _top + _height - 2; y++)
                    {
                        ref Cell c = ref At(x, y);
                        if (!c.Visible) continue;
                        ref Cell above = ref At(x, y - 1);
                        ref Cell below = ref At(x, y + 1);
                        ref Cell left = ref At(x - 1, y);
                        ref Cell right = ref At(x + 1, y);
                        bool vertical = above.Visible && below.Visible;
                        bool horizontal = left.Visible && right.Visible;
                        c.VisibleLeft = vertical && c.LeftEdge ? (2f * c.Left + above.Left + below.Left) * 0.25f : c.Left;
                        c.VisibleRight = vertical && c.RightEdge ? (2f * c.Right + above.Right + below.Right) * 0.25f : c.Right;
                        c.VisibleTop = horizontal && c.TopEdge ? (2f * c.Top + left.Top + right.Top) * 0.25f : c.Top;
                        c.VisibleBottom = horizontal && c.BottomEdge ? (2f * c.Bottom + left.Bottom + right.Bottom) * 0.25f : c.Bottom;
                    }
            }

            private void AlignLedges()
            {
                for (int x = _left + 2; x < _left + _width - 2; x++)
                    for (int y = _top + 2; y < _top + _height - 2; y++)
                    {
                        ref Cell c = ref At(x, y);
                        if (c.Amount == 0f || !c.Visible) continue;
                        ref Cell below = ref At(x, y + 1);
                        if (c.TopEdge && !c.BottomEdge && c.LeftEdge != c.RightEdge)
                        {
                            if (c.LeftEdge) c.VisibleLeft = below.VisibleLeft;
                            else c.VisibleRight = below.VisibleRight;
                            c.VisibleTop = At(x + (c.LeftEdge ? 1 : -1), y).VisibleTop;
                        }
                        else if (below.FrameX == 16 && below.FrameY == 32)
                        {
                            if (c.VisibleLeft > 0.5f)
                            {
                                c.VisibleLeft = 0f;
                                c.FrameX = c.FrameY = 0;
                            }
                            else if (c.VisibleRight < 0.5f)
                            {
                                c.VisibleRight = 1f;
                                c.FrameX = 32;
                                c.FrameY = 0;
                            }
                        }
                    }
            }

            private void FrameNotches()
            {
                for (int x = _left + 2; x < _left + _width - 2; x++)
                    for (int y = _top + 2; y < _top + _height - 2; y++)
                    {
                        ref Cell c = ref At(x, y);
                        if (c.Amount == 0f || !c.Visible || c.TopEdge || c.BottomEdge || c.LeftEdge || c.RightEdge) continue;
                        ref Cell above = ref At(x, y - 1);
                        bool leftNotch = At(x - 1, y).TopEdge && above.LeftEdge;
                        bool rightNotch = At(x + 1, y).TopEdge && above.RightEdge;
                        if (!leftNotch && !rightNotch) continue;
                        ref Cell side = ref At(x + (leftNotch ? -1 : 1), y);
                        c.FrameX = leftNotch ? Mathf.Max(4, (int)((1f - above.VisibleLeft) * 16f)) - 4
                            : 32 - Mathf.Min(16, (int)(above.VisibleRight * 16f) - 4);
                        c.FrameY = 44 + Mathf.Max(4, (int)((1f - side.VisibleTop) * 16f));
                        c.VisibleLeft = c.VisibleTop = 0f;
                        c.VisibleRight = c.VisibleBottom = 1f;
                    }
            }

            public bool TryGetDrawData(int x, int y, out byte type, out RectInt bounds, out Vector2Int frame, out float opacity, out bool surface)
            {
                type = default;
                bounds = default;
                frame = default;
                opacity = 0f;
                surface = false;
                ref Cell c = ref At(x, y);
                if (!c.Visible || c.VisibleType >= FallLength.Length || c.Opacity <= 0f ||
                    (c.Amount > 0f && c.Type != c.VisibleType)) return false;

                float left = Mathf.Min(0.75f, c.VisibleLeft);
                float right = Mathf.Max(0.25f, c.VisibleRight);
                float top = Mathf.Min(0.75f, c.VisibleTop);
                float bottom = Mathf.Max(0.25f, c.VisibleBottom);
                bool solidHalf = c.HalfBrick && c.Solid;
                if (solidHalf) bottom = Mathf.Min(0.5f, bottom);
                int topPixel = (int)(top * 16f);
                float widthPixels = (right - left) * 16f;
                int width = Mathf.CeilToInt(widthPixels);
                int height = (int)((bottom - top) * 16f);
                // The native sprite rectangle adds one row when the width exceeds the truncated height.
                if (widthPixels > height) height++;
                if (solidHalf) height = Mathf.Min(height, 8 - topPixel);
                if (width <= 0 || height <= 0) return false;
                bounds = new RectInt((int)(left * 16f), topPixel, width, height);
                frame = new Vector2Int(c.FrameX + (int)((1f - right) * 16f), c.FrameY + (int)((1f - bottom) * 16f));
                type = c.VisibleType;
                opacity = c.Opacity;
                surface = c.TopEdge && !At(x, y - 1).Obstructed;
                return true;
            }

            public bool BlocksWave(int x, int y) => At(x, y).Solid || At(x, y - 1).Obstructed;

            public bool HasStaticSurfaceFrame(int x, int y) => At(x, y).FrameX == 16 && At(x, y).FrameY == 0;
        }

        private static bool UseStaticLiquidSurfaceFrame(WorldMap world, int y)
        {
            double worldSurface = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;
            return y > worldSurface - 40;
        }

        private void EmitVisibleLiquid(WorldMap world, WorldLighting lighting, int x, int y, byte type,
            Texture2D atlas, Texture2D edgeTexture, RectInt bounds, Vector2Int frame, float opacity, bool surface,
            byte terrainSlope = 0, bool terrainHalf = false)
        {
            if (bounds.width <= 0 || bounds.height <= 0) return;
            GetLiquidCornerColors(type, lighting, x, y, out Color32 bl, out Color32 tl, out Color32 tr, out Color32 br);
            bool terrain = terrainSlope != 0 || terrainHalf;
            bool lava = type == LiquidSim.LiquidLava;
            float frontScale = opacity * GetFrontLiquidOpacity(type);
            float backScale = opacity * LiquidBackOpacity;

            const float pixel = 1f / 16f;
            float left = x + bounds.x * pixel;
            float bottom = -y - bounds.yMax * pixel;
            float width = bounds.width * pixel;
            float height = bounds.height * pixel;
            Texture2D texture = atlas != null ? atlas : edgeTexture;
            int sourceX = bounds.x;
            int sourceY = surface ? 0 : 16 - bounds.height;
            bool slowFrame = false;
            if (atlas != null)
            {
                // Preserve the corner offset. The sampler clamps against the edge of the atlas strip.
                sourceX = frame.x;
                sourceY = frame.y;
                bool staticSurface = terrain ? frame.x == 16 && frame.y == 0 : ContourCache.HasStaticSurfaceFrame(x, y);
                if (staticSurface && UseStaticLiquidSurfaceFrame(world, y))
                    sourceY = 1280;
                else
                    slowFrame = frame.x == 16;
            }

            bool waves = surface && bounds.height >= 2 && !terrain && !world.IsHalfBrick(x, y);
            int strips = waves ? Mathf.Min(4, bounds.width) : 1;
            bool pinLeft = waves && ContourCache.BlocksWave(x - 1, y);
            bool pinRight = waves && ContourCache.BlocksWave(x + 1, y);
            // The unbroken interior frame uses sparse glints with a separate animation phase.
            bool interiorSparkles = frame.x == 16 && frame.y % 80 == 48;
            bool drawShimmerSparkles = type == LiquidSim.LiquidShimmer && atlas != null &&
                (!interiorSparkles || ((x + y) & 1) == 0);
            float sparkleRowOffset = drawShimmerSparkles ? (frame.y - sourceY) / (float)atlas.height : 0f;
            if (!lava) EmitLayer(_liquidLayer, backScale);
            EmitLayer(_liquidFrontLayer, frontScale, drawShimmerSparkles);

            void EmitLayer(ChunkLayer layer, float scale, bool drawSparkles = false)
            {
                if (terrain)
                {
                    int sliceWidth = terrainHalf ? 16 : 2;
                    for (int column = 0; column < 16; column += sliceWidth)
                    {
                        RectInt slice = IntersectLiquidBounds(bounds, TerrainLiquidSlice(terrainSlope, column));
                        if (slice.width <= 0 || slice.height <= 0) continue;
                        layer.AddLiquidSlice(texture, x, y, bounds, slice, sourceX, sourceY, bl, tl, tr, br,
                            scale, slowFrame, indexed: atlas != null);
                        if (drawSparkles)
                            layer.RegisterLastQuadShimmerSparkles(x, y, bounds, sparkleRowOffset, opacity, interiorSparkles);
                    }
                    return;
                }

                Color32 bottomLeft = ScaleAlpha(bl, scale);
                Color32 topLeft = ScaleAlpha(tl, scale);
                Color32 topRight = ScaleAlpha(tr, scale);
                Color32 bottomRight = ScaleAlpha(br, scale);
                for (int i = 0; i < strips; i++)
                {
                    int from = i * bounds.width / strips;
                    int to = (i + 1) * bounds.width / strips;
                    float a = from / (float)bounds.width;
                    float b = to / (float)bounds.width;
                    layer.AddQuad(texture, left + from * pixel, bottom, (to - from) * pixel, height, 0f,
                        sourceX + from, sourceY, to - from, bounds.height,
                        Color32.Lerp(bottomLeft, bottomRight, a), Color32.Lerp(topLeft, topRight, a),
                        Color32.Lerp(topLeft, topRight, b), Color32.Lerp(bottomLeft, bottomRight, b),
                        slowLiquidFrame: slowFrame, indexedLiquidAtlas: atlas != null);

                    if (drawSparkles)
                        layer.RegisterLastQuadShimmerSparkles(x, y, bounds, sparkleRowOffset, opacity, interiorSparkles);
                    if (waves)
                        layer.RegisterLastQuadSurfaceWave(pinLeft: i == 0 && pinLeft, pinRight: i == strips - 1 && pinRight,
                            waveScale: lava ? 1.35f : 1f);
                }
            }

            if (terrain || edgeTexture == null || type is LiquidSim.LiquidWater or LiquidSim.LiquidShimmer) return;
            const float seal = 2f * pixel;
            float sealScale = lava ? frontScale : backScale + frontScale * (1f - backScale);
            bl = ScaleAlpha(bl, sealScale);
            tl = ScaleAlpha(tl, sealScale);
            tr = ScaleAlpha(tr, sealScale);
            br = ScaleAlpha(br, sealScale);
            float localBottom = 1f - bounds.yMax * pixel;
            float localLeft = bounds.x * pixel;
            if (bounds.x == 0)
                EmitSeal(x - 1, y, new Rect(1f - seal, localBottom, seal, height), bl, tl, tl, bl);
            if (bounds.xMax == 16)
                EmitSeal(x + 1, y, new Rect(0f, localBottom, seal, height), br, tr, tr, br);
            if (bounds.yMax == 16)
                EmitSeal(x, y + 1, new Rect(localLeft, 1f - seal, width, seal), bl, bl, br, br);
            if (bounds.y == 0)
                EmitSeal(x, y - 1, new Rect(localLeft, 0f, width, seal), tl, tl, tr, tr);

            void EmitSeal(int tileX, int tileY, Rect area, Color32 cBL, Color32 cTL, Color32 cTR, Color32 cBR)
            {
                if (!TileRules.IsSolidForLiquid(world, tileX, tileY) || world.IsHalfBrick(tileX, tileY) ||
                    world.GetSlope(tileX, tileY) is >= 1 and <= 4) return;
                float tileBottom = -tileY - 1f;
                _liquidLayer.AddQuad(edgeTexture, tileX + area.x, tileBottom + area.y, area.width, area.height,
                    0f, 0f, 10f, 16f, 4f, cBL, cTL, cTR, cBR);
            }
        }
    }
}
