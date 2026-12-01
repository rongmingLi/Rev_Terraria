using System;
using TerrariaMod.ID;

namespace TerrariaMod.World
{
    public static partial class WorldGenerator
    {
        public const int BeachDistance = 380; // WorldGen.beachDistance (0x18c5354 / 0x174d89c)

        // Exact bool[TileID.Count] (753) tables extracted from Terraria 1.4.5.6.4 libil2cpp.so
        // (TileID.Sets..cctor @ 0x1ab741c, PostSetupContent @ 0x1ab7270, Main..cctor @ 0x1133f88,
        //  Initialize_TileAndNPCData1/2 @ 0x104bf6c / 0x104e6e4, AddEchoFurnitureTile @ 0x105e108).
        private static readonly bool[] TileSetsClouds = BuildSet(TileID.Count, defaultValue: false, new[]
        {
            189, 196, 460, 717, 718, 719
        });

        private static readonly bool[] TileSetsNonSolidSaveSlopes = BuildSet(TileID.Count, defaultValue: false, new[]
        {
            131, 336, 340, 341, 342, 343, 344, 351
        });

        private static readonly bool[] TileSetsCanBeClearedDuringGeneration = BuildSet(TileID.Count, defaultValue: true, new[]
        {
            41, 43, 44, 226, 237, 367, 368, 396, 397, 398, 399, 400, 401, 404, 481, 482, 483
        });

        private static readonly bool[] TileSetsOre = BuildSet(TileID.Count, defaultValue: false, new[]
        {
            6, 7, 8, 9, 22, 37, 58, 107, 108, 111, 166, 167, 168, 169, 204, 211, 221, 222, 223
        });

        private static readonly bool[] MainTileCut = BuildSet(TileID.Count, defaultValue: false, new[]
        {
            3, 24, 28, 32, 51, 52, 61, 62, 69, 71, 73, 74, 82, 83, 84, 110, 113, 115, 184, 201,
            205, 231, 236, 254, 352, 382, 444, 454, 484, 485, 518, 519, 528, 529, 549, 636, 637,
            638, 654, 655, 711
        });

        private static readonly bool[] MainTileStone = BuildSet(TileID.Count, defaultValue: false, new[]
        {
            63, 64, 65, 66, 67, 68, 130, 131, 566
        });

        private static readonly bool[] MainTileSolid = BuildSet(TileID.Count, defaultValue: false, new[]
        {
            0, 1, 2, 6, 7, 8, 9, 10, 19, 22, 23, 25, 30, 37, 38, 39, 40, 41, 43, 44, 45, 46, 47, 48,
            53, 54, 56, 57, 58, 59, 60, 63, 64, 65, 66, 67, 68, 70, 75, 76, 107, 108, 109, 111, 112,
            116, 117, 118, 119, 120, 121, 122, 123, 127, 130, 137, 138, 140, 145, 146, 147, 148, 150,
            151, 152, 153, 154, 155, 156, 157, 158, 159, 160, 161, 162, 163, 164, 166, 167, 168, 169,
            170, 175, 176, 177, 179, 180, 181, 182, 183, 188, 189, 190, 191, 192, 193, 194, 195, 196,
            197, 198, 199, 200, 202, 203, 204, 206, 208, 211, 221, 222, 223, 224, 225, 226, 229, 230,
            232, 234, 235, 239, 248, 249, 250, 251, 252, 253, 255, 256, 257, 258, 259, 260, 261, 262,
            263, 264, 265, 266, 267, 268, 272, 273, 274, 284, 311, 312, 313, 315, 321, 322, 325, 326,
            327, 328, 329, 345, 346, 347, 348, 350, 357, 367, 368, 369, 370, 371, 379, 380, 381, 383,
            384, 385, 387, 388, 396, 397, 398, 399, 400, 401, 402, 403, 404, 407, 408, 409, 415, 416,
            417, 418, 421, 422, 426, 427, 430, 431, 432, 433, 434, 435, 436, 437, 438, 439, 446, 447,
            448, 458, 459, 460, 472, 473, 474, 476, 477, 478, 479, 481, 482, 483, 484, 492, 495, 496,
            498, 500, 501, 502, 503, 507, 508, 512, 513, 514, 515, 516, 517, 534, 535, 536, 537, 539,
            540, 541, 546, 557, 562, 563, 566, 618, 625, 626, 627, 628, 633, 635, 641, 659, 661, 662,
            664, 666, 667, 668, 669, 670, 671, 672, 673, 674, 675, 676, 677, 678, 679, 680, 681, 682,
            683, 684, 685, 686, 687, 688, 689, 690, 691, 692, 708, 711, 712, 713, 714, 715, 716, 717,
            718, 719, 722, 726, 727, 728, 729, 730, 731, 732, 734, 735, 736, 737, 738, 739, 740, 741,
            742, 743, 744, 745, 746, 747, 748, 749, 750
        });

