using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Fishing
{
    /// <summary>
    /// 1:1 Vanilla Terraria.DataStructures.PlayerFishingConditions (24B value type).
    /// </summary>
    public struct PlayerFishingConditions
    {
        public int PolePower;
        public int PoleItemType;
        public int BaitPower;
        public int BaitItemType;
        public float LevelMultipliers;
        public int FinalFishingLevel;
    }

    /// <summary>
    /// 1:1 Vanilla Terraria.DataStructures.FishingAttempt (92B value type).
    /// </summary>
    public struct FishingAttempt
    {
        public PlayerFishingConditions playerFishingConditions;
        public int X;
        public int Y;
        public int bobberType;
        public bool common;
        public bool uncommon;
        public bool rare;
        public bool veryrare;
        public bool legendary;
        public bool crate;
        public bool junk;
        public bool inLava;
        public bool inHoney;
        public int waterTilesCount;
        public int waterNeededToFish;
        public float waterQuality;
        public int chumsInWater;
        public int fishingLevel;
        public bool CanFishInLava;
        public float atmo;
        public int questFish;
        public int heightLevel;
        public int rolledItemDrop;
        public int rolledEnemySpawn;
    }

    /// <summary>
    /// Pond scan result produced by two-phase horizontal surface + column vertical downward scan.
    /// </summary>
    public struct PondScanResult
    {
        public int MinX;
        public int MaxX;
        public int NumWaters;
        public bool Lava;
        public bool Honey;
        public bool Shimmer;
        public int ChumCount;
        public float Atmo;
        public int WaterNeededToFish;
        public float WaterQuality;
        public bool NotEnoughWater;
    }

    /// <summary>
    /// 1:1 Vanilla Terraria.GameContent.FishDropRules.FishingContext.
    /// Reused to avoid heap allocations during FishingCheck.
    /// </summary>
    public class FishingContext
    {
        public System.Random Random = new System.Random();
        public FishingAttempt Fisher;
        public PlayerController2D Player;
        public WorldMap World;
        public SceneMetrics Metrics;

        public bool RolledCorruption;
        public bool RolledCrimson;
        public bool RolledHallow;
        public bool RolledJungle;
        public bool RolledSnow;
        public bool RolledDesert;
        public bool RolledInfectedDesert;
        public bool RolledRemixOcean;
        public bool ZoneDungeon;
        public bool ZoneGlowshroom;
        public bool HardMode;
        public bool DownedBoss3;
        public bool IsBloodMoon;
        public bool RemixWorld;
    }

    /// <summary>
    /// Core fishing mechanics: two-phase pond scanning (with overhang/solid column truncation),
    /// environmental power multipliers, drop rarity rolling, Blood Moon/Duke Fishron enemy spawns,
    /// line breakage, and bait consumption formulas.
    /// </summary>
    public static class FishingSystem
    {
        public const int MinWaterTilesToFish = 75;
        public const int BaseFullPondWaterTiles = 300;
        public const int OceanWaterThreshold = 1000;

        // Active chum buckets thrown in water (tile coordinates + remaining catches)
        private struct ChumEntry
        {
            public int TileX;
            public int TileY;
            public int CatchCount;
            public float ExpireTime;
        }

        private static readonly List<ChumEntry> ActiveChums = new List<ChumEntry>(16);
        private static readonly System.Random SharedRng = new System.Random();
        public static readonly FishingContext SharedContext = new FishingContext();
        public static readonly SceneMetrics SharedMetrics = new SceneMetrics();

        // Global progression flags for fishing rules
        public static bool UnlockedSlimeRedSpawn;
        public static bool DownedBoss3 = true;
        public static bool HardMode;
        public static bool CombatBookUsed;
        public static int CurrentAnglerQuestFish = -1;
        public static bool AnglerQuestFinished;

        private static readonly Dictionary<int, int> PolePowers = new Dictionary<int, int>
        {
            { 2289, 15 }, // WoodFishingPole
            { 2291, 20 }, // ReinforcedFishingPole
            { 2293, 22 }, // FisherofSouls
            { 2421, 25 }, // Fleshcatcher
            { 4442, 30 }, // ScarabFishingRod
            { 4325, 25 }, // BloodFishingRod (Chum Caster)
            { 2292, 30 }, // FiberglassFishingPole
            { 2295, 35 }, // MechanicsRod
            { 2296, 40 }, // SittingDucksFishingRod
            { 2422, 45 }, // HotlineFishingHook
            { 2294, 50 }, // GoldenFishingRod
        };

        private static readonly Dictionary<int, int> PoleBobberProjectiles = new Dictionary<int, int>
        {
            { 2289, 360 }, // BobberWooden
            { 2291, 361 }, // BobberReinforced
            { 2292, 362 }, // BobberFiberglass
            { 2293, 363 }, // BobberFisherOfSouls
            { 2294, 364 }, // BobberGolden
            { 2295, 365 }, // BobberMechanics
            { 2296, 366 }, // BobbersittingDuck
            { 2421, 381 }, // BobberFleshcatcher
            { 2422, 382 }, // BobberHotline
            { 4325, 760 }, // BobberBloody
            { 4442, 775 }, // BobberScarab
        };

        private static readonly Dictionary<int, int> BaitPowers = new Dictionary<int, int>
        {
            { 1994, 5 },  // MonarchButterfly
            { 1998, 10 }, // SulphurButterfly
            { 2000, 15 }, // ZebraSwallowtailButterfly
            { 1997, 20 }, // UlyssesButterfly
            { 2001, 25 }, // JuliaButterfly
            { 1996, 30 }, // RedAdmiralButterfly
            { 1995, 35 }, // PurpleEmperorButterfly
            { 1999, 50 }, // TreeNymphButterfly
            { 2891, 50 }, // GoldButterfly
            { 1992, 20 }, // Firefly
            { 2004, 35 }, // LightningBug
            { 2002, 25 }, // Worm
            { 3191, 35 }, // EnchantedNightcrawler
            { 2895, 50 }, // GoldWorm
            { 2740, 10 }, // Grasshopper
            { 2893, 50 }, // GoldGrasshopper
            { 2006, 10 }, // Snail
            { 2007, 15 }, // GlowingSnail
            { 2157, 10 }, // Scorpion
            { 2156, 15 }, // BlackScorpion
            { 2436, 20 }, // BlueJellyfish
            { 2437, 20 }, // GreenJellyfish
            { 2438, 20 }, // PinkJellyfish
            { 3192, 15 }, // Grubby
            { 3193, 25 }, // Sluggy
            { 3194, 40 }, // Buggy
            { 4334, 20 }, // BlackDragonfly
            { 4335, 20 }, // BlueDragonfly
            { 4336, 20 }, // GreenDragonfly
            { 4337, 20 }, // OrangeDragonfly
            { 4338, 20 }, // RedDragonfly
            { 4339, 20 }, // YellowDragonfly
            { 4340, 50 }, // GoldDragonfly
            { 4361, 17 }, // LadyBug
            { 4362, 50 }, // GoldLadyBug
            { 4363, 22 }, // Maggot
            { 4845, 20 }, // HellButterfly
            { 4847, 25 }, // Lavafly
            { 4849, 35 }, // MagmaSnail
            { 2674, 15 }, // ApprenticeBait
            { 2675, 30 }, // JourneymanBait
            { 2676, 50 }, // MasterBait
            { 2673, 666 }, // TruffleWorm
        };

        public static int GetPolePower(int itemId) =>
            PolePowers.TryGetValue(itemId, out int p) ? p : 0;

        public static int GetPoleBobberProjectile(int itemId, ItemDefinition def = null)
        {
            if (PoleBobberProjectiles.TryGetValue(itemId, out int projId))
                return projId;
            if (def != null && def.shoot > 0)
                return def.shoot;
            return 360;
        }

        public static int GetBaitPower(int itemId) =>
            BaitPowers.TryGetValue(itemId, out int b) ? b : 0;

        public static bool CanPoleFishInLava(int poleItemType) => poleItemType == 2422; // HotlineFishingHook

        public static bool IsLavaBait(int baitItemType) =>
            baitItemType == 4845 || baitItemType == 4847 || baitItemType == 4849;

        public static void RegisterChumBucketAt(int tileX, int tileY)
        {
            PruneExpiredChums();
            ActiveChums.Add(new ChumEntry
            {
                TileX = tileX,
                TileY = tileY,
                CatchCount = 0,
                ExpireTime = Time.time + 300f
            });
        }

        public static int GetChumsInLocation(int tileX, int tileY)
        {
            int count = 0;
            float now = Time.time;
            for (int i = ActiveChums.Count - 1; i >= 0; i--)
            {
                var c = ActiveChums[i];
                if (now >= c.ExpireTime || c.CatchCount >= 10)
                {
                    ActiveChums.RemoveAt(i);
                    continue;
                }
                if (c.TileX == tileX && c.TileY == tileY)
                    count++;
            }
            return count;
        }

        public static void ReduceRemainingChumsInPool(WorldMap world, int startX, int startY)
        {
            if (world == null || ActiveChums.Count == 0) return;
            GetFishingPondWidth(world, startX, startY, out int minX, out int maxX);
            for (int idx = ActiveChums.Count - 1; idx >= 0; idx--)
            {
                var c = ActiveChums[idx];
                if (c.TileX >= minX && c.TileX <= maxX && c.TileY >= startY)
                {
                    c.CatchCount++;
                    if (c.CatchCount >= 10)
                        ActiveChums.RemoveAt(idx);
                    else
                        ActiveChums[idx] = c;
                    break;
                }
            }
        }

        private static void PruneExpiredChums()
        {
            float now = Time.time;
            for (int i = ActiveChums.Count - 1; i >= 0; i--)
            {
                if (now >= ActiveChums[i].ExpireTime || ActiveChums[i].CatchCount >= 10)
                    ActiveChums.RemoveAt(i);
            }
        }

        /// <summary>
        /// Phase 1 (`Projectile.GetFishingPondWidth`, RVA 0x1513FB4):
        /// Expands horizontally along liquid surface row `startY`, stopping immediately at `liquid == 0`
        /// or `TileRules.IsSolid(world, x, startY)`, bounded by `[10, world.Width - 10]`.
        /// </summary>
        public static void GetFishingPondWidth(WorldMap world, int startX, int startY, out int minX, out int maxX)
        {
            minX = startX;
            maxX = startX;
            if (world == null || !world.InBounds(startX, startY))
                return;

            int leftBound = Math.Min(10, world.Width - 1);
            int rightBound = Math.Max(leftBound, world.Width - 10);

            while (minX > leftBound &&
                   world.InBounds(minX, startY) &&
                   world.Liquid[world.Index(minX, startY)] > 0 &&
                   !TileRules.IsSolid(world, minX, startY))
            {
                minX--;
            }

            while (maxX < rightBound &&
                   world.InBounds(maxX, startY) &&
                   world.Liquid[world.Index(maxX, startY)] > 0 &&
                   !TileRules.IsSolid(world, maxX, startY))
            {
                maxX++;
            }
        }

        /// <summary>
        /// Phase 2 (`Projectile.GetFishingPondState`, RVA 0x15154B0):
        /// Scans vertically downward from `j = startY` for each column `i in [minX..maxX]`,
        /// truncating the column immediately upon encountering a solid block or `liquid == 0`.
        /// Applies 1.5x honey scaling and space altitude (`atmo`) scaling.
        /// </summary>
        public static void GetFishingPondState(
            WorldMap world,
            int minX,
            int maxX,
            int startY,
            out bool lava,
            out bool honey,
            out bool shimmer,
            out int numWaters,
            out int chumCount)
        {
            lava = false;
            honey = false;
            shimmer = false;
            numWaters = 0;
            chumCount = 0;
            if (world == null) return;

            int maxTileY = Math.Max(1, world.Height - 10);
            for (int i = minX; i <= maxX; i++)
            {
                if (i < 0 || i >= world.Width) continue;

                // Walk upward to find the liquid surface of column i and check for solid overhang/lid capping directly above it.
                // Platforms (solidTop, !solid) and high cavern ceilings (air at topY - 1) remain fishable.
                int topY = startY;
                while (topY > 1 && world.Liquid[world.Index(i, topY - 1)] > 0 && !TileRules.IsSolid(world, i, topY - 1))
                    topY--;
                if (topY > 0 && TileRules.IsSolid(world, i, topY - 1))
                    continue;

                int j = startY;
                while (j >= 0 && j < maxTileY)
                {
                    int idx = world.Index(i, j);
                    if (world.Liquid[idx] == 0 || TileRules.IsSolid(world, i, j))
                        break;

                    numWaters++;
                    byte liqType = world.LiquidType[idx];
                    if (liqType == 1) lava = true;
                    else if (liqType == 2) honey = true;
                    else if (liqType == 3) shimmer = true;

                    if (ActiveChums.Count > 0)
                        chumCount += GetChumsInLocation(i, j);
                    j++;
                }
            }

            if (honey)
                numWaters = (int)(numWaters * 1.5f);
        }

        /// <summary>
        /// Full two-phase pond scan + surface normalization + overhang lid truncation + sky atmosphere scaling.
        /// </summary>
        public static PondScanResult ScanFishingPond(WorldMap world, int startX, int startY)
        {
            var res = new PondScanResult
            {
                MinX = startX,
                MaxX = startX,
                Atmo = 1f,
                WaterNeededToFish = BaseFullPondWaterTiles,
                WaterQuality = 1f,
                NotEnoughWater = true
            };
            if (world == null || !world.InBounds(startX, startY))
                return res;

            // Normalize startY up to the actual liquid surface row at startX so casts slightly below surface cannot bypass a surface lid
            int surfaceY = startY;
            while (surfaceY > 10 && world.Liquid[world.Index(startX, surfaceY - 1)] > 0 && !TileRules.IsSolid(world, startX, surfaceY - 1))
                surfaceY--;

            GetFishingPondWidth(world, startX, surfaceY, out res.MinX, out res.MaxX);
            GetFishingPondState(world, res.MinX, res.MaxX, surfaceY,
                out res.Lava, out res.Honey, out res.Shimmer, out res.NumWaters, out res.ChumCount);

            float worldScale = (world.Width / 4200f) * (world.Width / 4200f);
            float surface = world.SurfaceLayer > 10 ? (float)world.SurfaceLayer : world.Height * 0.28f;
            float denom = Mathf.Max(1f, surface / 6f);
            float rawAtmo = (surfaceY - (60f + 10f * worldScale)) / denom;
            res.Atmo = Mathf.Clamp(rawAtmo, 0.25f, 1.0f);
            res.WaterNeededToFish = Mathf.Clamp((int)(BaseFullPondWaterTiles * res.Atmo), MinWaterTilesToFish, BaseFullPondWaterTiles);

            if (res.NumWaters < MinWaterTilesToFish)
            {
                res.NotEnoughWater = true;
                res.WaterQuality = res.WaterNeededToFish > 0 ? res.NumWaters / (float)res.WaterNeededToFish : 0f;
                return res;
            }

            res.NotEnoughWater = false;
            res.WaterQuality = res.NumWaters < res.WaterNeededToFish
                ? (res.NumWaters / (float)res.WaterNeededToFish)
                : 1.0f;
            return res;
        }

        /// <summary>
        /// 1:1 Vanilla `Player.Fishing_GetPowerMultiplier` (RVA 0x13DC764):
        /// Rain x1.2, Cloud x1.1, Dawn/Dusk x1.3, Noon x0.8, Midnight x0.8,
        /// 8-phase Moon (1.1 / 1.05 / 1.0 / 0.95 / 0.9), Blood Moon x1.1.
        /// </summary>
        private static bool TryGetWorldEventManager(out WorldEventManager ev)
        {
            ev = WorldEventManager.Instance;
            return !ReferenceEquals(ev, null) && ev != null;
        }

        private static bool IsBloodMoonFlagActive()
        {
            return (TryGetWorldEventManager(out var ev) && ev.IsBloodMoon)
                || WorldLighting.IsBloodMoonActive
                || SharedContext.IsBloodMoon;
        }

        public static float GetPowerMultiplier(WorldMap world, int moonPhaseOverride = -1, float cloudAlphaOverride = -1f)
        {
            float mult = 1.0f;
            bool hasEv = TryGetWorldEventManager(out var ev);
            bool isRaining = hasEv && ev.IsRaining;
            bool isBloodMoon = IsBloodMoonFlagActive() && (world == null || !world.DayTime);
            float cloudAlpha = cloudAlphaOverride >= 0f
                ? cloudAlphaOverride
                : (hasEv ? ev.RainStrength : 0f);

            if (isRaining)
                mult *= 1.2f;
            if (cloudAlpha > 0.0f)
                mult *= 1.1f;

            if (world != null)
            {
                if (world.DayTime)
                {
                    if (world.Time < 5400.0 || world.Time > 48600.0)
                        mult *= 1.3f; // Dawn (4:30-6:00 AM) or Dusk (6:00-7:30 PM)
                    else if (world.Time > 16200.0 && world.Time < 37800.0)
                        mult *= 0.8f; // Noon penalty (9:00 AM - 3:00 PM)
                }
                else
                {
                    if (world.Time > 6480.0 && world.Time < 25920.0)
                        mult *= 0.8f; // Midnight penalty (9:18 PM - 2:42 AM)
                }
            }

            int moonPhase = moonPhaseOverride >= 0
                ? (moonPhaseOverride & 7)
                : GetMoonPhase(world);
            switch (moonPhase)
            {
                case 0:
                    mult *= 1.1f;
                    break;
                case 1:
                case 7:
                    mult *= 1.05f;
                    break;
                case 2:
                case 6:
                    mult *= 1.0f;
                    break;
                case 3:
                case 5:
                    mult *= 0.95f;
                    break;
                case 4:
                    mult *= 0.9f;
                    break;
            }

            if (isBloodMoon)
                mult *= 1.1f;

            return mult;
        }

        public static int GetMoonPhase(WorldMap world)
        {
            if (world == null) return 0;
            return Math.Abs(world.WorldId + (int)(world.Time / 10800.0)) & 7;
        }

        /// <summary>
        /// 1:1 Vanilla `Projectile.FishingCheck_RollDropLevels` (RVA 0x15158D4) + junk check:
        /// Rolls junk (when waterTilesCount &lt; waterNeededToFish), crate (10% base / 25% cratePotion),
        /// and legendary / veryrare / rare / uncommon / common booleans.
        /// </summary>
        public static void RollDropLevels(ref FishingAttempt fisher, bool cratePotion, System.Random rng = null)
        {
            var r = rng ?? SharedRng;
            int lvl = Math.Max(1, fisher.fishingLevel);

            fisher.junk = r.Next(50) > lvl &&
                          r.Next(50) > lvl &&
                          fisher.waterTilesCount < fisher.waterNeededToFish;

            fisher.crate = r.Next(100) < (cratePotion ? 25 : 10);
            fisher.common = r.Next(Math.Max(2, 150 / lvl)) == 0;
            fisher.uncommon = r.Next(Math.Max(3, 300 / lvl)) == 0;
            fisher.rare = r.Next(Math.Max(4, 1050 / lvl)) == 0;
            fisher.veryrare = r.Next(Math.Max(5, 2250 / lvl)) == 0;
            fisher.legendary = r.Next(Math.Max(6, 4500 / lvl)) == 0;
        }

        private static readonly int[] BloodMoonPreHardmodePool = { NPCID.ZombieMerman, NPCID.EyeballFlyingFish };
        private static readonly int[] BloodMoonHardmodePool = { NPCID.GoblinShark, NPCID.BloodEelHead, NPCID.ZombieMerman, NPCID.EyeballFlyingFish };

        public static bool IsBloodMoonFishingEnemy(int npcId)
        {
            return npcId == NPCID.ZombieMerman ||
                   npcId == NPCID.EyeballFlyingFish ||
                   npcId == NPCID.GoblinShark ||
                   npcId == NPCID.BloodEelHead ||
                   npcId == NPCID.BloodNautilus ||
                   npcId == NPCID.TownSlimeRed;
        }

        /// <summary>
        /// 1:1 Vanilla `Projectile.FishingCheck_RollEnemySpawns` (RVA 0x151610C) + Truffle Worm Ocean Duke Fishron check.
        /// </summary>
        public static void RollEnemySpawns(
            ref FishingAttempt fisher,
            WorldMap world,
            int poleItemType,
            System.Random rng = null,
            bool? isBloodMoonOverride = null)
        {
            var r = rng ?? SharedRng;
            fisher.rolledEnemySpawn = 0;
            if (world == null) return;

            // 1. Truffle Worm (2673) Ocean special check -> Duke Fishron (370)
            if (fisher.playerFishingConditions.BaitItemType == 2673)
            {
                int oceanMargin = world.Width >= 1000 ? 380 : Math.Max(80, world.Width / 12);
                bool inOceanX = fisher.X < oceanMargin || fisher.X > world.Width - oceanMargin;
                if (!fisher.inLava && !fisher.inHoney && inOceanX && fisher.waterTilesCount > OceanWaterThreshold &&
                    !IsNpcAlive(NPCID.DukeFishron))
                {
                    fisher.rolledEnemySpawn = NPCID.DukeFishron; // 370
                }
                return;
            }

            // 2. Blood Moon Night enemy fishing (checks WorldEventManager, WorldLighting, SharedContext, or explicit override)
            bool isBloodMoon = isBloodMoonOverride ?? IsBloodMoonFlagActive();
            if (fisher.inLava || fisher.inHoney || !isBloodMoon || world.DayTime)
                return;

            int catchDenom = poleItemType == 4325 ? 3 : 6; // Chum Caster (4325): 1/3, normal pole: 1/6
            if (r.Next(catchDenom) != 0)
                return;

            if (!UnlockedSlimeRedSpawn && r.Next(5) == 0)
            {
                fisher.rolledEnemySpawn = NPCID.TownSlimeRed; // 682 (Surly Slime)
                return;
            }

            if (HardMode)
            {
                // Hardmode pool: GoblinShark (620), BloodEelHead (621), ZombieMerman (586), EyeballFlyingFish (587)
                // Plus 1/10 override for Dreadnautilus (618)
                int picked = BloodMoonHardmodePool[r.Next(BloodMoonHardmodePool.Length)];
                if (r.Next(10) == 0)
                    picked = NPCID.BloodNautilus; // 618
                fisher.rolledEnemySpawn = picked;
            }
            else
            {
                // Pre-Hardmode pool: ZombieMerman (586) or EyeballFlyingFish (587)
                fisher.rolledEnemySpawn = BloodMoonPreHardmodePool[r.Next(BloodMoonPreHardmodePool.Length)];
            }
        }

        /// <summary>
        /// 1:1 Vanilla line breakage check (`RVA 0x1404DB4`): 1/7 chance without High Test Fishing Line.
        /// </summary>
        public static bool ShouldBreakLine(bool accFishingLine, System.Random rng = null)
        {
            if (accFishingLine) return false;
            var r = rng ?? SharedRng;
            return r.Next(7) == 0;
        }

        /// <summary>
        /// 1:1 Vanilla bait consumption check (`Player.ItemCheck_CheckFishingBobber_ConsumeBait`, RVA 0x14047BC):
        /// - Junk (`caughtItemRare &lt; 0 &amp;&amp; !spawnedEnemy`): never consumes bait;
        /// - Truffle Worm (`2673`): always consumes bait;
        /// - Gold Worm (`2895` or `3194` per contract): fixed 1/20 (5%);
        /// - Normal bait: `1 / (Mathf.Max(1, baitPower / 6 + 1) + (accTackleBox ? 1 : 0))`.
        /// </summary>
        public static bool ShouldConsumeBait(
            int baitPower,
            int baitItemType,
            int caughtItemRare,
            bool spawnedEnemy,
            bool accTackleBox,
            System.Random rng = null)
        {
            if (caughtItemRare < 0 && !spawnedEnemy)
                return false;
            if (baitItemType == 2673) // TruffleWorm
                return true;

            var r = rng ?? SharedRng;
            if (baitItemType == 2895 || baitItemType == 3194) // GoldWorm / contract 3194
                return r.Next(20) == 0;

            int denom = Mathf.Max(1, baitPower / 6 + 1) + (accTackleBox ? 1 : 0);
            return r.Next(denom) == 0;
        }

        public static int ComputeDepthHeightLevel(WorldMap world, int tileY, bool remixWorld = false, System.Random rng = null)
        {
            if (world == null) return 1;
            double surface = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;
            double rock = world.RockLayer > surface ? world.RockLayer : world.Height * 0.38;
            int underworldY = world.Height >= 600 ? world.Height - 300 : Math.Max(world.Height - 90, (int)(world.Height * 0.82));

            if (!remixWorld)
            {
                if (tileY < surface * 0.5) return 0; // Sky
                if (tileY < surface) return 1;       // Surface
                if (tileY < rock) return 2;          // Underground
                if (tileY < underworldY) return 3;   // Cavern
                return 4;                            // Underworld
            }
            else
            {
                var r = rng ?? SharedRng;
                if (tileY < surface * 0.5) return 0;
                if (tileY < surface) return 1;
                if (tileY < rock) return 3;
                if (tileY < underworldY) return r.Next(2) == 0 ? 1 : 2;
                return 4;
            }
        }

        public static void PrepareFishingContext(
            FishingContext ctx,
            WorldMap world,
            PlayerController2D player,
            ref FishingAttempt fisher)
        {
            if (ctx == null) return;
            ctx.World = world;
            ctx.Player = player;
            ctx.Fisher = fisher;
            ctx.HardMode = HardMode;
            ctx.DownedBoss3 = DownedBoss3;
            bool bloodActive = IsBloodMoonFlagActive();
            ctx.IsBloodMoon = bloodActive && (world == null || !world.DayTime);

            SharedMetrics.Evaluate(world, fisher.X, fisher.Y);
            ctx.Metrics = SharedMetrics;

            ctx.RolledCorruption = SharedMetrics.ZoneCorrupt;
            ctx.RolledCrimson = SharedMetrics.ZoneCrimson;
            ctx.RolledHallow = SharedMetrics.ZoneHallow;
            ctx.RolledJungle = SharedMetrics.ZoneJungle;
            ctx.RolledSnow = SharedMetrics.ZoneSnow;
            ctx.RolledDesert = SharedMetrics.ZoneDesert;
            ctx.ZoneDungeon = SharedMetrics.ZoneDungeon;
            ctx.ZoneGlowshroom = SharedMetrics.ZoneGlowshroom;
            ctx.RolledInfectedDesert = false;
            ctx.RolledRemixOcean = false;

            if (ctx.RolledCorruption && ctx.RolledCrimson)
            {
                if (ctx.Random.Next(2) == 0) ctx.RolledCrimson = false;
                else ctx.RolledCorruption = false;
            }
            if (ctx.RolledSnow && ctx.RolledJungle && ctx.Random.Next(2) == 0)
                ctx.RolledSnow = false;
            if (ctx.ZoneDungeon && ctx.DownedBoss3)
                ctx.RolledDesert = false;
            if (ctx.RolledDesert && ctx.Random.Next(2) == 0)
                ctx.RolledInfectedDesert = true;
            if (ctx.RemixWorld && fisher.heightLevel == 1 && world != null && fisher.Y >= world.RockLayer && ctx.Random.Next(3) == 0)
                ctx.RolledRemixOcean = true;
        }

        private static bool IsNpcAlive(int npcId)
        {
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e != null && e.IsAlive && e.NpcId == npcId)
                    return true;
            }
            return false;
        }
    }
}
