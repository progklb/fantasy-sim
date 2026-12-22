using System.Collections.Generic;
using System.Linq;
using Groundwork.Foundation;

namespace FantasySim.Evolution
{
    /// <summary>How strongly a place or a way of life pushes a population towards each adaptation, 0..1.</summary>
    public sealed class Pressures
    {
        private readonly Dictionary<string, float> _strength = new Dictionary<string, float>();

        public float this[string adaptation]
        {
            get => _strength.TryGetValue(adaptation, out var v) ? v : 0f;
            set => _strength[adaptation] = MathUtil.Clamp01(value);
        }

        public IEnumerable<KeyValuePair<string, float>> All => _strength;

        /// <summary>Lets the memory of past conditions fade towards the present ones. A people is shaped by years, not by days.</summary>
        public void Drift(Pressures present, float rate)
        {
            foreach (var key in _strength.Keys.Union(present._strength.Keys).ToList())
                this[key] = MathUtil.Lerp(this[key], present[key], rate);
        }

        /// <summary>The adaptations felt most strongly, strongest first.</summary>
        public IEnumerable<KeyValuePair<string, float>> Strongest(int count, float atLeast = 0f)
            => _strength.Where(kv => kv.Value > atLeast)
                .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, System.StringComparer.Ordinal).Take(count);
    }
}
