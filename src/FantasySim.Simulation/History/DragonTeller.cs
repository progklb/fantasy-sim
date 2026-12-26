using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Dragons;
using FantasySim.Simulation.Events;

namespace FantasySim.Simulation.History
{
    /// <summary>Puts into words what a dragon does, and what villages do about it. It only looks, and changes nothing.</summary>
    internal sealed class DragonTeller
    {
        private static readonly string[] WeakSpots = { "under its left wing, where a scale is missing", "in the hollow of its throat, where the scales are thin", "on its belly, where an old wound never closed", "behind its right foreleg, where the scales don't meet" };

        private readonly Simulation _sim;
        internal DragonTeller(Simulation sim) { _sim = sim; }

        internal static string WeakSpot(Terror? t) => WeakSpots[(t?.WeakSpot ?? 0) % WeakSpots.Length];

        internal string Tell(DragonEvent e)
        {
            string dragon = $"the dragon {e.Dragon.Name}", name = e.Dragon.Name, who = e.Person?.Label ?? "someone";
            switch (e.Change)
            {
                case DragonChange.Woke: return Woke(e, dragon, name, who);
                case DragonChange.Raided: return Raid(e, dragon, name);
                case DragonChange.Paid:
                    string gift = e.ArtifactId != 0 ? $"{Treasure(e.ArtifactId)}, the greatest treasure of the village," : "more than half of the village's food";
                    return Pick("paid", $"{who}, who leads {e.Village!.Name}, had {gift} brought to {dragon}, so that it would go elsewhere. It has agreed", $"{e.Village.Name} has paid {dragon} to leave it alone. {who}, who leads the village, gave it {gift.TrimEnd(',')}");
                case DragonChange.Slept:
                    var raids = e.Terror.Raids.ToList();
                    int villages = raids.Select(r => r.VillageId).Distinct().Count();
                    return raids.Count == 0 ? $"{dragon} has gone back to sleep in its cave without having done anybody any harm"
                        : Pick("slept", $"{dragon} has had enough, and has gone back to sleep on its hoard. It had come to {Villages(villages)} and killed {People(e.Terror.Toll)}", $"nobody has seen {dragon} for a while. It is asleep in its cave again, after it had burned {Houses(raids.Sum(r => r.HousesBurned))} and killed {People(e.Terror.Toll)}");
                case DragonChange.HoardShared:
                    return e.Others.Count == 0 ? $"{who} shared the gold of {dragon} with everyone in {e.Village?.Name ?? "the village"}"
                        : Pick("shared", $"{who} shared the gold of {dragon} with the other villages that it had burned: {Names(e)}", $"{Names(e)} had been burned by {dragon}, too. {who} gave them most of its gold, to build everything up again");
                case DragonChange.HoardKept:
                    string home = e.Village == null ? "kept the gold" : $"brought the gold of {dragon} home to {e.Village.Name}";
                    return e.Others.Count == 0 ? $"{who} {home}" : $"{who} {home}, and kept all of it. {Names(e)} had been burned by the dragon, too, and got nothing. People there are angry about it";
                default: return $"{who} tried to steal {Treasure(e.ArtifactId)} from {dragon}, but it heard them";
            }
        }

        /// <summary>What it is doing, what it has done and what it has, for its own page.</summary>
        internal IEnumerable<string> Now(Creature dragon, Terror t)
        {
            string home = t.IsAwake ? "is awake" : "is asleep on its hoard";
            yield return $"{dragon.Name} is {(int)dragon.AgeYears(_sim.Clock)}, and {home}.{(dragon.HealthFraction < 0.8f ? " It is badly hurt, and does not fly." : "")}";
            if (t.Raids.Count > 0 || t.Toll > 0) yield return $"It has killed {People(t.Toll)} and burned down {Houses(t.Raids.Sum(r => r.HousesBurned))} in {Villages(t.Raids.Select(r => r.VillageId).Distinct().Count())}.";
            var hoard = _sim.Artifacts.HoardOf(dragon).Select(a => a.Name).ToList();
            if (hoard.Count > 0) yield return $"In its hoard: {List(hoard)}.";
            var spared = t.Spared.Where(s => _sim.Clock.Tick < s.Value).Select(s => _sim.Settlements.Get(s.Key)?.Name).OfType<string>().ToList();
            if (t.IsAwake && spared.Count > 0) yield return $"{List(spared)} {(spared.Count == 1 ? "has" : "have")} paid it to stay away.";
        }

