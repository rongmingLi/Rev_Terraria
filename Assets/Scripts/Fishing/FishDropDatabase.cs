using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.Fishing
{
    public enum FishDropRarity
    {
        Any = 0,
        Common = 1,
        Uncommon = 2,
        Rare = 3,
        VeryRare = 4,
        Legendary = 5,
        BombRarity = 6,      // !legendary && !veryrare && uncommon
        UncommonOrCommon = 7 // uncommon || common
    }

    /// <summary>
    /// Declarative fishing drop rule with support for `AddStopper` (empty PossibleItems list)
    /// matching vanilla `Terraria.GameContent.FishDropRules.FishDropRule`.
    /// </summary>
    public class FishDropRule
    {
        public int[] PossibleItems;
        public int ChanceNumerator = 1;
        public int ChanceDenominator = 1;
        public FishDropRarity Rarity = FishDropRarity.Any;
        public Func<FishingContext, bool> Condition;

        public bool IsStopper => PossibleItems == null || PossibleItems.Length == 0;

        public bool MeetsRarity(ref FishingAttempt f)
        {
            switch (Rarity)
            {
                case FishDropRarity.Any: return true;
                case FishDropRarity.Common: return f.common;
                case FishDropRarity.Uncommon: return f.uncommon;
                case FishDropRarity.Rare: return f.rare;
                case FishDropRarity.VeryRare: return f.veryrare;
                case FishDropRarity.Legendary: return f.legendary;
                case FishDropRarity.BombRarity: return !f.legendary && !f.veryrare && f.uncommon;
                case FishDropRarity.UncommonOrCommon: return f.uncommon || f.common;
                default: return false;
            }
        }
    }

    /// <summary>
    /// 1:1 Vanilla `GameContentFishDropPopulator` (RVA 0xABEDDC) with 18-tier priority rule chain
    /// and `Stopper` short-circuiting.
    /// </summary>
    public static class FishDropDatabase
    {
        private static readonly List<FishDropRule> Rules = new List<FishDropRule>(160);
        private static bool _initialized;

        public static IReadOnlyList<FishDropRule> AllRules
        {
            get
            {
                EnsureInitialized();
                return Rules;
            }
        }

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            Rules.Clear();
            Populate();
        }

        /// <summary>
        /// Evaluates the 18-level priority rule list (`FishDropRuleList.TryGetItemDropType`, RVA 0xABBC18).
        /// Returns 0 if a Stopper blocks evaluation or no rule matches.
        /// </summary>
        public static int TryGetItemDropType(FishingContext ctx)
        {
            if (ctx == null) return 0;
            EnsureInitialized();

            var rng = ctx.Random ?? new System.Random();
            for (int i = 0; i < Rules.Count; i++)
            {
                var rule = Rules[i];
                if (rule.Condition != null && !rule.Condition(ctx))
                    continue;
                if (!rule.MeetsRarity(ref ctx.Fisher))
                    continue;
                int denom = Math.Max(1, rule.ChanceDenominator);
                int numer = Math.Max(1, rule.ChanceNumerator);
                if (rng.Next(denom) >= numer)
                    continue;

                if (rule.IsStopper)
                    return 0;

                if (rule.PossibleItems.Length == 1)
                    return rule.PossibleItems[0];
                return rule.PossibleItems[rng.Next(rule.PossibleItems.Length)];
            }
            return 0;
        }

        private static void Add(
            FishDropRarity rarity,
            int numer,
            int denom,
            Func<FishingContext, bool> cond,
            params int[] items)
        {
            Rules.Add(new FishDropRule
            {
                Rarity = rarity,
                ChanceNumerator = numer,
                ChanceDenominator = denom,
                Condition = cond,
                PossibleItems = items
            });
        }

        private static void AddQuest(
            int questItemId,
            Func<FishingContext, bool> extraCond = null,
            FishDropRarity rarity = FishDropRarity.Uncommon)
        {
            Add(rarity, 1, 1, ctx =>
                ctx.Fisher.questFish == questItemId &&
                (extraCond == null || extraCond(ctx)),
                questItemId);
        }

        private static void AddStopper(Func<FishingContext, bool> cond)
        {
            Rules.Add(new FishDropRule
            {
                Rarity = FishDropRarity.Any,
                ChanceNumerator = 1,
                ChanceDenominator = 1,
                Condition = cond,
                PossibleItems = Array.Empty<int>()
            });
        }

        private static bool IsHeight1Or2(FishingContext c) => c.Fisher.heightLevel == 1 || c.Fisher.heightLevel == 2;
        private static bool IsUndergroundOrDeeper(FishingContext c) => c.Fisher.heightLevel >= 2;
        private static bool IsCavernOrDeeper(FishingContext c) => c.Fisher.heightLevel >= 3;
        private static bool IsOriginalOcean(FishingContext c)
        {
            if (c.World == null) return false;
            int margin = c.World.Width >= 1000 ? 380 : Math.Max(80, c.World.Width / 12);
            return c.Fisher.heightLevel <= 1 &&
                   (c.Fisher.X < margin || c.Fisher.X > c.World.Width - margin) &&
                   c.Fisher.waterTilesCount > FishingSystem.OceanWaterThreshold;
        }
        private static bool IsOcean(FishingContext c) => IsOriginalOcean(c) || c.RolledRemixOcean;

        private static void Populate()
        {
            // =========================================================================
            // Tier 1: AnyEnemies Stopper (rolledEnemySpawn > 0 blocks all item drops)
            // =========================================================================
            AddStopper(c => c.Fisher.rolledEnemySpawn > 0);

            // =========================================================================
            // Tier 2: LavaDrops (RVA 0xABEE78) + InLava Stopper
            // =========================================================================
            Func<FishingContext, bool> canLava = c => c.Fisher.inLava && c.Fisher.CanFishInLava;
            Add(FishDropRarity.Any, 1, 6, c => canLava(c) && c.Fisher.crate && c.HardMode, 4878);  // LavaCrateHard (Hellstone Crate)
            Add(FishDropRarity.Any, 1, 6, c => canLava(c) && c.Fisher.crate && !c.HardMode, 4877); // LavaCrate (Obsidian Crate)
            Add(FishDropRarity.Legendary, 1, 3, c => canLava(c) && c.HardMode, 4819, 4820, 4872, 2331); // DemonConch, BottomlessLavaBucket, LavaAbsorbantSponge, ObsidianSwordfish
            Add(FishDropRarity.Legendary, 1, 3, c => canLava(c) && !c.HardMode, 4819, 4820, 4872);
            Add(FishDropRarity.VeryRare, 1, 1, canLava, 2312); // FlarefinKoi
            Add(FishDropRarity.Rare, 1, 1, canLava, 2315);     // Obsidifish
            AddStopper(c => c.Fisher.inLava);

            // =========================================================================
            // Tier 3: HoneyDrops (RVA 0xABF154) + InHoney Stopper
            // =========================================================================
            Func<FishingContext, bool> inHoney = c => c.Fisher.inHoney;
            Add(FishDropRarity.Rare, 1, 1, inHoney, 2314);     // Honeyfin
            Add(FishDropRarity.Uncommon, 1, 2, inHoney, 2314); // Honeyfin (50% on uncommon)
            AddQuest(2451, inHoney);                           // BumblebeeTuna
            AddStopper(inHoney);

            // =========================================================================
            // Tier 4: JunkDrops (RVA 0xABF2E8) + Junk Stopper
            // =========================================================================
            Func<FishingContext, bool> isJunk = c => c.Fisher.junk;
            Add(FishDropRarity.Any, 1, 8, isJunk, 5275);                   // JojaCola
            Add(FishDropRarity.Any, 1, 1, isJunk, 2337, 2338, 2339);       // OldShoe, FishingSeaweed, TinCan
            AddStopper(isJunk);

            // =========================================================================
            // Tier 5: CrateDrops (RVA 0xABF474) + Crate Stopper
            // Biome crate priority: Dungeon -> Ocean -> Corrupt -> Crimson -> Hallow ->
            // Jungle -> Snow -> Desert -> FloatingIsland -> Golden -> Iron -> Wooden
            // =========================================================================
            Func<FishingContext, bool> isCrate = c => c.Fisher.crate;
            // Dungeon Crate (3205 / 3984)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.ZoneDungeon && c.DownedBoss3 && c.HardMode, 3984);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.ZoneDungeon && c.DownedBoss3 && !c.HardMode, 3205);
            // Seaside / Ocean Crate (5002 / 5003)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && IsOriginalOcean(c) && c.HardMode, 5003);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && IsOriginalOcean(c) && !c.HardMode, 5002);
            // Corrupt Crate (3203 / 3982)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledCorruption && c.HardMode, 3982);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledCorruption && !c.HardMode, 3203);
            // Crimson Crate (3204 / 3983)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledCrimson && c.HardMode, 3983);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledCrimson && !c.HardMode, 3204);
            // Hallowed Crate (3207 / 3986)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledHallow && c.HardMode, 3986);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledHallow && !c.HardMode, 3207);
            // Jungle Crate (3208 / 3987)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledJungle && c.HardMode, 3987);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledJungle && !c.HardMode, 3208);
            // Frozen / Boreal Crate (4405 / 4406)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledSnow && c.HardMode, 4406);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledSnow && !c.HardMode, 4405);
            // Oasis / Mirage Crate (4407 / 4408)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledDesert && c.HardMode, 4408);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledDesert && !c.HardMode, 4407);
            // Sky / Azure Crate (3206 / 3985)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.Fisher.heightLevel == 0 && c.HardMode, 3985);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.Fisher.heightLevel == 0 && !c.HardMode, 3206);
            // Remix Ocean Crate (5002 / 5003)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledRemixOcean && c.HardMode, 5003);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.RolledRemixOcean && !c.HardMode, 5002);
            // Golden / Titanium Crate (2336 / 3981)
            Add(FishDropRarity.Legendary, 1, 1, c => isCrate(c) && c.HardMode, 3981);
            Add(FishDropRarity.Legendary, 1, 1, c => isCrate(c) && !c.HardMode, 2336);
            Add(FishDropRarity.VeryRare, 1, 1, c => isCrate(c) && c.HardMode, 3981);
            Add(FishDropRarity.VeryRare, 1, 1, c => isCrate(c) && !c.HardMode, 2336);
            // Iron / Mythril Crate (2335 / 3980)
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && c.HardMode, 3980);
            Add(FishDropRarity.Rare, 1, 1, c => isCrate(c) && !c.HardMode, 2335);
            Add(FishDropRarity.Uncommon, 1, 1, c => isCrate(c) && c.HardMode, 3980);
            Add(FishDropRarity.Uncommon, 1, 1, c => isCrate(c) && !c.HardMode, 2335);
            // Wooden / Pearlwood Crate (2334 / 3979)
            Add(FishDropRarity.Any, 1, 1, c => isCrate(c) && c.HardMode, 3979);
            Add(FishDropRarity.Any, 1, 1, isCrate, 2334);
            AddStopper(isCrate);

            // =========================================================================
            // Tier 6: RareDrops (RVA 0xABFBE4) - Global accessories, pets & Bomb Fish
            // =========================================================================
            Add(FishDropRarity.Legendary, 1, 2, c => c.IsBloodMoon && !FishingSystem.CombatBookUsed, 4382); // AdvancedCombatTechniques
            Add(FishDropRarity.Legendary, 1, 2, c => c.IsBloodMoon, 5240);                                  // DreadoftheRedSea
            Add(FishDropRarity.Legendary, 1, 5, null, 2423);                                                // FrogLeg
            Add(FishDropRarity.Legendary, 1, 5, null, 3225);                                                // BalloonPufferfish
            Add(FishDropRarity.Legendary, 1, 10, null, 2420);                                               // ZephyrFish
            Add(FishDropRarity.BombRarity, 1, 5, null, 3196);                                               // BombFish

            // =========================================================================
            // Tier 7: RemixDrops (RVA 0xABFEC8) - Remix seed quest fish overrides
            // =========================================================================
            Func<FishingContext, bool> isRemix = c => c.RemixWorld;
            AddQuest(2461, isRemix); // Harpyfish
            AddQuest(2453, isRemix); // CloudFish
            AddQuest(2473, isRemix); // Wyverntail
            AddQuest(2477, isRemix); // FallenStarfish
            AddQuest(2458, isRemix); // Fishotron
            AddQuest(2459, isRemix); // GuideVoodooFish
            AddQuest(2479, isRemix); // Hungerfish
            AddQuest(2483, isRemix); // MirageFish
            AddQuest(2486, isRemix); // Pixiefish
            AddQuest(2470, isRemix); // UnicornFish

            // =========================================================================
            // Tier 8: DungeonDrops (RVA 0xAC02F4)
            // =========================================================================
            Func<FishingContext, bool> inDungeon = c => c.ZoneDungeon && c.DownedBoss3;
            Add(FishDropRarity.VeryRare, 1, 12, inDungeon, 3000); // AlchemyTable
            Add(FishDropRarity.VeryRare, 1, 12, inDungeon, 2999); // BewitchingTable

            // =========================================================================
            // Tier 9: CorruptionDrops (RVA 0xAC0424)
            // =========================================================================
            Func<FishingContext, bool> inCorrupt = c => c.RolledCorruption;
            Add(FishDropRarity.Legendary, 2, 3, c => inCorrupt(c) && c.HardMode && c.RolledSnow && c.Fisher.heightLevel == 3, 2429); // ScalyTruffle
            Add(FishDropRarity.Legendary, 1, 2, c => inCorrupt(c) && c.HardMode, 3210); // Toxikarp
            Add(FishDropRarity.Rare, 1, 1, inCorrupt, 2330);                            // PurpleClubberfish
            AddQuest(2454, inCorrupt);                                                  // Cursedfish
            AddQuest(2457, inCorrupt);                                                  // EaterofPlankton
            AddQuest(2478, inCorrupt);                                                  // InfectedScabbardfish
            Add(FishDropRarity.Uncommon, 1, 1, inCorrupt, 2318);                        // Ebonkoi

            // =========================================================================
            // Tier 10: CrimsonDrops (RVA 0xAC0778)
            // =========================================================================
            Func<FishingContext, bool> inCrimson = c => c.RolledCrimson;
            Add(FishDropRarity.Legendary, 2, 3, c => inCrimson(c) && c.HardMode && c.RolledSnow && c.Fisher.heightLevel == 3, 2429); // ScalyTruffle
            Add(FishDropRarity.Legendary, 1, 2, c => inCrimson(c) && c.HardMode, 3211); // Bladetongue
            AddQuest(2477, inCrimson);                                                  // BloodyManowar
            AddQuest(2463, inCrimson);                                                  // Ichorfish
            Add(FishDropRarity.Uncommon, 1, 1, inCrimson, 2319);                        // Hemopiranha
            Add(FishDropRarity.Common, 1, 1, inCrimson, 2305);                          // CrimsonTigerfish

            // =========================================================================
            // Tier 11: HallowedDrops (RVA 0xAC0A78)
            // =========================================================================
            Func<FishingContext, bool> inHallowDesert = c => c.RolledHallow && c.RolledInfectedDesert;
            Add(FishDropRarity.Legendary, 1, 3, inHallowDesert, 5490);                  // ThisIsCanonNow
            AddQuest(4393, inHallowDesert);                                             // ScarabFish
            AddQuest(4394, inHallowDesert);                                             // ScorpioFish
            Add(FishDropRarity.Uncommon, 1, 1, inHallowDesert, 4410);                   // Oyster
            Add(FishDropRarity.Any, 1, 3, inHallowDesert, 4402);                        // RockLobster
            Add(FishDropRarity.Any, 1, 1, inHallowDesert, 4401);                        // Flounder

            Func<FishingContext, bool> inHallow = c => c.RolledHallow;
            Add(FishDropRarity.Legendary, 2, 3, c => inHallow(c) && c.HardMode && c.RolledSnow && c.Fisher.heightLevel == 3, 2429); // ScalyTruffle
            Add(FishDropRarity.Legendary, 1, 2, c => inHallow(c) && c.HardMode, 3209);  // CrystalSerpent
            Add(FishDropRarity.Legendary, 2, 3, c => inHallow(c) && c.HardMode, 5274);  // LadyOfTheLake
            Add(FishDropRarity.VeryRare, 1, 1, c => inHallow(c) && IsUndergroundOrDeeper(c), 2317); // ChaosFish
            Add(FishDropRarity.Rare, 1, 1, inHallow, 2310);                             // Prismite
            AddQuest(2465, c => inHallow(c) && IsUndergroundOrDeeper(c));               // MirageFish
            AddQuest(2468, inHallow);                                                   // Pixiefish
            AddQuest(2471, inHallow);                                                   // UnicornFish
            Add(FishDropRarity.Uncommon, 1, 1, inHallow, 2307);                         // PrincessFish

            // =========================================================================
            // Tier 12: GlowingMushroomsDrops (RVA 0xAC10F4)
            // =========================================================================
            AddQuest(2475, c => c.ZoneGlowshroom); // AmanitaFungifin

            // =========================================================================
            // Tier 13: SnowDrops (RVA 0xAC11C4)
            // =========================================================================
            Func<FishingContext, bool> inSnow = c => c.RolledSnow;
            AddQuest(2467, c => inSnow(c) && IsUndergroundOrDeeper(c)); // Pengfish
            AddQuest(2470, c => inSnow(c) && IsHeight1Or2(c));          // TundraTrout
            AddQuest(2484, c => inSnow(c) && IsUndergroundOrDeeper(c)); // Fishron
            AddQuest(2466, c => inSnow(c) && IsUndergroundOrDeeper(c)); // MutantFlinxfin
            Add(FishDropRarity.Common, 1, 12, inSnow, 3197);            // FrostDaggerfish
            Add(FishDropRarity.Uncommon, 1, 6, inSnow, 3197);           // FrostDaggerfish
            Add(FishDropRarity.Uncommon, 1, 1, inSnow, 2306);           // FrostMinnow
            Add(FishDropRarity.Common, 1, 1, inSnow, 2299);             // AtlanticCod
            Add(FishDropRarity.Any, 1, 3, c => inSnow(c) && IsUndergroundOrDeeper(c), 2309); // SpecularFish

            // =========================================================================
            // Tier 14: JungleDrops (RVA 0xAC15DC)
            // =========================================================================
            Func<FishingContext, bool> inJungle = c => c.RolledJungle;
            Add(FishDropRarity.Legendary, 2, 3, inJungle, 5634);                        // Jungle painting (1.4.5)
            Add(FishDropRarity.Legendary, 1, 2, c => inJungle(c) && c.HardMode, 5463);  // BarnacleStaff
            AddQuest(2452, c => inJungle(c) && c.Fisher.heightLevel == 1);              // Catfish
            AddQuest(2483, c => inJungle(c) && c.Fisher.heightLevel == 1);              // Derpfish
            AddQuest(2488, c => inJungle(c) && c.Fisher.heightLevel == 1);              // TropicalBarracuda
            AddQuest(2464, c => inJungle(c) && IsUndergroundOrDeeper(c));               // Mudfish
            Add(FishDropRarity.Uncommon, 1, 1, c => inJungle(c) && IsUndergroundOrDeeper(c), 2311); // VariegatedLardfish
            Add(FishDropRarity.Uncommon, 1, 1, inJungle, 2313);                         // DoubleCod
            Add(FishDropRarity.Common, 1, 1, inJungle, 2302);                           // NeonTetra

            // =========================================================================
            // Tier 15: OceanDrops (RVA 0xAC1A18) + Ocean Stopper
            // =========================================================================
            Add(FishDropRarity.VeryRare, 1, 2, IsOcean, 2341); // ReaverShark
            Add(FishDropRarity.VeryRare, 1, 1, IsOcean, 2342); // SawtoothShark
            Add(FishDropRarity.Rare, 1, 5, IsOcean, 2438);     // PinkJellyfish
            Add(FishDropRarity.Rare, 1, 3, IsOcean, 2332);     // Swordfish
            AddQuest(2450, IsOcean);                           // CapnTunabeard
            AddQuest(2456, IsOcean);                           // Clownfish
            Add(FishDropRarity.Uncommon, 1, 1, IsOcean, 2316); // Shrimp
            Add(FishDropRarity.Common, 1, 2, IsOcean, 2301);   // RedSnapper
            Add(FishDropRarity.Common, 1, 1, IsOcean, 2300);   // Tuna
            Add(FishDropRarity.Any, 1, 1, IsOcean, 2297);      // Trout
            AddStopper(IsOcean);

            // =========================================================================
            // Tier 16: DesertDrops (RVA 0xAC1DF0)
            // =========================================================================
            Func<FishingContext, bool> inDesert = c => c.RolledDesert;
            Add(FishDropRarity.Legendary, 1, 3, inDesert, 5490); // ThisIsCanonNow
            AddQuest(4393, inDesert);                            // ScarabFish
            AddQuest(4394, inDesert);                            // ScorpioFish
            Add(FishDropRarity.Uncommon, 1, 1, inDesert, 4410);  // Oyster
            Add(FishDropRarity.Any, 1, 3, inDesert, 4402);       // RockLobster
            Add(FishDropRarity.Any, 1, 1, inDesert, 4401);       // Flounder

            // =========================================================================
            // Tier 17: FloatingIslandDrops (RVA 0xAC206C)
            // =========================================================================
            Func<FishingContext, bool> inSky = c => c.Fisher.heightLevel <= 1;
            AddQuest(2461, c => c.Fisher.heightLevel == 0);      // Harpyfish
            AddQuest(2453, c => c.Fisher.heightLevel == 0);      // CloudFish
            AddQuest(2473, c => c.Fisher.heightLevel == 0);      // Wyverntail
            AddQuest(2476, c => c.Fisher.heightLevel == 0);      // Angelfish
            AddQuest(2455, inSky);                               // Claudefish
            Add(FishDropRarity.Uncommon, 1, 1, c => c.Fisher.heightLevel == 0, 2304); // Damselfish

            // =========================================================================
            // Tier 18: SurfaceDrops & Underground/Cavern Generic Fallback (RVA 0xAC2354)
            // =========================================================================
            AddQuest(2460, IsHeight1Or2); // Dirtfish
            AddQuest(2472, c => c.Fisher.heightLevel == 1); // Bunnyfish
            AddQuest(2462, c => c.Fisher.heightLevel == 1); // DynamiteFish
            AddQuest(2485, c => c.Fisher.heightLevel == 1); // ZombieFish

            // Underground / Cavern drops
            Add(FishDropRarity.Rare, 1, 5, c => IsUndergroundOrDeeper(c) && c.HardMode, 2437);  // GreenJellyfish
            Add(FishDropRarity.Rare, 1, 5, c => IsUndergroundOrDeeper(c) && !c.HardMode, 2436); // BlueJellyfish
            Add(FishDropRarity.Legendary, 2, 3, IsUndergroundOrDeeper, 2308);                   // GoldenCarp
            Add(FishDropRarity.VeryRare, 1, 2, IsUndergroundOrDeeper, 2320);                    // Rockfish
            Add(FishDropRarity.Rare, 1, 1, IsUndergroundOrDeeper, 2321);                        // Stinkfish
            AddQuest(2458, IsUndergroundOrDeeper);                                              // Batfish
            AddQuest(2459, IsUndergroundOrDeeper);                                              // Bonefish
            AddQuest(2469, IsUndergroundOrDeeper);                                              // Jewelfish
            AddQuest(2480, IsUndergroundOrDeeper);                                              // Spiderfish
            AddQuest(2481, IsCavernOrDeeper);                                                   // DemonicHellfish
            AddQuest(2482, IsCavernOrDeeper);                                                   // Fishotron
            Add(FishDropRarity.Uncommon, 3, 4, IsUndergroundOrDeeper, 2303);                    // ArmoredCavefish
            Add(FishDropRarity.UncommonOrCommon, 1, 1, IsUndergroundOrDeeper, 2303, 2309, 2309, 2309); // ArmoredCavefish / SpecularFish

            // Global & Surface fallback
            AddQuest(2487); // Slimefish
            Add(FishDropRarity.Common, 1, 1, c => c.Fisher.waterTilesCount > FishingSystem.OceanWaterThreshold, 2298); // Salmon
            Add(FishDropRarity.Any, 1, 1, null, 2290); // Bass (universal fallback)
        }
    }
}
