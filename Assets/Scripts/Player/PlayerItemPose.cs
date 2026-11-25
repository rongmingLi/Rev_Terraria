using System;

namespace TerrariaMod.Player
{
    // Ordinary useStyle 1 / 3 item locations from Player.ItemCheck_ApplyUseStyle.
    // Coordinates are pixels from the player's feet, facing right, with +Y up.
    public readonly struct PlayerItemPose
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Rotation;

        private PlayerItemPose(double x, double y, double rotation)
        {
            X = x;
            Y = y;
            Rotation = rotation;
        }

        // Native ItemID.Sets.BetterMeleeItemLocation (@ 0x1a6b304..0x1a6b32c): only BreakerBlade (426).
        public static bool IsBetterMeleeItemLocation(int itemId) => itemId == 426;

        // Native DrawPlayer_27_HeldItem (@ 0x1af20f8..0x1af2284): per-item pixel shift from bottom-left origin (0, height).
        public static void GetSwingOriginAdjustPx(int itemId, out double adjustX, out double adjustY)
        {
            switch (itemId)
            {
                case 426:  // BreakerBlade
                case 797:  // FleshGrinder
                case 1506: // SpectrePickaxe
                    adjustX = 6;
                    adjustY = 6;
                    return;
                case 104:  // TheBreaker
                case 204:  // WarAxeoftheNight variant / MeteorHamaxe
                case 3349: // ExoticScimitar
                case 5094:
                case 5095: // LucyTheAxe
                case 5096:
                case 5097:
                    adjustX = 4;
                    adjustY = 4;
                    return;
                default:
                    adjustX = 0;
                    adjustY = 0;
                    return;
            }
        }

        public static PlayerItemPose Swing(double progress, double width, double height, bool betterGrip, int itemId)
        {
            double remaining = 1 - Math.Max(0, Math.Min(1, progress));
            bool broadswordAdjustment = itemId == 2320 || itemId == 2330 || itemId == 2341;
            double x, downY, gripX, gripY;
            if (remaining < 0.333)
            {
                double offset = width < 33 ? 10 : width < 52 ? 14 : width < 64 ? 24 : width < 92 ? 28 : 38;
                if (broadswordAdjustment) offset += 8;
                else if (itemId == 671) offset += 12;
                x = width * 0.5 - offset;
                // Native ItemCheck_ApplyUseStyle (@ 0x13e6434..0x13e74a0): itemLocation.Y = position.Y + 24f.
                downY = 24;
                gripX = -4; gripY = 1;
            }
            else if (remaining < 0.666)
            {
                double offset = width < 33 ? 10 : width < 52 ? 18 : width < 64 ? 24 : width < 92 ? 28 : 38;
                if (broadswordAdjustment) offset += 4;
                else if (itemId == 671) offset += 6;
                x = width * 0.5 - offset;
                downY = height < 33 ? 8 : height < 53 ? 10 : height < 65 ? 12 : 14;
                if (broadswordAdjustment) downY += 4;
                if (itemId == 671) downY += 10;
                gripX = -6; gripY = -4;
            }
            else
            {
                double offset = width < 33 ? 6 : width < 48 ? 14 : width < 52 ? 18 : width < 64 ? 24 : width < 92 ? 28 : 38;
                if (broadswordAdjustment) offset += 4;
                else if (itemId == 671) offset += 8;
                x = -(width * 0.5 - offset);
                downY = height < 53 ? 10 : height < 65 ? 12 : 14;
                if (broadswordAdjustment) downY += 4;
                if (itemId == 671) downY += 8;
                gripX = 4; gripY = -2;
            }
            if (betterGrip) { x += gripX; downY += gripY; }
            return new PlayerItemPose(x, 42 - downY, (remaining - 0.5) * 3.5 + 0.3);
        }

        public static PlayerItemPose Thrust(double progress, double width, double itemScale, int itemId)
        {
            double remaining = 1 - Math.Max(0, Math.Min(1, progress));
            double extension = remaining * width * itemScale * 1.2 - 10;
            if (extension < 4) extension = 8;
            double x = width * 2 - 4 - extension;
            if (itemId == 950 || itemId == 4707) x -= 6;
            return new PlayerItemPose(x, 18, -0.8);
        }
    }
}
