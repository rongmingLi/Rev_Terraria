using System;
using System.Collections.Generic;

namespace TerrariaMod.World
{
    public enum WorldGenScalingMode
    {
        None = 0,
        WorldArea = 1,
        WorldWidth = 2
    }

    public readonly struct WorldGenRange
    {
        public readonly int Minimum;
        public readonly int Maximum;
        public readonly WorldGenScalingMode ScaleWith;

        public WorldGenRange(int minimum, int maximum, WorldGenScalingMode scaleWith = WorldGenScalingMode.None)
        {
            Minimum = minimum;
            Maximum = maximum;
            ScaleWith = scaleWith;
        }

        // 1:1 WorldGenRange.ScaleValue (0x19b8d40)
        public int ScaleValue(int value, int maxTilesX, int maxTilesY)
        {
            double scale = 1.0;
            if (ScaleWith == WorldGenScalingMode.WorldWidth)
                scale = maxTilesX / 4200.0;
            else if (ScaleWith == WorldGenScalingMode.WorldArea)
                scale = (maxTilesX * (double)maxTilesY) / 5040000.0;

            double scaled = scale * value;
            return double.IsPositiveInfinity(scaled) ? int.MinValue : (int)scaled;
        }

        // 1:1 WorldGenRange.GetRandom (0x19b8e50)
        public int GetRandom(GenerationRandom random, int maxTilesX, int maxTilesY)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            int min = ScaleValue(Minimum, maxTilesX, maxTilesY);
            int max = ScaleValue(Maximum, maxTilesX, maxTilesY);
            return random.Next(min, max + 1);
        }
    }

    public sealed class GenerationBounds
    {
        public int Left { get; private set; }
        public int Top { get; private set; }
        public int Right { get; private set; }
        public int Bottom { get; private set; }
        public int Width => Math.Max(0, Right - Left);
        public int Height => Math.Max(0, Bottom - Top);

        public void SetBounds(int left, int top, int right, int bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public void UpdateBounds(int x, int y)
        {
            if (x < Left) Left = x;
            if (y < Top) Top = y;
            if (x > Right) Right = x;
            if (y > Bottom) Bottom = y;
        }

        public void UpdateBounds(int left, int top, int right, int bottom)
        {
            if (left < Left) Left = left;
            if (top < Top) Top = top;
            if (right > Right) Right = right;
            if (bottom > Bottom) Bottom = bottom;
        }

        public bool Contains(int x, int y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
    }

    public sealed class DungeonGenerationStyleData
    {
        public int Style { get; set; }
        public int UnbreakableWallProgressionTier { get; set; }
        public ushort BrickTileType { get; set; }
        public ushort BrickWallType { get; set; }
        public ushort BrickCrackedTileType { get; set; }
        public ushort WindowGlassWallType { get; set; }
        public ushort WindowClosedGlassWallType { get; set; }
        public ushort WindowEdgeWallType { get; set; }
        public int[] WindowPlatformItemTypes { get; set; } = Array.Empty<int>();
        public ushort PitTrapTileType { get; set; }
        public int LiquidType { get; set; } = -1;
        public int LockedBiomeChestType { get; set; } = -1;
        public int LockedBiomeChestStyle { get; set; } = -1;
        public int BiomeChestItemType { get; set; } = -1;
        public int BiomeChestLootItemType { get; set; } = -1;
        public bool EdgeDither { get; set; }
        public int BiomeRoomType { get; set; } = 6;
    }

    public sealed class PreGenDungeonEntranceSettings
    {
        public int EntranceType { get; set; }
        public DungeonGenerationStyleData StyleData { get; set; }
        public bool BuryEntrance { get; set; }
        public int BuriedEntranceYOffset { get; set; }
        public int BuriedEntranceSandDugoutYOffset { get; set; }
        public int RoughHeight { get; set; }
        public int RandomSeed { get; set; }
    }

    public sealed class DungeonGenVars
    {
        public int DungeonSide { get; internal set; }
        public int DungeonLocation { get; internal set; }
        public int DungeonColor { get; internal set; }
        public ushort BrickTileType { get; internal set; }
        public ushort BrickWallType { get; internal set; }
        public ushort BrickCrackedTileType { get; internal set; }
        public ushort WindowGlassWallType { get; internal set; }
        public ushort WindowClosedGlassWallType { get; internal set; }
        public ushort WindowEdgeWallType { get; internal set; }
        public int[] WindowPlatformItemTypes { get; internal set; } = Array.Empty<int>();
        public GenerationBounds OuterPotentialDungeonBounds { get; } = new GenerationBounds();
        public GenerationBounds InnerPotentialDungeonBounds { get; } = new GenerationBounds();
        public DungeonGenerationStyleData DungeonStyle { get; internal set; }
        public List<DungeonGenerationStyleData> DungeonGenerationStyles { get; } = new List<DungeonGenerationStyleData>();
        public PreGenDungeonEntranceSettings PreGenDungeonEntranceSettings { get; internal set; }
    }

    public readonly struct GenerationArea
    {
        public readonly int X, Y, Width, Height;
        public int Right => X + Width;
        public int Bottom => Y + Height;
        public GenerationArea(int x, int y, int width, int height)
        { X = x; Y = y; Width = width; Height = height; }
        public bool Intersects(GenerationArea other, int padding = 0) =>
            X - padding < other.X + other.Width && X + Width + padding > other.X &&
            Y - padding < other.Y + other.Height && Y + Height + padding > other.Y;
        public bool Contains(int x, int y) =>
            x >= X && x < X + Width && y >= Y && y < Y + Height;
    }

    public sealed class GenerationStructures
    {
        private readonly List<GenerationArea> _areas = new List<GenerationArea>();
        private readonly List<GenerationArea> _structures = new List<GenerationArea>();
        private readonly int _width, _height;
        public IReadOnlyList<GenerationArea> Areas => _areas.AsReadOnly();
        public IReadOnlyList<GenerationArea> StructureAreas => _structures.AsReadOnly();
        public GenerationStructures(int width, int height) { _width = width; _height = height; }
        public bool CanPlace(GenerationArea area, int padding = 0)
        {
            if (padding < 0) throw new ArgumentOutOfRangeException(nameof(padding));
            if (area.Width <= 0 || area.Height <= 0 || area.X < padding || area.Y < padding ||
                area.X + (long)area.Width + padding > _width || area.Y + (long)area.Height + padding > _height) return false;
            foreach (var existing in _areas) if (existing.Intersects(area, padding)) return false;
            return true;
        }
        public bool TryReserve(GenerationArea area, int padding = 0)
        {
            if (!CanPlace(area, padding)) return false;
            _areas.Add(area); return true;
        }
        public void AddStructure(GenerationArea area, int padding = 0)
        {
            _structures.Add(new GenerationArea(area.X - padding, area.Y - padding, area.Width + padding * 2, area.Height + padding * 2));
        }

        public void AddProtectedStructure(int x, int y, int width, int height)
        {
            _structures.Add(new GenerationArea(x, y, width, height));
        }

        public bool IntersectsAnyProtected(int x, int y, int width, int height)
        {
            return IntersectsAnyPotentialDungeonBounds(new GenerationArea(x, y, width, height));
        }

        public bool IntersectsAnyPotentialDungeonBounds(int x, int y, int padding = 0)
        {
            return IntersectsAnyPotentialDungeonBounds(new GenerationArea(x - padding, y - padding, padding * 2 + 1, padding * 2 + 1));
        }

        public bool IntersectsAnyPotentialDungeonBounds(GenerationArea area)
        {
            foreach (var existing in _areas)
            {
                if (existing.Intersects(area, 0))
                    return true;
            }
            foreach (var existing in _structures)
            {
                if (existing.Intersects(area, 0))
                    return true;
            }
            return false;
        }
    }

    public readonly struct FloatingIslandSite
    {
        public readonly int X, Y;
        public readonly bool IsLake;
        public FloatingIslandSite(int x, int y, bool isLake = false) { X = x; Y = y; IsLake = isLake; }
    }

    public sealed class WorldGenerationContext
    {
        public WorldMap World { get; }
        public int Seed { get; }
        internal WorldGenerator.DungeonAccessPath DungeonAccess { get; set; }
        internal HashSet<int> DungeonShelfSupports { get; } = new HashSet<int>();
        internal WorldGenerator.TempleEntrancePlan TempleEntrance { get; set; }
        public GenerationRandom Random { get; internal set; }
        public GenerationTerrain Terrain { get; }
        public int SurfaceBase { get; }
        public int RockBase { get; }
        public int UnderworldY { get; }
        public int UnderworldLayer => World.Height - 200;
        public int OceanWidth { get; }
        public int OceanWaterY => SurfaceBase + 2;

        // GenVars constants from WorldGen.Reset (0x174e01c) and GenVars..cctor (0x19b3b50)
        public const int BeachBordersWidth = 275;
        public const int BeachSandRandomCenter = 320;
        public const int BeachSandRandomWidthRange = 20;
        public const int BeachSandDungeonExtraWidth = 40;
        public const int BeachSandJungleExtraWidth = 20;
        public const int OceanWaterStartRandomMin = 220;
        public const int OceanWaterStartRandomMax = 260;
        public const int OceanWaterForcedJungleLength = 275;
        public const int EvilBiomeBeachAvoidance = 380;
        public const int EvilBiomeAvoidanceMidFixer = 50;
        public const int LakesBeachAvoidance = 340;
        public const int SmallHolesBeachAvoidance = 340;
        public const int SurfaceCavesBeachAvoidance = 340;
        public const int SurfaceCavesBeachAvoidance2 = 340;
        public const int DungeonBeachPadding = 50;

        public int DungeonSide { get; } // -1 = Left, 1 = Right (DungeonSide.cctor 0x19b3148)
        public int JungleSide => -DungeonSide;
        public bool CopperAlt { get; }
        public bool IronAlt { get; }
        public bool SilverAlt { get; }
        public bool GoldAlt { get; }
        public int CopperTile { get; internal set; }
        public int IronTile { get; internal set; }
        public int SilverTile { get; internal set; }
        public int GoldTile { get; internal set; }

        public int WorldId { get; }
        public int MoonType { get; }
        public int JungleHut { get; }
        public int JungleOriginX { get; }
        public int SnowOriginLeft { get; }
        public int SnowOriginRight { get; }
        public int LeftBeachEnd { get; }
        public int RightBeachStart { get; }
        public int DungeonLocation { get; }
        public int[] TreeX { get; } = new int[3];
        public int[] TreeStyle { get; } = new int[4];
        public int[] CaveBackX { get; } = new int[3];
        public int[] CaveBackStyle { get; } = new int[4];
        public int IceBackStyle { get; }
        public int HellBackStyle { get; }
        public int JungleBackStyle { get; }
        public int[] TreeBackgrounds { get; } = new int[4];
        public int CorruptBackground { get; }
        public int JungleBackground { get; }
        public int SnowBackground { get; }
        public int HallowBackground { get; }
        public int CrimsonBackground { get; }
        public int DesertBackground { get; }
        public int OceanBackground { get; }
        public int MushroomBackground { get; }
        public int UnderworldBackground { get; }
        public int[] HellChestItemOrder { get; } = new int[5];

        public double WorldSurfaceLow { get; internal set; }
        public int WorldSurface { get; internal set; }
        public double WorldSurfaceHigh { get; internal set; }
        public double RockLayerLow { get; internal set; }
        public double RockLayer { get; internal set; }
        public double RockLayerHigh { get; internal set; }
        public int WaterLine { get; internal set; }
        public int LavaLine { get; internal set; }
        public int RemixSurfaceLayerLow { get; internal set; }
        public int RemixSurfaceLayerHigh { get; internal set; }
        public int RemixMushroomLayerLow { get; internal set; }
        public int RemixMushroomLayerHigh { get; internal set; }

        public GenerationStructures Structures { get; }
        public List<bool> LiquidSettlementConvergence { get; } = new List<bool>();
        public List<FloatingIslandSite> FloatingIslands { get; } = new List<FloatingIslandSite>();

        // WorldGen.txt typed configuration defaults (Assets/Resources/content/WorldGen.txt)
        public WorldGenRange DunesPassCountRange { get; internal set; } = new WorldGenRange(1, 2, WorldGenScalingMode.WorldWidth);
        public double DunesChanceOfPyramid { get; internal set; } = 0.8;
        public double DunesBiomeHeightScale { get; internal set; } = 1.0;
        public WorldGenRange DunesBiomeSingleWidthRange { get; internal set; } = new WorldGenRange(150, 250, WorldGenScalingMode.None);

        // Batch 2 shared GenVars / WorldGen state (0x1919c08..0x191b6b8, 0x18c4cfc)
        private readonly DungeonGenVars[] _dungeonGenVars = { new DungeonGenVars(), new DungeonGenVars() };
        public bool GeneratingWorld { get; internal set; } = true;
        public int CurrentDungeon { get; internal set; }
        public DungeonGenVars CurrentDungeonGenVars => _dungeonGenVars[CurrentDungeon == 1 ? 1 : 0];
        public int[] PyrX { get; internal set; }
        public int[] PyrY { get; internal set; }
        public int NumPyr { get; internal set; }
        public int[] TunnelX { get; } = new int[50];
        public int NumTunnels { get; internal set; }
        public int MaxTunnels => 50;
        public GenerationArea DesertHiveBounds { get; internal set; }
        public bool MudWall { get; internal set; }

        // Batch 3 shared GenVars / WorldGen state (0x174eb00, 0x191c11c..0x192037c, 0x19b3b50)
        public int[] MCaveX { get; } = new int[30];
        public int[] MCaveY { get; } = new int[30];
        public int NumMCaves { get; internal set; }

        // Batch 4 shared GenVars state (0x19227b4 IceBiome)
        public int SnowTop { get; internal set; }
        public int SnowBottom { get; internal set; }
        public int[] SnowMinX { get; }
        public int[] SnowMaxX { get; }

        // Batch 5 shared GenVars / WorldGen state (0xb47778..0x1928118)
        public int JungleX { get; internal set; }
        public bool SkipDesertTileCheck { get; internal set; }
        public GenerationArea UndergroundDesertLocation { get; internal set; }
        public GenerationArea UndergroundDesertHiveLocation { get; internal set; }
        public int MaxMushroomBiomes { get; internal set; } = 100;
        public int NumMushroomBiomes { get; internal set; }
        public (int X, int Y)[] MushroomBiomesPosition { get; } = new (int, int)[100];
        public int GrassSpread { get; internal set; }
        public bool GrowGrassUnderground { get; internal set; }
        public int TileCounterNum { get; internal set; }
        public int TileCounterMax { get; internal set; } = 500;
        public int[] TileCounterX { get; } = new int[500];
        public int[] TileCounterY { get; } = new int[500];
        public int SmallConsecutivesFound { get; internal set; }
        public int SmallConsecutivesEliminated { get; internal set; }
        private readonly ushort[] _tileSearchUid;
        internal ushort CurrentSearchUid => _currentSearchUid;
        internal ushort LastTileCounterSearch => _lastTileCounterSearch;
        private ushort _currentSearchUid;
        private ushort _lastTileCounterSearch;

        internal ushort GetTileSearchUid(int index) => (ushort)(_tileSearchUid[index] & 0x1FFF);
        internal void SetTileSearchUid(int index, ushort uid) => _tileSearchUid[index] = (ushort)((_tileSearchUid[index] & 0xE000) | (uid & 0x1FFF));
        internal void SetLastTileCounterSearch(ushort uid) => _lastTileCounterSearch = uid;
        internal void StartNewTileSearch()
        {
            _currentSearchUid++;
            if (_currentSearchUid >= 0x2000)
            {
                Array.Clear(_tileSearchUid, 0, _tileSearchUid.Length);
                _currentSearchUid = 1;
            }
        }

        // Secret / special-seed flags (default false on normal seeds; preserves R2 branch structure)
        public bool SkyblockWorldGen { get; internal set; }
        public bool ExtraLiquidSecretSeed { get; internal set; }
        public bool SurfaceIsMushroomsSecretSeed { get; internal set; }
        public bool ErrorWorldSecretSeed { get; internal set; }
        public bool NoSurfaceSecretSeed { get; internal set; }
        public bool SurfaceIsDesertSecretSeed { get; internal set; }
        public bool SurfaceIsInSpaceSecretSeed { get; internal set; }
        public bool ExtraFloatingIslandsSecretSeed { get; internal set; }
        public bool RoundLandmassesSecretSeed { get; internal set; }
        public bool PooEverywhereSecretSeed { get; internal set; }
        public bool DualDungeonsSecretSeed { get; internal set; }
        public bool DrunkWorldGen { get; internal set; }
        public bool RemixWorldGen { get; internal set; }
        public bool GetGoodWorldGen { get; internal set; }
        public bool TenthAnniversaryWorldGen { get; internal set; }
        public bool DontStarveWorldGen { get; internal set; }
        public bool NotTheBeesWorldGen { get; internal set; }

        // Batch 6 shared GenVars / WorldGen state (0x1928b70..0x193b704)
        public int NumIslandHouses { get; internal set; }
        public int SkyLakes { get; internal set; }
        public bool[] SkyLake { get; } = new bool[30];
        public int[] FloatingIslandHouseX { get; } = new int[30];
        public int[] FloatingIslandHouseY { get; } = new int[30];
        public int[] FloatingIslandStyle { get; } = new int[30];
        public int MaxLakes => 30;
        public int NumLakes { get; internal set; }
        public int[] LakeX { get; } = new int[30];
        public int LowestCloud { get; internal set; } = -1;
        public bool FlipInfections { get; internal set; }
        public bool CrimsonLeft { get; internal set; }
        public ushort CrimStone { get; internal set; } = 203;
        public byte CrimStoneWall { get; internal set; } = 83;
        public ushort EbonStone { get; internal set; } = 25;
        public byte EbonStoneWall { get; internal set; } = 3;
        public int HeartCount { get; internal set; }
        public (int X, int Y)[] HeartPos { get; } = new (int, int)[100];
        public bool NoSpiderCavesActuallyNoSpiderCaves { get; internal set; }
        public bool NotTheBeesAndForTheWorthyNoCelebration => NotTheBeesWorldGen && GetGoodWorldGen && !TenthAnniversaryWorldGen;

        // Batch 7 shared GenVars state (0x193c20c..0x1942eb0)
        public int ShellStartXLeft { get; internal set; }
        public int ShellStartYLeft { get; internal set; }
        public int ShellStartXRight { get; internal set; }
        public int ShellStartYRight { get; internal set; }
        public (double X, double Y) ShimmerPosition { get; internal set; }
        public int MaxOceanCaveTreasure => 10;
        public int NumOceanCaveTreasure { get; internal set; }
        public (int X, int Y)[] OceanCaveTreasure { get; } = new (int, int)[10];

        // Batch 8 shared GenVars state (0x19438f0..0x19539f0)
        public bool ExtraLivingTreesSecretSeed { get; internal set; }
        public int[] JChestX { get; } = new int[100];
        public int[] JChestY { get; } = new int[100];
        public int NumJChests { get; internal set; }
        public int MaxOasis => 20;
        public int NumOasis { get; internal set; }
        public (int X, int Y)[] OasisPosition { get; } = new (int, int)[20];
        public int[] OasisWidth { get; } = new int[20];
        public int OasisHeight => 14;
        public int LAltarX { get; internal set; }
        public int LAltarY { get; internal set; }
        public int TLeft { get; internal set; }
        public int TRight { get; internal set; }
        public int TTop { get; internal set; }
        public int TBottom { get; internal set; }
        public int TRooms { get; internal set; }
        public int[] LarvaX { get; } = new int[100];
        public int[] LarvaY { get; } = new int[100];
        public int NumLarva { get; internal set; }

        // Batch 9-11 shared GenVars state
        public int JChestItemCount { get; internal set; }
        public ushort NeonMossType { get; internal set; } = 539;
        public int[] MossType { get; } = new int[3];
        public ushort MossTile { get; internal set; } = 179;
        public ushort MossWall { get; internal set; } = 54;
        public int LogX { get; internal set; } = -1;
        public int LogY { get; internal set; } = -1;
        public bool NoTrapsWorldGen { get; internal set; }

        public WorldGenerationContext(WorldMap world, int seed, WorldEvilOption evil = WorldEvilOption.Random)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Seed = seed;
            Random = new GenerationRandom(seed);
            Terrain = new GenerationTerrain(world.Width);
            Structures = new GenerationStructures(world.Width, world.Height);
            SnowMinX = new int[world.Height];
            SnowMaxX = new int[world.Height];
            _tileSearchUid = new ushort[world.Width * world.Height];
            OceanWidth = Math.Max(70, (int)(world.Width * 0.065));
            SurfaceBase = (int)(world.Height * 0.28);
            RockBase = (int)(world.Height * 0.39);
            UnderworldY = world.Height >= 1000 ? world.Height - 200 : Math.Max(world.Height - 90, (int)(world.Height * 0.82));

            // Exact WorldGen.Reset (0x174e01c) RNG sequence on normal seeds.
            var resetRng = new GenerationRandom(seed);
            int maxTilesX = world.Width;

            // 0x174e9a0: GenVars.jungleHut switch (0x174f900..0x174f9ec)
            switch (resetRng.Next(5))
            {
                case 0: JungleHut = 119; break;
                case 1: JungleHut = 120; break;
                case 2: JungleHut = 158; break;
                case 3: JungleHut = 175; break;
                case 4: JungleHut = 45; break;
            }

            // 0x174ebb8
            _ = resetRng.Next(2) != 0;

            // 0x174ec54: RandomizeWeather (0x172fdc4)
            _ = resetRng.Next(10, 200);
            float windSpeedTarget = 0f;
            while (windSpeedTarget == 0f)
            {
                float mag = (float)resetRng.NextDouble();
                windSpeedTarget = mag * 0.35f * (resetRng.Next(2) * 2 - 1);
            }

            // 0x174f028..0x174f348: hellChestItem shuffle
            var hellItems = new List<int> { 274, 220, 112, 218, 3019 };
            for (int i = 0; i < HellChestItemOrder.Length; i++)
            {
                int pick = resetRng.Next(hellItems.Count);
                HellChestItemOrder[i] = hellItems[pick];
                hellItems.RemoveAt(pick);
            }

            // 0x174f3d0, 0x174f490: slimeRainTime, cloudBGActive
            _ = -resetRng.Next(172800, 259200);
            _ = -resetRng.Next(8640, 86400);

            // 0x174f548..0x174f7e4: copper/iron/silver/gold ore & bar selection
            CopperAlt = resetRng.Next(2) == 0;
            CopperTile = CopperAlt ? 166 : 7;
            IronAlt = resetRng.Next(2) == 0;
            IronTile = IronAlt ? 167 : 6;
            SilverAlt = resetRng.Next(2) == 0;
            SilverTile = SilverAlt ? 168 : 9;
            GoldAlt = resetRng.Next(2) == 0;
            GoldTile = GoldAlt ? 169 : 8;

            // 0x174f878: crimson
            bool randomCrimson = resetRng.Next(2) == 0;
            world.IsCrimson = evil == WorldEvilOption.Crimson || (evil == WorldEvilOption.Random && randomCrimson);

            // 0x174fa64: Main.ActiveWorldFileData.WorldId
            WorldId = resetRng.Next(int.MaxValue);

            // 0x174fa70..0x174faf0: tree/cave/backgrounds/moon
            RandomizeTreeStyle(resetRng, maxTilesX);
            var (iceBg, hellBg, jungleBg) = RandomizeCaveBackgrounds(resetRng, maxTilesX);
            IceBackStyle = iceBg;
            HellBackStyle = hellBg;
            JungleBackStyle = jungleBg;
            (CorruptBackground, JungleBackground, SnowBackground, HallowBackground,
                CrimsonBackground, DesertBackground, OceanBackground, MushroomBackground, UnderworldBackground) =
                RandomizeBackgrounds(resetRng, TreeBackgrounds);
            MoonType = resetRng.Next(9); // RandomizeMoonState(givers: false)

            // 0x174fb80: DungeonSide (-1 Left, 1 Right)
            DungeonSide = resetRng.Next(2) == 0 ? -1 : 1;

            // 0x174fd44: jungleOriginX (0x174fd50: if dungeonSide <= Left, ratio = 1 - ratio)
            double jungleRatio = resetRng.Next(15, 30) * 0.01;
            if (DungeonSide <= -1) jungleRatio = 1.0 - jungleRatio;
            JungleOriginX = (int)(jungleRatio * maxTilesX);

            // 0x174fe54..0x1750110: snow origin center
            int snowCenter = resetRng.Next(maxTilesX);
            if (DungeonSide == 1)
            {
                while (snowCenter < maxTilesX * 0.6 || snowCenter > maxTilesX * 0.75)
                    snowCenter = resetRng.Next(maxTilesX);
            }
            else
            {
                while (snowCenter < maxTilesX * 0.25 || snowCenter > maxTilesX * 0.4)
                    snowCenter = resetRng.Next(maxTilesX);
            }

            // 0x1750248..0x1750494: snowOriginLeft / snowOriginRight
            double worldRatio = maxTilesX / 4200.0;
            int snowLeftShift = resetRng.Next(50, 90);
            int snowLeftMod1 = (int)(worldRatio * resetRng.Next(20, 40));
            int snowLeftMod2 = (int)(worldRatio * resetRng.Next(20, 40));
            int snowRightShift = resetRng.Next(50, 90);
            int snowRightMod1 = (int)(worldRatio * resetRng.Next(20, 40));
            int snowRightMod2 = (int)(worldRatio * resetRng.Next(20, 40));
            SnowOriginLeft = Math.Max(0, snowCenter - snowLeftShift - snowLeftMod1 - snowLeftMod2);
            SnowOriginRight = Math.Min(maxTilesX, snowCenter + snowRightShift + snowRightMod1 + snowRightMod2);

            // 0x1750560 & 0x17506b4: leftBeachEnd & rightBeachStart
            LeftBeachEnd = resetRng.Next(BeachSandRandomCenter - BeachSandRandomWidthRange,
                BeachSandRandomCenter + BeachSandRandomWidthRange);
            LeftBeachEnd += DungeonSide == 1 ? BeachSandDungeonExtraWidth : BeachSandJungleExtraWidth;

            RightBeachStart = maxTilesX - resetRng.Next(BeachSandRandomCenter - BeachSandRandomWidthRange,
                BeachSandRandomCenter + BeachSandRandomWidthRange);
            RightBeachStart -= DungeonSide == -1 ? BeachSandDungeonExtraWidth : BeachSandJungleExtraWidth;

            // 0x1750894 / 0x1750900: dungeonLocation (guarded for synthetic sub-4200 test widths)
            if (DungeonSide > -1)
            {
                int minLoc = (int)(maxTilesX * 0.8);
                int maxLoc = RightBeachStart - DungeonBeachPadding;
                if (maxLoc <= minLoc) maxLoc = minLoc + 1;
                DungeonLocation = resetRng.Next(minLoc, maxLoc);
            }
            else
            {
                int minLoc = LeftBeachEnd + DungeonBeachPadding;
                int maxLoc = (int)(maxTilesX * 0.2);
                if (maxLoc <= minLoc) maxLoc = minLoc + 1;
                DungeonLocation = resetRng.Next(minLoc, maxLoc);
            }

            _dungeonGenVars[0].DungeonSide = DungeonSide;
            _dungeonGenVars[0].DungeonLocation = DungeonLocation;
            _dungeonGenVars[1].DungeonSide = -DungeonSide;
            _dungeonGenVars[1].DungeonLocation = maxTilesX - DungeonLocation;
        }

        private void RandomizeTreeStyle(GenerationRandom rng, int maxTilesX)
        {
            int count;
            if (maxTilesX == 4200)
            {
                TreeX[0] = rng.Next((int)(maxTilesX * 0.5 - maxTilesX * 0.25), (int)(maxTilesX * 0.5 + maxTilesX * 0.25));
                TreeX[1] = maxTilesX;
                TreeX[2] = maxTilesX;
                TreeStyle[0] = rng.Next(6);
                do { TreeStyle[1] = rng.Next(6); } while (TreeStyle[1] == TreeStyle[0]);
                count = 2;
            }
            else if (maxTilesX == 6400)
            {
                TreeX[0] = rng.Next((int)(maxTilesX * 0.334 - maxTilesX * 0.2), (int)(maxTilesX * 0.334 + maxTilesX * 0.2));
                TreeX[1] = rng.Next((int)(maxTilesX * 0.667 - maxTilesX * 0.2), (int)(maxTilesX * 0.667 + maxTilesX * 0.2));
                TreeX[2] = maxTilesX;
                TreeStyle[0] = rng.Next(6);
                do { TreeStyle[1] = rng.Next(6); } while (TreeStyle[1] == TreeStyle[0]);
                do { TreeStyle[2] = rng.Next(6); } while (TreeStyle[2] == TreeStyle[0] || TreeStyle[2] == TreeStyle[1]);
                count = 3;
            }
            else
            {
                TreeX[0] = rng.Next((int)(maxTilesX * 0.25 - maxTilesX * 0.15), (int)(maxTilesX * 0.25 + maxTilesX * 0.15));
                TreeX[1] = rng.Next((int)(maxTilesX * 0.5 - maxTilesX * 0.15), (int)(maxTilesX * 0.5 + maxTilesX * 0.15));
                TreeX[2] = rng.Next((int)(maxTilesX * 0.75 - maxTilesX * 0.15), (int)(maxTilesX * 0.75 + maxTilesX * 0.15));
                TreeStyle[0] = rng.Next(6);
                do { TreeStyle[1] = rng.Next(6); } while (TreeStyle[1] == TreeStyle[0]);
                do { TreeStyle[2] = rng.Next(6); } while (TreeStyle[2] == TreeStyle[0] || TreeStyle[2] == TreeStyle[1]);
                do { TreeStyle[3] = rng.Next(6); } while (TreeStyle[3] == TreeStyle[0] || TreeStyle[3] == TreeStyle[1] || TreeStyle[3] == TreeStyle[2]);
                count = 4;
            }
            for (int i = 0; i < count; i++)
            {
                if (TreeStyle[i] == 0 && rng.Next(3) != 0)
                    TreeStyle[i] = 4;
            }
        }

        private (int iceBg, int hellBg, int jungleBg) RandomizeCaveBackgrounds(GenerationRandom rng, int maxTilesX)
        {
            if (maxTilesX == 4200)
            {
                CaveBackX[0] = rng.Next((int)(maxTilesX * 0.5 - maxTilesX * 0.25), (int)(maxTilesX * 0.5 + maxTilesX * 0.25));
                CaveBackX[1] = maxTilesX;
                CaveBackX[2] = maxTilesX;
                CaveBackStyle[0] = rng.Next(8);
                do { CaveBackStyle[1] = rng.Next(8); } while (CaveBackStyle[1] == CaveBackStyle[0]);
            }
            else if (maxTilesX == 6400)
            {
                CaveBackX[0] = rng.Next((int)(maxTilesX * 0.334 - maxTilesX * 0.2), (int)(maxTilesX * 0.334 + maxTilesX * 0.2));
                CaveBackX[1] = rng.Next((int)(maxTilesX * 0.667 - maxTilesX * 0.2), (int)(maxTilesX * 0.667 + maxTilesX * 0.2));
                CaveBackX[2] = maxTilesX;
                CaveBackStyle[0] = rng.Next(8);
                do { CaveBackStyle[1] = rng.Next(8); } while (CaveBackStyle[1] == CaveBackStyle[0]);
                do { CaveBackStyle[2] = rng.Next(8); } while (CaveBackStyle[2] == CaveBackStyle[0] || CaveBackStyle[2] == CaveBackStyle[1]);
            }
            else
            {
                CaveBackX[0] = rng.Next((int)(maxTilesX * 0.25 - maxTilesX * 0.15), (int)(maxTilesX * 0.25 + maxTilesX * 0.15));
                CaveBackX[1] = rng.Next((int)(maxTilesX * 0.5 - maxTilesX * 0.15), (int)(maxTilesX * 0.5 + maxTilesX * 0.15));
                CaveBackX[2] = rng.Next((int)(maxTilesX * 0.75 - maxTilesX * 0.15), (int)(maxTilesX * 0.75 + maxTilesX * 0.15));
                CaveBackStyle[0] = rng.Next(8);
                do { CaveBackStyle[1] = rng.Next(8); } while (CaveBackStyle[1] == CaveBackStyle[0]);
                do { CaveBackStyle[2] = rng.Next(8); } while (CaveBackStyle[2] == CaveBackStyle[0] || CaveBackStyle[2] == CaveBackStyle[1]);
                do { CaveBackStyle[3] = rng.Next(8); } while (CaveBackStyle[3] == CaveBackStyle[0] || CaveBackStyle[3] == CaveBackStyle[1] || CaveBackStyle[3] == CaveBackStyle[2]);
            }
            return (rng.Next(4), rng.Next(3), rng.Next(2));
        }

        private static (int corrupt, int jungle, int snow, int hallow, int crimson, int desert, int ocean, int mushroom, int underworld)
            RandomizeBackgrounds(GenerationRandom rng, int[] treeBgs)
        {
            treeBgs[0] = RollRandomForestBGStyle(rng);
            do { treeBgs[1] = RollRandomForestBGStyle(rng); } while (treeBgs[1] == treeBgs[0]);
            do { treeBgs[2] = RollRandomForestBGStyle(rng); } while (treeBgs[2] == treeBgs[0] || treeBgs[2] == treeBgs[1]);
            do { treeBgs[3] = RollRandomForestBGStyle(rng); } while (treeBgs[3] == treeBgs[0] || treeBgs[3] == treeBgs[1] || treeBgs[3] == treeBgs[2]);

            int corruptBg = rng.Next(6);
            if (corruptBg == 5) corruptBg = rng.Next(2) != 0 ? 52 : 51;
            int jungleBg = rng.Next(7);
            int snowBg = rng.Next(9);
            if (snowBg == 2 && rng.Next(2) == 0)
                snowBg = rng.Next(2) != 0 ? 22 : 21;
            else if (snowBg == 3 && rng.Next(2) == 0)
                snowBg = rng.Next(2) != 0 ? 32 : 31;
            else if (snowBg == 4 && rng.Next(2) == 0)
                snowBg = rng.Next(2) != 0 ? 42 : 41;

            int hallowBg = rng.Next(6);
            int crimsonBg = rng.Next(7);
            int desertBg = rng.Next(6);
            if (desertBg == 5) desertBg = 51 + (rng.Next(5) / 2); // 0x1730aa8: asr #1 + 0x33 (div by 2 toward zero; non-negative)
            int oceanBg = rng.Next(8);
            int mushroomBg = rng.Next(5);
            int underworldBg = rng.Next(3);
            return (corruptBg, jungleBg, snowBg, hallowBg, crimsonBg, desertBg, oceanBg, mushroomBg, underworldBg);
        }

        private static int RollRandomForestBGStyle(GenerationRandom rng)
        {
            int style = rng.Next(14);
            if ((style == 1 || style == 2) && rng.Next(2) == 0)
                style = rng.Next(14);
            if (style == 0)
                style = rng.Next(14);
            if (style == 7)
                return rng.Next(4) != 0 ? 7 : rng.Next(71, 74);
            if (style == 5)
                return rng.Next(2) == 0 ? 51 : 5;
            if (style == 3)
                return rng.Next(3) == 0 ? 31 : 3;
            return style;
        }
    }
}
