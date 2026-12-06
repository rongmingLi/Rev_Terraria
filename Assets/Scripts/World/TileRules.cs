using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    /// <summary>
    /// Collision, mining hardness, and item-drop rules for Terraria tiles & walls.
    /// Automatically builds reverse createTile/createWall drop mappings from ItemDatabase.
    /// </summary>
    public static partial class TileRules
    {
        internal const int DyePlantFrameStride = 34;

        internal static bool IsHerbTile(ushort type) =>
            type is TileID.ImmatureHerbs or TileID.MatureHerbs or TileID.BloomingHerbs;

        internal static int NormalizeDyePlantFrame(int frameX) =>
            frameX >= 0 && frameX % DyePlantFrameStride != 0 && frameX % 18 == 0
                ? frameX / 18 * DyePlantFrameStride
                : frameX;

        private static readonly HashSet<int> NonSolidTiles = new HashSet<int>
        {
            TileID.Plants, TileID.Torches, TileID.Trees, TileID.OpenDoor, TileID.Bottles,
            TileID.Tables, TileID.Chairs, TileID.Anvils, TileID.Furnaces, TileID.WorkBenches,
            TileID.Platforms, TileID.Saplings, TileID.Containers, TileID.CorruptPlants,
            TileID.Sunflower, TileID.Statues, TileID.Signs, TileID.Banners, TileID.Rope,
            TileID.Chain, TileID.VineFlowers, TileID.Vines, TileID.CrimsonVines, TileID.JungleVines,
            TileID.HallowedVines, TileID.MushroomVines, TileID.CorruptVines, TileID.AshVines,
            TileID.MushroomStatue, TileID.RollingCactus, TileID.AntlionLarva, TileID.CatBast,
            TileID.JunglePlants, TileID.MushroomPlants, TileID.Plants2, TileID.JunglePlants2,
            TileID.HallowedPlants, TileID.HallowedPlants2, TileID.CrimsonPlants, TileID.OasisPlants,
            TileID.AshPlants, TileID.Cactus, TileID.Cobweb,
            TileID.Campfire, TileID.Beds, TileID.Bookcases, TileID.Pianos, TileID.Dressers,
            TileID.GrandfatherClocks, TileID.Painting3X3, TileID.Painting4X3, TileID.Painting6X4,
            TileID.Painting2X3, TileID.Painting3X2, TileID.WeaponsRack, TileID.WeaponsRack2, TileID.Mannequin,
            TileID.Womannequin, TileID.Candles, TileID.Chandeliers, TileID.Lamps, TileID.HangingLanterns,
            TileID.Candelabras, TileID.Sinks, TileID.Toilets, TileID.Benches, TileID.Bathtubs, TileID.Books, TileID.Bowls,
            TileID.WaterCandle, TileID.PlatinumCandle, TileID.PeaceCandle, TileID.Heart,
            TileID.LifeFruit, TileID.Pots, TileID.ShadowOrbs, TileID.DemonAltar, TileID.Tombstones,
            TileID.Coral, TileID.DyePlants, TileID.Stalactite, TileID.BeachPiles, TileID.LargePiles,
            TileID.LargePiles2, TileID.SmallPiles, TileID.ExposedGems, TileID.PiggyBank,
            TileID.Safes, TileID.DefendersForge, TileID.Containers2, TileID.PlanterBox,
            TileID.MinecartTrack, TileID.Teleporter, TileID.Switches, TileID.PressurePlates,
            TileID.Timers, TileID.MusicBoxes, TileID.Loom, TileID.Sawmill, TileID.TinkerersWorkbench,
            TileID.ImbuingStation, TileID.Kegs, TileID.CookingPots, TileID.AlchemyTable,
            TileID.BewitchingTable, TileID.CrystalBall, TileID.DyeVat, TileID.HeavyWorkBench,
            TileID.SharpeningStation, TileID.AmmoBox, TileID.Solidifier, TileID.Blendomatic,
            TileID.MeatGrinder, TileID.Extractinator, TileID.ChlorophyteExtractinator,
            TileID.PalmTree, TileID.TreeAmber, TileID.TreeAmethyst, TileID.TreeDiamond,
            TileID.TreeEmerald, TileID.TreeRuby, TileID.TreeSapphire, TileID.TreeTopaz,
            TileID.TreeAsh, TileID.VanityTreeSakura, TileID.VanityTreeYellowWillow,
            TileID.Bubble,
            TileID.LogicGateLamp, TileID.LogicGate, TileID.LogicSensor, TileID.WirePipe,
            TileID.WeightedPressurePlate, TileID.WireBulb, TileID.ProjectilePressurePad,
            TileID.GeyserTrap, TileID.PixelBox, TileID.LandMine, TileID.InletPump, TileID.OutletPump,
        };

        private static readonly HashSet<int> NotReallySolidTiles = new HashSet<int>
        {
            TileID.Platforms, TileID.PlanterBox, TileID.Teleporter, TileID.Bubble,
            TileID.TrapdoorOpen, TileID.TallGateOpen,
            TileID.TeamBlockRedPlatform, TileID.TeamBlockGreenPlatform,
            TileID.TeamBlockBluePlatform, TileID.TeamBlockYellowPlatform,
            TileID.TeamBlockPinkPlatform, TileID.TeamBlockWhitePlatform,
        };

        private static readonly HashSet<int> ActuatorBlacklistTiles = new HashSet<int>
        {
            TileID.MinecartTrack,
            TileID.Bubble,
            TileID.TrapdoorOpen,
            TileID.TrapdoorClosed,
            TileID.TallGateClosed,
            TileID.TallGateOpen,
            TileID.GolfHole,
        };

        private static readonly HashSet<int> PreventsActuationUnderTiles = new HashSet<int>
        {
            TileID.Trees, TileID.PalmTree, TileID.Cactus, TileID.MushroomTrees,
            TileID.TreeAmber, TileID.TreeAmethyst, TileID.TreeDiamond, TileID.TreeEmerald,
            TileID.TreeRuby, TileID.TreeSapphire, TileID.TreeTopaz, TileID.TreeAsh,
            TileID.VanityTreeSakura, TileID.VanityTreeYellowWillow,
            TileID.Containers, TileID.Containers2, TileID.Dressers,
            TileID.DemonAltar, TileID.LihzahrdAltar, TileID.TeleportationPylon,
            TileID.ClosedDoor, TileID.OpenDoor, TileID.TallGateClosed, TileID.TallGateOpen,
            TileID.Mannequin, TileID.Womannequin, TileID.DisplayDoll, TileID.HatRack,
            TileID.ItemFrame, TileID.WeaponsRack, TileID.WeaponsRack2, TileID.FoodPlatter,
            TileID.DefendersForge, TileID.PiggyBank, TileID.Safes, TileID.TrashCan, TileID.VoidVault,
        };

        private static readonly HashSet<int> SolidTopTiles = new HashSet<int>
        {
            TileID.Platforms,
            TileID.PlanterBox,
            TileID.Tables,
            TileID.WorkBenches,
            TileID.Bookcases,
            TileID.Dressers,
            TileID.Pianos,
        };

        private static readonly Dictionary<int, int> TileToItemCache = new Dictionary<int, int>();
        private static readonly Dictionary<(int Tile, int Style), int> TileStyleToItemCache = new Dictionary<(int Tile, int Style), int>();
        private static readonly Dictionary<int, int> WallToItemCache = new Dictionary<int, int>();
        private static bool _catalogIndexed;

        public static void BuildDropMappings(ItemDatabase db)
        {
            TileToItemCache.Clear();
            TileStyleToItemCache.Clear();
            WallToItemCache.Clear();

            // Explicit vanilla overrides where block type differs from item's createTile
            TileToItemCache[TileID.Dirt] = ItemID.DirtBlock;
            TileToItemCache[TileID.Grass] = ItemID.DirtBlock;
            TileToItemCache[TileID.CorruptGrass] = ItemID.DirtBlock;
            TileToItemCache[TileID.CrimsonGrass] = ItemID.DirtBlock;
            TileToItemCache[TileID.HallowedGrass] = ItemID.DirtBlock;
            TileToItemCache[TileID.Stone] = ItemID.StoneBlock;
            TileToItemCache[TileID.Trees] = ItemID.Wood;
            TileToItemCache[TileID.PalmTree] = ItemID.PalmWood;
            TileToItemCache[TileID.JungleGrass] = ItemID.MudBlock;
            TileToItemCache[TileID.MushroomGrass] = ItemID.MudBlock;
            TileToItemCache[TileID.Mud] = ItemID.MudBlock;
            TileToItemCache[TileID.Sand] = ItemID.SandBlock;
            TileToItemCache[TileID.SnowBlock] = ItemID.SnowBlock;
            TileToItemCache[TileID.IceBlock] = ItemID.IceBlock;
            TileToItemCache[TileID.Ash] = ItemID.AshBlock;
            TileToItemCache[TileID.WoodBlock] = ItemID.Wood;
            TileToItemCache[TileID.Platforms] = ItemID.WoodPlatform;
            TileToItemCache[TileID.Torches] = ItemID.Torch;
            TileToItemCache[TileID.WorkBenches] = ItemID.WorkBench;
            TileToItemCache[TileID.Furnaces] = ItemID.Furnace;
            TileToItemCache[TileID.Anvils] = ItemID.IronAnvil;
            TileToItemCache[TileID.Chairs] = ItemID.WoodenChair;
            TileToItemCache[TileID.Tables] = ItemID.WoodenTable;
            TileToItemCache[TileID.ClosedDoor] = ItemID.WoodenDoor;
            TileToItemCache[TileID.OpenDoor] = ItemID.WoodenDoor;

            if (db != null)
            {
                // Populate reverse lookup across all 6147 Items.json entries (both tile default and exact (createTile, placeStyle))
                for (int id = 1; id < 6300; id++)
                {
                    if (!db.TryGet(id, out var def)) continue;
                    if (def.createTile >= 0)
                    {
                        if (!TileToItemCache.ContainsKey(def.createTile))
                            TileToItemCache[def.createTile] = def.id;
                        var styleKey = (def.createTile, def.placeStyle);
                        if (!TileStyleToItemCache.ContainsKey(styleKey))
                            TileStyleToItemCache[styleKey] = def.id;
                    }
                    if (def.createWall > 0 && !WallToItemCache.ContainsKey(def.createWall))
                        WallToItemCache[def.createWall] = def.id;
                }
            }

            _catalogIndexed = true;
        }

        private static TileDefinition GetTileDef(ushort type) =>
            GameDataRegistry.IsInitialized ? GameDataRegistry.Tiles.GetById(type) : null;

        private static WallDefinition GetWallDef(ushort wallType) =>
            GameDataRegistry.IsInitialized ? GameDataRegistry.Walls.GetById(wallType) : null;

        public static bool IsSolid(WorldMap world, int tx, int ty)
        {
            if (world == null || !world.InBounds(tx, ty)) return true; // world border acts solid
            if (!world.IsActive(tx, ty) || world.IsInActive(tx, ty)) return false;
            ushort type = world.GetTileType(tx, ty);
            if (type == TileID.Bubble) return false; // TileID.Bubble (379): entities pass through, blocks liquids
            if (type == TileID.Grate) return true;   // TileID.Grate (546): solid to entities, liquids pass through
            return IsSolidForFraming(type);
        }

        public static bool IsSolidForLiquid(WorldMap world, int tx, int ty, bool grateIsSolid = false)
        {
            if (world == null || !world.InBounds(tx, ty)) return true;
            if (!world.IsActive(tx, ty) || world.IsInActive(tx, ty)) return false;
            ushort type = world.GetTileType(tx, ty);
            if (type == TileID.Bubble) return true;  // Bubble blocks all liquids
            if (type == TileID.Grate) return grateIsSolid; // Grate allows liquid flow, except during merge block placement
            return IsSolidForFraming(type);
        }

        public static bool IsFullSolidBlockForLiquidMerge(WorldMap world, int tx, int ty)
        {
            if (world == null || !world.InBounds(tx, ty)) return true;
            if (!world.IsActive(tx, ty) || world.IsInActive(tx, ty)) return false;
            // Vanilla (sHeader & 0x7460) == 0x0020: HalfBricks and Slopes do NOT block liquid merge check
            if (world.IsHalfBrick(tx, ty) || world.GetSlope(tx, ty) != 0) return false;
            ushort type = world.GetTileType(tx, ty);
            if (type == TileID.Bubble) return true;
            if (type == TileID.Grate) return false;
            return IsSolidForFraming(type);
        }

        public static bool IsNotReallySolid(ushort type) => NotReallySolidTiles.Contains(type);

        public static bool IsActuatorBlacklisted(ushort type) => ActuatorBlacklistTiles.Contains(type);

        public static bool PreventsActuationUnder(ushort aboveType) => PreventsActuationUnderTiles.Contains(aboveType);

        public static bool IsContainerTile(ushort type) =>
            type == TileID.Containers || type == TileID.Containers2 || type == TileID.Dressers;

        public static bool IsNonEmptyContainerAt(WorldMap world, int tx, int ty)
        {
            if (world == null || !world.InBounds(tx, ty) || !world.IsActive(tx, ty))
                return false;
            ushort type = world.GetTileType(tx, ty);
            if (type == TileID.Containers || type == TileID.Containers2)
            {
                int idx = world.Index(tx, ty);
                int dx = (world.FrameX[idx] / 18) % 2;
                int dy = (world.FrameY[idx] / 18) % 2;
                var chest = world.FindChest(tx - dx, ty - dy);
                return chest != null && !chest.IsEmpty();
            }
            if (type == TileID.Dressers)
            {
                int idx = world.Index(tx, ty);
                int dx = (world.FrameX[idx] / 18) % 3;
                int dy = (world.FrameY[idx] / 18) % 2;
                var chest = world.FindChest(tx - dx, ty - dy);
                return chest != null && !chest.IsEmpty();
            }
            return false;
        }

        public static bool IsSolidTop(WorldMap world, int tx, int ty)
        {
            if (world == null || !world.InBounds(tx, ty) || !world.IsActive(tx, ty)) return false;
            ushort type = world.GetTileType(tx, ty);
            var def = GetTileDef(type);
            return def != null ? def.solidTop : SolidTopTiles.Contains(type);
        }

        public static bool IsSolidForFraming(ushort type)
        {
            var def = GetTileDef(type);
            if (def != null)
                return def.solid && !def.solidTop;
            return !NonSolidTiles.Contains(type);
        }

        public static bool BlocksLight(ushort type)
        {
            var def = GetTileDef(type);
            return def != null ? def.blockLight : IsSolidForFraming(type);
        }

        public static bool IsLightedTile(ushort type)
        {
            var def = GetTileDef(type);
            return def != null && def.lighted;
        }

        public static bool IsTableTile(ushort type)
        {
            var def = GetTileDef(type);
            return def != null && def.table;
        }

        public static bool IsAxeTile(ushort type)
        {
            var def = GetTileDef(type);
            return def != null ? def.axe : (type == TileID.Trees || type == TileID.PalmTree || type == TileID.Cactus);
        }

        public static bool IsHammerTile(ushort type)
        {
            var def = GetTileDef(type);
            return def != null ? def.hammer : (type == TileID.DemonAltar || type == TileID.ShadowOrbs);
        }

        public static bool IsValidHouseWall(ushort wallType)
        {
            if (wallType == 0) return false;
            var def = GetWallDef(wallType);
            return def != null ? def.house : true;
        }

        public static bool IsLightedWall(ushort wallType)
        {
            if (wallType == 0) return false;
            var def = GetWallDef(wallType);
            return def != null && def.light;
        }

        public static bool IsDirtFamily(ushort type)
        {
            return type == TileID.Dirt || IsDirtGrassTile(type);
        }

        public static bool IsDirtGrassTile(ushort type)
        {
            return type == TileID.Grass ||
                   type == TileID.CorruptGrass ||
                   type == TileID.HallowedGrass ||
                   type == TileID.CrimsonGrass ||
                   type == TileID.GolfGrass ||
                   type == TileID.GolfGrassHallowed;
        }

        public static bool IsMudGrassTile(ushort type)
        {
            return type == TileID.JungleGrass ||
                   type == TileID.MushroomGrass ||
                   type == TileID.CorruptJungleGrass ||
                   type == TileID.CrimsonJungleGrass;
        }

        public static bool IsMergeDirtTile(ushort type)
        {
            var def = GetTileDef(type);
            if (def != null) return def.mergeDirt;
            return type == TileID.Stone || type == TileID.Iron || type == TileID.Copper ||
                   type == TileID.Gold || type == TileID.Silver || type == TileID.Demonite ||
                   type == TileID.ClayBlock || type == TileID.Sand || type == TileID.Mud ||
                   type == TileID.Ash || type == TileID.Silt || type == TileID.Tin ||
                   type == TileID.Lead || type == TileID.Tungsten || type == TileID.Platinum ||
                   type == TileID.Crimtane || type == TileID.Ebonstone || type == TileID.Crimstone ||
                   type == TileID.Pearlstone || type == TileID.SnowBlock || type == TileID.IceBlock;
        }

        public static bool CanKillTile(WorldMap world, int tx, int ty)
        {
            if (world == null || !world.InBounds(tx, ty) || !world.IsActive(tx, ty))
                return false;

            ushort type = world.GetTileType(tx, ty);
            // Protect Demon/Crimson Altars (26) and Lihzahrd Altar (237) from liquid/explosion/unqualified destruction
            if (type == TileID.DemonAltar || type == TileID.LihzahrdAltar || TempleDoor.IsLocked(world, tx, ty))
                return false;

            if (IsNonEmptyContainerAt(world, tx, ty))
                return false;

            bool selfIsTree = type == TileID.Trees || type == TileID.PalmTree || type == TileID.MushroomTrees ||
                              type == TileID.TreeAmber || type == TileID.TreeAmethyst || type == TileID.TreeDiamond ||
                              type == TileID.TreeEmerald || type == TileID.TreeRuby || type == TileID.TreeSapphire ||
                              type == TileID.TreeTopaz || type == TileID.TreeAsh ||
                              type == TileID.VanityTreeSakura || type == TileID.VanityTreeYellowWillow;

            // Vanilla WorldGen.CanKillTile: protect blocks directly beneath active containers/altars or living trees
            if (world.InBounds(tx, ty - 1) && world.IsActive(tx, ty - 1))
            {
                ushort above = world.GetTileType(tx, ty - 1);
                if (above == TileID.Containers || above == TileID.Containers2 ||
                    above == TileID.Dressers || above == TileID.DemonAltar || above == TileID.LihzahrdAltar)
                    return false;
                bool aboveIsTree = above == TileID.Trees || above == TileID.PalmTree || above == TileID.MushroomTrees ||
                                   above == TileID.TreeAmber || above == TileID.TreeAmethyst || above == TileID.TreeDiamond ||
                                   above == TileID.TreeEmerald || above == TileID.TreeRuby || above == TileID.TreeSapphire ||
                                   above == TileID.TreeTopaz || above == TileID.TreeAsh ||
                                   above == TileID.VanityTreeSakura || above == TileID.VanityTreeYellowWillow;
                if (!selfIsTree && aboveIsTree)
                    return false;
            }
            return true;
        }

        public static bool GetMultiTileSize(ushort tileType, out int width, out int height, out int originX, out int originY)
        {
            // 1:1 lookup from Assets/Data/TileObjects.json (384 vanilla multi-tile objects)
            if (GameDataRegistry.IsInitialized)
            {
                var obj = GameDataRegistry.TileObjects.GetById(tileType);
                if (obj != null && (obj.width > 1 || obj.height > 1))
                {
                    width = obj.width;
                    height = obj.height;
                    originX = obj.originX;
                    originY = obj.originY;
                    return true;
                }
            }

            switch (tileType)
            {
                case TileID.WorkBenches:
                case TileID.Anvils:
                case TileID.MythrilAnvil:
                case TileID.HeavyWorkBench:
                case TileID.Sinks:
                case TileID.PiggyBank:
                case TileID.CookingPots:
                    width = 2; height = 1; originX = 0; originY = 0;
                    return true;
                case TileID.Furnaces:
                case TileID.Hellforge:
                case TileID.AdamantiteForge:
                case TileID.Tables:
                case TileID.Loom:
                case TileID.Sawmill:
                case TileID.TinkerersWorkbench:
                case TileID.AlchemyTable:
                case TileID.DemonAltar:
                case TileID.FallenLog:
                case TileID.FallenLogEcho:
                    width = 3; height = 2; originX = 1; originY = 1;
                    return true;
                case TileID.Containers:
                case TileID.Containers2:
                case TileID.Pots:
                    width = 2; height = 2; originX = 0; originY = 1;
                    return true;
                case TileID.LargePiles:
                case TileID.LargePiles2:
                    width = 3; height = 2; originX = 1; originY = 1;
                    return true;
                case TileID.Chairs:
                    width = 1; height = 2; originX = 0; originY = 1;
                    return true;
                case TileID.ClosedDoor:
                    width = 1; height = 3; originX = 0; originY = 1;
                    return true;
                case TileID.OpenDoor:
                    width = 2; height = 3; originX = 0; originY = 1;
                    return true;
                default:
                    width = 1; height = 1; originX = 0; originY = 0;
                    return false;
            }
        }

        public static bool IsCuttablePlant(ushort type)
        {
            var def = GetTileDef(type);
            if (def != null) return def.cut;
            return type == TileID.Plants || type == TileID.Plants2 ||
                   type == TileID.CorruptPlants || type == TileID.JunglePlants ||
                   type == TileID.JunglePlants2 || type == TileID.MushroomPlants ||
                   type == TileID.HallowedPlants || type == TileID.HallowedPlants2 ||
                   type == TileID.CrimsonPlants;
        }

        public static bool IsGroundAnchoredProp(ushort type)
        {
            return IsCuttablePlant(type) ||
                   type == TileID.Saplings ||
                   type == TileID.Sunflower || IsShelfProp(type);
        }

        internal static bool IsShelfProp(ushort type) => type is TileID.Bottles or TileID.Books or TileID.WaterCandle;

        internal static bool SupportsShelfProp(WorldMap world, int x, int y) =>
            world.InBounds(x, y) && !world.IsInActive(x, y) && !world.IsHalfBrick(x, y) && world.GetSlope(x, y) == 0 &&
            (IsSolid(world, x, y) || IsSolidTop(world, x, y));

        public static bool IsFallingTile(ushort type)
        {
            return type is TileID.Sand or TileID.Ebonsand or TileID.Crimsand or
                TileID.Pearlsand or TileID.Silt or TileID.Slush;
        }

        public static int GetFallingProjectileId(ushort type) => type switch
        {
            TileID.Ebonsand => ProjectileID.EbonsandBallFalling,
            TileID.Crimsand => ProjectileID.CrimsandBallFalling,
            TileID.Pearlsand => ProjectileID.PearlSandBallFalling,
            TileID.Silt => ProjectileID.SiltBall,
            TileID.Slush => ProjectileID.SlushBall,
            _ => ProjectileID.SandBallFalling
        };

        public static int GetRequiredPickPower(ushort tileType)
        {
            switch (tileType)
            {
                case TileID.Meteorite:
                    return 50;
                case TileID.Demonite:
                case TileID.Crimtane:
                    return 55;
                case TileID.Ebonstone:
                case TileID.Crimstone:
                case TileID.Pearlstone:
                case TileID.Obsidian:
                case TileID.Hellstone:
                case TileID.DesertFossil:
                case TileID.BlueDungeonBrick:
                case TileID.GreenDungeonBrick:
                case TileID.PinkDungeonBrick:
                    return 65;
                case TileID.Cobalt:
                case TileID.Palladium:
                    return 100;
                case TileID.Mythril:
                case TileID.Orichalcum:
                    return 110;
                case TileID.Adamantite:
                case TileID.Titanium:
                    return 150;
                case TileID.Chlorophyte:
                    return 200;
                case TileID.LihzahrdBrick:
                    return 210;
                default:
                    return 0;
            }
        }

        public static int GetTileMaxDamage(ushort tileType)
        {
            if (IsOneHitFrameImportantTile(tileType))
                return 1;

            switch (tileType)
            {
                case TileID.Dirt:
                case TileID.Grass:
                case TileID.Mud:
                case TileID.Sand:
                case TileID.SnowBlock:
                case TileID.Ash:
                case TileID.ClayBlock:
                    return 50;
                case TileID.Trees:
                case TileID.PalmTree:
                case TileID.WoodBlock:
                case TileID.Cactus:
                    return 80;
                case TileID.Stone:
                case TileID.IceBlock:
                    return 100;
                case TileID.Hellstone:
                case TileID.BlueDungeonBrick:
                case TileID.GreenDungeonBrick:
                case TileID.PinkDungeonBrick:
                case TileID.Cobalt:
                case TileID.Palladium:
                    return 200;
                case TileID.Mythril:
                case TileID.Orichalcum:
                    return 300;
                case TileID.Adamantite:
                case TileID.Titanium:
                case TileID.Chlorophyte:
                case TileID.LihzahrdBrick:
                    return 400;
                default:
                    return 100;
            }
        }

        private static bool IsOneHitFrameImportantTile(ushort tileType)
        {
            if (tileType == TileID.ClosedDoor || tileType == TileID.OpenDoor)
                return true;
            var def = GetTileDef(tileType);
            if (def != null)
            {
                if (def.noFail || def.cut) return true;
                return def.frameImportant && !def.solid && !def.axe && !def.hammer;
            }
            if (!NonSolidTiles.Contains(tileType))
                return false;
            return tileType != TileID.Trees &&
                   tileType != TileID.PalmTree &&
                   tileType != TileID.Cactus &&
                   tileType != TileID.TreeAmber &&
                   tileType != TileID.TreeAmethyst &&
                   tileType != TileID.TreeDiamond &&
                   tileType != TileID.TreeEmerald &&
                   tileType != TileID.TreeRuby &&
                   tileType != TileID.TreeSapphire &&
                   tileType != TileID.TreeTopaz &&
                   tileType != TileID.TreeAsh &&
                   tileType != TileID.VanityTreeSakura &&
                   tileType != TileID.VanityTreeYellowWillow;
        }

        public static bool IsWaterSafeTorchStyle(int placeStyle)
        {
            // Vanilla TorchID water-safe styles: Cursed (8), Ichor (11), Coral (17), Shimmer (23)
            return placeStyle == 8 || placeStyle == 11 || placeStyle == 17 || placeStyle == 23;
        }

        public static bool IsLavaSafeFurnitureStyle(ushort tileType, short frameX, short frameY)
        {
            // Vanilla TileObjectData: Obsidian / Hellstone furniture styles have LavaDeath = false
            switch (tileType)
            {
                case TileID.Torches:
                {
                    int style = frameY / 22;
                    return IsWaterSafeTorchStyle(style) || style == 7; // Demon Torch (7) + water-safe torches
                }
                case TileID.Platforms:
                {
                    int style = frameY / 18;
                    return style == 13 || style == 46; // Obsidian Platform (13), Stone/Ash Platform (46)
                }
                case TileID.WorkBenches:
                {
                    int style = frameX / 36;
                    return style == 15 || style == 40; // Obsidian Work Bench (15), Ash Wood (40)
                }
                case TileID.Chairs:
                {
                    int style = frameY / 40;
                    return style == 16 || style == 45; // Obsidian Chair (16), Ash Wood (45)
                }
                case TileID.Tables:
                {
                    int style = frameX / 54;
                    return style == 13; // Obsidian Table (13)
                }
                case TileID.ClosedDoor:
                {
                    int style = frameY / 54;
                    return style == 19 || style == 46; // Obsidian Door (19), Ash Wood (46)
                }
                case TileID.OpenDoor:
                {
                    int style = frameY / 54;
                    return style == 19 || style == 46;
                }
                case TileID.Beds:
                {
                    int style = frameY / 36;
                    return style == 8 || style == 39; // Obsidian Bed (8)
                }
                case TileID.Bookcases:
                {
                    int style = frameX / 54;
                    return style == 9 || style == 38; // Obsidian Bookcase (9)
                }
                case TileID.Pianos:
                {
                    int style = frameX / 54;
                    return style == 9 || style == 37; // Obsidian Piano (9)
                }
                case TileID.Dressers:
                {
                    int style = frameX / 54;
                    return style == 11 || style == 39; // Obsidian Dresser (11)
                }
                case TileID.Candles:
                {
                    int style = frameY / 22;
                    return style == 9 || style == 37; // Obsidian Candle (9)
                }
                case TileID.Lamps:
                {
                    int style = frameY / 54;
                    return style == 9 || style == 37; // Obsidian Lamp (9)
                }
                case TileID.Chandeliers:
                {
                    int style = frameY / 54;
                    return style == 15 || style == 43; // Obsidian Chandelier (15)
                }
                case TileID.HangingLanterns:
                {
                    int style = frameY / 36;
                    return style == 17 || style == 44; // Obsidian Lantern (17)
                }
                case TileID.Candelabras:
                {
                    int style = frameY / 36;
                    return style == 9 || style == 37; // Obsidian Candelabra (9)
                }
                case TileID.Bathtubs:
                {
                    int style = frameY / 36;
                    return style == 8 || style == 36; // Obsidian Bathtub (8)
                }
                case TileID.Sinks:
                {
                    int style = frameY / 36;
                    return style == 9 || style == 38; // Obsidian Sink (9)
                }
                case TileID.GrandfatherClocks:
                {
                    int style = frameX / 36;
                    return style == 12 || style == 40; // Obsidian Clock (12)
                }
                case TileID.Benches:
                {
                    int style = frameX / 54;
                    return style == 12 || style == 38; // Obsidian Sofa (12)
                }
                case TileID.Toilets:
                {
                    int style = frameY / 40;
                    return style == 16 || style == 45; // Obsidian Toilet (16)
                }
                case TileID.Containers:
                {
                    int style = frameX / 36;
                    return style == 4 || style == 44; // Shadow Chest (4), Obsidian Chest (44)
                }
                case TileID.Hellforge:
                case TileID.WaterCandle:
                case TileID.ShadowCandle:
                case TileID.Obsidian:
                case TileID.ObsidianBrick:
                    return true;
                default:
                    return false;
            }
        }

        public static bool CheckWaterDeath(WorldMap world, int tx, int ty)
        {
            if (world == null || !world.InBounds(tx, ty) || !world.IsActive(tx, ty))
                return false;
            int idx = world.Index(tx, ty);
            ushort tileType = world.TileType[idx];
            short frameY = world.FrameY[idx];
            return IsWaterDeathTile(tileType, frameY);
        }

        public static bool CheckLavaDeath(WorldMap world, int tx, int ty)
        {
            if (world == null || !world.InBounds(tx, ty) || !world.IsActive(tx, ty))
                return false;
            int idx = world.Index(tx, ty);
            ushort tileType = world.TileType[idx];
            short frameX = world.FrameX[idx];
            short frameY = world.FrameY[idx];
            return IsLavaDeathTile(tileType, frameY, frameX);
        }

        public static bool IsWaterDeathTile(ushort tileType, short frameY)
        {
            if (tileType == TileID.Torches)
                return !IsWaterSafeTorchStyle(frameY / 22);

            var def = GetTileDef(tileType);
            if (def != null)
                return def.waterDeath || def.cut;

            return IsCuttablePlant(tileType) ||
                   tileType == TileID.Vines ||
                   tileType == TileID.CrimsonVines ||
                   tileType == TileID.JungleVines ||
                   tileType == TileID.HallowedVines ||
                   tileType == TileID.MushroomVines ||
                   tileType == TileID.CorruptVines ||
                   tileType == TileID.AshVines ||
                   tileType == TileID.VineFlowers ||
                   tileType == TileID.Cobweb ||
                   tileType == TileID.Banners ||
                   tileType == TileID.Saplings;
        }

        public static bool IsLavaDeathTile(ushort tileType, short frameY, short frameX = 0)
        {
            if (IsLavaSafeFurnitureStyle(tileType, frameX, frameY))
                return false;

            var def = GetTileDef(tileType);
            if (def != null)
                return def.lavaDeath || IsWaterDeathTile(tileType, frameY);

            return IsWaterDeathTile(tileType, frameY) ||
                   tileType == TileID.Torches ||
                   tileType == TileID.Platforms ||
                   tileType == TileID.Bottles ||
                   tileType == TileID.Pots;
        }

        public static bool IsObsidianKillTile(WorldMap world, int tx, int ty)
        {
            if (world == null || !world.InBounds(tx, ty) || !world.IsActive(tx, ty))
                return true;
            ushort type = world.GetTileType(tx, ty);
            if (!CanKillTile(world, tx, ty))
                return false;
            int idx = world.Index(tx, ty);
            return IsCuttablePlant(type) || IsLavaDeathTile(type, world.FrameY[idx], world.FrameX[idx]);
        }

        public static int GetDropItemForTile(ushort tileType)
        {
            if (tileType == TileID.MushroomPlants || tileType == TileID.MushroomVines)
                return ItemID.GlowingMushroom;
            if (tileType == TileID.Cobweb)
                return ItemID.Cobweb;

            if (!_catalogIndexed) BuildDropMappings(null);
            return TileToItemCache.TryGetValue(tileType, out int itemId) ? itemId : 0;
        }

    }
}
