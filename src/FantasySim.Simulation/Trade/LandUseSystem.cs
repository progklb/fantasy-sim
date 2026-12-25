using System.Collections.Generic;
using FantasySim.Economy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Trade
{
    /// <summary>
    /// Remembers which village has lately been living from which land. Villages quarrel over what they share, with or without trade.
    /// </summary>
    public sealed class LandUseSystem : WorldSystem
    {
        /// <summary>Who has lately been living from which land.</summary>
        public Commons Commons { get; } = new Commons();

        internal LandUseSystem(Simulation sim) : base(sim)
        {
            Listen<SettlementAbandonedEvent>(e => Commons.Remove(e.Settlement.Id));
        }

        /// <summary>Records that someone made use of a place for their village.</summary>
        internal void Use(Creature c, string use, GridPoint place, float amount = 1f)
        {
            if (c.SettlementId != 0 && c.Species.IsSapient) Commons.Visit(c.SettlementId, use, place, amount);
        }

        /// <summary>How hard this spot is being used, by everyone together.</summary>
        internal float Pressure(string use, GridPoint place) => Commons.Pressure(use, place);

        internal override void DailyUpdate() => Commons.Fade(0.06f);
    }
}
