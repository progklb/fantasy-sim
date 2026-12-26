using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Picks the few moments that tell a life in short. A moment counts for more if it is rare in this world, if it was theirs and not
    /// somebody else's, and if it has to do with the others that were picked: the same enemy, partner or treasure. It only reads.
    /// </summary>
    internal sealed class HighlightFinder
    {
        /// <summary>The most moments that a short story has.</summary>
        private const int Most = 8;
        /// <summary>What a moment has to be worth to be in it.</summary>
        private const double Enough = 0.75;
        /// <summary>What turns a life around. Killing and being killed belongs to it, too.</summary>
        private static readonly HashSet<string> Turns = new HashSet<string> { "AmbitionFormed", "AmbitionEnded", "PlanStep", "Madness", "LeaderChanged" };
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
        {
            var left = events.Where(e => e.Entry != null).Select(e => new Moment(e, Weight(c, e), Threads(c, e))).ToList();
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
            if (left.FirstOrDefault(m => IsEnd(c, m.Event)) is Moment end) Pick(end); // every story has an end
            while (left.Count > 0 && picked.Count < Most)
            {
                var best = left.OrderByDescending(m => Worth(m, picked, thread)).ThenBy(m => m.Event.Tick).First();
                if (Worth(best, picked, thread) < Enough) break;
                Pick(best);
            }
            return total;
        }

        private static bool IsEnd(Creature c, LifeEvent e) => c.DeathTick == e.Tick && e.Entry!.People.Count > 0 && e.Entry.People[0].Who == c.Id;

        /// <summary>What a moment adds to those that were picked before it.</summary>
        private double Worth(Moment m, List<Moment> picked, Dictionary<(bool, int), double> thread)
        {
            double ties = picked.Sum(p => p.Threads.Where(m.Threads.Contains).Sum(t => thread[t]));
            int same = picked.Count(p => p.Event.Entry!.Topic == m.Event.Entry!.Topic);
            bool isSameDay = picked.Any(p => Math.Abs(p.Event.Tick - m.Event.Tick) < _sim.Clock.TicksPerDay && p.Threads.Overlaps(m.Threads));
            bool isRepeat = picked.Any(p => p.Wording == m.Wording);
            return m.Weight * (1 + Math.Min(1, ties * 0.5)) * Math.Pow(0.6, same) * (isSameDay ? 0.5 : 1) * (isRepeat ? 0.3 : 1);
        }

        private double Weight(Creature c, LifeEvent e)
        {
            var entry = e.Entry!;
            double weight = e.Importance == 1 ? 0.35 : e.Importance == 2 ? 1 : 1.5;
            weight *= 0.4 + Math.Log((double)_lines / _told[Kind(entry)]) / Math.Log(_lines);
            int part = entry.People.Select(p => p.Who).ToList().IndexOf(c.Id);
            bool isDeath = entry.Topic == "CreatureDied" && _sim.FindCreature(entry.People.FirstOrDefault()?.Who ?? EntityId.None)?.DeathTick == entry.Tick; // and not that of bones that fell a second time
            bool isMurder = isDeath && entry.People.Count > 1 && entry.People.Take(2).All(p => _sim.FindCreature(p.Who) is Creature o && o.Species.IsSapient && !o.IsUndead);
            weight *= part == 0 ? 1.2 : part == 1 || isDeath && IsClose(c, entry.People[0].Who) ? 1 : 0.3;
            weight *= isMurder || Turns.Contains(entry.Topic) ? 1.5 : Asides.Contains(entry.Topic) ? 0.6 : 1;
            if (e.Why != null) weight *= 1.5; // what they wanted from life
            return weight;
        }

        private bool IsClose(Creature c, EntityId other) => c.PartnerId == other || c.MotherId == other || c.FatherId == other || c.Children.Contains(other);

        private static string Kind(ChronicleEntry e) => e.Topic + e.Importance;

        /// <summary>Whom and what it was about, apart from the one whose life it is.</summary>
        private static HashSet<(bool, int)> Threads(Creature c, LifeEvent e)
            => new HashSet<(bool, int)>(e.Entry!.Mentions.Where(m => (m.Kind <= MentionKind.Beast || m.Kind == MentionKind.Artifact) && !(m.Kind == MentionKind.Person && m.Id == c.Id.Value)).Select(m => (m.Kind == MentionKind.Artifact, m.Id)));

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
            /// <summary>The text without its names, so that the same thing with another person can be recognised.</summary>
            public string Wording { get; }
            public Moment(LifeEvent e, double weight, HashSet<(bool, int)> threads) { Event = e; Weight = weight; Threads = threads; Wording = WithoutNames(e.Text, e.Mentions); }
        }
    }
}
