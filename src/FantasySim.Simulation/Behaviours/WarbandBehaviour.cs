using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>
    /// March with one's warband: gather at home, keep close to the captain on the road, press into the enemy village
    /// and come home again. The fighting itself is left to <see cref="AttackBehaviour"/>.
    /// </summary>
    public sealed class WarbandBehaviour : CreatureBehaviour
    {
        private Warband? _band;
        public override string Name => "March";

        public WarbandBehaviour()
        {
            // During the raid the urge to fight takes over; hunger, thirst and exhaustion always can.
            Consider("duty", c => _band!.Phase == WarbandPhase.Raiding ? 0.3f : _band.Phase == WarbandPhase.Returning ? 0.6f : 0.75f, ResponseCurve.Linear);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            _band = c.Sim.War.BandOf(c.Self);
            return _band != null;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var band = c.Sim.War.BandOf(c.Self);
            var home = band == null ? null : c.Sim.Settlements.Get(band.VillageId);
            if (band == null || home == null) return ActionStatus.Succeeded;
            var target = c.Sim.Settlements.Get(band.TargetId);

            if (band.Phase == WarbandPhase.Mustering || target == null)
            {
                c.SetActivity("mustering for war");
                return Go(c, home.Center, 3);
            }
            if (band.Phase == WarbandPhase.Returning)
            {
                c.SetActivity(band.Loot > 0f ? "carrying plunder home" : "marching home from war");
                return Go(c, home.Center, 4);
            }

            var captain = c.Sim.Creatures.Get(band.CaptainId);
            if (band.Phase == WarbandPhase.Marching)
            {
                if (captain == c.Self && Stragglers(c, band) > band.Members.Count * 0.4f)
                {
                    c.SetActivity("waiting for the warband");
                    return ActionStatus.Running;
                }
                c.SetActivity("marching on " + target.Name);
                if (captain != null && captain != c.Self && captain.Position.StepsTo(c.Self.Position) > 3) return Go(c, captain.Position, 2);
                // The rank and file hold back rather than run ahead of their captain.
                if (captain != null && captain != c.Self && c.Self.Position.StepsTo(target.Center) < captain.Position.StepsTo(target.Center)) return ActionStatus.Running;
                return Go(c, target.Center, 3);
            }

            c.SetActivity("raiding " + target.Name);
            return Go(c, target.Center, 2);
        }

        private static int Stragglers(CreatureContext c, Warband band)
        {
            int n = 0;
            foreach (var id in band.Members)
            {
                var m = c.Sim.Creatures.Get(id);
                if (m != null && m.Position.StepsTo(c.Self.Position) > 7) n++;
            }
            return n;
        }

        private static ActionStatus Go(CreatureContext c, GridPoint to, int near)
            => c.MoveTowards(to, near) == MoveResult.Blocked ? ActionStatus.Failed : ActionStatus.Running;
    }
}
