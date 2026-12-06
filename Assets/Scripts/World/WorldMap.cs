using System;
using System.Collections.Generic;

namespace TerrariaMod.World
{
    public struct MechanicalBossProgress
    {
        public bool Destroyer;
        public bool Twins;
        public bool SkeletronPrime;
        public bool Any;
    }

    /// <summary>
    /// Compact column-major Terraria world tile storage.
    /// Zero per-tile heap allocations; supports 4200x1200+ vanilla worlds smoothly.
    /// Coordinate convention: tx in [0, Width), ty in [0, Height) where ty=0 is top of sky.
    /// Unity world-space mapping: wx = tx, wy = -ty (so +Y is up, 1 unit = 16 px = 1 tile).
    /// </summary>
    public class WorldMap
    {
        public const int ChunkSize = 32;

        public int FormatVersion = 230;
        public string WorldName = "New World";
        public string SeedText = "12345";
        public ulong WorldGeneratorVersion = 1;
        public byte[] UniqueId = new byte[16];
        public int WorldId = 1;
        public int GameMode;
        public bool IsCrimson;
        public MechanicalBossProgress MechanicalBosses;
        public bool DownedSkeletron;
        public bool DownedPlantera;
        public bool DownedGolem;
        public bool SavedMechanic;
        public bool HardMode;
        public bool DrunkWorld;
        public bool ForTheWorthyWorld;
        public bool NotTheBeesWorld;
        public bool RemixWorld;
        public bool TenthAnniversaryWorld;
        public bool DontStarveWorld;
        public bool NoTrapsWorld;
        public bool ZenithWorld;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int SpawnX;
        public int SpawnY;
        public int DungeonX;
        public int DungeonY;
        public WorldGenerationReport GenerationReport;
        public double SurfaceLayer;
        public double RockLayer;
        public double Time = 13500.0;
        public bool DayTime = true;
        public bool[] TileFrameImportant;

        public readonly ushort[] TileType;
        public readonly ushort[] WallType;
        public readonly byte[] Flags;       // bit 0: Active, bit 1: HalfBrick, bits 2..4: Slope (0..4)
        public readonly byte[] WireFlags;   // bit 0..3: Red/Blue/Green/Yellow wire, bit 4: Actuator, bit 5: InActive
        public readonly short[] FrameX;
        public readonly short[] FrameY;
        public readonly byte[] TileColor;
        public readonly byte[] WallColor;
        public readonly byte[] Liquid;
        public readonly byte[] LiquidType;

        public readonly List<WorldChest> Chests = new List<WorldChest>();

        // Cached wall auto-frame coordinates (-1 = uncomputed)
        public readonly short[] WallFrameX;
        public readonly short[] WallFrameY;

        // Trailing sections preserved when resaving vanilla .wld files
        public byte[] TrailingSectionsBlob;

        public int ChunksX => (Width + ChunkSize - 1) / ChunkSize;
        public int ChunksY => (Height + ChunkSize - 1) / ChunkSize;

        public event Action<int, int> ChunkDirty;
        internal event Action<int, int> TileChanged;
        internal event Action<int, int> LiquidLightingChanged;
        internal readonly HashSet<int> ShimmeredTownNpcIds = new HashSet<int>();

        public WorldMap(int width, int height, bool[] importance = null)
        {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            int total = Width * Height;

            TileType = new ushort[total];
            WallType = new ushort[total];
            Flags = new byte[total];
            WireFlags = new byte[total];
            FrameX = new short[total];
            FrameY = new short[total];
            TileColor = new byte[total];
            WallColor = new byte[total];
            Liquid = new byte[total];
            LiquidType = new byte[total];
            WallFrameX = new short[total];
            WallFrameY = new short[total];

            for (int i = 0; i < total; i++)
                WallFrameX[i] = -1;

            TileFrameImportant = importance ?? CreateDefaultImportance(800);
            SpawnX = Width / 2;
            SpawnY = Height / 3;
            SurfaceLayer = Height * 0.28;
            RockLayer = Height * 0.35;
        }

