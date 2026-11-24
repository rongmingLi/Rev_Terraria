using System;
using TerrariaMod.Data;

namespace TerrariaMod.Player
{
    public enum MountMotionState { Standing, Running, InAir, Flying, Swimming, Dashing }

    /// <summary>Mount.UpdateFrame's six frame ranges, driven once per 60 Hz simulation tick.</summary>
    public sealed class PlayerMountAnimation
    {
        private int _mountId = -1;
        private double _counter;
        private int _idleTicks;
        private int _idleStart;
        private readonly Random _random;
        public int Frame { get; private set; }
        public MountMotionState Motion { get; private set; }

        public PlayerMountAnimation(int seed = 0) => _random = seed == 0 ? new Random() : new Random(seed);

        public void Reset()
        {
            _mountId = -1;
            Frame = 0;
            _counter = 0;
            _idleTicks = 0;
            _idleStart = 0;
            Motion = MountMotionState.Standing;
        }

        public static MountMotionState ResolveMotion(MountDefinition mount, double velocityX, bool grounded,
            bool wet, bool flying, bool dashing)
        {
            if (wet && mount.swimFrameCount > 0) return MountMotionState.Swimming;
            if (!grounded) return flying && mount.flyingFrameCount > 0 ? MountMotionState.Flying : MountMotionState.InAir;
            if (dashing && mount.dashingFrameCount > 0) return MountMotionState.Dashing;
            return velocityX != 0 ? MountMotionState.Running : MountMotionState.Standing;
        }

        public void Tick(MountDefinition mount, MountMotionState motion, double velocityX, double velocityY,
            int facing = 1, bool wet = false)
        {
            if (mount == null || !mount.hasAnimationData) { Reset(); return; }
            if (_mountId != mount.id)
            {
                Reset();
                _mountId = mount.id;
                _idleStart = _random.Next(900, 1500);
                Frame = mount.standingFrameStart;
            }
            if (motion != Motion)
            {
                // Native keeps phase through these mounts' related motion states.
                bool preserve = mount.id == 48 && (motion == MountMotionState.Running || motion == MountMotionState.InAir) ||
                    mount.id == 61 && motion != MountMotionState.Dashing ||
                    mount.id == 55 && (motion == MountMotionState.Running || motion == MountMotionState.Swimming || motion == MountMotionState.Dashing);
                if (!preserve) _counter = 0;
                _idleTicks = 0;
                Motion = motion;
            }

            GetRange(mount, motion, out int start, out int count, out int delay);
            bool idle = motion == MountMotionState.Standing && mount.idleFrameCount > 0 && ++_idleTicks >= _idleStart;
            if (idle)
            {
                int elapsed = _idleTicks - _idleStart;
                int duration = Math.Max(1, mount.idleFrameCount * Math.Max(1, mount.idleFrameDelay));
                if (elapsed < duration || mount.idleFrameLoop)
                {
                    Frame = mount.idleFrameStart + elapsed / Math.Max(1, mount.idleFrameDelay) % mount.idleFrameCount;
                    return;
                }
                _idleTicks = 0;
                _idleStart = _random.Next(900, 1500);
            }
            if (count <= 0) { Frame = Clamp(mount.standingFrameStart, 0, Math.Max(0, mount.totalFrames - 1)); return; }
            double vx = velocityX * 16 / 60;
            double vy = velocityY * 16 / 60;
            double speed = Math.Sqrt(vx * vx + vy * vy);
            double amount = 1;
            if (motion == MountMotionState.Running || motion == MountMotionState.Dashing)
            {
                amount = Math.Abs(vx);
                if ((mount.id == 9 || mount.id == 46) && vx * facing < 0) amount = -amount;
                if (mount.id == 44) amount = Math.Max(1, Math.Abs(vx) * 0.25);
                else if (mount.id == 48) amount = Math.Max(0.5, speed * 0.125);
                else if (mount.id == 50) amount *= 0.5;
                else if (mount.id == 56) amount = Math.Max(1, Math.Min(2, speed * 0.5));
                else if (mount.id == 55 && wet) amount = speed;
            }
            else if (motion == MountMotionState.Swimming) amount = (int)((Math.Abs(vx) + Math.Abs(vy)) * 0.5);
            else if ((motion == MountMotionState.InAir || motion == MountMotionState.Flying) && (mount.id == 56 || mount.id == 61))
                amount = Math.Max(1, Math.Min(2, speed * 0.5));

            _counter += amount;
            // Native advances at most one frame per tick and retains the counter residual.
            if (_counter > delay) { _counter -= Math.Max(1, delay); Frame++; }
            else if (_counter < 0) { _counter += Math.Max(1, delay); Frame--; }
            if (Frame < start) Frame = amount < 0 ? start + count - 1 : start;
            else if (Frame >= start + count) Frame = start;
            if (mount.id == 4 && motion == MountMotionState.InAir) Frame = velocityY > 0 ? 3 : 6;
            Frame = Clamp(Frame, 0, Math.Max(0, mount.totalFrames - 1));
        }

        public int RiderOffsetPixels(MountDefinition mount) => mount != null && mount.playerYOffsets != null &&
            Frame >= 0 && Frame < mount.playerYOffsets.Length ? mount.playerYOffsets[Frame] : 0;

        public static void GetRange(MountDefinition mount, MountMotionState state, out int start, out int count, out int delay)
        {
            switch (state)
            {
                case MountMotionState.Running: start = mount.runningFrameStart; count = mount.runningFrameCount; delay = mount.runningFrameDelay; break;
                case MountMotionState.InAir: start = mount.inAirFrameStart; count = mount.inAirFrameCount; delay = mount.inAirFrameDelay; break;
                case MountMotionState.Flying: start = mount.flyingFrameStart; count = mount.flyingFrameCount; delay = mount.flyingFrameDelay; break;
                case MountMotionState.Swimming: start = mount.swimFrameStart; count = mount.swimFrameCount; delay = mount.swimFrameDelay; break;
                case MountMotionState.Dashing: start = mount.dashingFrameStart; count = mount.dashingFrameCount; delay = mount.dashingFrameDelay; break;
                default: start = mount.standingFrameStart; count = mount.standingFrameCount; delay = mount.standingFrameDelay; break;
            }
        }

        private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));
    }
}
