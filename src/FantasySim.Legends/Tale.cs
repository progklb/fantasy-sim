using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.Legends
{
    /// <summary>What kind of story it is, which decides what a teller can add to it.</summary>
    public enum TaleKind { Deed, Fight }

    /// <summary>What a teller changed.</summary>
    public enum Embellishment { None, Number, Scene, Motive, Flourish }

    /// <summary>What really happened.</summary>
    public sealed class Deed
    {
        /// <summary>What the hero did, with {0} for the number, e.g. "slew {0}".</summary>
        public string Pattern { get; }
        public string One { get; }
        public string Many { get; }
        /// <summary>The real number, or 0 if there is none in it.</summary>
        public int Count { get; }
        public TaleKind Kind { get; set; } = TaleKind.Fight;
        /// <summary>When, where or how it happened, e.g. "in a snowstorm", or null.</summary>
        public string? Scene { get; set; }
        public Motive Motive { get; set; }
        /// <summary>The reason in more detail, e.g. "to avenge Anna Thornhart", or null for the usual words.</summary>
        public string? Because { get; set; }

        public Deed(string pattern, string one = "", string many = "", int count = 0) { Pattern = pattern; One = one; Many = many; Count = count; }
    }

    /// <summary>
    /// A story people tell about something that really happened. The truth never changes, but the telling does: each time
    /// it is told the numbers may grow, the reason may be mistaken and flourishes creep in, so an old tale can end up far from the facts.
    /// </summary>
    public sealed class Tale
    {
        /// <summary>The most that tellers will add to a number.</summary>
        public const int MostAdded = 50;

        private static readonly string[] Scenes =
        {
            "in a single night", "in the depths of winter", "under a blood-red moon", "at the stroke of midnight", "while the others slept", "in a storm that lasted nine days",
            "at the edge of a cliff", "in total darkness", "on the hottest day anyone remembers", "on their wedding day", "before breakfast", "while the river ran backwards",
        };

        private static readonly string[] Flourishes =
        {
            "without a word", "after three days without food", "with a raging fever", "and wept afterwards", "and slept for a week", "and never spoke of it again",
            "and laughed all the while", "and never smiled again", "singing all the while", "and was home in time for supper", "and named a child after it", "as a dream had foretold",
        };

        private static readonly string[] FightFlourishes =
        {
            "with a broken arm", "with bare hands", "with one eye closed", "without a scratch", "and buried them with honour", "with a borrowed knife", "with a child on their back",
            "and would not take off the bloody shirt", "with a single blow", "and carried the scars for life",
        };

        private readonly List<int> _knownBy = new List<int>();
        private readonly string _pattern;
        private readonly string _one, _many;
        private readonly int _mostTold;
        private readonly TaleKind _kind;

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
        /// <summary>The number at which people stop believing it, so nobody goes further.</summary>
        public int MostTold => _mostTold > 0 ? _mostTold : TrueCount + MostAdded / 2; // tales from before 0.8.0 had no limit of their own
        /// <summary>When, where or how it really happened, or null.</summary>
        public string? TrueScene { get; }
        public string? ToldScene { get; private set; }
        /// <summary>Why the hero really did it.</summary>
        public Motive TrueMotive { get; }
        /// <summary>Why people say the hero did it.</summary>
        public Motive ToldMotive { get; private set; }
        private readonly string? _because;
        public string? Flourish { get; private set; }
        /// <summary>How much people love to tell it, 0..100.</summary>
        public float Fame { get; private set; }
        public float PeakFame { get; private set; }
        public int Tellings { get; private set; }
        /// <summary>The communities where it is told.</summary>
        public IReadOnlyCollection<int> KnownBy => _knownBy;

        internal Tale(int id, EntityId heroId, string hero, Deed deed, int mostAdded, int home, float fame, long tick)
        {
            Id = id; HeroId = heroId; Hero = hero;
            _pattern = deed.Pattern; _one = deed.One; _many = deed.Many; _kind = deed.Kind; _because = deed.Because;
            TrueCount = ToldCount = deed.Count;
            _mostTold = deed.Count + Math.Max(0, Math.Min(MostAdded, mostAdded));
            TrueScene = ToldScene = deed.Scene;
            TrueMotive = ToldMotive = deed.Motive;
            HomeId = home; Tick = tick; Fame = PeakFame = fame;
            if (home != 0) _knownBy.Add(home);
        }

        /// <summary>What really happened.</summary>
        public string Truth => $"{Hero} {TruePhrase}";
        /// <summary>The deed alone, without the hero's name.</summary>
        public string TruePhrase => Phrase(TrueCount, TrueScene, null, TrueMotive);
        /// <summary>What people say happened.</summary>
        public string Told => $"{Hero} {Phrase(ToldCount, ToldScene, Flourish, ToldMotive)}";
        public bool IsEmbellished => ToldCount != TrueCount || Flourish != null || ToldScene != TrueScene || ToldMotive != TrueMotive;

        /// <summary>True if it is the same deed, apart from how and why it was done.</summary>
        public bool IsAbout(EntityId hero, Deed deed) => HeroId == hero && _pattern == deed.Pattern && TrueCount == deed.Count;

        private string Phrase(int count, string? scene, string? flourish, Motive motive)
        {
            string why = motive == TrueMotive && _because != null ? _because : motive.Describe();
            string text = string.Format(_pattern, count == 1 ? _one : NumberWords.Of(count) + " " + _many);
            if (scene != null) text += " " + scene;
            if (flourish != null && !IsEnding(flourish)) text += ", " + flourish + (why.Length > 0 ? "," : "");
            if (why.Length > 0) text += (IsEnding(why) && text[text.Length - 1] != ',' ? ", " : " ") + why;
            return flourish != null && IsEnding(flourish) ? text + ", " + flourish : text;
        }

        private static bool IsEnding(string part) => part.StartsWith("and ", StringComparison.Ordinal);

        /// <summary>Someone tells the tale. A better teller wins it more fame, and takes more liberties with it.</summary>
        /// <param name="skill">0..1.</param>
        /// <returns>What the teller changed.</returns>
        public Embellishment Tell(float skill, Rng rng)
        {
            Tellings++;
            Fame = Math.Min(100f, Fame + 1f + 3f * skill);
            PeakFame = Math.Max(PeakFame, Fame);
            if (!rng.Chance(0.03f + 0.07f * skill)) return Embellishment.None;
            // Numbers are the easiest thing to stretch, and most stories give the hero a reason sooner or later.
            float number = TrueCount > 0 && ToldCount < MostTold ? 5f : 0f, flourish = Flourish == null ? 2f : 0f;
            float motive = TrueMotive == Motive.Unknown ? 0f : ToldMotive == TrueMotive ? 3f : 0.7f, scene = ToldScene == TrueScene ? 2f : 0f;
            float pick = rng.Range(0f, number + flourish + motive + scene);
            if (pick < number)
            {
                ToldCount = Math.Min(MostTold, ToldCount + Math.Max(1, (int)(ToldCount * rng.Range(0.2f, 0.8f))));
                return Embellishment.Number;
            }
            if (pick < number + flourish)
            {
                Flourish = rng.Pick(_kind == TaleKind.Fight && rng.Chance(0.6f) ? FightFlourishes : Flourishes);
                return Embellishment.Flourish;
            }
            if (pick < number + flourish + motive)
            {
                ToldMotive = rng.Pick(Motives.All.Where(m => m != TrueMotive && m != ToldMotive).ToList());
                return Embellishment.Motive;
            }
            if (scene == 0f) return Embellishment.None; // there is nothing left to improve
            ToldScene = rng.Pick(Scenes.Where(s => s != TrueScene).ToList());
            return Embellishment.Scene;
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

        /// <param name="mostAdded">How far the number in it can grow beyond the truth, 0..<see cref="Tale.MostAdded"/>.</param>
        public Tale Add(EntityId heroId, string hero, Deed deed, int mostAdded, int home, float fame, long tick)
        {
            var t = new Tale(_nextId++, heroId, hero, deed, mostAdded, home, fame, tick);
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
