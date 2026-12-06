using System;
using System.Collections.Generic;
using UnityEngine;

namespace TerrariaMod.World
{
    public partial class TerrariaChunkRenderer
    {
        public struct WaterRippleImpulse
        {
            public float WorldX;
            public float WorldY;
            public float StartTime;
            public float Duration;
            public float Amplitude;
            public float MaxRadius;
        }

        private static readonly WaterRippleImpulse[] s_ripples = new WaterRippleImpulse[16];
        private static int s_rippleCursor;
        private static float s_latestRippleEndTime;

        /// <summary>
        /// Emits a physical traveling wave disturbance on nearby exposed liquid surface quads.
        /// </summary>
        public static void EmitWaterRippleImpulse(float worldX, float worldY, float amplitude = 0.16f, float maxRadius = 4.2f, float duration = 0.78f)
        {
            float now = Time.time;
            s_ripples[s_rippleCursor] = new WaterRippleImpulse
            {
                WorldX = worldX,
                WorldY = worldY,
                StartTime = now,
                Duration = duration,
                Amplitude = amplitude,
                MaxRadius = maxRadius
            };
            s_rippleCursor = (s_rippleCursor + 1) % s_ripples.Length;
            if (now + duration > s_latestRippleEndTime)
                s_latestRippleEndTime = now + duration;
        }

        private sealed class ChunkLayer
        {
            public readonly string LayerName;
            public readonly string SortingLayerName;
            public readonly int SortingOrder;
            public readonly int RenderQueue;

            private GameObject _go;
            private MeshFilter _filter;
            private MeshRenderer _renderer;
            private Mesh _mesh;

            private readonly List<Vector3> _verts = new List<Vector3>(2048);
            private readonly List<Vector2> _uvs = new List<Vector2>(2048);
            private readonly List<Color32> _colors = new List<Color32>(2048);
            private readonly Dictionary<Texture2D, List<int>> _submeshTris = new Dictionary<Texture2D, List<int>>(12);
            private readonly List<Texture2D> _orderedTextures = new List<Texture2D>(12);
            private readonly List<Material> _submeshMaterials = new List<Material>(12);
            private Material[] _sharedMaterialsArray = Array.Empty<Material>();

            private struct WindQuad
            {
                public int VertBase;
                public int Tx;
                public int Ty;
                public int RootY;
                public int SegIdx;
                public float BaseBLx;
                public float BaseTLx;
                public float BaseTRx;
                public float BaseBRx;
                public float Amp;
                public bool WindBlocked;
                public bool IsHanging;
            }
            private struct WaveQuad
            {
                public int VertBase;
                public float BaseTLx;
                public float BaseTRx;
                public float BaseTLy;
                public float BaseTRy;
                public bool PinLeft;
                public bool PinRight;
                public float WaveScale;
            }

            private readonly List<WindQuad> _windQuads = new List<WindQuad>(32);
            private readonly List<(int vertex, Vector2 uv, int ticksPerFrame)> _flowUVs = new List<(int, Vector2, int)>();
            private readonly List<WaveQuad> _waveQuads = new List<WaveQuad>();
            private readonly List<(int vertex, Vector4 uv)> _shimmerSparkleVertices = new();
            private readonly List<Vector4> _shimmerSparkleUvs = new();
            private int _flowTick = -1;

            public ChunkLayer(string layerName, int sortingOrder, int renderQueue, string sortingLayerName = "Default")
            {
                LayerName = layerName;
                SortingLayerName = sortingLayerName;
                SortingOrder = sortingOrder;
                RenderQueue = renderQueue;
            }

            public void EnsureInitialized(Transform parent)
            {
                if (_go != null) return;
                _go = new GameObject(LayerName);
                _go.transform.SetParent(parent, false);
                _filter = _go.AddComponent<MeshFilter>();
                _renderer = _go.AddComponent<MeshRenderer>();
                _renderer.sortingLayerName = SortingLayerName;
                _renderer.sortingOrder = SortingOrder;
                _mesh = new Mesh { name = $"Chunk_{LayerName}" };
                _mesh.MarkDynamic();
                _filter.sharedMesh = _mesh;
                _go.SetActive(false);
            }

