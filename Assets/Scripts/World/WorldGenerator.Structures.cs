using System;
using System.Collections.Generic;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static void PassHeartCrystals(WorldMap world, Random rng, int surfBase, int underworldY)
        {
            int w = world.Width, h = world.Height;
            int heartsTarget = Math.Max(8, w / 160);
            int placedHearts = 0;
            for (int tries = 0; tries < heartsTarget * 35 && placedHearts < heartsTarget; tries++)
            {
                int x = rng.Next(20, w - 20);
                int y = rng.Next(surfBase + 35, underworldY - 15);
                if (!world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                    !world.IsActive(x, y + 1) && !world.IsActive(x + 1, y + 1) &&
                    !IsDungeonWall(world.GetWallType(x, y)) && !IsDungeonWall(world.GetWallType(x + 1, y)) &&
                    !IsDungeonWall(world.GetWallType(x, y + 1)) && !IsDungeonWall(world.GetWallType(x + 1, y + 1)) &&
                    world.Liquid[world.Index(x, y + 1)] == 0 &&
                    CanStandOnSolid(world, x, y + 2, 2))
                {
                    PlaceMultiTile(world, x, y, TileID.Heart, 2, 2, 0, 0);
                    placedHearts++;
                }
            }

        }

        private static void PassPots(WorldMap world, Random rng, int surfBase, int underworldY)
        {
            int w = world.Width;
            int potsTarget = Math.Max(25, w / 45);
            int placedPots = 0;
            for (int tries = 0; tries < potsTarget * 25 && placedPots < potsTarget; tries++)
            {
                int x = rng.Next(15, w - 15);
                int y = rng.Next(surfBase + 15, underworldY - 10);
                if (!world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                    !world.IsActive(x, y + 1) && !world.IsActive(x + 1, y + 1) &&
                    !IsDungeonWall(world.GetWallType(x, y)) && !IsDungeonWall(world.GetWallType(x + 1, y)) &&
                    !IsDungeonWall(world.GetWallType(x, y + 1)) && !IsDungeonWall(world.GetWallType(x + 1, y + 1)) &&
                    world.Liquid[world.Index(x, y + 1)] == 0 &&
                    CanStandOnSolid(world, x, y + 2, 2))
                {
                    PlaceMultiTile(world, x, y, TileID.Pots, 2, 2, 0, 0);
                    placedPots++;
                }
            }
        }

        private static void PassFloatingIslands(WorldMap world, Random rng, int surfBase, int oceanW, List<FloatingIslandSite> sites, GenerationStructures protectedAreas)
        {
            int w = world.Width, h = world.Height;
            int islandY = Math.Max(24, (int)(surfBase * 0.42));
            int count = w >= 6000 ? 4 : (w >= 3500 ? 3 : 2);
            int usable = w - oceanW * 2;
            for (int i = 0; i < count; i++)
            {
                int cx = oceanW + (int)(usable * ((i + 0.5) / count)) + rng.Next(-40, 41);
                if (Math.Abs(cx - world.SpawnX) < 35) cx += 45;
                int cy = islandY + rng.Next(-8, 12);

                int halfW = 14 + rng.Next(5);
                if (!protectedAreas.TryReserve(new GenerationArea(cx - halfW, cy - 6, halfW * 2 + 1, 15), 2)) continue;
                sites.Add(new FloatingIslandSite(cx, cy));
                for (int dx = -halfW; dx <= halfW; dx++)
                {
                    int x = cx + dx;
                    if (x < 5 || x >= w - 5) continue;
                    float norm = Math.Abs(dx) / (float)halfW;
                    int thick = Math.Max(2, (int)((1f - norm * norm) * 8f));
                    for (int dy = 0; dy < thick; dy++)
                    {
                        int y = cy + dy;
                        int idx = x * h + y;
                        world.Flags[idx] = 1;
                        if (dy == 0 && Math.Abs(dx) <= halfW - 2)
                            world.TileType[idx] = TileID.Grass;
                        else if (dy >= thick - 2)
                            world.TileType[idx] = (dy == thick - 1 && rng.Next(4) == 0) ? TileID.RainCloud : TileID.Cloud;
                        else
                            world.TileType[idx] = TileID.Dirt;
                    }
                }

            }
        }

        private static void PassFloatingIslandHouses(WorldMap world, List<FloatingIslandSite> sites)
        {
            for (int i = 0; i < sites.Count; i++)
            {
                if (sites[i].IsLake) continue;
                int cx = sites[i].X, cy = sites[i].Y;
                // Skyware House + Skyware Chest
                BuildHouseBox(world, cx - 5, cy - 6, 11, 6, TileID.Sunplate, WallID.DiscWall);
                int chestX = cx - 1;
                int chestY = cy - 3;
                PlaceMultiTile(world, chestX, chestY, TileID.Containers, 2, 2, 13 * 36, 0);
                var chest = world.GetOrCreateChest(chestX, chestY);
                chest.Name = "天域箱";
                int[] skyLoot = { ItemID.Starfury, ItemID.LuckyHorseshoe, ItemID.ShinyRedBalloon };
                chest.AddItem(skyLoot[i % skyLoot.Length], 1, 0, null);
                chest.AddItem(ItemID.GoldCoin, 2, 0, null);
                chest.AddItem(ItemID.HealingPotion, 3, 0, null);
            }
        }

        private static void PassDungeon(WorldMap world, Random rng, GenerationTerrain terrain, int rockBase, int underworldY, int dungeonSide, GenerationStructures protectedAreas)
        {
            int w = world.Width, h = world.Height;
            int dx = dungeonSide < 0 ? (int)(w * 0.14) : (int)(w * 0.86);
            int sy = terrain.GroundAt(Math.Clamp(dx, 0, w - 1));
            ushort[] bricks = { TileID.BlueDungeonBrick, TileID.GreenDungeonBrick, TileID.PinkDungeonBrick };
            ushort brick = bricks[rng.Next(bricks.Length)];

            int bottomY = Math.Min(underworldY - 25, rockBase + 95);
            if (!protectedAreas.TryReserve(new GenerationArea(dx - 10, sy - 7, 21, bottomY - sy + 8), 3)) return;
            world.DungeonX = dx;
            world.DungeonY = sy;

            // Entrance hall on surface
            BuildHouseBox(world, dx - 7, sy - 7, 15, 8, brick, WallID.BlueDungeon);

            // Descending shaft + 2 chambers
            for (int y = sy - 1; y <= bottomY; y++)
            {
                for (int x = dx - 4; x <= dx + 4; x++)
                {
                    int idx = x * h + y;
                    if (x == dx - 4 || x == dx + 4 || y == bottomY)
                    {
                        world.Flags[idx] = 1;
                        world.TileType[idx] = brick;
                    }
                    else
                    {
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                    }
                    world.WallType[idx] = WallID.BlueDungeon;
                }
                if (y % 6 == 0)
                {
                    for (int px = dx - 3; px <= dx + 3; px++)
                    {
                        world.SetTile(px, y, TileID.Platforms, active: true, frameX: 0, frameY: 0);
                    }
                }
            }

            // Dungeon treasure chamber at bottom
            BuildHouseBox(world, dx - 10, bottomY - 7, 21, 8, brick, WallID.BlueDungeon);
            PlaceMultiTile(world, dx - 1, bottomY - 2, TileID.Containers, 2, 2, 1 * 36, 0); // Gold chest
            var dChest = world.GetOrCreateChest(dx - 1, bottomY - 2);
            dChest.Name = "地牢宝箱";
            dChest.AddItem(ItemID.Muramasa, 1, 0, null);
            dChest.AddItem(ItemID.CobaltShield, 1, 0, null);
            dChest.AddItem(ItemID.GoldenKey, 2, 0, null);
        }

        private static void PassAetherShimmer(WorldMap world, int rockBase, int underworldY, int jungleSide, int oceanW, GenerationStructures protectedAreas)
        {
            int w = world.Width, h = world.Height;
            int ax = jungleSide > 0
                ? w - oceanW - Math.Max(48, (int)(w * 0.055))
                : oceanW + Math.Max(48, (int)(w * 0.055));
            int ay = Math.Clamp(rockBase + (underworldY - rockBase) / 2, rockBase + 22, underworldY - 28);

            // Vanilla-inspired Aether dome: outer sealed Stone/Amethyst ring, walkable shore ledges, and deep glowing Shimmer pool
            int rx = w >= 3000 ? 48 : 30;
            int ry = w >= 3000 ? 20 : 14;
            if (!protectedAreas.TryReserve(new GenerationArea(ax - rx - 4, ay - ry - 4, rx * 2 + 9, ry * 2 + 9), 5)) return;
            for (int dx = -rx - 4; dx <= rx + 4; dx++)
            {
                for (int dy = -ry - 4; dy <= ry + 4; dy++)
                {
                    int x = ax + dx, y = ay + dy;
                    if (!world.InBounds(x, y)) continue;
                    double d = (dx * dx) / (double)(rx * rx) + (dy * dy) / (double)(ry * ry);
                    int idx = x * h + y;
                    if (d <= 1.0)
                    {
                        bool shoreLedge = dy >= 1 && dy <= 2 && Math.Abs(dx) >= rx - 7;
                        if (shoreLedge)
                        {
                            world.Flags[idx] = 1;
                            world.TileType[idx] = TileID.Stone;
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                            continue;
                        }
                        world.Flags[idx] = 0;
                        world.TileType[idx] = 0;
                        world.WallType[idx] = WallID.Stone;
                        if (dy >= 1)
                        {
                            world.Liquid[idx] = 255;
                            world.LiquidType[idx] = 3; // Shimmer
                        }
                        else
                        {
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                        }
                    }
                    else if (d <= 1.48)
                    {
                        world.Flags[idx] = 1;
                        world.TileType[idx] = (Math.Abs(dx * 3 + dy * 5) % 11 == 0) ? TileID.AmethystGemspark : TileID.Stone;
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                    }
                }
            }
        }

        private static void PassUndergroundHouses(WorldMap world, Random rng, int surfBase, int rockBase, int underworldY, int oceanW, GenerationStructures protectedAreas)
        {
            int w = world.Width;
            int houseCount = Math.Max(6, w / 220);
            int[] commonLoot =
            {
                ItemID.MagicMirror, ItemID.HermesBoots, ItemID.CloudinaBottle,
                ItemID.BandofRegeneration, ItemID.Extractinator, ItemID.FlareGun
            };

            int i = 0;
            for (int attempt = 0; attempt < houseCount * 30 && i < houseCount; attempt++)
            {
                int hx = rng.Next(oceanW + 30, w - oceanW - 30);
                int hy = rng.Next(surfBase + 32, Math.Max(surfBase + 45, underworldY - 22));
                if (!protectedAreas.TryReserve(new GenerationArea(hx, hy, 12, 7), 4)) continue;
                BuildHouseBox(world, hx, hy, 12, 7, TileID.WoodBlock, WallID.Wood);
                world.SetTile(hx + 2, hy + 5, TileID.WorkBenches, active: true, frameX: 0, frameY: 0);
                world.SetTile(hx + 3, hy + 5, TileID.WorkBenches, active: true, frameX: 18, frameY: 0);
                world.SetTile(hx + 8, hy + 2, TileID.Torches, active: true, frameX: 0, frameY: 0);

                int cx = hx + 5;
                int cy = hy + 4;
                PlaceMultiTile(world, cx, cy, TileID.Containers, 2, 2, 1 * 36, 0); // Gold chest
                var chest = world.GetOrCreateChest(cx, cy);
                chest.Name = "地下金箱";
                chest.AddItem(commonLoot[i % commonLoot.Length], 1, 0, null);
                chest.AddItem(ItemID.Torch, rng.Next(8, 18), 0, null);
                chest.AddItem(ItemID.IronBar, rng.Next(4, 11), 0, null);
                chest.AddItem(ItemID.HealingPotion, rng.Next(2, 5), 0, null);
                chest.AddItem(ItemID.SilverCoin, rng.Next(15, 45), 0, null);
                i++;
            }
        }

    }
}
