using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Puts into words what villages hear about people, and what comes of it. It only looks: it takes no random numbers and changes nothing.
    /// Whoever reads it is told when a village has got it wrong, because the people there don't know.
    /// </summary>
    internal sealed class RumourTeller
    {
        private const int MostShown = 10;

        private readonly Simulation _sim;
        internal RumourTeller(Simulation sim) { _sim = sim; }

        /// <summary>One village after another hears the same thing about a leader. Once is enough for whoever reads it.</summary>
        internal bool IsNews(RumourEvent e) => e.Outcome != RumourOutcome.VillageMistrusted || _sim.Rumours.HaveHeard(e.Heard.Rumour) <= 1;

        internal static int Importance(RumourEvent e)
            => e.Outcome is RumourOutcome.VillageMistrusted or RumourOutcome.Mistrusted && !e.Heard.IsWrong && e.Silent == null ? 2 : 3;

        internal string Tell(RumourEvent e)
        {
            var (p, v, h) = (e.Person, e.Village, e.Heard);
            string deed = "had " + _sim.Rumours.Deed(h.Rumour, teller: e.Teller?.Id ?? EntityId.None), before = e.Also == null ? Before(h.Rumour.Tick) : "";
            if (e.Also != null)
            {
                string also = _sim.Rumours.Deed(e.Also.Rumour, teller: e.Teller?.Id ?? EntityId.None);
                deed += " and " + (e.Also.Rumour.Kind == RumourKind.Theft && h.Rumour.Kind == RumourKind.Theft ? also.Substring("stolen ".Length) : also);
            }
            string text = e.Outcome switch
            {
                RumourOutcome.SentAway => SentAway(e, deed, before),
                RumourOutcome.Spared => Spared(e, deed, before),
                RumourOutcome.LeaderMistrusted => Pick("rumour-leader", $"{News(e)} that {p.Label}, who leads the village, {deed}{before}. People there trust {p.Name} less now.",
                    $"{News(e)} that {p.Label} {deed}{before}. {p.Name} leads the village, and has lost some of its trust."),
                RumourOutcome.TurnedAway => Pick("rumour-door", $"{p.Label} wanted to live in {v.Name}, but the village refused, because people there had heard{From(h)} that {p.Name} {deed}{before}.",
                    $"{v.Name} refused to let {p.Label} live there. {From(h, true)} had told people there that {p.Name} {deed}{before}.",
                    $"{p.Label} asked to live in {v.Name}. People there had heard{From(h)} that {p.Name} {deed}{before}, and said no.") + Onward(e),
                RumourOutcome.Welcomed => Pick("rumour-hero", $"{p.Label} had never lived in {v.Name}, but people there knew the name. They had heard{From(h)} that {p.Name} {deed}{before}, and were glad to have them.",
                    $"When {p.Label} came to live in {v.Name}, everyone wanted to meet them. {From(h, true)} had told people there that {p.Name} {deed}{before}."),
                RumourOutcome.KinLearned => KinLearned(e, before),
                RumourOutcome.VillageMistrusted => Pick("rumour-village", $"{News(e)} that {p.Label}, who leads {e.Theirs!.Name}, {deed}{before}. {v.Name} trusts {e.Theirs.Name} less now.",
                    $"{News(e)} that {p.Label} {deed}{before}. {p.Name} leads {e.Theirs.Name}, and people in {v.Name} are wary of the whole village now."),
                RumourOutcome.PutRight => PutRight(e, deed),
                _ => Pick("rumour-neighbour", $"{News(e)} that {p.Label} {deed}{before}. People there trust {p.Name} less now.",
                    $"{News(e)} that {p.Label} {deed}{before}. Their neighbours think less of {p.Name} for it.",
                    $"{News(e)} that {p.Label}, who lives there, {deed}{before}. That has cost {p.Name} some friends."),
            };
            if (e.Outcome != RumourOutcome.PutRight) text += InTruth(h, p);
            if (e.Silent is Creature s) text += Pick("rumour-silent", $" {s.Label} had known all along, and had said nothing. People in {v.Name} trust {s.Name} less now, too.", $" It came out that {s.Label} had known about it since they came to {v.Name}, and had not told anyone. The neighbours trust {s.Name} less for it.",
                $" {s.Label}{Bond(s, p)} had known, and had not told anyone. The neighbours are angry about that.");
            return text;
        }

        private string KinLearned(RumourEvent e, string before)
        {
            var (p, m) = (e.Person, e.Mourner!);
            var dead = _sim.FindCreature(e.Heard.Rumour.Victim)!;
            string kin = $"{dead.FullName}, their {Kinship.WordFor(dead, m)}", teller = e.Teller == null || e.Teller == m ? "" : $" from {RumourSystem.Plain(e.Teller)}";
            return Pick("rumour-kin", $"{m.Label} learned{teller} that {p.Label} had killed {kin},{before}. {m.Name} will not forgive {p.Name} for it.",
                $"{m.Label} had not known who killed {kin}. Now they have heard{teller} that it was {p.Label}, and they hate {p.Name} for it.");
        }

        private string SentAway(RumourEvent e, string deed, string before)
        {
            var (p, v) = (e.Person, e.Village);
            return Pick("rumour-sent", $"{News(e)} that {p.Label} {deed}{before}. The village told {p.Name} to leave that same day.", $"{News(e)} that {p.Label}, who lives there, {deed}{before}. {p.Name} is not allowed to live there any more.",
                $"{News(e)} that {p.Label} {deed}{before}. {v.Name} has sent {p.Name} away for it.") + (e.Refuge == null ? Pick("rumour-nowhere", $" {p.Name} has nowhere to go.", " No other village would have them.") : $" {p.Name} went to live in {e.Refuge.Name}.");
        }

        private string Spared(RumourEvent e, string deed, string before)
        {
            var (p, v) = (e.Person, e.Village);
            var leader = _sim.Creatures.Get(v.LeaderId);
            if (leader == null) return $"{News(e)} that {p.Label} {deed}{before}.";
            string who = Disposition.IsKin(leader, p) ? $"the {Kinship.WordFor(leader, p)} of {p.Name}" : $"a friend of {p.Name}";
            return $"{News(e)} that {p.Label} {deed}{before}. Many people wanted {p.Name} to leave. {leader.Label}, who leads the village and is {who}, refused to send them away.";
        }

        private string PutRight(RumourEvent e, string deed)
        {
            var (p, v) = (e.Person, e.Village);
            string real = _sim.FindCreature(e.Heard.Rumour.DoneBy)?.Label ?? "someone else", teller = e.Teller == null ? "Someone" : RumourSystem.Plain(e.Teller);
            return Pick("rumour-right", $"{v.Name} had believed that {p.Label} {deed}. {teller} told them that it was {real}.", $"{teller} knew better than the people of {v.Name}: it was {real} who {deed}, and not {p.Label}.")
                + (e.HadToGo ? Pick("rumour-sorry-far", $" The village has sent word to {p.Name} that they are welcome there after all.", $" {v.Name} is sorry for how it treated {p.Name}, and has let them know.")
                    : Pick("rumour-sorry", $" People have been to {p.Name}'s house to say sorry.", $" People there have told {p.Name} that they are sorry."));
        }

        /// <summary>"Mirka Hill, a trader from Mistmoor, told people in Oakreach", to be followed by what they said.</summary>
        private string News(RumourEvent e)
        {
            string v = e.Village.Name;
            if (!(e.Teller is Creature t)) return $"People in {v} heard";
            string from = Place(e.Heard.FromVillage);
            if (t.SettlementId != e.Village.Id) return Pick("rumour-trader", $"{RumourSystem.Plain(t)}, who had come from {Place(t.SettlementId)} to trade, told people in {v}", $"Traders from {Place(t.SettlementId)} came to {v}, and one of them, {RumourSystem.Plain(t)}, told people there");
            return t.MovedTick > 0 && _sim.Clock.Tick - t.MovedTick < _sim.Clock.TicksPerYear / 2
                ? Pick("rumour-newcomer", $"{RumourSystem.Plain(t)}, who came from {from} to live in {v}, told their new neighbours", $"{RumourSystem.Plain(t)} has only just moved from {from} to {v}, and told people there")
                : Pick("rumour-home", $"{RumourSystem.Plain(t)} came home to {v} from {from} with the news", $"{RumourSystem.Plain(t)} had heard in {from}, and told everyone at home in {v},");
        }

        /// <summary>" from Mirka Hill", or "Mirka Hill" at the start of a sentence.</summary>
        private string From(Hearsay h, bool isSubject = false)
        {
            var teller = _sim.FindCreature(h.TellerId);
            return isSubject ? teller == null ? "Somebody" : RumourSystem.Plain(teller) : teller == null ? "" : $" from {RumourSystem.Plain(teller)}";
        }

        private static string Onward(RumourEvent e) => e.Refuge == null ? " They have nowhere to go." : $" They went to {e.Refuge.Name} instead.";

        private string InTruth(Hearsay h, Creature believed)
        {
            if (!h.IsWrong || !(_sim.FindCreature(h.Rumour.DoneBy) is Creature real)) return "";
            return h.Mistake == Mistake.SoundsAlike ? $" {believed.Name} never did. It was {real.Label}, and somebody had mixed up the names."
                : $" {believed.Name} never did. It was {real.Label}, and somebody had mixed up the two.";
        }

        private static string Bond(Creature silent, Creature about) => Disposition.IsKin(silent, about) ? $", the {Kinship.WordFor(silent, about)} of {about.Name}," : "";

        /// <summary>What the people of a village have heard, for its page. The latest first.</summary>
        internal IReadOnlyList<string> HeardIn(Settlement village)
            => _sim.Rumours.KnownIn(village.Id).Where(h => (h.CameFromElsewhere || h.Rumour.Kind == RumourKind.Dragon) && _sim.Rumours.IsNews(h)).OrderByDescending(h => h.HeardTick).ThenByDescending(h => h.Rumour.Id).Select(h =>
            {
                var who = _sim.FindCreature(h.Believed); var teller = _sim.FindCreature(h.TellerId);
                string source = !h.CameFromElsewhere ? "" : $" Heard from {(teller == null ? "someone" : RumourSystem.Plain(teller))} in year {h.HeardTick / _sim.Clock.TicksPerYear + 1}.";
                if (!h.Rumour.IsDeed) return Upper(Situation(h.Rumour, who)) + "." + source;
                if (who == null) return "";
                string wrong = h.IsWrong && _sim.FindCreature(h.Rumour.DoneBy) is Creature real ? $" That is not true: it was {real.FullName}." : "";
                return $"{who.FullName} {_sim.Rumours.Deed(h.Rumour, simple: true)}{Before(h.Rumour.Tick).Replace(" before", " ago")}.{source}{wrong}";
            }).Where(t => t != "").Take(MostShown).ToList();

        /// <summary>What is going on somewhere else, without the full stop.</summary>
        private string Situation(Rumour r, Creature? who) => r.Kind switch
        {
            RumourKind.Famine => $"people in {Place(r.VillageId)} had next to nothing to eat{Before(r.Tick).Replace(" before", " ago")}",
            RumourKind.War => $"{Place(r.OtherVillageId)} is at war with {Place(r.VillageId)}",
            RumourKind.Dragon => $"the dragon {who?.Name} came to {Place(r.VillageId)}{Before(r.Tick).Replace(" before", " ago")}, and is still alive",
            _ => $"{who?.FullName ?? "someone"} has left {Place(r.VillageId)}, and has no home",
        };

        private static string Upper(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        private string Place(int village) => _sim.Settlements.Find(village)?.Name ?? "far away";

        private string Before(long tick)
        {
            long seasons = (_sim.Clock.Tick - tick) * 4 / _sim.Clock.TicksPerYear, years = seasons / 4;
            return years >= 2 ? $" {NumberWords.Of((int)years)} years before" : years == 1 ? " a year before" : seasons >= 2 ? $" {NumberWords.Of((int)seasons)} seasons before" : seasons == 1 ? " a season before" : " not long before";
        }

        private string Pick(string key, params string[] ways) => _sim.Phrases.Pick(key, ways);
    }
}
