using System;
using System.Diagnostics;
using System.Linq;
using FantasySim.Simulation.Api;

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
            Console.WriteLine($"Seed {_sim.Config.Seed}, {_sim.World.Map.Width}x{_sim.World.Map.Height} world, {_years} years.");
            Console.WriteLine(_sim.Census.Summary());
            _sim.Chronicle.EntryAdded += e => { if (e.Importance >= 3) Console.WriteLine("  " + e); };
            var sw = Stopwatch.StartNew();
            for (int y = 0; y < _years; y++)
            {
                _sim.RunYears(1);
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
            var last = _sim.Census.Years.LastOrDefault();
            if (last != null && last.CausesOfDeath.Count > 0)
                Console.WriteLine("Deaths last year: " + string.Join(", ", last.CausesOfDeath.OrderByDescending(k => k.Value).Take(8).Select(k => $"{k.Key} {k.Value}")));
            Console.WriteLine($"Total births {_sim.Census.TotalBirths}, deaths {_sim.Census.TotalDeaths}.");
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
