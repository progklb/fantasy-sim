using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Rumours
{
    /// <summary>What a village does with what it has heard.</summary>
    public sealed partial class RumourSystem
    {
        /// <summary>News has come in about someone. The worst of it comes first.</summary>
        private void React(IReadOnlyList<Hearsay> all, Creature about, Creature teller, Settlement village)
        {
            var h = all[0];
            float weight = all.Sum(Weight);
            foreach (var killing in all.Where(x => x.Rumour.Kind == RumourKind.Killing))
                if (TellKin(killing, about, village) is Creature mourner)
                    _sim.Events.Publish(new RumourEvent(Now, RumourOutcome.KinLearned, village, about, killing, teller) { Mourner = mourner });
            // Whoever leads a village speaks for it.
            if (_sim.Settlements.Get(about.SettlementId) is Settlement led && led != village && led.LeaderId == about.Id && _sim.Diplomacy.IsOn && _sim.Diplomacy.InContact(village, led))
            {
                _sim.Diplomacy.Ledger.Between(village.Id, led.Id).AdjustTrust(20f * weight);
                if (weight <= -Enough) _sim.Events.Publish(new RumourEvent(Now, RumourOutcome.VillageMistrusted, village, about, h, teller) { Theirs = led });
            }
            if (about.SettlementId != village.Id || !h.Rumour.IsBad) return;

            var neighbours = Neighbours(village, about).ToList();
            foreach (var o in neighbours) o.Relationships.Adjust(about.Id, 35f * weight * (0.5f + o.Personality.Altruism), Now, hurt: Hurt.Rumour, about: new EntityId(h.Rumour.Id));
            var leader = _sim.Creatures.Get(village.LeaderId);
            bool isTooMuch = -ReputationOf(about.Id, village.Id) >= Patience(village);
            var silent = BreakSilence(h, about, village);

            RumourOutcome outcome;
            if (leader == about) outcome = RumourOutcome.LeaderMistrusted;
            else if (!isTooMuch || leader == null || leader.PartnerId == about.Id) outcome = RumourOutcome.Mistrusted;
            else outcome = Disposition.IsKin(leader, about) || leader.Relationships.Opinion(about.Id) >= Friend * 0.75f ? RumourOutcome.Spared : RumourOutcome.SentAway;

            var e = new RumourEvent(Now, outcome, village, about, h, teller) { Silent = silent, Also = all.Skip(1).FirstOrDefault(x => x.Rumour.IsBad && x.IsWrong == h.IsWrong) };
            if (outcome == RumourOutcome.Spared) foreach (var o in neighbours) if (o != leader) o.Relationships.Adjust(leader!.Id, -8f, Now);
            if (outcome == RumourOutcome.SentAway) e.Refuge = SendAway(about, leader!, village, h);
            _sim.Events.Publish(e);
        }

        /// <summary>The family of someone who was killed far away learns who did it, and will not forget it. Returns the closest of those who had not known.</summary>
        private Creature? TellKin(Hearsay h, Creature killer, Settlement village)
        {
            var dead = _sim.FindCreature(h.Rumour.Victim);
            if (dead == null) return null;
            Creature? closest = null;
            foreach (var o in _sim.Creatures.All.ToList())
            {
                if (o.SettlementId != village.Id || !o.IsAlive || o.IsUndead || o == killer || o.IsInfant(_sim.Clock) || !Disposition.IsKin(o, dead)) continue;
                if (o.Relationships.Get(killer.Id) is Relationship bond && bond.Worst == Hurt.Killing && bond.HurtAbout == dead.Id) continue;
                o.Relationships.Adjust(killer.Id, -60f, Now, hurt: Hurt.Killing, about: dead.Id);
                if (o.IsAdult(_sim.Clock) && (closest == null || o.Relationships.Opinion(dead.Id) > closest.Relationships.Opinion(dead.Id))) closest = o;
            }
            return closest;
        }

        private Settlement? SendAway(Creature c, Creature leader, Settlement village, Hearsay h)
        {
            _turnedAway.Add((village.Id, c.Id));
            if (_sim.Influence.Banish(c, leader, village, "they had " + Deed(h.Rumour), out var refuge)) return refuge;
            refuge = _sim.Settlements.RefugeFor(c, village);
            if (refuge != null) _sim.Settlements.Resettle(c, refuge); else _sim.Settlements.CastOut(c);
            return refuge;
        }

        /// <summary>Whoever had known about it and still lives there has some explaining to do.</summary>
        private Creature? BreakSilence(Hearsay h, Creature about, Settlement village)
        {
            var kept = _silences.Where(s => s.RumourId == h.Rumour.Id && s.VillageId == village.Id).ToList();
            foreach (var s in kept) _silences.Remove(s);
            if (h.IsWrong) return null;
            var silent = kept.Select(s => _sim.Creatures.Get(s.Who)).OfType<Creature>().FirstOrDefault(c => c.IsAlive && c != about && c.SettlementId == village.Id);
            if (silent != null) foreach (var o in Neighbours(village, silent)) if (o != about) o.Relationships.Adjust(silent.Id, -15f, Now);
            return silent;
        }

        /// <summary>Someone looks for a new home, and has chosen this one because a better one would not have them.</summary>
        internal void OnTurnedAway(Creature c, Settlement village, Settlement? instead)
        {
            if (!IsOn || !_turnedAway.Add((village.Id, c.Id))) return;
            var worst = KnownIn(village.Id).Where(h => h.Believed == c.Id && h.Rumour.IsBad).OrderBy(Weight).ThenBy(h => h.Rumour.Id).FirstOrDefault();
            if (worst == null) return;
            if (_sim.Creatures.Get(village.LeaderId) is Creature leader) c.Relationships.Adjust(leader.Id, -25f, Now);
            _sim.Events.Publish(new RumourEvent(Now, RumourOutcome.TurnedAway, village, c, worst) { Refuge = instead });
        }

        /// <summary>Someone brings the right name. The people here have been wrong about somebody.</summary>
        private void PutRight(Hearsay known, Hearsay told, Creature teller, Settlement village)
        {
            var wronged = _sim.Creatures.Get(known.Believed);
            (known.Believed, known.Mistake, known.TellerId, known.FromVillage, known.HeardTick, known.TimesTold) = (told.Believed, Mistake.None, teller.Id, told.VillageId, Now, told.TimesTold + 1);
            if (wronged != null && wronged.IsAlive)
            {
                bool hadToGo = _turnedAway.Remove((village.Id, wronged.Id));
                bool lives = wronged.SettlementId == village.Id;
                if (hadToGo || lives)
                {
                    foreach (var o in Neighbours(village, wronged)) o.Relationships.Adjust(wronged.Id, 25f, Now);
                    if (_sim.Creatures.Get(village.LeaderId) is Creature leader && leader != wronged) wronged.Relationships.Adjust(leader.Id, 20f, Now);
                    _sim.Influence.Pardon(wronged, village);
                    _sim.Events.Publish(new RumourEvent(Now, RumourOutcome.PutRight, village, wronged, known, teller) { HadToGo = hadToGo && !lives });
                }
            }
            if (_sim.Creatures.Get(known.Believed) is Creature about) React(new[] { known }, about, teller, village);
        }

        /// <summary>Their name without the title they have earned.</summary>
        internal static string Plain(Creature? c) => c == null ? "someone" : c.Epithet == null ? c.FullName : c.FullName.Substring(0, c.FullName.Length - c.Epithet.Length - 1);

        /// <summary>What was done, to follow "they had": "killed Noba Grubfoot". Or the name of whoever did it, if <paramref name="simple"/> is true.</summary>
        internal string Deed(Rumour r, bool simple = false, EntityId teller = default)
        {
            string place = _sim.Settlements.Find(r.VillageId)?.Name ?? "a village";
            var victim = _sim.FindCreature(r.Victim);
            return r.Kind switch
            {
                RumourKind.ArmyOfTheDead => $"led the dead against {place}",
                RumourKind.Killing => $"killed {Plain(victim)}" + (victim == null || r.WasFromThere ? $" of {place}" : $" near {place}"),
                RumourKind.Theft => $"{(simple ? "stole" : "stolen")} {_sim.Artifacts.Registry.Get(r.ArtifactId)?.Name ?? "a treasure"} from {(victim != null && victim.Id == teller ? "them" : Plain(victim))}",
                RumourKind.Robbery => $"robbed a caravan from {place}",
                RumourKind.Betrayal => $"{(simple ? "broke an oath and went" : "broken an oath and gone")} to war against {place}",
                RumourKind.Beast => $"killed {victim?.Label ?? "a beast"}",
                RumourKind.Peace => $"made peace between {place} and {_sim.Settlements.Find(r.OtherVillageId)?.Name ?? "another village"}",
                _ => $"brought food to {place} when it was starving",
            };
        }
    }
}
