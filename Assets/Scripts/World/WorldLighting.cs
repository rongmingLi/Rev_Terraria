using System;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla-aligned 2D RGB grid lighting + day/night cycle:
    /// - DayTime (0..54000 ticks @ 60Hz) and NightTime (0..32400 ticks @ 60Hz)
    /// - Sky sunlight propagation above SurfaceLayer through open air (no solid tile & no wall)
    /// - Point emitters (Torches, Furnaces, Hellforge, DemonAltar, Lava, Shimmer, held Torch)
    /// - 4-pass directional sweep (2 iterations) for smooth diagonal falloff.
    /// </summary>
    public class WorldLighting
    {
        public const double DayLength = 54000.0;
        public const double NightLength = 32400.0;
        public const float TicksPerSecond = 60f;

        private int _minX, _maxX, _minY, _maxY, _w, _h;
        private float[] _r = Array.Empty<float>();
        private float[] _g = Array.Empty<float>();
        private float[] _b = Array.Empty<float>();
        private LightMedium[] _medium = Array.Empty<LightMedium>();
        private float _lastAmbientQuantized = -1f;

        private const float AirDecay = 0.91f;
        private const float SolidDecay = 0.62f;
        private static readonly Vector3 WaterDecay = new Vector3(0.88f, 0.96f, 1.015f) * AirDecay;
        private static readonly Vector3 HoneyDecay = new Vector3(0.75f, 0.70f, 0.60f) * AirDecay;

        // Use a steady sample of the liquid glow for the cached lighting grid.
        private const float LiquidGlowOffset = (270f - 215f) / 900f;
        private static readonly Vector3 LavaLight = (0.55f + LiquidGlowOffset) * new Vector3(1f, 0.60f, 0.20f);
        private static readonly Vector3 ShimmerLight = new Vector3(
            (0.70f + LiquidGlowOffset) * 0.60f, (0.70f + (270f - 215f) / 125f) * 0.25f,
            (0.70f + LiquidGlowOffset) * 0.90f);

        private enum LightMedium : byte { Air, Solid, Water, Honey }
        private enum LiquidOptics : byte { Air, Water, Lava, Honey, Shimmer, DeepShimmer }

        internal static bool LiquidLightingChanges(byte oldAmount, byte oldType, byte amount, byte type) =>
            GetLiquidOptics(oldAmount, oldType) != GetLiquidOptics(amount, type);

        private static LiquidOptics GetLiquidOptics(byte amount, byte type)
        {
            if (amount == 0) return LiquidOptics.Air;
            switch (type)
            {
                case LiquidSim.LiquidLava: return LiquidOptics.Lava;
                case LiquidSim.LiquidShimmer: return amount > 128 ? LiquidOptics.DeepShimmer : LiquidOptics.Shimmer;
                case LiquidSim.LiquidWater: return amount > 128 ? LiquidOptics.Water : LiquidOptics.Air;
                case LiquidSim.LiquidHoney: return amount > 128 ? LiquidOptics.Honey : LiquidOptics.Air;
                default: return LiquidOptics.Air;
            }
        }

        public float AmbientBrightness { get; private set; } = 1f;
        public Color AmbientSkyColor { get; private set; } = Color.white;
        public bool TimeStepDirty { get; set; }
        public static bool IsBloodMoonActive { get; set; }
        private bool _lastBloodMoon;

        public void AdvanceTime(WorldMap world, float dt)
        {
            if (world == null) return;

            world.Time += dt * TicksPerSecond;
            if (world.DayTime)
            {
                if (world.Time >= DayLength)
                {
                    world.Time -= DayLength;
                    world.DayTime = false;
                }
            }
            else
            {
                if (world.Time >= NightLength)
                {
                    world.Time -= NightLength;
                    world.DayTime = true;
                }
            }

            AmbientSkyColor = EvaluateSkyColor(world, out float lum);
            AmbientBrightness = lum;

            bool bm = IsBloodMoonActive && !world.DayTime;
            float quantized = Mathf.Round(lum * 32f) / 32f;
            if (!Mathf.Approximately(quantized, _lastAmbientQuantized) || bm != _lastBloodMoon)
            {
                _lastAmbientQuantized = quantized;
                _lastBloodMoon = bm;
                TimeStepDirty = true;
            }
        }

        public static Color EvaluateSkyColor(WorldMap world, out float luminance)
        {
            if (world == null)
            {
                luminance = 1f;
                return Color.white;
            }

            if (IsBloodMoonActive && !world.DayTime)
            {
                Color bloodNight = new Color(0.56f, 0.10f, 0.12f, 1f);
                luminance = 0.24f;
                return bloodNight;
            }

            Color night = new Color(0.15f, 0.17f, 0.28f, 1f);
            Color dawn = new Color(0.88f, 0.68f, 0.56f, 1f);
            Color day = Color.white;
            Color dusk = new Color(0.92f, 0.58f, 0.42f, 1f);

            Color c;
            if (world.DayTime)
            {
                double t = world.Time;
                if (t < 5400.0)
                    c = Color.Lerp(night, dawn, (float)(t / 5400.0));
                else if (t < 10800.0)
                    c = Color.Lerp(dawn, day, (float)((t - 5400.0) / 5400.0));
                else if (t < 43200.0)
                    c = day;
                else if (t < 48600.0)
                    c = Color.Lerp(day, dusk, (float)((t - 43200.0) / 5400.0));
                else
                    c = Color.Lerp(dusk, night, (float)((t - 48600.0) / 5400.0));
            }
            else
            {
                c = night;
            }

            luminance = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
            return c;
        }

        public static string FormatClock(WorldMap world)
        {
            if (world == null) return "12:00";
            // Terraria: Day 0 = 4:30 AM (270 min), Night 0 = 7:30 PM (1170 min)
            double totalMinutes = world.DayTime
                ? 270.0 + (world.Time / DayLength) * 900.0
                : 1170.0 + (world.Time / NightLength) * 540.0;
            int mins = ((int)totalMinutes) % 1440;
            int hh = mins / 60;
            int mm = mins % 60;
            return $"{(world.DayTime ? "昼" : "夜")} {hh:00}:{mm:00}";
        }

        public static int GetVanillaClockMinuteKey(WorldMap world)
        {
            if (world == null) return -1;
            double totalMinutes = world.DayTime
                ? 270.0 + (world.Time / DayLength) * 900.0
                : 1170.0 + (world.Time / NightLength) * 540.0;
            int mins = ((int)totalMinutes) % 1440;
            return ((world.DayTime ? 1 : 0) << 12) | (mins & 0xFFF);
        }

        public static string FormatVanillaClock(WorldMap world)
        {
            if (world == null) return "上午 12:00";
            double totalMinutes = world.DayTime
                ? 270.0 + (world.Time / DayLength) * 900.0
                : 1170.0 + (world.Time / NightLength) * 540.0;
            int mins = ((int)totalMinutes) % 1440;
            int hh24 = mins / 60;
            int mm = mins % 60;
            string ampm = hh24 < 12 ? "上午" : "下午";
            int hh12 = hh24 % 12;
            if (hh12 == 0) hh12 = 12;
            return $"{ampm} {hh12}:{mm:00}";
        }

        public void ComputeRegion(WorldMap world, int minX, int maxX, int minY, int maxY, Vector2? playerLightPos, bool playerHoldingLight)
        {
            if (world == null) return;

            _minX = Math.Max(0, minX);
            _maxX = Math.Min(world.Width - 1, maxX);
            _minY = Math.Max(0, minY);
            _maxY = Math.Min(world.Height - 1, maxY);
            _w = _maxX - _minX + 1;
            _h = _maxY - _minY + 1;
            if (_w <= 0 || _h <= 0) return;

            int len = _w * _h;
            if (_r.Length < len)
            {
                _r = new float[len];
                _g = new float[len];
                _b = new float[len];
                _medium = new LightMedium[len];
            }

            Color sky = EvaluateSkyColor(world, out _);
            double surface = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;

            // 1. Seed sky sunlight & local emitters
            for (int y = _minY; y <= _maxY; y++)
            {
                int ly = y - _minY;
                bool aboveSurface = y <= surface + 4;
                for (int x = _minX; x <= _maxX; x++)
                {
                    int lx = x - _minX;
                    int li = ly * _w + lx;
                    int wi = world.Index(x, y);

                    float r = 0f, g = 0f, b = 0f;
                    bool active = (world.Flags[wi] & 1) != 0;
                    ushort tType = world.TileType[wi];
                    ushort wType = world.WallType[wi];
                    bool solid = active && TileRules.IsSolidForFraming(tType);
                    LiquidOptics optics = GetLiquidOptics(world.Liquid[wi], world.LiquidType[wi]);
                    bool waterMask = optics == LiquidOptics.Water || optics == LiquidOptics.DeepShimmer;
                    bool honeyMask = optics == LiquidOptics.Honey;

                    if (aboveSurface && !solid && wType == 0 && !waterMask && !honeyMask)
                    {
                        r = sky.r;
                        g = sky.g;
                        b = sky.b;
                    }

                    if (active)
                    {
                        if (tType == TileID.Torches)
                        {
                            r = Math.Max(r, 1.0f);
                            g = Math.Max(g, 0.88f);
                            b = Math.Max(b, 0.65f);
                        }
                        else if (tType == TileID.Furnaces || tType == TileID.Hellforge || tType == TileID.Campfire)
                        {
                            r = Math.Max(r, 1.0f);
                            g = Math.Max(g, 0.65f);
                            b = Math.Max(b, 0.30f);
                        }
                        else if (tType == TileID.DemonAltar)
                        {
                            r = Math.Max(r, 0.65f);
                            g = Math.Max(g, 0.35f);
                            b = Math.Max(b, 0.85f);
                        }
                        else if (tType == TileID.MushroomTrees)
                        {
                            bool isCap = world.FrameX[wi] >= 18;
                            r = Math.Max(r, isCap ? 0.16f : 0.06f);
                            g = Math.Max(g, isCap ? 0.44f : 0.20f);
                            b = Math.Max(b, isCap ? 0.92f : 0.52f);
                        }
                        else if (tType == TileID.Trees && WorldEvolution.GetTreeSoil(world, x, y) == TileID.MushroomGrass)
                        {
                            bool isCanopyOrBranch = world.FrameY[wi] >= 198;
                            r = Math.Max(r, isCanopyOrBranch ? 0.16f : 0.06f);
                            g = Math.Max(g, isCanopyOrBranch ? 0.44f : 0.20f);
                            b = Math.Max(b, isCanopyOrBranch ? 0.92f : 0.52f);
                        }
                        else if (tType == TileID.MushroomGrass)
                        {
                            bool exposed =
                                (x > 0 && !world.IsActive(x - 1, y)) ||
                                (x + 1 < world.Width && !world.IsActive(x + 1, y)) ||
                                (y > 0 && !world.IsActive(x, y - 1)) ||
                                (y + 1 < world.Height && !world.IsActive(x, y + 1));
                            r = Math.Max(r, exposed ? 0.11f : 0.05f);
                            g = Math.Max(g, exposed ? 0.36f : 0.20f);
                            b = Math.Max(b, exposed ? 0.88f : 0.56f);
                        }
                        else if (tType == TileID.MushroomPlants)
                        {
                            r = Math.Max(r, 0.09f);
                            g = Math.Max(g, 0.30f);
                            b = Math.Max(b, 0.78f);
                        }
                        else if (tType == TileID.MushroomVines)
                        {
                            r = Math.Max(r, 0.07f);
                            g = Math.Max(g, 0.25f);
                            b = Math.Max(b, 0.66f);
                        }
                        else if (tType == TileID.LargePiles && world.FrameX[wi] >= 32 * 54)
                        {
                            r = Math.Max(r, 0.10f);
                            g = Math.Max(g, 0.30f);
                            b = Math.Max(b, 0.75f);
                        }
                        else if (tType == TileID.HangingLanterns ? world.FrameX[wi] == 0 : TileRules.IsLightedTile(tType))
                        {
                            r = Math.Max(r, 0.85f);
                            g = Math.Max(g, 0.78f);
                            b = Math.Max(b, 0.65f);
                        }
                    }

                    if (wType > 0 && TileRules.IsLightedWall(wType))
                    {
                        r = Math.Max(r, 0.55f);
                        g = Math.Max(g, 0.55f);
                        b = Math.Max(b, 0.65f);
                    }

                    if (optics == LiquidOptics.Lava || optics == LiquidOptics.Shimmer || optics == LiquidOptics.DeepShimmer)
                    {
                        Vector3 glow = optics == LiquidOptics.Lava ? LavaLight : ShimmerLight;
                        r = Math.Max(r, glow.x);
                        g = Math.Max(g, glow.y);
                        b = Math.Max(b, glow.z);
                    }

                    if (active && TileRules.BlocksLight(tType))
                        _medium[li] = LightMedium.Solid;
                    else if (waterMask)
                        _medium[li] = LightMedium.Water;
                    else
                        _medium[li] = honeyMask ? LightMedium.Honey : LightMedium.Air;

                    _r[li] = r;
                    _g[li] = g;
                    _b[li] = b;
                }
            }

            if (playerLightPos.HasValue)
            {
                int px = WorldMap.WorldToTileX(playerLightPos.Value.x);
                int py = WorldMap.WorldToTileY(playerLightPos.Value.y);
                if (px >= _minX && px <= _maxX && py >= _minY && py <= _maxY)
                {
                    int li = (py - _minY) * _w + (px - _minX);
                    float pr = playerHoldingLight ? 1.0f : 0.62f;
                    float pg = playerHoldingLight ? 0.88f : 0.60f;
                    float pb = playerHoldingLight ? 0.65f : 0.68f;
                    _r[li] = Math.Max(_r[li], pr);
                    _g[li] = Math.Max(_g[li], pg);
                    _b[li] = Math.Max(_b[li], pb);
                }
            }

            // 2. 4-pass directional propagation (2 iterations for smooth diagonal corners)
            for (int iter = 0; iter < 2; iter++)
            {
                // Horizontal passes
                for (int ly = 0; ly < _h; ly++)
                {
                    float cr = 0f, cg = 0f, cb = 0f;
                    for (int lx = 0; lx < _w; lx++)
                        PropagateCell(ly * _w + lx, ref cr, ref cg, ref cb);

                    cr = cg = cb = 0f;
                    for (int lx = _w - 1; lx >= 0; lx--)
                        PropagateCell(ly * _w + lx, ref cr, ref cg, ref cb);
                }

                // Vertical passes
                for (int lx = 0; lx < _w; lx++)
                {
                    float cr = 0f, cg = 0f, cb = 0f;
                    for (int ly = 0; ly < _h; ly++)
                        PropagateCell(ly * _w + lx, ref cr, ref cg, ref cb);

                    cr = cg = cb = 0f;
                    for (int ly = _h - 1; ly >= 0; ly--)
                        PropagateCell(ly * _w + lx, ref cr, ref cg, ref cb);
                }
            }
        }

        private void PropagateCell(int li, ref float cr, ref float cg, ref float cb)
        {
            if (cr > _r[li]) _r[li] = cr; else cr = _r[li];
            if (cg > _g[li]) _g[li] = cg; else cg = _g[li];
            if (cb > _b[li]) _b[li] = cb; else cb = _b[li];

            switch (_medium[li])
            {
                case LightMedium.Water:
                    cr *= WaterDecay.x;
                    cg *= WaterDecay.y;
                    cb *= WaterDecay.z;
                    break;
                case LightMedium.Honey:
                    cr *= HoneyDecay.x;
                    cg *= HoneyDecay.y;
                    cb *= HoneyDecay.z;
                    break;
                default:
                    float decay = _medium[li] == LightMedium.Solid ? SolidDecay : AirDecay;
                    cr *= decay;
                    cg *= decay;
                    cb *= decay;
                    break;
            }
        }

        public bool CoversTileRect(int minX, int maxX, int minY, int maxY)
        {
            return _w > 0 && _h > 0 && minX >= _minX && maxX <= _maxX && minY >= _minY && maxY <= _maxY;
        }

        public Color32 GetLight(int x, int y)
        {
            if (x < _minX || x > _maxX || y < _minY || y > _maxY || _w <= 0)
                return new Color32(0, 0, 0, 255);

            int li = (y - _minY) * _w + (x - _minX);
            byte r = (byte)(Mathf.Clamp01(_r[li]) * 255f);
            byte g = (byte)(Mathf.Clamp01(_g[li]) * 255f);
            byte b = (byte)(Mathf.Clamp01(_b[li]) * 255f);
            return new Color32(r, g, b, 255);
        }
    }
}
