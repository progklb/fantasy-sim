using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Dragons;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Flies where the <see cref="DragonSystem"/> sends it: out to a village, from house to house, and back to its lair.</summary>
    public sealed class DragonBehaviour : CreatureBehaviour
    {
        private Terror? _terror;
        public override string Name => "Terrorise";

        public DragonBehaviour()
        {
            // At home it has all the time in the world. Whoever attacks it over a village has to hurt it before it cares.
            Consider("greed", c => _terror!.Phase == DragonPhase.InLair ? 0.2f : _terror.Phase == DragonPhase.Raiding ? 0.7f : 0.9f, ResponseCurve.Linear);
        }

        protected override bool IsAvailable(CreatureContext c) => (_terror = c.Sim.Dragons.Of(c.Self)) != null && _terror.IsAwake;

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_terror == null || !(c.Sim.Dragons.PlaceFor(c.Self) is { } place)) return ActionStatus.Succeeded;
            c.SetActivity(_terror.Phase switch
            {
                DragonPhase.FlyingOut => "flying to " + c.Sim.Settlements.Get(_terror.TargetId)?.Name,
                DragonPhase.Raiding => "burning " + c.Sim.Settlements.Get(_terror.TargetId)?.Name,
                DragonPhase.FlyingHome => "flying back to its lair",
                _ => "lying on its hoard",
            });
            var r = c.MoveTowards(place, _terror.Phase == DragonPhase.Raiding ? 2 : 0);
            return r == MoveResult.Blocked ? ActionStatus.Failed : ActionStatus.Running;
        }
    }
}
