using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Travel to where a famous lost thing is said to lie. If a beast guards it, that is what the sword is for.</summary>
    public sealed class QuestBehaviour : CreatureBehaviour
    {
        public override string Name => "Quest";

        public QuestBehaviour()
        {
            // Quests wait for a full stomach and a night's rest.
            Consider("wanderlust", c => 0.55f + 0.2f * c.Self.Personality.Curiosity, ResponseCurve.Linear);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (self.QuestArtifactId == 0) return false;
            var a = c.Sim.Artifacts.Registry.Get(self.QuestArtifactId);
            bool hopeless = a == null || c.Now > self.QuestUntil || self.WarbandId != 0;
            if (!hopeless)
            {
                int village = c.Sim.Artifacts.VillageOf(a!);
                bool inHands = village != 0;
                hopeless = inHands != self.QuestIsHeist || village != 0 && village == self.SettlementId;
            }
            if (hopeless) { self.QuestArtifactId = 0; self.QuestIsHeist = false; }
            return !hopeless && self.HealthFraction > 0.5f;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var a = c.Sim.Artifacts.Registry.Get(c.Self.QuestArtifactId);
            if (a == null) return ActionStatus.Succeeded;
            c.SetActivity((c.Self.QuestIsHeist ? "plotting to steal " : "searching for ") + a.Name);
            var r = c.MoveTowards(c.Sim.Artifacts.PositionOf(a), 1);
            if (r == MoveResult.Blocked) { c.Self.QuestArtifactId = 0; return ActionStatus.Failed; }
            // Nobody walks up to a dragon and asks for it.
            if (r == MoveResult.Arrived && c.Sim.Creatures.Get(a.HolderId) is Creature d && c.Sim.Dragons.Of(d) != null) c.Sim.Dragons.Sneak(c.Self, a, d);
            else if (r == MoveResult.Arrived && c.Self.QuestIsHeist) c.Sim.Artifacts.AttemptHeist(c.Self, a);
            return r == MoveResult.Arrived ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }
}
