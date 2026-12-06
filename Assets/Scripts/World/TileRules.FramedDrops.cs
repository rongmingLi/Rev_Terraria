using TerrariaMod.Data;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class TileRules
    {
        public static int GetDropItemForWall(ushort wallType)
        {
            // WorldGen.KillWall_GetItemDrops maps the ruin wall to craftable obsidian and skips natural dirt.
            if (wallType == WallID.DirtUnsafe) return 0;
            if (wallType == WallID.ObsidianBrickUnsafe) return ItemID.ObsidianBrickWall;
            if (!_catalogIndexed) BuildDropMappings(null);
            return WallToItemCache.TryGetValue(wallType, out int itemId) ? itemId : 0;
        }

        internal static int GetExplosionDropItemForWall(ushort type)
        {
            int item = GameDataRegistry.Walls.GetById(type)?.blastDropItem ?? 0;
            return item == 0 ? GetDropItemForWall(type) : item > 0 ? item : 0;
        }

        internal const short WaterBoltBookFrameX = 90;
        internal const short HealingPotionBottleFrameX = 18;
        internal const short ManaPotionBottleFrameX = 36;

        internal static int GetExplosionDropItemForTile(ushort type, short frameX, short frameY)
        {
            // Fixed outputs of WorldGen.KillTile_GetItemDrops in the Android 1.4.5.6.4 build.
            int item = GameDataRegistry.Tiles.GetById(type)?.blastDropItem ?? 0;
            if (item != 0) return item > 0 ? item : 0;
            if (IsDirtGrassTile(type)) return ItemID.DirtBlock;
            if (IsMudGrassTile(type)) return ItemID.MudBlock;
            if (type == TileID.AshGrass) return ItemID.AshBlock;
            return GetDropItemForTile(type, frameX, frameY);
        }

        public static int GetDropItemForTile(ushort type, short frameX, short frameY = 0)
        {
            if (frameX < 0) return GetDropItemForTile(type);
            if (type == TileID.Bottles)
                return frameX switch
                {
                    HealingPotionBottleFrameX => ItemID.LesserHealingPotion,
                    ManaPotionBottleFrameX => ItemID.LesserManaPotion,
                    _ => GetDropItemForTile(type)
                };
            if (type == TileID.Books && frameX == WaterBoltBookFrameX)
                return ItemID.WaterBolt;

            if (IsHerbTile(type))
            {
                int style = frameX / 18;
                if (style >= 7 || frameX % 18 != 0) return 0;
                return type == TileID.ImmatureHerbs
                    ? (style == 6 ? ItemID.ShiverthornSeeds : ItemID.DaybloomSeeds + style)
                    : (style == 6 ? ItemID.Shiverthorn : ItemID.Daybloom + style);
            }
            if (type == TileID.DyePlants)
            {
                return (NormalizeDyePlantFrame(frameX) / DyePlantFrameStride) switch
                {
                    0 => ItemID.TealMushroom,
                    1 => ItemID.GreenMushroom,
                    2 => ItemID.SkyBlueFlower,
                    3 => ItemID.YellowMarigold,
                    4 => ItemID.BlueBerries,
                    5 => ItemID.LimeKelp,
                    6 => ItemID.PinkPricklyPear,
                    7 => ItemID.OrangeBloodroot,
                    _ => GetDropItemForTile(type)
                };
            }

            if (TryResolveStyleFromFrame(type, frameX, frameY, out int placeStyle, out ushort lookupTile))
            {
                if (!_catalogIndexed) BuildDropMappings(null);
                if (TileStyleToItemCache.TryGetValue((lookupTile, placeStyle), out int styledItem))
                    return styledItem;
            }

            // Fallback when running without ItemDatabase initialized
            if (type == TileID.Bookcases && frameY >= 0 && frameY < 72 && frameX >= 54 && frameX < 216)
                return ItemID.BlueDungeonBookcase + frameX / 54 - 1;
            if (type == TileID.Platforms)
                return (frameY / 18) switch
                {
                    6 => ItemID.BlueBrickPlatform,
                    7 => ItemID.PinkBrickPlatform,
                    8 => ItemID.GreenBrickPlatform,
                    9 => ItemID.MetalShelf,
                    10 => ItemID.BrassShelf,
                    11 => ItemID.WoodShelf,
                    12 => ItemID.DungeonShelf,
                    _ => GetDropItemForTile(type)
                };

            return GetDropItemForTile(type);
        }

        private static bool TryResolveStyleFromFrame(ushort type, short frameX, short frameY, out int style, out ushort lookupTile)
        {
            lookupTile = type;
            style = 0;
            if (frameX < 0 || frameY < 0) return false;

            switch (type)
            {
                // Vertical-packed style atlases
                case TileID.Platforms:
                    style = frameY / 18;
                    return true;
                case TileID.Torches:
                case TileID.Candles:
                    style = frameY / 22;
                    return true;
                case TileID.ClosedDoor:
                    style = (frameX / 54) * 36 + frameY / 54;
                    return true;
                case TileID.OpenDoor:
                    lookupTile = TileID.ClosedDoor;
                    style = (frameX / 72) * 36 + frameY / 54;
                    return true;
                case TileID.Chairs:
                case TileID.Toilets:
                    style = frameY / 40;
                    return true;
                case TileID.Chandeliers:
                    style = (frameX / 108) * 37 + frameY / 54;
                    return true;
                case TileID.HangingLanterns:
                    style = (frameX / 36) * 56 + frameY / 36;
                    return true;
                case TileID.Beds:
                case TileID.Bathtubs:
                case TileID.Candelabras:
                case TileID.Sinks:
                case TileID.Painting3X2:
                    style = frameY / 36;
                    return true;
                case TileID.Lamps:
                case TileID.Painting4X3:
                    style = frameY / 54;
                    return true;
                case TileID.Painting6X4:
                    style = (frameX / 108) * 27 + frameY / 72;
                    return true;

                // Horizontal-packed style atlases
                case TileID.Tables:
                case TileID.Pianos:
                case TileID.Dressers:
                case TileID.Benches:
                case TileID.Bookcases:
                    style = frameX / 54;
                    return true;
                case TileID.WorkBenches:
                case TileID.GrandfatherClocks:
                case TileID.Painting2X3:
                case TileID.Containers:
                case TileID.Containers2:
                    style = frameX / 36;
                    return true;
                case TileID.Banners:
                    style = (frameY / 54) * 111 + frameX / 18;
                    return true;
                case TileID.Painting3X3:
                    style = (frameY / 54) * 36 + frameX / 54;
                    return true;

                default:
                    return false;
            }
        }

        public static void GetPlacementBaseFrame(ushort tileId, int placeStyle, int mw, out int baseFx, out int baseFy)
        {
            if (placeStyle < 0) placeStyle = 0;
            switch (tileId)
            {
                // Vertical-packed style atlases
                case TileID.Platforms:
                    baseFx = 0;
                    baseFy = placeStyle * 18;
                    return;
                case TileID.Torches:
                case TileID.Candles:
                    baseFx = 0;
                    baseFy = placeStyle * 22;
                    return;
                case TileID.ClosedDoor:
                    baseFx = (placeStyle / 36) * 54;
                    baseFy = (placeStyle % 36) * 54;
                    return;
                case TileID.Chairs:
                case TileID.Toilets:
                    baseFx = 0;
                    baseFy = placeStyle * 40;
                    return;
                case TileID.Chandeliers:
                    baseFx = (placeStyle / 37) * 108;
                    baseFy = (placeStyle % 37) * 54;
                    return;
                case TileID.HangingLanterns:
                    baseFx = (placeStyle / 56) * 36;
                    baseFy = (placeStyle % 56) * 36;
                    return;
                case TileID.Beds:
                case TileID.Bathtubs:
                case TileID.Candelabras:
                case TileID.Sinks:
                case TileID.Painting3X2:
                    baseFx = 0;
                    baseFy = placeStyle * 36;
                    return;
                case TileID.Lamps:
                case TileID.Painting4X3:
                    baseFx = 0;
                    baseFy = placeStyle * 54;
                    return;
                case TileID.Painting6X4:
                    baseFx = (placeStyle / 27) * 108;
                    baseFy = (placeStyle % 27) * 72;
                    return;

                // Wrapped horizontal-packed style atlases
                case TileID.Banners:
                    baseFx = (placeStyle % 111) * 18;
                    baseFy = (placeStyle / 111) * 54;
                    return;
                case TileID.Painting3X3:
                    baseFx = (placeStyle % 36) * 54;
                    baseFy = (placeStyle / 36) * 54;
                    return;
                case TileID.DyePlants:
                    baseFx = placeStyle * DyePlantFrameStride;
                    baseFy = 0;
                    return;

                // Default horizontal-packed styles (Tables, WorkBenches, Bookcases, Dressers, Pianos, Benches, Clocks, Containers, etc.)
                default:
                    baseFx = placeStyle * (mw * 18);
                    baseFy = 0;
                    return;
            }
        }
    }
}
