using System;
using FantasySim.Beliefs;
using Groundwork.Foundation;
using Groundwork.Names;

namespace FantasySim.Simulation.Social
{
    /// <summary>Names for cults, built from whatever sign inspired them.</summary>
    internal static class CultNames
    {
        /// <summary>What people look to when the gods have been silent.</summary>
        internal static readonly string[] OldSymbols =
            { "the First Fire", "the Deep Water", "the Old Hills", "the Long Night", "the Green Mother", "the Silent Sky", "the White Hart" };

        private static readonly Grammar Cults = new Grammar()
            .Add("worship", "the Children of {symbol}", "the Keepers of {symbol}", "the Order of {symbol}", "the Witnesses of {symbol}", "the Lanterns of {symbol}")
            .Add("defiance", "the Oath Against {symbol}", "the Breakers of {symbol}", "Those Who Remember {symbol}", "the Deniers of {symbol}", "the Unbowed of {symbol}");

        internal static string Invent(Stance stance, string symbol, Rng rng, Func<string, bool> taken)
        {
            string name = "";
            for (int i = 0; i < 12; i++)
            {
                name = Cults.Invent(rng, stance == Stance.Worship ? "worship" : "defiance", ("symbol", symbol));
                if (!taken(name)) return name;
            }
            return name + " Renewed";
        }
    }
}
