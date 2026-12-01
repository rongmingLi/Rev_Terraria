using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        // 1:1 Pass 067: SpiderCaves (0x195642c)
        private static void PassSpiderCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NoSpiderCavesActuallyNoSpiderCaves) return;
            var world = context.World;
            var rng = context.Random;

            int count = (int)(world.Width * 0.005);
            int maxTries = world.Width / 2;
            int minTiles = 500, maxTiles = 3500;

            if (context.NotTheBeesAndForTheWorthyNoCelebration)
            {
                count *= 2;
                maxTries = (int)(maxTries * 1.25f);
                minTiles = 1000;
                maxTiles = 5000;
            }
            else if (context.GetGoodWorldGen)
            {
                count *= 3;
            }

            int minY = (int)context.RockLayer + 30;
            int maxY = Math.Max(minY + 20, world.Height - 230);

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(200, Math.Max(201, world.Width - 200));
                int y = context.RemixWorldGen
                    ? rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 10, (int)context.RockLayer))
                    : rng.Next(minY, maxY);

                int tries = 0;
                while (tries < maxTries)
                {
                    if (world.InWorld(x, y, 25) && !world.IsActive(x, y))
                    {
                        for (int dx = -12; dx <= 12; dx++)
                            for (int dy = -12; dy <= 12; dy++)
                                if (world.InWorld(x + dx, y + dy, 5) && dx * dx + dy * dy <= 144)
                                {
                                    ushort w = world.GetWallType(x + dx, y + dy);
                                    if (!IsDungeonWall(w) && w != WallID.LihzahrdBrickUnsafe)
                                        world.SetWall(x + dx, y + dy, WallID.SpiderUnsafe);
                                }
                        break;
                    }
                    x = rng.Next(200, Math.Max(201, world.Width - 200));
                    y = context.RemixWorldGen
                        ? rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 10, (int)context.RockLayer))
                        : rng.Next(minY, maxY);
                    tries++;
                }
            }
            _ = minTiles; _ = maxTiles;
        }

        // 1:1 Pass 068: GemCaves (0x1956c5c)
        private static void PassGemCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen || context.NotTheBeesWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            double count = world.Width * 0.003;
            if (context.TenthAnniversaryWorldGen) count *= 1.5;

            int minY = (int)context.RockLayer + 30;
            int maxY = Math.Max(minY + 20, world.Height - 230);

            for (int i = 0; i < count; i++)
            {
                int x = rng.Next(200, Math.Max(201, world.Width - 200));
                int y = context.RemixWorldGen
                    ? rng.Next(context.WorldSurface + 30, Math.Max(context.WorldSurface + 40, (int)context.RockLayer - 30))
                    : rng.Next(minY, maxY);

                if (world.InWorld(x, y, 15))
                {
                    ushort gemTile = (ushort)(63 + rng.Next(6));
                    for (int dx = -6; dx <= 6; dx++)
                        for (int dy = -6; dy <= 6; dy++)
                            if (world.InWorld(x + dx, y + dy, 5) && world.IsActive(x + dx, y + dy) &&
                                world.GetTileType(x + dx, y + dy) == TileID.Stone && rng.Next(4) == 0)
                                world.SetTile(x + dx, y + dy, gemTile);
                }
            }
        }

        // 1:1 Pass 069: MossAndMossCaves (0x19572c0)
        private static void PassMossAndMossCaves(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            if (context.NotTheBeesWorldGen && !context.RemixWorldGen && !context.DontStarveWorldGen) return;
            var world = context.World;
            var rng = context.Random;

            RandMoss(context, false);

            int neonCount = world.Width / 2100;
            if (context.RemixWorldGen) neonCount = (int)(neonCount * 1.5);
            else if (context.TenthAnniversaryWorldGen) neonCount *= 2;

            for (int i = 0; i < neonCount; i++)
            {
                int x = rng.Next(100, Math.Max(101, world.Width - 100));
                int y = context.RemixWorldGen
                    ? rng.Next(context.WorldSurface, Math.Max(context.WorldSurface + 10, (int)context.RockLayer))
                    : rng.Next((int)(context.WorldSurface + context.RockLayer) / 2, Math.Max((int)(context.WorldSurface + context.RockLayer) / 2 + 10, context.WaterLine));
                double dist = Math.Sqrt((x - context.ShimmerPosition.X) * (x - context.ShimmerPosition.X) +
                                        (y - context.ShimmerPosition.Y) * (y - context.ShimmerPosition.Y));
                if (dist < 120.0) continue;
                for (int dx = -12; dx <= 12; dx++)
                    for (int dy = -12; dy <= 12; dy++)
                        if (world.InWorld(x + dx, y + dy, 5) && dx * dx + dy * dy <= 144 &&
                            world.IsActive(x + dx, y + dy) && world.GetTileType(x + dx, y + dy) == TileID.Stone)
                            world.SetTile(x + dx, y + dy, context.NeonMossType);
            }

            int caveCount = (int)(world.Width * 0.01);
            for (int l = 0; l < caveCount; l++)
            {
                int x = rng.Next(200, Math.Max(201, world.Width - 200));
                int y = rng.Next((int)(context.WorldSurface + context.RockLayer) / 2, Math.Max((int)(context.WorldSurface + context.RockLayer) / 2 + 10, context.WaterLine));
                SetMoss(context, x);
                if (world.InWorld(x, y, 10) && world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Stone)
                    world.SetTile(x, y, context.MossTile);
            }

            for (int m = 0; m < world.Width; m++)
            {
                int x = rng.Next(50, Math.Max(51, world.Width - 50));
                int y = rng.Next((int)(context.WorldSurface + context.RockLayer) / 2, Math.Max((int)(context.WorldSurface + context.RockLayer) / 2 + 10, context.LavaLine));
                if (world.InWorld(x, y, 5) && world.IsActive(x, y) && world.GetTileType(x, y) == TileID.Stone &&
                    (!world.IsActive(x - 1, y) || !world.IsActive(x + 1, y) || !world.IsActive(x, y - 1) || !world.IsActive(x, y + 1)))
                {
                    SetMoss(context, x);
                    world.SetTile(x, y, context.MossTile);
                }
            }
        }

        private static void RandMoss(WorldGenerationContext context, bool justSpecial)
        {
            var rng = context.Random;
            ushort[] neons = { 539, 536, 534, 625 };
            context.NeonMossType = neons[rng.Next(neons.Length)];
            if (justSpecial) return;
            context.MossType[0] = rng.Next(5);
            do { context.MossType[1] = rng.Next(5); } while (context.MossType[1] == context.MossType[0]);
            do { context.MossType[2] = rng.Next(5); } while (context.MossType[2] == context.MossType[0] || context.MossType[2] == context.MossType[1]);
        }

        private static void SetMoss(WorldGenerationContext context, int x)
        {
            int w = context.World.Width;
            int idx = x < w * 0.334 ? 0 : (x < w * 0.667 ? 1 : 2);
            context.MossWall = (ushort)(context.MossType[idx] + 54);
            context.MossTile = (ushort)(context.MossType[idx] + 179);
        }

        // 1:1 Pass 070: LihzahrdTemplePart2 (0x1959b84)
        private static void PassLihzahrdTemplePart2(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            var rng = context.Random;
            if (context.TLeft <= 0 || context.TRight <= context.TLeft) return;

            int traps = Math.Max(8, context.TRooms * 4);
            for (int i = 0; i < traps; i++)
            {
                int x = rng.Next(context.TLeft, context.TRight);
                int y = rng.Next(context.TTop, Math.Max(context.TTop + 1, context.TBottom));
                if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && world.GetWallType(x, y) == WallID.LihzahrdBrickUnsafe)
                {
                    if (SolidTile(world, x, y + 1))
                    {
                        ushort below = world.GetTileType(x, y + 1);
                        if (below == TileID.Containers || below == TileID.Containers2 || below == TileID.LihzahrdAltar) continue;
                        world.SetTile(x, y, 135, active: true, frameX: 0, frameY: 108); // Lihzahrd Pressure Plate
                        int tx = x + (rng.Next(2) == 0 ? -3 : 3);
                        if (world.InWorld(tx, y, 5) && world.GetWallType(tx, y) == WallID.LihzahrdBrickUnsafe &&
                            world.IsActive(tx, y) && world.GetTileType(tx, y) == TileID.LihzahrdBrick)
                        {
                            world.SetTile(tx, y, TileID.Traps, active: true, frameX: 0, frameY: (short)(18 * rng.Next(1, 5)));
                            int step = tx > x ? 1 : -1;
                            for (int wx = x; wx != tx + step; wx += step)
                                world.SetWire(wx, y, 1, true);
                        }
                    }
                }
            }

            // Wooden Spikes (232) inside Lihzahrd Temple rooms
            int spikes = Math.Max(16, context.TRooms * 8);
            for (int i = 0; i < spikes; i++)
            {
                int x = rng.Next(context.TLeft + 4, Math.Max(context.TLeft + 5, context.TRight - 4));
                int y = rng.Next(context.TTop + 4, Math.Max(context.TTop + 5, context.TBottom - 4));
                if (Math.Abs(x - context.LAltarX) < 6 && Math.Abs(y - context.LAltarY) < 5) continue;
                if (context.TempleEntrance?.Contains(world, x, y) == true) continue;
                if (world.InWorld(x, y, 5) && !world.IsActive(x, y) && world.GetWallType(x, y) == WallID.LihzahrdBrickUnsafe &&
                    (SolidTile(world, x, y + 1) || SolidTile(world, x, y - 1)))
                {
                    ushort below = world.IsActive(x, y + 1) ? world.GetTileType(x, y + 1) : (ushort)0;
                    if (below == TileID.Containers || below == TileID.Containers2 || below == TileID.LihzahrdAltar) continue;
                    world.SetTile(x, y, 232, active: true); // Wooden Spikes
                }
            }
        }
    }
}