        private static readonly bool[] TileSetsSaveSlopes = BuildSaveSlopes(MainTileSolid, TileSetsNonSolidSaveSlopes);

        private static readonly bool[] MainTileFrameImportant = BuildSet(TileID.Count, defaultValue: false, new[]
        {
            3, 4, 5, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 24, 26, 27, 28, 29, 31, 33, 34,
            35, 36, 42, 49, 50, 55, 61, 71, 72, 73, 74, 77, 78, 79, 81, 82, 83, 84, 85, 86, 87, 88,
            89, 90, 91, 92, 93, 94, 95, 96, 97, 98, 99, 100, 101, 102, 103, 104, 105, 106, 110, 113,
            114, 125, 126, 128, 129, 132, 133, 134, 135, 136, 137, 138, 139, 141, 142, 143, 144, 149,
            165, 171, 172, 173, 174, 178, 184, 185, 186, 187, 201, 207, 209, 210, 212, 215, 216, 217,
            218, 219, 220, 227, 228, 231, 233, 235, 236, 237, 238, 239, 240, 241, 242, 243, 244, 245,
            246, 247, 254, 269, 270, 271, 275, 276, 277, 278, 279, 280, 281, 282, 283, 285, 286, 287,
            288, 289, 290, 291, 292, 293, 294, 295, 296, 297, 298, 299, 300, 301, 302, 303, 304, 305,
            306, 307, 308, 309, 310, 314, 316, 317, 318, 319, 320, 323, 324, 334, 335, 337, 338, 339,
            349, 354, 355, 356, 358, 359, 360, 361, 362, 363, 364, 372, 373, 374, 375, 376, 377, 378,
            380, 386, 387, 388, 389, 390, 391, 392, 393, 394, 395, 405, 406, 410, 411, 412, 413, 414,
            419, 420, 423, 424, 425, 427, 428, 429, 435, 436, 437, 438, 439, 440, 441, 442, 443, 444,
            445, 452, 453, 454, 455, 456, 457, 461, 462, 463, 464, 465, 466, 467, 468, 469, 470, 471,
            475, 476, 480, 484, 485, 486, 487, 488, 489, 490, 491, 493, 494, 497, 499, 505, 506, 509,
            510, 511, 518, 519, 520, 521, 522, 523, 524, 525, 526, 527, 529, 530, 531, 532, 533, 538,
            542, 543, 544, 545, 547, 548, 549, 550, 551, 552, 553, 554, 555, 556, 558, 559, 560, 564,
            565, 567, 568, 569, 570, 571, 572, 573, 579, 580, 581, 582, 583, 584, 585, 586, 587, 588,
            589, 590, 591, 592, 593, 594, 595, 596, 597, 598, 599, 600, 601, 602, 603, 604, 605, 606,
            607, 608, 609, 610, 611, 612, 613, 614, 615, 616, 617, 619, 620, 621, 622, 623, 624, 629,
            630, 631, 632, 634, 637, 639, 640, 642, 643, 644, 645, 646, 647, 648, 649, 650, 651, 652,
            653, 654, 656, 657, 658, 660, 663, 664, 665, 693, 694, 695, 696, 698, 699, 700, 701, 702,
            703, 704, 705, 706, 707, 709, 710, 711, 712, 713, 714, 715, 716, 720, 721, 723, 724, 725,
            726, 733, 751, 752
        });