        private string Woke(DragonEvent e, string dragon, string name, string who)
        {
            string where = e.Village == null ? "" : e.Village.Center.StepsTo(e.Terror.Lair) <= 25 ? $" near {e.Village.Name}" : $", far from {e.Village.Name}", age = $"{(int)e.Dragon.AgeYears(_sim.Clock)} years old";
            string slept = e.Terror.Raids.Count == 0 ? "since before the first year" : "for many years";
            switch (e.Terror.Reason)
            {
                case WakeReason.Theft:
                    var stolen = _sim.Artifacts.Registry.All.Where(a => a.BearerIds.Contains(e.Dragon.Id) && a.BearerIds.Contains(e.Person?.Id ?? EntityId.None)).OrderByDescending(a => a.History[a.History.Count - 1].Tick).FirstOrDefault();
                    return $"{dragon}, which had slept {slept} in a cave{where}, has woken up and found that {stolen?.Name ?? "a treasure"} is gone. It was {who} who had stolen it. The dragon is {age}, and angry";
                case WakeReason.Disturbed:
                    return e.Person == null ? $"something has woken {dragon}, which had slept {slept} in a cave{where}"
                        : _sim.Ambitions.HuntOf(e.Person) is Ambitions.Ambition a && a.PreyId == e.Dragon.Id ? $"{who} found {dragon} asleep in its cave{where}, and struck. Now it is awake"
                        : e.Person.Species.IsSapient ? $"{who} went into a cave{where} to steal from {dragon}, which had slept there {slept}. They were not quiet enough, and the dragon is awake now"
                        : e.Person.IsUndead && _sim.FindCreature(e.Person.LeaderId) is Creature master ? $"the dead that {master.Label} had raised went into a cave{where} and woke {dragon}, which had slept there {slept}"
                        : $"{(e.Person.IsNamed ? e.Person.Label : "a wild beast")} has woken {dragon}, which had slept {slept} in a cave{where}";
                case WakeReason.Hunger when e.Terror.Raids.Count > 0:
                    return $"{dragon} is awake again. It had slept {slept} in a cave{where}, and is {age} now";
                default:
                    return Pick("woke", $"{dragon}, which had slept {slept} in a cave{where}, has woken up. It is {age}, and hungry", $"for the first time in living memory, somebody has seen a dragon. It is called {name}, is {age}, and lives in a cave{where}");
            }
        }

        private string Raid(DragonEvent e, string dragon, string name)
        {
            var r = e.Raid!;
            string v = e.Village!.Name;
            string text = r.Earlier == 0 ? Pick("raid", $"{dragon} came to {v} in the night", $"in the night {dragon} attacked {v}")
                : Pick("raid-again", $"{dragon} came to {v} again, for the {Ordinal(r.Earlier + 1)} time", $"{dragon} attacked {v} for the {Ordinal(r.Earlier + 1)} time");
            var did = new List<string>();
            var owners = r.Homeless.Select(_sim.FindCreature).OfType<Creature>().Where(c => c.IsAlive).ToList();
            if (r.HousesBurned > 0) did.Add($"burned down {Houses(r.HousesBurned)}{(owners.Count == 0 ? "" : r.HousesBurned == 1 ? $", the home of {owners[0].Label}," : $", {owners[0].Label}'s home among them,")}");
            if (r.Dead.Count > 0) did.Add($"killed {(r.Dead.Count <= 3 ? List(r.Dead.Select(id => _sim.FindCreature(id)?.FullName ?? "someone").ToList()) : People(r.Dead.Count))}");
            if (r.FoodTaken > 0f) did.Add($"ate {(r.FoodTaken > 0.4f ? "nearly half" : r.FoodTaken > 0.29f ? "a third" : "a quarter")} of the village's food");
            text += did.Count == 0 ? ", but did no harm" : $". It {List(did).Replace(",,", ",").Replace(", and,", " and")}";
            if (r.Dead.Count == 0 && r.HousesBurned > 0) text += ". Nobody was killed";
            if (r.WasDrivenOff) text += $". The people there fought back, and {name} was badly hurt when it flew away";
            if (r.PaidById != 0) text += $". {_sim.Settlements.Find(r.PaidById)?.Name} had paid it to go elsewhere, and {v} will not forget that";
            if (r.BlamedId != EntityId.None && _sim.FindCreature(r.BlamedId) is Creature thief) text += $". People there blame {thief.Label}, who had {(e.Terror.Reason == WakeReason.Theft && e.Terror.WokenBy == thief.Id ? "stolen" : "gone to its cave to steal")} from it";
            return text.Replace(",.", ".");
        }

        private string Names(DragonEvent e) => List(e.Others.Select(s => s.Name).ToList());
        private string Treasure(int id) => _sim.Artifacts.Registry.Get(id)?.Name ?? "a treasure";
        private static string Houses(int n) => n == 0 ? "no houses" : n == 1 ? "a house" : NumberWords.Of(n) + " houses";
        private static string People(int n) => n == 0 ? "nobody" : n == 1 ? "one person" : NumberWords.Of(n) + " people";
        private static string Villages(int n) => n == 1 ? "one village" : NumberWords.Of(n) + " villages";
        private static string Ordinal(int n) => n switch { 1 => "first", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", 6 => "sixth", 8 => "eighth", 9 => "ninth", 12 => "twelfth", _ => NumberWords.Of(n) + "th" };
        private static string List(IReadOnlyList<string> words) => words.Count < 2 ? string.Concat(words) : string.Join(", ", words.Take(words.Count - 1)) + " and " + words[words.Count - 1];
        private string Pick(string key, params string[] ways) => _sim.Phrases.Pick("dragon:" + key, ways);
    }
}
