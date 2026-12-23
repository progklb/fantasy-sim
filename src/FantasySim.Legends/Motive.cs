using System.Collections.Generic;

namespace FantasySim.Legends
{
    /// <summary>Why someone did a thing, or why people say they did.</summary>
    public enum Motive { Unknown, Kindness, Duty, Love, Curiosity, Revenge, Hunger, Glory, Survival, Wager, Reward }

    public static class Motives
    {
        /// <summary>The reasons a teller might make up.</summary>
        internal static readonly IReadOnlyList<Motive> All = new[]
        {
            Motive.Kindness, Motive.Duty, Motive.Love, Motive.Curiosity, Motive.Revenge, Motive.Hunger, Motive.Glory, Motive.Survival, Motive.Wager, Motive.Reward,
        };

        /// <summary>How the reason is told when nothing more is known about it.</summary>
        public static string Describe(this Motive m) => m switch
        {
            Motive.Kindness => "and asked for nothing in return",
            Motive.Duty => "to protect the helpless",
            Motive.Love => "for love",
            Motive.Curiosity => "just to see if it could be done",
            Motive.Revenge => "out of revenge",
            Motive.Hunger => "to fill an empty belly",
            Motive.Glory => "for the glory of it",
            Motive.Survival => "to save their own skin",
            Motive.Wager => "for a wager",
            Motive.Reward => "for a reward",
            _ => "",
        };

        /// <summary>How well it reflects on someone, from 2 (selfless) to -2 (greedy).</summary>
        public static int Honour(this Motive m) => m switch
        {
            Motive.Kindness => 2, Motive.Duty => 2, Motive.Love => 1,
            Motive.Survival => -1, Motive.Wager => -1, Motive.Reward => -2,
            _ => 0,
        };
    }
}
