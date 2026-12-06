using TerrariaMod.ID;

namespace TerrariaMod.World
{
    /// <summary>
    /// 4-neighbor cardinal auto-tiler matching Terraria's 18x18 tile sprite grid
    /// and 36x36 wall sprite grid.
    /// </summary>
    public static class TileFraming
    {
        // Map 4-bit cardinal mask (bit0=Up, bit1=Down, bit2=Left, bit3=Right) -> (col, row) in 18px grid.
        // Verified against Tiles_0 / Tiles_30 pixel outlines.
        private static readonly (short col, short row)[] CardinalFrameTable =
        {
            (9, 3), // 0:  isolated
            (6, 3), // 1:  U
            (6, 0), // 2:  D
            (5, 1), // 3:  U|D (vertical pillar)
            (12, 0),// 4:  L
            (1, 4), // 5:  U|L (bottom-right outer corner)
            (1, 3), // 6:  D|L (top-right outer corner)
            (4, 1), // 7:  U|D|L (exposed right edge)
            (9, 0), // 8:  R
            (0, 4), // 9:  U|R (bottom-left outer corner)
            (0, 3), // 10: D|R (top-left outer corner)
            (0, 1), // 11: U|D|R (exposed left edge)
            (6, 4), // 12: L|R (horizontal bar)
            (1, 2), // 13: U|L|R (exposed bottom edge)
            (1, 0), // 14: D|L|R (exposed top edge)
            (1, 1), // 15: U|D|L|R (interior solid)
        };

        private static void FrameCactus(WorldMap world, int x, int y)
        {
            int idx = world.Index(x, y);
            bool up = world.InBounds(x, y - 1) && world.IsActive(x, y - 1) && world.GetTileType(x, y - 1) == TileID.Cactus;
            bool down = world.InBounds(x, y + 1) && world.IsActive(x, y + 1) && world.GetTileType(x, y + 1) == TileID.Cactus;
            bool left = world.InBounds(x - 1, y) && world.IsActive(x - 1, y) && world.GetTileType(x - 1, y) == TileID.Cactus;
            bool right = world.InBounds(x + 1, y) && world.IsActive(x + 1, y) && world.GetTileType(x + 1, y) == TileID.Cactus;

            // Find base sand type below this cactus stalk or adjacent main stalk to pick biome row (0/54/108/162)
            ushort sandType = FindCactusSandSoil(world, x, y);
            int biomeRowY = sandType switch
            {
                TileID.Ebonsand => 54,
                TileID.Pearlsand => 108,
                TileID.Crimsand => 162,
                _ => 0
            };

            // Determine whether this tile is on the main trunk (supported directly by sand underneath)
            bool onMainTrunk = IsSupportedBySand(world, x, y);

            int col;
            int row;
            if (onMainTrunk)
            {
                bool leftArmBase = left && !(world.InBounds(x - 1, y + 1) && world.IsActive(x - 1, y + 1) && world.GetTileType(x - 1, y + 1) == TileID.Cactus);
                bool rightArmBase = right && !(world.InBounds(x + 1, y + 1) && world.IsActive(x + 1, y + 1) && world.GetTileType(x + 1, y + 1) == TileID.Cactus);

                if (leftArmBase && rightArmBase) { col = 5; row = !up ? 0 : 2; }
                else if (rightArmBase) { col = 1; row = !up ? 0 : 2; }
                else if (leftArmBase) { col = 4; row = !up ? 0 : 2; }
                else
                {
                    col = 0;
                    row = !up ? 0 : (!down ? 2 : 1);
                }
            }
            else if (left) // Right-side branch arm (main trunk is to the left)
            {
                if (!up && !down) { col = 6; row = 1; }
                else if (!up) { col = 2; row = 0; }
                else if (!down) { col = 2; row = 2; }
                else { col = 2; row = 1; }
            }
            else if (right) // Left-side branch arm (main trunk is to the right)
            {
                if (!up && !down) { col = 6; row = 2; }
                else if (!up) { col = 3; row = 0; }
                else if (!down) { col = 3; row = 2; }
                else { col = 3; row = 1; }
            }
            else
            {
                // Upper continuation of a side arm: check which side the arm connects to below
                int scanY = y;
                bool connectsLeft = false;
                bool connectsRight = false;
                for (int step = 0; step < 10 && world.InBounds(x, scanY) && world.IsActive(x, scanY) && world.GetTileType(x, scanY) == TileID.Cactus; step++, scanY++)
                {
                    if (world.InBounds(x - 1, scanY) && world.IsActive(x - 1, scanY) && world.GetTileType(x - 1, scanY) == TileID.Cactus) { connectsLeft = true; break; }
                    if (world.InBounds(x + 1, scanY) && world.IsActive(x + 1, scanY) && world.GetTileType(x + 1, scanY) == TileID.Cactus) { connectsRight = true; break; }
                }
                if (connectsLeft) { col = 2; row = !up ? 0 : 1; }
                else if (connectsRight) { col = 3; row = !up ? 0 : 1; }
                else { col = 0; row = !up ? 0 : (!down ? 2 : 1); }
            }

            world.FrameX[idx] = (short)(col * 18);
            world.FrameY[idx] = (short)(biomeRowY + row * 18);
        }

