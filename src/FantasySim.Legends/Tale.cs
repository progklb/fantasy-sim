using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.Legends
{
    /// <summary>
    /// A story people tell about something that really happened. The truth never changes, but the telling does: each time
    /// it is told the numbers may grow and flourishes creep in, so an old tale can end up far from the facts.
    /// </summary>
    public sealed class Tale
    {
        private static readonly string[] Flourishes =
        {
            "in a single night", "with a broken arm", "in the depths of winter", "without a word", "while the others slept", "and wept afterwards",
            "for a wager", "under a blood-red moon", "after three days without food", "and asked for no reward",
        };

        private readonly List<int> _knownBy = new List<int>();
        private readonly string _pattern;
        private readonly string _one, _many;

        public int Id { get; }
        public EntityId HeroId { get; }
        public string Hero { get; }
        /// <summary>Where it happened, or whose story it is: the community that told it first.</summary>
        public int HomeId { get; }
        public long Tick { get; }
        /// <summary>The real number of foes, or 0 if the tale has no number in it.</summary>
        public int TrueCount { get; }
        /// <summary>The number of foes as told today.</summary>
        public int ToldCount { get; private set; }
        public string? Flourish { get; private set; }
        /// <summary>How much people love to tell it, 0..100.</summary>
        public float Fame { get; private set; }
        public float PeakFame { get; private set; }
        public int Tellings { get; private set; }
        /// <summary>The communities where it is told.</summary>
        public IReadOnlyCollection<int> KnownBy => _knownBy;

        /// <param name="pattern">What the hero did, with {0} for the foes, e.g. "slew {0} at the ford".</param>
        internal Tale(int id, EntityId heroId, string hero, string pattern, string one, string many, int count, int home, float fame, long tick)
        {
            Id = id; HeroId = heroId; Hero = hero; _pattern = pattern; _one = one; _many = many; TrueCount = ToldCount = count;
            HomeId = home; Tick = tick; Fame = PeakFame = fame;
            if (home != 0) _knownBy.Add(home);
        }

        /// <summary>What really happened.</summary>
        public string Truth => $"{Hero} {TruePhrase}";
        /// <summary>The deed alone, without the hero's name.</summary>
        public string TruePhrase => Phrase(TrueCount);
        /// <summary>What people say happened.</summary>
        public string Told => $"{Hero} {Phrase(ToldCount)}{(Flourish == null ? "" : " " + Flourish)}";
        public bool IsEmbellished => ToldCount != TrueCount || Flourish != null;

        private string Phrase(int count) => string.Format(_pattern, count == 1 ? _one : Words(count) + " " + _many);

        private static readonly string[] Numbers =
            { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };

        private static string Words(int n) => n < Numbers.Length ? Numbers[n] : n < 20 ? "a score of" : n < 60 ? "fifty" : "a hundred";

        /// <summary>Someone tells the tale. A better teller wins it more fame, and takes more liberties with it.</summary>
        /// <param name="skill">0..1.</param>
        public void Tell(float skill, Rng rng)
        {
            Tellings++;
            Fame = Math.Min(100f, Fame + 1f + 3f * skill);
            PeakFame = Math.Max(PeakFame, Fame);
            if (!rng.Chance(0.03f + 0.07f * skill)) return;
            if (TrueCount > 0 && ToldCount < 25 && (Flourish != null || rng.Chance(0.6f)))
                ToldCount += Math.Max(1, (int)(ToldCount * rng.Range(0.2f, 0.8f)));
            else if (Flourish == null) Flourish = rng.Pick(Flourishes);
        }

        /// <summary>Returns true if the community had not heard it before.</summary>
        public bool SpreadTo(int community)
        {
            if (_knownBy.Contains(community)) return false;
            _knownBy.Add(community);
            return true;
        }

        internal void Forget(int community) => _knownBy.Remove(community);
        internal void Fade(float share) => Fame *= 1f - share;
    }

    /// <summary>The tales told in a world, and the ones already forgotten.</summary>
    public sealed class TaleBook
    {
        private readonly List<Tale> _tales = new List<Tale>();
        private int _nextId = 1;

        public IReadOnlyList<Tale> Tales => _tales;

        public Tale Add(EntityId heroId, string hero, string pattern, string one, string many, int count, int home, float fame, long tick)
        {
            var t = new Tale(_nextId++, heroId, hero, pattern, one, many, count, home, fame, tick);
            _tales.Add(t);
            return t;
        }

        public IEnumerable<Tale> KnownTo(int community) => _tales.Where(t => t.KnownBy.Contains(community));

        /// <summary>A community is gone, and its tales survive only where they had spread.</summary>
        public void ForgetCommunity(int community) { foreach (var t in _tales) t.Forget(community); }

        /// <summary>Tales nobody tells fade. Returns those that were just forgotten.</summary>
        public List<Tale> Fade(float share)
        {
            foreach (var t in _tales) t.Fade(share);
            var lost = _tales.Where(t => t.Fame < 3f || t.KnownBy.Count == 0).ToList();
            foreach (var t in lost) _tales.Remove(t);
            return lost;
        }
    }
}
