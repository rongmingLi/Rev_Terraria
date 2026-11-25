using System;

namespace TerrariaMod.Player
{
    // Player.PlayerFrame / PlayerDrawSet.CreateCompositeData, Android 1.4.5.6.
    // State advances at the same 60 Hz as movement; render frequency does not select the gait.
    public sealed class PlayerAnimationState
    {
        public int LegFrame { get; private set; }
        public int SwimTime { get; private set; }
        private double _legCounter;
        public int WingFrame { get; private set; }
        private int _wingCounter;
        private int _wingSlot;

        public int BodyFrame => SwimTime > 0 ? (SwimTime >= 11 && SwimTime <= 20 ? 5 : 0) : LegFrame;

        public void Reset()
        {
            LegFrame = 0;
            SwimTime = 0;
            _legCounter = 0;
            WingFrame = 0;
            _wingCounter = 0;
            _wingSlot = 0;
        }

        public void BeginSwim()
        {
            if (SwimTime <= 10) SwimTime = 30;
        }

        public void Tick(double unityVelocityX, bool airborne, bool wet, bool mounted)
        {
            if (SwimTime > 0) SwimTime--;
            if (!wet) SwimTime = 0;
            if (mounted)
            {
                LegFrame = 0;
                _legCounter = 0;
            }
            else if (SwimTime > 0)
            {
                AdvanceLegs(2);
            }
            else if (airborne)
            {
                LegFrame = 5;
                _legCounter = 0;
            }
            else if (unityVelocityX != 0)
            {
                // Unity tiles/sec -> native pixels/tick, then the native counter increment.
                AdvanceLegs(Math.Abs(unityVelocityX) * 16.0 / 60.0 * 1.3);
            }
            else
            {
                LegFrame = 0;
                _legCounter = 0;
            }
        }

        private void AdvanceLegs(double amount)
        {
            _legCounter += amount;
            while (_legCounter > 8)
            {
                _legCounter -= 8;
                LegFrame++;
            }
            if (LegFrame < 7) LegFrame = 19;
            else if (LegFrame > 19) LegFrame = 7;
        }

        public static void CompositeFrame(int bodyFrame, out int column, out int frontRow, out int backRow)
        {
            frontRow = bodyFrame >= 5 ? 1 : 0;
            switch (bodyFrame)
            {
                case 0: case 5: column = 2; break;
                case 1: case 6: case 11: case 12: case 13: case 18: case 19: column = 3; break;
                case 2: case 7: case 8: case 9: case 10: column = 4; break;
                case 3: case 14: case 17: column = 5; break;
                case 4: case 15: case 16: column = 6; break;
                default: column = 2; frontRow = 0; break;
            }
            backRow = frontRow | 2;
        }

        public static int SwingBodyFrame(double elapsedFraction)
        {
            double remaining = 1 - elapsedFraction;
            return remaining < 0.333 ? 3 : remaining < 0.666 ? 2 : 1;
        }

        // Native CreateCompositeData (@ 0x1ad2e9c..0x1ad2ed8): row 1 (y=56) when armored, row 3 (y=168) when unarmored.
        public static int GetCompositeShoulderRow(bool hasBodyArmor) => hasBodyArmor ? 1 : 3;

        // Native CreateCompositeData (@ 0x1ad2b80..0x1ad2f84): compShoulderOverFrontArm is false for arm columns 3, 4 and bodyFrame 5.
        public static bool ShouldCompositeShoulderCoverFrontArm(int bodyFrame, int frontColumn) =>
            frontColumn != 3 && frontColumn != 4 && bodyFrame != 5;

        // Native SetItemAnimation (@ 0x1333308): Max(1, (int)(useAnimation * player.meleeSpeed)), where meleeSpeedMult = 1 / meleeSpeed.
        public static int ComputeSwingAnimationTicks(int effectiveAnimTicks, double meleeSpeedMultiplier)
        {
            double clampedSpeed = Math.Max(0.25, meleeSpeedMultiplier);
            return Math.Max(1, (int)(effectiveAnimTicks / clampedSpeed));
        }

