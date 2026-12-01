using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static bool AddBuriedChest(WorldGenerationContext context, int x, int y, int contain = 0,
            bool notBeforeMountainChests = false, int style = -1, bool trySlope = false, ushort chestTileType = 0)
        {
            var world = context.World;
            var rng = context.Random;
            if (!world.InWorld(x, y, 5)) return false;

            while (y < world.Height - 15 && !SolidTile(world, x, y + 1)) y++;
            if (y >= world.Height - 15 || y <= 5) return false;
            if (!CanStandOnSolid(world, x, y + 1, 2)) return false;
            if (world.GetTileType(x, y + 1) == 162 || world.GetTileType(x + 1, y + 1) == 162) return false;

            for (int dx = 0; dx < 2; dx++)
            {
                for (int dy = -2; dy <= 0; dy++)
                {
                    if (!world.InBounds(x + dx, y + dy)) return false;
                    ushort t = world.GetTileType(x + dx, y + dy);
                    if (world.IsActive(x + dx, y + dy) &&
                        (t == TileID.Containers || t == TileID.Containers2 || t == TileID.DemonAltar || t == TileID.LihzahrdAltar || t == TileID.Heart))
                        return false;
                }
            }

            for (int dx = 0; dx < 2; dx++)
                for (int dy = -1; dy <= 0; dy++)
                    world.ClearTile(x + dx, y + dy);

            ushort tileType = chestTileType == 0 ? TileID.Containers : chestTileType;
            int resolvedStyle = style >= 0 ? style : 1;
            PlaceMultiTile(world, x, y - 1, tileType, 2, 2, resolvedStyle * 36, 0);
            var chest = world.GetOrCreateChest(x, y - 1);

            if (contain > 0)
            {
                chest.AddItem(contain, 1, 0, null);
            }
            else
            {
                int[] caveLoot = { 49, ItemID.MagicMirror, 53, ItemID.HermesBoots, ItemID.SuspiciousLookingEye };
                chest.AddItem(caveLoot[rng.Next(caveLoot.Length)], 1, 0, null);
            }
            return true;
        }

        // 1:1 Pass 061: LifeCrystals (0x1951e04)
        private static void PassLifeCrystals(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            float scale = world.Width / 4200f;
            double baseCount = 20.0;
            if (context.TenthAnniversaryWorldGen && !context.RemixWorldGen) baseCount *= 1.5;
            if (context.RemixWorldGen) baseCount *= 2.0;
            int count = (int)(baseCount * scale);

            int minY = (int)(context.WorldSurface * 0.75 + context.RockLayer * 0.25);
            int maxY = Math.Max(minY + 20, context.UnderworldY);

            for (int i = 0; i < count; i++)
            {
                int tries = 0;
                while (tries <= 50000)
                {
                    int x = rng.Next(40, Math.Max(41, world.Width - 40));
                    int y = context.RemixWorldGen
                        ? rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 20, context.UnderworldY - 150))
                        : rng.Next(minY, maxY);

                    if (context.GetGoodWorldGen && world.GetWallType(x, y) == 0 && rng.Next(3) != 0)
                    {
                        tries++;
                        continue;
                    }

                    if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                        !world.IsActive(x, y - 1) && !world.IsActive(x + 1, y - 1) &&
                        CanStandOnSolid(world, x, y + 1, 2))
                    {
                        PlaceMultiTile(world, x, y - 1, TileID.Heart, 2, 2, 0, 0);
                        break;
                    }
                    tries++;
                }
            }
        }

        // 1:1 Pass 062: Statues (0x19526c0)
        private static void PassStatues(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int count = (int)(100.0 * (world.Width / 4200.0));
            int minY = (int)(context.WorldSurface * 0.65 + context.RockLayer * 0.35);
            int maxY = Math.Max(minY + 20, context.UnderworldY);
            int placed = 0, tries = 0;

            for (int i = 0; i < count; i++)
            {
                if (i == count - 1 && placed < 20) i--;
                if (++tries > 10000) break;

                int x = rng.Next(20, Math.Max(21, world.Width - 20));
                int y = rng.Next(minY, maxY);
                while (world.IsActive(x, y) && y < context.UnderworldY) y++;
                while (!world.IsActive(x, y) && y < context.UnderworldY) y++;
                y--;
                if (y >= context.UnderworldY - 10 || !world.InWorld(x, y, 5)) continue;

                int style = rng.Next(2, 50);
                if (!world.IsActive(x, y) && !world.IsActive(x + 1, y) && !world.IsActive(x, y - 1) &&
                    !world.IsActive(x + 1, y - 1) && !world.IsActive(x, y - 2) && !world.IsActive(x + 1, y - 2) &&
                    CanStandOnSolid(world, x, y + 1, 2))
                {
                    PlaceMultiTile(world, x, y - 2, TileID.Statues, 2, 3, style * 36, 0);
                    placed++;
                }
            }
        }

        // 1:1 Pass 063: UndergroundHousesAndBuriedChests (0x19532f4)
        private static void PassUndergroundHousesAndBuriedChests(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            int houseCount = Math.Max(2, (int)(15.0 * (world.Width / 4200.0)));
            if (context.GetGoodWorldGen) houseCount *= 2;

            int minY = (int)(context.WorldSurface + context.RockLayer) / 2;
            int maxY = Math.Max(minY + 30, context.UnderworldY - 100);

            for (int i = 0; i < houseCount; i++)
            {
                for (int tries = 0; tries < 10000; tries++)
                {
                    int x = rng.Next(40, Math.Max(41, world.Width - 40));
                    int y = context.RemixWorldGen
                        ? rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 20, context.UnderworldY - 100))
                        : rng.Next(minY, maxY);

                    if (world.GetWallType(x, y) == 0 && !world.IsActive(x, y) && y > context.WorldSurface)
                    {
                        var area = new GenerationArea(x - 6, y - 4, 12, 7);
                        if (context.Structures.CanPlace(area, 2))
                        {
                            BuildHouseBox(world, x - 6, y - 4, 12, 7, TileID.WoodBlock, WallID.Wood);
                            AddBuriedChest(context, x - 1, y + 1, style: 1);
                            context.Structures.AddStructure(area);
                            break;
                        }
                    }
                }
            }

            int underworldChests = Math.Max(2, (int)(5.0 * (world.Width / 4200.0)));
            int caveChests = Math.Max(4, (int)(40.0 * (world.Width / 4200.0)));
            if (context.GetGoodWorldGen) { underworldChests *= 2; caveChests *= 2; }
            int totalChests = underworldChests + caveChests;

            for (int j = 0; j < totalChests; j++)
            {
                for (int tries = 0; tries < 10000; tries++)
                {
                    int x = rng.Next(40, Math.Max(41, world.Width - 40));
                    int y = j < underworldChests
                        ? rng.Next(Math.Max(10, world.Height - 200), Math.Max(20, world.Height - 50))
                        : rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 20, context.UnderworldY - 25));

                    if (world.GetWallType(x, y) == 0 && AddBuriedChest(context, x, y, 0, false, j < underworldChests ? 4 : -1))
                        break;
                }
            }
        }

        // 1:1 Pass 064: SurfaceChests (0x195438c)
        private static void PassSurfaceChests(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed) return;
            var world = context.World;
            var rng = context.Random;
            int maxAttempts = 2000;
            int targetCount = (int)(world.Width * 0.005);

            for (int i = 0; i < targetCount; i++)
            {
                int num = 0;
                while (num < maxAttempts)
                {
                    int x = rng.Next(200, Math.Max(201, world.Width - 200));
                    int y = context.RemixWorldGen
                        ? rng.Next(Math.Max(10, world.Height - 400), Math.Max(20, world.Height - 150))
                        : rng.Next((int)context.WorldSurfaceLow, Math.Max((int)context.WorldSurfaceLow + 5, context.WorldSurface));

                    if (!context.RemixWorldGen)
                    {
                        int guard = 0;
                        while (OceanDepths(world, x, y) && guard++ < 50)
                        {
                            x = rng.Next(300, Math.Max(301, world.Width - 300));
                            y = rng.Next((int)context.WorldSurfaceLow, Math.Max((int)context.WorldSurfaceLow + 5, context.WorldSurface));
                        }
                    }

                    if (!world.IsActive(x, y))
                    {
                        ushort wall = world.GetWallType(x, y);
                        if (wall == 2 || wall == 59 || wall == 244 || context.RemixWorldGen)
                        {
                            int style = wall == 244 ? 12 : 0;
                            if (AddBuriedChest(context, x, y, 0, true, style)) break;
                        }
                    }
                    num++;
                }
            }
        }

        // 1:1 Pass 065: ChestsInJungleShrines (0x1954e94)
        private static void PassChestsInJungleShrines(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            for (int i = 0; i < context.NumJChests; i++)
            {
                int contain = GetNextJungleChestItem(context);
                int jx = context.JChestX[i], jy = context.JChestY[i];
                if (!AddBuriedChest(context, jx + rng.Next(2), jy, contain, false, 10))
                {
                    for (int x = jx - 1; x <= jx + 1; x++)
                        for (int y = jy; y <= jy + 2; y++)
                            if (world.InWorld(x, y, 2))
                            {
                                ushort ct = world.IsActive(x, y) ? world.GetTileType(x, y) : (ushort)0;
                                ushort at = world.IsActive(x, y - 1) ? world.GetTileType(x, y - 1) : (ushort)0;
                                if (ct != TileID.Containers && ct != TileID.Containers2 && at != TileID.Containers && at != TileID.Containers2)
                                    world.ClearTile(x, y);
                            }
                    AddBuriedChest(context, jx, jy, contain, false, 10);
                }
            }
        }

        private static int GetNextJungleChestItem(WorldGenerationContext context)
        {
            var rng = context.Random;
            int result = (context.JChestItemCount % 4) switch
            {
                1 => 212,
                2 => 213,
                3 => 964,
                _ => 211
            };
            if (rng.Next(50) == 0) result = 753;
            else if (rng.Next(15) == 0) result = 2292;
            else if (rng.Next(20) == 0) result = 3017;
            context.JChestItemCount++;
            return result;
        }

        // 1:1 Pass 066: UnderwaterChests (0x1955448)
        private static void PassUnderwaterChests(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            short[] pool = { 863, 186, 277, 187, 4404 };
            for (int i = 0; i < context.NumOceanCaveTreasure; i++)
            {
                short contain = pool[rng.Next(pool.Length)];
                double range = 2.0;
                while (range < 50.0)
                {
                    range += 0.1;
                    int r = (int)range;
                    int tx = context.OceanCaveTreasure[i].X;
                    int ty = context.OceanCaveTreasure[i].Y;
                    int x = rng.Next(tx - r, tx + r + 1);
                    int y = rng.Next(ty - r / 2, ty + r / 2 + 1);
                    x = (int)(x - range * 0.5);

                    if (world.InWorld(x, y, 5) && world.Liquid[world.Index(x, y)] >= 251 &&
                        (world.LiquidType[world.Index(x, y)] == 0 || context.NotTheBeesWorldGen || context.RemixWorldGen))
                    {
                        if (AddBuriedChest(context, x, y, contain, false, 17, true)) break;
                    }
                }
            }

            double worldScale = world.Width / 4200.0 * 9.0;
            int lootSeq = 0;
            for (int j = 0; j < worldScale; j++)
            {
                int bootsChance = context.TenthAnniversaryWorldGen ? 7 : 10;
                int contain2;
                if (rng.Next(bootsChance) == 0) { contain2 = 863; lootSeq++; }
                else if (lootSeq < 3) { contain2 = new int[] { 186, 4404, 277 }[lootSeq]; lootSeq++; }
                else { contain2 = 187; lootSeq = 0; }

                for (int k = 0; k < 10001; k++)
                {
                    int x = rng.Next(50, Math.Max(51, world.Width - 50));
                    int y = rng.Next(1, Math.Max(2, context.UnderworldY));
                    int idx = world.Index(x, y);
                    if (world.Liquid[idx] >= 250 && (world.LiquidType[idx] == 0 || context.NotTheBeesWorldGen || context.RemixWorldGen))
                    {
                        if (AddBuriedChest(context, x, y, contain2, false, 17)) break;
                    }
                }

                for (int l = 0; l < 10001; l++)
                {
                    int x = rng.Next(50, Math.Max(51, world.Width - 50));
                    int y = rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 2, context.UnderworldY));
                    int idx = world.Index(x, y);
                    if (world.Liquid[idx] >= 250 && (world.LiquidType[idx] == 0 || context.NotTheBeesWorldGen))
                    {
                        if (AddBuriedChest(context, x, y, contain2, false, 17)) break;
                    }
                }
            }
        }
    }
}
