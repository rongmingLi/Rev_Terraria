using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using UnityEngine;

namespace TerrariaMod.World
{
    public partial class TerrariaChunkRenderer
    {
        internal sealed class Waterfalls
        {
            private const int MaxSteps = 100;       // Vanilla WaterfallManager.waterfallDist = 100
            private const int ScanPadX = 80;
            private const int ScanPadY = MaxSteps;
            private const int MaxSources = 512;
            private const float SourceScanInterval = 30f / TerrariaPhysics.TicksPerSecond;
            private const float RouteRebuildInterval = 0.08f;
            private const float ShaftWidth = 10f / 16f;
            private const float FloorHeight = 8f / 16f;
            internal const int RegularFrameTicks = 3;
            internal const int SlowFrameTicks = 7;
            private static readonly string[] AtlasKeys = { "Waterfall_0", "Waterfall_1", "Waterfall_14", "Waterfall_25" };
            // WaterfallManager.UpdateFrame uses a regular clock and a slow clock.
            private static readonly int[] TicksPerFrame = { RegularFrameTicks, SlowFrameTicks, SlowFrameTicks, SlowFrameTicks };

            private readonly ChunkLayer _layer = new ChunkLayer("Waterfalls", sortingOrder: -1, renderQueue: 2996);
            private readonly Texture2D[] _atlases = new Texture2D[AtlasKeys.Length];
            private readonly List<(int x, int y, int direction, byte type, float top)> _sources = new();
            private readonly HashSet<Vector2Int> _occupied = new HashSet<Vector2Int>();
            private readonly List<Vector2> _poolSplashPoints = new List<Vector2>(32);
            private Func<string, Texture2D> _getTexture;
            private int _waterAtlasId;
            private RectInt _view;
            private RectInt _scan;
            private bool _dirty;
            private float _nextRebuild;
            private float _nextSourceScan;
            private float _nextSplashRipple;
            private float _nextLavaAudioScan;
            private Vector2? _audibleWaterfall;
            private Vector2? _audibleLavafall;
            private Vector2? _audibleLavaPool;

            public void Initialize(Transform parent, Func<string, Texture2D> getTexture)
            {
                SoundManager.Instance?.StopLiquidAmbience();
                _layer.EnsureInitialized(parent);
                _layer.Recycle();
                _getTexture = getTexture;
                _waterAtlasId = 0;
                for (int i = 0; i < AtlasKeys.Length; i++)
                    _atlases[i] = getTexture(AtlasKeys[i]);
                _view = default;
                _scan = default;
                _sources.Clear();
                _dirty = true;
                _nextRebuild = 0f;
                _nextSourceScan = 0f;
                _nextLavaAudioScan = 0f;
                _audibleWaterfall = _audibleLavafall = _audibleLavaPool = null;
            }

            public void SetWaterStyle(int waterfallTextureId)
            {
                if (_waterAtlasId == waterfallTextureId) return;
                _waterAtlasId = waterfallTextureId;
                if (_getTexture != null)
                {
                    _atlases[0] = waterfallTextureId > 0
                        ? (_getTexture($"Waterfall_{waterfallTextureId}") ?? _getTexture(AtlasKeys[0]))
                        : _getTexture(AtlasKeys[0]);
                }
                Invalidate();
            }

            public void Dispose()
            {
                _layer.Dispose();
                SoundManager.Instance?.StopLiquidAmbience();
            }
            public void Invalidate() => _dirty = true;

            public void InvalidateChunk(int cx, int cy)
            {
                int size = WorldMap.ChunkSize;
                // Also watch blocks beside the route and the cell just below its endpoint.
                var changed = new RectInt(cx * size - 1, cy * size - 1, size + 2, size + 2);
                if (_scan.Overlaps(changed))
                    Invalidate();
            }

            public void Update(WorldMap world, WorldLighting lighting, RectInt view,
                Func<Texture2D, int, Material> getMaterial, Vector2? listener, float now, bool force = false)
            {
                // Keep the source list stable between scans. Existing routes still react to changes
                // in terrain or at the receiving liquid surface.
                bool scanSources = force || now >= _nextSourceScan || !_scan.Contains(view.min) ||
                    !_scan.Contains(view.max - Vector2Int.one);
                if (scanSources)
                {
                    _scan = new RectInt(
                        view.xMin - ScanPadX - 1, view.yMin - ScanPadY,
                        view.width + (ScanPadX + 1) * 2, view.height + ScanPadY + 1);
                    FindSources(world);
                    _nextSourceScan = now + SourceScanInterval;
                }
                if (scanSources || view != _view || (_dirty && now >= _nextRebuild))
                {
                    _view = view;
                    _nextRebuild = now + RouteRebuildInterval;
                    _dirty = false;
                    Rebuild(world, lighting, getMaterial);
                }

                _layer.AnimateWaterfalls(now);
                if (listener.HasValue)
                    UpdateAmbience(world, listener.Value, now);

                // Vanilla WaterfallManager feeds gentle ripples where waterfalls hit liquid pools.
                if (_poolSplashPoints.Count > 0 && now >= _nextSplashRipple)
                {
                    _nextSplashRipple = now + 0.28f;
                    int count = Math.Min(_poolSplashPoints.Count, 8);
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 pt = _poolSplashPoints[i];
                        WaterWaveField.QueueRipple(pt, radius: 0.85f, strength: 0.14f);
                        TerrariaChunkRenderer.EmitWaterRippleImpulse(pt.x, pt.y + 0.1f, amplitude: 0.03f, maxRadius: 1.8f, duration: 0.45f);
                    }
                }
            }

