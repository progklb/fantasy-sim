using FantasySim.Simulation.Social;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Travel to the village one has decided to join. Building a home follows on arrival.</summary>
    public sealed class JoinVillageBehaviour : CreatureBehaviour
    {
        private Settlement? _village;
        public override string Name => "JoinVillage";

        public JoinVillageBehaviour()
        {
            Consider("wellbeing", c => 0.4f + 0.6f * c.Self.Needs.Wellbeing, ResponseCurve.Linear);
            Weight = 0.7f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            _village = c.IsAdult && c.Home == null ? c.Sim.Settlements.Get(c.Self.SettlementId) : null;
            return _village != null && _village.Center.StepsTo(c.Self.Position) > SettlementSystem.Radius;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_village == null || _village.IsAbandoned) return ActionStatus.Failed;
            c.SetActivity("travelling to " + _village.Name);
            var r = c.MoveTowards(_village.Center, 4);
            if (r == MoveResult.Blocked) c.Self.SettlementId = 0;
            return r == MoveResult.Arrived ? ActionStatus.Succeeded : Moving(r);
        }
    }
}
