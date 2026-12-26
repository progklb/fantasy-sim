using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Picks the few moments that tell a life, or the story of a treasure, in short. A moment counts for more if it is rare in this world, if it was theirs and not
    /// somebody else's, and if it has to do with the others that were picked: the same enemy, partner or treasure. It only reads.
    /// </summary>
    internal sealed class HighlightFinder
    {
        /// <summary>The most moments that a short story has.</summary>
        private const int Most = 8;
        /// <summary>What a moment has to be worth to be in it.</summary>
        private const double Enough = 0.75;
        /// <summary>What turns a life around, or ends a war. Killing and being killed belongs to it, too.</summary>
        private static readonly HashSet<string> Turns = new HashSet<string> { "AmbitionFormed", "AmbitionEnded", "PlanStep", "Madness", "LeaderChanged", "Peace", "Dragon" };
        /// <summary>What is good to know, but hardly ever leads to anything.</summary>
        private static readonly HashSet<string> Asides = new HashSet<string>
        { "TaleGrew", "TaleTwisted", "LegendBorn", "Tradition", "Road", "CaravanDeparted", "CaravanTraded", "Pact", "Prayer", "SpellCast", "LevelUp", "Epithet", "StructureBuilt", "Calling" };

        private readonly Simulation _sim;
        private readonly Dictionary<string, int> _told = new Dictionary<string, int>();
        private readonly int _lines;

        public HighlightFinder(Simulation sim)
        {
            _sim = sim;
            foreach (var e in sim.Chronicle.Entries) _told[Kind(e)] = (_told.TryGetValue(Kind(e), out int n) ? n : 0) + 1;
            _lines = Math.Max(2, sim.Chronicle.Entries.Count());
        }

        /// <summary>Marks the highlights among the events of a life, and returns how good a story they make.</summary>
        public double Mark(Creature c, IReadOnlyList<LifeEvent> events)
            => Mark(events, (false, c.Id.Value), e => Weight(e) * Part(c, e), e => c.DeathTick == e.Tick && e.Entry!.People.Count > 0 && e.Entry.People[0].Who == c.Id);

        /// <summary>
        /// The same for the story of a treasure, which begins when it is made and ends when it breaks. Everything in it is about the treasure, so it
        /// does not matter whose moment it was, but it does matter that it came into other hands.
        /// </summary>
        public double Mark(Artifact a, IReadOnlyList<LifeEvent> events)
        {
            long end = a.State == ArtifactState.Broken ? a.History[a.History.Count - 1].Tick : -1;
            bool HasMoved(LifeEvent e) => e.Entry!.Topic == "Artifact" && a.History.Any(h => h.Tick == e.Tick);
            return Mark(events, (true, a.Id), e => Weight(e) * (HasMoved(e) ? 2 : e.Entry!.Topic == "HeistPlanned" ? 0.5 : 1), e => e.Tick == a.MadeTick || e.Tick == end && HasMoved(e), HasMoved);
        }

        private double Mark(IReadOnlyList<LifeEvent> events, (bool, int) subject, Func<LifeEvent, double> weight, Func<LifeEvent, bool> isNeeded, Func<LifeEvent, bool>? isMain = null)
        {
            var left = events.Where(e => e.Entry != null).Select(e => new Moment(e, weight(e), Threads(subject, e), isMain?.Invoke(e) == true ? 0.85 : 0.6)).ToList();
            // Someone who is in half of the lines says less about how two of them hang together than someone who is in three.
            var thread = left.SelectMany(m => m.Threads).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count() < 2 ? 0 : 1 / Math.Sqrt(g.Count() - 1));
            var picked = new List<Moment>();
            double total = 0;
            void Pick(Moment m)
            {
                total += Worth(m, picked, thread);
                picked.Add(m);
                left.Remove(m);
                m.Event.IsHighlight = true;
            }
            foreach (var m in left.Where(m => isNeeded(m.Event)).Take(2).ToList()) Pick(m); // every story has an end
            while (left.Count > 0 && picked.Count < Most)
            {
                var best = left.OrderByDescending(m => Worth(m, picked, thread)).ThenBy(m => m.Event.Tick).First();
                if (Worth(best, picked, thread) < Enough) break;
                Pick(best);
            }
            return total;
        }

        /// <summary>What a moment adds to those that were picked before it.</summary>
        private double Worth(Moment m, List<Moment> picked, Dictionary<(bool, int), double> thread)
        {
            double ties = picked.Sum(p => p.Threads.Where(m.Threads.Contains).Sum(t => thread[t]));
            int same = picked.Count(p => p.Event.Entry!.Topic == m.Event.Entry!.Topic);
            bool isSameDay = picked.Any(p => Math.Abs(p.Event.Tick - m.Event.Tick) < _sim.Clock.TicksPerDay && p.Threads.Overlaps(m.Threads));
            bool isRepeat = picked.Any(p => p.Wording == m.Wording);
            return m.Weight * (1 + Math.Min(1, ties * 0.5)) * Math.Pow(m.Fading, same) * (isSameDay ? 0.5 : 1) * (isRepeat ? 0.3 : 1);
        }

        /// <summary>How much a moment matters, whoever it is about.</summary>
        private double Weight(LifeEvent e)
        {
            var entry = e.Entry!;
            double weight = e.Importance == 1 ? 0.35 : e.Importance == 2 ? 1 : 1.5;
            weight *= 0.4 + Math.Log((double)_lines / _told[Kind(entry)]) / Math.Log(_lines);
            bool isMurder = IsDeath(entry) && entry.People.Count > 1 && entry.People.Take(2).All(p => _sim.FindCreature(p.Who) is Creature o && o.Species.IsSapient && !o.IsUndead);
            weight *= isMurder || Turns.Contains(entry.Topic) ? 1.5 : Asides.Contains(entry.Topic) ? 0.6 : 1;
            if (e.Why != null) weight *= 1.5; // what they wanted from life
            return weight;
        }

        /// <summary>Whether it was their own moment, or whether they only stood next to it.</summary>
        private double Part(Creature c, LifeEvent e)
        {
            int part = e.Entry!.People.Select(p => p.Who).ToList().IndexOf(c.Id);
            return part == 0 ? 1.2 : part == 1 || IsDeath(e.Entry) && IsClose(c, e.Entry.People[0].Who) ? 1 : 0.3;
        }

        /// <summary>Somebody died, and not only bones that fell a second time.</summary>
        private bool IsDeath(ChronicleEntry e) => e.Topic == "CreatureDied" && _sim.FindCreature(e.People.FirstOrDefault()?.Who ?? EntityId.None)?.DeathTick == e.Tick;

        private bool IsClose(Creature c, EntityId other) => c.PartnerId == other || c.MotherId == other || c.FatherId == other || c.Children.Contains(other);

        private static string Kind(ChronicleEntry e) => e.Topic + e.Importance;

        /// <summary>Whom and what it was about, apart from the one whose story it is.</summary>
        private static HashSet<(bool, int)> Threads((bool, int) subject, LifeEvent e)
            => new HashSet<(bool, int)>(e.Entry!.Mentions.Where(m => m.Kind <= MentionKind.Beast || m.Kind == MentionKind.Artifact).Select(m => (m.Kind == MentionKind.Artifact, m.Id)).Where(t => t != subject));

        private static string WithoutNames(string text, IReadOnlyList<Mention> names)
        {
            foreach (var m in names.Reverse()) text = text.Remove(m.Start, m.Length);
            return text;
        }

        private sealed class Moment
        {
            public LifeEvent Event { get; }
            public double Weight { get; }
            public HashSet<(bool, int)> Threads { get; }
            /// <summary>What is left of its worth after each moment of the same kind.</summary>
            public double Fading { get; }
            /// <summary>The text without its names, so that the same thing with another person can be recognised.</summary>
            public string Wording { get; }
            public Moment(LifeEvent e, double weight, HashSet<(bool, int)> threads, double fading)
            { Event = e; Weight = weight; Threads = threads; Fading = fading; Wording = WithoutNames(e.Text, e.Mentions); }
        }
    }
}
