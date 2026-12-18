using System.Collections.Generic;
using System.Linq;
using System.Text;
using FantasySim.Simulation.Events;

namespace FantasySim.Simulation.History
{
    /// <summary>A year's demographic record.</summary>
    public sealed class YearRecord
    {
        public int Year { get; }
        public Dictionary<string, int> Population { get; } = new Dictionary<string, int>();
        public Dictionary<string, int> Births { get; } = new Dictionary<string, int>();
        public Dictionary<string, int> Deaths { get; } = new Dictionary<string, int>();
        public Dictionary<string, int> CausesOfDeath { get; } = new Dictionary<string, int>();
        public int Settlements { get; internal set; }
        public YearRecord(int year) { Year = year; }
    }

    /// <summary>Population statistics over time, for graphs, balancing and the curious.</summary>
    public sealed class Census
    {
        private readonly Simulation _sim;
        private readonly List<YearRecord> _years = new List<YearRecord>();
        private YearRecord _current;

        public IReadOnlyList<YearRecord> Years => _years;
        public YearRecord Current => _current;
        public long TotalBirths { get; private set; }
        public long TotalDeaths { get; private set; }

        internal Census(Simulation sim)
        {
            _sim = sim;
            _current = new YearRecord(sim.Clock.Year);
            _years.Add(_current);
            sim.Events.Subscribe<CreatureBornEvent>(e => { Inc(_current.Births, e.Child.Species.Id); TotalBirths++; });
            sim.Events.Subscribe<CreatureDiedEvent>(e =>
            {
                Inc(_current.Deaths, e.Creature.Species.Id);
                Inc(_current.CausesOfDeath, e.Cause.StartsWith("slain") ? "killed" : e.Cause.StartsWith("burned") ? "burned" : e.Cause.StartsWith("drained") ? "magic" : e.Cause);
                TotalDeaths++;
            });
            sim.Events.Subscribe<NewYearEvent>(e =>
            {
                Snapshot(_current);
                _current = new YearRecord(e.Year);
                _years.Add(_current);
            });
        }

        private static void Inc(Dictionary<string, int> d, string key) => d[key] = d.TryGetValue(key, out var n) ? n + 1 : 1;

        internal void DailyUpdate() => Snapshot(_current);

        private void Snapshot(YearRecord r)
        {
            r.Population.Clear();
            foreach (var c in _sim.Creatures.All) Inc(r.Population, c.Species.Id);
            r.Settlements = _sim.Settlements.All.Count();
        }

        /// <summary>Living count of a species right now.</summary>
        public int Count(string speciesId) => _sim.Creatures.All.Count(c => c.Species.Id == speciesId);

        public Dictionary<string, int> CountsNow()
        {
            var d = new Dictionary<string, int>();
            foreach (var c in _sim.Creatures.All) Inc(d, c.Species.Id);
            return d;
        }

        public string Summary()
        {
            var counts = CountsNow();
            var sb = new StringBuilder();
            int sapients = _sim.Creatures.All.Count(c => c.Species.IsSapient);
            sb.Append($"{sapients} people in {_sim.Settlements.All.Count()} villages");
            var top = counts.Where(kv => _sim.Species[kv.Key].IsSapient).OrderByDescending(kv => kv.Value).Take(3)
                .Select(kv => $"{kv.Value} {_sim.Species[kv.Key].Plural.ToLowerInvariant()}");
            var list = string.Join(", ", top);
            if (list.Length > 0) sb.Append($" ({list})");
            sb.Append('.');
            return sb.ToString();
        }
    }
}