            private void FindSources(WorldMap world)
            {
                _sources.Clear();
                for (int y = Math.Max(1, _scan.yMin); y < Math.Min(world.Height - 1, _scan.yMax) && _sources.Count < MaxSources; y++)
                {
                    for (int x = Math.Max(1, _scan.xMin); x < Math.Min(world.Width - 1, _scan.xMax) && _sources.Count < MaxSources; x++)
                    {
                        if (!world.IsHalfBrick(x, y) || !TileRules.IsSolidForLiquid(world, x, y) ||
                            TileRules.IsSolidForLiquid(world, x, y - 1) || world.Liquid[world.Index(x, y - 1)] != 0)
                            continue;

                        int left = world.Index(x - 1, y);
                        int right = world.Index(x + 1, y);
                        int direction = world.Liquid[left] >= 32 && world.Liquid[right] == 0 ? 1 :
                            world.Liquid[right] >= 32 && world.Liquid[left] == 0 ? -1 : 0;
                        if (direction == 0 || TileRules.IsSolidForLiquid(world, x + direction, y) ||
                            TileRules.IsSolidForLiquid(world, x - direction, y))
                            continue;

                        int sourceIdx = direction > 0 ? left : right;
                        int sourceX = x - direction;
                        byte sourceLiq = world.Liquid[sourceIdx];
                        byte type = world.LiquidType[sourceIdx];
                        bool sourceHasAbove = HasLiquidOfType(world, sourceX, y - 1, type);
                        float sourceTop = sourceHasAbove ? 1f : Mathf.Clamp(sourceLiq / 255f, 0.5625f, 1f);

                        if (type < _atlases.Length)
                            _sources.Add((x + direction, y, direction, type, sourceTop));
                    }
                }
            }

            private void Rebuild(WorldMap world, WorldLighting lighting, Func<Texture2D, int, Material> getMaterial)
            {
                _layer.ClearBuffers();
                _occupied.Clear();
                _poolSplashPoints.Clear();
                _audibleWaterfall = _audibleLavafall = null;
                foreach (var (x, y, direction, type, top) in _sources)
                    if (_atlases[type] != null)
                        DrawRoute(world, lighting, x, y, direction, type, top);
                _layer.Commit(getMaterial);
            }