            public void ClearBuffers()
            {
                _verts.Clear();
                _uvs.Clear();
                _colors.Clear();
                _windQuads.Clear();
                _flowUVs.Clear();
                _waveQuads.Clear();
                _shimmerSparkleVertices.Clear();
                _flowTick = -1;
                foreach (var list in _submeshTris.Values)
                    list.Clear();
                _orderedTextures.Clear();
            }

            public void RegisterLastQuadWind(int tx, int ty, float amp, bool windBlocked)
            {
                if (_verts.Count < 4) return;
                int bv = _verts.Count - 4;
                _windQuads.Add(new WindQuad
                {
                    VertBase = bv,
                    Tx = tx,
                    Ty = ty,
                    RootY = ty,
                    SegIdx = 0,
                    BaseBLx = _verts[bv].x,
                    BaseTLx = _verts[bv + 1].x,
                    BaseTRx = _verts[bv + 2].x,
                    BaseBRx = _verts[bv + 3].x,
                    Amp = amp,
                    WindBlocked = windBlocked,
                    IsHanging = false
                });
            }

            public void RegisterLastQuadVineWind(int tx, int ty, int rootY, int segIdx, float amp, bool windBlocked)
            {
                if (_verts.Count < 4) return;
                int bv = _verts.Count - 4;
                _windQuads.Add(new WindQuad
                {
                    VertBase = bv,
                    Tx = tx,
                    Ty = ty,
                    RootY = rootY,
                    SegIdx = segIdx,
                    BaseBLx = _verts[bv].x,
                    BaseTLx = _verts[bv + 1].x,
                    BaseTRx = _verts[bv + 2].x,
                    BaseBRx = _verts[bv + 3].x,
                    Amp = amp,
                    WindBlocked = windBlocked,
                    IsHanging = true
                });
            }

            private static float CumulativeVineOffset(float sway, int segPoint)
            {
                if (segPoint <= 0) return 0f;
                // Smooth catenary/pendulum deflection from ceiling anchor (segPoint == 0 => exact 0).
                // Shared continuously between bottom of segment k and top of segment k+1 (zero tearing).
                float s = segPoint;
                float curve = 0.28f * s + 0.055f * s * s;
                return Mathf.Clamp(sway * curve, -1.35f, 1.35f);
            }

            public void ApplyWind(WindGrid windGrid, float time)
            {
                if (_windQuads.Count == 0 || _mesh == null || _go == null || !_go.activeSelf) return;
                for (int i = 0; i < _windQuads.Count; i++)
                {
                    var wq = _windQuads[i];
                    if (wq.IsHanging)
                    {
                        float ambient = wq.WindBlocked ? 0f : WindGrid.GetVineAmbientAngle(wq.Tx, wq.RootY, time) * wq.Amp;
                        float push = windGrid != null ? windGrid.GetVineChainPush(wq.Tx, wq.RootY, wq.SegIdx) * 0.72f : 0f;
                        float sway = ambient + push;
                        float dxTop = CumulativeVineOffset(sway, wq.SegIdx);
                        float dxBot = CumulativeVineOffset(sway, wq.SegIdx + 1);

                        Vector3 bl = _verts[wq.VertBase];
                        Vector3 tl = _verts[wq.VertBase + 1];
                        Vector3 tr = _verts[wq.VertBase + 2];
                        Vector3 br = _verts[wq.VertBase + 3];
                        tl.x = wq.BaseTLx + dxTop;
                        tr.x = wq.BaseTRx + dxTop;
                        bl.x = wq.BaseBLx + dxBot;
                        br.x = wq.BaseBRx + dxBot;
                        _verts[wq.VertBase] = bl;
                        _verts[wq.VertBase + 1] = tl;
                        _verts[wq.VertBase + 2] = tr;
                        _verts[wq.VertBase + 3] = br;
                    }
                    else
                    {
                        float ambient = wq.WindBlocked ? 0f : WindGrid.GetAmbientWind(wq.Tx, wq.Ty, time) * wq.Amp;
                        float push = windGrid != null ? windGrid.GetPushOffset(wq.Tx, wq.Ty) : 0f;
                        float dx = ambient + push;

                        Vector3 tl = _verts[wq.VertBase + 1];
                        Vector3 tr = _verts[wq.VertBase + 2];
                        tl.x = wq.BaseTLx + dx;
                        tr.x = wq.BaseTRx + dx;
                        _verts[wq.VertBase + 1] = tl;
                        _verts[wq.VertBase + 2] = tr;
                    }
                }
                _mesh.SetVertices(_verts);
            }

