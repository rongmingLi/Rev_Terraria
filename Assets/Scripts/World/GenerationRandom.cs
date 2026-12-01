using System;

namespace TerrariaMod.World
{
    /// <summary>Stable subtractive generator. SetSeed/InternalSample: native 0x19d7004/0x19d71d4.</summary>
    public sealed class GenerationRandom : Random
    {
        private readonly int[] _state = new int[56];
        private int _index;

        public GenerationRandom(int seed) : base(0) => Reset(seed);

        public void Reset(int seed)
        {
            Array.Clear(_state, 0, _state.Length);
            int previous = unchecked(161803398 - (seed == int.MinValue ? int.MaxValue : Math.Abs(seed)));
            _state[55] = previous;
            int current = 1;
            for (int i = 1; i < 55; i++)
            {
                int slot = 21 * i % 55;
                _state[slot] = current;
                current = unchecked(previous - current);
                if (current < 0) current = unchecked(current + int.MaxValue);
                previous = _state[slot];
            }
            for (int round = 0; round < 4; round++)
                for (int i = 1; i < 56; i++)
                {
                    _state[i] = unchecked(_state[i] - _state[1 + (i + 30) % 55]);
                    if (_state[i] < 0) _state[i] = unchecked(_state[i] + int.MaxValue);
                }
            _index = 0;
        }

        public override int Next()
        {
            int next = _index == 55 ? 1 : _index + 1;
            int other = next + 21;
            if (other > 55) other -= 55;
            int value = unchecked(_state[next] - _state[other]);
            if (value == int.MaxValue) value--;
            if (value < 0) value = unchecked(value + int.MaxValue);
            _state[next] = value;
            _index = next;
            return value;
        }

        protected override double Sample() => Next() * (1.0 / int.MaxValue);
        public override double NextDouble() => Sample();

        public override int Next(int maxValue)
        {
            if (maxValue < 0) throw new ArgumentOutOfRangeException(nameof(maxValue));
            return (int)(Sample() * maxValue);
        }

        public override int Next(int minValue, int maxValue)
        {
            if (minValue > maxValue) throw new ArgumentOutOfRangeException(nameof(minValue));
            long range = (long)maxValue - minValue;
            if (range <= int.MaxValue) return (int)(Sample() * range) + minValue;
            int value = Next();
            if ((Next() & 1) == 0) value = -value;
            double sample = (value + (double)int.MaxValue - 1) / (2.0 * int.MaxValue - 1);
            return (int)((long)(sample * range) + minValue);
        }

        public override void NextBytes(byte[] buffer)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            for (int i = 0; i < buffer.Length; i++) buffer[i] = (byte)(Next() & 255);
        }
    }
}
