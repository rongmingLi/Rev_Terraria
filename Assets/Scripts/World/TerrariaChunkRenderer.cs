using System;
using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Pooled 32x32 chunk renderer separated into explicit sorting layers and renderQueues:
    /// Backdrop (-20 / 2980), Walls (-10 / 2990), Tiles (0 / 3000), Liquids (1 / 3005), Canopy (2 / 3010).
    /// Eliminates Unity Transparent-queue submesh/cross-chunk depth sorting flips where walls could paint over tiles.
    /// </summary>
    public partial class TerrariaChunkRenderer : MonoBehaviour
    {
        private static readonly byte[] WireMaskCols = { 0, 2, 4, 2, 1, 0, 0, 2, 3, 3, 1, 0, 4, 3, 4, 1 };
        private static readonly byte[] WireMaskRows = { 3, 2, 2, 1, 2, 0, 2, 0, 2, 1, 0, 1, 1, 0, 0, 1 };

        private ChunkLayer _backdropLayer;
        private ChunkLayer _wallLayer;
        private ChunkLayer _tileLayer;
        private ChunkLayer _liquidLayer;
        private ChunkLayer _canopyLayer;
        private ChunkLayer _wireLayer;
        private bool _initialized;

        public int ChunkX { get; private set; }
        public int ChunkY { get; private set; }
        public bool IsDirty { get; set; }

        private void OnDestroy()
        {
            _backdropLayer?.Dispose();
            _wallLayer?.Dispose();
            _tileLayer?.Dispose();
            _liquidLayer?.Dispose();
            _canopyLayer?.Dispose();
            _wireLayer?.Dispose();
        }

        public void Initialize()
        {
            if (!_initialized)
            {
                _backdropLayer = new ChunkLayer("Backdrop", sortingOrder: -20, renderQueue: 2980);
                _wallLayer = new ChunkLayer("Walls", sortingOrder: -10, renderQueue: 2990);
                _liquidLayer = new ChunkLayer("Liquids", sortingOrder: -2, renderQueue: 2995);
                _tileLayer = new ChunkLayer("Tiles", sortingOrder: 0, renderQueue: 3000);
                _canopyLayer = new ChunkLayer("Canopy", sortingOrder: 2, renderQueue: 3010);
                _wireLayer = new ChunkLayer("Wires", sortingOrder: 3, renderQueue: 3015);
                _initialized = true;
            }

            _backdropLayer.EnsureInitialized(transform);
            _wallLayer.EnsureInitialized(transform);
            _tileLayer.EnsureInitialized(transform);
            _liquidLayer.EnsureInitialized(transform);
            _canopyLayer.EnsureInitialized(transform);
            _wireLayer.EnsureInitialized(transform);
        }

        public void Assign(int cx, int cy)
        {
            Initialize();
            ChunkX = cx;
            ChunkY = cy;
            IsDirty = true;
            name = $"Chunk_{cx}_{cy}";
            gameObject.SetActive(false);
        }

        public void Recycle()
        {
            IsDirty = false;
            if (_initialized)
            {
                _backdropLayer.Recycle();
                _wallLayer.Recycle();
                _tileLayer.Recycle();
                _liquidLayer.Recycle();
                _canopyLayer.Recycle();
                _wireLayer.Recycle();
            }
            gameObject.SetActive(false);
        }

        public void Rebuild(
            WorldMap world,
            Func<int, Texture2D> getTileTex,
            Func<int, Texture2D> getWallTex,
            Func<string, Texture2D> getSpecialTex,
            Func<Texture2D, int, Material> getMaterial,
            WorldLighting lighting = null,
            bool showWires = false,
            GameContentCatalog catalog = null,
            Func<int, TreeTextures> getTreeArt = null)
        {
            Initialize();
            IsDirty = false;

            _backdropLayer.ClearBuffers();
            _wallLayer.ClearBuffers();
            _tileLayer.ClearBuffers();
            _liquidLayer.ClearBuffers();
            _canopyLayer.ClearBuffers();
            _wireLayer.ClearBuffers();

            int startX = ChunkX * WorldMap.ChunkSize;
            int endX = Mathf.Min(world.Width, startX + WorldMap.ChunkSize);
            int startY = ChunkY * WorldMap.ChunkSize;
            int endY = Mathf.Min(world.Height, startY + WorldMap.ChunkSize);

            // Pass 1: Underground darkness mask over parallax + Background walls
            double surfaceY = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;
            for (int x = startX; x < endX; x++)
            {
                for (int y = startY; y < endY; y++)
                {
                    ushort wType = world.GetWallType(x, y);
                    if (wType == 0)
                    {
                        if (y > surfaceY && lighting != null)
                        {
                            GetCornerLights(lighting, x, y, 1f, out Color32 bBL, out Color32 bTL, out Color32 bTR, out Color32 bBR);
                            Color32 mBL = DarknessMask(bBL);
                            Color32 mTL = DarknessMask(bTL);
                            Color32 mTR = DarknessMask(bTR);
                            Color32 mBR = DarknessMask(bBR);
                            if (mBL.a > 2 || mTL.a > 2 || mTR.a > 2 || mBR.a > 2)
                                _backdropLayer.AddQuad(Texture2D.whiteTexture, x, -y - 1f, 1f, 1f, 1.5f, 0f, 0f, 1f, 1f, mBL, mTL, mTR, mBR);
                        }
                        continue;
                    }

                    Texture2D tex = getWallTex(wType);
                    if (tex == null) continue;

                    TileFraming.EnsureWallFrame(world, x, y, out short fx, out short fy);
                    if (lighting != null)
                    {
                        GetCornerLights(lighting, x, y, 0.72f, out Color32 cBL, out Color32 cTL, out Color32 cTR, out Color32 cBR);
                        _wallLayer.AddQuad(tex, x - 0.5f, -y - 1.5f, 2f, 2f, 0.5f, fx, fy, 32f, 32f, cBL, cTL, cTR, cBR);
                    }
                    else
                    {
                        Color32 light = ComputeTileLight(world, x, y, isWall: true);
                        _wallLayer.AddQuad(tex, x - 0.5f, -y - 1.5f, 2f, 2f, 0.5f, fx, fy, 32f, 32f, light);
                    }
                }
            }

            // Pass 2 & 3: Foreground tiles, tree canopies, and liquids
            for (int x = startX; x < endX; x++)
            {
                for (int y = startY; y < endY; y++)
                {
                    int idx = world.Index(x, y);

                    if ((world.Flags[idx] & 1) != 0)
                    {
                        ushort tType = world.TileType[idx];
                        // Vanilla invisible liquid drip emitters (Water/Lava/Honey) are never drawn as solid sprites
                        if (tType == 373 || tType == 374 || tType == 375)
                            continue;
                        Texture2D tex = getTileTex(tType);
                        if (tex != null)
                        {
                            if (!world.IsImportantTile(tType) || tType == TileID.Platforms || tType == TileID.Torches || tType == TileID.MinecartTrack || TileFraming.IsGrassSheetTile(tType))
                                TileFraming.FrameTile(world, x, y);

                            short fx = world.FrameX[idx];
                            short fy = world.FrameY[idx];
                            if (fx < 0 || fy < 0 || fx >= tex.width || fy >= tex.height)
                            {
                                fx = 0;
                                fy = 0;
                            }

                            Color32 cBL, cTL, cTR, cBR;
                            if (tType == TileID.Torches)
                            {
                                cBL = cTL = cTR = cBR = new Color32(255, 240, 200, 255);
                            }
                            else if (lighting != null)
                            {
                                GetCornerLights(lighting, x, y, 1f, out cBL, out cTL, out cTR, out cBR);
                            }
                            else
                            {
                                cBL = cTL = cTR = cBR = ComputeTileLight(world, x, y, isWall: false);
                            }

                            if (WorldEvolution.IsStandard22Tree(tType) || tType == TileID.PalmTree || tType == TileID.MushroomTrees)
                            {
                                DrawTreeTile(world, x, y, tType, tex, fx, fy, catalog, getTreeArt, getSpecialTex, cBL, cTL, cTR, cBR);
                            }
                            else if (tType == TileID.Torches)
                            {
                                _tileLayer.AddQuad(tex, x - 2f / 16f, -y - 1f - 2f / 16f, 20f / 16f, 20f / 16f, 0f, fx, fy, 20f, 20f, cBL, cTL, cTR, cBR);
                            }
                            else if (tType == TileID.DyePlants)
                            {
                                int sourceX = TileRules.NormalizeDyePlantFrame(fx);
                                if (sourceX + 32 <= tex.width && fy + 38 <= tex.height)
                                    _tileLayer.AddQuad(tex, x - 0.5f, -y - 1f, 2f, 38f / 16f, 0f,
                                        sourceX, fy, 32f, 38f, cBL, cTL, cTR, cBR);
                            }
                            else if (tType == TileID.Plants || tType == TileID.CorruptPlants ||
                                     tType == TileID.JunglePlants || tType == TileID.MushroomPlants || tType == TileID.Plants2 ||
                                     tType == TileID.CrimsonPlants || tType == TileID.JunglePlants2 ||
                                     tType == TileID.HallowedPlants || tType == TileID.HallowedPlants2 ||
                                     tType == TileID.AshPlants || tType == TileID.ImmatureHerbs ||
                                     tType == TileID.MatureHerbs || tType == TileID.BloomingHerbs)
                            {
                                float ch = Mathf.Min(tType is TileID.JunglePlants2 or TileID.HallowedPlants2 ? 32f : 20f, tex.height - fy);
                                _tileLayer.AddQuad(tex, x, -y - 1f, 1f, ch / 16f, 0f, fx, fy, 16f, ch, cBL, cTL, cTR, cBR);
                                _tileLayer.RegisterLastQuadWind(x, y, 0.13f, world.GetWallType(x, y) > 0);
                            }
                            else
                            {
                                if (world.IsInActive(x, y))
                                {
                                    cBL = ScaleColor(cBL, 0.42f);
                                    cTL = ScaleColor(cTL, 0.42f);
                                    cTR = ScaleColor(cTR, 0.42f);
                                    cBR = ScaleColor(cBR, 0.42f);
                                }

                                if (tType == TileID.MinecartTrack)
                                {
                                    _tileLayer.AddQuad(tex, x, -y - 1f, 1f, 1f, 0f, fx, fy, 16f, 16f, cBL, cTL, cTR, cBR);
                                    bool hasL = MinecartSystem.FindNeighborTrackOffsetY(world, x, y, -1, false, false, out int dyL);
                                    bool hasR = MinecartSystem.FindNeighborTrackOffsetY(world, x, y, +1, false, false, out int dyR);
                                    if (y + 1 < world.Height)
                                    {
                                        // 1:1 vanilla DrawTile_MinecartTrack bottom-corner bridge wedges (frames 36 & 37)
                                        if (hasL && dyL == 1)
                                            _tileLayer.AddQuad(tex, x, -y - 2f, 1f, 1f, -0.002f, 0f, 108f, 16f, 16f, cBL, cTL, cTR, cBR);
                                        if (hasR && dyR == 1)
                                            _tileLayer.AddQuad(tex, x, -y - 2f, 1f, 1f, -0.002f, 18f, 108f, 16f, 16f, cBL, cTL, cTR, cBR);
                                    }
                                    byte endMode = world.GetSlope(x, y);
                                    if (endMode != MinecartSystem.EndpointOpen && (!hasL || !hasR))
                                    {
                                        float bFx = endMode == MinecartSystem.EndpointBouncy ? 0f : 18f;
                                        _tileLayer.AddQuad(tex, x, -y - 1f, 1f, 1f, -0.005f, bFx, 126f, 16f, 16f, cBL, cTL, cTR, cBR);
                                    }
                                }
                                else
                                {
                                    bool isHalf = world.IsHalfBrick(x, y);
                                    byte slope = world.GetSlope(x, y);
                                    if (isHalf)
                                        _tileLayer.AddQuad(tex, x, -y - 1f, 1f, 0.5f, 0f, fx, fy, 16f, 8f, cBL, cTL, cTR, cBR);
                                    else if (slope >= 1 && slope <= 4)
                                        _tileLayer.AddSlopeTriangle(tex, x, -y - 1f, 0f, fx, fy, slope, cBL, cTL, cTR, cBR);
                                    else
                                        _tileLayer.AddQuad(tex, x, -y - 1f, 1f, 1f, 0f, fx, fy, 16f, 16f, cBL, cTL, cTR, cBR);
                                }
                            }
                        }
                    }

                    if (showWires && getSpecialTex != null && (world.HasAnyWire(x, y) || world.HasActuator(x, y)))
                    {
                        Color32 wireCol = new Color32(255, 255, 255, 215);
                        for (int c = 1; c <= 4; c++)
                        {
                            if (!world.HasWire(x, y, c)) continue;
                            string wName = c == 1 ? "Wires" : $"Wires{c}";
                            Texture2D wTex = getSpecialTex(wName);
                            if (wTex == null) continue;
                            int mask =
                                (world.HasWire(x, y - 1, c) ? 1 : 0) |
                                (world.HasWire(x + 1, y, c) ? 2 : 0) |
                                (world.HasWire(x, y + 1, c) ? 4 : 0) |
                                (world.HasWire(x - 1, y, c) ? 8 : 0);
                            float uPx = WireMaskCols[mask] * 18f;
                            float vPy = WireMaskRows[mask] * 18f;
                            _wireLayer.AddQuad(wTex, x, -y - 1f, 1f, 1f, -0.04f - c * 0.002f, uPx, vPy, 16f, 16f, wireCol);
                        }
                        if (world.HasActuator(x, y))
                        {
                            Texture2D actTex = getSpecialTex("Actuator");
                            if (actTex != null)
                                _wireLayer.AddQuad(actTex, x, -y - 1f, 1f, 1f, -0.05f, 0f, 0f, actTex.width, actTex.height, wireCol);
                        }
                    }

                    if (TryGetRenderedLiquid(world, x, y, out byte liq, out byte lType, out bool hasAbove))
                    {
                        float fill = hasAbove ? 1f : Mathf.Clamp01(liq / 255f);

                        // Extend 2px (2/16) ONLY into adjacent solid tiles that do NOT render liquid themselves
                        const float pad = 2f / 16f;
                        bool hasLiqL = TryGetRenderedLiquid(world, x - 1, y, out _, out _, out _);
                        bool hasLiqR = TryGetRenderedLiquid(world, x + 1, y, out _, out _, out _);
                        bool hasLiqD = TryGetRenderedLiquid(world, x, y + 1, out _, out _, out _);
                        bool hasLiqU = TryGetRenderedLiquid(world, x, y - 1, out _, out _, out _);

                        float padL = (!hasLiqL && TileRules.IsSolid(world, x - 1, y)) ? pad : 0f;
                        float padR = (!hasLiqR && TileRules.IsSolid(world, x + 1, y)) ? pad : 0f;
                        float padD = (!hasLiqD && TileRules.IsSolid(world, x, y + 1)) ? pad : 0f;
                        float padU = (!hasAbove && !hasLiqU && fill >= 0.98f && TileRules.IsSolid(world, x, y - 1)) ? pad : 0f;

                        float wx = x - padL;
                        float wy = -y - 1f - padD;
                        float ww = 1f + padL + padR;
                        float wh = fill + padD + padU;

                        Texture2D liqTex = GetLiquidTexture(lType, getSpecialTex);
                        Color32 lBL, lTL, lTR, lBR;
                        GetLiquidCornerColors(lType, lighting, x, y, out lBL, out lTL, out lTR, out lBR);
                        if (liqTex != null)
                        {
                            // Both Water (Liquid_0, 306x16) and Shimmer (Liquid_14, 306x72) use 18px-step 16px-wide cells
                            float uW = (lType == 0 || lType == 3) ? 16f : liqTex.width;
                            float py = hasAbove ? 10f : (1f - fill) * 6f;
                            float ph = hasAbove ? 4f : (16f - py);
                            _liquidLayer.AddQuad(liqTex, wx, wy, ww, wh, 0.1f, 0f, py, uW, ph, lBL, lTL, lTR, lBR);
                        }
                        else
                        {
                            _liquidLayer.AddSolidQuad(Texture2D.whiteTexture, wx, wy, ww, wh, 0.1f, lBL);
                        }
                    }
                }
            }

            bool any = false;
            any |= _backdropLayer.Commit(getMaterial);
            any |= _wallLayer.Commit(getMaterial);
            any |= _tileLayer.Commit(getMaterial);
            any |= _liquidLayer.Commit(getMaterial);
            any |= _canopyLayer.Commit(getMaterial);
            any |= _wireLayer.Commit(getMaterial);

            gameObject.SetActive(any);
        }

        private static bool TryResolveDedicatedTreeArt(ushort type, bool crown, Func<string, Texture2D> getSpecialTex, out Texture2D texture, out Vector2Int size)
        {
            texture = null;
            size = default;
            if (getSpecialTex == null) return false;

            int artIdx = -1;
            int cw = 116, ch = 96;
            if (type >= TileID.TreeTopaz && type <= TileID.TreeAmber)
            {
                artIdx = 22 + (type - TileID.TreeTopaz);
            }
            else if (type == TileID.VanityTreeSakura)
            {
                artIdx = 29;
                cw = 118;
            }
            else if (type == TileID.VanityTreeYellowWillow)
            {
                artIdx = 30;
                cw = 118;
            }
            else if (type == TileID.TreeAsh)
            {
                artIdx = 31;
            }

            if (artIdx < 0) return false;
            size = crown ? new Vector2Int(cw, ch) : new Vector2Int(40, 40);
            texture = getSpecialTex(crown ? $"Tree_Tops_{artIdx}" : $"Tree_Branches_{artIdx}");
            return texture != null && texture.width >= (crown ? size.x : size.x * 2 + 2) && texture.height >= size.y;
        }

        private void DrawTreeTile(WorldMap world, int x, int y, ushort type, Texture2D trunk,
            short frameX, short frameY, GameContentCatalog catalog, Func<int, TreeTextures> getTreeArt, Func<string, Texture2D> getSpecialTex,
            Color32 bl, Color32 tl, Color32 tr, Color32 br)
        {
            if (type == TileID.MushroomTrees)
            {
                int sx = Mathf.Clamp(frameX, 0, Mathf.Max(0, trunk.width - 16));
                int sy = Mathf.Clamp(frameY, 0, Mathf.Max(0, trunk.height - 16));
                _tileLayer.AddQuad(trunk, x, -y - 1f, 1f, 1f, 0f, sx, sy, 16f, 16f, bl, tl, tr, br);

                bool isTop = !world.InBounds(x, y - 1) || !world.IsActive(x, y - 1) || world.GetTileType(x, y - 1) != TileID.MushroomTrees;
                if (isTop && getSpecialTex != null)
                {
                    Texture2D cap = getSpecialTex("Shroom_Tops");
                    if (cap != null && cap.width >= 60 && cap.height >= 42)
                    {
                        int col = (((x * 73856093) ^ (y * 19349663)) & 0x7fffffff) % 3;
                        if (col * 62 + 60 <= cap.width)
                        {
                            // Subtle glowing mushroom cap floor-light boost
                            Color32 glowBL = new Color32((byte)Mathf.Max(bl.r, 85), (byte)Mathf.Max(bl.g, 115), (byte)Mathf.Max(bl.b, 210), 255);
                            Color32 glowTL = new Color32((byte)Mathf.Max(tl.r, 85), (byte)Mathf.Max(tl.g, 115), (byte)Mathf.Max(tl.b, 210), 255);
                            Color32 glowTR = new Color32((byte)Mathf.Max(tr.r, 85), (byte)Mathf.Max(tr.g, 115), (byte)Mathf.Max(tr.b, 210), 255);
                            Color32 glowBR = new Color32((byte)Mathf.Max(br.r, 85), (byte)Mathf.Max(br.g, 115), (byte)Mathf.Max(br.b, 210), 255);
                            float cw = 60f / 16f;
                            float ch = 42f / 16f;
                            _canopyLayer.AddQuad(cap, x + 0.5f - cw * 0.5f, -y - 0.35f, cw, ch, -0.02f,
                                col * 62, 0, 60, 42, glowBL, glowTL, glowTR, glowBR);
                            _canopyLayer.RegisterLastQuadWind(x, y, 0.08f, world.GetWallType(x, y) > 0);
                        }
                    }
                }
                return;
            }

            if (WorldEvolution.IsStandard22Tree(type))
            {
                bool isStandardOak = type == TileID.Trees;
                ushort soil = type == TileID.TreeAsh ? TileID.AshGrass : (isStandardOak ? WorldEvolution.GetTreeSoil(world, x, y) : TileID.Grass);
                TreeTextures style = (isStandardOak || type == TileID.TreeAsh) ? (catalog?.GetTreeTextures(soil) ?? getTreeArt?.Invoke(soil)) : null;
                int localFrameX = frameX % 176;
                bool hasSameBelow = world.InBounds(x, y + 1) && world.IsActive(x, y + 1) && world.GetTileType(x, y + 1) == type;
                bool hasSameAbove = world.InBounds(x, y - 1) && world.IsActive(x, y - 1) && world.GetTileType(x, y - 1) == type;
                bool legacySingleTop = !isStandardOak && localFrameX == 0 && frameY < 66 && hasSameBelow && !hasSameAbove;
                bool crown = (frameY >= 198 && localFrameX == 22) || legacySingleTop;
                if ((frameY >= 198 && (localFrameX == 22 || localFrameX == 44 || localFrameX == 66)) || legacySingleTop)
                {
                    bool rightBranch = !crown && localFrameX == 66;
                    Texture2D texture = null;
                    Vector2Int size = crown ? new Vector2Int(80, 80) : new Vector2Int(40, 40);
                    bool configured = false;

                    if (TryResolveDedicatedTreeArt(type, crown, getSpecialTex, out var dedTex, out var dedSize))
                    {
                        texture = dedTex;
                        size = dedSize;
                        configured = true;
                    }
                    else if (style != null)
                    {
                        size = crown ? style.crownSize : style.branchSize;
                        texture = crown ? style.crown : style.branches;
                        configured = size.x > 0 && size.y > 0 && texture != null &&
                            texture.width >= (crown ? size.x : size.x * 2 + 2) && texture.height >= size.y;
                    }
                    if (!configured)
                    {
                        size = crown ? new Vector2Int(80, 80) : new Vector2Int(40, 40);
                        texture = getSpecialTex?.Invoke(crown ? "Tree_Tops_0" : "Tree_Branches_0");
                    }

                    if (texture != null && texture.width >= (crown ? size.x : size.x * 2 + 2) && texture.height >= size.y)
                    {
                        int variant = legacySingleTop
                            ? (((x * 73856093) ^ (y * 19349663)) & 0x7fffffff) % 3
                            : (frameY - 198) / 22;
                        int column = crown ? Mathf.Min(variant, (texture.width - size.x) / (size.x + 2))
                                           : (rightBranch ? 1 : 0);
                        int row = crown ? 0 : Mathf.Min(variant, (texture.height - size.y) / (size.y + 2));
                        float width = size.x / 16f;
                        float height = size.y / 16f;
                        float left = crown ? x + 0.5f - width * 0.5f : rightBranch ? x : x + 1f - width;
                        float bottom = crown ? -y - 1f : -y - 0.5f - height * 0.5f;
                        Color tint = configured ? Color.white : TreeSoilTint(soil);
                        _canopyLayer.AddQuad(texture, left, bottom, width, height, crown ? -0.02f : -0.01f,
                            column * (size.x + 2), row * (size.y + 2), size.x, size.y,
                            (Color)bl * tint, (Color)tl * tint, (Color)tr * tint, (Color)br * tint);
                        _canopyLayer.RegisterLastQuadWind(x, y, crown ? 0.18f : 0.14f, world.GetWallType(x, y) > 0);
                        if (!legacySingleTop) return;
                    }
                }

                if (style?.trunk != null && style.trunk.width >= localFrameX + 20 && style.trunk.height >= frameY + 20)
                {
                    trunk = style.trunk;
                    frameX = (short)localFrameX;
                }
                else if (isStandardOak)
                {
                    Color tint = Color.Lerp(Color.white, TreeSoilTint(soil), 0.65f);
                    bl = (Color)bl * tint;
                    tl = (Color)tl * tint;
                    tr = (Color)tr * tint;
                    br = (Color)br * tint;
                }
            }
            else if (type == TileID.PalmTree && getSpecialTex != null)
            {
                bool isTop = !world.InBounds(x, y - 1) || !world.IsActive(x, y - 1) || world.GetTileType(x, y - 1) != TileID.PalmTree;
                if (isTop)
                {
                    Texture2D palmTops = getSpecialTex("Tree_Tops_15");
                    if (palmTops != null && palmTops.width >= 80 && palmTops.height >= 80)
                    {
                        int sy = y;
                        while (sy < world.Height - 2 && world.IsActive(x, sy) && world.GetTileType(x, sy) == TileID.PalmTree)
                            sy++;
                        ushort soil = world.InBounds(x, sy) && world.IsActive(x, sy) ? world.GetTileType(x, sy) : TileID.Sand;
                        int row = soil switch
                        {
                            TileID.Ebonsand => 1,
                            TileID.Pearlsand => 2,
                            TileID.Crimsand => 3,
                            _ => 0
                        };
                        int col = (frameY / 22) % 3;
                        if (col * 82 + 80 <= palmTops.width && row * 82 + 80 <= palmTops.height)
                        {
                            _canopyLayer.AddQuad(palmTops, x + 0.5f - 2.5f, -y - 1f, 5f, 5f, -0.02f,
                                col * 82, row * 82, 80, 80, bl, tl, tr, br);
                            _canopyLayer.RegisterLastQuadWind(x, y, 0.20f, world.GetWallType(x, y) > 0);
                        }
                    }
                }
            }

            float widthPx = Mathf.Min(20, trunk.width - frameX);
            float heightPx = Mathf.Min(20, trunk.height - frameY);
            _tileLayer.AddQuad(trunk, x - 2f / 16f, -y - 1f - 2f / 16f, widthPx / 16f, heightPx / 16f, 0f,
                frameX, frameY, widthPx, heightPx, bl, tl, tr, br);
        }

        private static Color TreeSoilTint(ushort soil) => soil switch
        {
            TileID.SnowBlock => new Color(0.59f, 0.91f, 1f),
            TileID.JungleGrass => new Color(0.69f, 0.92f, 0.53f),
            TileID.CorruptGrass => new Color(0.65f, 0.49f, 0.93f),
            TileID.CrimsonGrass => new Color(1f, 0.48f, 0.52f),
            TileID.HallowedGrass => new Color(1f, 0.78f, 0.98f),
            TileID.MushroomGrass => new Color(0.52f, 0.66f, 1f),
            _ => Color.white
        };

        private static Color32 ScaleColor(Color32 c, float s) =>
            new Color32((byte)(c.r * s), (byte)(c.g * s), (byte)(c.b * s), c.a);

        public void UpdateWind(WindGrid windGrid, float time)
        {
            if (!_initialized || !gameObject.activeSelf) return;
            _tileLayer.ApplyWind(windGrid, time);
            _canopyLayer.ApplyWind(windGrid, time);
        }

        public static bool TryGetRenderedLiquid(WorldMap world, int x, int y, out byte liq, out byte lType, out bool hasAbove)
        {
            liq = 0;
            lType = 0;
            hasAbove = false;
            if (world == null || !world.InBounds(x, y))
                return false;

            int idx = world.Index(x, y);
            if (world.Liquid[idx] > 0)
            {
                liq = world.Liquid[idx];
                lType = world.LiquidType[idx];
                hasAbove = world.InBounds(x, y - 1) && world.Liquid[world.Index(x, y - 1)] > 0;
                return true;
            }

            if (world.IsActive(x, y))
            {
                bool isHalf = world.IsHalfBrick(x, y);
                byte sl = world.GetSlope(x, y);
                if (isHalf || sl >= 1)
                {
                    bool openU = isHalf || sl == 1 || sl == 2;
                    bool openL = isHalf || sl == 2 || sl == 4;
                    bool openR = isHalf || sl == 1 || sl == 3;

                    if (openU && world.InBounds(x, y - 1))
                    {
                        int uIdx = world.Index(x, y - 1);
                        if (world.Liquid[uIdx] > 0)
                        {
                            liq = 255;
                            lType = world.LiquidType[uIdx];
                            hasAbove = true;
                            return true;
                        }
                    }

                    byte bestLiq = 0;
                    byte bestType = 0;
                    bool bestHasAbove = false;
                    if (openL && world.InBounds(x - 1, y))
                    {
                        int lIdx = world.Index(x - 1, y);
                        if (world.Liquid[lIdx] > bestLiq)
                        {
                            bestLiq = world.Liquid[lIdx];
                            bestType = world.LiquidType[lIdx];
                            bestHasAbove = world.InBounds(x - 1, y - 1) && world.Liquid[world.Index(x - 1, y - 1)] > 0;
                        }
                    }
                    if (openR && world.InBounds(x + 1, y))
                    {
                        int rIdx = world.Index(x + 1, y);
                        if (world.Liquid[rIdx] > bestLiq)
                        {
                            bestLiq = world.Liquid[rIdx];
                            bestType = world.LiquidType[rIdx];
                            bestHasAbove = world.InBounds(x + 1, y - 1) && world.Liquid[world.Index(x + 1, y - 1)] > 0;
                        }
                    }

                    if (bestLiq > 0)
                    {
                        liq = bestLiq;
                        lType = bestType;
                        hasAbove = bestHasAbove;
                        return true;
                    }
                }
            }

            return false;
        }

        private static Texture2D GetLiquidTexture(byte liquidType, Func<string, Texture2D> getSpecialTex)
        {
            if (getSpecialTex == null) return null;
            switch (liquidType)
            {
                case 1: return getSpecialTex("Liquid_1");
                case 2: return getSpecialTex("Liquid_11");
                case 3: return getSpecialTex("Liquid_14");
                default: return getSpecialTex("Liquid_0");
            }
        }

        private static void GetLiquidCornerColors(
            byte liquidType, WorldLighting lighting, int x, int y,
            out Color32 cBL, out Color32 cTL, out Color32 cTR, out Color32 cBR)
        {
            if (liquidType == 1)
            {
                cBL = cTL = cTR = cBR = new Color32(255, 210, 175, 235);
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
            else if (WorldLighting.IsBloodMoonActive)
            {
                cBL = TintLiquid(cBL, 0.95f, 0.22f, 0.26f, 195);
                cTL = TintLiquid(cTL, 0.95f, 0.22f, 0.26f, 195);
                cTR = TintLiquid(cTR, 0.95f, 0.22f, 0.26f, 195);
                cBR = TintLiquid(cBR, 0.95f, 0.22f, 0.26f, 195);
            }
            else
            {
                cBL = TintLiquidWithFloor(cBL, 0.85f, 0.92f, 1.0f, 175, 10, 26, 56);
                cTL = TintLiquidWithFloor(cTL, 0.85f, 0.92f, 1.0f, 175, 10, 26, 56);
                cTR = TintLiquidWithFloor(cTR, 0.85f, 0.92f, 1.0f, 175, 10, 26, 56);
                cBR = TintLiquidWithFloor(cBR, 0.85f, 0.92f, 1.0f, 175, 10, 26, 56);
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

        private static Color32 DarknessMask(Color32 light)
        {
            byte lum = Math.Max(light.r, Math.Max(light.g, light.b));
            return new Color32(0, 0, 0, (byte)(255 - lum));
        }

        private static Color32 TintLiquid(Color32 c, float r, float g, float b, byte a)
        {
            return new Color32((byte)(c.r * r), (byte)(c.g * g), (byte)(c.b * b), a);
        }

        private static Color32 GetLiquidRimColor(byte liquidType, Color32 bodyCol)
        {
            switch (liquidType)
            {
                case 1: return new Color32(255, 235, 130, 240);
                case 2: return new Color32(255, 230, 110, 235);
                case 3: return new Color32(245, 210, 255, 230);
                default:
                    return new Color32(
                        (byte)Mathf.Min(255, bodyCol.r + 70),
                        (byte)Mathf.Min(255, bodyCol.g + 90),
                        (byte)Mathf.Min(255, bodyCol.b + 110),
                        205);
            }
        }

        private static void GetCornerLights(
            WorldLighting lighting, int x, int y, float scale,
            out Color32 cBL, out Color32 cTL, out Color32 cTR, out Color32 cBR)
        {
            Color32 c = lighting.GetLight(x, y);
            Color32 l = lighting.GetLight(x - 1, y);
            Color32 r = lighting.GetLight(x + 1, y);
            Color32 u = lighting.GetLight(x, y - 1);
            Color32 d = lighting.GetLight(x, y + 1);
            Color32 ul = lighting.GetLight(x - 1, y - 1);
            Color32 ur = lighting.GetLight(x + 1, y - 1);
            Color32 dl = lighting.GetLight(x - 1, y + 1);
            Color32 dr = lighting.GetLight(x + 1, y + 1);

            cBL = Avg4(c, l, d, dl, scale);
            cTL = Avg4(c, l, u, ul, scale);
            cTR = Avg4(c, r, u, ur, scale);
            cBR = Avg4(c, r, d, dr, scale);
        }

        private static Color32 Avg4(Color32 a, Color32 b, Color32 c, Color32 d, float scale)
        {
            float s = scale * 0.25f;
            return new Color32(
                (byte)((a.r + b.r + c.r + d.r) * s),
                (byte)((a.g + b.g + c.g + d.g) * s),
                (byte)((a.b + b.b + c.b + d.b) * s),
                255);
        }

        private static Color32 ComputeTileLight(WorldMap world, int x, int y, bool isWall)
        {
            double surf = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;
            float daylight = 1f;
            if (y > surf)
            {
                float depth = (float)((y - surf) / 60.0);
                daylight = Mathf.Clamp(1f - depth * 0.72f, 0.28f, 1f);
            }

            bool airExposed =
                !world.IsActive(x, y - 1) ||
                !world.IsActive(x, y + 1) ||
                !world.IsActive(x - 1, y) ||
                !world.IsActive(x + 1, y);

            if (airExposed && daylight < 0.65f)
                daylight = Mathf.Min(0.75f, daylight + 0.22f);

            float wallAtten = isWall ? 0.72f : 1f;
            float r = Mathf.Clamp01(daylight * wallAtten);
            float g = Mathf.Clamp01(daylight * wallAtten);
            float b = Mathf.Clamp01(Mathf.Lerp(0.32f, 1f, daylight) * wallAtten);

            return new Color32(
                (byte)(r * 255f),
                (byte)(g * 255f),
                (byte)(b * 255f),
                255);
        }
    }
}