            public void Recycle()
            {
                ClearBuffers();
                if (_mesh != null)
                    _mesh.Clear();
                if (_renderer != null)
                    _renderer.sharedMaterials = Array.Empty<Material>();
                if (_go != null)
                    _go.SetActive(false);
            }

            public void Dispose()
            {
                if (_filter != null) _filter.sharedMesh = null;
                if (_renderer != null) _renderer.sharedMaterials = Array.Empty<Material>();
                if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
                _mesh = null;
            }

            public void AddQuad(
                Texture2D tex,
                float wx, float wy, float ww, float wh, float wz,
                float px, float pyFromTop, float pw, float ph,
                Color32 col)
            {
                AddQuad(tex, wx, wy, ww, wh, wz, px, pyFromTop, pw, ph, col, col, col, col);
            }

            public void AddQuad(
                Texture2D tex,
                float wx, float wy, float ww, float wh, float wz,
                float px, float pyFromTop, float pw, float ph,
                Color32 cBL, Color32 cTL, Color32 cTR, Color32 cBR, float topRightOffset = 0f,
                Vector2 bottomInset = default, Vector2 topInset = default, bool slowLiquidFrame = false,
                bool indexedLiquidAtlas = false, bool clampVerticalUv = true)
            {
                var tris = GetTriList(tex);
                int baseVert = _verts.Count;

                _verts.Add(new Vector3(wx + bottomInset.x, wy, wz));
                _verts.Add(new Vector3(wx + topInset.x, wy + wh, wz));
                _verts.Add(new Vector3(wx + ww - topInset.y, wy + wh + topRightOffset, wz));
                _verts.Add(new Vector3(wx + ww - bottomInset.y, wy, wz));

                const float eps = 0.15f;
                float tw = tex.width;
                float th = tex.height;
                float u0 = (px + eps) / tw;
                float u1 = (px + pw - eps) / tw;
                if (!indexedLiquidAtlas)
                {
                    u0 = Mathf.Clamp01(u0);
                    u1 = Mathf.Clamp01(u1);
                }
                float vTop = 1f - (pyFromTop + eps) / th;
                float vBot = 1f - (pyFromTop + ph - eps) / th;
                if (clampVerticalUv)
                {
                    vTop = Mathf.Clamp01(vTop);
                    vBot = Mathf.Clamp01(vBot);
                }
                if (slowLiquidFrame)
                {
                    vTop = -vTop;
                    vBot = -vBot;
                }

                _uvs.Add(new Vector2(u0, vBot));
                _uvs.Add(new Vector2(u0, vTop));
                _uvs.Add(new Vector2(u1, vTop));
                _uvs.Add(new Vector2(u1, vBot));

                _colors.Add(cBL);
                _colors.Add(cTL);
                _colors.Add(cTR);
                _colors.Add(cBR);

                tris.Add(baseVert);
                tris.Add(baseVert + 1);
                tris.Add(baseVert + 2);
                tris.Add(baseVert);
                tris.Add(baseVert + 2);
                tris.Add(baseVert + 3);
            }

