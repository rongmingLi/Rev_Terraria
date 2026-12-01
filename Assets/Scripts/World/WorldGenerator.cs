using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public enum WorldSizePreset
    {
        Small4200 = 1,   // 4200 x 1200 (vanilla Small)
        Medium6400 = 2,  // 6400 x 1800 (vanilla Medium)
        Large8400 = 3    // 8400 x 2400 (vanilla Large)
    }

    public enum WorldEvilOption
    {
        Random = 0,
        Corruption = 1,
        Crimson = 2
    }

    public struct WorldGenConfig
    {
        public string WorldName;
        public string SeedText;
        public WorldSizePreset Size;
        public int GameMode; // 0=Classic, 1=Expert, 2=Master, 3=Journey
        public WorldEvilOption Evil;

        public static WorldGenConfig DefaultSmall => new WorldGenConfig
        {
            WorldName = "New Terraria",
            SeedText = "",
            Size = WorldSizePreset.Small4200,
            GameMode = 0,
            Evil = WorldEvilOption.Random
        };

        public void GetDimensions(out int width, out int height)
        {
            switch (Size)
            {
                case WorldSizePreset.Medium6400: width = 6400; height = 1800; break;
                case WorldSizePreset.Large8400: width = 8400; height = 2400; break;
                case WorldSizePreset.Small4200:
                default: width = 4200; height = 1200; break;
            }
        }
    }

    /// <summary>Ordered generation stages. Unrecovered algorithms remain explicitly marked in GenerationReport.</summary>
    public static partial class WorldGenerator
    {
        public static WorldMap Generate(WorldGenConfig cfg, Action<string, float> onProgress = null)
        {
            if (!Enum.IsDefined(typeof(WorldSizePreset), cfg.Size)) throw new ArgumentOutOfRangeException(nameof(cfg.Size));
            if (!Enum.IsDefined(typeof(WorldEvilOption), cfg.Evil)) throw new ArgumentOutOfRangeException(nameof(cfg.Evil));
            if (cfg.GameMode < 0 || cfg.GameMode > 3) throw new ArgumentOutOfRangeException(nameof(cfg.GameMode));
            cfg.GetDimensions(out int width, out int height);
            string seedText = string.IsNullOrWhiteSpace(cfg.SeedText)
                ? (BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0) & int.MaxValue).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : StripVanillaSeedPrefix(cfg.SeedText.Trim());
            int seed = GenerationSeed.Translate(seedText);
            byte[] identity = Guid.NewGuid().ToByteArray();
            var world = new WorldMap(width, height)
            {
                FormatVersion = 230,
                WorldGeneratorVersion = 2, // Project pipeline revision, not a claim of native .wld version parity.
                WorldName = string.IsNullOrWhiteSpace(cfg.WorldName) ? "New World" : cfg.WorldName.Trim(),
                SeedText = seedText, UniqueId = identity,
                WorldId = (BitConverter.ToInt32(identity, 0) & int.MaxValue) | 1,
                GameMode = cfg.GameMode, Time = 13500, DayTime = true
            };
            var context = new WorldGenerationContext(world, seed, cfg.Evil);
            ApplySecretSeedFlags(context, world, seedText);
            world.SurfaceLayer = context.SurfaceBase + 8;
            world.RockLayer = context.RockBase;
            world.SpawnX = width / 2;
            var passes = WorldGenerationCatalog.Create(
                skyblock: context.SkyblockWorldGen,
                dualDungeons: context.DualDungeonsSecretSeed,
                resolve: ResolvePass);
            world.GenerationReport = WorldGenerationPipeline.Run(context, passes, onProgress);
            return world;
        }

        private static string StripVanillaSeedPrefix(string raw)
        {
            // Vanilla WorldFileData.ProcessSeed: "size.mode.evil.seed" -> extract seed payload
            string[] parts = raw.Split('.');
            if (parts.Length >= 4 &&
                int.TryParse(parts[0], out int s) && s >= 1 && s <= 3 &&
                int.TryParse(parts[1], out int m) && m >= 1 && m <= 4 &&
                int.TryParse(parts[2], out int e) && e >= 1 && e <= 2)
            {
                return string.Join(".", parts, 3, parts.Length - 3).Trim();
            }
            return raw;
        }

        private static void ApplySecretSeedFlags(WorldGenerationContext context, WorldMap world, string seedText)
        {
            string norm = (seedText ?? "").Trim().ToLowerInvariant();
            if (norm == "05162020" || norm == "5162020")
                context.DrunkWorldGen = true;
            else if (norm == "not the bees" || norm == "not the bees!")
                context.NotTheBeesWorldGen = true;
            else if (norm == "for the worthy")
                context.GetGoodWorldGen = true;
            else if (norm == "celebrationmk10" || norm == "05162011" || norm == "5162011")
                context.TenthAnniversaryWorldGen = true;
            else if (norm == "the constant" || norm == "constant" || norm == "eye4aneye" || norm == "eyeforaneye")
                context.DontStarveWorldGen = true;
            else if (norm == "no traps")
                context.NoTrapsWorldGen = true;
            else if (norm == "don't dig up" || norm == "dont dig up" || norm == "dontdigup")
                context.RemixWorldGen = true;
            else if (norm == "get fixed boi" || norm == "getfixedboi")
            {
                context.DrunkWorldGen = true;
                context.NotTheBeesWorldGen = true;
                context.GetGoodWorldGen = true;
                context.TenthAnniversaryWorldGen = true;
                context.DontStarveWorldGen = true;
                context.NoTrapsWorldGen = true;
                context.RemixWorldGen = true;
                world.ZenithWorld = true;
            }
            else if (norm == "skyblock")
                context.SkyblockWorldGen = true;

            world.DrunkWorld = context.DrunkWorldGen;
            world.ForTheWorthyWorld = context.GetGoodWorldGen;
            world.NotTheBeesWorld = context.NotTheBeesWorldGen;
            world.TenthAnniversaryWorld = context.TenthAnniversaryWorldGen;
            world.DontStarveWorld = context.DontStarveWorldGen;
            world.RemixWorld = context.RemixWorldGen;
            world.NoTrapsWorld = context.NoTrapsWorldGen;
        }

        private static Action<WorldGenerationContext> ResolvePass(string id)
        {
            switch (id)
            {
                case "Terrain": return c => PassTerrain(c);
                case "DunesAndPyramidLocations": return PassDunesAndPyramidLocations;
                case "OceanSand": return PassOceanSand;
                case "SandPatches": return PassSandPatches;
                case "Tunnels": return PassTunnels;
                case "MountainCaves": return PassMountainCaves;
                case "DirtWallBackgrounds": return PassDirtWallBackgrounds;
                case "RocksInDirt": return PassRocksInDirt;
                case "DirtInRocks": return PassDirtInRocks;
                case "Clay": return PassClay;
                case "SmallHoles": return PassSmallHoles;
                case "DirtLayerCaves": return PassDirtLayerCaves;
                case "RockLayerCaves": return PassRockLayerCaves;
                case "SurfaceCaves": return PassSurfaceCaves;
                case "WavyCaves": return PassWavyCaves;
                case "IceBiome": return PassIceBiome;
                case "Grass": return PassGrass;
                case "Jungle": return PassJungle;
                case "MudCavesToJungleGrass": return PassMudCavesToJungleGrass;
                case "DesertBiome": return PassDesertBiome;
                case "GlowingMushroomPatches": return PassGlowingMushroomPatches;
                case "Marble": return PassMarble;
                case "Granite": return PassGranite;
                case "FloatingIslands": return PassFloatingIslands;
                case "DirtToMud": return PassDirtToMud;
                case "Silt": return PassSilt;
                case "OresAndShinies": return PassOresAndShinies;
                case "Webs": return PassWebs;
                case "Underworld": return PassUnderworld;
                case "CorruptionAndCrimson": return PassCorruptionAndCrimson;
                case "Lakes": return PassLakes;
                case "StoneToIceAndSiltPlusMudIntoSlush": return PassStoneToIceAndSiltPlusMudIntoSlush;
                case "DualDungeonsDitherSnake": return PassDualDungeonsDitherSnake;
                case "Dungeon": return PassDungeon;
                case "MountainCaveOpenings": return PassMountainCaveOpenings;
                case "BeachesAndOceanCleanup": return PassBeachesAndOceanCleanup;
                case "Gems": return PassGems;
                case "GravitatingSandCleanup": return PassGravitatingSandCleanup;
                case "OceanCaves": return PassOceanCaves;
                case "Shimmer": return PassShimmer;
                case "DirtWallCleanup": return PassDirtWallCleanup;
                case "Pyramids": return PassPyramids;
                case "DirtRockWallRunner": return PassDirtRockWallRunner;
                case "LivingTrees": return PassLivingTrees;
                case "LivingTreeWalls": return PassLivingTreeWalls;
                case "DemonAndCrimsonAltars": return PassDemonAndCrimsonAltars;
                case "SurfaceWaterInJungle": return PassSurfaceWaterInJungle;
                case "LihzahrdTemple": return PassLihzahrdTemple;
                case "Beehives": return PassBeehives;
                case "JungleShrines": return PassJungleShrines;
                case "SettleLiquids": return PassSettleLiquids;
                case "RemoveSurfaceWaterAboveSand": return PassRemoveSurfaceWaterAboveSand;
                case "Oasis": return PassOasis;
                case "ShellPilesMarblePilesAndSpikePits": return PassShellPilesMarblePilesAndSpikePits;
                case "SmoothWorld": return PassSmoothWorld;
                case "Waterfalls": return PassWaterfalls;
                case "FragileIceOverIceBiomeWater": return PassFragileIceOverIceBiomeWater;
                case "CaveWallVariety": return PassCaveWallVariety;
                case "LifeCrystals": return PassLifeCrystals;
                case "Statues": return PassStatues;
                case "UndergroundHousesAndBuriedChests": return PassUndergroundHousesAndBuriedChests;
                case "SurfaceChests": return PassSurfaceChests;
                case "ChestsInJungleShrines": return PassChestsInJungleShrines;
                case "UnderwaterChests": return PassUnderwaterChests;
                case "SpiderCaves": return PassSpiderCaves;
                case "GemCaves": return PassGemCaves;
                case "MossAndMossCaves": return PassMossAndMossCaves;
                case "LihzahrdTemplePart2": return PassLihzahrdTemplePart2;
                case "CaveWallsInEnclosedSpaces": return PassCaveWallsInEnclosedSpaces;
                case "UndergroundJungleTrees": return PassUndergroundJungleTrees;
                case "FloatingIslandHouses": return PassFloatingIslandHouses;
                case "QuickCleanup": return PassQuickCleanup;
                case "PotsGraveyardsAndBoulderPiles": return PassPotsGraveyardsAndBoulderPiles;
                case "Hellforges": return PassHellforges;
                case "SpreadingGrassOnSurfaceSunflowersEvilsOnSurfaceAndLavaCleanup": return PassSpreadingGrassOnSurfaceSunflowersEvilsOnSurfaceAndLavaCleanup;
                case "SurfaceOreAndStone": return PassSurfaceOreAndStone;
                case "FallenLogsAndWaterFeatures": return PassFallenLogsAndWaterFeatures;
                case "Traps": return PassTraps;
                case "Piles": return PassPiles;
                case "SpawnPoint": return PassSpawnPoint;
                case "SurfaceDirtWallsToGrassWalls": return PassSurfaceDirtWallsToGrassWalls;
                case "SpawnStarterNPCs": return PassSpawnStarterNPCs;
                case "SunflowersPart2": return PassSunflowersPart2;
                case "Trees": return PassTrees;
                case "AlchemyHerbs": return PassAlchemyHerbs;
                case "DyePlants": return PassDyePlants;
                case "WebsInSpiderCavesAndHoneyPlusSpeleothemsInBeehives": return PassWebsInSpiderCavesAndHoneyPlusSpeleothemsInBeehives;
                case "GrassPlantsEvilPlantsAndPumpkinsOnSurface": return PassGrassPlantsEvilPlantsAndPumpkinsOnSurface;
                case "GlowingMushroomPlantsUndergroundAndJunglePlants": return PassGlowingMushroomPlantsUndergroundAndJunglePlants;
                case "JunglePlantsPart2": return PassJunglePlantsPart2;
                case "Vines": return PassVines;
                case "Flowers": return PassFlowers;
                case "Mushrooms": return PassMushrooms;
                case "ExposedGemsInIceBiome": return PassExposedGemsInIceBiome;
                case "ExposedGemsUnderground": return PassExposedGemsUnderground;
                case "LongMoss": return PassLongMoss;
                case "DirtWallsIntoMudWallsInJungleAndJungleMinMax": return PassDirtWallsIntoMudWallsInJungleAndJungleMinMax;
                case "BeeLarvaInBeehives": return PassBeeLarvaInBeehives;
                case "SettleLiquidsPart2AndNotTheBees": return PassSettleLiquidsPart2AndNotTheBees;
                case "CactusPalmTreesAndCoral": return PassCactusPalmTreesAndCoral;
                case "TileCleanup": return PassTileCleanup;
                case "LihzahrdAltar": return PassLihzahrdAltar;
                case "MicroBiomes": return PassMicroBiomes;
                case "LilypadsCattailsBambooAndSeaweed": return PassLilypadsCattailsBambooAndSeaweed;
                case "SpeleothemsAndGemTrees": return PassSpeleothemsAndGemTrees;
                case "BrokenTrapCleanup": return PassBrokenTrapCleanup;
                case "FinalCleanup": return PassFinalCleanup;
                default: return null; // Recorded as NotImplemented, never reported as a successful pass.
            }
        }

        private static void FinalizeWorld(WorldGenerationContext context)
        {
            var world = context.World;
            if (!IsSafeSpawn(world, world.SpawnX, world.SpawnY)) ClearSpawnArea(world);
            ValidateGeneratedChests(world);
            FinishNaturalBiomeTerrain(context);
            FrameAllTiles(world);
            // Preserve the exact 1:1 SurfaceLayer and RockLayer computed by PassTerrain (001).
            if (context.WorldSurface > 0)
                world.SurfaceLayer = context.WorldSurface;
            if (context.RockLayer > 0)
                world.RockLayer = context.RockLayer;
        }
    }
}
