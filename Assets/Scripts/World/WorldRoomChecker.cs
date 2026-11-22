using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public struct RoomCheckResult
    {
        public bool IsValid;
        public string Reason;
        public int AreaTiles;
        public int HomeX;
        public int HomeY;
    }

    /// <summary>
    /// Vanilla-aligned NPC housing validation (WorldGen.StartRoomCheck / CheckRoom / RoomNeeds / ScoreRoom):
    /// - Enclosed solid/door/platform boundary (60..750 interior tiles)
    /// - Background walls covering interior tiles
    /// - Light source, flat surface furniture, comfort seating, and entrance door/platform
    /// - Low corruption/crimson evil score in surrounding region.
    /// </summary>
    public static class WorldRoomChecker
    {
        private const int MinRoomTiles = 60;
        private const int MaxRoomTiles = 750;

        public static RoomCheckResult CheckRoom(WorldMap world, int startX, int startY)
        {
            if (world == null || !world.InBounds(startX, startY))
                return Fail("无效位置");

            if (IsRoomBoundary(world, startX, startY))
                return Fail("请站在房屋内部空地上再检测");

            var visited = new HashSet<int>();
            var queue = new Queue<int>(128);
            var interior = new List<int>(128);

            int startIdx = world.Index(startX, startY);
            visited.Add(startIdx);
            queue.Enqueue(startIdx);

            bool escaped = false;
            bool hasLight = false;
            bool hasFlat = false;
            bool hasComfort = false;
            bool hasEntrance = false;
            int missingWall = 0;

            int minX = startX, maxX = startX, minY = startY, maxY = startY;

            while (queue.Count > 0)
            {
                int idx = queue.Dequeue();
                interior.Add(idx);
                if (interior.Count > MaxRoomTiles)
                {
                    escaped = true;
                    break;
                }

                int x = idx / world.Height;
                int y = idx % world.Height;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;

                if (!TileRules.IsValidHouseWall(world.GetWallType(x, y)))
                    missingWall++;

                if (world.IsActive(x, y))
                {
                    ushort t = world.GetTileType(x, y);
                    if (IsLightTile(t)) hasLight = true;
                    if (IsFlatSurfaceTile(t)) hasFlat = true;
                    if (IsComfortTile(t)) hasComfort = true;
                    if (IsEntranceTile(t)) hasEntrance = true;
                }

                // Check 4 neighbors; boundary tiles still count toward entrances (doors/platforms)
                TryExpand(world, x - 1, y, visited, queue, ref escaped, ref hasEntrance);
                TryExpand(world, x + 1, y, visited, queue, ref escaped, ref hasEntrance);
                TryExpand(world, x, y - 1, visited, queue, ref escaped, ref hasEntrance);
                TryExpand(world, x, y + 1, visited, queue, ref escaped, ref hasEntrance);
                if (escaped) break;
            }

            if (escaped)
                return Fail(VanillaLocalization.GetHousingInvalid());
            if (interior.Count < MinRoomTiles)
                return Fail(VanillaLocalization.GetHousingInvalid());
            if (missingWall > 4)
                return Fail($"{VanillaLocalization.GetHousingInvalid()}（缺少背景墙：{missingWall} 格）");

            var missingKeys = new List<string>(4);
            if (!hasLight) missingKeys.Add("HouseLightSource");
            if (!hasEntrance) missingKeys.Add("HouseDoor");
            if (!hasFlat) missingKeys.Add("HouseTable");
            if (!hasComfort) missingKeys.Add("HouseChair");
            if (missingKeys.Count > 0)
                return Fail(VanillaLocalization.FormatHousingMissing(missingKeys));

            int evilScore = CountEvilScore(world, minX - 25, maxX + 25, minY - 25, maxY + 25);
            if (evilScore >= 250)
                return Fail(VanillaLocalization.GetHousingCorrupted());

            if (!FindHomeStandSpot(world, interior, minX, maxX, out int homeX, out int homeY))
                return Fail(VanillaLocalization.GetHousingInvalid());

            return new RoomCheckResult
            {
                IsValid = true,
                Reason = VanillaLocalization.GetHousingValid(),
                AreaTiles = interior.Count,
                HomeX = homeX,
                HomeY = homeY
            };
        }

        private static void TryExpand(WorldMap world, int nx, int ny, HashSet<int> visited, Queue<int> queue, ref bool escaped, ref bool hasEntrance)
        {
            if (!world.InBounds(nx, ny))
            {
                escaped = true;
                return;
            }

            if (world.IsActive(nx, ny) && IsEntranceTile(world.GetTileType(nx, ny)))
                hasEntrance = true;

            if (IsRoomBoundary(world, nx, ny))
                return;

            int nIdx = world.Index(nx, ny);
            if (visited.Add(nIdx))
                queue.Enqueue(nIdx);
        }

        private static bool IsRoomBoundary(WorldMap world, int x, int y)
        {
            if (!world.IsActive(x, y)) return false;
            ushort t = world.GetTileType(x, y);
            // Vanilla WorldGen.CheckRoom: solid blocks, platforms, and closed doors bound a room;
            // flat-surface furniture (WorkBenches/Tables/Dressers) are interior tiles, not boundaries.
            return TileRules.IsSolid(world, x, y) || t == TileID.Platforms || t == TileID.ClosedDoor;
        }

        private static bool IsLightTile(ushort t)
        {
            if (TileRules.IsLightedTile(t))
                return true;
            return t == TileID.Torches || t == TileID.Campfire || t == TileID.Candles ||
                   t == TileID.PlatinumCandle || t == TileID.PeaceCandle || t == TileID.WaterCandle ||
                   t == TileID.Chandeliers || t == TileID.Lamps || t == TileID.HangingLanterns ||
                   t == TileID.Furnaces || t == TileID.Hellforge;
        }

        private static bool IsFlatSurfaceTile(ushort t)
        {
            if (TileRules.IsTableTile(t))
                return true;
            return t == TileID.WorkBenches || t == TileID.Tables || t == TileID.Dressers ||
                   t == TileID.Pianos || t == TileID.Bookcases || t == TileID.AlchemyTable ||
                   t == TileID.HeavyWorkBench || t == TileID.TinkerersWorkbench;
        }

        private static bool IsComfortTile(ushort t)
        {
            return t == TileID.Chairs || t == TileID.Beds;
        }

        private static bool IsEntranceTile(ushort t)
        {
            return t == TileID.ClosedDoor || t == TileID.OpenDoor || t == TileID.Platforms;
        }

        private static int CountEvilScore(WorldMap world, int x0, int x1, int y0, int y1)
        {
            x0 = System.Math.Max(0, x0);
            x1 = System.Math.Min(world.Width - 1, x1);
            y0 = System.Math.Max(0, y0);
            y1 = System.Math.Min(world.Height - 1, y1);
            int score = 0;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (!world.IsActive(x, y)) continue;
                    ushort t = world.GetTileType(x, y);
                    if (t == TileID.CorruptGrass || t == TileID.Ebonstone || t == TileID.Ebonsand ||
                        t == TileID.CrimsonGrass || t == TileID.Crimstone || t == TileID.Crimsand)
                        score++;
                }
            }
            return score;
        }

        private static bool FindHomeStandSpot(WorldMap world, List<int> interior, int minX, int maxX, out int homeX, out int homeY)
        {
            int midX = (minX + maxX) / 2;
            int bestDist = int.MaxValue;
            homeX = 0;
            homeY = 0;

            for (int i = 0; i < interior.Count; i++)
            {
                int idx = interior[i];
                int x = idx / world.Height;
                int y = idx % world.Height;
                if (!world.InBounds(x, y + 1) || !world.InBounds(x, y - 2)) continue;
                if (!TileRules.IsSolid(world, x, y + 1) && !TileRules.IsSolidTop(world, x, y + 1)) continue;
                if (TileRules.IsSolid(world, x, y) || TileRules.IsSolid(world, x, y - 1) || TileRules.IsSolid(world, x, y - 2)) continue;

                int d = System.Math.Abs(x - midX);
                if (d < bestDist)
                {
                    bestDist = d;
                    homeX = x;
                    homeY = y;
                }
            }
            return bestDist < int.MaxValue;
        }

        private static RoomCheckResult Fail(string reason)
        {
            return new RoomCheckResult { IsValid = false, Reason = reason };
        }
    }
}
