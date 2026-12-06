using System;
using TerrariaMod.Combat;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public enum WorldBiome
    {
        Forest, Snow, Desert, Jungle, Corrupt, Crimson, Hallow, Mushroom, Ocean, Underworld
    }

    /// <summary>
    /// Vanilla-aligned biome, depth, and utility tile scanner (Terraria.SceneMetrics).
    /// Drives music selection, enemy spawn pools, pylon biome checks, and HUD status.
    /// </summary>
    public class SceneMetrics
    {
        public int EvilTiles { get; private set; }
        public int BloodTiles { get; private set; }
        public int HolyTiles { get; private set; }
        public int JungleTiles { get; private set; }
        public int SnowTiles { get; private set; }
        public int SandTiles { get; private set; }
        public int MushroomTiles { get; private set; }
        public int DungeonTiles { get; private set; }
        public int GraveyardTiles { get; private set; }
        public int ShimmerTiles { get; private set; }

        public bool HasCampfire { get; private set; }
        public bool HasHeartLantern { get; private set; }
        public bool HasStarInABottle { get; private set; }
        public int WaterCandleCount { get; private set; }
        public int PeaceCandleCount { get; private set; }
        public int ActiveTownNpcCount { get; private set; }

        public bool ZoneOverworldHeight { get; private set; }
        public bool ZoneDirtLayerHeight { get; private set; }
        public bool ZoneRockLayerHeight { get; private set; }
        public bool ZoneUnderworldHeight { get; private set; }
        public bool ZoneSkyHeight { get; private set; }

        private bool _isCompactWorld;
        private string _cachedPrimaryBiome;
        private string _cachedLayer;
        private string _cachedLocation = "森林 · 地表";

        public bool ZoneCorrupt => EvilTiles >= (_isCompactWorld ? 100 : 180);
        public bool ZoneCrimson => BloodTiles >= (_isCompactWorld ? 100 : 180);
        public bool ZoneHallow => HolyTiles >= (_isCompactWorld ? 80 : 125);
        public bool ZoneJungle => JungleTiles >= (_isCompactWorld ? 90 : 140);
        public bool ZoneSnow => SnowTiles >= (_isCompactWorld ? 240 : 600);
        public bool ZoneDesert => !ZoneBeach && SandTiles >= (_isCompactWorld ? 240 : 600);
        public bool ZoneGlowshroom => MushroomTiles >= (_isCompactWorld ? 60 : 100);
        public bool ZoneDungeon { get; private set; }
        public bool ZoneGraveyard => GraveyardTiles >= 5;
        public bool ZoneShimmer => ShimmerTiles >= 16;
        public bool ZoneBeach { get; private set; }
        public bool ZoneTown => ActiveTownNpcCount >= 2 && ZoneOverworldHeight;

        private int _desertBackdropWalls;

        internal WorldBiome SurfaceBackdrop => ChooseBackdrop(surface: true);
        internal WorldBiome CaveBackdrop => ChooseBackdrop(surface: false);

        /// <summary>
        /// Resolves vanilla Terraria biome water texture (Liquid_*) and matching waterfall atlas (Waterfall_*).
        /// </summary>
        public void ResolveWaterStyle(bool isBloodMoon, out int liquidTextureId, out int waterfallTextureId)
        {
            if (isBloodMoon) { liquidTextureId = 9; waterfallTextureId = 10; return; }
            if (ZoneCorrupt) { liquidTextureId = 2; waterfallTextureId = 3; return; }
            if (ZoneCrimson) { liquidTextureId = 10; waterfallTextureId = 13; return; }
            if (ZoneHallow) { liquidTextureId = 4; waterfallTextureId = 5; return; }
            if (ZoneJungle) { liquidTextureId = 3; waterfallTextureId = 4; return; }
            if (ZoneSnow) { liquidTextureId = 5; waterfallTextureId = 6; return; }
            if (ZoneBeach) { liquidTextureId = 13; waterfallTextureId = 24; return; }
            if (ZoneDesert)
            {
                if (!ZoneOverworldHeight) { liquidTextureId = 12; waterfallTextureId = 23; return; }
                liquidTextureId = 6; waterfallTextureId = 7; return;
            }
            if (ZoneGlowshroom) { liquidTextureId = 13; waterfallTextureId = 24; return; }
            if (ZoneRockLayerHeight) { liquidTextureId = 8; waterfallTextureId = 9; return; }
            if (ZoneDirtLayerHeight) { liquidTextureId = 7; waterfallTextureId = 8; return; }
            liquidTextureId = 0;
            waterfallTextureId = 0;
        }

        private WorldBiome ChooseBackdrop(bool surface)
        {
            WorldBiome preference = WorldBiome.Forest;
            float strongest = 0f;
            Consider(WorldBiome.Corrupt, EvilTiles, _isCompactWorld ? 100 : 180);
            Consider(WorldBiome.Crimson, BloodTiles, _isCompactWorld ? 100 : 180);
            Consider(WorldBiome.Hallow, HolyTiles, _isCompactWorld ? 80 : 125);
            Consider(WorldBiome.Mushroom, MushroomTiles, _isCompactWorld ? 60 : 100);
            Consider(WorldBiome.Jungle, JungleTiles, _isCompactWorld ? 90 : 140);
            Consider(WorldBiome.Snow, SnowTiles, _isCompactWorld ? 240 : 600);

            if (surface && ZoneBeach)
                return preference == WorldBiome.Forest ? WorldBiome.Ocean : preference;
            if (surface || _desertBackdropWalls >= 8)
                Consider(WorldBiome.Desert, SandTiles, _isCompactWorld ? 240 : 600);
            return preference;

            void Consider(WorldBiome biome, int count, int minimum)
            {
                if (count < minimum) return;
                float strength = count / (float)minimum;
                if (strength <= strongest) return;
                strongest = strength;
                preference = biome;
            }
        }

        internal static int GetUnderworldStart(int height) => height >= 1000
            ? height - 200
            : Math.Max(height - 90, (int)(height * 0.82));

        public void Evaluate(WorldMap world, int centerX, int centerY)
        {
            _isCompactWorld = world != null && world.Width < 3000;
            EvilTiles = 0;
            BloodTiles = 0;
            HolyTiles = 0;
            JungleTiles = 0;
            SnowTiles = 0;
            SandTiles = 0;
            _desertBackdropWalls = 0;
            MushroomTiles = 0;
            DungeonTiles = 0;
            ZoneDungeon = false;
            GraveyardTiles = 0;
            ShimmerTiles = 0;
            HasCampfire = false;
            HasHeartLantern = false;
            HasStarInABottle = false;
            WaterCandleCount = 0;
            PeaceCandleCount = 0;
            ActiveTownNpcCount = 0;

            if (world == null)
            {
                ZoneOverworldHeight = true;
                ZoneDirtLayerHeight = false;
                ZoneRockLayerHeight = false;
                ZoneUnderworldHeight = false;
                ZoneSkyHeight = false;
                ZoneBeach = false;
                return;
            }

            double surface = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;
            double rock = world.RockLayer > surface ? world.RockLayer : world.Height * 0.38;
            int underworldY = GetUnderworldStart(world.Height);
            int skyThreshold = Math.Max(14, (int)(surface * 0.42));

            ZoneSkyHeight = centerY < skyThreshold;
            ZoneUnderworldHeight = centerY >= underworldY;
            ZoneOverworldHeight = !ZoneSkyHeight && centerY <= surface + 16;
            ZoneDirtLayerHeight = !ZoneUnderworldHeight && centerY > surface + 16 && centerY < rock;
            ZoneRockLayerHeight = !ZoneUnderworldHeight && centerY >= rock;

            // Vanilla WorldGen.beachDistance = 380 tiles from world edge.
            int beachMargin = world.Width >= 3000 ? 380 : Math.Max(80, world.Width / 12);
            ZoneBeach = (centerX < beachMargin || centerX >= world.Width - beachMargin) && centerY <= surface + 45;

            int x0 = Math.Max(0, centerX - 60);
            int x1 = Math.Min(world.Width - 1, centerX + 60);
            int y0 = Math.Max(0, centerY - 40);
            int y1 = Math.Min(world.Height - 1, centerY + 40);

            for (int x = x0; x <= x1; x++)
            {
                int col = x * world.Height;
                for (int y = y0; y <= y1; y++)
                {
                    int idx = col + y;
                    if (world.Liquid[idx] > 0 && world.LiquidType[idx] == 3 &&
                        Math.Abs(x - centerX) <= 32 && Math.Abs(y - centerY) <= 24)
                        ShimmerTiles++;

                    ushort wall = world.WallType[idx];
                    if ((wall is WallID.Sandstone or WallID.HardenedSand) &&
                        x >= centerX - 8 && x <= centerX + 8 && y >= centerY - 6 && y <= centerY + 6)
                        _desertBackdropWalls++;

                    if ((world.Flags[idx] & 1) == 0) continue;
                    ushort t = world.TileType[idx];

                    switch (t)
                    {
                        case TileID.CorruptGrass:
                        case TileID.Ebonstone:
                        case TileID.Ebonsand:
                        case TileID.CorruptIce:
                        case TileID.CorruptHardenedSand:
                        case TileID.CorruptSandstone:
                            EvilTiles++;
                            break;
                        case TileID.CrimsonGrass:
                        case TileID.Crimstone:
                        case TileID.Crimsand:
                        case TileID.FleshIce:
                        case TileID.CrimsonHardenedSand:
                        case TileID.CrimsonSandstone:
                            BloodTiles++;
                            break;
                        case TileID.HallowedGrass:
                        case TileID.Pearlstone:
                        case TileID.Pearlsand:
                        case TileID.HallowedIce:
                            HolyTiles++;
                            break;
                        case TileID.JungleGrass:
                        case TileID.LihzahrdBrick:
                            JungleTiles++;
                            break;
                        case TileID.SnowBlock:
                        case TileID.IceBlock:
                            SnowTiles++;
                            break;
                        case TileID.Sand:
                        case TileID.HardenedSand:
                        case TileID.Sandstone:
                            SandTiles++;
                            break;
                        case TileID.MushroomGrass:
                        case TileID.MushroomTrees:
                        case TileID.MushroomPlants:
                        case TileID.MushroomVines:
                            MushroomTiles++;
                            break;
                        case TileID.BlueDungeonBrick:
                        case TileID.GreenDungeonBrick:
                        case TileID.PinkDungeonBrick:
                            DungeonTiles++;
                            break;
                        case TileID.Tombstones:
                            GraveyardTiles++;
                            break;
                        case TileID.Sunflower:
                            EvilTiles = Math.Max(0, EvilTiles - 40);
                            BloodTiles = Math.Max(0, BloodTiles - 40);
                            break;
                        case TileID.Campfire:
                            HasCampfire = true;
                            break;
                        case TileID.HangingLanterns:
                            if (world.FrameX[idx] != 0) break;
                            if (world.FrameY[idx] >= 324 && world.FrameY[idx] < 360) HasHeartLantern = true;
                            else if (world.FrameY[idx] >= 252 && world.FrameY[idx] < 288) HasStarInABottle = true;
                            break;
                        case TileID.WaterCandle:
                            WaterCandleCount++;
                            break;
                        case TileID.PeaceCandle:
                            PeaceCandleCount++;
                            break;
                    }
                }
            }

            ZoneDungeon = DungeonTiles >= (_isCompactWorld ? 100 : 250) && DungeonHabitat.IsUnderground(world, centerX, centerY);

            var npcs = TownNpcEntity.ActiveTownNpcs;
            for (int i = 0; i < npcs.Count; i++)
            {
                var npc = npcs[i];
                if (npc == null || npc.IsDungeonEncounterNpc) continue;
                int ntx = WorldMap.WorldToTileX(npc.transform.position.x);
                int nty = WorldMap.WorldToTileY(npc.transform.position.y);
                if (Math.Abs(ntx - centerX) <= 65 && Math.Abs(nty - centerY) <= 45)
                    ActiveTownNpcCount++;
            }
        }

        public string GetPrimaryBiomeName()
        {
            if (ZoneShimmer) return "微光以太";
            if (ZoneDungeon) return "地牢";
            if (ZoneCorrupt) return "腐化之地";
            if (ZoneCrimson) return "猩红之地";
            if (ZoneHallow) return "神圣之地";
            if (ZoneGlowshroom) return "发光蘑菇地";
            if (ZoneJungle) return "丛林";
            if (ZoneSnow) return "雪原";
            if (ZoneBeach) return "海洋";
            if (ZoneDesert) return "沙漠";
            if (ZoneGraveyard) return "墓地";
            return "森林";
        }

        public string GetLayerName()
        {
            if (ZoneSkyHeight) return "太空";
            if (ZoneUnderworldHeight) return "地狱";
            if (ZoneRockLayerHeight) return "洞穴";
            if (ZoneDirtLayerHeight) return "地下";
            return "地表";
        }

        public string FormatLocation()
        {
            string b = GetPrimaryBiomeName();
            string l = GetLayerName();
            if (!ReferenceEquals(b, _cachedPrimaryBiome) || !ReferenceEquals(l, _cachedLayer))
            {
                _cachedPrimaryBiome = b;
                _cachedLayer = l;
                _cachedLocation = $"{b} · {l}";
            }
            return _cachedLocation;
        }
    }
}
