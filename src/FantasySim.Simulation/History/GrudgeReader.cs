using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Finds out who resents whom in a village, and why. It reads what people think and remember, keeps nothing itself, and never changes
    /// anything in the world.
    /// </summary>
    public sealed class GrudgeReader
    {
        private const float Wary = -10f, Resentful = -20f, Bitter = -40f, Hateful = -65f;

        private readonly Simulation _sim;

        internal GrudgeReader(Simulation sim) { _sim = sim; }

        private long Now => _sim.Clock.Tick;

        /// <summary>Who resents whom in a village, or null if there is no such village any more.</summary>
        public VillageGrudges? Of(int villageId)
        {
            var village = _sim.Settlements.Get(villageId);
            if (village == null) return null;
            var grownUps = _sim.Creatures.All.Where(c => c.Species.IsSapient && c.IsAlive && !c.IsUndead && c.IsAdult(_sim.Clock)).ToList();
            var here = grownUps.Where(c => c.SettlementId == village.Id).ToList();
            var leader = here.FirstOrDefault(c => c.Id == village.LeaderId);

            List<Grudge> Between(IEnumerable<Creature> some, IReadOnlyCollection<Creature> others) => some
                .SelectMany(a => others.Where(b => b != a).Select(b => Find(a, b))).OfType<Grudge>()
                .OrderByDescending(g => g.Whom == leader).ThenBy(g => g.Opinion).ThenBy(g => g.Who.Id).ThenBy(g => g.Whom.Id).ToList();

            var elsewhere = grownUps.Where(c => c.SettlementId != village.Id).ToList();
            var others = here.Where(c => c != leader).ToList();
            return new VillageGrudges(village, leader, _sim.Settlements.Standings(village),
                leader == null ? 0 : others.Count(c => c.Relationships.Get(leader.Id)?.IsFriend == true),
                leader == null ? 0 : others.Count(c => c.Relationships.Opinion(leader.Id) <= Wary),
                Between(here, here), Between(here, elsewhere), Between(elsewhere, here), Secrets(here), _sim.Chronicle.Rumours.HeardIn(village));
        }

        // ---------------- What someone has against someone ----------------

        private Grudge? Find(Creature who, Creature whom)
        {
            var bond = who.Relationships.Get(whom.Id);
            if (bond == null || bond.Opinion > Wary) return null;
            string feeling = bond.Opinion <= Hateful ? "hates" : bond.Opinion <= Bitter ? "cannot stand" : bond.Opinion <= Resentful ? "resents" : "is wary of";
            return new Grudge(who, whom, bond.Opinion, feeling, Reasons(who, whom, bond));
        }

        private List<string> Reasons(Creature who, Creature whom, Relationship bond)
        {
            var reasons = new List<string>();
            long told = -1;
            foreach (var end in _sim.Families.LooseEnds.All.Where(e => e.Who == who.Id && e.Other == whom.Id && IsGrievance(e)))
            {
                if (LooseEnds.Describe(_sim, end, who) is string text) reasons.Add(text + ".");
                told = end.Since;
            }
            if (Worst(who, whom, bond) is string worst && (reasons.Count == 0 || bond.HurtTick != told)) reasons.Add(worst);
            return reasons.Select(r => Familiar(Familiar(r, who, whom), whom, who)).ToList();
        }

        /// <summary>Whoever reads this has just seen their full names.</summary>
        private static string Familiar(string text, Creature c, Creature other) => c.Name == other.Name ? text : text.Replace(c.FullName, c.Name);

        private static bool IsGrievance(LooseEnd end) => end.IsKnown && end.Kind switch
        {
            LooseEndKind.Vow or LooseEndKind.Estranged or LooseEndKind.Stepchild or LooseEndKind.Parted or LooseEndKind.Jealous or LooseEndKind.Scar
                or LooseEndKind.Taken or LooseEndKind.Blames or LooseEndKind.Ousted or LooseEndKind.TurnedAway or LooseEndKind.Left or LooseEndKind.Banished => true,
            _ => false,
        };

        /// <summary>The worst that <paramref name="whom"/> has done to <paramref name="who"/>, or null if nobody can say.</summary>
        private string? Worst(Creature who, Creature whom, Relationship bond)
        {
            string ago = Ago(bond.HurtTick);
            return bond.Worst switch
            {
                Hurt.Blow => $"{whom.Name} attacked them {ago}.",
                Hurt.Killing when _sim.FindCreature(bond.HurtAbout) is Creature dead => $"{whom.Name} killed {dead.FullName}, their {(Disposition.IsKin(who, dead) ? Kinship.WordFor(dead, who) : "friend")}, {ago}.",
                Hurt.Theft => $"Caught {whom.Name} stealing food {ago}.",
                Hurt.Quarrel => $"They had words {ago}.",
                Hurt.Belief => "They do not agree about the gods.",
                Hurt.Shrine => $"Saw {whom.Name} tear at the shrine {ago}.",
                Hurt.Taboo => $"Saw {whom.Name} eat what is forbidden there {ago}.",
                Hurt.Necromancy => $"Saw {whom.Name} raise the dead {ago}.",
                Hurt.Rumour when _sim.Rumours.All.FirstOrDefault(r => r.Id == bond.HurtAbout.Value) is Rumours.Rumour r => $"Heard {ago} that {whom.Name} had {_sim.Rumours.Deed(r)}.",
                Hurt.Story or Hurt.Treasure => Told(who, whom, bond.HurtTick),
                _ => null,
            };
        }

        /// <summary>The line in the chronicle that tells what happened between two people in a certain hour.</summary>
        private string? Told(Creature who, Creature whom, long tick)
        {
            var line = Line(who, whom, tick);
            return line == null ? null : $"{Capital(Ago(tick))}: {line.Text}";
        }

        private ChronicleEntry? Line(Creature who, Creature whom, long tick)
            => _sim.Chronicle.Entries.Where(e => e.Tick == tick && e.Involves(whom.Id)).OrderByDescending(e => e.Involves(who.Id)).FirstOrDefault();

        // ---------------- Looking back ----------------

        /// <summary>What someone had against someone on a certain day, in the past tense, as sentences to be read years later. The latest first.</summary>
        internal IEnumerable<string> WhatTheyDid(Creature who, Creature whom)
        {
            string they = whom.Name;
            string Before(long tick) => Now - tick < _sim.Clock.TicksPerDay ? " that same day" : " " + Ago(tick).Replace(" ago", " before");
            string Dead(EntityId id) => _sim.FindCreature(id) is Creature dead ? $"{dead.FullName}{(Disposition.IsKin(who, dead) ? $", their {Kinship.WordFor(dead, who)}," : "")}" : "someone";
            long told = -1;
            bool hasLeft = false;
            foreach (var end in _sim.Families.LooseEnds.All.Where(e => e.Who == who.Id && e.Other == whom.Id && e.IsKnown).OrderByDescending(e => e.Since))
            {
                if (hasLeft && (end.Kind == LooseEndKind.TurnedAway || end.Kind == LooseEndKind.Ousted)) continue; // that was why they left
                string? text = end.Kind switch
                {
                    LooseEndKind.Vow => $"{they} had killed {Dead(end.About).TrimEnd(',')}.",
                    LooseEndKind.Blames => $"They blamed {they} for the death of {Dead(end.About).TrimEnd(',')}.",
                    LooseEndKind.Taken => $"{they} had taken their {end.Thing}{Before(end.Since)}, when they were lying on the ground.",
                    LooseEndKind.Scar => $"They had a scar from {they}, who had wounded them in battle{Before(end.Since)}.",
                    LooseEndKind.Ousted => $"{they} had taken their place as the leader of {end.Thing}{Before(end.Since)}.",
                    LooseEndKind.TurnedAway => $"{they} had refused them food{Before(end.Since)}, when they had nothing left to eat.",
                    LooseEndKind.Stepchild => $"They had never accepted {they} in the place of {Dead(end.About).TrimEnd(',')}.",
                    LooseEndKind.Parted => $"They had been married to {they} once.",
                    LooseEndKind.Left => $"They had left {end.Thing}{Before(end.Since)}, because {end.Reason}.",
                    _ => null,
                };
                if (text == null) continue;
                hasLeft |= end.Kind == LooseEndKind.Left;
                told = end.Since;
                yield return text;
            }
            var bond = who.Relationships.Get(whom.Id);
            if (bond == null || bond.Opinion > Wary || bond.HurtTick == told) yield break;
            string when = Before(bond.HurtTick);
            string? worst = bond.Worst switch
            {
                Hurt.Blow => $"{they} had attacked them{when}.",
                Hurt.Killing when !bond.HurtAbout.IsNone => $"{they} had killed {Dead(bond.HurtAbout)}{when}.",
                Hurt.Theft => $"They had caught {they} stealing food{when}.",
                Hurt.Treasure when _sim.Artifacts.Registry.Get(bond.HurtAbout.Value) is Legends.Artifact a => $"{they} had stolen {a.Name} from them{when}.",
                Hurt.Rumour when _sim.Rumours.All.FirstOrDefault(r => r.Id == bond.HurtAbout.Value) is Rumours.Rumour r => $"They had heard{when} that {they} had {_sim.Rumours.Deed(r)}.",
                Hurt.Quarrel => $"The two had quarrelled{when}.",
                Hurt.Belief => $"They did not agree with {they} about the gods.",
                Hurt.Shrine => $"They had seen {they} tear at the shrine{when}.",
                Hurt.Taboo => $"They had seen {they} eat what is forbidden there{when}.",
                Hurt.Necromancy => $"They had seen {they} raise the dead{when}.",
                Hurt.Story when Line(who, whom, bond.HurtTick) is ChronicleEntry line => $"This had happened{when}: {line.Text}",
                _ => null,
            };
            if (worst != null) yield return worst;
        }

        // ---------------- Secrets ----------------

        private List<string> Secrets(IReadOnlyCollection<Creature> here)
        {
            var secrets = new List<string>();
            foreach (var end in _sim.Families.LooseEnds.All.Where(e => !e.IsKnown))
            {
                Creature? who = _sim.FindCreature(end.Who), other = _sim.FindCreature(end.Other), about = _sim.FindCreature(end.About);
                if (who == null || other == null) continue;
                switch (end.Kind)
                {
                    case LooseEndKind.Affair when about != null && here.Contains(about) && who.IsAlive && other.IsAlive:
                        secrets.Add($"{about.FullName} does not know about {who.FullName}, their partner, and {other.FullName}.");
                        break;
                    case LooseEndKind.Parentage when about != null && here.Contains(about) && who.IsAlive:
                        secrets.Add($"{about.FullName} does not know that {who.FullName} is the child of {other.FullName}.");
                        break;
                    case LooseEndKind.Vow when about != null && here.Contains(who):
                        secrets.Add($"{who.FullName} does not know that {other.FullName} killed {about.FullName}, their {(Disposition.IsKin(who, about) ? Kinship.WordFor(about, who) : "friend")}.");
                        break;
                    case LooseEndKind.Traitor when here.Contains(who):
                        secrets.Add($"{who.FullName} saw the enemy coming, and has told nobody.");
                        break;
                }
            }
            return secrets;
        }

        // ---------------- Words ----------------

        private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        private string Ago(long tick)
        {
            int years = (int)((Now - tick) / _sim.Clock.TicksPerYear), seasons = (int)((Now - tick) * 4 / _sim.Clock.TicksPerYear);
            return years >= 2 ? NumberWords.Of(years) + " years ago" : years == 1 ? "a year ago" : seasons >= 2 ? NumberWords.Of(seasons) + " seasons ago" : seasons == 1 ? "a season ago" : "a few days ago";
        }
    }
}
