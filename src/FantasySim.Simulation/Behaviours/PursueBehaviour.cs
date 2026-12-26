using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Ambitions;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Works on the next step of a plan: goes where it takes place, and spends an hour on it. What that brings is up to the <see cref="AmbitionSystem"/>.</summary>
    public sealed class PursueBehaviour : CreatureBehaviour
    {
        /// <summary>How many hours someone follows a neighbour around for a word with them.</summary>
        private const int LongestWait = 14;
        private Ambition? _ambition;
        public override string Name => "Pursue";

        public PursueBehaviour()
        {
            Consider("drive", c => c.Sim.Ambitions.HasCharged(_ambition!) ? 1.1f : c.Sim.Ambitions.IsNearPrey(_ambition!, c.Self) ? 0.9f : c.Sim.Ambitions.IsExpedition(_ambition!) ? 0.8f : AmbitionSystem.IsJourney(_ambition!.Step!.Kind) ? 0.62f : 0.45f + 0.15f * c.Self.Personality.Industry, ResponseCurve.Linear);
            // It can wait until after dinner.
            Consider("wellbeing", c => !c.Sim.Ambitions.HasCharged(_ambition!) && (c.Satisfaction(StandardNeeds.Hunger) < 0.35f || c.Satisfaction(StandardNeeds.Thirst) < 0.35f) ? 0.4f : 1f, ResponseCurve.Linear);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            _ambition = c.Sim.Ambitions.HuntOf(self) ?? c.Sim.Ambitions.Of(self);
            if (_ambition?.Step == null || self.WarbandId != 0 || self.CaravanId != 0 || self.QuestArtifactId != 0 || self.Pregnancy != null && _ambition.Step.Kind == PlanStepKind.Hunt) return false;
            if (self.HealthFraction < 0.5f || self.Status.Has(Creatures.StatusKind.Diseased)) return false;
            bool isJourney = AmbitionSystem.IsJourney(_ambition.Step.Kind);
            if (!isJourney && (!c.Sim.Ambitions.HasTime(_ambition, self) || c.Clock.IsNight)) return false;
            // There is no talking to someone who is asleep, or away.
            if (_ambition.Step.Kind != PlanStepKind.Hunt && c.Sim.Ambitions.With(_ambition.Step) is { } with && (with.IsSleeping || with.WarbandId != 0 || with.CaravanId != 0)) return false;
            return c.Sim.Ambitions.PlaceOf(_ambition.Step) != null;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var step = _ambition?.Step;
            bool isHunt = step?.Kind == PlanStepKind.Hunt;
            if (step == null || !((isHunt ? c.Sim.Ambitions.PlaceOnHunt(_ambition!, c.Self) : c.Sim.Ambitions.PlaceOf(step)) is { } place)) return ActionStatus.Succeeded;
            c.SetActivity(c.Sim.Ambitions.ActivityFor(step));
            if (isHunt && place != c.Sim.Ambitions.PlaceOf(step))
            {
                // Not there yet: the others come first.
                c.MoveTowards(place, 2);
                return ActionStatus.Running;
            }
            var r = c.MoveTowards(place, AmbitionSystem.DistanceFor(step.Kind));
            if (r == MoveResult.Blocked) return ActionStatus.Failed;
            if (r == MoveResult.Moving) return TicksRunning > LongestWait && !AmbitionSystem.IsJourney(step.Kind) ? ActionStatus.Failed : ActionStatus.Running;
            if (c.Sim.Ambitions.HasToWait(c.Self, step)) return ActionStatus.Running;
            bool isCompanion = _ambition!.HolderId != c.Self.Id;
            return (isCompanion ? c.Sim.Ambitions.Strike(_ambition, c.Self) : c.Sim.Ambitions.Work(_ambition, c.Self)) ? ActionStatus.Running : ActionStatus.Succeeded;
        }
    }
}
