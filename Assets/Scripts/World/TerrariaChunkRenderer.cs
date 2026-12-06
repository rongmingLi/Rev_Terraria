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
        private ChunkLayer _liquidFrontLayer;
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
            _liquidFrontLayer?.Dispose();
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
                _liquidFrontLayer = new ChunkLayer("LiquidsFront", sortingOrder: 0, renderQueue: 3025, sortingLayerName: "LiquidFront");
                _initialized = true;
            }

            _backdropLayer.EnsureInitialized(transform);
            _wallLayer.EnsureInitialized(transform);
            _tileLayer.EnsureInitialized(transform);
            _liquidLayer.EnsureInitialized(transform);
            _liquidFrontLayer.EnsureInitialized(transform);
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
                _liquidFrontLayer.Recycle();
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
            Func<int, TreeTextures> getTreeArt = null,
            bool highlightDanger = false)
        {
            Initialize();
            IsDirty = false;

            _backdropLayer.ClearBuffers();
            _wallLayer.ClearBuffers();
            _tileLayer.ClearBuffers();
            _liquidLayer.ClearBuffers();
            _liquidFrontLayer.ClearBuffers();
            _canopyLayer.ClearBuffers();
            _wireLayer.ClearBuffers();

            int startX = ChunkX * WorldMap.ChunkSize;
            int endX = Mathf.Min(world.Width, startX + WorldMap.ChunkSize);
            int startY = ChunkY * WorldMap.ChunkSize;
            int endY = Mathf.Min(world.Height, startY + WorldMap.ChunkSize);
            bool hasLiquid = ContourCache.Prepare(world, startX, startY, endX, endY);

            // Pass 1: Underground darkness mask over parallax + Background walls
            double surfaceY = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;
            for (int x = startX; x < endX; x++)
            {
                for (int y = startY; y < endY; y++)
                {
                    ushort wType = world.GetWallType(x, y);
                    if (wType == 0)
                    {
                        if (lighting != null)
                        {
                            bool belowSurface = y > surfaceY;
                            RectInt terrainBounds = default;
                            byte terrainType = 0;
                            byte terrainSlope = 0;
                            bool terrainHalf = false;
                            bool wetTerrain = !belowSurface && hasLiquid && TryGetTerrainLiquid(world, x, y,
                                out terrainType, out terrainBounds, out _, out terrainSlope, out terrainHalf);
                            RectInt flatBounds = default;
                            bool wetFlat = !belowSurface && hasLiquid && !wetTerrain &&
                                TryGetFlatTerrainLiquid(world, x, y, out _, out flatBounds, out _);
                            bool wetOrShaded = belowSurface || wetTerrain || wetFlat || world.Liquid[world.Index(x, y)] > 0;
                            if (wetOrShaded)
                            {
                                GetCornerLights(lighting, x, y, 1f, out Color32 bBL, out Color32 bTL, out Color32 bTR, out Color32 bBR);
                                float skyLum = lighting.AmbientBrightness;
                                Color32 mBL = belowSurface ? DarknessMask(bBL) : UnderwaterBackdropMask(bBL, skyLum);
                                Color32 mTL = belowSurface ? DarknessMask(bTL) : UnderwaterBackdropMask(bTL, skyLum);
                                Color32 mTR = belowSurface ? DarknessMask(bTR) : UnderwaterBackdropMask(bTR, skyLum);
                                Color32 mBR = belowSurface ? DarknessMask(bBR) : UnderwaterBackdropMask(bBR, skyLum);
                                if (mBL.a > 2 || mTL.a > 2 || mTR.a > 2 || mBR.a > 2)
                                {
                                    if (wetTerrain)
                                        EmitTerrainBackdrop(world, x, y, terrainType, terrainBounds, terrainSlope, terrainHalf,
                                            mBL, mTL, mTR, mBR);
                                    else if (wetFlat)
                                        _backdropLayer.AddLiquidSlice(Texture2D.whiteTexture, x, y, new RectInt(0, 0, 16, 16),
                                            flatBounds, 0, 0, mBL, mTL, mTR, mBR, 1f);
                                    else
                                        _backdropLayer.AddQuad(Texture2D.whiteTexture, x, -y - 1f, 1f, 1f, 1.5f, 0f, 0f,
                                            1f, 1f, mBL, mTL, mTR, mBR);
                                }
                            }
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
                        // Drip emitters have no foreground sprite. Liquid and wire layers still need this cell.
                        Texture2D tex = tType is TileID.WaterDrip or TileID.LavaDrip or TileID.HoneyDrip
                            ? null : getTileTex(tType);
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
                            else if (highlightDanger && DungeonHabitat.IsCrackedBrick(tType) && world.GetSlope(x, y) == 0)
                            {
                                cBL = cTL = cTR = cBR = new Color32(255, 128, 128, 255);
                            }
                            else if (lighting != null)
                            {
                                GetCornerLights(lighting, x, y, 1f, out cBL, out cTL, out cTR, out cBR);
                            }
                            else
                            {
                                cBL = cTL = cTR = cBR = ComputeTileLight(world, x, y, isWall: false);
                            }

                            // Keep solid MushroomGrass lit smoothly via GetCornerLights so buried spore pockets blend seamlessly into dark Mud
                            // without hard 16x16 bright square seams; only non-solid MushroomPlants get a soft emissive floor.
                            if (tType == TileID.MushroomPlants)
                            {
                                cBL = new Color32((byte)Mathf.Max(cBL.r, 56), (byte)Mathf.Max(cBL.g, 102), (byte)Mathf.Max(cBL.b, 215), 255);
                                cTL = new Color32((byte)Mathf.Max(cTL.r, 56), (byte)Mathf.Max(cTL.g, 102), (byte)Mathf.Max(cTL.b, 215), 255);
                                cTR = new Color32((byte)Mathf.Max(cTR.r, 56), (byte)Mathf.Max(cTR.g, 102), (byte)Mathf.Max(cTR.b, 215), 255);
                                cBR = new Color32((byte)Mathf.Max(cBR.r, 56), (byte)Mathf.Max(cBR.g, 102), (byte)Mathf.Max(cBR.b, 215), 255);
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
                                // TileDrawing.GetTileDrawData keeps the 32 px tall frames rooted in the same ground tile.
                                var (frameHeight, topOffset) = tType switch
                                {
                                    TileID.Plants2 or TileID.JunglePlants2 or TileID.HallowedPlants2 => (32, -12),
                                    TileID.ImmatureHerbs or TileID.MatureHerbs or TileID.BloomingHerbs => (20, -2),
                                    _ => (20, 0)
                                };
                                float ch = Mathf.Min(frameHeight, tex.height - fy);
                                float bottom = -y - (topOffset + ch) / 16f;
                                _tileLayer.AddQuad(tex, x, bottom, 1f, ch / 16f, 0f, fx, fy, 16f, ch, cBL, cTL, cTR, cBR);
                                bool blockedWind = world.GetWallType(x, y) > 0 || y >= (world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28);
                                _tileLayer.RegisterLastQuadWind(x, y, 0.13f, blockedWind);
                            }
                            else if (TileFraming.IsVineTile(tType))
                            {
                                if (tType == TileID.MushroomVines)
                                {
                                    cBL = new Color32((byte)Mathf.Max(cBL.r, 60), (byte)Mathf.Max(cBL.g, 95), (byte)Mathf.Max(cBL.b, 195), 255);
                                    cTL = new Color32((byte)Mathf.Max(cTL.r, 60), (byte)Mathf.Max(cTL.g, 95), (byte)Mathf.Max(cTL.b, 195), 255);
                                    cTR = new Color32((byte)Mathf.Max(cTR.r, 60), (byte)Mathf.Max(cTR.g, 95), (byte)Mathf.Max(cTR.b, 195), 255);
                                    cBR = new Color32((byte)Mathf.Max(cBR.r, 60), (byte)Mathf.Max(cBR.g, 95), (byte)Mathf.Max(cBR.b, 195), 255);
                                }
                                int rootY = y;
                                while (rootY > 0 && world.IsActive(x, rootY - 1) && TileFraming.IsVineTile(world.GetTileType(x, rootY - 1)))
                                    rootY--;
                                int segIdx = y - rootY;
                                double surfY = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;
                                // Vanilla TileDrawing.InAPlaceWithWind: underground caves (y >= WorldSurface) have no ambient wind
                                bool blockedWind = world.GetWallType(x, y) > 0 || rootY >= surfY;
                                _tileLayer.AddQuad(tex, x, -y - 1f, 1f, 1f, 0f, fx, fy, 16f, 16f, cBL, cTL, cTR, cBR);
                                _tileLayer.RegisterLastQuadVineWind(x, y, rootY, segIdx, 0.14f, blockedWind);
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
                                        _tileLayer.AddTileSlope(tex, x, -y - 1f, 0f, fx, fy, slope, cBL, cTL, cTR, cBR);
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

                    if (hasLiquid) EmitLiquidTile(world, lighting, x, y, getSpecialTex);
                }
            }

            bool any = false;
            any |= _backdropLayer.Commit(getMaterial);
            any |= _wallLayer.Commit(getMaterial);
            any |= _tileLayer.Commit(getMaterial);
            any |= _liquidLayer.Commit(getMaterial);
            any |= _liquidFrontLayer.Commit(getMaterial);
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
                            Color32 glowBL = new Color32((byte)Mathf.Max(bl.r, 95), (byte)Mathf.Max(bl.g, 130), (byte)Mathf.Max(bl.b, 230), 255);
                            Color32 glowTL = new Color32((byte)Mathf.Max(tl.r, 95), (byte)Mathf.Max(tl.g, 130), (byte)Mathf.Max(tl.b, 230), 255);
                            Color32 glowTR = new Color32((byte)Mathf.Max(tr.r, 95), (byte)Mathf.Max(tr.g, 130), (byte)Mathf.Max(tr.b, 230), 255);
                            Color32 glowBR = new Color32((byte)Mathf.Max(br.r, 95), (byte)Mathf.Max(br.g, 130), (byte)Mathf.Max(br.b, 230), 255);
                            const float cw = 60f / 16f;
                            const float ch = 42f / 16f;
                            _canopyLayer.AddQuad(cap, x + 0.5f - cw * 0.5f, -y - 0.35f, cw, ch, -0.02f,
                                col * 62, 0, 60, 42, glowBL, glowTL, glowTR, glowBR);
                            _canopyLayer.RegisterLastQuadWind(x, y, 0.08f, world.GetWallType(x, y) > 0 || y >= (world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28));
                        }
                    }
                }
                return;
            }

            if (WorldEvolution.IsStandard22Tree(type))
            {
                bool isStandardOak = type == TileID.Trees;
                ushort soil = type == TileID.TreeAsh ? TileID.AshGrass : (isStandardOak ? WorldEvolution.GetTreeSoil(world, x, y) : TileID.Grass);
                bool isMushroomTree = isStandardOak && soil == TileID.MushroomGrass;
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

                    if (isMushroomTree && getSpecialTex != null)
                    {
                        texture = getSpecialTex(crown ? "Tree_Tops_14" : "Tree_Branches_14");
                        size = crown ? new Vector2Int(80, 80) : new Vector2Int(40, 40);
                        configured = texture != null && texture.width >= (crown ? size.x : size.x * 2 + 2) && texture.height >= size.y;
                    }
                    else if (TryResolveDedicatedTreeArt(type, crown, getSpecialTex, out var dedTex, out var dedSize))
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
                        Color32 cBL2 = (Color)bl * tint;
                        Color32 cTL2 = (Color)tl * tint;
                        Color32 cTR2 = (Color)tr * tint;
                        Color32 cBR2 = (Color)br * tint;
                        if (isMushroomTree)
                        {
                            cBL2 = new Color32((byte)Mathf.Max(cBL2.r, 95), (byte)Mathf.Max(cBL2.g, 130), (byte)Mathf.Max(cBL2.b, 235), 255);
                            cTL2 = new Color32((byte)Mathf.Max(cTL2.r, 95), (byte)Mathf.Max(cTL2.g, 130), (byte)Mathf.Max(cTL2.b, 235), 255);
                            cTR2 = new Color32((byte)Mathf.Max(cTR2.r, 95), (byte)Mathf.Max(cTR2.g, 130), (byte)Mathf.Max(cTR2.b, 235), 255);
                            cBR2 = new Color32((byte)Mathf.Max(cBR2.r, 95), (byte)Mathf.Max(cBR2.g, 130), (byte)Mathf.Max(cBR2.b, 235), 255);
                        }
                        _canopyLayer.AddQuad(texture, left, bottom, width, height, crown ? -0.02f : -0.01f,
                            column * (size.x + 2), row * (size.y + 2), size.x, size.y,
                            cBL2, cTL2, cTR2, cBR2);
                        _canopyLayer.RegisterLastQuadWind(x, y, crown ? 0.18f : 0.14f, world.GetWallType(x, y) > 0 || y >= (world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28));
                        if (!legacySingleTop) return;
                    }
                }

                Texture2D mushroomTrunk = isMushroomTree ? (getSpecialTex?.Invoke("Tiles_5_6") ?? style?.trunk) : null;
                if (mushroomTrunk != null && mushroomTrunk.width >= localFrameX + 20 && mushroomTrunk.height >= frameY + 20)
                {
                    trunk = mushroomTrunk;
                    frameX = (short)localFrameX;
                    // Keep Tiles_5_6 beige stalk + glowing blue mini-caps readable without turning the beige stalk navy-blue
                    bl = new Color32((byte)Mathf.Max(bl.r, 64), (byte)Mathf.Max(bl.g, 74), (byte)Mathf.Max(bl.b, 108), 255);
                    tl = new Color32((byte)Mathf.Max(tl.r, 64), (byte)Mathf.Max(tl.g, 74), (byte)Mathf.Max(tl.b, 108), 255);
                    tr = new Color32((byte)Mathf.Max(tr.r, 64), (byte)Mathf.Max(tr.g, 74), (byte)Mathf.Max(tr.b, 108), 255);
                    br = new Color32((byte)Mathf.Max(br.r, 64), (byte)Mathf.Max(br.g, 74), (byte)Mathf.Max(br.b, 108), 255);
                }
                else if (style?.trunk != null && style.trunk.width >= localFrameX + 20 && style.trunk.height >= frameY + 20)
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
            // Vanilla Terraria draws 20x20 tree tiles top-aligned at (x*16 - 2, y*16) so 16px-tall bud segments
            // (dy=0..15) fill the tile with zero gap and 20px-tall root/base tiles (dy=0..19) seat cleanly into grass.
            _tileLayer.AddQuad(trunk, x - 2f / 16f, -y - heightPx / 16f, widthPx / 16f, heightPx / 16f, 0f,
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
            _liquidLayer.AnimateWaterSurface(time);
            _liquidFrontLayer.AnimateWaterSurface(time);
        }

        private static Color32 DarknessMask(Color32 light)
        {
            byte lum = Math.Max(light.r, Math.Max(light.g, light.b));
            return new Color32(0, 0, 0, (byte)(255 - lum));
        }

        private static Color32 UnderwaterBackdropMask(Color32 light, float skyBrightness)
        {
            float tileLum = Math.Max(light.r, Math.Max(light.g, light.b)) / 255f;
            float rel = Mathf.Clamp01(tileLum / Mathf.Max(0.18f, skyBrightness));
            // Smoothly darken sky/parallax behind deeper underwater tiles so open water blends naturally into cave walls.
            byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt((1f - rel) * 238f), 0, 238);
            return new Color32(0, 0, 0, alpha);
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
