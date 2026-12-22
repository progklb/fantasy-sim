using System.Collections.Generic;
using System.Linq;
using Groundwork.Foundation;

namespace FantasySim.Beliefs
{
    /// <summary>A custom a community has taken up, and the story of how that happened.</summary>
    public sealed class Tradition
    {
        public Custom Custom { get; }
        /// <summary>Why it began, e.g. "after the plague of year 3". Null if it was always so.</summary>
        public string? Origin { get; }
        public long SinceTick { get; }
        public float Strength { get; internal set; }

        public Tradition(Custom custom, string? origin, long sinceTick, float strength)
        {
            Custom = custom; Origin = origin; SinceTick = sinceTick; Strength = strength;
        }

        public override string ToString() => Origin == null ? Custom.Describe() : Custom.Describe() + ", " + Origin;
    }

    /// <summary>
    /// The living culture of a community. It has no will of its own: it is recomputed from what the members believe,
    /// and it reports which traditions were taken up or abandoned along the way.
    /// </summary>
    public sealed class FolkCulture
    {
        /// <summary>A tradition dies out below this. Lower than the threshold for adopting one, so traditions don't flicker.</summary>
        private const float LapseBelow = 0.2f;

        private readonly OrderedMap<Custom, Tradition> _traditions = new OrderedMap<Custom, Tradition>();
        private readonly OrderedMap<Custom, string> _stories = new OrderedMap<Custom, string>();

        public CustomSet Customs { get; private set; } = new CustomSet();
        public IEnumerable<Tradition> Traditions => _traditions.Values.OrderByDescending(t => t.Strength);

        public bool Keeps(Custom custom) => _traditions.ContainsKey(custom);
        public Tradition? Find(Custom custom) => _traditions.TryGetValue(custom, out var t) ? t : null;

        /// <summary>Remembers why people started to hold a custom, for when (if) it becomes a tradition.</summary>
        public void Explain(Custom custom, string story)
        {
            if (!_traditions.ContainsKey(custom)) _stories[custom] = story;
        }

        /// <summary>Copies the stories and traditions of the community this one split from.</summary>
        public void InheritFrom(FolkCulture parent)
        {
            Customs = CustomSet.Average(new[] { (parent.Customs, 1f) });
            foreach (var t in parent._traditions.Values) _traditions[t.Custom] = new Tradition(t.Custom, t.Origin, t.SinceTick, t.Strength);
        }

        /// <summary>A community honours one calling above all others. A newcomer must clearly outshine the current favourite.</summary>
        private bool IsFavourite(Custom honour, float strength)
        {
            foreach (var kv in Customs.All)
            {
                if (kv.Key.Kind != CustomKind.HonouredCalling || kv.Key == honour) continue;
                float lead = _traditions.ContainsKey(kv.Key) ? 0.1f : _traditions.ContainsKey(honour) ? -0.1f : 0f;
                if (kv.Value + lead > strength || kv.Value + lead == strength && string.CompareOrdinal(kv.Key.Subject, honour.Subject) < 0) return false;
            }
            return true;
        }

        /// <summary>Recomputes the culture from its members and reports what changed.</summary>
        public CultureChange Update(IReadOnlyList<(CustomSet Set, float Weight)> members, long tick)
        {
            Customs = CustomSet.Average(members);
            var adopted = new List<Tradition>();
            var lapsed = new List<Tradition>();
            foreach (var kv in Customs.All)
            {
                if (kv.Key.Kind == CustomKind.HonouredCalling && !IsFavourite(kv.Key, kv.Value)) continue;
                if (_traditions.TryGetValue(kv.Key, out var known)) { known.Strength = kv.Value; continue; }
                if (kv.Value < CustomSet.Observed) continue;
                _stories.TryGetValue(kv.Key, out var story);
                var t = new Tradition(kv.Key, story, tick, kv.Value);
                _traditions[kv.Key] = t;
                _stories.Remove(kv.Key);
                adopted.Add(t);
            }
            foreach (var t in _traditions.Values.ToList())
            {
                // One honoured calling replaces another without the old one being mourned.
                bool replaced = t.Custom.Kind == CustomKind.HonouredCalling && adopted.Any(a => a.Custom.Kind == CustomKind.HonouredCalling && a != t);
                if (Customs.Strength(t.Custom) >= LapseBelow && !replaced) continue;
                _traditions.Remove(t.Custom);
                if (!replaced) lapsed.Add(t);
            }
            return new CultureChange(adopted, lapsed);
        }
    }

    public sealed class CultureChange
    {
        public IReadOnlyList<Tradition> Adopted { get; }
        public IReadOnlyList<Tradition> Lapsed { get; }
        public CultureChange(IReadOnlyList<Tradition> adopted, IReadOnlyList<Tradition> lapsed) { Adopted = adopted; Lapsed = lapsed; }
    }
}
