using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// What led to an ambition: first what had happened, then what kind of person it happened to. The line in the chronicle has the
    /// heart of it, and this has the rest, for whoever wants to know. It is written down on the day itself, because later on people have
    /// died, moved away or made up.
    /// </summary>
    internal sealed partial class AmbitionTeller
    {
        private const int MostEvents = 3;

        /// <summary>The time in which someone led a village.</summary>
        private sealed class Term
        {
            public readonly int Village;
            public readonly EntityId Leader;
            public readonly long Since;
            public long Until = -1;
            public EntityId Successor;
            public Term(int village, EntityId leader, long since) { Village = village; Leader = leader; Since = since; }
        }

        private readonly List<Term> _terms = new List<Term>();

        private long Now => _sim.Clock.Tick;

        private void OnLeader(LeaderChangedEvent e)
        {
            foreach (var term in _terms.Where(t => t.Village == e.Settlement.Id && t.Until < 0)) (term.Until, term.Successor) = (Now, e.Leader.Id);
            _terms.Add(new Term(e.Settlement.Id, e.Leader.Id, Now));
        }

        /// <summary>What led to an ambition that someone has just formed, in a few sentences. Null if there is nothing to add to the line itself.</summary>
        internal string? Why(Creature c, Ambition a)
        {
            var said = Before(c, a).Where(s => s != "").Take(MostEvents).ToList();
            if (said.Count < MostEvents && Failed(c, a) is string failed) said.Add(failed);
            if (Character(c, a.Kind) is string character) said.Add(character);
            return said.Count == 0 ? null : string.Join(" ", said);
        }

        // ---------------- What had happened ----------------

        private IEnumerable<string> Before(Creature c, Ambition a)
        {
            var about = _sim.FindCreature(a.AboutId);
            switch (a.Kind)
            {
                case AmbitionKind.Lead: return BeforeLeading(c, a, about);
                case AmbitionKind.GreatWizard: return BeforeMagic(c, a, about);
                case AmbitionKind.ArmyOfTheDead: return BeforeTheDead(c, a, about);
                case AmbitionKind.Slay: return BeforeTheHunt(c, a, about);
                case AmbitionKind.FeedVillage: case AmbitionKind.MakePeace: case AmbitionKind.BringHome: return BeforeHelping(c, a, about);
                default: return BeforeTheSearch(c, a, about);
            }
        }

        private IEnumerable<string> BeforeLeading(Creature c, Ambition a, Creature? about)
        {
            string place = Village(a.VillageId);
            var now = _terms.LastOrDefault(t => t.Village == a.VillageId && t.Until < 0);
            var leader = _sim.FindCreature(now?.Leader ?? EntityId.None);
            string Had(string who, Term term) => $"{who} had led {place} for {Length(term.Until - term.Since)}, until {_sim.FindCreature(term.Successor)?.Label ?? "someone else"} took {(who == "They" ? "their place" : "over")}{Ago(term.Until)}.";
            switch (a.Cause)
            {
                case AmbitionCause.Lost when LastTerm(a.VillageId, c) is Term own:
                    yield return Had("They", own);
                    if (own.Successor != a.AboutId && leader != null && now != null) yield return Leads(leader, now);
                    break;
                case AmbitionCause.Inheritance when about != null && LastTerm(a.VillageId, about) is Term parent:
                    yield return Had(about.Name, parent);
                    if (!about.IsAlive && about.DeathTick != parent.Until) yield return Death(about);
                    if (parent.Successor != leader?.Id && leader != null && now != null) yield return Leads(leader, now);
                    break;
                case AmbitionCause.Dislike when about != null:
                    foreach (var reason in Against(c, about).Take(2)) yield return reason;
                    if (now != null) yield return Leads(about, now);
                    break;
                case AmbitionCause.Power:
                    yield return BecameGreat(c);
                    break;
                default:
                    if (leader != null && now != null) yield return Leads(leader, now);
                    break;
            }
        }

        private IEnumerable<string> BeforeMagic(Creature c, Ambition a, Creature? better)
        {
            if (better != null)
            {
                yield return $"{better.Label} was a level {better.Level} {better.Calling.ToString().ToLowerInvariant()} by then, and {c.Name} was {(c.Level < better.Level ? "only " : "")}level {c.Level}.";
                foreach (var reason in Against(c, better).Take(1)) yield return reason;
            }
            else yield return $"{c.Name} was a level {c.Level} wizard by then.";
        }

        private IEnumerable<string> BeforeTheDead(Creature c, Ambition a, Creature? about)
        {
            string place = Village(a.VillageId);
            int home = c.SettlementId;
            bool hasToldOfLeaving = false;
            switch (a.Cause)
            {
                case AmbitionCause.Bereaved when about != null && _sim.FindCreature(about.KilledBy) is Creature killer:
                    long died = about.DeathTick!.Value;
                    var war = _sim.Diplomacy.Ledger.History.LastOrDefault(w => w.Involves(killer.SettlementId) && w.Involves(home) && w.StartedTick <= died && (!w.IsOver || w.EndedTick >= died));
                    yield return $"{killer.Name} had killed {about.Name}{Ago(died)}{(war == null ? "" : $", in the war {Began(war)}")}.";
                    yield return Together(c, about);
                    if (killer.DeathTick is long fell) yield return $"{killer.Name} {Fate(killer)} {(fell - died < _sim.Clock.TicksPerDay ? "on the same day" : fell - died < _sim.Clock.TicksPerDay * 4 ? "a few days later" : Ago(fell).Trim())}, so {c.Name} blamed {place} instead.";
                    else yield return $"{killer.Name} still lived in {place}.";
                    break;
                case AmbitionCause.War:
                case AmbitionCause.Defeat:
                    var fought = _sim.Diplomacy.Ledger.History.LastOrDefault(w => w.Involves(a.VillageId) && w.Involves(home));
                    if (fought == null) break;
                    int lost = fought.AttackerId == home ? fought.AttackerLosses : fought.DefenderLosses;
                    yield return $"The war {Began(fought)} {(a.Cause == AmbitionCause.War ? $"had been going on for {Length(Now - fought.StartedTick)}" : $"had ended{Ago(fought.EndedTick)}")}, and had cost {Village(home)} {(lost == 0 ? "nobody" : lost == 1 ? "one life" : NumberWords.Of(lost) + " lives")}.";
                    break;
                case AmbitionCause.Grievance when _sim.Diplomacy.Ledger.Find(home, a.VillageId) is Relation relation && relation.WorstOf(home) is Grievance worst:
                    var others = relation.GrievancesOf(home).Where(g => g != worst).OrderByDescending(g => g.Weight).Take(2).Select(g => g.Reason).ToList();
                    yield return $"The quarrel had been going on for {Length(Now - worst.Tick)}{(others.Count == 0 ? "" : $", and the two villages had fallen out over {List(others)} as well")}.";
                    break;
                case AmbitionCause.Banished when about != null:
                    var sent = _sim.Families.LooseEnds.All.LastOrDefault(e => e.Kind == Lore.LooseEndKind.Banished && e.Who == c.Id);
                    if (sent != null) yield return $"{place} had sent them away{Ago(sent.Since)}, because {sent.Reason}. {about.Label} led it then.";
                    break;
                case AmbitionCause.Wronged when about != null:
                case AmbitionCause.Dislike when about != null:
                    foreach (var reason in Against(c, about).Take(2))
                    {
                        hasToldOfLeaving |= reason.Contains("had left " + place);
                        yield return reason;
                    }
                    break;
                case AmbitionCause.Power:
                    yield return BecameGreat(c);
                    break;
            }
            if (!hasToldOfLeaving && a.VillageId != home && _sim.Lives.HasLivedIn(c, a.VillageId)) yield return $"{c.Name} had lived in {place} once.";
        }

        private IEnumerable<string> BeforeTheHunt(Creature c, Ambition a, Creature? about)
        {
            var prey = _sim.FindCreature(a.PreyId);
            if (prey == null) yield break;
            if (about != null && a.Cause == AmbitionCause.Bereaved) yield return Together(c, about);
            if (a.Cause == AmbitionCause.Calling && _sim.Ambitions.All.LastOrDefault(x => x != a && x.HolderId == c.Id && x.Kind == AmbitionKind.Slay && x.State == AmbitionState.Achieved) is Ambition earlier && _sim.FindCreature(earlier.PreyId) is Creature first)
                yield return first.KilledBy == c.Id ? $"They had killed {first.Label}{Ago(earlier.EndedTick)}."
                    : $"They had gone after {first.Label} before, {(first.Species.IsSapient ? "who" : "which")} {Fate(first)}{Ago(earlier.EndedTick)}.";
            if (prey.Species.IsSapient)
            {
                // The dead kill for somebody else.
                if (_sim.Ambitions.LastOf(prey) is Ambition dark && dark.Kind == AmbitionKind.ArmyOfTheDead)
                    yield return $"{prey.Name} had wanted {Goal(dark)}{(dark.Toll > 1 ? $", and the dead had killed {NumberWords.Of(dark.Toll)} people" : "")}.";
                yield break;
            }
            var victims = _sim.Dead.Where(d => d.Species.IsSapient && d.KilledBy == prey.Id).OrderByDescending(d => d.DeathTick).ThenBy(d => d.Id).ToList();
            var others = victims.Where(v => v != about).ToList();
            if (others.Count == 0) yield break;
            string names = others.Count <= 3 ? List(others.Select(v => v.FullName).ToList()) : $"{NumberWords.Of(others.Count)} people, {others[0].FullName} among them";
            yield return about?.KilledBy == prey.Id ? $"{prey.Name} had killed {names} before that." : $"{prey.Name} had killed {names}.";
        }

        private IEnumerable<string> BeforeTheSearch(Creature c, Ambition a, Creature? about)
        {
            if (!(_sim.Artifacts.Registry.Get(a.ArtifactId) is Artifact t)) yield break;
            if (!t.IsForgotten && t.History.Count > 0)
            {
                var last = t.History[t.History.Count - 1];
                yield return $"It was last heard of{Ago(last.Tick)}: {last.Text}.";
            }
            if (t.IsMagicKnown && t.Magic.Describe() is var does && does != "") yield return $"People say that it {does}.";
            if (a.Cause == AmbitionCause.Calling && _sim.Ambitions.All.LastOrDefault(x => x != a && x.HolderId == c.Id && x.Kind == AmbitionKind.FindTreasure && x.State == AmbitionState.Achieved) is Ambition earlier && _sim.Artifacts.Registry.Get(earlier.ArtifactId) is Artifact first)
                yield return $"They had found {first.Name}{Ago(earlier.EndedTick)}, and wanted to do it again.";
        }

        /// <summary>One thing often leads to another: what they had wanted before, and had to give up.</summary>
        private string? Failed(Creature c, Ambition a)
        {
            var last = _sim.Ambitions.All.LastOrDefault(x => x != a && x.HolderId == c.Id);
            if (last == null || last.State != AmbitionState.GivenUp || Now - last.EndedTick > 3 * _sim.Clock.TicksPerYear) return null;
            return $"{c.Name} had wanted {Goal(last)}, and had given up on it{Ago(last.EndedTick)}.";
        }

        // ---------------- Who they are ----------------

        /// <summary>What it is in their character that makes someone want this. Null if there is nothing out of the ordinary.</summary>
        private string? Character(Creature c, AmbitionKind kind)
        {
            var p = c.Personality;
            string Brave() => Pick("brave", "is not easily frightened", "is braver than is good for them", "has never been one to run away");
            string Fierce() => Pick("fierce", "never forgets an insult", "loses their temper easily", "is always ready for a fight");
            string Curious() => Pick("curious", "wants to know everything", "has never been able to leave a question alone", "asks more questions than anyone else in the village");
            string Cold() => Pick("cold", "does not care much what happens to other people", "thinks of themselves first", "has never been sorry for anyone");
            string Kind() => Pick("kind", "can't stand by when others are in trouble", "would give their last bread away", "worries about everyone");
            string Loner() => Pick("loner", "would rather be alone", "does not like company", "has few friends, and does not mind");
            (float How, Func<string> Trait)[] traits = kind switch
            {
                AmbitionKind.Lead => new (float, Func<string>)[] { (p.Aggression, () => Pick("proud", "does not like to be told what to do", "always thinks that they know better", "is used to getting their way")), (p.Bravery, Brave), (p.Sociability, () => Pick("social", "is good with people", "knows everyone in the village by name", "is never short of company")), (1f - p.Altruism, Cold) },
                AmbitionKind.GreatWizard => new (float, Func<string>)[] { (p.Curiosity, Curious), (p.Industry, () => Pick("industrious", "works harder than most", "can't sit still", "is up before everyone else")), (p.Aggression, () => Pick("envious", "hates to lose", "can't bear to be second")) },
                AmbitionKind.ArmyOfTheDead => new (float, Func<string>)[] { (1f - p.Altruism, Cold), (p.Aggression, Fierce), (1f - p.Sociability, Loner) },
                AmbitionKind.Slay => new (float, Func<string>)[] { (p.Bravery, Brave), (p.Altruism, Kind), (p.Aggression, Fierce) },
                AmbitionKind.FeedVillage or AmbitionKind.BringHome => new (float, Func<string>)[] { (p.Altruism, Kind), (p.Bravery, Brave) },
                AmbitionKind.MakePeace => new (float, Func<string>)[] { (p.Altruism, Kind), (p.Sociability, () => Pick("talker", "can talk to anyone", "is good at listening", "is friends with everyone in the village")), (p.Bravery, Brave) },
                _ => new (float, Func<string>)[] { (p.Curiosity, Curious), (p.Bravery, Brave), (1f - p.Sociability, Loner) },
            };
            var most = traits.Where(t => t.How > 0.6f).OrderByDescending(t => t.How).Take(2).Select(t => t.Trait()).ToList();
            return most.Count == 0 ? null : $"{c.Name} {string.Join(", and ", most)}.";
        }

        // ---------------- Words ----------------

        /// <summary>The last time that someone led a village which they no longer lead.</summary>
        private Term? LastTerm(int village, Creature c) => _terms.LastOrDefault(t => t.Village == village && t.Leader == c.Id && t.Until >= 0);

        private string Leads(Creature leader, Term term) => $"{leader.Label} had led {Village(term.Village)} for {Length(Now - term.Since)} by then.";
        private string Death(Creature dead) => $"{dead.Name} {Fate(dead)}{Ago(dead.DeathTick!.Value)}.";
        private static string Fate(Creature dead) => dead.CauseOfDeath == "old age" ? "died of old age" : Chronicle.Fate(dead.CauseOfDeath ?? "old age");

        private string BecameGreat(Creature c)
            => _sim.Ambitions.All.LastOrDefault(x => x.HolderId == c.Id && x.Kind == AmbitionKind.GreatWizard && x.State == AmbitionState.Achieved) is Ambition great ? $"They had become the greatest wizard alive{Ago(great.EndedTick)}." : "";

        /// <summary>What two people had together, if they had children.</summary>
        private static string Together(Creature c, Creature lost)
        {
            int children = c.Children.Count(lost.Children.Contains);
            return children == 0 ? "" : $"{c.Name} and {lost.Name} had {(children == 1 ? "a child" : NumberWords.Of(children) + " children")} together.";
        }

        private string Began(War war) => war.WasBetrayal ? $"that began when {Village(war.AttackerId)} betrayed its alliance with {Village(war.DefenderId)}" : $"that {Village(war.AttackerId)} had started over {war.Cause}";

        private IEnumerable<string> Against(Creature c, Creature other) => _sim.Grudges.WhatTheyDid(c, other);

        /// <summary>" three years before", "a season before" and so on, with a space in front.</summary>
        private string Ago(long tick) => Now - tick < _sim.Clock.TicksPerDay ? " that same day" : $" {Length(Now - tick)} before";

        private string Length(long ticks)
        {
            int years = (int)(ticks / _sim.Clock.TicksPerYear), seasons = (int)(ticks * 4 / _sim.Clock.TicksPerYear);
            return years >= 2 ? NumberWords.Of(years) + " years" : years == 1 ? "a year" : seasons >= 2 ? NumberWords.Of(seasons) + " seasons" : seasons == 1 ? "a season" : "a few days";
        }
    }
}
