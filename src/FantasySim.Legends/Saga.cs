using System;
using System.Collections.Generic;
using System.Linq;

namespace FantasySim.Legends
{
    /// <summary>Something a historian would mention.</summary>
    public sealed class SagaEvent
    {
        public int Year { get; }
        /// <summary>How much it mattered, roughly 1 (local) to 10 (nobody forgot it).</summary>
        public float Weight { get; }
        /// <summary>A full sentence.</summary>
        public string Text { get; }
        /// <summary>What an age might be named after it, e.g. "the War of the Poisoned Well", or null.</summary>
        public string? Title { get; }
        /// <summary>True if it can close one age and open another.</summary>
        public bool IsTurningPoint { get; }

        public SagaEvent(int year, float weight, string text, string? title = null, bool turningPoint = false)
        {
            Year = year; Weight = weight; Text = text; Title = title; IsTurningPoint = turningPoint;
        }
    }

    /// <summary>A named stretch of history and what was worth remembering in it.</summary>
    public sealed class Era
    {
        public string Title { get; }
        public int FromYear { get; }
        public int ToYear { get; }
        public IReadOnlyList<SagaEvent> Events { get; }

        internal Era(string title, int from, int to, IReadOnlyList<SagaEvent> events) { Title = title; FromYear = from; ToYear = to; Events = events; }

        /// <summary>The age told as a short paragraph.</summary>
        public string Tell()
        {
            if (Events.Count == 0) return "Little is remembered of these years.";
            var parts = new List<string>();
            int year = -1;
            foreach (var e in Events)
            {
                string lead = e.Year == year ? "" : parts.Count == 0 ? $"In year {e.Year}, " : e.Year == year + 1 ? "The next year, " : $"In year {e.Year}, ";
                parts.Add(lead.Length > 0 || e.Text.Length == 0 ? lead + e.Text : char.ToUpperInvariant(e.Text[0]) + e.Text.Substring(1));
                year = e.Year;
            }
            return string.Join(" ", parts);
        }

        public override string ToString() => $"{Title} (years {FromYear} to {ToYear})";
    }

    /// <summary>
    /// Divides a list of events into ages and picks what to tell about each. An age ends at a turning point once it
    /// has lasted long enough, and is named after the most important thing that happened in it.
    /// </summary>
    public static class SagaBuilder
    {
        public static List<Era> Build(IEnumerable<SagaEvent> events, int lastYear, int shortest = 4, int longest = 9, int eventsPerEra = 6)
        {
            var eras = new List<Era>();
            var titles = new HashSet<string>();
            var all = events.OrderBy(e => e.Year).ToList();
            int start = 1, i = 0;
            while (start <= lastYear)
            {
                int end = Math.Min(lastYear, start + longest - 1);
                // The weightiest turning point in range opens the next age.
                var turn = all.Where(e => e.IsTurningPoint && e.Year >= start + shortest && e.Year <= end).OrderByDescending(e => e.Weight).ThenBy(e => e.Year).FirstOrDefault();
                if (turn != null) end = turn.Year - 1;
                if (lastYear - end < shortest) end = lastYear; // no stub at the end
                var inside = new List<SagaEvent>();
                while (i < all.Count && all[i].Year <= end) inside.Add(all[i++]);
                eras.Add(new Era(TitleFor(inside, titles), start, end, Choose(inside, eventsPerEra)));
                start = end + 1;
            }
            return eras;
        }

        private static string TitleFor(List<SagaEvent> events, HashSet<string> used)
        {
            var best = events.Where(e => e.Title != null && !used.Contains(e.Title)).OrderByDescending(e => e.Weight).FirstOrDefault();
            string title = best?.Title ?? "the Quiet Years";
            used.Add(title);
            return title;
        }

        /// <summary>The weightiest events, in the order they happened, without telling the same thing twice.</summary>
        private static List<SagaEvent> Choose(List<SagaEvent> events, int most)
        {
            var seen = new HashSet<string>();
            var chosen = new HashSet<SagaEvent>(events.OrderByDescending(e => e.Weight).Where(e => seen.Add(e.Text)).Take(most));
            return events.Where(chosen.Contains).ToList();
        }
    }
}
