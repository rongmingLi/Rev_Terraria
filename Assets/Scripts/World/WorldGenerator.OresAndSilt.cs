using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 DirtToMud (0x1929cac..0x192a0a8) — Stage 027
        private static void PassDirtToMud(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            double count = (double)(world.Width * world.Height) * 0.001;
            if (count <= 0.0) return;

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(0, world.Width);
                int y = context.RemixWorldGen
                    ? rng.Next(context.WorldSurface, (int)context.RockLayerLow)
                    : rng.Next((int)context.RockLayerLow, world.Height);
                TileRunner(context, x, y, rng.Next(2, 6), rng.Next(2, 40), TileID.Mud, false, 0.0, 0.0, false, true, TileID.Sand);
            }
        }

        // 1:1 Silt (0x192a0ac..0x192aad8) — Stage 028
        private static void PassSilt(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            int count1 = (int)(world.Width * world.Height * 0.0001f);
            for (int i = 0; i < count1; i++)
            {
                int x = rng.Next(0, world.Width);
                int y = rng.Next((int)context.RockLayerHigh, world.Height);
                if (context.RemixWorldGen)
                    y = rng.Next(context.WorldSurface, (int)context.RockLayer);

                ushort wall = world.GetWallType(x, y);
                if (wall != 187 && wall != 216)
                    TileRunner(context, x, y, rng.Next(5, 12), rng.Next(15, 50), TileID.Silt, false, 0.0, 0.0, false, true, -1);
            }

            int count2 = (int)(world.Width * world.Height * 0.0005f);
            for (int i = 0; i < count2; i++)
            {
                int x = rng.Next(0, world.Width);
                int y = rng.Next((int)context.RockLayerHigh, world.Height);
                if (context.RemixWorldGen)
                    y = rng.Next(context.WorldSurface, (int)context.RockLayer);

                ushort wall = world.GetWallType(x, y);
                if (wall != 187 && wall != 216)
                    TileRunner(context, x, y, rng.Next(2, 5), rng.Next(2, 5), TileID.Silt, false, 0.0, 0.0, false, true, -1);
            }
        }

        // Stage 029: Distribute metal veins by depth.
        private static void PassOresAndShinies(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            int oreFloor = context.RemixWorldGen ? maxTilesY : context.UnderworldY;
            int DeepY(double top) => rng.Next(Math.Clamp((int)top, 1, oreFloor - 1), oreFloor);
            void Vein(int x, int y, int strength, int steps, int type)
            {
                bool higherGrade = type is TileID.Silver or TileID.Tungsten or TileID.Gold or TileID.Platinum;
                int minimum = higherGrade && !context.RemixWorldGen ? context.WorldSurface : 1;
                TileRunner(context, x, y, strength, steps, type, minWriteY: minimum, maxWriteY: oreFloor);
            }

            if (context.RemixWorldGen)
            {
                int copper1Count = (int)(maxTilesX * maxTilesY * 6E-05f);
                for (int i = 0; i < copper1Count; i++)
                {
                    if (context.DrunkWorldGen) context.CopperTile = rng.Next(2) == 0 ? TileID.Copper : TileID.Tin;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceLow, (int)context.WorldSurfaceHigh), rng.Next(3, 6), rng.Next(2, 6), context.CopperTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 8E-05); i++)
                {
                    if (context.DrunkWorldGen) context.CopperTile = rng.Next(2) == 0 ? TileID.Copper : TileID.Tin;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceHigh, (int)context.RockLayerHigh), rng.Next(3, 7), rng.Next(3, 7), context.CopperTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.0002); i++)
                {
                    if (context.DrunkWorldGen) context.CopperTile = rng.Next(2) == 0 ? TileID.Copper : TileID.Tin;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.RockLayerLow, maxTilesY), rng.Next(4, 9), rng.Next(4, 8), context.CopperTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 3E-05); i++)
                {
                    if (context.DrunkWorldGen) context.IronTile = rng.Next(2) == 0 ? TileID.Iron : TileID.Lead;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceLow, (int)context.WorldSurfaceHigh), rng.Next(3, 7), rng.Next(2, 5), context.IronTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 8E-05); i++)
                {
                    if (context.DrunkWorldGen) context.IronTile = rng.Next(2) == 0 ? TileID.Iron : TileID.Lead;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceHigh, (int)context.RockLayerHigh), rng.Next(3, 6), rng.Next(3, 6), context.IronTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.0002); i++)
                {
                    if (context.DrunkWorldGen) context.IronTile = rng.Next(2) == 0 ? TileID.Iron : TileID.Lead;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.RockLayerLow, maxTilesY), rng.Next(4, 9), rng.Next(4, 8), context.IronTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 2.6E-05); i++)
                {
                    if (context.DrunkWorldGen) context.SilverTile = rng.Next(2) == 0 ? TileID.Silver : TileID.Tungsten;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.RockLayer - 100, maxTilesY - 250), rng.Next(3, 6), rng.Next(3, 6), context.SilverTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.00015); i++)
                {
                    if (context.DrunkWorldGen) context.SilverTile = rng.Next(2) == 0 ? TileID.Silver : TileID.Tungsten;
                    Vein(rng.Next(0, maxTilesX), rng.Next(context.WorldSurface, (int)context.RockLayer), rng.Next(4, 9), rng.Next(4, 8), context.SilverTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.00012); i++)
                {
                    if (context.DrunkWorldGen) context.GoldTile = rng.Next(2) == 0 ? TileID.Gold : TileID.Platinum;
                    Vein(rng.Next(0, maxTilesX), rng.Next(context.WorldSurface, (int)context.RockLayer), rng.Next(4, 8), rng.Next(4, 8), context.GoldTile);
                }
                if (!context.NoSurfaceSecretSeed && !context.SurfaceIsInSpaceSecretSeed)
                {
                    for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.00017); i++)
                    {
                        if (context.DrunkWorldGen) context.SilverTile = rng.Next(2) == 0 ? TileID.Silver : TileID.Tungsten;
                        Vein(rng.Next(0, maxTilesX), rng.Next(0, (int)context.WorldSurfaceLow), rng.Next(4, 9), rng.Next(4, 8), context.SilverTile);
                    }
                    for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.00012); i++)
                    {
                        if (context.DrunkWorldGen) context.GoldTile = rng.Next(2) == 0 ? TileID.Gold : TileID.Platinum;
                        Vein(rng.Next(0, maxTilesX), rng.Next(0, (int)context.WorldSurfaceLow - 20), rng.Next(4, 8), rng.Next(4, 8), context.GoldTile);
                    }
                }
                if (context.DrunkWorldGen)
                {
                    for (int i = 0; i < (int)(maxTilesX * maxTilesY * 2.25E-05 * 0.5); i++)
                        Vein(rng.Next(0, maxTilesX), rng.Next((int)context.RockLayer, maxTilesY), rng.Next(3, 6), rng.Next(4, 8), TileID.Crimtane);
                    for (int i = 0; i < (int)(maxTilesX * maxTilesY * 2.25E-05 * 0.5); i++)
                        Vein(rng.Next(0, maxTilesX), rng.Next((int)context.RockLayer, maxTilesY), rng.Next(3, 6), rng.Next(4, 8), TileID.Demonite);
                }
                int evilTile = world.IsCrimson ? TileID.Crimtane : TileID.Demonite;
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 4.25E-05); i++)
                    Vein(rng.Next(0, maxTilesX), rng.Next(context.WorldSurface, (int)context.RockLayer), rng.Next(3, 6), rng.Next(4, 8), evilTile);
            }
            else
            {
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 6E-05); i++)
                {
                    if (context.DrunkWorldGen) context.CopperTile = rng.Next(2) == 0 ? TileID.Copper : TileID.Tin;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceLow, (int)context.WorldSurfaceHigh), rng.Next(3, 6), rng.Next(2, 6), context.CopperTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 8E-05); i++)
                {
                    if (context.DrunkWorldGen) context.CopperTile = rng.Next(2) == 0 ? TileID.Copper : TileID.Tin;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceHigh, (int)context.RockLayerHigh), rng.Next(3, 7), rng.Next(3, 7), context.CopperTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.0002); i++)
                {
                    if (context.DrunkWorldGen) context.CopperTile = rng.Next(2) == 0 ? TileID.Copper : TileID.Tin;
                    Vein(rng.Next(0, maxTilesX), DeepY(context.RockLayerLow), rng.Next(4, 9), rng.Next(4, 8), context.CopperTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 3E-05); i++)
                {
                    if (context.DrunkWorldGen) context.IronTile = rng.Next(2) == 0 ? TileID.Iron : TileID.Lead;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceLow, (int)context.WorldSurfaceHigh), rng.Next(3, 7), rng.Next(2, 5), context.IronTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 8E-05); i++)
                {
                    if (context.DrunkWorldGen) context.IronTile = rng.Next(2) == 0 ? TileID.Iron : TileID.Lead;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceHigh, (int)context.RockLayerHigh), rng.Next(3, 6), rng.Next(3, 6), context.IronTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.0002); i++)
                {
                    if (context.DrunkWorldGen) context.IronTile = rng.Next(2) == 0 ? TileID.Iron : TileID.Lead;
                    Vein(rng.Next(0, maxTilesX), DeepY(context.RockLayerLow), rng.Next(4, 9), rng.Next(4, 8), context.IronTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 2.6E-05); i++)
                {
                    if (context.DrunkWorldGen) context.SilverTile = rng.Next(2) == 0 ? TileID.Silver : TileID.Tungsten;
                    Vein(rng.Next(0, maxTilesX), rng.Next((int)context.WorldSurfaceHigh, (int)context.RockLayerHigh), rng.Next(3, 6), rng.Next(3, 6), context.SilverTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.000205); i++)
                {
                    if (context.DrunkWorldGen) context.SilverTile = rng.Next(2) == 0 ? TileID.Silver : TileID.Tungsten;
                    Vein(rng.Next(0, maxTilesX), DeepY(context.RockLayerLow), rng.Next(4, 9), rng.Next(4, 8), context.SilverTile);
                }
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 0.000155); i++)
                {
                    if (context.DrunkWorldGen) context.GoldTile = rng.Next(2) == 0 ? TileID.Gold : TileID.Platinum;
                    Vein(rng.Next(0, maxTilesX), DeepY(context.RockLayerLow), rng.Next(4, 8), rng.Next(4, 8), context.GoldTile);
                }
                if (context.DrunkWorldGen)
                {
                    for (int i = 0; i < (int)(maxTilesX * maxTilesY * 2.25E-05 * 0.5); i++)
                        Vein(rng.Next(0, maxTilesX), DeepY(context.RockLayer), rng.Next(3, 6), rng.Next(4, 8), TileID.Crimtane);
                    for (int i = 0; i < (int)(maxTilesX * maxTilesY * 2.25E-05 * 0.5); i++)
                        Vein(rng.Next(0, maxTilesX), DeepY(context.RockLayer), rng.Next(3, 6), rng.Next(4, 8), TileID.Demonite);
                }
                int evilTile = world.IsCrimson ? TileID.Crimtane : TileID.Demonite;
                for (int i = 0; i < (int)(maxTilesX * maxTilesY * 2.25E-05); i++)
                    Vein(rng.Next(0, maxTilesX), DeepY(context.RockLayer), rng.Next(3, 6), rng.Next(4, 8), evilTile);
            }
        }

        // 1:1 Webs (0x192fd28..0x19305a8) — Stage 030
        private static void PassWebs(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            var rng = context.Random;
            int count = (int)((double)(world.Width * world.Height) * 0.0006);
            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(20, world.Width - 20);
                int y = rng.Next((int)context.WorldSurfaceHigh, world.Height - 20);
                if (i < context.NumMCaves)
                {
                    x = context.MCaveX[i];
                    y = context.MCaveY[i];
                }

                if (world.IsActive(x, y)) continue;
                if (y <= context.WorldSurface && world.GetWallType(x, y) == 0) continue;

                while (!world.IsActive(x, y) && y > context.WorldSurfaceLow)
                    y--;
                y++;

                int dir = rng.Next(2) == 0 ? -1 : 1;
                while (x >= 11 && !world.IsActive(x, y) && x < world.Width - 10)
                    x += dir;
                x -= dir;

                if (y <= context.WorldSurface && world.GetWallType(x, y) == 0) continue;

                TileRunner(context, x, y, rng.Next(4, 11), rng.Next(2, 4), TileID.Cobweb, true, dir, -1.0, false, false, -1);
            }
        }

        // 1:1 StoneToIceAndSiltPlusMudIntoSlush (0x193b010..0x193b704) — Stage 034
        private static void PassStoneToIceAndSiltPlusMudIntoSlush(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;

            var world = context.World;
            ushort replaceType = (context.SurfaceIsDesertSecretSeed && context.NoSurfaceSecretSeed) ? TileID.Sand : TileID.Slush;
            for (int y = context.SnowTop; y < context.SnowBottom; y++)
            {
                int minX = context.SnowMinX[y];
                int maxX = context.SnowMaxX[y];
                for (int x = minX; x < maxX; x++)
                {
                    int idx = world.Index(x, y);
                    ushort t = world.TileType[idx];
                    if (t == TileID.Stone)
                    {
                        world.TileType[idx] = TileID.IceBlock;
                    }
                    else if (t == TileID.Mud)
                    {
                        bool allow = true;
                        for (int nx = x - 3; nx <= x + 3 && allow; nx++)
                        {
                            for (int ny = y - 3; ny <= y + 3; ny++)
                            {
                                if (world.IsActive(nx, ny))
                                {
                                    ushort nt = world.GetTileType(nx, ny);
                                    if (nt == TileID.JungleGrass || nt == 70 || nt == 71 || nt == 72)
                                    {
                                        allow = false;
                                        break;
                                    }
                                }
                            }
                        }
                        if (allow)
                            world.TileType[idx] = replaceType;
                    }
                    else if (t == TileID.Silt)
                    {
                        world.TileType[idx] = replaceType;
                    }
                }
            }
        }
    }
}