        // Native ActuallyUseMiningTool (@ 0x13fba80..0x13fbab4): (int)((float)useTime * player.pickSpeed) for pick >= 1.
        public static int ComputePickaxeHitTicks(int effectiveUseTicks, double pickSpeedFactor)
        {
            float clampedFactor = (float)Math.Max(0.3, Math.Min(1.0, pickSpeedFactor));
            int ticks = (int)((float)effectiveUseTicks * clampedFactor);
            return Math.Max(1, ticks);
        }

        // Native TryHittingWall (@ 0x13fc7a4..0x13fc7b4): itemTime = sItem.useTime / 2.
        public static int ComputeHammerWallHitTicks(int effectiveUseTicks) =>
            Math.Max(1, effectiveUseTicks / 2);

        public static double LocalAimAngle(double worldAngleDegrees, int gravityDirection) =>
            worldAngleDegrees * gravityDirection;

        public enum CompositeArmStretch
        {
            Full = 0,
            None = 1,
            Quarter = 2,
            ThreeQuarters = 3
        }

        // Native UpdateCompositeArm (@ 0x1ad3124..0x1ad3188): stretch 0,1,2,3 -> row 0,3,2,1.
        private static readonly int[] CompositeStretchToRow = { 0, 3, 2, 1 };

        public static int MapCompositeArmStretchToRow(CompositeArmStretch stretch)
        {
            int idx = (int)stretch;
            return (uint)idx < (uint)CompositeStretchToRow.Length ? CompositeStretchToRow[idx] : 0;
        }

        public static void CreateCompositeArmData(
            bool enabled,
            CompositeArmStretch stretch,
            double localArmAngleDeg,
            int gravityDirection,
            bool isFront,
            out int column,
            out int row,
            out double effectiveAngleDeg)
        {
            column = isFront ? 7 : 8;
            row = enabled ? MapCompositeArmStretchToRow(stretch) : 0;
            effectiveAngleDeg = enabled ? LocalAimAngle(localArmAngleDeg, gravityDirection) : 0.0;
        }

        public static int ItemBodyFrame(int useStyle, double elapsedFraction, int movementFrame, double localAimDegrees)
        {
            // PlayerFrame's item-use switch (0x138e7f0..0x138eabc).
            switch (useStyle)
            {
                case 1: case 13: return SwingBodyFrame(elapsedFraction);
                case 2: case 3: case 12: return 3;
                case 4: return 2;
                case 5:
                    const double aimThreshold = 0.75 * 180 / Math.PI;
                    return localAimDegrees > aimThreshold ? 2 : localAimDegrees < -aimThreshold ? 4 : 3;
                case 6: return elapsedFraction * 6 < 0.5 ? 2 : 3;
                case 7: return elapsedFraction < 0.5 ? 3 : 2;
                case 8: case 9: return 0;
                case 11: return elapsedFraction < 0.5 ? 4 : elapsedFraction < 0.85 ? 3 : 2;
                default: return movementFrame;
            }
        }

        public void TickWings(int slot, bool flapping, bool airborne)
        {
            if (_wingSlot != slot)
            {
                _wingSlot = slot;
                _wingCounter = 0;
                WingFrame = 0;
            }
            int count = slot == 43 ? 7 : slot == 48 ? 8 : 4;
            int delay = slot == 43 || slot == 32 ? 3 : slot == 48 ? 2 : 4;
            if (flapping)
            {
                if (++_wingCounter > delay)
                {
                    _wingCounter = 0;
                    WingFrame++;
                    if (WingFrame >= count) WingFrame = slot == 43 ? 1 : 0;
                }
            }
            else
            {
                WingFrame = airborne ? (slot == 43 ? 6 : 3) : 0;
            }
        }
    }
}
