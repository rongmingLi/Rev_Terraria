using System;
using System.IO;
using System.Text;
using TerrariaMod.World;
using TerrariaMod.ID;

namespace TerrariaMod.SaveIO
{
    public class WorldHeaderSummary
    {
        public int FormatVersion;
        public FileMetadata Metadata;
        public int[] SectionOffsets;
        public bool[] TileFrameImportant;

        public string WorldName;
        public string SeedText;
        public ulong WorldGeneratorVersion;
        public byte[] UniqueId;
        public int WorldId;

        public int LeftWorld;
        public int RightWorld;
        public int TopWorld;
        public int BottomWorld;
        public int MaxTilesY;
        public int MaxTilesX;

        public int GameMode;
        public bool? IsCrimson;
        public MechanicalBossProgress MechanicalBosses;
        public bool HardMode;
        public bool DrunkWorld;
        public bool ForTheWorthyWorld;
        public bool TenthAnniversaryWorld;
        public bool DontStarveWorld;
        public bool NotTheBeesWorld;
        public bool RemixWorld;
        public bool NoTrapsWorld;
        public bool ZenithWorld;

        public int SpawnTileX;
        public int SpawnTileY;
        public int DungeonX;
        public int DungeonY;
        public double SurfaceLayer;
        public double RockLayer;
        public double Time = 13500.0;
        public bool DayTime = true;
        public int TimeOffsetInHeader = -1;
        public bool FooterValid;
    }

    /// <summary>
    /// Unencrypted .wld reader/writer compatible with Terraria v2 format
    /// (verified against Terraria.IO.WorldFile.SaveWorld_Version2 @ 0x1A1A864 and tutorial/World.bytes).
    /// </summary>
    public static class WorldSaveIO
    {
        // From the byte after downedMechBossAny to hardMode (world versions 135+):
        // three bosses, three rescued NPCs, four events, orb/meteor flags, orb count, altar count.
        private const int BytesBeforeHardMode = 3 + 3 + 4 + 2 + 1 + sizeof(int);

        public static WorldHeaderSummary ReadSummary(string wldPath)
        {
            if (!File.Exists(wldPath))
                throw new FileNotFoundException(".wld file not found", wldPath);

            using (var fs = File.OpenRead(wldPath))
            using (var reader = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false))
            {
                return ReadSummary(reader);
            }
        }

        public static WorldHeaderSummary ReadSummary(BinaryReader reader)
        {
            var summary = new WorldHeaderSummary();
            summary.FormatVersion = reader.ReadInt32();
            if (summary.FormatVersion < 135)
                throw new NotSupportedException($"Legacy .wld format {summary.FormatVersion} is not supported by v2 reader.");

            summary.Metadata = FileMetadata.Read(reader, SaveFileType.World);

            short sectionCount = reader.ReadInt16();
            summary.SectionOffsets = new int[sectionCount];
            for (int i = 0; i < sectionCount; i++)
                summary.SectionOffsets[i] = reader.ReadInt32();

            summary.TileFrameImportant = ReadImportanceBits(reader);

            if (summary.SectionOffsets.Length >= 2)
            {
                int headerStart = summary.SectionOffsets[0];
                int headerEnd = summary.SectionOffsets[1];
                reader.BaseStream.Position = headerStart;
                ReadHeaderCore(reader, summary, headerStart, headerEnd);

                int footerOffset = summary.SectionOffsets[summary.SectionOffsets.Length - 1];
                if (footerOffset > 0 && footerOffset < reader.BaseStream.Length)
                {
                    reader.BaseStream.Position = footerOffset;
                    bool marker = reader.ReadBoolean();
                    string footerName = reader.ReadString();
                    int footerId = reader.ReadInt32();
                    summary.FooterValid = marker && footerName == summary.WorldName && footerId == summary.WorldId;
                }
            }

            return summary;
        }

        public static WorldMap LoadWorld(string wldPath)
        {
            if (!File.Exists(wldPath))
                throw new FileNotFoundException(".wld file not found", wldPath);
            return LoadWorld(File.ReadAllBytes(wldPath));
        }

