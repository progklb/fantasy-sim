using System;

namespace FantasySim.World.Generation
{
    /// <summary>Seeded 2D value noise with fractal Brownian motion. Small, dependency-free, deterministic.</summary>
    public sealed class ValueNoise
    {
        private readonly int _seed;

        public ValueNoise(int seed) { _seed = seed; }

        private float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + _seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        public float Sample(float x, float y)
        {
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float tx = Smooth(x - x0), ty = Smooth(y - y0);
            float a = Hash(x0, y0), b = Hash(x0 + 1, y0);
            float c = Hash(x0, y0 + 1), d = Hash(x0 + 1, y0 + 1);
            float top = a + (b - a) * tx;
            float bottom = c + (d - c) * tx;
            return top + (bottom - top) * ty;
        }

        /// <summary>Fractal noise in roughly 0..1.</summary>
        public float Fractal(float x, float y, int octaves = 4, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f, freq = 1f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Sample(x * freq, y * freq) * amp;
                norm += amp;
                amp *= gain;
                freq *= lacunarity;
            }
            return sum / norm;
        }
    }
}
