using System;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla Terraria WaterShaderData-style GPU 2D physical wave field simulation.
    /// Runs a world-locked 320x200 ping-pong shallow-water wave equation (4x4 texels/tile = 4px vanilla precision, 80x50 tiles)
    /// with solid-wall &amp; dry-air reflective boundary masking, feeding TerrariaWaterDistort.shader.
    /// </summary>
    public sealed class WaterWaveField : IDisposable
    {
        private const int GridWidth = 320;
        private const int GridHeight = 200;
        private const int TexelsPerTile = 4;
        private const int TilesWide = GridWidth / TexelsPerTile;   // 80 tiles
        private const int TilesHigh = GridHeight / TexelsPerTile;  // 50 tiles
        private const float WorldWidth = TilesWide;
        private const float WorldHeight = TilesHigh;
        private const float FixedStep = 1f / 60f;
        private const int MaxBatchImpulses = 16;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int LiquidMaskId = Shader.PropertyToID("_LiquidMask");
        private static readonly int ScrollUvId = Shader.PropertyToID("_ScrollUV");
        private static readonly int ScrollOnlyId = Shader.PropertyToID("_ScrollOnly");
        private static readonly int WaveBoundsId = Shader.PropertyToID("_WaveBounds");
        private static readonly int WaveSpeedId = Shader.PropertyToID("_WaveSpeed");
        private static readonly int WaveDampingId = Shader.PropertyToID("_WaveDamping");
        private static readonly int ImpulseCountId = Shader.PropertyToID("_ImpulseCount");
        private static readonly int ImpulsesId = Shader.PropertyToID("_Impulses");

        private static readonly int GlobalWaveFieldId = Shader.PropertyToID("_TerrariaWaveField");
        private static readonly int GlobalWaveTexelSizeId = Shader.PropertyToID("_TerrariaWaveField_TexelSize");
        private static readonly int GlobalWaveMaskId = Shader.PropertyToID("_TerrariaWaveMask");
        private static readonly int GlobalWaveBoundsId = Shader.PropertyToID("_TerrariaWaveBounds");
        private static readonly int GlobalWaveActiveId = Shader.PropertyToID("_TerrariaWaveActive");

        private static readonly Vector4[] PendingImpulses = new Vector4[128];
        private static int _pendingCount;
        private static bool _maskDirtyGlobal;

        private readonly Vector4[] _batchImpulses = new Vector4[MaxBatchImpulses];
        private readonly Color32[] _maskPixels = new Color32[GridWidth * GridHeight];
        private readonly TerrariaChunkRenderer.LiquidRenderCache _liquidCache = new();

        private RenderTexture _rtA;
        private RenderTexture _rtB;
        private Texture2D _maskTex;
        private Material _simMat;

        private int _originX;
        private int _originY;
        private bool _hasOrigin;
        private bool _initialized;
        private float _stepAccum;
        private float _activeUntil;
        private float _nextMaskRefresh;

        public bool IsReady => _initialized && _rtA != null && _simMat != null;

        /// <summary>
        /// Queues a physical 2D wave disturbance at a world-space position (in tile units).
        /// </summary>
        public static void QueueRipple(Vector2 worldPos, float radius = 1.25f, float strength = 0.65f)
        {
            if (_pendingCount >= PendingImpulses.Length)
                return;
            PendingImpulses[_pendingCount++] = new Vector4(worldPos.x, worldPos.y, radius, strength);
        }

        /// <summary>
        /// Queues a directional swim/walk wake dipole (crest slightly ahead, gentle trough behind).
        /// </summary>
        public static void QueueDirectionalWake(Vector2 worldPos, Vector2 velocity, float radius = 1.15f, float strength = 0.55f)
        {
            float mag = velocity.magnitude;
            if (mag < 0.05f)
            {
                QueueRipple(worldPos, radius, strength);
                return;
            }
            Vector2 dir = velocity / mag;
            QueueRipple(worldPos + dir * 0.30f, radius, strength);
            QueueRipple(worldPos - dir * 0.35f, radius * 0.95f, -strength * 0.65f);
        }

        public static void MarkMaskDirty() => _maskDirtyGlobal = true;

        public void Initialize()
        {
            if (_initialized) return;

            Shader simShader = Resources.Load<Shader>("Shaders/TerrariaWaterWaveSim")
                               ?? Shader.Find("Hidden/TerrariaWaterWaveSim");
            if (simShader == null || !simShader.isSupported)
            {
                Shader.SetGlobalFloat(GlobalWaveActiveId, 0f);
                return;
            }

            RenderTextureFormat fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf)
                ? RenderTextureFormat.RGHalf
                : SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                    ? RenderTextureFormat.ARGBHalf
                    : RenderTextureFormat.ARGBFloat;

            _rtA = CreateWaveRT("TerrariaWaveA", fmt);
            _rtB = CreateWaveRT("TerrariaWaveB", fmt);
            _maskTex = new Texture2D(GridWidth, GridHeight, TextureFormat.RGBA32, false, true)
            {
                name = "TerrariaLiquidMask",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            _simMat = new Material(simShader) { hideFlags = HideFlags.HideAndDontSave };
            // Localized vanilla-style fluid viscosity: ripples propagate ~3-5 tiles and settle smoothly within ~0.6s.
            _simMat.SetFloat(WaveSpeedId, 0.52f);
            _simMat.SetFloat(WaveDampingId, 0.915f);

            ClearRT(_rtA);
            ClearRT(_rtB);

            _initialized = true;
            _hasOrigin = false;
            _maskDirtyGlobal = true;
            _activeUntil = Time.time + 1f;

            Shader.SetGlobalTexture(GlobalWaveFieldId, _rtA);
            Shader.SetGlobalTexture(GlobalWaveMaskId, _maskTex);
            Shader.SetGlobalVector(GlobalWaveTexelSizeId, new Vector4(1f / GridWidth, 1f / GridHeight, GridWidth, GridHeight));
        }

        public void Step(WorldMap world, Vector2 cameraWorldCenter, float dt)
        {
            if (!_initialized)
                Initialize();
            if (!_initialized || world == null)
            {
                _pendingCount = 0;
                return;
            }

            int targetOriginX = Mathf.FloorToInt(cameraWorldCenter.x - WorldWidth * 0.5f);
            int targetOriginY = Mathf.FloorToInt(cameraWorldCenter.y - WorldHeight * 0.5f);

            int dx = 0;
            int dy = 0;
            bool originChanged = !_hasOrigin || targetOriginX != _originX || targetOriginY != _originY;
            if (!_hasOrigin)
            {
                _originX = targetOriginX;
                _originY = targetOriginY;
                _hasOrigin = true;
                ClearRT(_rtA);
                ClearRT(_rtB);
            }
            else if (originChanged)
            {
                dx = targetOriginX - _originX;
                dy = targetOriginY - _originY;
                _originX = targetOriginX;
                _originY = targetOriginY;
                if (Math.Abs(dx) >= WorldWidth || Math.Abs(dy) >= WorldHeight)
                {
                    ClearRT(_rtA);
                    ClearRT(_rtB);
                    dx = 0;
                    dy = 0;
                }
            }

            float now = Time.time;
            if (originChanged || _maskDirtyGlobal || now >= _nextMaskRefresh)
            {
                RebuildLiquidMask(world);
                _maskDirtyGlobal = false;
                _nextMaskRefresh = now + 0.12f;
            }

            if (_pendingCount > 0 || originChanged)
                _activeUntil = now + 3.5f;

            _stepAccum = Mathf.Min(_stepAccum + Mathf.Min(dt, 0.05f), FixedStep * 3f);

            bool stepped = false;
            Vector2 pendingScroll = new Vector2(dx / WorldWidth, dy / WorldHeight);

            while (_stepAccum >= FixedStep && (now <= _activeUntil || _pendingCount > 0 || pendingScroll != Vector2.zero))
            {
                _stepAccum -= FixedStep;

                int take = Math.Min(_pendingCount, MaxBatchImpulses);
                for (int i = 0; i < take; i++)
                    _batchImpulses[i] = PendingImpulses[i];
                for (int i = take; i < MaxBatchImpulses; i++)
                    _batchImpulses[i] = Vector4.zero;

                if (take > 0)
                {
                    int remaining = _pendingCount - take;
                    if (remaining > 0)
                        Array.Copy(PendingImpulses, take, PendingImpulses, 0, remaining);
                    _pendingCount = remaining;
                }

                _simMat.SetTexture(LiquidMaskId, _maskTex);
                _simMat.SetVector(ScrollUvId, pendingScroll);
                _simMat.SetFloat(ScrollOnlyId, 0f);
                _simMat.SetVector(WaveBoundsId, new Vector4(_originX, _originY, WorldWidth, WorldHeight));
                _simMat.SetInt(ImpulseCountId, take);
                _simMat.SetVectorArray(ImpulsesId, _batchImpulses);

                Graphics.Blit(_rtA, _rtB, _simMat, 0);
                (_rtA, _rtB) = (_rtB, _rtA);

                pendingScroll = Vector2.zero;
                stepped = true;
            }

            if (!stepped && pendingScroll != Vector2.zero)
            {
                _simMat.SetTexture(LiquidMaskId, _maskTex);
                _simMat.SetVector(ScrollUvId, pendingScroll);
                _simMat.SetFloat(ScrollOnlyId, 1f);
                _simMat.SetVector(WaveBoundsId, new Vector4(_originX, _originY, WorldWidth, WorldHeight));
                _simMat.SetInt(ImpulseCountId, 0);
                Graphics.Blit(_rtA, _rtB, _simMat, 0);
                (_rtA, _rtB) = (_rtB, _rtA);
            }

            Shader.SetGlobalTexture(GlobalWaveFieldId, _rtA);
            Shader.SetGlobalVector(GlobalWaveBoundsId, new Vector4(_originX, _originY, 1f / WorldWidth, 1f / WorldHeight));
            Shader.SetGlobalFloat(GlobalWaveActiveId, 1f);
        }

        private void RebuildLiquidMask(WorldMap world)
        {
            Array.Clear(_maskPixels, 0, _maskPixels.Length);
            int bottom = -_originY;
            if (_liquidCache.Prepare(world, _originX, bottom - TilesHigh, _originX + TilesWide, bottom))
            {
                const int pixelsPerTexel = 16 / TexelsPerTile;
                for (int row = 0; row < TilesHigh; row++)
                {
                    int ty = bottom - row - 1;
                    for (int col = 0; col < TilesWide; col++)
                    {
                        int tx = _originX + col;
                        if (!world.InBounds(tx, ty)) continue;

                        int offset = row * TexelsPerTile * GridWidth + col * TexelsPerTile;
                        bool terrain = TerrariaChunkRenderer.TryGetTerrainLiquid(world, tx, ty,
                            out byte type, out RectInt bounds, out _, out byte slope, out bool half);
                        if (terrain)
                        {
                            TerrariaChunkRenderer.ResolveTerrainLiquidContour(_liquidCache, tx, ty, type, slope, half,
                                ref bounds, out _, out _, out _);
                            Color32 mask = EncodeMedium(type);
                            for (int sy = 0; sy < TexelsPerTile; sy++)
                            for (int sx = 0; sx < TexelsPerTile; sx++)
                            {
                                int centerX = sx * pixelsPerTexel + pixelsPerTexel / 2;
                                int centerY = 16 - sy * pixelsPerTexel - pixelsPerTexel / 2;
                                var center = new Vector2Int(centerX, centerY);
                                if (bounds.Contains(center) && TerrariaChunkRenderer.TerrainLiquidSlice(slope,
                                    centerX / 2 * 2).Contains(center))
                                    _maskPixels[offset + sy * GridWidth + sx] = mask;
                            }
                        }
                        else if (_liquidCache.TryGetDrawData(tx, ty, out type, out bounds, out _, out _, out _))
                        {
                            Color32 mask = EncodeMedium(type);
                            for (int sy = 0; sy < TexelsPerTile; sy++)
                            {
                                int top = 16 - (sy + 1) * pixelsPerTexel;
                                if (top >= bounds.yMax || top + pixelsPerTexel <= bounds.yMin) continue;

                                for (int sx = 0; sx < TexelsPerTile; sx++)
                                {
                                    int left = sx * pixelsPerTexel;
                                    if (left < bounds.xMax && left + pixelsPerTexel > bounds.xMin)
                                        _maskPixels[offset + sy * GridWidth + sx] = mask;
                                }
                            }
                        }
                    }
                }
            }

            _maskTex.SetPixels32(_maskPixels);
            _maskTex.Apply(false, false);
        }

        // Keep occupancy separate from the wave-strength and viscosity bytes of the native mask.
        private static Color32 EncodeMedium(byte type) => type switch
        {
            LiquidSim.LiquidLava => new Color32(255, 200, 0, 255),
            LiquidSim.LiquidHoney => new Color32(255, 240, 0, 255),
            LiquidSim.LiquidShimmer => new Color32(255, 0, 255, 255),
            _ => new Color32(255, 0, 0, 255)
        };

        private static RenderTexture CreateWaveRT(string name, RenderTextureFormat format)
        {
            var rt = new RenderTexture(GridWidth, GridHeight, 0, format, RenderTextureReadWrite.Linear)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false
            };
            rt.Create();
            return rt;
        }

        private static void ClearRT(RenderTexture rt)
        {
            if (rt == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.black);
            RenderTexture.active = prev;
        }

        public void Dispose()
        {
            Shader.SetGlobalFloat(GlobalWaveActiveId, 0f);
            Shader.SetGlobalTexture(GlobalWaveMaskId, null);
            _pendingCount = 0;
            _initialized = false;
            if (_rtA != null) { _rtA.Release(); UnityEngine.Object.Destroy(_rtA); _rtA = null; }
            if (_rtB != null) { _rtB.Release(); UnityEngine.Object.Destroy(_rtB); _rtB = null; }
            if (_maskTex != null) { UnityEngine.Object.Destroy(_maskTex); _maskTex = null; }
            if (_simMat != null) { UnityEngine.Object.Destroy(_simMat); _simMat = null; }
        }
    }
}
