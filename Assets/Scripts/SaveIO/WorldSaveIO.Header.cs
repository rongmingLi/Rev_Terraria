using System;
using System.IO;
using TerrariaMod.World;

namespace TerrariaMod.SaveIO
{
    public static partial class WorldSaveIO
    {
        // From the byte after downedMechBossAny to hardMode (world versions 135+):
        // three bosses, three rescued NPCs, four events, orb/meteor flags, orb count, altar count.
        private const int BytesBeforeHardMode = 3 + 3 + 4 + 2 + 1 + sizeof(int);
        private const int SavedMechanicOffsetAfterMechanicalBosses = 5;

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
                        reader.BaseStream.Seek(2, SeekOrigin.Current); // Eye and evil boss
                        summary.DownedSkeletron = reader.ReadBoolean();
                        reader.ReadBoolean(); // Queen Bee
                        summary.MechanicalBosses.Destroyer = reader.ReadBoolean();
                        summary.MechanicalBosses.Twins = reader.ReadBoolean();
                        summary.MechanicalBosses.SkeletronPrime = reader.ReadBoolean();
                        summary.MechanicalBosses.Any = reader.ReadBoolean();
                        long afterMechs = reader.BaseStream.Position;
                        if (afterMechs < limit)
                            summary.DownedPlantera = reader.ReadBoolean();
                        if (afterMechs + 1 < limit)
                            summary.DownedGolem = reader.ReadBoolean();
                        if (afterMechs + SavedMechanicOffsetAfterMechanicalBosses < limit)
                        {
                            reader.BaseStream.Position = afterMechs + SavedMechanicOffsetAfterMechanicalBosses;
                            summary.SavedMechanic = reader.ReadBoolean();
                        }
                        if (afterMechs + BytesBeforeHardMode < limit)
                        {
                            reader.BaseStream.Position = afterMechs + BytesBeforeHardMode;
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
            using var reader = new BinaryReader(input, System.Text.Encoding.UTF8, leaveOpen: true);
            string preservedName = reader.ReadString();
            int afterNameOffset = (int)input.Position;
            input.Position = 0;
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

            string desiredName = world.WorldName ?? "World";
            byte[] sourceHeader = header;
            if (!string.Equals(preservedName, desiredName, StringComparison.Ordinal))
            {
                using var renamed = new MemoryStream(header.Length + 64);
                using (var nameWriter = new BinaryWriter(renamed, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    nameWriter.Write(desiredName);
                    nameWriter.Flush();
                    int delta = (int)renamed.Position - afterNameOffset;
                    renamed.Write(header, afterNameOffset, header.Length - afterNameOffset);
                    timeOffset += delta;
                }
                sourceHeader = renamed.ToArray();
            }

            byte[] patched = new byte[Math.Max(sourceHeader.Length, timeOffset + hardModeOffset + 1)];
            Buffer.BlockCopy(sourceHeader, 0, patched, 0, sourceHeader.Length);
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
            output.Position = timeOffset + mechOffset - 2;
            writer.Write(world.DownedSkeletron);
            output.Position = timeOffset + mechOffset;
            WriteMechanicalBosses(writer, world.MechanicalBosses);
            WriteDungeonProgressAfterMechs(writer, world);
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

        private static void WriteDungeonProgressAfterMechs(BinaryWriter writer, WorldMap world)
        {
            long position = writer.BaseStream.Position;
            writer.Write(world.DownedPlantera);
            writer.Write(world.DownedGolem);
            writer.BaseStream.Position = position + SavedMechanicOffsetAfterMechanicalBosses;
            writer.Write(world.SavedMechanic);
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
            writer.Write((ushort)0); // Eye and evil boss
            writer.Write(world.DownedSkeletron);
            writer.Write(false); // Queen Bee
            WriteMechanicalBosses(writer, world.MechanicalBosses);
            long afterMechs = writer.BaseStream.Position;
            writer.Write(new byte[BytesBeforeHardMode]);
            writer.BaseStream.Position = afterMechs;
            WriteDungeonProgressAfterMechs(writer, world);
            writer.BaseStream.Position = afterMechs + BytesBeforeHardMode;
            writer.Write(world.HardMode);
        }
    }
}
