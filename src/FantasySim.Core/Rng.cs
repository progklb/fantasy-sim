using System;
using System.Collections.Generic;

namespace FantasySim.Core
{
    /// <summary>
    /// Deterministic, seedable pseudo random generator (xoshiro128**).
    /// Every random decision in the simulation flows through an Rng so a seed fully reproduces a world.
    /// </summary>
    public sealed class Rng
    {
        private uint _s0, _s1, _s2, _s3;

        public int Seed { get; }

        public Rng(int seed)
        {
            Seed = seed;
            ulong sm = (ulong)(uint)seed ^ 0x9E3779B97F4A7C15UL;
            _s0 = (uint)SplitMix(ref sm);
            _s1 = (uint)SplitMix(ref sm);
            _s2 = (uint)SplitMix(ref sm);
            _s3 = (uint)SplitMix(ref sm);
            if ((_s0 | _s1 | _s2 | _s3) == 0) _s0 = 1;
        }

        private static ulong SplitMix(ref ulong x)
        {
            ulong z = (x += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        private static uint Rotl(uint x, int k) => (x << k) | (x >> (32 - k));

        public uint NextUInt()
        {
            uint result = Rotl(_s1 * 5, 7) * 9;
            uint t = _s1 << 9;
            _s2 ^= _s0;
            _s3 ^= _s1;
            _s1 ^= _s2;
            _s0 ^= _s3;
            _s2 ^= t;
            _s3 = Rotl(_s3, 11);
            return result;
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        /// <summary>Uniform int in [0, maxExclusive).</summary>
        public int Next(int maxExclusive)
        {
            if (maxExclusive <= 0) return 0;
            return (int)((ulong)NextUInt() * (ulong)maxExclusive >> 32);
        }

        /// <summary>Uniform int in [min, maxInclusive].</summary>
        public int Range(int min, int maxInclusive) => min + Next(maxInclusive - min + 1);

        public float Range(float min, float max) => min + NextFloat() * (max - min);

        public bool Chance(float probability) => NextFloat() < probability;

        /// <summary>Normally distributed value (Box-Muller).</summary>
        public float Gaussian(float mean = 0f, float stdDev = 1f)
        {
            float u1 = 1f - NextFloat();
            float u2 = NextFloat();
            float n = MathF.Sqrt(-2f * MathF.Log(u1)) * MathF.Sin(2f * MathF.PI * u2);
            return mean + n * stdDev;
        }

        public T Pick<T>(IReadOnlyList<T> items) => items[Next(items.Count)];

        public T PickWeighted<T>(IReadOnlyList<T> items, Func<T, float> weight)
        {
            float total = 0f;
            for (int i = 0; i < items.Count; i++) total += Math.Max(0f, weight(items[i]));
            if (total <= 0f) return items[Next(items.Count)];
            float roll = NextFloat() * total;
            for (int i = 0; i < items.Count; i++)
            {
                roll -= Math.Max(0f, weight(items[i]));
                if (roll <= 0f) return items[i];
            }
            return items[items.Count - 1];
        }

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        /// <summary>Creates an independent generator derived from this one (useful for sub-systems).</summary>
        public Rng Fork(int salt) => new Rng((int)NextUInt() ^ (salt * 486187739));
    }
}
