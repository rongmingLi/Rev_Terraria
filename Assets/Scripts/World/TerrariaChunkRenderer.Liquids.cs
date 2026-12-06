using System;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.World
{
    public partial class TerrariaChunkRenderer
    {
        private void EmitLiquidTile(WorldMap world, WorldLighting lighting, int x, int y, Func<string, Texture2D> getSpecialTex)
        {
            if (TryGetTerrainLiquid(world, x, y, out byte type, out RectInt bounds, out int sourceY, out byte slope, out bool half))
            {
                Texture2D atlas = getSpecialTex?.Invoke(LiquidAtlasKeys[type]);
                if (atlas == null)
                {
                    EmitTerrainLiquid(world, lighting, x, y, getSpecialTex, type, bounds, sourceY, slope, drawOpen: true);
                    return;
                }

                RectInt terrainBounds = bounds;
                ResolveTerrainLiquidContour(ContourCache, x, y, type, slope, half, ref bounds,
                    out Vector2Int terrainFrame, out float terrainOpacity, out bool terrainSurface);
                float? poolOpacity = type is LiquidSim.LiquidWater or LiquidSim.LiquidShimmer
                    ? (terrainOpacity > 0f ? terrainOpacity : 1f) : null;
                EmitTerrainLiquid(world, lighting, x, y, getSpecialTex, type, terrainBounds, sourceY, slope,
                    drawOpen: false, poolOpacity: poolOpacity);
                EmitVisibleLiquid(world, lighting, x, y, type, atlas, null, bounds, terrainFrame,
                    terrainOpacity, terrainSurface, slope, half);
                return;
            }

            if (TryGetFlatTerrainLiquid(world, x, y, out type, out bounds, out sourceY))
            {
                float? poolOpacity = getSpecialTex?.Invoke(LiquidAtlasKeys[type]) != null ? 1f : null;
                EmitTerrainLiquid(world, lighting, x, y, getSpecialTex, type, bounds, sourceY, 0,
                    drawOpen: true, poolOpacity: poolOpacity);
                return;
            }

            if (ContourCache.TryGetDrawData(x, y, out type, out bounds,
                out Vector2Int frame, out float opacity, out bool surface))
            {
                Texture2D visibleAtlas = getSpecialTex?.Invoke(LiquidAtlasKeys[type]);
                Texture2D edgeTexture = GetLiquidTexture(type, getSpecialTex);
                if (visibleAtlas != null || edgeTexture != null)
                    EmitVisibleLiquid(world, lighting, x, y, type, visibleAtlas, edgeTexture, bounds, frame, opacity, surface);
            }
        }

        private void EmitTerrainLiquid(WorldMap world, WorldLighting lighting, int x, int y,
            Func<string, Texture2D> getSpecialTex, byte type, RectInt bounds, int sourceY, byte slope, bool drawOpen,
            float? poolOpacity = null)
        {
            // DrawPartialLiquid (0xc38124–0xc38138) skips the slope mask on ordinary terrain in the behind-tile pass.
            bool useSlopeTexture = slope != 0 && BlocksWaterDrawingBehindSelf(world.GetTileType(x, y));
            Texture2D texture = !useSlopeTexture ? GetLiquidTexture(type, getSpecialTex) :
                getSpecialTex?.Invoke($"LiquidSlope_{GetLiquidTextureStyle(type)}");
            if (texture == null && useSlopeTexture && type == LiquidSim.LiquidWater)
                texture = getSpecialTex?.Invoke("LiquidSlope_0");
            if (texture == null) return;
            GetLiquidCornerColors(type, lighting, x, y, out Color32 bl, out Color32 tl, out Color32 tr, out Color32 br);
            float opacity = type is LiquidSim.LiquidLava or LiquidSim.LiquidHoney ? 1f : 0.5f;
            if (y <= world.SurfaceLayer)
            {
                opacity = world.GetWallType(x, y) switch
                {
                    0 => 1f,
                    21 => 0.9f,
                    _ => 0.65f
                };
            }
            if (poolOpacity.HasValue)
            {
                float back = poolOpacity.Value * LiquidBackOpacity;
                float front = poolOpacity.Value * GetFrontLiquidOpacity(type);
                bl = MatchPoolAlpha(bl);
                tl = MatchPoolAlpha(tl);
                tr = MatchPoolAlpha(tr);
                br = MatchPoolAlpha(br);
                opacity = 1f;

                // The terrain pass blends once, while the visible pool blends on two layers in URP.
                Color32 MatchPoolAlpha(Color32 color) => ScaleAlpha(color, back + front * (1f - color.a / 255f * back));
            }
            else if (type == LiquidSim.LiquidShimmer)
            {
                // DrawLiquidBehindTiles passes unit opacity to SetShimmerVertexColors.
                bl = tl = tr = br = new Color32(255, 255, 255, 255);
                opacity = 1f;
            }

            int sourceX = useSlopeTexture ? (slope - 1) * 18 : 0;
            int sliceWidth = slope == 0 || drawOpen ? 16 : 2;
            for (int column = 0; column < 16; column += sliceWidth)
            {
                RectInt slice = drawOpen ? bounds : IntersectLiquidBounds(bounds, TerrainLiquidSlice(slope, column, solid: true));
                if (slice.width <= 0 || slice.height <= 0) continue;
                _liquidLayer.AddLiquidSlice(texture, x, y, bounds, slice, sourceX, sourceY,
                    bl, tl, tr, br, opacity, clampVerticalUv: false);
            }
        }

        private void EmitTerrainBackdrop(WorldMap world, int x, int y, byte type, RectInt bounds, byte slope, bool half,
            Color32 bl, Color32 tl, Color32 tr, Color32 br)
        {
            RectInt terrainBounds = bounds;
            ResolveTerrainLiquidContour(ContourCache, x, y, type, slope, half, ref bounds, out _, out _, out _);
            var tileBounds = new RectInt(0, 0, 16, 16);
            int sliceWidth = half ? 16 : 2;
            bool shadeBehindTile = !BlocksWaterDrawingBehindSelf(world.GetTileType(x, y));
            for (int column = 0; column < 16; column += sliceWidth)
            {
                DrawShade(IntersectLiquidBounds(bounds, TerrainLiquidSlice(slope, column)));
                if (shadeBehindTile)
                    DrawShade(IntersectLiquidBounds(terrainBounds, TerrainLiquidSlice(slope, column, solid: true)));
            }

            void DrawShade(RectInt slice)
            {
                if (slice.width <= 0 || slice.height <= 0) return;
                _backdropLayer.AddLiquidSlice(Texture2D.whiteTexture, x, y, tileBounds, slice, 0, 0, bl, tl, tr, br, 1f);
            }
        }

        private static bool BlocksWaterDrawingBehindSelf(ushort tileType) =>
            tileType is TileID.Glass or TileID.EchoBlock or TileID.Confetti or TileID.SnowFallBlock or TileID.WaterBlock;

        private static bool TryGetFlatTerrainLiquid(WorldMap world, int x, int y,
            out byte type, out RectInt bounds, out int sourceY)
        {
            type = LiquidSim.LiquidWater;
            bounds = default;
            sourceY = 4;
            if (world.IsHalfBrick(x, y) || world.GetSlope(x, y) != 0 || !TileRules.IsSolidForLiquid(world, x, y)) return false;
            ushort tileType = world.GetTileType(x, y);
            if (tileType == TileID.Bubble || BlocksWaterDrawingBehindSelf(tileType)) return false;

            int left = ReadTerrainLiquid(world, x - 1, y, out byte leftType);
            int right = ReadTerrainLiquid(world, x + 1, y, out byte rightType);
            int above = ReadTerrainLiquid(world, x, y - 1, out byte aboveType);
            bool belowFull = ReadTerrainLiquid(world, x, y + 1, out byte belowType) > 240;
            int side = Math.Max(left, right);
            type = right != 0 ? rightType : leftType;
            if (above != 0)
            {
                if (aboveType != LiquidSim.LiquidWater || side == 0) type = aboveType;
                bounds = new RectInt(0, 0, 16, side == 0 && !belowFull ? 12 : 16);
            }
            else if (side != 0)
            {
                int top = 2 * ((256 - side) / 32);
                // DrawTile_LiquidBehindTile uses a 4 px source strip on a single wet side.
                bool fullWidth = left != 0 && right != 0 || belowFull && left != 0;
                sourceY = 0;
                bounds = new RectInt(!fullWidth && left == 0 ? 12 : 0, top, fullWidth ? 16 : 4, 16 - top);
            }
            else if (belowFull)
            {
                type = belowType;
                bounds = new RectInt(0, 12, 16, 4);
            }

            return bounds.height > 0 && type is LiquidSim.LiquidWater or LiquidSim.LiquidShimmer;
        }

        internal static bool TryGetTerrainLiquid(WorldMap world, int x, int y,
            out byte type, out RectInt bounds, out int sourceY, out byte slope, out bool half)
        {
            type = slope = 0;
            bounds = default;
            sourceY = 4;
            half = world.IsHalfBrick(x, y);
            slope = half ? (byte)0 : world.GetSlope(x, y);
            if (!half && slope is not (>= 1 and <= 4)) return false;
            if (!TileRules.IsSolidForLiquid(world, x, y)) return false;
            if (half && BlocksWaterDrawingBehindSelf(world.GetTileType(x, y))) return false;

            int own = ReadTerrainLiquid(world, x, y, out byte ownType);
            if (half && own <= 160) own = 0;
            int side = 0;
            byte sideType = 0;
            if (half || slope is 2 or 4) side = ReadTerrainLiquid(world, x - 1, y, out sideType);
            if (half || slope is 1 or 3)
            {
                int right = ReadTerrainLiquid(world, x + 1, y, out byte rightType);
                if (right != 0)
                {
                    side = Math.Max(side, right);
                    sideType = rightType;
                }
            }

            int above = 0;
            byte aboveType = 0;
            if (half || slope is 1 or 2) above = ReadTerrainLiquid(world, x, y - 1, out aboveType);
            int amount = Math.Max(own, side);
            type = side != 0 ? sideType : ownType;

            // Native terrain draws use even pixel heights for lateral liquid, plus separate above/below strips.
            if (above != 0)
            {
                if (aboveType != LiquidSim.LiquidWater || amount == 0) type = aboveType;
                bounds = new RectInt(0, 0, 16, amount == 0 ? 12 : 16);
            }
            else if (amount != 0)
            {
                int top = 2 * ((256 - amount) / 32);
                bounds = new RectInt(0, top, 16, 16 - top);
                sourceY = half ? 4 : top;
            }
            else if (slope is 3 or 4 && ReadTerrainLiquid(world, x, y + 1, out type) > 240)
            {
                bounds = new RectInt(0, 12, 16, 4);
            }

            return bounds.height > 0 && type < LiquidAtlasKeys.Length;
        }

        private static byte ReadTerrainLiquid(WorldMap world, int x, int y, out byte type)
        {
            type = LiquidSim.LiquidWater;
            if (!world.InBounds(x, y) || world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Bubble) return 0;
            int index = world.Index(x, y);
            type = world.LiquidType[index];
            return world.Liquid[index];
        }

        internal static RectInt TerrainLiquidSlice(byte slope, int column, bool solid = false)
        {
            if (slope == 0) return new RectInt(0, solid ? 8 : 0, 16, 8);
            int step = slope is 2 or 4 ? 14 - column : column;
            if (slope <= 2) return solid ? new RectInt(column, step, 2, 16 - step) : new RectInt(column, 0, 2, step);
            return solid ? new RectInt(column, 0, 2, 16 - step) : new RectInt(column, 16 - step, 2, step);
        }

        private static RectInt IntersectLiquidBounds(RectInt a, RectInt b)
        {
            int left = Mathf.Max(a.xMin, b.xMin);
            int top = Mathf.Max(a.yMin, b.yMin);
            return new RectInt(left, top, Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - left),
                Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - top));
        }

        internal static void ResolveTerrainLiquidContour(LiquidRenderCache cache, int x, int y, byte type,
            byte slope, bool half, ref RectInt bounds, out Vector2Int frame, out float opacity, out bool surface)
        {
            // InternalPrepareDraw gives wet half bricks a contour from the liquid directly above them.
            if (half && cache.TryGetDrawData(x, y, out byte cachedType, out RectInt cachedBounds,
                out frame, out opacity, out surface) && cachedType == type)
            {
                bounds = cachedBounds;
                return;
            }

            if (half)
            {
                bounds.height = Mathf.Max(0, Mathf.Min(8, bounds.yMax) - bounds.yMin);
                if (bounds.height == 0)
                {
                    frame = default;
                    opacity = 0f;
                    surface = false;
                    return;
                }
            }

            bool connectedAbove = cache.TryGetDrawData(x, y - 1, out byte aboveType, out RectInt aboveBounds,
                out _, out _, out _) && aboveType == type && aboveBounds.yMax >= 16;
            surface = false;
            opacity = 1f;
            if (!connectedAbove)
            {
                int sideTop = int.MaxValue;
                if (half || slope is 2 or 4) ReadSurface(x - 1);
                if (half || slope is 1 or 3) ReadSurface(x + 1);
                surface = sideTop != int.MaxValue;
                if (surface)
                    bounds = new RectInt(bounds.x, sideTop, bounds.width, Mathf.Max(0, bounds.yMax - sideTop));

                void ReadSurface(int neighborX)
                {
                    if (!cache.TryGetDrawData(neighborX, y, out byte sideType, out RectInt sideBounds,
                        out _, out _, out bool sideSurface) || sideType != type || !sideSurface) return;
                    if (neighborX < x ? sideBounds.xMax < 16 : sideBounds.xMin > 0) return;
                    sideTop = Mathf.Min(sideTop, sideBounds.yMin);
                }
            }

            frame = new Vector2Int(16, surface ? 0 : 48 + bounds.yMin);
        }

        internal static float GetExposedLiquidHeight(WorldMap world, int x, int y, byte amount, byte type)
        {
            if (SurfaceCache.Prepare(world, x, y, x + 1, y + 1) &&
                SurfaceCache.TryGetDrawData(x, y, out byte visibleType, out RectInt bounds, out _, out _, out _) &&
                visibleType == type)
                return -y - bounds.y / 16f;
            return -y - 1f + amount / 255f;
        }

        private static float GetFrontLiquidOpacity(byte type) => type switch
        {
            LiquidSim.LiquidLava => 0.95f,
            LiquidSim.LiquidHoney => 0.70f,
            LiquidSim.LiquidShimmer => 0.62f,
            _ => 0.60f
        };

        public static int ActiveWaterLiquidTextureId { get; set; }

        private static bool HasLiquidOfType(WorldMap world, int x, int y, byte type)
        {
            if (!world.InBounds(x, y)) return false;
            int index = world.Index(x, y);
            return world.Liquid[index] != 0 && world.LiquidType[index] == type;
        }

        private static int GetLiquidTextureStyle(byte type) => type switch
        {
            LiquidSim.LiquidLava => 1,
            LiquidSim.LiquidHoney => 11,
            LiquidSim.LiquidShimmer => 14,
            _ => ActiveWaterLiquidTextureId
        };

        private static Texture2D GetLiquidTexture(byte liquidType, Func<string, Texture2D> getSpecialTex)
        {
            if (getSpecialTex == null) return null;
            switch (liquidType)
            {
                case 1: return getSpecialTex("Liquid_1");
                case 2: return getSpecialTex("Liquid_11");
                case 3: return getSpecialTex("Liquid_14");
                default:
                    if (ActiveWaterLiquidTextureId > 0)
                    {
                        Texture2D biomeTex = getSpecialTex($"Liquid_{ActiveWaterLiquidTextureId}");
                        if (biomeTex != null) return biomeTex;
                    }
                    return getSpecialTex("Liquid_0");
            }
        }

        private static void GetLiquidCornerColors(
            byte liquidType, WorldLighting lighting, int x, int y,
            out Color32 cBL, out Color32 cTL, out Color32 cTR, out Color32 cBR)
        {
            if (liquidType == LiquidSim.LiquidLava)
            {
                if (lighting == null) cBL = cTL = cTR = cBR = new Color32(255, 255, 255, 255);
                else GetCornerLights(lighting, x, y, 1f, out cBL, out cTL, out cTR, out cBR);
                return;
            }
            if (liquidType == 3)
            {
                cBL = cTL = cTR = cBR = new Color32(230, 185, 255, 210);
                return;
            }

            if (lighting == null)
            {
                byte a = liquidType == 2 ? (byte)220 : (byte)175;
                cBL = cTL = cTR = cBR = new Color32(255, 255, 255, a);
                return;
            }

            GetCornerLights(lighting, x, y, 1f, out cBL, out cTL, out cTR, out cBR);
            if (liquidType == 2)
            {
                cBL = TintLiquid(cBL, 0.98f, 0.90f, 0.72f, 220);
                cTL = TintLiquid(cTL, 0.98f, 0.90f, 0.72f, 220);
                cTR = TintLiquid(cTR, 0.98f, 0.90f, 0.72f, 220);
                cBR = TintLiquid(cBR, 0.98f, 0.90f, 0.72f, 220);
            }
            else if (ActiveWaterLiquidTextureId == 9)
            {
                cBL = TintLiquidWithFloor(cBL, 0.96f, 0.92f, 0.92f, 195, 28, 6, 8);
                cTL = TintLiquidWithFloor(cTL, 0.96f, 0.92f, 0.92f, 195, 28, 6, 8);
                cTR = TintLiquidWithFloor(cTR, 0.96f, 0.92f, 0.92f, 195, 28, 6, 8);
                cBR = TintLiquidWithFloor(cBR, 0.96f, 0.92f, 0.92f, 195, 28, 6, 8);
            }
            else if (WorldLighting.IsBloodMoonActive)
            {
                cBL = TintLiquid(cBL, 0.95f, 0.22f, 0.26f, 195);
                cTL = TintLiquid(cTL, 0.95f, 0.22f, 0.26f, 195);
                cTR = TintLiquid(cTR, 0.95f, 0.22f, 0.26f, 195);
                cBR = TintLiquid(cBR, 0.95f, 0.22f, 0.26f, 195);
            }
            else if (ActiveWaterLiquidTextureId > 0)
            {
                cBL = TintLiquidWithFloor(cBL, 0.94f, 0.96f, 0.98f, 180, 2, 4, 8);
                cTL = TintLiquidWithFloor(cTL, 0.94f, 0.96f, 0.98f, 180, 2, 4, 8);
                cTR = TintLiquidWithFloor(cTR, 0.94f, 0.96f, 0.98f, 180, 2, 4, 8);
                cBR = TintLiquidWithFloor(cBR, 0.94f, 0.96f, 0.98f, 180, 2, 4, 8);
            }
            else
            {
                cBL = TintLiquidWithFloor(cBL, 0.85f, 0.92f, 1.0f, 175, 2, 5, 10);
                cTL = TintLiquidWithFloor(cTL, 0.85f, 0.92f, 1.0f, 175, 2, 5, 10);
                cTR = TintLiquidWithFloor(cTR, 0.85f, 0.92f, 1.0f, 175, 2, 5, 10);
                cBR = TintLiquidWithFloor(cBR, 0.85f, 0.92f, 1.0f, 175, 2, 5, 10);
            }
        }

        private static Color32 TintLiquidWithFloor(Color32 c, float r, float g, float b, byte a, byte minR, byte minG, byte minB)
        {
            return new Color32(
                (byte)Mathf.Max(minR, c.r * r),
                (byte)Mathf.Max(minG, c.g * g),
                (byte)Mathf.Max(minB, c.b * b),
                a);
        }

        private static Color32 TintLiquid(Color32 c, float r, float g, float b, byte a)
        {
            return new Color32((byte)(c.r * r), (byte)(c.g * g), (byte)(c.b * b), a);
        }

        private static Color32 ScaleAlpha(Color32 c, float scale) =>
            new Color32(c.r, c.g, c.b, (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * scale), 0, 255));

    }
}
