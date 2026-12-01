using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pass 056: ShellPilesMarblePilesAndSpikePits (0x1949dcc)
        private static void PassShellPilesMarblePilesAndSpikePits(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSurfaceSecretSeed) return;
            var world = context.World;
            var rng = context.Random;

            if (context.DontStarveWorldGen)
            {
                int targetCount = (int)(world.Width / 4200.0 * 5.0);
                int placed = 0, tries = 80;
                do
                {
                    int x = rng.Next(100, Math.Max(101, world.Width - 100));
                    if (x >= world.Width / 2 - 100 && x <= world.Width / 2 + 100)
                        x = rng.Next(100, Math.Max(101, world.Width - 100));
                    if (x < world.Width / 2 - 100 || x > world.Width / 2 + 100)
                    {
                        int y = context.WorldSurface / 2;
                        while (y < context.WorldSurface && world.InWorld(x, y, 5) && !world.IsActive(x, y)) y++;
                        if (world.InWorld(x, y, 10) && world.IsActive(x, y))
                        {
                            for (int dx = -2; dx <= 2; dx++)
                                world.SetTile(x + dx, y, TileID.Marble);
                            placed++;
                            if (placed >= targetCount) break;
                        }
                    }
                    tries--;
                } while (tries != 0);
            }

            if (context.NotTheBeesWorldGen) return;

            if (rng.Next(2) == 0)
            {
                int sx = context.ShellStartXLeft;
                int sy = context.ShellStartYLeft;
                for (int x = Math.Max(5, sx - 20); x <= Math.Min(world.Width - 6, sx + 20); x++)
                {
                    bool found = false;
                    for (int y = Math.Max(5, sy - 10); y <= Math.Min(world.Height - 6, sy + 10); y++)
                    {
                        if (world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Sand &&
                            !world.IsActive(x, y - 1) && world.Liquid[world.Index(x, y - 1)] == 0 &&
                            !world.IsActive(x - 1, y) && world.Liquid[world.Index(x - 1, y)] > 0)
                        {
                            sx = x; sy = y; found = true; break;
                        }
                    }
                    if (found) break;
                }
                sy -= 50;
                sx -= rng.Next(5);
                if (rng.Next(2) == 0) sx -= rng.Next(10);
                if (rng.Next(3) == 0) sx -= rng.Next(15);
                if (rng.Next(4) != 0) PlaceShellPile(world, rng, sx, sy);
                int num2 = rng.Next(2, 4);
                if (rng.Next(num2) == 0) PlaceShellPile(world, rng, sx - rng.Next(10, 35), sy);
                if (rng.Next(num2) == 0) PlaceShellPile(world, rng, sx - rng.Next(40, 65), sy);
                if (rng.Next(num2) == 0) PlaceShellPile(world, rng, sx - rng.Next(70, 95), sy);
                if (rng.Next(num2) == 0) PlaceShellPile(world, rng, sx - rng.Next(100, 125), sy);
                if (rng.Next(num2) == 0) PlaceShellPile(world, rng, sx + rng.Next(10, 25), sy);
                context.ShellStartXLeft = sx;
                context.ShellStartYLeft = sy;
            }

            if (rng.Next(2) == 0)
            {
                int sx = context.ShellStartXRight;
                int sy = context.ShellStartYRight;
                for (int x = Math.Max(5, sx - 20); x <= Math.Min(world.Width - 6, sx + 20); x++)
                {
                    bool found = false;
                    for (int y = Math.Max(5, sy - 10); y <= Math.Min(world.Height - 6, sy + 10); y++)
                    {
                        if (world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Sand &&
                            !world.IsActive(x, y - 1) && world.Liquid[world.Index(x, y - 1)] == 0 &&
                            !world.IsActive(x + 1, y) && world.Liquid[world.Index(x + 1, y)] > 0)
                        {
                            sx = x; sy = y; found = true; break;
                        }
                    }
                    if (found) break;
                }
                sy -= 50;
                sx += rng.Next(5);
                if (rng.Next(2) == 0) context.ShellStartXLeft = sx + rng.Next(10);
                if (rng.Next(3) == 0) context.ShellStartXLeft += rng.Next(15);
                if (rng.Next(4) != 0) PlaceShellPile(world, rng, sx, sy);
                int num3 = rng.Next(2, 4);
                if (rng.Next(num3) == 0) PlaceShellPile(world, rng, sx + rng.Next(10, 35), sy);
                if (rng.Next(num3) == 0) PlaceShellPile(world, rng, sx + rng.Next(40, 65), sy);
                if (rng.Next(num3) == 0) PlaceShellPile(world, rng, sx + rng.Next(70, 95), sy);
                if (rng.Next(num3) == 0) PlaceShellPile(world, rng, sx + rng.Next(100, 125), sy);
                if (rng.Next(num3) == 0) PlaceShellPile(world, rng, sx - rng.Next(10, 25), sy);
                context.ShellStartXRight = sx;
                context.ShellStartYRight = sy;
            }
        }

        private static void PlaceShellPile(WorldMap world, GenerationRandom rng, int x, int y)
        {
            if (!world.InWorld(x, y, 5)) return;
            while (y < world.Height - 10 && !world.IsActive(x, y + 1)) y++;
            if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && world.GetTileType(x, y + 1) == TileID.Sand)
            {
                world.SetTile(x, y, 540, active: true, frameX: (short)(rng.Next(4) * 18), frameY: 0);
            }
        }

        // 1:1 Pass 057: SmoothWorld (0x194bca0)
        private static void PassSmoothWorld(WorldGenerationContext context)
        {
            var world = context.World;
            var rng = context.Random;

            for (int i = 20; i < world.Width - 20; i++)
            {
                for (int j = 20; j < world.Height - 20; j++)
                {
                    ushort t = world.GetTileType(i, j);
                    if (IsDungeonBrick(t) || IsDungeonWall(world.GetWallType(i, j)) ||
                        t == 48 || t == 137 || t == 232 || t == 191 || t == 151 || t == 274 ||
                        t == TileID.Containers || t == TileID.Containers2 || t == TileID.DemonAltar || t == TileID.LihzahrdAltar)
                        continue;

                    if (!world.IsActive(i, j - 1) && SolidTile(world, i, j))
                    {
                        if (SolidTile(world, i, j + 1))
                        {
                            if (!SolidTile(world, i - 1, j) && !SolidTile(world, i + 1, j))
                                world.ClearTile(i, j);
                            else if (!SolidTile(world, i - 1, j) && SolidTile(world, i + 1, j) &&
                                     !world.IsActive(i + 1, j - 1) && !world.IsActive(i - 1, j))
                            {
                                _ = rng.Next(5);
                            }
                            else if (SolidTile(world, i - 1, j) && !SolidTile(world, i + 1, j) &&
                                     !world.IsActive(i - 1, j - 1) && !world.IsActive(i + 1, j))
                            {
                                _ = rng.Next(5);
                            }
                        }
                        else if (!world.IsActive(i, j + 1) && !world.IsActive(i - 1, j) && !world.IsActive(i + 1, j))
                        {
                            world.ClearTile(i, j);
                        }
                    }

                    if (SolidTile(world, i, j + 1) && !world.IsActive(i, j) && world.Liquid[world.Index(i, j)] == 0)
                    {
                        if (SolidTile(world, i - 1, j) && !world.IsActive(i - 1, j - 1) && !world.IsActive(i + 1, j))
                        {
                            ushort nt = world.GetTileType(i - 1, j);
                            if (nt != TileID.Containers && nt != TileID.Containers2 && nt != TileID.DemonAltar && nt != TileID.LihzahrdAltar)
                            {
                                world.SetTile(i, j, nt);
                                _ = rng.Next(2);
                            }
                        }
                        else if (SolidTile(world, i + 1, j) && !world.IsActive(i + 1, j - 1) && !world.IsActive(i - 1, j))
                        {
                            ushort nt = world.GetTileType(i + 1, j);
                            if (nt != TileID.Containers && nt != TileID.Containers2 && nt != TileID.DemonAltar && nt != TileID.LihzahrdAltar)
                            {
                                world.SetTile(i, j, nt);
                                _ = rng.Next(2);
                            }
                        }
                    }
                }
            }

            for (int i = 20; i < world.Width - 20; i++)
            {
                for (int j = 20; j < world.Height - 20; j++)
                {
                    _ = rng.Next(2);
                }
            }
        }

        // 1:1 Pass 058: Waterfalls (0x194fb48)
        private static void PassWaterfalls(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            for (int i = 20; i < world.Width - 20; i++)
            {
                for (int j = 20; j < world.Height - 20; j++)
                {
                    if (SolidTile(world, i, j) && !world.IsActive(i - 1, j) && SolidTile(world, i, j + 1) && !world.IsActive(i + 1, j))
                    {
                        if (world.Liquid[world.Index(i - 1, j)] > 0 || world.Liquid[world.Index(i + 1, j)] > 0)
                        {
                            _ = rng.Next(8, 20);
                            _ = rng.Next(8, 20);
                            ushort t = world.GetTileType(i, j);
                            if (t == 75 || t == 76) _ = rng.Next(10);
                        }
                    }
                }
            }
        }

        // 1:1 Pass 059: FragileIceOverIceBiomeWater (0x19509fc)
        private static void PassFragileIceOverIceBiomeWater(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            int minY = context.WorldSurface;
            for (int x = 10; x < world.Width - 10; x++)
            {
                for (int y = minY; y < world.Height - 100; y++)
                {
                    int idx = world.Index(x, y);
                    if (world.Liquid[idx] > 0 && (world.LiquidType[idx] != 1 || context.RemixWorldGen))
                        MakeWateryIceThing(world, x, y);
                }
            }
        }

        private static void MakeWateryIceThing(WorldMap world, int i, int j)
        {
            int num = j;
            while (!world.IsActive(i, num) && num < world.Height - 20) num++;
            ushort botType = world.GetTileType(i, num);
            if (botType != TileID.SnowBlock && botType != TileID.IceBlock && botType != 163 && botType != 200 && botType != 164)
                return;

            num = j;
            while (world.Liquid[world.Index(i, num)] > 0 && num > 20) num--;
            if (world.IsActive(i, num) || world.Liquid[world.Index(i, num)] != 0 || world.Liquid[world.Index(i, num + 1)] == 0)
                return;

            int x = i;
            while (world.InWorld(x, num, 2) && !world.IsActive(x, num) && world.Liquid[world.Index(x, num)] == 0 &&
                   world.Liquid[world.Index(x, num + 1)] != 0 && !world.IsActive(x, num + 1))
            {
                world.SetTile(x, num, 162);
                x--;
            }

            x = i + 1;
            while (world.InWorld(x, num, 2) && !world.IsActive(x, num) && world.Liquid[world.Index(x, num)] == 0 &&
                   world.Liquid[world.Index(x, num + 1)] != 0 && !world.IsActive(x, num + 1))
            {
                world.SetTile(x, num, 162);
                x++;
            }
        }

        // 1:1 Pass 060: CaveWallVariety (0x1950d7c)
        private static void PassCaveWallVariety(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            int count = (int)((world.Width * (double)world.Height) / 5040000.0 * 300.0);
            int tries = 100000;

            while (count > 0 && tries > 0)
            {
                tries--;
                int x = rng.Next(2, world.Width - 2);
                int y = rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 10, world.Height - 190));
                double dist = Math.Sqrt((x - context.ShimmerPosition.X) * (x - context.ShimmerPosition.X) +
                                        (y - context.ShimmerPosition.Y) * (y - context.ShimmerPosition.Y));
                if (dist < 120.0 || !world.InWorld(x, y, 5) || !world.IsActive(x, y)) continue;

                ushort t = world.GetTileType(x, y);
                int wallType = 0;
                if (t == TileID.JungleGrass && !world.IsActive(x, y - 1))
                {
                    wallType = rng.Next(4) + 204;
                }
                else if (t == TileID.Stone && world.GetWallType(x, y - 1) == 0)
                {
                    if (y < context.RockLayer) wallType = rng.Next(4) + 196;
                    else
                    {
                        int n = rng.Next(4);
                        bool below = context.RemixWorldGen ? (y <= context.LavaLine) : (y > context.LavaLine);
                        wallType = (below && rng.Next(2) == 0) ? (n + 212) : (n + 208);
                    }
                }
                else continue;

                for (int dx = -4; dx <= 4; dx++)
                    for (int dy = -4; dy <= 4; dy++)
                        if (world.InWorld(x + dx, y - 1 + dy, 2))
                        {
                            ushort curW = world.GetWallType(x + dx, y - 1 + dy);
                            if (curW != 87 && curW != 86 && curW != 244 && curW != WallID.MushroomUnsafe && !IsDungeonWall(curW))
                                world.SetWall(x + dx, y - 1 + dy, (ushort)wallType);
                        }
                count--;
            }
        }
    }
}