        private static bool IsSupportedBySand(WorldMap world, int x, int y)
        {
            int scanY = y;
            for (int i = 0; i < 20 && world.InBounds(x, scanY) && world.IsActive(x, scanY) && world.GetTileType(x, scanY) == TileID.Cactus; i++)
                scanY++;
            if (!world.InBounds(x, scanY) || !world.IsActive(x, scanY)) return false;
            ushort t = world.GetTileType(x, scanY);
            return t == TileID.Sand || t == TileID.Ebonsand || t == TileID.Pearlsand || t == TileID.Crimsand;
        }

        private static ushort FindCactusSandSoil(WorldMap world, int x, int y)
        {
            for (int dx = 0; dx <= 1; dx++)
            {
                int[] offsets = dx == 0 ? new[] { 0 } : new[] { -1, 1 };
                foreach (int ox in offsets)
                {
                    int sx = x + ox;
                    int sy = y;
                    if (!world.InBounds(sx, sy)) continue;
                    while (sy < world.Height - 2 && world.IsActive(sx, sy) && world.GetTileType(sx, sy) == TileID.Cactus)
                        sy++;
                    if (world.InBounds(sx, sy) && world.IsActive(sx, sy))
                    {
                        ushort t = world.GetTileType(sx, sy);
                        if (t == TileID.Sand || t == TileID.Ebonsand || t == TileID.Pearlsand || t == TileID.Crimsand)
                            return t;
                    }
                }
            }
            return TileID.Sand;
        }

        private static void FramePalmTree(WorldMap world, int x, int y)
        {
            int idx = world.Index(x, y);
            bool up = world.InBounds(x, y - 1) && world.IsActive(x, y - 1) && world.GetTileType(x, y - 1) == TileID.PalmTree;
            bool down = world.InBounds(x, y + 1) && world.IsActive(x, y + 1) && world.GetTileType(x, y + 1) == TileID.PalmTree;
            int variant = (((x * 73856093) ^ (y * 19349663)) & 0x7fffffff) % 3;

            if (!up)
            {
                world.FrameX[idx] = 22;
                world.FrameY[idx] = (short)(variant * 22);
            }
            else if (!down)
            {
                world.FrameX[idx] = 66;
                world.FrameY[idx] = (short)(variant * 22);
            }
            else
            {
                world.FrameX[idx] = 0;
                world.FrameY[idx] = (short)(variant * 22);
            }
        }

        private static void FrameCobweb(WorldMap world, int x, int y)
        {
            int idx = world.Index(x, y);
            int mask = 0;
            if (ConnectsCobweb(world, x, y - 1)) mask |= 1; // Up
            if (ConnectsCobweb(world, x, y + 1)) mask |= 2; // Down
            if (ConnectsCobweb(world, x - 1, y)) mask |= 4; // Left
            if (ConnectsCobweb(world, x + 1, y)) mask |= 8; // Right

            var cell = CardinalFrameTable[mask];
            int variant = (((x * 73856093) ^ (y * 19349663)) & 0x7fffffff) % 3;
            short col = cell.col;
            short row = cell.row;
            if (mask == 15 || mask == 14 || mask == 13) col = (short)(1 + variant);
            else if (mask == 11 || mask == 7) row = (short)variant;
            else if (mask == 0) col = (short)(9 + variant);
            else if (mask == 1 || mask == 2 || mask == 12) col = (short)(6 + variant);
            else if (mask == 4 || mask == 8) row = (short)variant;
            else if (mask == 3) row = (short)variant;

            world.FrameX[idx] = (short)(col * 18);
            world.FrameY[idx] = (short)(row * 18);
        }

