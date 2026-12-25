using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using FantasySim.Simulation.Api;
using FantasySim.Simulation.History;

namespace FantasySim.Cli
{
    /// <summary>Runs the simulation flat out and prints a census per year plus notable history.</summary>
    internal sealed class HeadlessRunner
    {
        private readonly Simulation.Simulation _sim;
        private readonly int _years;

        public HeadlessRunner(Simulation.Simulation sim, int years) { _sim = sim; _years = years; }

        public void Run()
        {
            Console.WriteLine($"Seed {_sim.Config.Seed}, {_sim.World.Map.Width}x{_sim.World.Map.Height} world, {_years} years{(_sim.Tick > _sim.Clock.TicksPerDay ? $" from {_sim.Clock}" : "")}.");
            Console.WriteLine(_sim.Census.Summary());
            var news = new List<ChronicleEntry>(); // printed at the end of the year, when nothing more can come of it
            _sim.Chronicle.EntryAdded += news.Add;
            var sw = Stopwatch.StartNew();
            for (int y = 0; y < _years; y++)
            {
                _sim.RunYears(1);
                foreach (var e in news) if (e.Importance >= 3) Console.WriteLine("  " + e);
                news.Clear();
                var snap = _sim.TakeSnapshot();
                var pop = string.Join(" ", snap.Population.OrderByDescending(p => p.Value).Select(p => $"{p.Key}:{p.Value}"));
                Console.WriteLine($"== Year {snap.Year} ({sw.Elapsed.TotalSeconds:0.0}s) | {pop} | villages {snap.Settlements.Count}");
                if (snap.Creatures.Count == 0) { Console.WriteLine("The world has fallen silent."); break; }
            }
            Console.WriteLine();
            Console.WriteLine("Settlements:");
            var end = _sim.TakeSnapshot();
            foreach (var s in end.Settlements)
            {
                Console.WriteLine($"  {s.Name} ({s.Species}), pop {s.Population}, led by {s.LeaderName ?? "no one"}, {s.AgeYears:0} years old");
                foreach (var t in s.Traditions) Console.WriteLine($"    They {t.Description}{(t.Origin == null ? "" : ", " + t.Origin)}.");
            }
            if (end.Cults.Count > 0) Console.WriteLine("Cults:");
            foreach (var k in end.Cults)
                Console.WriteLine($"  {k.Name} ({(k.Stance == "Worship" ? "worships" : "defies")} the gods), {k.Members} members, led by {k.ProphetName ?? "no one"}. They {k.Tenet}.");
            if (end.Wars.Count > 0) Console.WriteLine("Wars:");
            foreach (var w in end.Wars)
                Console.WriteLine($"  {w.AttackerName} against {w.DefenderName}, over {w.Cause}: {Outcome(w)} after {w.Years:0.0} years, {w.AttackerLosses + w.DefenderLosses} dead.");
            foreach (var s in end.Settlements.Where(s => s.Economy?.Speciality != null))
                Console.WriteLine($"  {s.Name} is known for its {(s.Economy!.Speciality == "food" ? "fishing" : s.Economy.Speciality)}.");
            if (end.Routes.Count > 0) Console.WriteLine("Trade routes:");
            foreach (var r in end.Routes.Take(12))
            {
                string a = _sim.Settlements.Find(r.SettlementA)?.Name ?? "?", b = _sim.Settlements.Find(r.SettlementB)?.Name ?? "?";
                Console.WriteLine($"  {(r.Name == null ? "" : Capital(r.Name) + ", ")}{a} to {b}: {r.Trips} {(r.Trips == 1 ? "caravan" : "caravans")}, mostly {r.MainGood}{(r.Name != null && !r.IsRoad ? " (overgrown)" : "")}.");
            }
            foreach (var g in end.Gangs) Console.WriteLine($"  {Capital(g.Name)}, led by {g.LeaderName}, still haunt the roads{(g.Robberies == 0 ? "" : g.Robberies == 1 ? " after one robbery" : $" after {g.Robberies} robberies")}.");
            var arisen = end.Kinds.Where(k => k.ParentId != null).ToList();
            if (arisen.Count > 0) Console.WriteLine("New kinds:");
            foreach (var k in arisen)
            {
                string from = end.Kinds.First(x => x.Id == k.ParentId).Plural.ToLowerInvariant();
                Console.WriteLine($"  {k.Plural}, split from the {from}{(k.Homeland == null ? "" : " of " + k.Homeland)} in year {k.SinceYear}: {k.Look}. {(k.Population == 0 ? "All gone now." : k.Population + " alive.")}");
                if (k.IsSapient) Console.WriteLine($"    STR {k.Abilities[0]}, DEX {k.Abilities[1]}, CON {k.Abilities[2]}, INT {k.Abilities[3]}, WIS {k.Abilities[4]}, CHA {k.Abilities[5]}");
            }
            if (end.Artifacts.Count > 0) Console.WriteLine("Treasures:");
            foreach (var a in end.Artifacts)
            {
                Console.WriteLine($"  {Capital(a.Name)}");
                if (a.Lends != null) Console.WriteLine($"    It lends {a.Lending} {a.Lends.ToLowerInvariant()} to whoever carries it.");
                if (a.Magic != null) Console.WriteLine($"    It {a.MagicEffect}{(a.IsMagicKnown ? "" : ", and nobody knows")}.");
                foreach (var h in a.History) Console.WriteLine($"    Year {h.Year}: {h.Text}.");
            }
            if (end.Tales.Count > 0) Console.WriteLine("Tales:");
            foreach (var t in end.Tales.Take(10)) Console.WriteLine($"  {t.Told}.{(t.Told == t.Truth ? "" : $" (In truth: {t.Truth}.)")}");
            Console.WriteLine();
            Console.WriteLine("The saga of this world");
            foreach (var era in _sim.Saga.Tell())
            {
                Console.WriteLine();
                Console.WriteLine($"  {Capital(era.ToString())}");
                foreach (var row in Wrap(era.Tell(), 100)) Console.WriteLine("    " + row);
            }
            Console.WriteLine();
            var last = _sim.Census.Years.LastOrDefault();
            if (last != null && last.CausesOfDeath.Count > 0)
                Console.WriteLine("Deaths last year: " + string.Join(", ", last.CausesOfDeath.OrderByDescending(k => k.Value).Take(8).Select(k => $"{k.Key} {k.Value}")));
            Console.WriteLine($"Total births {_sim.Census.TotalBirths}, deaths {_sim.Census.TotalDeaths}.");
        }

        private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        private static IEnumerable<string> Wrap(string text, int width)
        {
            var row = new StringBuilder();
            foreach (var word in text.Split(' '))
            {
                if (row.Length + word.Length > width) { yield return row.ToString().TrimEnd(); row.Clear(); }
                row.Append(word).Append(' ');
            }
            if (row.Length > 0) yield return row.ToString().TrimEnd();
        }

        private static string Outcome(WarSnapshot w) => w.Outcome switch
        {
            "Ongoing" => "still being fought",
            "AttackerVictory" => $"won by {w.AttackerName}",
            "DefenderVictory" => $"won by {w.DefenderName}",
            "Stalemate" => "nothing settled",
            _ => "ended when one side was no more",
        };
    }
}