        public bool InBounds(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

        public int Index(int x, int y) => x * Height + y;

        public bool IsActive(int x, int y)
        {
            if (!InBounds(x, y)) return false;
            return (Flags[x * Height + y] & 1) != 0;
        }

        public ushort GetTileType(int x, int y)
        {
            if (!InBounds(x, y)) return 0;
            return TileType[x * Height + y];
        }

        public ushort GetWallType(int x, int y)
        {
            if (!InBounds(x, y)) return 0;
            return WallType[x * Height + y];
        }

        public bool IsImportantTile(ushort type)
        {
            if (TileFrameImportant != null && type < TileFrameImportant.Length && TileFrameImportant[type])
                return true;
            var def = TerrariaMod.Data.GameDataRegistry.Tiles.GetById(type);
            if (def != null && def.frameImportant)
                return true;
            // Fallback for older Tutorial .wld headers whose TileFrameImportant bitset stops before 1.4+ IDs
            return type == ID.TileID.TeleportationPylon ||
                   type == ID.TileID.Teleporter ||
                   type == ID.TileID.Timers ||
                   type == ID.TileID.Switches ||
                   type == ID.TileID.Lever ||
                   type == ID.TileID.PressurePlates ||
                   type == ID.TileID.WeightedPressurePlate ||
                   type == ID.TileID.Containers ||
                   type == ID.TileID.Containers2 ||
                   type == ID.TileID.ClosedDoor ||
                   type == ID.TileID.OpenDoor;
        }

        public void SetTile(int x, int y, ushort type, bool active = true, short frameX = 0, short frameY = 0)
        {
            if (!InBounds(x, y)) return;
            int idx = x * Height + y;
            ushort previous = (Flags[idx] & 1) != 0 ? TileType[idx] : (ushort)0;
            if (active)
                Flags[idx] = (byte)((Flags[idx] & ~31) | 1);
            else
            {
                Flags[idx] = 0;
                WireFlags[idx] &= 0x0F; // preserve wires when clearing a tile
            }
            TileType[idx] = active ? type : (ushort)0;
            FrameX[idx] = frameX;
            FrameY[idx] = frameY;
            MarkTileAndNeighborsDirty(x, y);
            if (previous != TileType[idx] && ChunkDirty != null &&
                IsActive(x, y - 1) && GetTileType(x, y - 1) == ID.TileID.Trees)
            {
                for (int top = y - 1; IsActive(x, top) && GetTileType(x, top) == ID.TileID.Trees; top--)
                    if (top == y - 1 || (top + 1) % ChunkSize == 0)
                        MarkTileAndNeighborsDirty(x, top);
            }
        }

        public void ClearTile(int x, int y)
        {
            SetTile(x, y, 0, active: false, frameX: 0, frameY: 0);
        }

        public bool InWorld(int x, int y, int fluff = 0) =>
            x >= fluff && x < Width - fluff && y >= fluff && y < Height - fluff;

        // Bits: 0=Active, 1=HalfBrick, 2..4=Slope (0..4)
        public bool IsHalfBrick(int x, int y) => InBounds(x, y) && (Flags[x * Height + y] & 2) != 0;
        public byte GetSlope(int x, int y) => InBounds(x, y) ? (byte)((Flags[x * Height + y] >> 2) & 0x7) : (byte)0;

        public void SetTileShape(int x, int y, bool halfBrick, byte slope)
        {
            if (!InBounds(x, y) || !IsActive(x, y)) return;
            int idx = x * Height + y;
            byte hb = halfBrick ? (byte)2 : (byte)0;
            byte sl = (!halfBrick && slope > 0 && slope <= 4) ? (byte)(slope << 2) : (byte)0;
            Flags[idx] = (byte)((Flags[idx] & 1) | hb | sl);
            MarkTileAndNeighborsDirty(x, y);
        }

        // WireFlags bits: 0=Red, 1=Blue, 2=Green, 3=Yellow, 4=Actuator, 5=InActive
        public bool HasWire(int x, int y, int wireColor)
        {
            if (!InBounds(x, y) || wireColor < 1 || wireColor > 4) return false;
            return (WireFlags[x * Height + y] & (1 << (wireColor - 1))) != 0;
        }

        public void SetWire(int x, int y, int wireColor, bool enabled)
        {
            if (!InBounds(x, y) || wireColor < 1 || wireColor > 4) return;
            int idx = x * Height + y;
            byte mask = (byte)(1 << (wireColor - 1));
            if (enabled) WireFlags[idx] |= mask;
            else WireFlags[idx] &= (byte)~mask;
            MarkTileAndNeighborsDirty(x, y);
        }

        public bool HasAnyWire(int x, int y) => InBounds(x, y) && (WireFlags[x * Height + y] & 0x0F) != 0;
        public bool HasActuator(int x, int y) => InBounds(x, y) && (WireFlags[x * Height + y] & 16) != 0;
        public bool IsInActive(int x, int y) => InBounds(x, y) && (WireFlags[x * Height + y] & 32) != 0;

        public void SetActuator(int x, int y, bool enabled)
        {
            if (!InBounds(x, y)) return;
            int idx = x * Height + y;
            if (enabled) WireFlags[idx] |= 16;
            else WireFlags[idx] &= unchecked((byte)~48); // remove actuator + inactive
            MarkTileAndNeighborsDirty(x, y);
        }

        public void SetInActive(int x, int y, bool inactive)
        {
            if (!InBounds(x, y)) return;
            int idx = x * Height + y;
            if (inactive) WireFlags[idx] |= 32;
            else WireFlags[idx] &= unchecked((byte)~32);
            MarkTileAndNeighborsDirty(x, y);
        }

        /// <summary>Cycles vanilla hammer shape: Full -> HalfBrick -> Slope 1..4 -> Full.</summary>
        public void CycleTileShape(int x, int y)
        {
            if (!InBounds(x, y) || !IsActive(x, y)) return;
            int idx = x * Height + y;
            byte f = Flags[idx];
            bool half = (f & 2) != 0;
            int slope = (f >> 2) & 0x7;
            int state = half ? 1 : (slope > 0 ? slope + 1 : 0);
            state = (state + 1) % 6;
            byte nextHalf = (byte)(state == 1 ? 2 : 0);
            byte nextSlope = (byte)(state >= 2 ? ((state - 1) << 2) : 0);
            Flags[idx] = (byte)((f & 1) | nextHalf | nextSlope);
            MarkTileAndNeighborsDirty(x, y);
        }

        public void SetWall(int x, int y, ushort wallType)
        {
            if (!InBounds(x, y)) return;
            int idx = x * Height + y;
            WallType[idx] = wallType;
            WallFrameX[idx] = -1;
            MarkTileAndNeighborsDirty(x, y);
        }

        public void InvalidateWallFrameNeighborhood(int x, int y)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    int nx = x + dx;
                    int ny = y + dy;
                    if (InBounds(nx, ny))
                        WallFrameX[nx * Height + ny] = -1;
                }
            }
        }

        public WorldChest FindChest(int topLeftX, int topLeftY)
        {
            for (int i = 0; i < Chests.Count; i++)
            {
                if (Chests[i].X == topLeftX && Chests[i].Y == topLeftY)
                    return Chests[i];
            }
            return null;
        }

        public WorldChest GetOrCreateChest(int topLeftX, int topLeftY)
        {
            var existing = FindChest(topLeftX, topLeftY);
            if (existing != null) return existing;
            var created = new WorldChest { X = topLeftX, Y = topLeftY };
            Chests.Add(created);
            return created;
        }

        public bool RemoveChest(int topLeftX, int topLeftY)
        {
            for (int i = 0; i < Chests.Count; i++)
            {
                if (Chests[i].X == topLeftX && Chests[i].Y == topLeftY)
                {
                    Chests.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        internal void SetLiquid(int x, int y, byte amount, byte type, bool markTileDirty = true)
        {
            int index = Index(x, y);
            if (amount == 0) type = 0;
            byte oldAmount = Liquid[index], oldType = LiquidType[index];
            if (oldAmount == amount && oldType == type) return;
            Liquid[index] = amount;
            LiquidType[index] = type;
            if (LiquidLightingChanged != null && WorldLighting.LiquidLightingChanges(oldAmount, oldType, amount, type))
                LiquidLightingChanged.Invoke(x, y);
            if (markTileDirty)
                MarkTileAndNeighborsDirty(x, y);
        }

        public void MarkTileAndNeighborsDirty(int x, int y)
        {
            TileChanged?.Invoke(x, y);
            if (ChunkDirty == null) return;
            // A liquid spill can change another chunk's outline even while its own tiles stay dry.
            const int pad = TerrariaChunkRenderer.LiquidContourPadding;
            int minCx = Math.Max(0, (x - pad) / ChunkSize);
            int maxCx = Math.Min(ChunksX - 1, (x + pad) / ChunkSize);
            int minCy = Math.Max(0, (y - pad) / ChunkSize);
            int maxCy = Math.Min(ChunksY - 1, (y + TerrariaChunkRenderer.LiquidContourFallReach) / ChunkSize);
            for (int cx = minCx; cx <= maxCx; cx++)
                for (int cy = minCy; cy <= maxCy; cy++)
                    ChunkDirty.Invoke(cx, cy);
        }

        public static float TileToWorldX(int tx) => tx + 0.5f;
        public static float TileToWorldY(int ty) => -ty - 0.5f;
        public static int WorldToTileX(float wx) => (int)Math.Floor(wx);
        public static int WorldToTileY(float wy) => (int)Math.Floor(-wy);

        /// <summary>
        /// Fallback flat/hilly surface world if the user chooses a quick test world.
        /// </summary>
        public static WorldMap CreateStarterSurface(int width = 420, int height = 180)
        {
            var world = new WorldMap(width, height)
            {
                WorldName = "Mod Starter Surface",
                SeedText = "phase3-starter",
                SpawnX = width / 2,
                SurfaceLayer = 62,
                RockLayer = 85
            };

            int surfaceBase = 58;
            for (int x = 0; x < width; x++)
            {
                int hill = (int)Math.Round(Math.Sin(x * 0.08) * 3.0 + Math.Cos(x * 0.21) * 1.5);
                int sy = surfaceBase + hill;
                if (Math.Abs(x - world.SpawnX) <= 6)
                    sy = surfaceBase;

                for (int y = sy; y < height; y++)
                {
                    int idx = x * height + y;
                    world.Flags[idx] = 1;
                    if (y == sy)
                    {
                        world.TileType[idx] = 2; // Grass
                    }
                    else if (y < sy + 14 + (x % 3))
                    {
                        world.TileType[idx] = 0; // Dirt
                        if (y > sy + 1) world.WallType[idx] = 2; // Dirt wall
                    }
                    else
                    {
                        world.TileType[idx] = (y > sy + 35 && ((x * 31 + y * 17) % 97 == 0))
                            ? (ushort)6  // Iron ore vein
                            : (ushort)1; // Stone
                        world.WallType[idx] = 1; // Stone wall
                    }
                }
            }

            world.SpawnY = surfaceBase - 1;
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    TileFraming.FrameTile(world, x, y);

            return world;
        }

        private static bool[] CreateDefaultImportance(int size)
        {
            var arr = new bool[size];
            ushort[] important = { 3, 4, 5, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20, 21, 24, 26, 27, 28, 29, 31, 33, 49, 50, 55, 61, 71, 73, 74, 77, 78, 79, 81, 82, 83, 84, 85, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97, 98, 99, 100, 101, 102, 103, 104, 105, 106, 114, 125, 126, 128, 129, 132, 133, 134, 135, 136, 137, 138, 139, 141, 142, 143, 144, 149, 165, 171, 172, 173, 174, 178, 184, 185, 186, 187, 201, 207, 209, 210, 212, 215, 216, 217, 218, 219, 220, 227, 228, 231, 235, 236, 237, 238, 239, 240, 241, 242, 243, 244, 245, 246, 247, 254, 269, 270, 271, 275, 276, 277, 278, 279, 280, 281, 282, 283, 285, 286, 287, 288, 289, 290, 291, 292, 293, 294, 295, 296, 297, 300, 301, 302, 303, 304, 305, 306, 307, 308, 309, 310, 316, 317, 318, 319, 320, 324, 334, 335, 337, 338, 339, 349, 354, 355, 356, 358, 359, 360, 361, 362, 363, 364, 372, 373, 374, 375, 376, 377, 378, 380, 386, 387, 388, 389, 390, 391, 392, 393, 394, 405, 406, 410, 411, 412, 419, 420, 423, 424, 425, 428, 429, 440, 441, 442, 443, 444, 445, 452, 453, 454, 455, 456, 457, 463, 464, 465, 467, 468, 469, 470, 471, 475, 476, 480, 484, 485, 486, 487, 488, 489, 490, 491, 493, 494, 497, 499, 505, 506, 509, 510, 511, 518, 519, 521, 522, 523, 524, 525, 526, 527, 530, 531, 532, 533, 542, 543, 544, 545, 547, 548, 549, 550, 551, 552, 553, 554, 555, 556, 557, 558, 559, 560, 564, 565, 568, 569, 570, 572, 573, 574, 575, 576, 577, 578, 579, 580, 581, 582, 583, 584, 585, 586, 587, 588, 589, 590, 591, 592, 593, 594, 595, 596, 597, 598, 599, 600, 601, 602, 603, 604, 605, 606, 607, 608, 609, 610, 611, 612, 613, 614, 615, 616, 617, 619, 621, 622, 623, 624, 629, 630, 631, 632, 633, 634, 635, 636, 637, 638, 639, 640, 641, 642, 643, 644, 645, 646, 647, 648, 649, 650, 651, 652, 653, 654, 655, 656 };
            for (int i = 0; i < important.Length; i++)
                if (important[i] < arr.Length)
                    arr[important[i]] = true;
            arr[ID.TileID.Chandeliers] = true;
            arr[ID.TileID.HangingLanterns] = true;
            arr[ID.TileID.Pianos] = true;
            return arr;
        }
    }
}