        public static WorldMap LoadWorld(byte[] wldBytes)
        {
            if (wldBytes == null || wldBytes.Length < 64)
                throw new InvalidDataException("Invalid .wld byte buffer.");

            using (var ms = new MemoryStream(wldBytes, writable: false))
            using (var reader = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false))
            {
                WorldHeaderSummary summary = ReadSummary(reader);
                var world = new WorldMap(summary.MaxTilesX, summary.MaxTilesY, summary.TileFrameImportant)
                {
                    FormatVersion = summary.FormatVersion,
                    WorldName = summary.WorldName,
                    SeedText = summary.SeedText,
                    WorldGeneratorVersion = summary.WorldGeneratorVersion,
                    UniqueId = summary.UniqueId ?? new byte[16],
                    WorldId = summary.WorldId,
                    GameMode = summary.GameMode,
                    IsCrimson = summary.IsCrimson ?? false,
                    MechanicalBosses = summary.MechanicalBosses,
                    HardMode = summary.HardMode,
                    DrunkWorld = summary.DrunkWorld,
                    ForTheWorthyWorld = summary.ForTheWorthyWorld,
                    NotTheBeesWorld = summary.NotTheBeesWorld,
                    RemixWorld = summary.RemixWorld,
                    TenthAnniversaryWorld = summary.TenthAnniversaryWorld,
                    DontStarveWorld = summary.DontStarveWorld,
                    NoTrapsWorld = summary.NoTrapsWorld,
                    ZenithWorld = summary.ZenithWorld,
                    SpawnX = summary.SpawnTileX,
                    SpawnY = summary.SpawnTileY,
                    DungeonX = summary.DungeonX,
                    DungeonY = summary.DungeonY,
                    SurfaceLayer = summary.SurfaceLayer,
                    RockLayer = summary.RockLayer,
                    Time = summary.Time,
                    DayTime = summary.DayTime
                };

                if (summary.SectionOffsets.Length >= 2)
                {
                    ms.Position = summary.SectionOffsets[1];
                    LoadWorldTiles(reader, world, summary.FormatVersion, summary.TileFrameImportant);

                    if (!summary.IsCrimson.HasValue)
                    {
                        // Earlier project saves ended the header at dayTime.
                        int balance = 0;
                        foreach (ushort tile in world.TileType)
                        {
                            if (tile == TileID.Crimstone) balance++;
                            else if (tile == TileID.Ebonstone) balance--;
                        }
                        world.IsCrimson = balance > 0;
                    }

                    if (summary.SectionOffsets.Length >= 3)
                    {
                        int sec2 = summary.SectionOffsets[2];
                        if (sec2 >= 0 && sec2 < wldBytes.Length)
                        {
                            ms.Position = sec2;
                            LoadWorldChests(reader, world);

                            // Store full trailing blob from section 2 onward AND preserve section 0 header
                            int headerLen = summary.SectionOffsets[1] - summary.SectionOffsets[0];
                            int tailLen = wldBytes.Length - sec2;
                            world.TrailingSectionsBlob = BuildPreservedBlob(wldBytes, summary.SectionOffsets[0], headerLen, summary.SectionOffsets, sec2, tailLen);
                        }
                    }
                }

                return world;
            }
        }

        public static void SaveWorld(WorldMap world, string wldPath)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            string dir = Path.GetDirectoryName(wldPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            byte[] data = SerializeWorld(world);
            string tmpPath = wldPath + ".tmp";
            File.WriteAllBytes(tmpPath, data);
            if (File.Exists(wldPath))
            {
                string bakPath = wldPath + ".bak";
                File.Copy(wldPath, bakPath, overwrite: true);
                File.Replace(tmpPath, wldPath, null);
            }
            else File.Move(tmpPath, wldPath);
        }

        public static byte[] SerializeWorld(WorldMap world)
        {
            using (var ms = new MemoryStream(256 * 1024))
            using (var writer = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                int version = world.FormatVersion >= 135 ? world.FormatVersion : 230;
                writer.Write(version);
                new FileMetadata { Type = SaveFileType.World, Revision = 1 }.Write(writer);

                int[] oldSections;
                byte[] preservedHeader;
                byte[] preservedTail;
                TryUnpackPreservedBlob(world.TrailingSectionsBlob, out oldSections, out preservedHeader, out preservedTail);

                short sectionCount = oldSections != null && oldSections.Length >= 3 ? (short)oldSections.Length : (short)11;
                writer.Write(sectionCount);
                long sectionTablePos = ms.Position;
                for (int i = 0; i < sectionCount; i++)
                    writer.Write(0);

                WriteImportanceBits(writer, world.TileFrameImportant);

                int[] newSections = new int[sectionCount];
                newSections[0] = (int)ms.Position;

                if (preservedHeader != null && preservedHeader.Length > 0)
                {
                    byte[] headerToWrite = PatchPreservedHeader(preservedHeader, version, world);
                    writer.Write(headerToWrite);
                }
                else
                {
                    WriteMinimalHeader(writer, world, version);
                }

                newSections[1] = (int)ms.Position;
                SaveWorldTiles(writer, world, version);

                newSections[2] = (int)ms.Position;
                SaveWorldChests(writer, world);

                if (preservedTail != null && preservedTail.Length > 0 && oldSections != null && oldSections.Length == sectionCount && sectionCount >= 4)
                {
                    int oldSec3Rel = oldSections[3] - oldSections[2];
                    if (oldSec3Rel >= 0 && oldSec3Rel < preservedTail.Length)
                    {
                        newSections[3] = (int)ms.Position;
                        int delta = newSections[3] - oldSections[3];
                        for (int i = 4; i < sectionCount; i++)
                            newSections[i] = oldSections[i] + delta;
                        writer.Write(preservedTail, oldSec3Rel, preservedTail.Length - oldSec3Rel);
                    }
                    else
                    {
                        WriteEmptyPostChestSections(writer, ms, world, newSections, sectionCount);
                    }
                }
                else
                {
                    WriteEmptyPostChestSections(writer, ms, world, newSections, sectionCount);
                }

                writer.Flush();
                ms.Position = sectionTablePos;
                for (int i = 0; i < sectionCount; i++)
                    writer.Write(newSections[i]);
                writer.Flush();
                return ms.ToArray();
            }
        }

        private static void WriteEmptyPostChestSections(BinaryWriter writer, MemoryStream ms, WorldMap world, int[] newSections, short sectionCount)
        {
            if (sectionCount > 3) newSections[3] = (int)ms.Position;
            writer.Write((short)0); // signs
            for (int i = 4; i < sectionCount - 1; i++)
                newSections[i] = (int)ms.Position;
            if (sectionCount > 0)
                newSections[sectionCount - 1] = (int)ms.Position;
            writer.Write(true);
            writer.Write(world.WorldName ?? "World");
            writer.Write(world.WorldId);
        }

        private static void LoadWorldChests(BinaryReader reader, WorldMap world)
        {
            world.Chests.Clear();
            short count = reader.ReadInt16();
            short maxItems = reader.ReadInt16();
            for (int i = 0; i < count; i++)
            {
                var chest = new WorldChest
                {
                    X = reader.ReadInt32(),
                    Y = reader.ReadInt32(),
                    Name = reader.ReadString() ?? string.Empty
                };
                for (int slot = 0; slot < maxItems; slot++)
                {
                    short stack = reader.ReadInt16();
                    if (stack > 0)
                    {
                        int netId = reader.ReadInt32();
                        byte prefix = reader.ReadByte();
                        if (slot < WorldChest.MaxSlots)
                            chest.Items[slot] = new TerrariaMod.Player.InventorySlot { itemId = netId, stack = stack, prefix = prefix };
                    }
                }
                world.Chests.Add(chest);
            }
        }

        private static void SaveWorldChests(BinaryWriter writer, WorldMap world)
        {
            var chests = world.Chests;
            writer.Write((short)chests.Count);
            writer.Write((short)WorldChest.MaxSlots);
            for (int i = 0; i < chests.Count; i++)
            {
                var c = chests[i];
                writer.Write(c.X);
                writer.Write(c.Y);
                writer.Write(c.Name ?? string.Empty);
                for (int slot = 0; slot < WorldChest.MaxSlots; slot++)
                {
                    var item = c.Items[slot];
                    if (item.IsEmpty)
                    {
                        writer.Write((short)0);
                    }
                    else
                    {
                        writer.Write((short)item.stack);
                        writer.Write(item.itemId);
                        writer.Write(item.prefix);
                    }
                }
            }
        }

        private static bool[] ReadImportanceBits(BinaryReader reader)
        {
            short importanceCount = reader.ReadInt16();
            bool[] importance = new bool[importanceCount];
            byte currentByte = 0;
            byte bitMask = 128;
            for (int i = 0; i < importanceCount; i++)
            {
                if (bitMask == 128)
                {
                    currentByte = reader.ReadByte();
                    bitMask = 1;
                }
                else
                {
                    bitMask <<= 1;
                }
                importance[i] = (currentByte & bitMask) != 0;
            }
            return importance;
        }

        private static void WriteImportanceBits(BinaryWriter writer, bool[] importance)
        {
            short count = (short)(importance != null ? importance.Length : 0);
            writer.Write(count);
            byte currentByte = 0;
            byte bitMask = 1;
            for (int i = 0; i < count; i++)
            {
                if (importance[i])
                    currentByte |= bitMask;
                if (bitMask == 128)
                {
                    writer.Write(currentByte);
                    currentByte = 0;
                    bitMask = 1;
                }
                else
                {
                    bitMask <<= 1;
                }
            }
            if (bitMask != 1)
                writer.Write(currentByte);
        }

        private static void ReadHeaderCore(BinaryReader reader, WorldHeaderSummary summary, int headerStart, int headerEnd)
        {
            int ver = summary.FormatVersion;
            summary.WorldName = reader.ReadString();
            summary.SeedText = reader.ReadString();
            summary.WorldGeneratorVersion = reader.ReadUInt64();
            summary.UniqueId = reader.ReadBytes(16);
            summary.WorldId = reader.ReadInt32();

            summary.LeftWorld = reader.ReadInt32();
            summary.RightWorld = reader.ReadInt32();
            summary.TopWorld = reader.ReadInt32();
            summary.BottomWorld = reader.ReadInt32();
            summary.MaxTilesY = reader.ReadInt32();
            summary.MaxTilesX = reader.ReadInt32();

            summary.GameMode = ver >= 209 ? reader.ReadInt32() : (reader.ReadBoolean() ? 1 : 0);
            if (ver >= 222) summary.DrunkWorld = reader.ReadBoolean();
            if (ver >= 227) summary.ForTheWorthyWorld = reader.ReadBoolean();
            if (ver >= 238) summary.TenthAnniversaryWorld = reader.ReadBoolean();
            if (ver >= 239) summary.DontStarveWorld = reader.ReadBoolean();
            if (ver >= 241) summary.NotTheBeesWorld = reader.ReadBoolean();
            if (ver >= 249) summary.RemixWorld = reader.ReadBoolean();
            if (ver >= 266) summary.NoTrapsWorld = reader.ReadBoolean();
            if (ver >= 267) summary.ZenithWorld = reader.ReadBoolean();

            if (ver >= 302) reader.ReadBoolean(); // skyblock seed
            reader.ReadInt64(); // creationTime
            if (ver >= 284) reader.ReadInt64(); // lastPlayed
            reader.ReadByte();  // moonType
            for (int i = 0; i < 3; i++) reader.ReadInt32(); // treeX
            for (int i = 0; i < 4; i++) reader.ReadInt32(); // treeStyle
            for (int i = 0; i < 3; i++) reader.ReadInt32(); // caveBackX
            for (int i = 0; i < 4; i++) reader.ReadInt32(); // caveBackStyle
            reader.ReadInt32(); // iceBackStyle
            reader.ReadInt32(); // jungleBackStyle
            reader.ReadInt32(); // hellBackStyle

            summary.SpawnTileX = reader.ReadInt32();
            summary.SpawnTileY = reader.ReadInt32();
            summary.SurfaceLayer = reader.ReadDouble();
            summary.RockLayer = reader.ReadDouble();

            long limit = headerEnd > headerStart ? Math.Min(headerEnd, reader.BaseStream.Length) : reader.BaseStream.Length;
            if (reader.BaseStream.Position + 9 <= limit)
            {
                summary.TimeOffsetInHeader = (int)(reader.BaseStream.Position - headerStart);
                summary.Time = reader.ReadDouble();
                summary.DayTime = reader.ReadBoolean();
                if (reader.BaseStream.Position + 15 <= limit)
                {
                    reader.BaseStream.Seek(6, SeekOrigin.Current); // moonPhase, bloodMoon, eclipse
                    summary.DungeonX = reader.ReadInt32();
                    summary.DungeonY = reader.ReadInt32();
                    summary.IsCrimson = reader.ReadBoolean();
                    if (reader.BaseStream.Position + 8 <= limit)
                    {
                        reader.BaseStream.Seek(4, SeekOrigin.Current); // Eye, evil boss, Skeletron, Queen Bee
                        summary.MechanicalBosses.Destroyer = reader.ReadBoolean();
                        summary.MechanicalBosses.Twins = reader.ReadBoolean();
                        summary.MechanicalBosses.SkeletronPrime = reader.ReadBoolean();
                        summary.MechanicalBosses.Any = reader.ReadBoolean();
                        if (reader.BaseStream.Position + BytesBeforeHardMode < limit)
                        {
                            reader.BaseStream.Seek(BytesBeforeHardMode, SeekOrigin.Current);
                            summary.HardMode = reader.ReadBoolean();
                        }
                    }
                }
            }
            else
            {
                summary.TimeOffsetInHeader = -1;
                summary.Time = 13500.0;
                summary.DayTime = true;
            }
        }

        private static byte[] PatchPreservedHeader(byte[] header, int version, WorldMap world)
        {
            var summary = new WorldHeaderSummary { FormatVersion = version };
            using var input = new MemoryStream(header, writable: false);
            using var reader = new BinaryReader(input);
            ReadHeaderCore(reader, summary, 0, header.Length);
            int timeOffset = summary.TimeOffsetInHeader;
            if (timeOffset < 0)
            {
                if (input.Position != header.Length)
                    throw new InvalidDataException("Incomplete world time in preserved header.");
                timeOffset = header.Length; // Legacy project header ended after rockLayer.
            }

            const int crimsonOffset = 23;
            const int mechOffset = 28;
            const int hardModeOffset = mechOffset + 4 + BytesBeforeHardMode;
            int length = header.Length - timeOffset;
            if (length < mechOffset + 4 && length != 0 && length != 9 && length != crimsonOffset + 1)
                throw new InvalidDataException("Incomplete boss progression in preserved world header.");

            byte[] patched = new byte[Math.Max(header.Length, timeOffset + hardModeOffset + 1)];
            Buffer.BlockCopy(header, 0, patched, 0, header.Length);
            using var output = new MemoryStream(patched);
            using var writer = new BinaryWriter(output);
            output.Position = timeOffset;
            writer.Write(world.Time);
            writer.Write(world.DayTime);
            output.Position = timeOffset + 15; // moonPhase/bloodMoon/eclipse precede dungeon coordinates
            writer.Write(world.DungeonX);
            writer.Write(world.DungeonY);
            output.Position = timeOffset + crimsonOffset;
            writer.Write(world.IsCrimson);
            output.Position = timeOffset + mechOffset;
            WriteMechanicalBosses(writer, world.MechanicalBosses);
            output.Position = timeOffset + hardModeOffset;
            writer.Write(world.HardMode);
            return patched;
        }

        private static void WriteMechanicalBosses(BinaryWriter writer, MechanicalBossProgress bosses)
        {
            writer.Write(bosses.Destroyer);
            writer.Write(bosses.Twins);
            writer.Write(bosses.SkeletronPrime);
            writer.Write(bosses.Any);
        }

        private static void WriteMinimalHeader(BinaryWriter writer, WorldMap world, int ver)
        {
            writer.Write(world.WorldName ?? "World");
            writer.Write(world.SeedText ?? "12345");
            writer.Write(world.WorldGeneratorVersion);
            byte[] uid = world.UniqueId != null && world.UniqueId.Length == 16 ? world.UniqueId : new byte[16];
            writer.Write(uid);
            writer.Write(world.WorldId);

            writer.Write(0);
            writer.Write(world.Width * 16);
            writer.Write(0);
            writer.Write(world.Height * 16);
            writer.Write(world.Height);
            writer.Write(world.Width);

            writer.Write(world.GameMode);
            if (ver >= 222) writer.Write(world.DrunkWorld);
            if (ver >= 227) writer.Write(world.ForTheWorthyWorld);
            if (ver >= 238) writer.Write(world.TenthAnniversaryWorld);
            if (ver >= 239) writer.Write(world.DontStarveWorld);
            if (ver >= 241) writer.Write(world.NotTheBeesWorld);
            if (ver >= 249) writer.Write(world.RemixWorld);
            if (ver >= 266) writer.Write(world.NoTrapsWorld);
            if (ver >= 267) writer.Write(world.ZenithWorld);

            if (ver >= 302) writer.Write(false); // skyblock seed
            long timestamp = DateTime.UtcNow.ToBinary();
            writer.Write(timestamp);
            if (ver >= 284) writer.Write(timestamp); // lastPlayed
            writer.Write((byte)0);
            for (int i = 0; i < 3; i++) writer.Write(world.Width);
            for (int i = 0; i < 4; i++) writer.Write(0);
            for (int i = 0; i < 3; i++) writer.Write(world.Width);
            for (int i = 0; i < 4; i++) writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);

            writer.Write(world.SpawnX);
            writer.Write(world.SpawnY);
            writer.Write(world.SurfaceLayer);
            writer.Write(world.RockLayer);
            writer.Write(world.Time);
            writer.Write(world.DayTime);
            writer.Write(0); // moon phase
            writer.Write(false); // blood moon
            writer.Write(false); // eclipse
            writer.Write(world.DungeonX);
            writer.Write(world.DungeonY);
            writer.Write(world.IsCrimson);
            writer.Write(0); // Eye, evil boss, Skeletron, Queen Bee
            WriteMechanicalBosses(writer, world.MechanicalBosses);
            writer.Write(new byte[BytesBeforeHardMode]);
            writer.Write(world.HardMode);
        }

        private static void LoadWorldTiles(BinaryReader reader, WorldMap world, int ver, bool[] importance)
        {
            int maxX = world.Width;
            int maxY = world.Height;
            for (int x = 0; x < maxX; x++)
            {
                int colBase = x * maxY;
                for (int y = 0; y < maxY; y++)
                {
                    byte b1 = reader.ReadByte();
                    byte b2 = 0, b3 = 0, b4 = 0;
                    if ((b1 & 1) != 0)
                    {
                        b2 = reader.ReadByte();
                        if ((b2 & 1) != 0)
                        {
                            b3 = reader.ReadByte();
                            if (ver >= 269 && (b3 & 1) != 0)
                                b4 = reader.ReadByte();
                        }
                    }

                    bool active = (b1 & 2) != 0;
                    ushort tileType = 0;
                    short fx = 0, fy = 0;
                    byte tColor = 0;
                    if (active)
                    {
                        tileType = (b1 & 32) != 0 ? reader.ReadUInt16() : reader.ReadByte();
                        if (importance != null && tileType < importance.Length && importance[tileType])
                        {
                            fx = reader.ReadInt16();
                            fy = reader.ReadInt16();
                        }
                        if ((b3 & 8) != 0)
                            tColor = reader.ReadByte();
                    }

                    ushort wallType = 0;
                    byte wColor = 0;
                    if ((b1 & 4) != 0)
                    {
                        wallType = reader.ReadByte();
                        if ((b3 & 16) != 0)
                            wColor = reader.ReadByte();
                    }

                    byte liquid = 0;
                    byte liqType = 0;
                    byte liqBits = (byte)((b1 & 24) >> 3);
                    if (liqBits != 0)
                    {
                        liquid = reader.ReadByte();
                        if (liqBits == 2) liqType = 1;
                        else if (liqBits == 3) liqType = 2;
                        else if ((b3 & 128) != 0) liqType = 3;
                    }

                    if ((b3 & 64) != 0)
                        wallType |= (ushort)(reader.ReadByte() << 8);

                    byte flags = (byte)(active ? 1 : 0);
                    byte wireFlags = 0;
                    if (b2 != 0)
                    {
                        if ((b2 & 2) != 0) wireFlags |= 1;   // Red
                        if ((b2 & 4) != 0) wireFlags |= 2;   // Blue
                        if ((b2 & 8) != 0) wireFlags |= 4;   // Green
                        int slopeHeader = (b2 & 112) >> 4;
                        if (active && slopeHeader == 1)
                            flags |= 2; // HalfBrick
                        else if (active && slopeHeader >= 2 && slopeHeader <= 5)
                            flags |= (byte)((slopeHeader - 1) << 2); // Slope 1..4
                    }
                    if (b3 != 0)
                    {
                        if ((b3 & 2) != 0) wireFlags |= 16;  // Actuator
                        if ((b3 & 4) != 0) wireFlags |= 32;  // InActive
                        if ((b3 & 32) != 0) wireFlags |= 8;  // Yellow
                    }

                    int rleMode = (b1 & 192) >> 6;
                    int rle = rleMode == 0 ? 0 : (rleMode == 1 ? reader.ReadByte() : reader.ReadUInt16());

                    int endY = Math.Min(maxY - 1, y + rle);
                    for (int ry = y; ry <= endY; ry++)
                    {
                        int idx = colBase + ry;
                        world.Flags[idx] = flags;
                        world.WireFlags[idx] = wireFlags;
                        world.TileType[idx] = tileType;
                        world.FrameX[idx] = fx;
                        world.FrameY[idx] = fy;
                        world.TileColor[idx] = tColor;
                        world.WallType[idx] = wallType;
                        world.WallColor[idx] = wColor;
                        world.Liquid[idx] = liquid;
                        world.LiquidType[idx] = liqType;
                    }
                    y = endY;
                }
            }
        }

        private static void SaveWorldTiles(BinaryWriter writer, WorldMap world, int ver)
        {
            int maxX = world.Width;
            int maxY = world.Height;
            bool[] imp = world.TileFrameImportant;
            byte[] buf = new byte[16];

            for (int x = 0; x < maxX; x++)
            {
                int colBase = x * maxY;
                int y = 0;
                while (y < maxY)
                {
                    int idx = colBase + y;
                    byte flags = world.Flags[idx];
                    byte wFlags = world.WireFlags[idx];
                    bool active = (flags & 1) != 0;
                    ushort tType = world.TileType[idx];
                    short fx = world.FrameX[idx];
                    short fy = world.FrameY[idx];
                    byte tCol = world.TileColor[idx];
                    ushort wType = world.WallType[idx];
                    byte wCol = world.WallColor[idx];
                    byte liq = world.Liquid[idx];
                    byte liqType = world.LiquidType[idx];

                    int rle = 0;
                    while (y + rle + 1 < maxY && rle < ushort.MaxValue)
                    {
                        int n = colBase + y + rle + 1;
                        if (world.Flags[n] != flags || world.WireFlags[n] != wFlags) break;
                        if (active && (world.TileType[n] != tType || world.FrameX[n] != fx || world.FrameY[n] != fy || world.TileColor[n] != tCol))
                            break;
                        if (world.WallType[n] != wType || world.WallColor[n] != wCol || world.Liquid[n] != liq || world.LiquidType[n] != liqType)
                            break;
                        rle++;
                    }

                    byte b1 = 0, b2 = 0, b3 = 0;
                    if ((wFlags & 1) != 0) b2 |= 2;
                    if ((wFlags & 2) != 0) b2 |= 4;
                    if ((wFlags & 4) != 0) b2 |= 8;
                    if ((wFlags & 8) != 0) b3 |= 32;
                    if ((wFlags & 16) != 0) b3 |= 2;
                    if ((wFlags & 32) != 0) b3 |= 4;
                    if (active)
                    {
                        bool halfBrick = (flags & 2) != 0;
                        int slope = (flags >> 2) & 0x7;
                        int slopeHeader = halfBrick ? 1 : (slope > 0 && slope <= 4 ? slope + 1 : 0);
                        if (slopeHeader != 0)
                            b2 |= (byte)((slopeHeader & 7) << 4);
                    }
                    int bodyPos = 3;

                    if (active)
                    {
                        b1 |= 2;
                        if (tType > 255)
                        {
                            b1 |= 32;
                            buf[bodyPos++] = (byte)(tType & 0xFF);
                            buf[bodyPos++] = (byte)(tType >> 8);
                        }
                        else
                        {
                            buf[bodyPos++] = (byte)tType;
                        }

                        if (imp != null && tType < imp.Length && imp[tType])
                        {
                            buf[bodyPos++] = (byte)(fx & 0xFF);
                            buf[bodyPos++] = (byte)(fx >> 8);
                            buf[bodyPos++] = (byte)(fy & 0xFF);
                            buf[bodyPos++] = (byte)(fy >> 8);
                        }

                        if (tCol > 0)
                        {
                            b3 |= 8;
                            buf[bodyPos++] = tCol;
                        }
                    }

                    if (wType > 0)
                    {
                        b1 |= 4;
                        buf[bodyPos++] = (byte)(wType & 0xFF);
                        if (wCol > 0)
                        {
                            b3 |= 16;
                            buf[bodyPos++] = wCol;
                        }
                    }

                    if (liq > 0)
                    {
                        if (liqType == 1) b1 |= 16;
                        else if (liqType == 2) b1 |= 24;
                        else b1 |= 8;
                        if (liqType == 3) b3 |= 128;
                        buf[bodyPos++] = liq;
                    }

                    if (wType > 255)
                    {
                        b3 |= 64;
                        buf[bodyPos++] = (byte)(wType >> 8);
                    }

                    if (rle > 0)
                    {
                        if (rle <= 255)
                        {
                            b1 |= 64;
                            buf[bodyPos++] = (byte)rle;
                        }
                        else
                        {
                            b1 |= 128;
                            buf[bodyPos++] = (byte)(rle & 0xFF);
                            buf[bodyPos++] = (byte)(rle >> 8);
                        }
                    }

                    if (b3 != 0) b2 |= 1;
                    if (b2 != 0) b1 |= 1;

                    int startPos = 2;
                    if (b3 != 0) buf[startPos] = b3;
                    else startPos = 3;

                    // Write headers cleanly right before payload
                    if (b3 != 0)
                    {
                        buf[0] = b1;
                        buf[1] = b2;
                        buf[2] = b3;
                        writer.Write(buf, 0, bodyPos);
                    }
                    else if (b2 != 0)
                    {
                        buf[1] = b1;
                        buf[2] = b2;
                        writer.Write(buf, 1, bodyPos - 1);
                    }
                    else
                    {
                        buf[2] = b1;
                        writer.Write(buf, 2, bodyPos - 2);
                    }

                    y += 1 + rle;
                }
            }
        }

        private static byte[] BuildPreservedBlob(byte[] src, int sec0, int headerLen, int[] sections, int sec2, int tailLen)
        {
            using (var ms = new MemoryStream(12 + sections.Length * 4 + headerLen + tailLen))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(sections.Length);
                for (int i = 0; i < sections.Length; i++)
                    bw.Write(sections[i]);
                bw.Write(headerLen);
                bw.Write(src, sec0, headerLen);
                bw.Write(tailLen);
                bw.Write(src, sec2, tailLen);
                return ms.ToArray();
            }
        }

        private static void TryUnpackPreservedBlob(byte[] blob, out int[] sections, out byte[] header, out byte[] tail)
        {
            sections = null;
            header = null;
            tail = null;
            if (blob == null || blob.Length < 12) return;

            using (var ms = new MemoryStream(blob))
            using (var br = new BinaryReader(ms))
            {
                int sc = br.ReadInt32();
                sections = new int[sc];
                for (int i = 0; i < sc; i++)
                    sections[i] = br.ReadInt32();
                int hLen = br.ReadInt32();
                header = br.ReadBytes(hLen);
                int tLen = br.ReadInt32();
                tail = br.ReadBytes(tLen);
            }
        }
    }
}