            private void DrawRoute(WorldMap world, WorldLighting lighting, int x, int y, int direction, byte type, float sourceTop)
            {
                int entry = direction;
                for (int step = 0; step < MaxSteps && world.InBounds(x, y); step++)
                {
                    var cell = new Vector2Int(x, y);
                    if (!_occupied.Add(cell))
                        break;

                    bool solid = TileRules.IsSolidForLiquid(world, x, y);
                    int amount = world.Liquid[world.Index(x, y)];
                    bool solidBelow = TileRules.IsSolidForLiquid(world, x, y + 1);
                    int slopeBelow = solidBelow ? DownhillDirection(world.GetSlope(x, y + 1)) : 0;
                    int slope = solid ? DownhillDirection(world.GetSlope(x, y)) : 0;
                    bool followSlopeBelow = amount == 0 && step > 0 && entry != 0 && entry == slopeBelow;
                    if (solid || followSlopeBelow)
                    {
                        if (solid && (slope == 0 || (entry != 0 && entry != slope)))
                            break;
                        if (!solid)
                        {
                            slope = slopeBelow;
                            y++;
                            cell.y = y;
                            if (!_occupied.Add(cell))
                                break;
                        }

                        if (_view.Contains(cell))
                            DrawCell(world, lighting, x, y, direction, entry, 0, false, 0, type, step, sourceTop, slope);
                        x += slope;
                        direction = entry = slope;
                        continue;
                    }

                    bool down = amount == 0 && (!solidBelow || (entry == 0 && slopeBelow != 0));
                    int side = 0;
                    if (amount == 0 && !down)
                    {
                        if (CanFlowSidewaysInto(world, x + direction, y, direction))
                            side = direction;
                        else if (entry == 0 && CanFlowSidewaysInto(world, x - direction, y, -direction))
                            side = -direction;
                    }

                    if (_view.Contains(cell))
                        DrawCell(world, lighting, x, y, direction, entry, side, down, amount, type, step, sourceTop);

                    if (down)
                    {
                        y++;
                        entry = 0;
                    }
                    else if (side != 0)
                    {
                        x += side;
                        direction = entry = side;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            // The exposed top faces descend toward opposite sides.
            private static int DownhillDirection(byte slope) => slope switch { 1 => 1, 2 => -1, _ => 0 };

            private static bool CanFlowSidewaysInto(WorldMap world, int tx, int ty, int dir) =>
                !TileRules.IsSolidForLiquid(world, tx, ty) || DownhillDirection(world.GetSlope(tx, ty)) == dir;

            private void DrawCell(WorldMap world, WorldLighting lighting, int x, int y, int flowDir, int entry, int side, bool down,
                int amount, byte type, int step, float sourceTop, int slope = 0)
            {
                if (entry == 0 || down)
                {
                    Vector2 point = new Vector2(x + 0.5f, -y - 0.5f);
                    Vector2 center = new Vector2(_view.center.x, -_view.center.y);
                    if (type == LiquidSim.LiquidWater) KeepClosest(ref _audibleWaterfall, point, center);
                    if (type == LiquidSim.LiquidLava) KeepClosest(ref _audibleLavafall, point, center);
                }

                GetLiquidCornerColors(type, lighting, x, y, out Color32 bl, out Color32 tl, out Color32 tr, out Color32 br);
                // Vanilla WaterfallManager fades the final 10 tiles linearly.
                float fade = Mathf.Clamp01((MaxSteps - step) / 10f);
                bl.a = (byte)(bl.a * fade);
                tl.a = (byte)(tl.a * fade);
                tr.a = (byte)(tr.a * fade);
                br.a = (byte)(br.a * fade);

                Texture2D atlas = _atlases[type];
                int ticksPerFrame = TicksPerFrame[type];
                float waterline = amount / 255f;
                float bottom = -y - 1f;
                // Hug the wall/outlet edge cleanly (0px wall gap, exact 10px shaft width matching Waterfall_*.png x=10..19).
                float shaftLeft = flowDir > 0 ? x : x + 1f - ShaftWidth;
                float shaftRight = shaftLeft + ShaftWidth;
                float impactHeight = waterline;
                if (amount > 0)
                    waterline = impactHeight = GetExposedLiquidHeight(world, x, y, (byte)amount,
                        world.LiquidType[world.Index(x, y)]) - bottom;

                if (slope != 0)
                {
                    bool landedFromAbove = entry == 0;
                    if (landedFromAbove)
                    {
                        _layer.AddWaterfallVertical(atlas, new Rect(shaftLeft, bottom + 0.5f, ShaftWidth, 0.5f),
                            flowDir, ticksPerFrame, bl, tl, tr, br, pyFromTop: 24f, ph: 8f);
                        float left = slope > 0 ? x + 0.5f : x;
                        _layer.AddWaterfallHorizontal(atlas, new Rect(left, bottom + 0.5f, 0.5f, FloorHeight),
                            slope, ticksPerFrame, bl, tl, tr, br, px: 16f, pw: 8f, ph: 8f, endDrop: 0.5f);
                    }
                    else
                    {
                        _layer.AddWaterfallHorizontal(atlas, new Rect(x, bottom + 1f, 1f, FloorHeight),
                            slope, ticksPerFrame, bl, tl, tr, br, px: 16f, pw: 16f, ph: 8f, endDrop: 1f);
                    }
                    return;
                }

                if (side != 0)
                {
                    if (entry == 0)
                    {
                        // Landing from a vertical drop onto a flat floor: keep vertical column continuous to floor
                        // (no horizontal foam scar cutting across the shaft), then extend horizontal floor stream outward.
                        float vH = 1f - waterline;
                        if (vH > 0f)
                            _layer.AddWaterfallVertical(atlas, new Rect(shaftLeft, bottom + waterline, ShaftWidth, vH),
                                flowDir, ticksPerFrame, bl, tl, tr, br, pyFromTop: 24f, ph: Mathf.Clamp(vH * 16f, 2f, 16f));

                        if (side > 0 && shaftRight < x + 1f)
                        {
                            float extW = x + 1f - shaftRight;
                            _layer.AddWaterfallHorizontal(atlas, new Rect(shaftRight, bottom + waterline, extW, FloorHeight),
                                side, ticksPerFrame, bl, tl, tr, br, px: 16f, pw: extW * 16f, ph: 8f);
                        }
                        else if (side < 0 && shaftLeft > x)
                        {
                            float extW = shaftLeft - x;
                            _layer.AddWaterfallHorizontal(atlas, new Rect(x, bottom + waterline, extW, FloorHeight),
                                side, ticksPerFrame, bl, tl, tr, br, px: 16f, pw: extW * 16f, ph: 8f);
                        }
                    }
                    else
                    {
                        // Horizontal stream across a solid floor (or straight out of a half-brick onto a flat ledge).
                        float topH = step == 0 ? Mathf.Max(FloorHeight, sourceTop - waterline) : FloorHeight;
                        float topDrop = step == 0 ? Mathf.Max(0f, topH - FloorHeight) : 0f;
                        _layer.AddWaterfallHorizontal(atlas, new Rect(x, bottom + waterline, 1f, topH),
                            side, ticksPerFrame, bl, tl, tr, br, px: 16f, pw: 16f, ph: Mathf.Clamp(topH * 16f, 8f, 16f),
                            topEndDrop: topDrop);
                    }
                    return;
                }

                // Pure vertical drop, ledge bend corner, pool entry, or wall stop.
                Color32 botL = bl, botR = br;
                if (amount > 0)
                {
                    botL.a = (byte)(botL.a * 0.30f);
                    botR.a = (byte)(botR.a * 0.30f);
                    if (_poolSplashPoints.Count < 32)
                        _poolSplashPoints.Add(new Vector2(shaftLeft + ShaftWidth * 0.5f, bottom + impactHeight));
                }

                if (entry != 0)
                {
                    float top = step == 0 ? sourceTop : Mathf.Min(1f, waterline + FloorHeight);
                    float h = top - waterline;
                    if (h <= 0f) return;

                    if (down || amount > 0)
                    {
                        // Curved 90-degree bend (exact 10px width matching vertical shaft directly below).
                        float cornerLeft = entry > 0 ? x : x + 1f - ShaftWidth;
                        float cornerPh = Mathf.Clamp(h * 16f, 14f, 16f);
                        _layer.AddWaterfallCorner(atlas, new Rect(cornerLeft, bottom + waterline, ShaftWidth, h),
                            entry, ticksPerFrame, botL, tl, tr, botR, ph: cornerPh);
                    }
                    else
                    {
                        // Horizontal floor stream terminating cleanly against a wall.
                        _layer.AddWaterfallHorizontal(atlas, new Rect(x, bottom + waterline, 1f, h),
                            entry, ticksPerFrame, bl, tl, tr, br, px: 16f, pw: 16f, ph: Mathf.Clamp(h * 16f, 8f, 16f));
                    }
                }
                else
                {
                    float h = 1f - waterline;
                    if (h > 0f)
                        _layer.AddWaterfallVertical(atlas, new Rect(shaftLeft, bottom + waterline, ShaftWidth, h),
                            flowDir, ticksPerFrame, botL, tl, tr, botR, pyFromTop: 24f, ph: Mathf.Clamp(h * 16f, 2f, 16f));
                }
            }

            private void UpdateAmbience(WorldMap world, Vector2 listener, float now)
            {
                if (now >= _nextLavaAudioScan)
                {
                    _nextLavaAudioScan = now + 0.25f;
                    _audibleLavaPool = null;
                    int cx = WorldMap.WorldToTileX(listener.x);
                    int cy = WorldMap.WorldToTileY(listener.y);
                    for (int y = Math.Max(0, cy - 16); y <= Math.Min(world.Height - 1, cy + 16); y++)
                        for (int x = Math.Max(0, cx - 24); x <= Math.Min(world.Width - 1, cx + 24); x++)
                            if (HasLiquidOfType(world, x, y, LiquidSim.LiquidLava) &&
                                !HasLiquidOfType(world, x, y - 1, LiquidSim.LiquidLava) &&
                                !TileRules.IsSolidForLiquid(world, x, y))
                                KeepClosest(ref _audibleLavaPool, new Vector2(x + 0.5f, -y - 0.5f), listener);
                }

                var lava = GetAmbience(_audibleLavafall, listener);
                var pool = GetAmbience(_audibleLavaPool, listener);
                pool.strength *= 0.35f;
                SoundManager.Instance?.UpdateLiquidAmbience(GetAmbience(_audibleWaterfall, listener),
                    lava.strength >= pool.strength ? lava : pool);
            }

            private static void KeepClosest(ref Vector2? location, Vector2 point, Vector2 center)
            {
                if (!location.HasValue || (point - center).sqrMagnitude < (location.Value - center).sqrMagnitude)
                    location = point;
            }

            private static (float strength, float pan) GetAmbience(Vector2? source, Vector2 listener)
            {
                if (!source.HasValue) return (0f, 0f);
                Vector2 delta = source.Value - listener;
                return (Mathf.Clamp01(1f - delta.magnitude / 32f), Mathf.Clamp(delta.x / 24f, -1f, 1f));
            }
        }
    }
}