            public void AddLiquidSlice(Texture2D tex, int tileX, int tileY, RectInt bounds, RectInt slice,
                int sourceX, int sourceY, Color32 bl, Color32 tl, Color32 tr, Color32 br, float opacity,
                bool slowFrame = false, bool indexed = false, bool clampVerticalUv = true)
            {
                const float pixel = 1f / 16f;
                int offsetX = slice.xMin - bounds.xMin;
                int offsetY = slice.yMin - bounds.yMin;
                float x0 = slice.xMin * pixel;
                float x1 = slice.xMax * pixel;
                float y0 = 1f - slice.yMax * pixel;
                float y1 = 1f - slice.yMin * pixel;
                Color32 lowerLeft = Color32.Lerp(bl, br, x0);
                Color32 upperLeft = Color32.Lerp(tl, tr, x0);
                Color32 lowerRight = Color32.Lerp(bl, br, x1);
                Color32 upperRight = Color32.Lerp(tl, tr, x1);
                AddQuad(tex, tileX + slice.xMin * pixel, -tileY - slice.yMax * pixel,
                    slice.width * pixel, slice.height * pixel, 0f,
                    sourceX + offsetX, sourceY + offsetY, slice.width, slice.height,
                    ScaleAlpha(Color32.Lerp(lowerLeft, upperLeft, y0), opacity),
                    ScaleAlpha(Color32.Lerp(lowerLeft, upperLeft, y1), opacity),
                    ScaleAlpha(Color32.Lerp(lowerRight, upperRight, y1), opacity),
                    ScaleAlpha(Color32.Lerp(lowerRight, upperRight, y0), opacity),
                    slowLiquidFrame: slowFrame, indexedLiquidAtlas: indexed, clampVerticalUv: clampVerticalUv);
            }

            public void AddTileSlope(
                Texture2D tex, float wx, float wy, float wz, float px, float pyFromTop, byte slope,
                Color32 cBL, Color32 cTL, Color32 cTR, Color32 cBR)
            {
                // TileDrawing's slope branch draws 2-pixel strips, then caps the solid top or bottom edge.
                bool solidAtBottom = slope <= 2;
                for (int column = 0; column < 16; column += 2)
                {
                    RectInt solid = TerrainLiquidSlice(slope, column, solid: true);
                    int height = solidAtBottom ? solid.height - 2 : solid.height;
                    if (height == 0) continue;
                    int sourceTop = solidAtBottom ? 0 : 16 - height;
                    AddSlice(column, solid.yMin, sourceTop, 2, height);
                }

                int capTop = solidAtBottom ? 14 : 0;
                AddSlice(0, capTop, capTop, 16, 2);

                void AddSlice(int left, int top, int sourceTop, int width, int height)
                {
                    const float pixel = 1f / 16f;
                    float x0 = left * pixel;
                    float x1 = (left + width) * pixel;
                    float y0 = (16 - top - height) * pixel;
                    float y1 = (16 - top) * pixel;
                    Color32 lowerLeft = Color32.Lerp(cBL, cBR, x0);
                    Color32 lowerRight = Color32.Lerp(cBL, cBR, x1);
                    Color32 upperLeft = Color32.Lerp(cTL, cTR, x0);
                    Color32 upperRight = Color32.Lerp(cTL, cTR, x1);
                    AddQuad(tex, wx + x0, wy + y0, width * pixel, height * pixel, wz,
                        px + left, pyFromTop + sourceTop, width, height,
                        Color32.Lerp(lowerLeft, upperLeft, y0), Color32.Lerp(lowerLeft, upperLeft, y1),
                        Color32.Lerp(lowerRight, upperRight, y1), Color32.Lerp(lowerRight, upperRight, y0));
                }
            }

            /// <summary>
            /// Samples vanilla Waterfall_*.png's vertical shaft (x=10..19, y=24..39) flowing top -> bottom.
            /// Bright outer ripple edge faces outward (away from wall) based on flow direction.
            /// </summary>
            public void AddWaterfallVertical(Texture2D atlas, Rect rect, int flowDir, int ticksPerFrame,
                Color32 bl, Color32 tl, Color32 tr, Color32 br, float pyFromTop = 24f, float ph = 16f)
            {
                AddQuad(atlas, rect.x, rect.y, rect.width, rect.height, 0.09f, 10f, pyFromTop, 10f, ph, bl, tl, tr, br);
                int start = _uvs.Count - 4;
                if (flowDir > 0)
                {
                    (_uvs[start], _uvs[start + 3]) = (_uvs[start + 3], _uvs[start]);
                    (_uvs[start + 1], _uvs[start + 2]) = (_uvs[start + 2], _uvs[start + 1]);
                }
                for (int i = start; i < start + 4; i++)
                    _flowUVs.Add((i, _uvs[i], ticksPerFrame));
            }