        private static bool[] BuildSet(int count, bool defaultValue, int[] overrides)
        {
            var set = new bool[count];
            if (defaultValue)
            {
                for (int i = 0; i < count; i++)
                    set[i] = true;
            }
            bool flipped = !defaultValue;
            for (int i = 0; i < overrides.Length; i++)
            {
                int id = overrides[i];
                if ((uint)id < (uint)count)
                    set[id] = flipped;
            }
            return set;
        }

        private static bool[] BuildSaveSlopes(bool[] solid, bool[] nonSolidSaveSlopes)
        {
            var set = new bool[TileID.Count];
            for (int i = 0; i < TileID.Count; i++)
                set[i] = solid[i] || nonSolidSaveSlopes[i];
            return set;
        }

        internal static bool IsTileCloud(ushort type) => type < TileID.Count && TileSetsClouds[type];
        internal static bool IsCanBeClearedDuringGeneration(ushort type) => type >= TileID.Count || TileSetsCanBeClearedDuringGeneration[type];
        internal static bool IsTileOre(int type) => (uint)type < TileID.Count && TileSetsOre[type];
        internal static bool IsTileCut(ushort type) => type < TileID.Count && MainTileCut[type];
        internal static bool IsTileStone(int type) => (uint)type < TileID.Count && MainTileStone[type];
        internal static bool IsTileFrameImportant(ushort type) => type < TileID.Count && MainTileFrameImportant[type];
        internal static bool IsTileSaveSlopes(int type) => type < 0 || (type < TileID.Count && TileSetsSaveSlopes[type]);
        internal static bool IsTileSolid(ushort type) => type < TileID.Count && MainTileSolid[type];
        internal static bool SolidTile(WorldMap world, int x, int y) => world.IsActive(x, y) && IsTileSolid(world.GetTileType(x, y));

        // WorldGen.InWorld (0x1709dfc)
        internal static bool InWorld(WorldMap world, int i, int j, int fluff = 0)
        {
            return i >= fluff && j >= fluff && i < world.Width - fluff && j < world.Height - fluff;
        }

        // WorldGen.oceanLevel (0x174d828)
        internal static double OceanLevel(WorldMap world)
        {
            return (world.SurfaceLayer + world.RockLayer) * 0.5 + 40.0;
        }

        // WorldGen.oceanDepths (0x174d89c)
        internal static bool OceanDepths(WorldMap world, int x, int y)
        {
            if (y > OceanLevel(world))
                return false;
            return x < BeachDistance || x >= world.Width - BeachDistance;
        }

        // Tile.ClearEverything (0x16ba564 -> TileData.ClearEverything @ 0x16d6238)
        internal static void ClearTileEverything(WorldMap world, int x, int y)
        {
            if (!world.InBounds(x, y)) return;
            int idx = world.Index(x, y);
            world.TileType[idx] = 0;
            world.Flags[idx] = 0;
            world.WireFlags[idx] = 0;
            world.FrameX[idx] = 0;
            world.FrameY[idx] = 0;
            world.TileColor[idx] = 0;
            world.WallType[idx] = 0;
            world.WallColor[idx] = 0;
            world.Liquid[idx] = 0;
            world.LiquidType[idx] = 0;
            world.WallFrameX[idx] = -1;
            world.WallFrameY[idx] = 0;
        }

