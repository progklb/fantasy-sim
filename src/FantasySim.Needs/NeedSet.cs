using System;
using System.Collections;
using System.Collections.Generic;

namespace FantasySim.Needs
{
    /// <summary>
    /// The collection of needs owned by one creature. Handles decay and reports harm from critical needs.
    /// </summary>
    public sealed class NeedSet : IEnumerable<Need>
    {
        private readonly Dictionary<string, Need> _needs = new Dictionary<string, Need>();
        private readonly List<Need> _ordered = new List<Need>();

        public NeedSet() { }

        public NeedSet(IEnumerable<NeedDefinition> definitions, float initial = 1f)
        {
            foreach (var d in definitions) Add(new Need(d, initial));
        }

        public void Add(Need need)
        {
            if (_needs.ContainsKey(need.Definition.Key))
                throw new InvalidOperationException($"Need '{need.Definition.Key}' already present.");
            _needs[need.Definition.Key] = need;
            _ordered.Add(need);
        }

        public bool Has(NeedDefinition def) => _needs.ContainsKey(def.Key);

        public Need this[NeedDefinition def] => _needs[def.Key];

        public Need? TryGet(NeedDefinition def) => _needs.TryGetValue(def.Key, out var n) ? n : null;

        /// <summary>Satisfaction of a need, or 1 if the creature does not have it.</summary>
        public float Satisfaction(NeedDefinition def) => _needs.TryGetValue(def.Key, out var n) ? n.Satisfaction : 1f;

        public float Urgency(NeedDefinition def) => _needs.TryGetValue(def.Key, out var n) ? n.Urgency : 0f;

        /// <summary>
        /// Decays every need. The optional modifier lets the caller scale decay per need
        /// (e.g. warmth decays faster in the cold, rest decays slower while sleeping).
        /// Returns total harm (hit points) caused by critical needs during this period.
        /// </summary>
        public float Tick(float hours, Func<Need, float>? modifier = null)
        {
            float harm = 0f;
            foreach (var need in _ordered)
            {
                float m = modifier == null ? 1f : modifier(need);
                need.Decay(hours, m);
                if (need.IsCritical) harm += need.Definition.HarmPerHour * hours;
            }
            return harm;
        }

        /// <summary>The need with the highest weighted urgency.</summary>
        public Need? MostUrgent()
        {
            Need? best = null;
            float bestScore = -1f;
            foreach (var n in _ordered)
            {
                float s = n.Urgency * n.Definition.Weight;
                if (s > bestScore) { best = n; bestScore = s; }
            }
            return best;
        }

        /// <summary>Overall wellbeing 0..1, a weighted average of satisfaction.</summary>
        public float Wellbeing
        {
            get
            {
                float total = 0f, weights = 0f;
                foreach (var n in _ordered) { total += n.Satisfaction * n.Definition.Weight; weights += n.Definition.Weight; }
                return weights <= 0f ? 1f : total / weights;
            }
        }

        public IEnumerator<Need> GetEnumerator() => _ordered.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