            /// <summary>
            /// Samples vanilla Waterfall_*.png's native horizontal stream (x=16..31, y=0..15) with bright top foam
            /// and native horizontal ripple motion (right -> left natively; mirrored for left -> right).
            /// </summary>
            public void AddWaterfallHorizontal(Texture2D atlas, Rect rect, int flowDir, int ticksPerFrame,
                Color32 bl, Color32 tl, Color32 tr, Color32 br,
                float px = 16f, float pw = 16f, float ph = 8f, float endDrop = 0f, float topEndDrop = 0f)
            {
                AddQuad(atlas, rect.x, rect.y, rect.width, rect.height, 0.09f, px, 0f, pw, ph, bl, tl, tr, br);
                int start = _uvs.Count - 4;
                if (flowDir > 0)
                {
                    (_uvs[start], _uvs[start + 3]) = (_uvs[start + 3], _uvs[start]);
                    (_uvs[start + 1], _uvs[start + 2]) = (_uvs[start + 2], _uvs[start + 1]);
                }
                if (endDrop > 0f)
                {
                    int end = flowDir > 0 ? start + 2 : start;
                    var offset = new Vector3(0f, endDrop, 0f);
                    _verts[end] -= offset;
                    _verts[end + 1] -= offset;
                }
                else if (topEndDrop > 0f)
                {
                    // Slope only the downstream top edge so the bottom stays flush against the floor.
                    int topEnd = flowDir > 0 ? start + 2 : start + 1;
                    _verts[topEnd] -= new Vector3(0f, topEndDrop, 0f);
                }
                for (int i = start; i < start + 4; i++)
                    _flowUVs.Add((i, _uvs[i], ticksPerFrame));
            }

            /// <summary>
            /// Samples vanilla Waterfall_*.png's exact 10px-wide curved bend (x=10..19, y=0..ph),
            /// aligning pixel-for-pixel with the 10px vertical shaft (x=10..19, y=24..39) below it.
            /// </summary>
            public void AddWaterfallCorner(Texture2D atlas, Rect rect, int direction, int ticksPerFrame,
                Color32 bl, Color32 tl, Color32 tr, Color32 br, float ph = 16f)
            {
                AddQuad(atlas, rect.x, rect.y, rect.width, rect.height, 0.09f, 10f, 0f, 10f, ph, bl, tl, tr, br);
                int start = _uvs.Count - 4;
                if (direction > 0)
                {
                    // Native art curves from right -> down; mirror horizontally for left -> down turns.
                    (_uvs[start], _uvs[start + 3]) = (_uvs[start + 3], _uvs[start]);
                    (_uvs[start + 1], _uvs[start + 2]) = (_uvs[start + 2], _uvs[start + 1]);
                }
                for (int i = start; i < start + 4; i++)
                    _flowUVs.Add((i, _uvs[i], ticksPerFrame));
            }

            public void AnimateWaterfalls(float time)
            {
                if (_flowUVs.Count == 0) return;
                int tick = Mathf.FloorToInt(time * TerrariaPhysics.TicksPerSecond);
                if (_flowTick >= 0 &&
                    tick / Waterfalls.RegularFrameTicks == _flowTick / Waterfalls.RegularFrameTicks &&
                    tick / Waterfalls.SlowFrameTicks == _flowTick / Waterfalls.SlowFrameTicks)
                    return;
                _flowTick = tick;
                foreach (var (vertex, uv, ticksPerFrame) in _flowUVs)
                    _uvs[vertex] = new Vector2(uv.x + ((tick / ticksPerFrame) & 15) / 16f, uv.y);
                _mesh.SetUVs(0, _uvs);
            }

