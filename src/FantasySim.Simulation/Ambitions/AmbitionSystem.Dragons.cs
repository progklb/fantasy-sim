using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Ambitions
{
    // Those who go after a dragon. It takes more people than a troll does, from every village that has suffered, and it helps to know where to strike.
    public sealed partial class AmbitionSystem
    {
        private const int MostSlayers = 7, MostRefusals = 8, MostLessons = 3;
        /// <summary>How far people go to join a hunt for a dragon.</summary>
        private const int DragonReach = 60;
        /// <summary>How many meals each of them takes along, and how many hours they wait for each other before the last part of the way.</summary>
        private const float Provisions = 8f;
        private const int LongestMuster = 96;
        /// <summary>How far from the cave they wait.</summary>
        private const int Camp = 5;

        private static bool IsDragon(Creature? c) => c != null && c.Species.Has(Trait.Hoarder);

        /// <summary>A dragon has been here. Whoever is brave enough does not wait until it comes back.</summary>
        private void OnDragon(DragonEvent e)
        {
            if (e.Change != DragonChange.Raided || IsHunted(e.Dragon) || !_rng.Chance(Tuning.Answer)) return;
            var hero = GrownUps(e.Village!).Where(c => IsFree(c) && IsSlayerAtHeart(c) && !HasHadEnoughOf(e.Dragon, c)).OrderByDescending(c => c.Personality.Bravery + c.Personality.Altruism * 0.5f + c.Level * 0.05f).ThenBy(c => c.Id).FirstOrDefault();
            if (hero != null) Adopt(hero, AmbitionKind.Slay, AmbitionCause.Home, village: e.Village!.Id, prey: e.Dragon.Id);
        }

        /// <summary>Whoever has given up on a beast leaves it to others for a few years.</summary>
        private bool HasHadEnoughOf(Creature beast, Creature c) => _all.Any(a => a.HolderId == c.Id && a.PreyId == beast.Id && a.State == AmbitionState.GivenUp && Now - a.EndedTick < 4 * Year);

        private static bool IsSlayerAtHeart(Creature c)
            => c.Personality.Bravery > 0.55f && (c.Personality.Altruism > 0.45f || c.Personality.Aggression > 0.6f) && c.Calling != Calling.Commoner && c.Calling != Calling.None && c.Level >= 2;

        /// <summary>News of a dragon that has burned another village brings out those who are looking for something great to do.</summary>
        private IEnumerable<Wish> WishesToSlay(Creature c, Settlement s)
        {
            if (!_sim.Rumours.IsOn || !IsSlayerAtHeart(c)) yield break;
            foreach (var h in _sim.Rumours.NewsIn(s.Id, RumourKind.Dragon))
                if (h.CameFromElsewhere && _sim.Creatures.Get(h.Rumour.DoneBy) is Creature d && d.IsAlive && !IsHunted(d) && !HasHadEnoughOf(d, c) && IsWithinReach(d.Position, s.Center, DragonReach))
                {
                    yield return new Wish(c, AmbitionKind.Slay, AgainOr(c, AmbitionKind.Slay), c.Personality.Bravery * 1.5f, village: h.Rumour.VillageId, prey: d.Id, news: h);
                    yield break;
                }
        }

        /// <summary>True once they have gone in. Nobody thinks of dinner then.</summary>
        internal bool HasCharged(Ambition a) => a.Step?.HasCharged == true;

        private PlanStep? TowardsTheDragon(Ambition a, Creature c, Creature dragon)
        {
            // Swords break on its scales, but it has lived long enough for somebody to have seen where they do not.
            bool knows = a.Count(PlanStepKind.LearnWeakness, PlanStepState.Done) > 0;
            if (!knows && a.Count(PlanStepKind.LearnWeakness, PlanStepState.Failed) < MostLessons)
            {
                var wise = _sim.Creatures.All.Where(o => o != c && o.IsAlive && o.Species.IsSapient && o.IsAdult(_sim.Clock) && o.SettlementId != 0 && !a.Tried(PlanStepKind.LearnWeakness, o.Id)
                        && IsWithinReach(o.Position, c.Position, o.SettlementId == c.SettlementId ? 20 : 40) && !_sim.Diplomacy.Ledger.AtWar(o.SettlementId, c.SettlementId))
                    .OrderByDescending(o => Lore(o) - o.Position.StepsTo(c.Position) * 0.4f).ThenBy(o => o.Id).FirstOrDefault();
                if (wise != null) return Meet(PlanStepKind.LearnWeakness, wise, 2f, Day * 6);
            }
            float party = (c.CombatPower + a.Supporters.Select(_sim.Creatures.Get).OfType<Creature>().Sum(s => s.CombatPower)) * (knows ? 2f : 1f);
            float odds = party / Math.Max(1f, dragon.CombatPower);
            if (odds < 1f && a.Supporters.Count < MostSlayers && a.Count(PlanStepKind.Rally, PlanStepState.Failed) < MostRefusals)
            {
                var burned = _sim.Dragons.Of(dragon)?.RaidsNow.Select(r => r.VillageId).ToList() ?? new List<int>();
                var companion = _sim.Creatures.All.Where(o => o != c && o.IsAlive && o.Species.IsSapient && o.IsAdult(_sim.Clock) && !o.IsElder(_sim.Clock) && o.Pregnancy == null && o.GangId == 0 && o.HealthFraction > 0.7f
                        && (o.SettlementId != 0 && o.SettlementId == c.SettlementId || burned.Contains(o.SettlementId)) && IsWithinReach(o.Position, c.Position, 45) && !_sim.Diplomacy.Ledger.AtWar(o.SettlementId, c.SettlementId)
                        && o.Personality.Bravery > 0.4f && !a.Tried(PlanStepKind.Rally, o.Id) && c.Relationships.Opinion(o.Id) > -10f && !a.Supporters.Contains(o.Id) && HuntOf(o) == null)
                    .OrderByDescending(o => o.CombatPower * (1f + o.Relationships.Opinion(c.Id) / 100f) * (o.SettlementId == c.SettlementId ? 1f : 0.7f)).ThenBy(o => o.Id).FirstOrDefault();
                if (companion != null) return Meet(PlanStepKind.Rally, companion, 1f, Day * 4);
            }
            if (a.Supporters.Count == 0 && c.Treasure == null && !a.Tried(PlanStepKind.Order) && MakerFor(a, c) is Creature maker) return ToOrder(maker, Ability.Strength);
            return odds >= 0.3f || c.Personality.Bravery > 0.8f ? Meet(PlanStepKind.Hunt, dragon, 1f, Day * 20) : null;
        }

        /// <summary>True for a hunt that needs everyone at the same time. They have food with them, and don't go home for dinner on the way.</summary>
        internal bool IsExpedition(Ambition a) => a.Step?.Kind == PlanStepKind.Hunt && IsDragon(_sim.Creatures.Get(a.PreyId));

        /// <summary>
        /// They make camp near the cave and wait there for everyone. In the morning, when all of them are there, or most of them after a few days, and the dragon is at home, they go in together.
        /// </summary>
        private GridPoint PlaceBeforeTheDragon(Ambition a, PlanStep step, Creature c, Creature hunter, Creature dragon)
        {
            // Whoever is still standing half a day after the last blow goes back to the camp.
            if (step.HasCharged && Now - Math.Max(step.LastBlow, step.ChargeTick) > Day / 2) (step.HasCharged, step.Waited) = (false, 0);
            if (step.HasCharged) return dragon.Position;
            if (c != hunter) return c.Position.StepsTo(hunter.Position) > 2 ? hunter.Position : c.Position;
            var lair = _sim.Dragons.Of(dragon)?.Lair ?? dragon.Position;
            if (c.Position.StepsTo(lair) > Camp) return lair;
            step.Waited++;
            var party = a.Supporters.Select(_sim.Creatures.Get).OfType<Creature>().Where(s => s.IsAlive && s.HealthFraction >= 0.5f && s.CaravanId == 0 && s.WarbandId == 0).ToList();
            int here = party.Count(s => s.Position.StepsTo(c.Position) <= 3);
            bool isMorning = _sim.Clock.Hour >= 7 && _sim.Clock.Hour <= 11;
            if (!isMorning || dragon.Position.StepsTo(lair) > 1 || here < party.Count && (step.Waited < LongestMuster || here * 3 < party.Count * 2)) return c.Position;
            (step.HasCharged, step.ChargeTick) = (true, Now);
            foreach (var s in party)
            {
                s.IsSleeping = false;
                s.Brain?.Interrupt();
            }
            return dragon.Position;
        }

        /// <summary>Everyone who comes along gets something to eat for the way, as far as their village has any.</summary>
        private void Provision(Ambition a)
        {
            foreach (var c in a.Supporters.Prepend(a.HolderId).Select(_sim.Creatures.Get).OfType<Creature>())
                if (_sim.Settlements.Get(c.SettlementId) is Settlement home && c.Inventory.Food < Provisions) c.Inventory.AddFood(_sim.Diplomacy.TakeFood(home, Provisions - c.Inventory.Food));
        }

        /// <summary>Whoever goes to fight a dragon knows what to expect. They only run when they are badly hurt.</summary>
        internal bool StandsFirm(Creature c, Creature threat) => IsOn && IsDragon(threat) && c.HealthFraction >= 0.4f && IsPreyOf(c, threat);
    }
}