        // Tile.ResetToType (0x16bc8e8): sets active=true, zeroes liquid/frames/slope/halfBrick/color, preserves WallType/WallColor.
        internal static void ResetTileToType(WorldMap world, int x, int y, ushort type)
        {
            if (!world.InBounds(x, y)) return;
            int idx = world.Index(x, y);
            world.TileType[idx] = type;
            world.Flags[idx] = 1; // active = true, halfBrick = false, slope = 0
            world.WireFlags[idx] = 0;
            world.FrameX[idx] = 0;
            world.FrameY[idx] = 0;
            world.TileColor[idx] = 0;
            world.Liquid[idx] = 0;
            world.LiquidType[idx] = 0;
        }

        // Framing.WallFrame (0x15ec3ac): during worldgen (GeneratingWorld == true), returns immediately with zero RNG and no wall-frame writes.
        internal static void WallFrame(WorldGenerationContext context, int i, int j, bool resetFrame = false)
        {
            var world = context.World;
            if (i < 1 || j < 1 || i >= world.Width - 1 || j >= world.Height - 1)
                return;

            int idx = world.Index(i, j);
            ushort wall = world.WallType[idx];
            if (wall >= 367)
            {
                world.WallType[idx] = 0;
                wall = 0;
            }

            if (wall == 0)
            {
                world.WallFrameX[idx] = -1;
                world.WallFrameY[idx] = 0;
                return;
            }

            if (context.GeneratingWorld)
                return;

            // Outside worldgen, invalidate cached wall frame so renderer recomputes it (matching Framing.WallFrame fallback).
            if (resetFrame)
            {
                _ = context.Random.Next(0, 3);
                if (wall == WallID.Glass)
                    _ = context.Random.Next(2);
            }
            world.WallFrameX[idx] = -1;
        }

        // WorldGen.SquareWallFrame (0x1728c40)
        internal static void SquareWallFrame(WorldGenerationContext context, int i, int j, bool resetFrame = true)
        {
            WallFrame(context, i - 1, j - 1, false);
            WallFrame(context, i - 1, j, false);
            WallFrame(context, i - 1, j + 1, false);
            WallFrame(context, i, j - 1, false);
            WallFrame(context, i, j + 1, false);
            WallFrame(context, i + 1, j - 1, false);
            WallFrame(context, i + 1, j, false);
            WallFrame(context, i + 1, j + 1, false);
            WallFrame(context, i, j, resetFrame);
        }

        // WorldGen.PlaceWall (0x18c3034)
        internal static void PlaceWall(WorldGenerationContext context, int i, int j, int type, bool mute = false)
        {
            var world = context.World;
            if (i < 2 || j < 2 || i >= world.Width - 2 || j >= world.Height - 2)
                return;
            int idx = world.Index(i, j);
            if (world.WallType[idx] != 0)
                return;

            world.WallType[idx] = (ushort)type;
            SquareWallFrame(context, i, j, resetFrame: true);
        }

