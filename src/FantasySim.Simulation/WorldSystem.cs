using System;
using Groundwork.Events;

namespace FantasySim.Simulation
{
    /// <summary>
    /// One part of the world with a will of its own. <see cref="Simulation"/> keeps a list of them and gives each its turn. A system
    /// that is switched off is still there to be asked, but it hears nothing, gets no turns and starts nothing.
    /// </summary>
    public abstract class WorldSystem
    {
        private protected readonly Simulation _sim;

        /// <summary>False if <see cref="SimulationConfig.Systems"/> leaves this one out, or something it needs.</summary>
        public bool IsOn { get; }

        /// <param name="kind">Which switch turns it off. None for a system that the world can't do without.</param>
        private protected WorldSystem(Simulation sim, WorldSystems kind = WorldSystems.None)
        {
            _sim = sim;
            IsOn = sim.Systems.Includes(kind);
        }

        /// <summary>Listens to what happens, unless this system is switched off. Only call it from a constructor, so that a loaded world listens too.</summary>
        private protected void Listen<T>(Action<T> handler) where T : class
        {
            if (IsOn) _sim.Events.Subscribe(handler);
        }

        /// <summary>Called every hour while the system is on.</summary>
        internal virtual void HourlyUpdate() { }

        /// <summary>Called every midnight while the system is on.</summary>
        internal virtual void DailyUpdate() { }
    }
}