        private static bool ConnectsCobweb(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny)) return true;
            if (!world.IsActive(nx, ny)) return false;
            ushort t = world.GetTileType(nx, ny);
            return t == TileID.Cobweb || TileRules.IsSolidForFraming(t);
        }

        public static bool IsVineTile(ushort type)
        {
            return type is TileID.Vines or TileID.VineFlowers or TileID.JungleVines or
                TileID.CrimsonVines or TileID.HallowedVines or TileID.MushroomVines or
                TileID.CorruptVines or TileID.AshVines;
        }

        private static void FrameVine(WorldMap world, int x, int y, ushort type)
        {
            int idx = world.Index(x, y);
            bool vineAbove = world.InBounds(x, y - 1) && world.IsActive(x, y - 1) && world.GetTileType(x, y - 1) == type;
            bool vineBelow = world.InBounds(x, y + 1) && world.IsActive(x, y + 1) && world.GetTileType(x, y + 1) == type;
            int h = (((x * 73856093) ^ (y * 19349663)) & 0x7fffffff);

            int col, row;
            if (!vineAbove && !vineBelow)
            {
                // Single-tile short hanging bud directly under ceiling (Tiles_52/528 row 3 cols 9..11)
                col = 9 + (h % 3);
                row = 3;
            }
            else if (!vineAbove)
            {
                // Top segment attached to ceiling with vine continuing below (row 0 cols 0..8)
                col = h % 9;
                row = 0;
            }
            else if (!vineBelow)
            {
                // Bottom hanging tip (row 2 cols 1..3 / row 3 cols 6..8)
                col = 6 + (h % 3);
                row = 3;
            }
            else
            {
                // Middle hanging stalk (row 1 cols 0..8)
                col = h % 9;
                row = 1;
            }

            world.FrameX[idx] = (short)(col * 18);
            world.FrameY[idx] = (short)(row * 18);
        }

        private static bool IsMergePartner(ushort selfType, ushort neighborType)
        {
            if (selfType == neighborType) return false;
            if (selfType == TileID.Dirt)
                return TileRules.IsMergeDirtTile(neighborType) || neighborType == TileID.Mud || TileRules.IsMudGrassTile(neighborType);
            if (selfType == TileID.Mud)
                return (TileRules.IsMergeDirtTile(neighborType) && neighborType != TileID.Mud) || TileRules.IsDirtFamily(neighborType);
            if (TileRules.IsMergeDirtTile(selfType))
                return TileRules.IsDirtFamily(neighborType) || neighborType == TileID.Mud || TileRules.IsMudGrassTile(neighborType);
            return false;
        }

        private static bool HasStandard15RowMergeSheet(ushort type)
        {
            if (IsGrassSheetTile(type)) return false;
            return type == TileID.Dirt || type == TileID.Mud || TileRules.IsMergeDirtTile(type);
        }

        private static bool TryResolveTerrainMergeFrame(int airMask, int mergeMask, int variant, out short col, out short row)
        {
            // Pixel-verified 16x15 vanilla Terraria terrain merge lookup (Tiles_0 / Tiles_1 / Tiles_59).
            // Bit layout: 1 = Up, 2 = Down, 4 = Left, 8 = Right.
            col = 0;
            row = 0;
            if (mergeMask == 0) return false;

            switch (airMask)
            {
                case 0: // All 4 sides solid (mix of Same + Merge)
                    switch (mergeMask)
                    {
                        case 1: col = (short)(8 + variant); row = 6; return true;         // M=U
                        case 2: col = (short)(8 + variant); row = 5; return true;         // M=D
                        case 4: col = 9; row = (short)(7 + variant); return true;         // M=L
                        case 8: col = 8; row = (short)(7 + variant); return true;         // M=R
                        case 3: col = (short)(8 + variant); row = 10; return true;        // M=U|D
                        case 12: col = 10; row = (short)(7 + variant); return true;       // M=L|R
                        case 5: col = 2; row = (short)(5 + variant * 2); return true;     // M=U|L
                        case 9: col = 3; row = (short)(5 + variant * 2); return true;     // M=U|R
                        case 6: col = 2; row = (short)(6 + variant * 2); return true;     // M=D|L
                        case 10: col = 3; row = (short)(6 + variant * 2); return true;    // M=D|R
                        case 13: col = 11; row = (short)(5 + variant); return true;       // M=U|L|R
                        case 14: col = 11; row = (short)(8 + variant); return true;       // M=D|L|R
                        case 7: col = 12; row = (short)(5 + variant); return true;        // M=U|D|L
                        case 11: col = 12; row = (short)(8 + variant); return true;       // M=U|D|R
                        case 15: col = (short)(6 + variant); row = 11; return true;       // M=U|D|L|R
                    }
                    return false;

                case 1: // Air Up
                    if (mergeMask == 2) { col = (short)(13 + variant); row = 0; return true; } // M=D
                    if (mergeMask == 4) { col = (short)variant; row = 11; return true; }       // M=L
                    if (mergeMask == 8) { col = (short)(3 + variant); row = 11; return true; } // M=R
                    return false;

                case 2: // Air Down
                    if (mergeMask == 1) { col = (short)(13 + variant); row = 1; return true; } // M=U
                    if (mergeMask == 4) { col = (short)variant; row = 12; return true; }       // M=L
                    if (mergeMask == 8) { col = (short)(3 + variant); row = 12; return true; } // M=R
                    return false;

                case 4: // Air Left
                    if (mergeMask == 8) { col = (short)(13 + variant); row = 2; return true; } // M=R
                    if (mergeMask == 2) { col = 4; row = (short)(5 + variant); return true; }  // M=D
                    if (mergeMask == 1) { col = 4; row = (short)(8 + variant); return true; }  // M=U
                    return false;

                case 8: // Air Right
                    if (mergeMask == 4) { col = (short)(13 + variant); row = 3; return true; } // M=L
                    if (mergeMask == 2) { col = 5; row = (short)(5 + variant); return true; }  // M=D
                    if (mergeMask == 1) { col = 5; row = (short)(8 + variant); return true; }  // M=U
                    return false;

                case 12: // Air Left + Right (vertical pillar)
                    if (mergeMask == 2) { col = 7; row = (short)(5 + variant); return true; }  // M=D
                    if (mergeMask == 1) { col = 7; row = (short)(8 + variant); return true; }  // M=U
                    if (mergeMask == 3) { col = 6; row = (short)(12 + variant); return true; } // M=U|D
                    return false;

                case 3: // Air Up + Down (horizontal bar)
                    if (mergeMask == 4) { col = (short)variant; row = 14; return true; }       // M=L
                    if (mergeMask == 8) { col = (short)(3 + variant); row = 14; return true; } // M=R
                    if (mergeMask == 12) { col = (short)(9 + variant); row = 11; return true; }// M=L|R
                    return false;

                case 13: // Air U|L|R (top nub on Merge below)
                    if (mergeMask == 2) { col = 6; row = (short)(5 + variant); return true; }
                    return false;

                case 14: // Air D|L|R (bottom nub on Merge above)
                    if (mergeMask == 1) { col = 6; row = (short)(8 + variant); return true; }
                    return false;

                case 11: // Air U|D|R (right nub on Merge left)
                    if (mergeMask == 4) { col = (short)variant; row = 13; return true; }
                    return false;

                case 7: // Air U|D|L (left nub on Merge right)
                    if (mergeMask == 8) { col = (short)(3 + variant); row = 13; return true; }
                    return false;
            }
            return false;
        }

        private static void FrameMushroomTree(WorldMap world, int x, int y)
        {
            int idx = world.Index(x, y);
            bool up = world.InBounds(x, y - 1) && world.IsActive(x, y - 1) && world.GetTileType(x, y - 1) == TileID.MushroomTrees;
            int variant = (((x * 73856093) ^ (y * 19349663)) & 0x7fffffff) % 3;
            world.FrameX[idx] = (short)(up ? 0 : 18);
            world.FrameY[idx] = (short)(variant * 18);
        }

        public static void FrameTile(WorldMap world, int x, int y)
        {
            if (!world.InBounds(x, y) || !world.IsActive(x, y))
                return;

            ushort type = world.GetTileType(x, y);
            int idx = world.Index(x, y);
            if (type == TileID.MinecartTrack)
            {
                MinecartSystem.FrameTrack(world, x, y);
                return;
            }
            if (type == TileID.Cactus)
            {
                FrameCactus(world, x, y);
                return;
            }
            if (type == TileID.PalmTree)
            {
                FramePalmTree(world, x, y);
                return;
            }
            if (type == TileID.MushroomTrees)
            {
                FrameMushroomTree(world, x, y);
                return;
            }
            if (IsVineTile(type))
            {
                FrameVine(world, x, y, type);
                return;
            }
            if (type == TileID.Cobweb)
            {
                FrameCobweb(world, x, y);
                return;
            }
            if (type == TileID.Platforms)
            {
                bool connL = ConnectsToPlatform(world, x - 1, y);
                bool connR = ConnectsToPlatform(world, x + 1, y);
                if (connL && connR) world.FrameX[idx] = 0;
                else if (connL) world.FrameX[idx] = 18;
                else if (connR) world.FrameX[idx] = 36;
                else world.FrameX[idx] = 90;
                return;
            }
            if (type == TileID.Torches)
            {
                bool downSolid = TileRules.IsSolid(world, x, y + 1) || TileRules.IsSolidTop(world, x, y + 1);
                if (downSolid) world.FrameX[idx] = 0;
                else if (CanTorchAttachSide(world, x - 1, y)) world.FrameX[idx] = 22;
                else if (CanTorchAttachSide(world, x + 1, y)) world.FrameX[idx] = 44;
                else world.FrameX[idx] = 0;
                return;
            }

            if (WorldEvolution.IsStandard22Tree(type) || (world.IsImportantTile(type) && !IsGrassSheetTile(type)))
                return;

            bool selfHalf = world.IsHalfBrick(x, y);
            byte selfSlope = world.GetSlope(x, y);

            int mask = 0;
            if (ConnectsUp(world, x, y - 1)) mask |= 1;    // Up
            if (ConnectsDown(world, x, y + 1)) mask |= 2;  // Down
            if (ConnectsLeft(world, x - 1, y)) mask |= 4;  // Left
            if (ConnectsRight(world, x + 1, y)) mask |= 8; // Right

            if (selfHalf)
                mask &= ~1;
            else if (selfSlope == 1)
                mask &= ~(1 | 8);
            else if (selfSlope == 2)
                mask &= ~(1 | 4);
            else if (selfSlope == 3)
                mask &= ~(2 | 8);
            else if (selfSlope == 4)
                mask &= ~(2 | 4);

            var cell = CardinalFrameTable[mask];
            int variant = ((x * 73856093) ^ (y * 19349663)) & 0x7fffffff;
            variant %= 3;
            short col = cell.col;
            short row = cell.row;
            if (mask == 15) col = (short)(1 + variant);
            else if (mask == 14) col = (short)(1 + variant);
            else if (mask == 13) col = (short)(1 + variant);
            else if (mask == 11) row = (short)variant;
            else if (mask == 7) row = (short)variant;

            if (IsGrassSheetTile(type))
            {
                if (selfSlope >= 1 && selfSlope <= 4)
                {
                    switch (selfSlope)
                    {
                        case 1: col = (short)(1 + variant * 2); row = 3; break; // ◣
                        case 2: col = (short)(variant * 2); row = 3; break;     // ◢
                        case 3: col = (short)(1 + variant * 2); row = 4; break; // ◤
                        case 4: col = (short)(variant * 2); row = 4; break;     // ◥
                    }
                }
                else if (!selfHalf)
                {
                    bool openUL = IsDiagExposedUL(world, x - 1, y - 1);
                    bool openUR = IsDiagExposedUR(world, x + 1, y - 1);
                    bool openDL = IsDiagExposedDL(world, x - 1, y + 1);
                    bool openDR = IsDiagExposedDR(world, x + 1, y + 1);

                    if (mask == 15)
                    {
                        if (openUL && openDL && !openUR && !openDR)
                        {
                            col = (short)(2 + variant);
                            row = 17;
                        }
                        else if (openUR && openDR && !openUL && !openDL)
                        {
                            col = (short)(5 + variant);
                            row = 17;
                        }
                        else if (openUL && openUR && !openDL && !openDR)
                        {
                            col = (short)(8 + variant);
                            row = 6;
                        }
                        else if (openDL && openDR && !openUL && !openUR)
                        {
                            col = (short)(8 + variant);
                            row = 5;
                        }
                        else if (openUR)
                        {
                            col = 2;
                            row = (short)(6 + variant * 2);
                        }
                        else if (openUL)
                        {
                            col = 3;
                            row = (short)(6 + variant * 2);
                        }
                        else if (openDR)
                        {
                            col = 2;
                            row = (short)(5 + variant * 2);
                        }
                        else if (openDL)
                        {
                            col = 3;
                            row = (short)(5 + variant * 2);
                        }
                    }
                    else if (mask == 14)
                    {
                        if (openDR && !openDL)
                        {
                            col = (short)variant;
                            row = 18;
                        }
                        else if (openDL && !openDR)
                        {
                            col = (short)(3 + variant);
                            row = 18;
                        }
                    }
                    else if (mask == 13)
                    {
                        if (openUR && !openUL)
                        {
                            col = (short)variant;
                            row = 19;
                        }
                        else if (openUL && !openUR)
                        {
                            col = (short)(3 + variant);
                            row = 19;
                        }
                    }
                    else if (mask == 7)
                    {
                        if (openDL && !openUL)
                        {
                            col = (short)variant;
                            row = 20;
                        }
                        else if (openUL && !openDL)
                        {
                            col = (short)(3 + variant);
                            row = 20;
                        }
                    }
                    else if (mask == 11)
                    {
                        if (openDR && !openUR)
                        {
                            col = (short)variant;
                            row = 21;
                        }
                        else if (openUR && !openDR)
                        {
                            col = (short)(3 + variant);
                            row = 21;
                        }
                    }
                }
            }

            // Vanilla terrain merge borders (Dirt <-> Stone/Mud/Ores, Mud <-> Stone/Dirt/Ores) across BOTH interior (mask==15)
            // and exposed cave edges/ledges/pillars/nubs (rows 0..3 cols 13..15 & rows 5..14 cols 0..12).
            if (!selfHalf && selfSlope == 0 && HasStandard15RowMergeSheet(type))
            {
                int airMask = (~mask) & 15;
                int mergeMask = 0;
                if ((mask & 1) != 0 && world.InBounds(x, y - 1) && world.IsActive(x, y - 1) && IsMergePartner(type, world.GetTileType(x, y - 1))) mergeMask |= 1;
                if ((mask & 2) != 0 && world.InBounds(x, y + 1) && world.IsActive(x, y + 1) && IsMergePartner(type, world.GetTileType(x, y + 1))) mergeMask |= 2;
                if ((mask & 4) != 0 && world.InBounds(x - 1, y) && world.IsActive(x - 1, y) && IsMergePartner(type, world.GetTileType(x - 1, y))) mergeMask |= 4;
                if ((mask & 8) != 0 && world.InBounds(x + 1, y) && world.IsActive(x + 1, y) && IsMergePartner(type, world.GetTileType(x + 1, y))) mergeMask |= 8;

                if (mergeMask != 0 && TryResolveTerrainMergeFrame(airMask, mergeMask, variant, out short mCol, out short mRow))
                {
                    col = mCol;
                    row = mRow;
                }
            }

            world.FrameX[idx] = (short)(col * 18);
            world.FrameY[idx] = (short)(row * 18);
        }

        public static void FrameNeighborhood(WorldMap world, int x, int y)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    FrameTile(world, x + dx, y + dy);
                }
            }
            world.InvalidateWallFrameNeighborhood(x, y);
        }

        public static void EnsureWallFrame(WorldMap world, int x, int y, out short fx, out short fy)
        {
            int idx = world.Index(x, y);
            if (world.WallFrameX[idx] >= 0)
            {
                fx = world.WallFrameX[idx];
                fy = world.WallFrameY[idx];
                return;
            }

            int mask = 0;
            if (world.GetWallType(x, y - 1) > 0) mask |= 1; // Up
            if (world.GetWallType(x, y + 1) > 0) mask |= 2; // Down
            if (world.GetWallType(x - 1, y) > 0) mask |= 4; // Left
            if (world.GetWallType(x + 1, y) > 0) mask |= 8; // Right

            // Map wall cardinal mask onto standard 13x5 (36x36 step) Terraria wall sheet
            var cell = CardinalFrameTable[mask];
            int variant = (((x * 73856093) ^ (y * 19349663)) & 0x7fffffff) % 3;
            short col = cell.col;
            short row = cell.row;
            if (mask == 15 || mask == 14 || mask == 13) col = (short)(1 + variant);
            else if (mask == 11 || mask == 7) row = (short)variant;

            fx = (short)(col * 36);
            fy = (short)(row * 36);
            world.WallFrameX[idx] = fx;
            world.WallFrameY[idx] = fy;
        }

        public static bool IsGrassSheetTile(ushort type)
        {
            return type == TileID.Grass ||
                   type == TileID.CorruptGrass ||
                   type == TileID.JungleGrass ||
                   type == TileID.MushroomGrass ||
                   type == TileID.HallowedGrass ||
                   type == TileID.CrimsonGrass ||
                   type == TileID.AshGrass;
        }

        private static bool ConnectsTo(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny)) return true;
            if (!world.IsActive(nx, ny)) return false;
            return TileRules.IsSolidForFraming(world.GetTileType(nx, ny));
        }

        private static bool ConnectsUp(WorldMap world, int nx, int ny)
        {
            if (!ConnectsTo(world, nx, ny)) return false;
            if (!world.InBounds(nx, ny)) return true;
            byte sl = world.GetSlope(nx, ny);
            return sl != 3 && sl != 4;
        }

        private static bool ConnectsDown(WorldMap world, int nx, int ny)
        {
            if (!ConnectsTo(world, nx, ny)) return false;
            if (!world.InBounds(nx, ny)) return true;
            if (world.IsHalfBrick(nx, ny)) return false;
            byte sl = world.GetSlope(nx, ny);
            return sl != 1 && sl != 2;
        }

        private static bool ConnectsLeft(WorldMap world, int nx, int ny)
        {
            if (!ConnectsTo(world, nx, ny)) return false;
            if (!world.InBounds(nx, ny)) return true;
            if (world.IsHalfBrick(nx, ny)) return false;
            byte sl = world.GetSlope(nx, ny);
            return sl != 1 && sl != 3;
        }

        private static bool ConnectsRight(WorldMap world, int nx, int ny)
        {
            if (!ConnectsTo(world, nx, ny)) return false;
            if (!world.InBounds(nx, ny)) return true;
            if (world.IsHalfBrick(nx, ny)) return false;
            byte sl = world.GetSlope(nx, ny);
            return sl != 2 && sl != 4;
        }

        private static bool IsDiagExposedUL(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny)) return false;
            if (!world.IsActive(nx, ny) || !TileRules.IsSolidForFraming(world.GetTileType(nx, ny))) return true;
            byte sl = world.GetSlope(nx, ny);
            return sl == 1 || sl == 3 || sl == 4;
        }

        private static bool IsDiagExposedUR(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny)) return false;
            if (!world.IsActive(nx, ny) || !TileRules.IsSolidForFraming(world.GetTileType(nx, ny))) return true;
            byte sl = world.GetSlope(nx, ny);
            return sl == 2 || sl == 3 || sl == 4;
        }

        private static bool IsDiagExposedDL(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny)) return false;
            if (!world.IsActive(nx, ny) || !TileRules.IsSolidForFraming(world.GetTileType(nx, ny))) return true;
            if (world.IsHalfBrick(nx, ny)) return true;
            byte sl = world.GetSlope(nx, ny);
            return sl == 1 || sl == 2 || sl == 3;
        }

        private static bool IsDiagExposedDR(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny)) return false;
            if (!world.IsActive(nx, ny) || !TileRules.IsSolidForFraming(world.GetTileType(nx, ny))) return true;
            if (world.IsHalfBrick(nx, ny)) return true;
            byte sl = world.GetSlope(nx, ny);
            return sl == 1 || sl == 2 || sl == 4;
        }

        private static bool IsDirtAt(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny) || !world.IsActive(nx, ny)) return false;
            return TileRules.IsDirtFamily(world.GetTileType(nx, ny));
        }

        private static bool CanTorchAttachSide(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny) || !world.IsActive(nx, ny)) return false;
            ushort t = world.GetTileType(nx, ny);
            return TileRules.IsSolidForFraming(t) || t == TileID.Trees || t == TileID.PalmTree;
        }

        private static bool ConnectsToPlatform(WorldMap world, int nx, int ny)
        {
            if (!world.InBounds(nx, ny)) return true;
            if (!world.IsActive(nx, ny)) return false;
            ushort t = world.GetTileType(nx, ny);
            return t == TileID.Platforms || TileRules.IsSolidForFraming(t);
        }
    }
}
