using System;
using System.Collections.Generic;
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
        public bool DownedSkeletron;
        public bool DownedPlantera;
        public bool DownedGolem;
        public bool SavedMechanic;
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
    public static partial class WorldSaveIO
    {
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
            {
                string bakOnly = wldPath + ".bak";
                if (File.Exists(bakOnly))
                {
                    UnityEngine.Debug.LogWarning($"[WorldSaveIO] Primary world missing, recovering from backup: {bakOnly}");
                    return LoadWorld(File.ReadAllBytes(bakOnly));
                }
                throw new FileNotFoundException(".wld file not found", wldPath);
            }

            // Vanilla playWorldCallBack (Figure 4 & 6): retry primary load once, then fall back to .bak if present.
            Exception lastError = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    return LoadWorld(File.ReadAllBytes(wldPath));
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            string bakPath = wldPath + ".bak";
            if (File.Exists(bakPath))
            {
                UnityEngine.Debug.LogWarning($"[WorldSaveIO] Primary load failed twice ({lastError?.Message}); falling back to backup {bakPath}.");
                return LoadWorld(File.ReadAllBytes(bakPath));
            }
            throw new InvalidDataException($"Failed to load world '{wldPath}' after 2 attempts.", lastError);
        }

        public static WorldMap LoadWorld(byte[] wldBytes) => LoadWorldInternal(wldBytes, postLoadCleanup: true);

        /// <summary>
        /// Vanilla WorldFile.ValidateWorld (@ 0x1a19ecc, Figure 3):
        /// re-reads serialized bytes to verify header, section pointers, tile RLE, chests, and footer integrity.
        /// </summary>
        public static bool ValidateWorld(byte[] wldBytes, WorldMap expected = null) =>
            ValidateWorld(wldBytes, expected, expectedChestCount: null);

        private static bool ValidateWorld(byte[] wldBytes, WorldMap expected, int? expectedChestCount)
        {
            try
            {
                var verified = LoadWorldInternal(wldBytes, postLoadCleanup: false);
                if (verified == null || verified.Width <= 0 || verified.Height <= 0)
                    return false;
                if (expected != null)
                {
                    if (verified.Width != expected.Width || verified.Height != expected.Height)
                        return false;
                    if (verified.WorldId != expected.WorldId)
                        return false;
                    if (verified.Chests.Count != (expectedChestCount ?? GetSerializableChests(expected).Count))
                        return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static WorldMap LoadWorldInternal(byte[] wldBytes, bool postLoadCleanup)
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
                    DownedSkeletron = summary.DownedSkeletron,
                    DownedPlantera = summary.DownedPlantera,
                    DownedGolem = summary.DownedGolem,
                    SavedMechanic = summary.SavedMechanic,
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
                    int sec1 = summary.SectionOffsets[1];
                    if (sec1 < 0 || sec1 >= wldBytes.Length)
                        throw new InvalidDataException($"Invalid tile section offset {sec1}.");
                    ms.Position = sec1;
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
                        if (sec2 < 0 || sec2 >= wldBytes.Length)
                            throw new InvalidDataException($"Invalid chest section offset {sec2}.");
                        ms.Position = sec2;
                        LoadWorldChests(reader, world);

                        // Store full trailing blob from section 2 onward AND preserve section 0 header
                        int headerLen = summary.SectionOffsets[1] - summary.SectionOffsets[0];
                        int tailLen = wldBytes.Length - sec2;
                        world.TrailingSectionsBlob = BuildPreservedBlob(wldBytes, summary.SectionOffsets[0], headerLen, summary.SectionOffsets, sec2, tailLen);
                    }

                    // Vanilla LoadFooter (@ 0x1a27cf8, Figure 5): validate footer flag, world name, and world ID.
                    if (summary.SectionOffsets.Length >= 4)
                    {
                        int lastSec = summary.SectionOffsets[summary.SectionOffsets.Length - 1];
                        if (lastSec <= 0 || lastSec > wldBytes.Length - 5)
                        {
                            throw new InvalidDataException(
                                $"Invalid world footer offset {lastSec} (length={wldBytes.Length}).");
                        }
                        ms.Position = lastSec;
                        bool footerValid = reader.ReadBoolean();
                        string footerName = reader.ReadString();
                        int footerId = reader.ReadInt32();
                        if (!footerValid || footerId != summary.WorldId ||
                            !string.Equals(footerName, summary.WorldName, StringComparison.Ordinal))
                        {
                            throw new InvalidDataException(
                                $"World footer mismatch (valid={footerValid}, name='{footerName}' vs '{summary.WorldName}', id={footerId} vs {summary.WorldId}).");
                        }
                    }
                }

                if (postLoadCleanup)
                {
                    // Vanilla WorldFile.LoadWorld post-load settle (Figure 5: QuickWater / WaterCheck up to 100000 iterations).
                    GenerationLiquidSettler.Settle(world, 100000);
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

            // Vanilla InternalSaveWorld (Figure 3): keep previous bytes, write, read back & ValidateWorld, then roll .bak or rollback.
            byte[] previousBytes = File.Exists(wldPath) ? File.ReadAllBytes(wldPath) : null;
            var chests = GetSerializableChests(world);
            byte[] data = SerializeWorld(world, chests);
            string tmpPath = wldPath + ".tmp";
            File.WriteAllBytes(tmpPath, data);

            byte[] readBack = File.ReadAllBytes(tmpPath);
            if (!ValidateWorld(readBack, world, chests.Count))
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                if (previousBytes != null && !File.Exists(wldPath))
                    File.WriteAllBytes(wldPath, previousBytes);
                throw new InvalidDataException($"World save validation failed for '{wldPath}'; previous save preserved.");
            }

            if (previousBytes != null)
            {
                string bakPath = wldPath + ".bak";
                File.WriteAllBytes(bakPath, previousBytes);
                File.Replace(tmpPath, wldPath, null);
            }
            else
            {
                File.Move(tmpPath, wldPath);
            }

            if (chests.Count != world.Chests.Count)
                world.Chests.RemoveAll(chest => !HasSavedContainerTiles(world, chest));
        }

        public static byte[] SerializeWorld(WorldMap world) =>
            SerializeWorld(world, GetSerializableChests(world));

        private static byte[] SerializeWorld(WorldMap world, IReadOnlyList<WorldChest> chests)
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

                bool[] frameImportance = world.TileFrameImportant;
                if (frameImportance == null || frameImportance.Length <= TileID.Platforms || !frameImportance[TileID.Platforms])
                {
                    var updated = new bool[Math.Max(frameImportance?.Length ?? 0, TileID.Platforms + 1)];
                    frameImportance?.CopyTo(updated, 0);
                    updated[TileID.Platforms] = true;
                    frameImportance = updated;
                }
                WriteImportanceBits(writer, frameImportance);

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
                SaveWorldTiles(writer, world, version, frameImportance);

                newSections[2] = (int)ms.Position;
                SaveWorldChests(writer, chests);

                if (preservedTail != null && preservedTail.Length > 0 && oldSections != null && oldSections.Length == sectionCount && sectionCount >= 4)
                {
                    int oldSec3Rel = oldSections[3] - oldSections[2];
                    int oldFooterRel = oldSections[sectionCount - 1] - oldSections[2];
                    if (oldSec3Rel >= 0 && oldSec3Rel < preservedTail.Length)
                    {
                        newSections[3] = (int)ms.Position;
                        int delta = newSections[3] - oldSections[3];
                        for (int i = 4; i < sectionCount; i++)
                            newSections[i] = oldSections[i] + delta;
                        if (oldFooterRel >= oldSec3Rel && oldFooterRel <= preservedTail.Length)
                        {
                            writer.Write(preservedTail, oldSec3Rel, oldFooterRel - oldSec3Rel);
                            newSections[sectionCount - 1] = (int)ms.Position;
                            writer.Write(true);
                            writer.Write(world.WorldName ?? "World");
                            writer.Write(world.WorldId);
                        }
                        else
                        {
                            writer.Write(preservedTail, oldSec3Rel, preservedTail.Length - oldSec3Rel);
                        }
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

        private static void SaveWorldTiles(BinaryWriter writer, WorldMap world, int ver, bool[] imp)
        {
            int maxX = world.Width;
            int maxY = world.Height;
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