            public void RegisterLastQuadShimmerSparkles(int tileX, int tileY, RectInt bounds, float rowOffset, float opacity, bool interior)
            {
                // Store the tile and its original quad coordinates together so moving the surface
                // vertices cannot shift the sparkle frame or its color interpolation.
                // Zero means no overlay. The sign distinguishes the interior animation.
                float sparkleRow = interior ? -(1f + rowOffset) : 1f + rowOffset;
                for (int i = _verts.Count - 4; i < _verts.Count; i++)
                {
                    Vector3 vertex = _verts[i];
                    float u = Mathf.Clamp01(((vertex.x - tileX) * 16f - bounds.x) / bounds.width);
                    float v = Mathf.Clamp01(((-vertex.y - tileY) * 16f - bounds.y) / bounds.height);
                    _shimmerSparkleVertices.Add((i, new Vector4(tileX + u * 0.5f, tileY + v * 0.5f, sparkleRow, opacity)));
                }
            }

            public void RegisterLastQuadSurfaceWave(bool pinLeft, bool pinRight, float waveScale)
            {
                int b = _verts.Count - 4;
                _waveQuads.Add(new WaveQuad
                {
                    VertBase = b,
                    BaseTLx = _verts[b + 1].x,
                    BaseTRx = _verts[b + 2].x,
                    BaseTLy = _verts[b + 1].y,
                    BaseTRy = _verts[b + 2].y,
                    PinLeft = pinLeft,
                    PinRight = pinRight,
                    WaveScale = waveScale
                });
            }

            public void AnimateWaterSurface(float time)
            {
                if (_waveQuads.Count == 0 || _mesh == null || _go == null || !_go.activeSelf) return;
                bool hasRipples = time <= s_latestRippleEndTime + 0.05f;
                bool vertsDirty = false;
                for (int i = 0; i < _waveQuads.Count; i++)
                {
                    var q = _waveQuads[i];
                    float dyL = SampleAmbientSurfaceWave(q.BaseTLx, time)
                              + (hasRipples ? SampleWaterRippleDisplacement(q.BaseTLx, q.BaseTLy, time) : 0f);
                    float dyR = SampleAmbientSurfaceWave(q.BaseTRx, time)
                              + (hasRipples ? SampleWaterRippleDisplacement(q.BaseTRx, q.BaseTRy, time) : 0f);
                    float minTopLeft = _verts[q.VertBase].y + 0.06f;
                    float minTopRight = _verts[q.VertBase + 3].y + 0.06f;
                    float targetTLy = q.PinLeft ? q.BaseTLy : Mathf.Max(minTopLeft, q.BaseTLy + dyL * q.WaveScale);
                    float targetTRy = q.PinRight ? q.BaseTRy : Mathf.Max(minTopRight, q.BaseTRy + dyR * q.WaveScale);
                    Vector3 tl = _verts[q.VertBase + 1];
                    Vector3 tr = _verts[q.VertBase + 2];
                    if (Mathf.Abs(tl.y - targetTLy) > 0.0005f || Mathf.Abs(tr.y - targetTRy) > 0.0005f)
                    {
                        tl.y = targetTLy;
                        tr.y = targetTRy;
                        _verts[q.VertBase + 1] = tl;
                        _verts[q.VertBase + 2] = tr;
                        vertsDirty = true;
                    }
                }

                if (vertsDirty) _mesh.SetVertices(_verts);
            }

            private static float SampleAmbientSurfaceWave(float worldX, float time)
            {
                return Mathf.Sin(worldX * 0.68f + time * 1.55f) * 0.044f
                     + Mathf.Sin(worldX * 1.28f - time * 1.05f) * 0.022f
                     + Mathf.Sin(worldX * 2.25f + time * 1.95f) * 0.009f;
            }

