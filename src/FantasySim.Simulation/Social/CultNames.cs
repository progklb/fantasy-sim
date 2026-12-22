using System;
using FantasySim.Beliefs;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    /// <summary>Names for cults, built from whatever sign inspired them.</summary>
    internal static class CultNames
    {
        /// <summary>What people look to when the gods have been silent.</summary>
        internal static readonly string[] OldSymbols =
            { "the First Fire", "the Deep Water", "the Old Hills", "the Long Night", "the Green Mother", "the Silent Sky", "the White Hart" };

        private static readonly string[] Worship = { "the Children of {0}", "the Keepers of {0}", "the Order of {0}", "the Witnesses of {0}", "the Lanterns of {0}" };
        private static readonly string[] Defiance = { "the Oath Against {0}", "the Breakers of {0}", "Those Who Remember {0}", "the Deniers of {0}", "the Unbowed of {0}" };

        internal static string Invent(Stance stance, string symbol, Rng rng, Func<string, bool> taken)
        {
            var patterns = stance == Stance.Worship ? Worship : Defiance;
            string name = "";
            for (int i = 0; i < 12; i++)
            {
                name = string.Format(rng.Pick(patterns), symbol);
                if (!taken(name)) return name;
            }
            return name + " Renewed";
        }
    }
}
