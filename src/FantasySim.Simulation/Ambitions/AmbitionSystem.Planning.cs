using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Ambitions
{
    // What someone does next. Each ambition has its own way of asking what is still in the way.
    public sealed partial class AmbitionSystem
    {
        private const int GreatCasting = 9, GreatMind = 16, GreatEffort = 4;
        private const int MostHunts = 3, MostMarches = 2, MostGraves = 12, MostQuestions = 6, MostCompanions = 3;
        /// <summary>How long a maker rests after a work that somebody ordered.</summary>
        private const int YearsBetweenWorks = 2;

        /// <summary>Once a day: is it over, has a step taken too long, and what comes next?</summary>
        private void Review(Ambition a)
        {
            var c = _sim.Creatures.Get(a.HolderId);
            if (c == null || !c.IsAlive) return; // told of when they died
            if (a.Kind == AmbitionKind.MakePeace) KeepPromises(a);
            else if (a.Kind != AmbitionKind.ArmyOfTheDead) foreach (var id in a.Supporters.ToList())
                if (!(_sim.Creatures.Get(id) is Creature s) || !s.IsAlive || a.Kind == AmbitionKind.Lead && s.SettlementId != a.VillageId || s.Relationships.Opinion(c.Id) < -5f) a.Desert(id);

            if (a.Kind == AmbitionKind.MakePeace) Settle(a, c);
            if (HasWon(a, c)) { Achieve(a, c); return; }
            if (IsOvertaken(a)) { End(a, c, AmbitionState.Overtaken); return; }
            if (Now - a.Since > Tuning.Patience * (long)Year || IsHopeless(a, c)) { End(a, c, AmbitionState.GivenUp); return; }
            if (a.Step is PlanStep step)
            {
                var with = With(step);
                bool isGone = !step.With.IsNone && step.Kind != PlanStepKind.BindDead && (with == null || !with.IsAlive);
                if (Now > step.Until || isGone) Finish(a, c, step, step.Kind == PlanStepKind.March && a.Toll >= EnoughRevenge);
            }
            // They have done their part, and it only takes a day or two for the warriors to come home.
            if (a.State == AmbitionState.Pursued && a.Step == null && !(a.Kind == AmbitionKind.MakePeace && BothAgree(a))) PlanNext(a, c);
        }

        /// <summary>Chooses the next step, or gives up if there is nothing left to try.</summary>
        private void PlanNext(Ambition a, Creature c)
        {
            var next = a.Kind switch
            {
                AmbitionKind.Lead => TowardsLeading(a, c),
                AmbitionKind.GreatWizard => TowardsMastery(a, c),
                AmbitionKind.ArmyOfTheDead => TowardsAnArmy(a, c),
                AmbitionKind.Slay => TowardsTheKill(a, c),
                AmbitionKind.FeedVillage => TowardsFullLarders(a, c),
                AmbitionKind.MakePeace => TowardsPeace(a, c),
                AmbitionKind.BringHome => TowardsHome(a, c),
                _ => TowardsTheTreasure(a, c),
            };
            if (next == null) End(a, c, AmbitionState.GivenUp);
            else
            {
                a.Begin(next);
                if (IsExpedition(a)) Provision(a);
                if (next.Kind == PlanStepKind.Hunt) Report(a, c, next, With(next));
            }
        }

        private bool HasWon(Ambition a, Creature c) => a.Kind switch
        {
            AmbitionKind.Lead => _sim.Settlements.Get(a.VillageId)?.LeaderId == c.Id,
            AmbitionKind.GreatWizard => c.Learned(Ability.Intelligence) + (c.Treasure?.Lends == Ability.Intelligence ? c.Treasure.Lending : 0) >= GreatEffort
                && c.Abilities.Intelligence >= GreatMind && c.CastingBonus >= GreatCasting && Wizards(c).All(w => w.CastingBonus < c.CastingBonus),
            AmbitionKind.FindTreasure => c.Treasure?.Id == a.ArtifactId,
            AmbitionKind.FeedVillage => a.Given >= a.Promised,
            AmbitionKind.MakePeace => a.HasMadePeace,
            AmbitionKind.BringHome => IsHome(a),
            AmbitionKind.ArmyOfTheDead => a.Toll >= EnoughRevenge && _sim.Settlements.Get(a.VillageId) == null,
            _ => false,
        };

        private bool IsOvertaken(Ambition a)
        {
            if (a.Kind == AmbitionKind.Slay) return _sim.Creatures.Get(a.PreyId)?.IsAlive != true;
            if (a.Kind == AmbitionKind.MakePeace) return IsSettled(a);
            if (a.Kind == AmbitionKind.BringHome) return !(_sim.Creatures.Get(a.PersonId) is Creature gone) || !gone.IsAlive || gone.SettlementId != 0 && !a.Tried(PlanStepKind.LeadHome) && a.Count(PlanStepKind.Seek, PlanStepState.Done) == 0;
            if (a.Kind != AmbitionKind.FindTreasure) return false;
            var t = _sim.Artifacts.Registry.Get(a.ArtifactId);
            return t == null || t.State != ArtifactState.Lost && t.State != ArtifactState.Buried;
        }

        /// <summary>Things have changed so much that there is no point any more.</summary>
        private bool IsHopeless(Ambition a, Creature c)
        {
            if (c.Obsession >= 1f || c.GangId != 0 || c.IsElder(_sim.Clock) && a.Kind == AmbitionKind.Slay) return true;
            if (a.Kind == AmbitionKind.Lead) return c.SettlementId != a.VillageId;
            if (a.Kind == AmbitionKind.ArmyOfTheDead || a.Kind == AmbitionKind.FeedVillage || a.Kind == AmbitionKind.BringHome) return _sim.Settlements.Get(a.VillageId) == null;
            if (a.Kind == AmbitionKind.MakePeace) return _sim.Settlements.Get(a.VillageId) == null || _sim.Settlements.Get(a.OtherVillageId) == null;
            return false;
        }

        // ---------------- To lead a village ----------------

        private PlanStep? TowardsLeading(Ambition a, Creature c)
        {
            var village = _sim.Settlements.Get(a.VillageId);
            var leader = village == null ? null : _sim.Creatures.Get(village.LeaderId);
            if (village == null || leader == null) return null;
            int lost = a.Count(PlanStepKind.Challenge, PlanStepState.Failed);
            bool isRuthless = c.Personality.Aggression - c.Personality.Altruism > 0.15f && c.Personality.Bravery > 0.4f;
            if (lost > 0 && isRuthless && !a.Tried(PlanStepKind.Duel)) return Meet(PlanStepKind.Duel, leader, 1f);
            if (lost >= 2) return null;

            float gap = _sim.Settlements.StandingOf(village, leader).Total - _sim.Settlements.StandingOf(village, c).Total;
            if (gap < 0f) return Go(PlanStepKind.Challenge, village.Center, 1f);

            // Nobody listens to someone who mumbles.
            if (c.OwnAbilities.Charisma < 12 && c.Learned(Ability.Charisma) == 0 && !a.Tried(PlanStepKind.Study)) return Practise(a, c, Ability.Charisma);
            if (c.Treasure == null && !a.Tried(PlanStepKind.Order) && gap > 6f && MakerFor(a, c) is Creature maker) return ToOrder(maker, Ability.Charisma);

            var neighbour = GrownUps(village).Where(o => o != c && o != leader && o.Id != leader.PartnerId && !a.Tried(PlanStepKind.WinOver, o.Id) && Of(o)?.Kind != AmbitionKind.Lead)
                .OrderByDescending(o => o.Relationships.Opinion(c.Id) - o.Relationships.Opinion(leader.Id) * 0.5f).ThenBy(o => o.Id).FirstOrDefault();
            if (neighbour != null) return Meet(PlanStepKind.WinOver, neighbour, 2f);
            if (lost == 0 && gap < 5f) return Go(PlanStepKind.Challenge, village.Center, 1f);
            return isRuthless && !a.Tried(PlanStepKind.Duel) ? Meet(PlanStepKind.Duel, leader, 1f) : null;
        }

        // ---------------- To be the greatest wizard ----------------

        private PlanStep? TowardsMastery(Ambition a, Creature c)
        {
            const Ability mind = Ability.Intelligence;
            if (c.Learned(mind) < Tuning.MostLearned || c.Skills.Rank(Skill.Arcana) < 8)
            {
                bool canLearn = c.Learned(mind) < Tuning.MostLearned;
                if (canLearn && TeacherFor(a, c, mind) is Creature teacher && (c.Personality.Sociability > 0.4f || a.Tried(PlanStepKind.Study))) return ToLearn(c, teacher, mind);
                if (c.Treasure == null && !a.Tried(PlanStepKind.Order) && a.Tried(PlanStepKind.Study) && MakerFor(a, c) is Creature maker) return ToOrder(maker, mind);
                return Practise(a, c, mind);
            }
            // There are other ways to become powerful.
            if (c.Personality.Altruism < 0.5f && !a.Tried(PlanStepKind.ForbiddenArts)) return ToTheDarkSide(c);
            // Those who cannot become better can still see to it that nobody else is.
            var rival = Wizards(c).Where(w => w.CastingBonus >= c.CastingBonus && !Disposition.IsKin(c, w) && IsWithinReach(w.Position, c.Position, Reach)).OrderByDescending(w => w.CastingBonus).ThenBy(w => w.Id).FirstOrDefault();
            return rival != null && c.Personality.Altruism < 0.45f && !a.Tried(PlanStepKind.Duel) ? Meet(PlanStepKind.Duel, rival, 1f, Day * 15) : null;
        }

        // ---------------- To raise an army ----------------

        private PlanStep? TowardsAnArmy(Ambition a, Creature c)
        {
            if (c.Calling != Calling.Necromancer) return ToTheDarkSide(c);
            if (!a.Tried(PlanStepKind.Withdraw))
            {
                // Somewhere nobody comes. A cave, if there is one.
                var lonely = Enumerable.Range(0, 12).Select(_ => _sim.World.Map.RandomWalkable(_rng, t => IsWithinReach(t.Position, c.Position, 45) && _sim.Settlements.All.All(s => s.Center.StepsTo(t.Position) >= 14)))
                    .OfType<Tile>().OrderByDescending(t => t.IsCave).ThenBy(t => t.Position.StepsTo(c.Position)).FirstOrDefault();
                return lonely == null ? null : Go(PlanStepKind.Withdraw, lonely.Position, 1f);
            }
            if (a.Supporters.Count >= Tuning.ArmySize) return _sim.Settlements.Get(a.VillageId) is Settlement target ? Go(PlanStepKind.March, target.Center, 30f, Day * 20) : null;
            if (a.Count(PlanStepKind.March, PlanStepState.Failed) >= MostMarches || a.Count(PlanStepKind.BindDead, PlanStepState.Failed) >= MostGraves) return null;
            var grave = GraveFor(a, c);
            return grave == null ? null : Go(PlanStepKind.BindDead, grave.Position, 3f, Day * 10, grave.Id);
        }

        internal bool HasThralls(Creature c) => _sim.Creatures.All.Any(o => o.IsUndead && o.IsAlive && o.LeaderId == c.Id);

        /// <summary>The closest grave that nobody has opened yet.</summary>
        private Creature? GraveFor(Ambition a, Creature c)
            => _sim.Dead.Where(d => d.Species.IsSapient && !d.IsUndead && !_raised.Contains(d.Id) && !a.Tried(PlanStepKind.BindDead, d.Id) && d.DeathTick!.Value - d.BirthTick >= d.Species.MaturityYears * Year && Now - d.DeathTick.Value < 8 * Year
                    && IsWithinReach(d.Position, c.Position, Reach))
                .OrderBy(d => d.Position.StepsTo(c.Position)).ThenBy(d => d.Id).FirstOrDefault();

        // ---------------- To slay something ----------------

        private PlanStep? TowardsTheKill(Ambition a, Creature c)
        {
            var prey = _sim.Creatures.Get(a.PreyId);
            if (prey == null || a.Count(PlanStepKind.Hunt, PlanStepState.Failed) >= MostHunts || !IsWithinReach(prey.Position, c.Position, 100)) return null;
            if (IsDragon(prey)) return TowardsTheDragon(a, c, prey);
            // The brave leave earlier than they should.
            float party = c.CombatPower + a.Supporters.Select(_sim.Creatures.Get).OfType<Creature>().Sum(s => s.CombatPower);
            float odds = party / Math.Max(1f, prey.CombatPower), enough = 2f - 0.7f * c.Personality.Bravery + 0.5f * a.Count(PlanStepKind.Hunt, PlanStepState.Failed);
            if (odds >= enough) return Meet(PlanStepKind.Hunt, prey, 1f, Day * 12);
            // Nobody has to do this alone.
            var companion = a.Supporters.Count >= MostCompanions || a.Count(PlanStepKind.Rally, PlanStepState.Failed) >= 3 ? null
                : _sim.Creatures.All.Where(o => o != c && o != prey && o.IsAlive && o.Species.IsSapient && o.IsAdult(_sim.Clock) && !o.IsElder(_sim.Clock) && o.SettlementId != 0 && o.SettlementId == c.SettlementId && o.Pregnancy == null
                        && o.Personality.Bravery > 0.4f && !a.Tried(PlanStepKind.Rally, o.Id) && c.Relationships.Opinion(o.Id) > -10f && !a.Supporters.Contains(o.Id) && HuntOf(o) == null)
                    .OrderByDescending(o => o.CombatPower * (1f + o.Relationships.Opinion(c.Id) / 100f)).ThenBy(o => o.Id).FirstOrDefault();
            if (companion != null) return Meet(PlanStepKind.Rally, companion, 1f, Day * 6);
            var ability = c.Calling == Calling.Ranger || c.Calling == Calling.Rogue ? Ability.Dexterity : Ability.Strength;
            if (c.Treasure == null && !a.Tried(PlanStepKind.Order) && MakerFor(a, c) is Creature maker) return ToOrder(maker, ability);
            if (c.Learned(ability) < Tuning.MostLearned / 2) return TeacherFor(a, c, ability) is Creature teacher ? ToLearn(c, teacher, ability) : Practise(a, c, ability);
            // It will not get any better than this. Only the bravest go when there is hardly any hope.
            return odds >= 0.35f || c.Personality.Bravery > 0.8f ? Meet(PlanStepKind.Hunt, prey, 1f, Day * 12) : null;
        }

        // ---------------- To find a treasure ----------------

        private PlanStep? TowardsTheTreasure(Ambition a, Creature c)
        {
            var treasure = _sim.Artifacts.Registry.Get(a.ArtifactId);
            if (treasure == null) return null;
            // What people remember is not always right, so a search can end where there is nothing.
            if (a.Count(PlanStepKind.AskAround, PlanStepState.Done) > a.Count(PlanStepKind.Search, PlanStepState.Failed)) return Go(PlanStepKind.Search, treasure.RestingPlace, 4f, Day * 25);
            if (a.Count(PlanStepKind.AskAround, PlanStepState.Failed) >= MostQuestions) return null;
            // The old, the learned and those who sing about it.
            var wise = _sim.Creatures.All.Where(o => o != c && o.IsAlive && o.Species.IsSapient && o.IsAdult(_sim.Clock) && o.SettlementId != 0 && !a.Tried(PlanStepKind.AskAround, o.Id)
                    && IsWithinReach(o.Position, c.Position, o.SettlementId == c.SettlementId ? 20 : 45) && !_sim.Diplomacy.Ledger.AtWar(o.SettlementId, c.SettlementId))
                .OrderByDescending(o => Lore(o) - o.Position.StepsTo(c.Position) * 0.4f).ThenBy(o => o.Id).FirstOrDefault();
            return wise == null ? null : Meet(PlanStepKind.AskAround, wise, 2f, Day * 15);
        }

        /// <summary>How likely someone is to know old stories.</summary>
        private float Lore(Creature o) => o.AgeYears(_sim.Clock) * 0.2f + o.Abilities.Modifier(Ability.Wisdom) * 2f + (o.Calling == Calling.Bard || o.Calling == Calling.Wizard ? 8f : 0f);

        private PlanStep ToTheDarkSide(Creature c) => new PlanStep(PlanStepKind.ForbiddenArts, Now, Now + 40 * Day) { Place = StudyOf(c), Needed = 25f / Tuning.Learning };

        // ---------------- Getting better ----------------

        private PlanStep Practise(Ambition a, Creature c, Ability ability)
            => new PlanStep(PlanStepKind.Study, Now, Now + 60 * Day) { Ability = ability, Place = StudyOf(c), Needed = 30f * (1f + 0.5f * c.Learned(ability)) / Tuning.Learning };

        private PlanStep ToLearn(Creature c, Creature teacher, Ability ability)
            => new PlanStep(PlanStepKind.Learn, Now, Now + 45 * Day) { Ability = ability, With = teacher.Id, Needed = 18f * (1f + 0.5f * c.Learned(ability)) / Tuning.Learning };

        private PlanStep ToOrder(Creature maker, Ability ability) => new PlanStep(PlanStepKind.Order, Now, Now + 45 * Day) { Ability = ability, With = maker.Id, Needed = 28f };

        private PlanStep Meet(PlanStepKind kind, Creature with, float hours, int within = 0) => new PlanStep(kind, Now, Now + (within > 0 ? within : Day * 10)) { With = with.Id, Needed = hours };

        private PlanStep Go(PlanStepKind kind, GridPoint place, float hours, int within = 0, EntityId about = default)
            => new PlanStep(kind, Now, Now + (within > 0 ? within : Day * 12)) { Place = place, Needed = hours, With = about };

        /// <summary>Where someone can work in peace: their tower, their home, or where they are.</summary>
        private GridPoint StudyOf(Creature c)
            => _sim.World.Structures.All.FirstOrDefault(s => s.Kind == StructureKind.WizardTower && s.IsComplete && s.OwnerId == c.Id)?.Position
               ?? _sim.World.Structures.Get(c.HomeId)?.Position ?? c.Position;

        /// <summary>Someone who is better at it, close enough, and not an enemy.</summary>
        private Creature? TeacherFor(Ambition a, Creature c, Ability ability)
            => _sim.Creatures.All.Where(o => o != c && o.IsAlive && o.Species.IsSapient && o.IsAdult(_sim.Clock) && o.SettlementId != 0 && !a.Tried(PlanStepKind.Learn, o.Id)
                    && o.OwnAbilities[ability] >= c.OwnAbilities[ability] + 2 && (ability == Ability.Intelligence ? CallingInfo.IsCaster(o.Calling) && o.CastingBonus > c.CastingBonus : o.Level > c.Level)
                    && IsWithinReach(o.Position, c.Position, o.SettlementId == c.SettlementId ? 20 : 30) && !_sim.Diplomacy.Ledger.AtWar(o.SettlementId, c.SettlementId) && c.Relationships.Opinion(o.Id) > -30f)
                .OrderByDescending(o => o.OwnAbilities[ability] + o.Level * 0.5f - o.Position.StepsTo(c.Position) * 0.2f).ThenBy(o => o.Id).FirstOrDefault();

        /// <summary>The best pair of hands nearby. Not every village has anyone who could make something that lasts.</summary>
        private Creature? MakerFor(Ambition a, Creature c)
            => !_sim.Artifacts.IsOn ? null : _sim.Creatures.All.Where(o => o != c && o.IsAlive && o.Species.IsSapient && o.IsAdult(_sim.Clock) && o.SettlementId != 0
                    && o.Skills.Bonus(Skill.Building, o.Abilities) >= 4 && !(_lastWork.TryGetValue(o.Id, out long made) && Now - made < YearsBetweenWorks * Year)
                    && IsWithinReach(o.Position, c.Position, o.SettlementId == c.SettlementId ? 20 : 30) && c.Relationships.Opinion(o.Id) > -20f)
                .OrderByDescending(o => o.Skills.Bonus(Skill.Building, o.Abilities) - o.Position.StepsTo(c.Position) * 0.15f).ThenBy(o => o.Id).FirstOrDefault();
    }
}