            private static float SampleWaterRippleDisplacement(float worldX, float worldY, float time)
            {
                float sum = 0f;
                for (int i = 0; i < s_ripples.Length; i++)
                {
                    var r = s_ripples[i];
                    if (r.Duration <= 0f) continue;
                    float age = time - r.StartTime;
                    if (age < 0f || age >= r.Duration) continue;
                    float dy = Mathf.Abs(worldY - r.WorldY);
                    if (dy > 3.5f) continue;
                    float dx = Mathf.Abs(worldX - r.WorldX);
                    if (dx > r.MaxRadius) continue;

                    float lifeFade = 1f - age / r.Duration;
                    float radialFade = (1f - dx / r.MaxRadius) * (1f - dy / 3.5f);
                    float wave = Mathf.Sin(dx * 4.8f - age * 16f);
                    sum += wave * r.Amplitude * lifeFade * lifeFade * radialFade;
                }
                return Mathf.Clamp(sum, -0.20f, 0.24f);
            }

            public void AddSolidQuad(Texture2D tex, float wx, float wy, float ww, float wh, float wz, Color32 col)
            {
                var tris = GetTriList(tex);
                int baseVert = _verts.Count;

                _verts.Add(new Vector3(wx, wy, wz));
                _verts.Add(new Vector3(wx, wy + wh, wz));
                _verts.Add(new Vector3(wx + ww, wy + wh, wz));
                _verts.Add(new Vector3(wx + ww, wy, wz));

                _uvs.Add(new Vector2(0f, 0f));
                _uvs.Add(new Vector2(0f, 1f));
                _uvs.Add(new Vector2(1f, 1f));
                _uvs.Add(new Vector2(1f, 0f));

                _colors.Add(col);
                _colors.Add(col);
                _colors.Add(col);
                _colors.Add(col);

                tris.Add(baseVert);
                tris.Add(baseVert + 1);
                tris.Add(baseVert + 2);
                tris.Add(baseVert);
                tris.Add(baseVert + 2);
                tris.Add(baseVert + 3);
            }

            public bool Commit(Func<Texture2D, int, Material> getMaterial)
            {
                bool removeShimmerUvs = _shimmerSparkleUvs.Count > 0 && _shimmerSparkleVertices.Count == 0;
                _mesh.Clear(keepVertexLayout: !removeShimmerUvs);
                _shimmerSparkleUvs.Clear();
                if (_verts.Count == 0 || _orderedTextures.Count == 0)
                {
                    _renderer.sharedMaterials = Array.Empty<Material>();
                    _go.SetActive(false);
                    return false;
                }

                _mesh.SetVertices(_verts);
                _mesh.SetUVs(0, _uvs);
                if (_shimmerSparkleVertices.Count != 0)
                {
                    for (int i = 0; i < _verts.Count; i++)
                        _shimmerSparkleUvs.Add(Vector4.zero);
                    foreach (var (vertex, uv) in _shimmerSparkleVertices)
                        _shimmerSparkleUvs[vertex] = uv;
                    _mesh.SetUVs(1, _shimmerSparkleUvs);
                }
                _mesh.SetColors(_colors);
                _mesh.subMeshCount = _orderedTextures.Count;

                _submeshMaterials.Clear();
                for (int i = 0; i < _orderedTextures.Count; i++)
                {
                    Texture2D tex = _orderedTextures[i];
                    _mesh.SetTriangles(_submeshTris[tex], i, calculateBounds: false);
                    _submeshMaterials.Add(getMaterial(tex, RenderQueue));
                }
                _mesh.RecalculateBounds();
                _renderer.sortingLayerName = SortingLayerName;
                _renderer.sortingOrder = SortingOrder;
                if (_sharedMaterialsArray.Length != _submeshMaterials.Count)
                    _sharedMaterialsArray = new Material[_submeshMaterials.Count];
                for (int i = 0; i < _submeshMaterials.Count; i++)
                    _sharedMaterialsArray[i] = _submeshMaterials[i];
                _renderer.sharedMaterials = _sharedMaterialsArray;
                _go.SetActive(true);
                return true;
            }

            private List<int> GetTriList(Texture2D tex)
            {
                if (!_submeshTris.TryGetValue(tex, out var tris))
                {
                    tris = new List<int>(256);
                    _submeshTris[tex] = tris;
                }
                if (tris.Count == 0)
                    _orderedTextures.Add(tex);
                return tris;
            }
        }
    }
}
