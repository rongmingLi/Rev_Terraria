using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        private static readonly (int x, int y)[] NeighborWallSamples =
        {
            (-2, 0), (2, 0), (0, -2), (0, 2), (-2, -2), (2, -2), (-2, 2), (2, 2)
        };

        private static void FinishNaturalBiomeTerrain(WorldGenerationContext context)
        {
            if (context.SkyblockWorldGen) return;
            var world = context.World;
            int bottom = Math.Min(context.UnderworldY, world.Height - 3);
            for (int x = 3; x < world.Width - 3; x++)
            {
                for (int y = 3; y < bottom; y++)
                {
                    int index = world.Index(x, y);
                    ushort wall = world.WallType[index];
                    if (wall != WallID.DirtUnsafe && wall != WallID.GrassUnsafe &&
                        (wall < WallID.DirtUnsafe1 || wall > WallID.DirtUnsafe4))
                        continue;

                    ushort replacement = BiomeWallAt(world, x, y);
                    if (replacement == 0 && !world.IsActive(x, y))
                    {
                        replacement = FindSupportedCaveWall(world, x, y);
                        // Leave Glowing Mushroom open cavern air clear so Background_63/65 shows through cleanly
                        if (replacement == WallID.MushroomUnsafe)
                            replacement = 0;
                    }
                    if (replacement != 0)
                        world.SetWall(x, y, replacement);
                }
            }

            ScatterShallowMetal(context);
            ScatterEvilHostOre(context, bottom);
        }

        private static ushort FindSupportedCaveWall(WorldMap world, int x, int y)
        {
            Span<ushort> candidates = stackalloc ushort[8];
            for (int i = 0; i < NeighborWallSamples.Length; i++)
            {
                var (dx, dy) = NeighborWallSamples[i];
                candidates[i] = BiomeWallAt(world, x + dx, y + dy);
            }

            for (int i = 0; i < candidates.Length - 2; i++)
            {
                ushort candidate = candidates[i];
                if (candidate == 0) continue;
                int matches = 1;
                for (int j = i + 1; j < candidates.Length; j++)
                    if (candidates[j] == candidate && ++matches >= 3)
                        return candidate;
            }
            return 0;
        }

        private static ushort BiomeWallAt(WorldMap world, int x, int y)
        {
            if (!world.IsActive(x, y)) return 0;
            return world.GetTileType(x, y) switch
            {
                TileID.SnowBlock => WallID.SnowWallUnsafe,
                TileID.IceBlock => WallID.IceUnsafe,
                TileID.HardenedSand => WallID.HardenedSand,
                TileID.Sandstone => WallID.Sandstone,
                TileID.JungleGrass => WallID.JungleUnsafe,
                TileID.MushroomGrass => WallID.MushroomUnsafe,
                TileID.Ebonstone or TileID.CorruptIce => WallID.EbonstoneUnsafe,
                TileID.CorruptGrass or TileID.CorruptJungleGrass => WallID.CorruptGrassUnsafe,
                TileID.CorruptHardenedSand or TileID.Ebonsand => WallID.CorruptHardenedSand,
                TileID.CorruptSandstone => WallID.CorruptSandstone,
                TileID.Crimstone or TileID.FleshIce => WallID.CrimstoneUnsafe,
                TileID.CrimsonGrass or TileID.CrimsonJungleGrass => WallID.CrimsonGrassUnsafe,
                TileID.CrimsonHardenedSand or TileID.Crimsand => WallID.CrimsonHardenedSand,
                TileID.CrimsonSandstone => WallID.CrimsonSandstone,
                _ => 0
            };
        }

        private static void ScatterEvilHostOre(WorldGenerationContext context, int bottom)
        {
            var world = context.World;
            int top = Math.Max(5, (int)context.WorldSurfaceLow);
            if (context.RemixWorldGen || bottom <= top + 3) return;
            var rng = new GenerationRandom(unchecked(context.Seed ^ 0x3A71B65D));
            int remaining = Math.Max(1, world.Width * world.Height / 145000);
            int attempts = remaining * 220;
            while (remaining > 0 && attempts-- > 0)
            {
                int x = rng.Next(5, world.Width - 5);
                int y = rng.Next(top + 2, bottom - 2);
                if (!world.IsActive(x, y)) continue;
                ushort host = world.GetTileType(x, y);
                ushort ore = host switch
                {
                    TileID.Ebonstone => TileID.Demonite,
                    TileID.Crimstone => TileID.Crimtane,
                    _ => 0
                };
                if (ore == 0) continue;
                StampOrePocket(world, x, y, host, ore, rng.Next(1, 3));
                remaining--;
            }
        }

        private static void ScatterShallowMetal(WorldGenerationContext context)
        {
            if (context.RemixWorldGen || context.NoSurfaceSecretSeed || context.SurfaceIsInSpaceSecretSeed) return;
            var world = context.World;
            int bottom = Math.Min(context.WorldSurface - 2, context.UnderworldY - 2);
            int top = Math.Max(5, bottom - 28);
            if (bottom <= top) return;

            var rng = new GenerationRandom(unchecked(context.Seed ^ 0x09F29CE3));
            int pocketLimit = Math.Max(1, world.Width / 500);
            int remaining = pocketLimit;
            for (int attempt = 0; attempt < pocketLimit * 24 && remaining > 0; attempt++)
            {
                int x = rng.Next(5, world.Width - 5);
                int y = rng.Next(top, bottom);
                if (!world.IsActive(x, y) || world.GetTileType(x, y) != TileID.Stone) continue;
                StampOrePocket(world, x, y, TileID.Stone,
                    (ushort)(remaining % 4 == 0 ? context.GoldTile : context.SilverTile), radius: 1);
                remaining--;
            }
        }

        private static void StampOrePocket(WorldMap world, int x, int y, ushort host, ushort ore, int radius)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                int reach = radius - Math.Abs(dx);
                for (int dy = -reach; dy <= reach; dy++)
                {
                    int tx = x + dx, ty = y + dy;
                    if (world.IsActive(tx, ty) && world.GetTileType(tx, ty) == host)
                        world.SetTile(tx, ty, ore);
                }
            }
        }
    }
}
