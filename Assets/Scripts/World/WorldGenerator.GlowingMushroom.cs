using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static bool IsInsideMushroomBiome(WorldGenerationContext context, int x, int y)
        {
            for (int m = 0; m < context.NumMushroomBiomes; m++)
            {
                var mp = context.MushroomBiomesPosition[m];
                int dx = x - mp.X;
                int dy = y - mp.Y;
                if (dx * dx + dy * dy * 4 < 76 * 76)
                    return true;
            }
            return false;
        }

        // 1:1 GlowingMushroomPatches (0x1925484) — Stage 023
        private static void PassGlowingMushroomPatches(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen)
                return;

            var world = context.World;

            if (context.SurfaceIsDesertSecretSeed)
            {
                // Special seed SurfaceIsDesert hook
            }

            if (context.RemixWorldGen)
            {
                for (int x = 10; x < world.Width - 10; x++)
                {
                    int startY = context.RemixMushroomLayerLow + context.Random.Next(3);
                    for (int y = startY; y < world.Height - 10; y++)
                    {
                        if (world.GetTileType(x, y) == 0)
                            world.TileType[x * world.Height + y] = TileID.Mud;
                    }
                }
            }

            double biomeCount = world.Width / 700.0;
            if (biomeCount > context.MaxMushroomBiomes)
                biomeCount = context.MaxMushroomBiomes;

            for (int i = 0; i < biomeCount; i++)
            {
                int attempts = 0;
                bool searching = true;
                while (searching)
                {
                    int x = context.Random.Next((int)(world.Width * 0.2), (int)(world.Width * 0.8));
                    if (attempts > world.Width / 4)
                        x = context.Random.Next((int)(world.Width * 0.025), (int)(world.Width * 0.975));

                    int y;
                    if (context.ErrorWorldSecretSeed && !context.NotTheBeesWorldGen)
                    {
                        while (true)
                        {
                            y = context.Random.Next(200, Math.Max(201, world.Height - 300));
                            if (y < context.WorldSurface + 300.0 && x > world.Width / 2 - 300 && x < world.Width / 2 + 300)
                                x = context.Random.Next((int)(world.Width * 0.2), (int)(world.Width * 0.8));
                            else
                                break;
                        }
                    }
                    else if (!context.RemixWorldGen)
                    {
                        int minY = (int)context.RockLayer + 50;
                        int maxY = Math.Max(minY + 1, world.Height - 300);
                        y = context.Random.Next(minY, maxY);
                    }
                    else
                    {
                        int minY = (int)context.WorldSurface + 50;
                        int maxY = Math.Max(minY + 1, (int)context.RockLayer - 50);
                        y = context.Random.Next(minY, maxY);
                    }

                    if (context.DualDungeonsSecretSeed &&
                        context.Structures.IntersectsAnyPotentialDungeonBounds(new GenerationArea(x - 100, y - 100, 200, 200)))
                    {
                        searching = true;
                    }
                    else
                    {
                        int avoidHalf = attempts > world.Width / 4 ? 55 : 100;
                        double minBiomeDist = attempts > world.Width / 4 ? 260.0 : 500.0;
                        bool blocked = false;
                        for (int j = x - avoidHalf; j < x + avoidHalf && !blocked; j += 3)
                        {
                            for (int k = y - avoidHalf; k < y + avoidHalf; k += 3)
                            {
                                if (!world.InBounds(j, k))
                                {
                                    blocked = true;
                                    break;
                                }
                                bool active = world.IsActive(j, k);
                                ushort t = world.GetTileType(j, k);
                                if ((active && (t == TileID.SnowBlock || t == TileID.IceBlock || t == TileID.CorruptIce ||
                                                t == TileID.JungleGrass || t == TileID.Granite || t == TileID.Marble)) ||
                                    (context.UndergroundDesertLocation.Width > 0 && context.UndergroundDesertLocation.Contains(j, k)))
                                {
                                    blocked = true;
                                    break;
                                }
                            }
                        }

                        if (!blocked)
                        {
                            for (int m = 0; m < context.NumMushroomBiomes; m++)
                            {
                                var pos = context.MushroomBiomesPosition[m];
                                double dx = pos.X - x;
                                double dy = pos.Y - y;
                                if (Math.Sqrt(dx * dx + dy * dy) < minBiomeDist)
                                    blocked = true;
                            }
                        }

                        if (blocked)
                        {
                            searching = true;
                        }
                        else if (context.NumMushroomBiomes >= context.MaxMushroomBiomes)
                        {
                            searching = false;
                        }
                        else
                        {
                            ShroomPatch(context, x, y);
                            for (int n = 0; n < 5; n++)
                            {
                                int dx = context.Random.Next(-40, 41);
                                int dy = context.Random.Next(-40, 41);
                                ShroomPatch(context, x + dx, y + dy);
                            }
                            context.MushroomBiomesPosition[context.NumMushroomBiomes] = (x, y);
                            context.NumMushroomBiomes++;
                            searching = false;
                        }
                    }

                    int prevAttempts = attempts;
                    attempts++;
                    if (prevAttempts >= world.Width / 2)
                        break;
                }
            }

            int startY2 = context.ErrorWorldSecretSeed ? 0 : (int)context.WorldSurface;
            for (int x = 0; x < world.Width; x++)
            {
                for (int y = startY2; y < world.Height; y++)
                {
                    if (x >= 50 && y >= 50 && x < world.Width - 50 && y < world.Height - 50 && world.IsActive(x, y))
                    {
                        context.GrassSpread = 0;
                        SpreadGrass(context, x, y, TileID.Mud, TileID.MushroomGrass, repeat: false);
                    }
                }
            }

            for (int x = 1; x < world.Width - 1; x++)
            {
                for (int y = Math.Max(1, (int)context.WorldSurface); y < world.Height - 1; y++)
                {
                    if (world.IsActive(x, y) && world.GetTileType(x, y) == TileID.MushroomGrass)
                    {
                        for (int j = x - 1; j <= x + 1; j++)
                        {
                            for (int k = y - 1; k <= y + 1; k++)
                            {
                                if (j < 1 || k < 1 || j >= world.Width - 1 || k >= world.Height - 1)
                                    continue;

                                bool cActive = world.IsActive(j, k);
                                bool lActive = world.IsActive(j - 1, k);
                                if (cActive && (lActive || world.IsActive(j + 1, k)))
                                {
                                    if (!world.IsActive(j, k - 1) && !world.IsActive(j, k + 1))
                                        world.ClearTile(j, k);
                                }
                                else if (cActive)
                                {
                                    world.ClearTile(j, k);
                                }
                                else if (!lActive || !world.IsActive(j + 1, k))
                                {
                                    if (world.IsActive(j, k - 1) && world.IsActive(j, k + 1))
                                    {
                                        world.SetTile(j, k, TileID.Mud, active: true);
                                        if (world.GetTileType(j, y - 1) == TileID.MushroomGrass)
                                            world.TileType[j * world.Height + (y - 1)] = TileID.Mud;
                                        if (world.GetTileType(j, y + 1) == TileID.MushroomGrass)
                                            world.TileType[j * world.Height + (y + 1)] = TileID.Mud;
                                    }
                                }
                                else
                                {
                                    world.SetTile(j, k, TileID.Mud, active: true);
                                    if (world.GetTileType(j - 1, y) == TileID.MushroomGrass)
                                        world.TileType[(j - 1) * world.Height + y] = TileID.Mud;
                                    if (world.GetTileType(j + 1, y) == TileID.MushroomGrass)
                                        world.TileType[(j + 1) * world.Height + y] = TileID.Mud;
                                }
                            }
                        }

                        if (context.Random.Next(4) == 0)
                        {
                            int rx = x + context.Random.Next(-20, 21);
                            int ry = y + context.Random.Next(-20, 21);
                            if (world.InBounds(rx, ry) && world.GetTileType(rx, ry) == TileID.Mud)
                                world.TileType[rx * world.Height + ry] = TileID.MushroomGrass;
                        }
                    }
                }
            }
        }

        // 1:1 WorldGen.ShroomPatch (0x18e3930)
        private static void ShroomPatch(WorldGenerationContext context, int i, int j)
        {
            var world = context.World;
            int num = context.Random.Next(80, 100);
            int num2 = context.Random.Next(20, 26);

            double scale = world.Width / 4200.0;
            if (context.GetGoodWorldGen && !context.RemixWorldGen)
                scale *= 1.5;

            int randVX = context.Random.Next(-100, 101);
            int randVY = context.Random.Next(-200, -100);

            double num3 = scale * num2;
            if (num3 <= 0.0)
                return;

            double num4 = scale * num;
            if (num4 <= 0.0)
                return;

            double posX = i;
            double posY = j + num3 * -0.3;
            double velX = randVX * 0.005;
            double velY = randVY * 0.005;
            double firstIterNum3 = num3 - 1.0;

            while (num3 > 0.0 && num4 > 0.0)
            {
                num4 -= context.Random.Next(3);
                double half = num4 * 0.5;
                int minX = Math.Max(0, (int)(posX - half));
                int maxX = Math.Min(world.Width, (int)(posX + half));
                int minY = Math.Max(0, (int)(posY - half));
                int maxY = Math.Min(world.Height, (int)(posY + half));

                num3 -= 1.0;
                int num5 = context.Random.Next(80, 120);
                double baseR = num4 * num5 * 0.01;
                double lavaClearR = baseR * 0.8;
                double carveR = baseR * 0.2;
                double mudR = baseR * 0.4;

                for (int x = minX; x < maxX; x++)
                {
                    double dx = x - posX;
                    double dx2 = dx * dx;
                    for (int y = minY; y < maxY; y++)
                    {
                        double dy = (y - posY) * 2.3;
                        double dist = Math.Sqrt(dx2 + dy * dy);
                        int idx = x * world.Height + y;

                        if (dist < lavaClearR && world.LiquidType[idx] == 1)
                            world.Liquid[idx] = 0;

                        if (y < posY && dist < carveR)
                        {
                            world.Flags[idx] &= unchecked((byte)~1);
                            // Keep carved open cavern air wall-free (0) so vanilla 1.4 Background_63/65
                            // dark-indigo fungal cavern parallax shows through instead of opaque vertical Wall_80 stripes.
                            world.WallType[idx] = 0;
                        }
                        else
                        {
                            double r = context.Random.NextDouble();
                            if (dist < mudR * (r * 0.1 + 0.95))
                            {
                                world.TileType[idx] = TileID.Mud;
                                if (num3 == firstIterNum3 && y > posY)
                                    world.Flags[idx] |= 1;

                                // Only retain MushroomUnsafe wall behind solid mud/shell, leaving open cavern air clear
                                if (dist < mudR * 0.92 && (world.Flags[idx] & 1) != 0)
                                    world.WallType[idx] = WallID.MushroomUnsafe;
                                else if ((world.Flags[idx] & 1) == 0 && world.WallType[idx] == WallID.MushroomUnsafe)
                                    world.WallType[idx] = 0;
                            }
                        }
                    }
                }

                posX += velX;
                posY += velY;
                velX += context.Random.Next(-100, 110) * 0.005;
                velY += context.Random.Next(110) * -0.005;

                if (velX > -0.5 && velX < 0.5)
                    velX = velX < 0.0 ? -0.5 : 0.5;

                velX = Math.Clamp(velX, -0.5, 0.5);
                velY = Math.Clamp(velY, -0.5, 0.5);

                int baseX = (int)posX;
                int baseY = (int)posY;
                for (int k = 0; k < 2; k++)
                {
                    int rx = baseX + context.Random.Next(-20, 20);
                    int ry = baseY + context.Random.Next(0, 20);
                    if (world.InBounds(rx, ry) && !world.IsActive(rx, ry) && world.GetTileType(rx, ry) == TileID.Mud)
                    {
                        TileRunner(context, rx, ry, context.Random.Next(10, 20), context.Random.Next(10, 20),
                            TileID.Mud, addTile: false, speedX: 0.0, speedY: 2.0, noYChange: true, overRide: true);
                    }
                }
            }
        }
    }
}