        // WorldGen.TileRunner (0x18c4cfc, 6468B) - 1:1 ARM64 implementation
        internal static void TileRunner(
            WorldGenerationContext context,
            int i,
            int j,
            double strength,
            int steps,
            int type,
            bool addTile = false,
            double speedX = 0.0,
            double speedY = 0.0,
            bool noYChange = false,
            bool overRide = true,
            int ignoreTileType = -1,
            int minWriteY = 1,
            int maxWriteY = int.MaxValue)
        {
            var world = context.World;
            var rng = context.Random;
            int maxTilesX = world.Width;
            int maxTilesY = world.Height;

            if (!context.MudWall)
            {
                if (context.DrunkWorldGen)
                {
                    strength *= 1.0 + rng.Next(-80, 81) * 0.01;
                    double scaledSteps = steps * (1.0 + rng.Next(-80, 81) * 0.01);
                    steps = double.IsPositiveInfinity(scaledSteps) ? int.MinValue : (int)scaledSteps;
                }
                else if (context.RemixWorldGen)
                {
                    strength *= 1.0 + rng.Next(-50, 51) * 0.01;
                }
                else if (type != TileID.Mud && context.GetGoodWorldGen)
                {
                    strength *= 1.0 + rng.Next(-80, 81) * 0.015;
                    steps += rng.Next(3);
                }
            }

            // Initial velocity RNG is ALWAYS consumed before checking speedX/speedY and before loop condition (0x18c4f20..0x18c5074).
            double vx = rng.Next(-10, 11) * 0.1;
            double vy = rng.Next(-10, 11) * 0.1;
            if (speedX != 0.0 || speedY != 0.0)
            {
                vx = speedX;
                vy = speedY;
            }

            bool saveSlopes = IsTileSaveSlopes(type);

            int liquidType;
            if (context.NotTheBeesWorldGen && context.DontStarveWorldGen && !context.RemixWorldGen && rng.Next(3) == 0)
            {
                liquidType = 2; // Honey
            }
            else if (rng.Next(4) != 0)
            {
                liquidType = 0; // Water
            }
            else if (context.DrunkWorldGen && context.TenthAnniversaryWorldGen && context.RemixWorldGen && !context.NotTheBeesWorldGen)
            {
                liquidType = 3; // Shimmer
            }
            else
            {
                liquidType = context.GetGoodWorldGen ? 1 : 0; // Lava or Water
            }

            if (strength <= 0.0)
                return;

            double posX = i;
            double posY = j;
            double stepsDouble = steps;
            double stepsLeft = steps;

            while (stepsLeft > 0.0)
            {
                if (context.DrunkWorldGen && rng.Next(30) == 0)
                {
                    posX += rng.Next(-100, 101) * 0.05;
                    posY += rng.Next(-100, 101) * 0.05;
                }

                if ((liquidType & 0xffff) == 1 && context.TenthAnniversaryWorldGen)
                {
                    liquidType = 1;
                    if (posX > 0.45 * maxTilesX && posY < 0.55 * maxTilesX && posY < world.SurfaceLayer)
                    {
                        liquidType = 0;
                    }
                }

                double effStepsLeft = (posY < 0.0 && type == TileID.Mud) ? 0.0 : stepsLeft;
                double width = strength * (effStepsLeft / stepsDouble);
                double halfWidth = width * 0.5;

                double minXd = posX - halfWidth;
                double maxXd = posX + halfWidth;
                double minYd = posY - halfWidth;
                double maxYd = posY + halfWidth;

                int minX = double.IsPositiveInfinity(minXd) ? int.MinValue : (int)minXd;
                int maxX = double.IsPositiveInfinity(maxXd) ? int.MinValue : (int)maxXd;
                int minY = double.IsPositiveInfinity(minYd) ? int.MinValue : (int)minYd;
                int maxY = double.IsPositiveInfinity(maxYd) ? int.MinValue : (int)maxYd;

                if (minX < 1) minX = 1;
                if (maxX > maxTilesX - 1) maxX = maxTilesX - 1;
                minY = Math.Max(minY, Math.Max(1, minWriteY));
                maxY = Math.Min(maxY, Math.Min(maxTilesY - 1, maxWriteY));

                for (int k = minX; k < maxX; k++)
                {
                    // 0x18c5350..0x18c5374: near ocean beaches, force liquidType = 0 (Water).
                    if (k < BeachDistance + 50 || k >= (maxTilesX - 50) - BeachDistance)
                        liquidType = 0;

                    for (int l = minY; l < maxY; l++)
                    {
                        if (context.DrunkWorldGen && type == TileID.Ash && l < maxTilesY - 300)
                            continue;

                        int idx = world.Index(k, l);
                        bool active = (world.Flags[idx] & 1) != 0;
                        ushort existingType = world.TileType[idx];

                        if (active && IsTileFrameImportant(existingType) && !IsTileCut(existingType))
                            continue;

                        if (ignoreTileType >= 0 && existingType == ignoreTileType && active)
                            continue;

                        double dist = Math.Abs(k - posX) + Math.Abs(l - posY);
                        // 0x18c509c, 0x18c5468: inner diamond mask uses strength * 0.5 (while minX..maxY bounds at 0x18c5288 use width * 0.5).
                        if (dist >= strength * 0.5 * (1.0 + rng.Next(-10, 11) * 0.015))
                            continue;

                        if (context.MudWall && l > world.SurfaceLayer && world.WallType[world.Index(k, l - 1)] != WallID.DirtUnsafe && l < maxTilesY - 210 - rng.Next(3))
                        {
                            // 0x18c5118, 0x18c512c, 0x18c5534: MudWall threshold uses strength * 0.45.
                            if (dist < strength * 0.45 * (1.0 + rng.Next(-10, 11) * 0.01))
                            {
                                int rLava = rng.Next(0, 4);
                                if (l > context.LavaLine - rLava - 50)
                                {
                                    if (world.WallType[world.Index(k - 1, l)] != WallID.MudUnsafe &&
                                        world.WallType[world.Index(k + 1, l)] != WallID.MudUnsafe &&
                                        world.WallType[world.Index(k, l - 1)] != WallID.MudUnsafe &&
                                        world.WallType[world.Index(k, l + 1)] != WallID.MudUnsafe)
                                    {
                                        PlaceWall(context, k, l, WallID.MudUnsafe, mute: true);
                                    }
                                }
                                else if (world.WallType[world.Index(k - 1, l)] != WallID.JungleUnsafe &&
                                         world.WallType[world.Index(k + 1, l)] != WallID.JungleUnsafe &&
                                         world.WallType[world.Index(k, l - 1)] != WallID.JungleUnsafe &&
                                         world.WallType[world.Index(k, l + 1)] != WallID.JungleUnsafe)
                                {
                                    PlaceWall(context, k, l, WallID.JungleUnsafe, mute: true);
                                }
                            }
                        }

                        if (type < 0)
                        {
                            if (active && existingType == TileID.Sand)
                                continue;

                            if (active && type == -2 && (l < context.WaterLine || l > context.LavaLine))
                            {
                                world.Liquid[idx] = 255;
                                world.LiquidType[idx] = (byte)(liquidType & 3);
                                if (l > context.LavaLine)
                                {
                                    if (!context.RemixWorldGen || ((l < world.RockLayer - 50.0 || l > maxTilesY - 350) && !OceanDepths(world, k, l)))
                                    {
                                        world.LiquidType[idx] = 1; // Lava
                                    }
                                }
                            }

                            world.Flags[idx] &= unchecked((byte)~1); // tile.active(false)
                            continue;
                        }

                        // 0x18c5130, 0x18c5140, 0x18c56ec, 0x18c5888: Marble/Granite wall threshold uses strength * 0.3.
                        if ((type == TileID.Marble || type == TileID.Granite) && dist < strength * 0.3 * (1.0 + rng.Next(-10, 11) * 0.01))
                        {
                            PlaceWall(context, k, l, type == TileID.Marble ? WallID.MarbleUnsafe : WallID.GraniteUnsafe, mute: true);
                        }

                        bool skipPlace = false;
                        if (active && overRide)
                        {
                            skipPlace = (IsTileStone(type) && existingType != TileID.Stone) || !IsCanBeClearedDuringGeneration(existingType);

                            switch (existingType)
                            {
                                case TileID.Stone:
                                    if (type == TileID.Mud)
                                    {
                                        if (world.SurfaceLayer + rng.Next(-50, 50) > l)
                                            skipPlace = true;
                                    }
                                    break;

                                case TileID.Sand:
                                    if (type == TileID.Mud && context.DesertHiveBounds.Contains(k, l))
                                        skipPlace = true;
                                    if (type == TileID.ClayBlock)
                                        skipPlace = true;
                                    if (world.SurfaceLayer > l && type != TileID.Mud)
                                        skipPlace = true;
                                    break;

                                case TileID.Marble:
                                case TileID.Granite:
                                    if (type == TileID.Mud)
                                        skipPlace = true;
                                    break;

                                case TileID.Sandstone:
                                case TileID.HardenedSand:
                                    skipPlace = !IsTileOre(type);
                                    break;

                                case TileID.GoldBrick:
                                case TileID.SnowBlock:
                                case TileID.Cloud:
                                case TileID.MushroomBlock:
                                case TileID.RainCloud:
                                case TileID.SnowCloud:
                                case TileID.LavaCloud:
                                case TileID.StarCloud:
                                case TileID.RainbowCloud:
                                    skipPlace = true;
                                    break;
                            }
                        }

                        if (!skipPlace)
                        {
                            world.TileType[idx] = (ushort)type;
                            if (!saveSlopes)
                                world.Flags[idx] &= unchecked((byte)~0x1E); // clear halfBrick + slope, keep active
                        }

                        if (addTile)
                        {
                            world.Flags[idx] |= 1; // active = true
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                        }

                        if (noYChange && type != TileID.Mud && l < world.SurfaceLayer)
                        {
                            world.WallType[idx] = WallID.DirtUnsafe;
                        }

                        if (type == TileID.Mud && l > context.WaterLine && world.Liquid[idx] > 0)
                        {
                            world.Liquid[idx] = 0;
                            world.LiquidType[idx] = 0;
                        }
                    }
                }

                // 0x18c5d38..0x18c644c: position advance + width cascade (> 50, 100, 150, 200, 250, 300, 400, 500, 600, 700, 800, 900)
                stepsLeft = effStepsLeft - 1.0;
                posX += vx;
                posY += vy;

                double[] widthThresholds = { 50.0, 100.0, 150.0, 200.0, 250.0, 300.0, 400.0, 500.0, 600.0, 700.0, 800.0, 900.0 };
                for (int t = 0; t < widthThresholds.Length; t++)
                {
                    if (t == 0 && context.DrunkWorldGen)
                    {
                        // 0x18c5d88..0x18c5da4: break if width <= 50.0 or genRand.Next(3) == 0 (enter cascade when != 0).
                        bool drunkSkip = rng.Next(3) == 0;
                        if (width <= widthThresholds[0] || drunkSkip)
                            break;
                    }
                    else if (width <= widthThresholds[t])
                    {
                        break;
                    }

                    posX += vx;
                    posY += vy;
                    stepsLeft -= 1.0;
                    // 0xd00670, 0x18c5d38..0x18c6448: d9 (vy) is updated FIRST, d11 (vx) SECOND in all 12 cascade blocks.
                    vy += rng.Next(-10, 11) * 0.05;
                    vx += rng.Next(-10, 11) * 0.05;
                }

                // 0x18c6454..0x18c65e0: velocity updates & clamps
                vx += rng.Next(-10, 11) * 0.05;
                if (context.DrunkWorldGen)
                    vx += rng.Next(-10, 11) * 0.25;
                if (vx > 1.0) vx = 1.0;

                if (noYChange)
                {
                    if (type != TileID.Mud && width < 3.0)
                    {
                        if (vy > 1.0) vy = 1.0;
                        if (vy < -1.0) vy = -1.0;
                    }
                }
                else
                {
                    vy += rng.Next(-10, 11) * 0.05;
                    if (vy > 1.0) vy = 1.0;
                    if (vy < -1.0) vy = -1.0;

                    if (type == TileID.Mud)
                    {
                        if (vy > 0.5) vy = 0.5;
                        if (vy < -0.5) vy = -0.5;
                        if (posY < world.RockLayer + 100.0) vy = 1.0;
                        if (posY > maxTilesY - 300) vy = -1.0;
                    }
                }

                if (vx < -1.0) vx = -1.0;
            }
        }
    }
}
