using System;
using System.Collections.Generic;
using Groundwork.Foundation;

namespace FantasySim.Beliefs
{
    /// <summary>
    /// How strongly one person (or one community) holds each custom, 0..1. People learn customs from those around
    /// them, so sets are blended rather than copied, and anything nobody practises fades away.
    /// </summary>
    public sealed class CustomSet
    {
        /// <summary>At or above this strength a custom is actively observed.</summary>
        public const float Observed = 0.35f;
        private const float Forgotten = 0.03f;

        private readonly OrderedMap<Custom, float> _strengths = new OrderedMap<Custom, float>();

        public int Count => _strengths.Count;
        public IEnumerable<KeyValuePair<Custom, float>> All => _strengths;

        public float Strength(Custom custom) => _strengths.TryGetValue(custom, out var s) ? s : 0f;
        public bool Observes(Custom custom) => Strength(custom) >= Observed;

        public void Set(Custom custom, float strength)
        {
            strength = Math.Max(0f, Math.Min(1f, strength));
            if (strength < Forgotten) _strengths.Remove(custom);
            else _strengths[custom] = strength;
        }

        public void Adjust(Custom custom, float amount) => Set(custom, Strength(custom) + amount);

        /// <summary>Moves every custom a fraction of the way towards the strength it has in <paramref name="other"/>.</summary>
        public void BlendTowards(CustomSet other, float rate)
        {
            foreach (var custom in Union(this, other))
            {
                float mine = Strength(custom);
                Set(custom, mine + (other.Strength(custom) - mine) * rate);
            }
        }

        public void Clear() => _strengths.Clear();

        /// <summary>Weighted average of many sets: what a community as a whole believes.</summary>
        public static CustomSet Average(IReadOnlyList<(CustomSet Set, float Weight)> members)
        {
            var sums = new Dictionary<Custom, float>();
            float total = 0f;
            foreach (var (set, weight) in members)
            {
                total += weight;
                foreach (var kv in set._strengths)
                    sums[kv.Key] = (sums.TryGetValue(kv.Key, out var s) ? s : 0f) + kv.Value * weight;
            }
            var result = new CustomSet();
            if (total <= 0f) return result;
            foreach (var kv in sums) result.Set(kv.Key, kv.Value / total);
            return result;
        }

        /// <summary>1 = identical ways, 0 = nothing in common. Two people without customs are alike.</summary>
        public static float Similarity(CustomSet a, CustomSet b)
        {
            float shared = 0f, all = 0f;
            foreach (var custom in Union(a, b))
            {
                float x = a.Strength(custom), y = b.Strength(custom);
                shared += Math.Min(x, y);
                all += Math.Max(x, y);
            }
            return all <= 0f ? 1f : shared / all;
        }

        private static List<Custom> Union(CustomSet a, CustomSet b)
        {
            var list = new List<Custom>(a._strengths.Keys);
            foreach (var c in b._strengths.Keys) if (!a._strengths.ContainsKey(c)) list.Add(c);
            return list;
        }
    }
}
