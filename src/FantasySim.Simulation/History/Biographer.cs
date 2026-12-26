using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Dragons;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Tells the life of one person. The chronicle holds what happened, so this only remembers where people have lived, and never
    /// changes anything in the world.
    /// </summary>
    public sealed class Biographer : WorldSystem
    {
        private readonly struct Stay
        {
            public readonly long Since;
            public readonly int Village;
            public Stay(long since, int village) { Since = since; Village = village; }
        }

        private readonly OrderedMap<EntityId, List<Stay>> _homes = new OrderedMap<EntityId, List<Stay>>();

        internal Biographer(Simulation sim) : base(sim) { }

        private int Day => _sim.Clock.TicksPerDay;

        internal override void DailyUpdate()
        {
            foreach (var c in _sim.Creatures.All)
            {
                if (!c.Species.IsSapient || c.SettlementId == 0 || !c.IsAlive) continue;
                if (!_homes.TryGetValue(c.Id, out var stays)) _homes[c.Id] = stays = new List<Stay>();
                if (stays.Count == 0 || stays[stays.Count - 1].Village != c.SettlementId) stays.Add(new Stay(_sim.Clock.Tick, c.SettlementId));
            }
        }

        /// <summary>People have a story to tell, and so does a dragon that has woken up.</summary>
        private bool HasAStory(Creature c) => c.Species.IsSapient || _sim.Dragons.Of(c) is Terror t && t.WasSeen;

        /// <summary>People whose name contains this, those whose name starts with it first, then the living, then the best known.</summary>
        public IReadOnlyList<Creature> Find(string name)
        {
            name = name.Trim();
            if (name.Length == 0) return Array.Empty<Creature>();
            return _sim.Creatures.All.Concat(_sim.Dead).Where(c => HasAStory(c) && c.FullName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(c => c.FullName.StartsWith(name, StringComparison.OrdinalIgnoreCase)).ThenByDescending(c => c.IsAlive)
                .ThenByDescending(c => c.Renown).ThenBy(c => c.Id).ToList();
        }

        /// <summary>Everyone who ever lived and has a story to tell, the most eventful lives first.</summary>
        public IReadOnlyList<LifeStory> All(int atLeast = 5)
        {
            var lines = new Dictionary<EntityId, int>();
            foreach (var e in _sim.Chronicle.Entries) foreach (var p in e.People) lines[p.Who] = (lines.TryGetValue(p.Who, out int n) ? n : 0) + 1;
            var highlights = new HighlightFinder(_sim);
            return lines.Where(l => l.Value >= atLeast).Select(l => _sim.FindCreature(l.Key)).OfType<Creature>().Where(HasAStory)
                .Select(c => Of(c, highlights)).Where(s => s.Events.Count() >= atLeast)
                .OrderByDescending(s => s.Events.Sum(e => e.Importance)).ThenBy(s => s.Id).ToList();
        }

        /// <summary>The best stories of this world, the best one first. Lives that would tell the same moments again are left out.</summary>
        public IReadOnlyList<LifeStory> Best(int count = 5)
        {
            var best = new List<LifeStory>();
            var told = new HashSet<ChronicleEntry>();
            foreach (var life in All().OrderByDescending(l => l.Greatness))
            {
                if (best.Count == count) break;
                var moments = life.Highlights.Select(e => e.Entry!).ToList();
                if (moments.Count(told.Contains) * 3 > moments.Count) continue;
                best.Add(life);
                told.UnionWith(moments);
            }
            return best;
        }

        /// <summary>The life of one person, or null if there never was such a person.</summary>
        public LifeStory? Of(EntityId id) => _sim.FindCreature(id) is Creature c ? Of(c, new HighlightFinder(_sim)) : null;

        private LifeStory Of(Creature c, HighlightFinder highlights)
        {
            var events = Happened(c).Concat(Moves(c)).OrderBy(e => e.Tick).ToList();
            double greatness = highlights.Mark(c, events);
            long grown = c.BirthTick + (long)(c.Species.MaturityYears * _sim.Clock.TicksPerYear), old = c.BirthTick + (long)(c.LifespanTicks * 0.8f), end = c.DeathTick ?? long.MaxValue;
            var chapters = new List<LifeChapter>();
            void Chapter(string title, Func<LifeEvent, bool> belongs)
            {
                var part = events.Where(belongs).ToList();
                if (part.Count > 0) chapters.Add(new LifeChapter(title, part));
            }
            Chapter("Childhood", e => e.Age != null && e.Tick < grown);
            Chapter("Grown up", e => e.Age != null && e.Tick >= grown && e.Tick < old);
            Chapter("Old age", e => e.Age != null && e.Tick >= grown && e.Tick >= old);
            Chapter("Afterwards", e => e.Age == null);
            string quiet = events.Count > 0 ? "" : c.IsAlive ? $" Nobody has a story to tell about {c.Name} yet." : $" Nobody has a story to tell about {c.Name}.";
            return new LifeStory(c.Id, c.FullName, Summary(c) + quiet, Family(c), chapters, Now(c), greatness);
        }

        private LifeEvent Event(Creature c, long tick, string date, string text, int importance, ChronicleEntry? entry = null, bool isAfterwards = false, string? why = null)
            => new LifeEvent(tick, date, isAfterwards || c.DeathTick < tick ? (int?)null : AgeAt(c, tick), text, importance, t => _sim.Names.In(t, tick, (entry?.Mentions.Where(m => m.Kind <= MentionKind.Beast).Select(m => new EntityId(m.Id)).Concat(entry.People.Select(p => p.Who)) ?? Enumerable.Empty<EntityId>()).Prepend(c.Id)), why, entry);

        private int AgeAt(Creature c, long tick) => (int)Math.Max(0, (tick - c.BirthTick) / _sim.Clock.TicksPerYear);

        private IEnumerable<LifeEvent> Happened(Creature c)
        {
            var lines = _sim.Chronicle.Entries.Where(e => e.Involves(c.Id)).ToList();
            var trips = lines.Where(IsTrip).GroupBy(e => YearOf(e.Tick)).ToDictionary(g => g.Key, g => g.ToList());
            var hunts = lines.Where(e => IsHunt(e, c)).GroupBy(e => YearOf(e.Tick)).ToDictionary(g => g.Key, g => g.ToList());
            var robberies = lines.Where(e => IsRobbery(e, c)).GroupBy(e => (YearOf(e.Tick), e.Place)).ToDictionary(g => g.Key, g => g.ToList());
            int lastTale = 0;
            bool isDead = false; // the first tears are shed within the same hour
            foreach (var e in lines)
            {
                if (e.Topic == "TaleGrew" || e.Topic == "TaleTwisted")
                {
                    if (lastTale == YearOf(e.Tick)) continue; // a famous tale changes all the time
                    lastTale = YearOf(e.Tick);
                }
                string text = Familiar(e, c);
                if (IsTrip(e))
                {
                    var year = trips[YearOf(e.Tick)];
                    if (year.Count > 2 || e.Topic == "CaravanTraded")
                    {
                        if (year[0] != e) continue;
                        text = Trips(c, year);
                    }
                }
                else if (IsHunt(e, c) && hunts[YearOf(e.Tick)] is var year && year.Count > 1)
                {
                    if (year[0] != e) continue;
                    text = Hunts(c, year);
                }
                else if (IsRobbery(e, c) && robberies[(YearOf(e.Tick), e.Place)] is var raids && raids.Count > 1)
                {
                    if (raids[0] != e) continue;
                    text = $"{c.Name} and the rest of {e.Place} robbed {NumberWords.Of(raids.Count)} caravans that year, and nobody dared to resist.";
                }
                // How the battle went is only known when it is over, but whoever fell in it was still there when it began.
                bool fellInIt = e.Topic == "Battle" && c.DeathTick is long died && died <= e.Tick && e.Tick - died <= 3 * Day && _sim.FindCreature(c.KilledBy) is Creature killer && e.Involves(killer.Id);
                yield return fellInIt ? Event(c, c.DeathTick!.Value - 1, _sim.Chronicle.DateOf(c.DeathTick.Value), text, e.Importance, e) : Event(c, e.Tick, e.Date, text, e.Importance, e, isDead, IsTheirWish(e, c) ? e.Why : null);
                isDead |= e.Tick == c.DeathTick && e.Topic == "CreatureDied" && e.People[0].Who == c.Id;
            }
        }

        /// <summary>The reasons for an ambition belong in the life of whoever has it, and not in the lives of the others it names.</summary>
        private static bool IsTheirWish(ChronicleEntry e, Creature c) => e.Why != null && e.People.Count > 0 && e.People[0].Who == c.Id;

        /// <summary>True if someone has ever lived in a village.</summary>
        internal bool HasLivedIn(Creature c, int village) => _homes.TryGetValue(c.Id, out var stays) && stays.Any(s => s.Village == village);

        /// <summary>In their own story people go by their first name, except when it says who they are.</summary>
        private string Familiar(ChronicleEntry e, Creature c)
        {
            string text = e.TextFor(c.Id);
            bool isIntroduction = e.Topic == "Birth" && e.People.TakeWhile(p => p.Who != c.Id).All(p => _sim.FindCreature(p.Who)?.MotherId == c.MotherId) || e.Topic == "CreatureDied" && e.People[0].Who == c.Id;
            if (isIntroduction || string.IsNullOrEmpty(c.FamilyName) || e.People.Any(p => p.Who != c.Id && _sim.FindCreature(p.Who)?.Name == c.Name)) return text;
            return Regex.Replace(text, Regex.Escape($"{c.Name} {c.FamilyName}") + @"( the [A-Z][\w-]*| Bearsbane)?(?!\w)", c.Name);
        }

        private int YearOf(long tick) => (int)(tick / _sim.Clock.TicksPerYear) + 1;

        /// <summary>Ordinary journeys. The first one to a village and the gifts of food are stories of their own.</summary>
        private static bool IsTrip(ChronicleEntry e) => e.Importance == 1 && (e.Topic == "CaravanDeparted" || e.Topic == "CaravanTraded");

        private bool IsHunt(ChronicleEntry e, Creature hunter)
            => e.Topic == "CreatureDied" && e.Importance == 1 && e.People.Count > 1 && e.People[1].Who == hunter.Id && _sim.FindCreature(e.People[0].Who)?.Species.IsSapient == false;

        /// <summary>One of the robberies in which nobody put up a fight. Those who did are remembered one by one.</summary>
        private static bool IsRobbery(ChronicleEntry e, Creature robber)
            => e.Topic == "Robbery" && e.Place != null && e.People.Any(p => p.Who == robber.Id && p.Telling?.Contains("one of the robbers") == true);

        private static string Trips(Creature c, List<ChronicleEntry> year)
        {
            var places = year.Select(e => e.Place).OfType<string>().Distinct().ToList();
            int trips = Math.Max(1, year.Count(e => e.Topic == "CaravanDeparted"));
            return $"{c.Name} was on the road with {(trips == 1 ? "a caravan" : NumberWords.Of(trips) + " caravans")} that year, to {List(places)}.";
        }

        private string Hunts(Creature c, List<ChronicleEntry> year)
            => $"{c.Name} killed {List(year.Select(e => _sim.FindCreature(e.People[0].Who)!.Species.Name.ToLowerInvariant()).GroupBy(n => n).Select(g => (g.Count() == 1 ? "a" : NumberWords.Of(g.Count())) + " " + (g.Count() == 1 ? g.Key : Plural(g.Key))).ToList())} that year.";

        private static string Plural(string beast) => beast.EndsWith("f") ? beast.Substring(0, beast.Length - 1) + "ves" : beast + "s";

        // ---------------- Homes ----------------

        private IEnumerable<LifeEvent> Moves(Creature c)
        {
            if (!_homes.TryGetValue(c.Id, out var stays)) yield break;
            for (int i = 1; i < stays.Count; i++)
            {
                if (i + 1 < stays.Count && stays[i + 1].Since - stays[i].Since < 5 * Day) continue; // only passing through
                var from = _sim.Settlements.Find(stays[i - 1].Village);
                var to = _sim.Settlements.Find(stays[i].Village);
                if (from == null || to == null || from == to) continue;
                long when = stays[i].Since;
                if (_sim.Chronicle.Entries.Any(e => e.Involves(c.Id) && Math.Abs(e.Tick - when) <= 2 * Day && Casting.IsNamedIn(e.Text, to.Name))) continue; // already told
                bool isChild = when < c.BirthTick + (long)(c.Species.MaturityYears * _sim.Clock.TicksPerYear);
                yield return Event(c, when, _sim.Chronicle.DateOf(when), isChild ? $"The family moved from {from.Name} to {to.Name}, and took {c.Name} along." : $"{c.Name} moved from {from.Name} to {to.Name}.", 1);
            }
        }

        // ---------------- Who they were ----------------

        private string Summary(Creature c)
        {
            string kind = c.Species.Name.ToLowerInvariant() + (c.Calling > Calling.Commoner ? " " + c.Calling.ToString().ToLowerInvariant() : "");
            string born = c.BirthTick < 0 ? $"{AgeAt(c, 0)} years old when this history began" : $"born in year {YearOf(c.BirthTick)}";
            if (_sim.Dragons.Of(c) is Terror t && t.WasSeen) born += _sim.Settlements.All.OrderBy(s => s.Center.StepsTo(t.Lair)).FirstOrDefault() is { } near ? $". Its lair is a cave {near.Center.StepsTo(t.Lair)} steps from {near.Name}" : "";
            string text = $"{("aeiou".IndexOf(kind[0]) >= 0 ? "An" : "A")} {kind}, {born}.";
            if (c.DeathTick is long died) text += $" {c.Name} {Chronicle.Fate(c.CauseOfDeath ?? "old age")} in year {YearOf(died)}, aged {AgeAt(c, died)}.";
            if (_homes.TryGetValue(c.Id, out var stays))
            {
                var places = stays.Select(s => _sim.Settlements.Find(s.Village)?.Name).OfType<string>().Distinct().ToList();
                if (places.Count > 0) text += $" {(c.IsAlive ? "Has lived" : "Lived")} in {List(places)}.";
            }
            return text;
        }

        private List<string> Family(Creature c)
        {
            var family = new List<string>();
            var parents = new[] { c.MotherId, c.FatherId }.Select(id => _sim.FindCreature(id)).OfType<Creature>().ToList();
            if (parents.Count > 0) family.Add("Parents: " + List(parents.Select(p => p.FullName).ToList()));
            var partners = _sim.Chronicle.Entries.Where(e => e.Topic == "Partnership").Select(e => e.People.Take(2).Select(p => p.Who).ToList()).Where(couple => couple.Contains(c.Id)).SelectMany(couple => couple) // also those they have left
                .Concat(c.Relationships.All.Where(r => r.Bond == Bond.Partner).Select(r => r.Other)).Where(id => id != c.Id).Distinct()
                .Select(id => _sim.FindCreature(id)).OfType<Creature>().Where(p => p.Species.IsSapient).ToList();
            if (partners.Count > 0) family.Add((partners.Count == 1 ? "Partner: " : "Partners: ") + List(partners.Select(p => p.FullName).ToList()));
            var children = c.Children.Select(id => _sim.FindCreature(id)).OfType<Creature>().OrderBy(k => k.BirthTick).ToList();
            if (children.Count > 0) family.Add("Children: " + List(children.Select(k => $"{k.Name} ({(k.DeathTick is long d ? "died at " + AgeAt(k, d) : AgeAt(k, _sim.Clock.Tick).ToString())})").ToList()));
            return family;
        }

        private List<string> Now(Creature c)
        {
            var now = new List<string>();
            if (!c.IsAlive) return now;
            if (_sim.Dragons.Of(c) is Terror t)
            {
                now.AddRange(_sim.Chronicle.Dragons.Now(c, t));
                return now;
            }
            string? home = _sim.Settlements.Get(c.SettlementId)?.Name;
            var partner = _sim.Creatures.Get(c.PartnerId);
            now.Add($"{c.Name} is {AgeAt(c, _sim.Clock.Tick)}{(home == null ? ", and has no home" : " and lives in " + home)}{(partner == null || partner.SettlementId != c.SettlementId ? "" : $" with {partner.Name}")}.");
            if (_sim.Ambitions.Of(c) is { } ambition)
                now.Add($"Wants {_sim.Chronicle.Ambitions.Goal(ambition)}.{(_sim.Chronicle.Ambitions.Plan(c, ambition) is string plan ? " " + plan : "")}");
            if (c.Treasure != null) now.Add($"Carries {c.Treasure.Name}.");
            now.AddRange(_sim.Families.LooseEnds.Of(c).Select(e => LooseEnds.Describe(_sim, e, c)).OfType<string>().Select(l => l + "."));
            return now;
        }

        private static string List(IReadOnlyList<string> names)
            => names.Count == 0 ? "nowhere" : names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
    }
}
