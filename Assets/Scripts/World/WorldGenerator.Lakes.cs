using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static ushort WallTypeToTerrainTileType(ushort wall)
        {
            switch (wall)
            {
                case 1:
                case 54:
                case 55:
                case 56:
                case 57:
                case 58:
                case 60:
                case 61:
                case 62:
                case 63:
                case 170:
                case 171:
                    return TileID.Stone;
                case 15:
                case 64:
                case 204:
                case 205:
                case 206:
                case 207:
                    return TileID.Mud;
                case 40:
                    return TileID.SnowBlock;
                case 187:
                    return 396; // Sandstone
                case 216:
                    return 397; // HardenedSand
                default:
                    return TileID.Dirt;
            }
        }

        // 1:1 Lakes (0x1939fc4..0x193b00c) — Stage 033
        private static void PassLakes(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed)
                return;

            var world = context.World;
            var rng = context.Random;
            int count = rng.Next((int)(world.Width / 4200.0 * 3.0), (int)(world.Width / 4200.0 * 6.0));
            if (count < 1) return;

            for (int iter = 0; iter < count; iter++)
            {
                if (context.NumLakes >= context.MaxLakes - 1)
                    break;

                int x = 0;
                int tries = 0;
                int maxTries = world.Width >= 4 ? world.Width / 4 : 0;

                while (true)
                {
                    if (context.TenthAnniversaryWorldGen && !context.RemixWorldGen)
                    {
                        x = rng.Next((int)(world.Width * 0.15), (int)(world.Width * 0.85));
                        if (context.DontStarveWorldGen)
                        {
                            while (x > world.Width * 0.45 && x < world.Width * 0.55)
                                x = rng.Next((int)(world.Width * 0.15), (int)(world.Width * 0.85));
                        }
                    }
                    else
                    {
                        x = rng.Next(WorldGenerationContext.LakesBeachAvoidance, world.Width - WorldGenerationContext.LakesBeachAvoidance);
                        while (x > world.Width * 0.45 && x < world.Width * 0.55)
                            x = rng.Next(WorldGenerationContext.LakesBeachAvoidance, world.Width - WorldGenerationContext.LakesBeachAvoidance);
                    }

                    bool bad = false;
                    for (int l = 0; l < context.NumLakes; l++)
                    {
                        if (Math.Abs(x - context.LakeX[l]) < 150)
                        {
                            bad = true;
                            break;
                        }
                    }
                    for (int m = 0; m < context.NumMCaves && !bad; m++)
                    {
                        if (Math.Abs(x - context.MCaveX[m]) < 100)
                        {
                            bad = true;
                            break;
                        }
                    }
                    for (int t = 0; t < context.NumTunnels && !bad; t++)
                    {
                        if (Math.Abs(x - context.TunnelX[t]) < 100)
                        {
                            bad = true;
                            break;
                        }
                    }

                    int y = (int)context.WorldSurfaceLow - 20;
                    if (!bad)
                    {
                        while (!world.IsActive(x, y))
                        {
                            y++;
                            if (y >= context.WorldSurface && world.GetWallType(x, y) == 0)
                                break;
                        }
                        bool onSand = world.IsActive(x, y) ? world.GetTileType(x, y) == TileID.Sand : true;
                        if (onSand) bad = true;
                    }

                    if (!bad)
                    {
                        bool nearEvil = false;
                        for (int ex = x - 50; ex <= x + 50 && !nearEvil; ex++)
                        {
                            for (int ey = y - 50; ey <= y + 50; ey++)
                            {
                                if (world.InWorld(ex, ey))
                                {
                                    ushort et = world.GetTileType(ex, ey);
                                    if (et == TileID.Crimstone || et == TileID.Ebonstone)
                                    {
                                        nearEvil = true;
                                        break;
                                    }
                                }
                            }
                        }
                        if (nearEvil) bad = true;
                    }

                    int surfaceY = y - 20;
                    if (!bad)
                    {
                        bool hasWallOrTile = false;
                        for (int wx = x - 60; wx <= x + 60 && !hasWallOrTile; wx++)
                        {
                            if (world.IsActive(wx, surfaceY) || world.GetWallType(wx, surfaceY) != 0)
                                hasWallOrTile = true;
                        }
                        if (hasWallOrTile) bad = true;
                    }

                    if (!bad)
                    {
                        while (!(SolidTile(world, x - 20, surfaceY + 20) && SolidTile(world, x + 20, surfaceY + 20)))
                        {
                            surfaceY++;
                            if (surfaceY + 20 > context.WorldSurface - 45.0)
                            {
                                bad = true;
                                break;
                            }
                        }
                        if (!bad && surfaceY + 20 - y > 10)
                            bad = true;
                    }

                    if (!bad)
                    {
                        int solidCount = 0;
                        for (int sx = x - 60; sx <= x + 60; sx++)
                            for (int sy = surfaceY + 20; sy <= surfaceY + 140; sy++)
                                if (SolidTile(world, sx, sy))
                                    solidCount++;
                        if (solidCount < 11713) bad = true;
                    }

                    if (!bad && context.UndergroundDesertLocation.Width > 0)
                    {
                        var lakeRect = new GenerationArea(x - 8, surfaceY + 12, 16, 16);
                        if (lakeRect.Intersects(context.UndergroundDesertLocation))
                            bad = true;
                    }

                    if (!bad)
                    {
                        SonOfLakinater(context, x, surfaceY + 20, 1.0);
                        context.LakeX[context.NumLakes] = x;
                        context.NumLakes++;
                        break;
                    }

                    tries++;
                    if (tries > maxTries || maxTries < 2)
                        break;
                }
            }
        }

        // 1:1 SonOfLakinater (0x18e2020..0x18e392c)
        private static void SonOfLakinater(WorldGenerationContext context, int x, int y, double strengthMultiplier = 1.0)
        {
            var world = context.World;
            var rng = context.Random;

            byte liquidType = 0;
            if (rng.Next(3) == 0)
            {
                if (context.DrunkWorldGen && context.TenthAnniversaryWorldGen && context.RemixWorldGen && !context.NotTheBeesWorldGen)
                    liquidType = 3;
                else if (context.GetGoodWorldGen && (x < world.Width * 0.45 || x > world.Width * 0.55))
                    liquidType = 1;
            }

            double strength = (double)rng.Next(15, 31) * strengthMultiplier;
            double maxSteps = rng.Next(30, 61);
            if (rng.Next(5) == 0)
            {
                strength *= 1.3;
                maxSteps *= 1.3;
            }
            if (context.DrunkWorldGen)
            {
                strength *= 1.3;
                maxSteps *= 1.3;
            }

            double randDouble = rng.NextDouble();
            double velXChange;
            int initVelX;
            if (rng.Next(4) != 0)
            {
                velXChange = randDouble * 0.002;
                initVelX = rng.Next(-15, 16);
            }
            else
            {
                initVelX = rng.Next(-50, 51);
                velXChange = rng.NextDouble() * 0.004 + 0.001;
            }
            int initVelY = rng.Next(101);

            if (maxSteps <= 0.0 || strength <= 3.0)
                return;

            double posX = x, posY = y;
            double velX = initVelX * 0.01, velY = initVelY * 0.01;
            double stepsLeft = maxSteps;

            while (stepsLeft > 0.0 && strength > 3.0)
            {
                strength += rng.Next(11) * -0.1;

                int minX = Math.Max(0, (int)(posX - strength * 4.0));
                int maxX = Math.Min(world.Width, (int)(posX + strength * 4.0));
                int minY = Math.Max(0, (int)(posY - strength * 3.0));
                int maxY = Math.Min(world.Height, (int)(posY + strength * 2.0));

                stepsLeft -= 1.0;
                double progress = stepsLeft / maxSteps;
                double innerRadius = strength * 0.4;

                for (int i = minX; i < maxX; i++)
                {
                    double dxAbs = Math.Abs(i - posX);
                    double dxMin = dxAbs * 0.6;
                    double dxMax = dxAbs * 0.7;
                    double absXDist = Math.Abs(i - x);
                    double surfaceThreshold = absXDist * 0.3;
                    double falloff = maxX != x ? 1.0 - absXDist / (maxX - x) : 0.0;
                    falloff *= 2.3;
                    falloff *= falloff;
                    falloff *= falloff;

                    for (int j = minY; j < maxY; j++)
                    {
                        double dyAbs = Math.Abs(j - posY);
                        double dx = dxMin + (dxMax - dxMin) * progress;
                        double dy = dyAbs * 1.4 + (dyAbs * 5.0 - dyAbs * 1.4) * progress;
                        double dist = Math.Sqrt(dx * dx + dy * dy);

                        if (dist < innerRadius)
                        {
                            if (j >= y && (j > y + 1 || WillWaterPlacedHereStayPut(world, i, j)))
                            {
                                int liqIdx = world.Index(i, j);
                                world.Liquid[liqIdx] = 255;
                                world.LiquidType[liqIdx] = liquidType;
                            }

                            ushort oldType = world.GetTileType(i, j);
                            world.ClearTile(i, j);
                            if (oldType == TileID.Mud || oldType == TileID.JungleGrass)
                            {
                                SpreadGrass(context, i - 1, j, TileID.Mud, TileID.JungleGrass);
                                SpreadGrass(context, i + 1, j, TileID.Mud, TileID.JungleGrass);
                                SpreadGrass(context, i, j + 1, TileID.Mud, TileID.JungleGrass);
                            }
                        }
                        else if (j > y + 1 && dist < strength && world.Liquid[world.Index(i, j)] == 0)
                        {
                            if (dxAbs * 0.8 < strength &&
                                world.InWorld(i, j, 1) &&
                                !world.IsActive(i, j) &&
                                world.GetWallType(i, j) != 0 &&
                                world.GetWallType(i - 1, j) != 0 &&
                                world.GetWallType(i + 1, j) != 0 &&
                                world.GetWallType(i, j + 1) != 0)
                            {
                                world.SetTile(i, j, WallTypeToTerrainTileType(world.GetWallType(i, j)), active: true);
                            }
                        }
                        else if (stepsLeft == maxSteps - 1.0 &&
                                 j < y &&
                                 j > context.WorldSurfaceLow - 20.0 &&
                                 world.IsActive(i, j) &&
                                 !IsTileCloud(world.GetTileType(i, j)))
                        {
                            if (j < y + 5 &&
                                surfaceThreshold < innerRadius + falloff * Math.Abs(j - (y + 5)) * 0.5)
                            {
                                ushort oldType = world.GetTileType(i, j);
                                world.ClearTile(i, j);
                                if (oldType == TileID.Mud || oldType == TileID.JungleGrass)
                                {
                                    SpreadGrass(context, i - 1, j, TileID.Mud, TileID.JungleGrass);
                                    SpreadGrass(context, i + 1, j, TileID.Mud, TileID.JungleGrass);
                                    SpreadGrass(context, i, j + 1, TileID.Mud, TileID.JungleGrass);
                                }
                            }
                        }
                    }
                }

                posX += velX;
                posY += velY;
                int randX = rng.Next(-100, 101);
                int randY = rng.Next(-100, 101);
                velY = Math.Max((1.0 - progress) * 0.5, Math.Min(1.0, velY + randY * 0.01));
                if (stepsLeft <= 0.0) break;
                velX = Math.Max(-1.0, Math.Min(1.0, velX + randX * velXChange));
            }
        }
    }
}
