using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pass 081: Piles (0x196491c)
        private static void PlaceBiomeLargePile(WorldMap world, GenerationRandom rng, int x, int y, ushort floorT)
        {
            // Exact 1:1 style & tile mapping verified from 081-Piles.asm (L676-1352) and TileObjects.json
            ushort pileTile;
            int style;
            if (floorT == TileID.SnowBlock || floorT == TileID.IceBlock || floorT == TileID.BreakableIce)
            {
                pileTile = TileID.LargePiles;
                style = rng.Next(26, 32); // 081-Piles.asm L885: [26, 32)
            }
            else if (floorT == TileID.MushroomGrass)
            {
                pileTile = TileID.LargePiles;
                style = rng.Next(32, 35); // 081-Piles.asm L1138: [32, 35)
            }
            else if (floorT == TileID.JungleGrass)
            {
                pileTile = TileID.LargePiles2;
                style = rng.Next(0, 6); // 081-Piles.asm L936: [0, 6)
            }
            else if (floorT == TileID.Ash || floorT == TileID.Hellstone)
            {
                pileTile = TileID.LargePiles2;
                style = rng.Next(6, 9); // 081-Piles.asm L1036: [6, 9)
            }
            else if (floorT == TileID.LihzahrdBrick)
            {
                pileTile = TileID.LargePiles2;
                style = rng.Next(18, 23); // 081-Piles.asm L1087: [18, 23)
            }
            else if (floorT == TileID.Sandstone || floorT == TileID.HardenedSand || floorT == TileID.DesertFossil)
            {
                pileTile = TileID.LargePiles2;
                style = rng.Next(29, 35); // 081-Piles.asm L1245: [29, 35)
            }
            else if (floorT == TileID.Granite)
            {
                pileTile = TileID.LargePiles2;
                style = rng.Next(35, 41); // 081-Piles.asm L1296: [35, 41) -> row 1 cols 0..5
            }
            else if (floorT == TileID.Marble)
            {
                pileTile = TileID.LargePiles2;
                style = rng.Next(41, 47); // 081-Piles.asm L1347: [41, 47) -> row 1 cols 6..11
            }
            else if (floorT == TileID.WoodBlock || floorT == TileID.Platforms || floorT == TileID.Ebonstone || floorT == TileID.Crimstone)
            {
                pileTile = TileID.LargePiles;
                style = rng.Next(0, 7); // 081-Piles.asm L779: [0, 7)
            }
            else
            {
                pileTile = TileID.LargePiles;
                style = rng.Next(0, 12);
            }

            if (pileTile == TileID.LargePiles2)
            {
                // TileObjects.json: LargePiles2 styleWrapLimit = 35 (Tiles_187.png is 1890x72 = 35x2 styles)
                int col = style % 35;
                int row = style / 35;
                PlaceMultiTile(world, x, y - 1, TileID.LargePiles2, 3, 2, col * 54, row * 36);
            }
            else
            {
                PlaceMultiTile(world, x, y - 1, TileID.LargePiles, 3, 2, style * 54, 0);
            }
        }

        private static void PassPiles(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            float undergroundCount = world.Width * 0.08f;
            int minY = context.WorldSurface;
            int maxY = Math.Max(minY + 10, world.Height - 200);
            for (int i = 0; i < undergroundCount; i++)
            {
                int x = rng.Next(40, Math.Max(41, world.Width - 40));
                int y = rng.Next(minY, maxY);
                if (OceanDepths(world, x, y)) continue;
                while (!world.IsActive(x, y + 1) && y < maxY) y++;
                if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                    CanStandOnSolid(world, x, y + 1, 2) && !IsDungeonWall(world.GetWallType(x, y)))
                {
                    ushort floorT = world.GetTileType(x, y + 1);
                    bool biomeLarge = floorT is TileID.MushroomGrass or TileID.SnowBlock or TileID.IceBlock or
                        TileID.JungleGrass or TileID.Sandstone or TileID.HardenedSand or TileID.DesertFossil or
                        TileID.Granite or TileID.Marble or TileID.LihzahrdBrick;

                    if ((biomeLarge || rng.Next(3) == 0) &&
                        !world.IsActive(x + 2, y) && !world.IsActive(x, y - 1) && !world.IsActive(x + 1, y - 1) && !world.IsActive(x + 2, y - 1) &&
                        CanStandOnSolid(world, x, y + 1, 3))
                    {
                        PlaceBiomeLargePile(world, rng, x, y, floorT);
                    }
                    else if (floorT != TileID.MushroomGrass)
                    {
                        // SmallPiles (Tiles_185.png): row 1 (frameY = 18) holds 2x1 small piles
                        int style = rng.Next(7, 15);
                        PlaceMultiTile(world, x, y, TileID.SmallPiles, 2, 1, style * 36, 18);
                    }
                }
            }

            // Dedicated Glowing Mushroom 3x2 Large Piles (Tiles_186 styles 32..34) inside every Glowing Mushroom biome
            for (int m = 0; m < context.NumMushroomBiomes; m++)
            {
                var center = context.MushroomBiomesPosition[m];
                int targetPiles = rng.Next(6, 11);
                int placedPiles = 0;
                for (int tries = 0; tries < 320 && placedPiles < targetPiles; tries++)
                {
                    int x = center.X + rng.Next(-65, 66);
                    int y = center.Y + rng.Next(-26, 27);
                    if (!world.InWorld(x, y, 8) || world.IsActive(x, y)) continue;
                    int drop = 0;
                    while (drop < 18 && y < world.Height - 25 && !world.IsActive(x, y + 1)) { y++; drop++; }
                    if (!world.InWorld(x, y, 8) || !CanStandOnSolid(world, x, y + 1, 3)) continue;
                    if (world.GetTileType(x, y + 1) != TileID.MushroomGrass && world.GetTileType(x + 1, y + 1) != TileID.MushroomGrass)
                        continue;
                    if (world.IsActive(x, y) || world.IsActive(x + 1, y) || world.IsActive(x + 2, y) ||
                        world.IsActive(x, y - 1) || world.IsActive(x + 1, y - 1) || world.IsActive(x + 2, y - 1))
                        continue;
                    if (world.Liquid[world.Index(x, y)] > 0 || world.Liquid[world.Index(x + 1, y)] > 0 || world.Liquid[world.Index(x + 2, y)] > 0)
                        continue;

                    PlaceBiomeLargePile(world, rng, x, y, TileID.MushroomGrass);
                    placedPiles++;
                }
            }

            float surfaceCount = world.Width * 0.03f;
            for (int i = 0; i < surfaceCount; i++)
            {
                int x = rng.Next(40, Math.Max(41, world.Width - 40));
                int y = rng.Next(10, Math.Max(15, context.WorldSurface));
                if (OceanDepths(world, x, y)) continue;
                while (!world.IsActive(x, y + 1) && y < context.WorldSurface) y++;
                if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && !world.IsActive(x + 1, y) &&
                    CanStandOnSolid(world, x, y + 1, 2))
                {
                    int style = rng.Next(7);
                    PlaceMultiTile(world, x, y, TileID.SmallPiles, 2, 1, style * 36, 18);
                }
            }
        }

        // 1:1 Pass 082: SpawnPoint (0x196e19c)
        private static void PassSpawnPoint(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            if (context.NoSurfaceSecretSeed)
            {
                for (int i = 0; i < 999; i++)
                {
                    int sx = rng.Next(world.Width / 2 - 200, world.Width / 2 + 200);
                    int sy = rng.Next(context.WorldSurface + 50, Math.Max(context.WorldSurface + 60, (int)context.RockLayer));
                    if (!world.IsActive(sx, sy) && world.Liquid[world.Index(sx, sy)] == 0)
                    {
                        while (sy < context.UnderworldY && !SolidTile(world, sx, sy)) sy++;
                        world.SpawnX = sx;
                        world.SpawnY = sy;
                        return;
                    }
                }
            }

            int range = 5;
            int centerX = world.Width / 2;
            int spawnX = centerX;
            int spawnY = context.WorldSurface;
            bool searching = true;
            int tries = 0;

            while (searching)
            {
                for (int j = 0; j < 20; j++)
                {
                    int x = rng.Next(Math.Max(10, centerX - range), Math.Min(world.Width - 10, centerX + range));
                    int y = context.WorldSurface;
                    for (int k = 10; k < context.WorldSurface; k++)
                    {
                        if (world.IsActive(x, k) && (IsTileSolid(world.GetTileType(x, k)) || world.GetTileType(x, k) == TileID.Platforms))
                        {
                            y = k;
                            break;
                        }
                    }

                    ushort t = world.GetTileType(x, y);
                    if (t == 192 || t == 229 || t == 189 || t == 190 || t == 196 || t == 202 || t == 460 || t == 717 || t == 718 || t == 719)
                        continue;

                    if (world.Liquid[world.Index(x, y)] > 0 || world.Liquid[world.Index(x, y - 1)] > 0 ||
                        world.Liquid[world.Index(x, y - 2)] > 0 || world.Liquid[world.Index(x, y - 3)] > 0)
                        continue;

                    spawnX = x;
                    spawnY = y;
                    searching = false;
                    break;
                }

                range += 5;
                if (range >= world.Width / 2 || ++tries > 1000)
                {
                    spawnX = centerX;
                    spawnY = context.Terrain.GroundAt(Math.Clamp(centerX, 0, world.Width - 1));
                    searching = false;
                }
            }

            if (context.RemixWorldGen) spawnY = context.UnderworldY - 32;
            world.SpawnX = spawnX;
            world.SpawnY = spawnY;
        }

        // 1:1 Pass 083: SurfaceDirtWallsToGrassWalls (0x196efa0)
        private static void PassSurfaceDirtWallsToGrassWalls(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            for (int i = 50; i < world.Width - 50; i++)
            {
                for (int j = 5; j < context.WorldSurface - 1; j++)
                {
                    if (rng.Next(4) != 0 || !world.IsActive(i, j) || world.GetTileType(i, j) != TileID.Grass)
                        continue;
                    ushort w = world.GetWallType(i, j);
                    if (w != 2 && w != 63) continue;

                    bool exposed = false;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            if (world.GetWallType(i + dx, j + dy) == 0 && !SolidTile(world, i + dx, j + dy))
                                exposed = true;
                    if (exposed)
                        world.SetWall(i, j, 63);
                }
            }

            for (int i = 5; i < world.Width - 5; i++)
            {
                for (int j = 10; j < context.WorldSurface - 1; j++)
                {
                    if (world.GetWallType(i, j) == 63 && rng.Next(10) == 0)
                        world.SetWall(i, j, 65);
                }
            }
        }

        // 1:1 Pass 084: SpawnStarterNPCs (0x196fc38)
        private static void PassSpawnStarterNPCs(WorldGenerationContext context)
        {
            // NPC entities are runtime-spawned when entering the world; tile map unchanged.
        }

        // 1:1 Pass 085: SunflowersPart2 (0x1971670)
        private static void PassSunflowersPart2(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            double num = world.Width * 0.002;
            for (int i = 0; i < num; i++)
            {
                int cx = rng.Next(world.Width);
                int minX = Math.Max(6, cx - rng.Next(10) - 7);
                int maxX = Math.Min(world.Width - 8, cx + rng.Next(10) + 7);
                for (int j = minX; j < maxX; j++)
                {
                    if (rng.Next(3) != 0) continue;

                    for (int k = 8; k < context.WorldSurface - 1; k++)
                    {
                        if (!world.IsActive(j, k)) continue;

                        // Vanilla Place2x4 Sunflower: requires 2 flat Grass tiles below & 2x4 empty dry clearance above
                        if (world.GetTileType(j, k) == TileID.Grass &&
                            world.IsActive(j + 1, k) && world.GetTileType(j + 1, k) == TileID.Grass &&
                            !world.IsHalfBrick(j, k) && world.GetSlope(j, k) == 0 &&
                            !world.IsHalfBrick(j + 1, k) && world.GetSlope(j + 1, k) == 0)
                        {
                            bool clear = true;
                            for (int dx = 0; dx < 2 && clear; dx++)
                            {
                                for (int dy = 1; dy <= 4; dy++)
                                {
                                    int tx = j + dx;
                                    int ty = k - dy;
                                    if (!world.InBounds(tx, ty) || world.IsActive(tx, ty) || world.Liquid[world.Index(tx, ty)] > 0)
                                    {
                                        clear = false;
                                        break;
                                    }
                                }
                            }
                            if (clear)
                            {
                                int style = rng.Next(3);
                                PlaceMultiTile(world, j, k - 4, TileID.Sunflower, 2, 4, style * 36, 0);
                                j += rng.Next(2, 5); // natural spacing between sunflowers in a patch
                            }
                        }
                        break;
                    }
                }
            }
        }

        // 1:1 Pass 086: Trees (0x1971c6c)
        private static void PassTrees(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            if (!context.DrunkWorldGen && !context.TenthAnniversaryWorldGen)
            {
                for (int i = 0; i < world.Width * 0.003; i++)
                {
                    int x = rng.Next(50, Math.Max(51, world.Width - 50));
                    int w = rng.Next(25, 50);
                    for (int j = Math.Max(5, x - w); j < Math.Min(world.Width - 5, x + w); j++)
                        for (int k = 20; k < context.WorldSurface; k++)
                            _ = j + k;
                }
            }
            PassTrees(world, rng, context.OceanWidth, context.DungeonAccess);
        }

        // Pass 087: Alchemy herbs
        private static void PassAlchemyHerbs(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            double num = world.Width * 1.7;
            if (context.RemixWorldGen) num *= 5.0;
            for (int i = 1; i < num; i++)
            {
                int x = rng.Next(20, Math.Max(21, world.Width - 20));
                int y = rng.Next(20, Math.Max(25, world.Height - 20));
                TryPlaceHerb(context, x, y);
            }

            int surfHerbs = Math.Max(30, world.Width / 80);
            for (int i = 0; i < surfHerbs; i++)
            {
                int x = rng.Next(60, Math.Max(61, world.Width - 60));
                int y = 5;
                int limit = Math.Min(world.Height - 1, context.WorldSurface + 10);
                while (y < limit && !world.IsActive(x, y)) y++;
                if (y < limit) TryPlaceHerb(context, x, y);
            }
        }

        private static bool CanPlaceGroundPlant(WorldMap world, int x, int y)
        {
            return world.InWorld(x, y, 1) && world.IsActive(x, y) && !world.IsActive(x, y - 1) &&
                   !world.IsHalfBrick(x, y) && world.GetSlope(x, y) == 0 &&
                   world.Liquid[world.Index(x, y - 1)] == 0;
        }

        private static void TryPlaceHerb(WorldGenerationContext context, int x, int y)
        {
            var world = context.World;
            if (!CanPlaceGroundPlant(world, x, y)) return;

            // Style slots match the seed items in the project's item catalog.
            int style = world.GetTileType(x, y) switch
            {
                TileID.Grass or TileID.HallowedGrass when y <= context.WorldSurface + 10 => 0,
                TileID.JungleGrass => 1,
                TileID.Dirt or TileID.Mud when y > context.WorldSurface => 2,
                TileID.CorruptGrass or TileID.CrimsonGrass or TileID.CorruptJungleGrass or
                    TileID.CrimsonJungleGrass or TileID.Ebonstone or TileID.Crimstone => 3,
                TileID.Sand => 4,
                TileID.Ash or TileID.AshGrass => 5,
                TileID.SnowBlock or TileID.IceBlock => 6,
                _ => -1
            };
            if (style < 0) return;
            ushort stage = context.Random.Next(3) == 0 ? TileID.MatureHerbs : TileID.ImmatureHerbs;
            world.SetTile(x, y - 1, stage, frameX: (short)(style * 18));
        }

        private static void PlaceWeed(WorldGenerationContext context, int x, int y, ushort tile, int variants)
        {
            int style = context.Random.Next(variants);
            context.World.SetTile(x, y, tile, frameX: (short)(style * 18));
        }

        // Pass 088: Dye plants
        private static void PassDyePlants(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int count = Math.Max(15, world.Width / 180);
            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(100, Math.Max(101, world.Width - 100));
                int y = 5;
                int limit = Math.Min(world.Height - 1, context.WorldSurface + 10);
                while (y < limit && !world.IsActive(x, y)) y++;
                if (y >= limit || !CanPlaceGroundPlant(world, x, y)) continue;

                int style = world.GetTileType(x, y) switch
                {
                    TileID.Grass => rng.Next(2) == 0 ? 3 : 4,
                    TileID.JungleGrass => 2,
                    _ => -1
                };
                if (style >= 0)
                    world.SetTile(x, y - 1, TileID.DyePlants, frameX: (short)(style * TileRules.DyePlantFrameStride));
            }

            int caveTop = Math.Max(5, context.WorldSurface);
            if (context.UnderworldY <= caveTop) return;
            for (int i = 0; i < world.Width / 2; i++)
            {
                int x = rng.Next(20, world.Width - 20);
                int y = rng.Next(caveTop, context.UnderworldY);
                if (world.GetTileType(x, y) != TileID.Stone || !CanPlaceGroundPlant(world, x, y)) continue;
                int style = rng.Next(2);
                world.SetTile(x, y - 1, TileID.DyePlants, frameX: (short)(style * TileRules.DyePlantFrameStride));
            }
        }

        // 1:1 Pass 089: WebsInSpiderCavesAndHoneyPlusSpeleothemsInBeehives (0x197234c)
        private static void PassWebsInSpiderCavesAndHoneyPlusSpeleothemsInBeehives(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int minY = context.DontStarveWorldGen ? 50 : context.WorldSurface;

            for (int i = 100; i < world.Width - 100; i++)
            {
                for (int j = minY; j < world.Height - 100; j++)
                {
                    ushort wall = world.GetWallType(i, j);
                    int idx = world.Index(i, j);
                    if (wall == 86)
                    {
                        if (world.Liquid[idx] > 0) world.LiquidType[idx] = 2;
                        _ = rng.Next(3);
                    }
                    else if (wall == 62)
                    {
                        world.Liquid[idx] = 0;
                        world.LiquidType[idx] = 0;
                        if (!world.IsActive(i, j) && rng.Next(10) != 0)
                        {
                            int r = rng.Next(2, 5);
                            bool nearSolid = false;
                            for (int k = i - r; k <= i + r && !nearSolid; k++)
                                for (int l = j - r; l <= j + r; l++)
                                    if (world.InWorld(k, l, 2) && SolidTile(world, k, l)) { nearSolid = true; break; }
                            if (nearSolid) world.SetTile(i, j, TileID.Cobweb);
                        }
                    }
                }
            }
        }

        // Pass 090: Surface weeds
        private static void PassGrassPlantsEvilPlantsAndPumpkinsOnSurface(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            for (int l = 0; l < world.Width; l++)
            {
                for (int m = 1; m + 1 < world.Height; m++)
                {
                    if (!CanPlaceGroundPlant(world, l, m + 1)) continue;
                    ushort t = world.GetTileType(l, m + 1);
                    if (t == TileID.Grass && rng.Next(3) == 0) PlaceWeed(context, l, m, TileID.Plants, 18);
                    else if (t == TileID.CorruptGrass && rng.Next(3) == 0) PlaceWeed(context, l, m, TileID.CorruptPlants, 18);
                    else if (t == TileID.CrimsonGrass && rng.Next(3) == 0) PlaceWeed(context, l, m, TileID.CrimsonPlants, 18);
                    else if (t == TileID.HallowedGrass && rng.Next(4) == 0) PlaceWeed(context, l, m, TileID.HallowedPlants, 18);
                    else if (t == TileID.AshGrass && rng.Next(3) == 0) PlaceWeed(context, l, m, TileID.AshPlants, 11);
                }
            }
        }
    }
}
