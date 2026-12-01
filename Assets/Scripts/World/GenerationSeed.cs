using System;
using System.Globalization;

namespace TerrariaMod.World
{
    public static class GenerationSeed
    {
        // WorldFileData.TranslateSeed (0x1a2e660), Crc32.Calculate(string) (0xcfddec).
        // The string CRC consumes the LOW BYTE of each UTF-16 code unit, not UTF-8 bytes.
        public static int Translate(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int numeric))
                return numeric == int.MinValue ? int.MaxValue : Math.Abs(numeric);
            uint crc = uint.MaxValue;
            foreach (char codeUnit in text)
            {
                crc ^= (byte)codeUnit;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
            }
            return unchecked((int)~crc);
        }
    }
}
