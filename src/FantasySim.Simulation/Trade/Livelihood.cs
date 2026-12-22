using System.Collections.Generic;
using FantasySim.Economy;
using FantasySim.Stats;

namespace FantasySim.Simulation.Trade
{
    /// <summary>The kinds of work people do for their village rather than for themselves.</summary>
    public enum Livelihood { Fishing, Woodcutting, Mining, Smithing, HerbGathering, Trapping }

    /// <summary>What each kind of work yields and how it uses the land.</summary>
    public sealed class LivelihoodInfo
    {
        public Livelihood Kind { get; }
        public Good Product { get; }
        /// <summary>How the land it needs is recorded in the <see cref="Commons"/>.</summary>
        public string Use { get; }
        public string Activity { get; }
        /// <summary>Units an ordinary worker brings in per hour from good land.</summary>
        public float Yield { get; }
        public Ability Ability { get; }

        private LivelihoodInfo(Livelihood kind, Good product, string use, string activity, float yield, Ability ability)
        {
            Kind = kind; Product = product; Use = use; Activity = activity; Yield = yield; Ability = ability;
        }

        public static readonly IReadOnlyList<LivelihoodInfo> All = new[]
        {
            new LivelihoodInfo(Livelihood.Fishing, StandardGoods.Food, LandUse.Fishing, "fishing", 0.8f, Ability.Dexterity),
            new LivelihoodInfo(Livelihood.Woodcutting, StandardGoods.Timber, LandUse.Timber, "felling trees", 1.2f, Ability.Strength),
            new LivelihoodInfo(Livelihood.Mining, StandardGoods.Ore, LandUse.Mining, "mining ore", 0.7f, Ability.Strength),
            new LivelihoodInfo(Livelihood.Smithing, StandardGoods.Tools, "", "forging tools", 0.25f, Ability.Intelligence),
            new LivelihoodInfo(Livelihood.HerbGathering, StandardGoods.Herbs, LandUse.Herbs, "gathering herbs", 0.5f, Ability.Wisdom),
            new LivelihoodInfo(Livelihood.Trapping, StandardGoods.Furs, LandUse.Hunting, "tending traps", 0.4f, Ability.Dexterity),
        };

        public static LivelihoodInfo Of(Livelihood kind) => All[(int)kind];
    }

    /// <summary>The ways a village lives from the land around it, and so the things neighbours can fall out over.</summary>
    public static class LandUse
    {
        public const string Water = "water", Fishing = "fishing", Forage = "forage", Hunting = "hunting", Timber = "timber",
            Mining = "mining", Herbs = "herbs";

        /// <summary>How a contested place is spoken of, e.g. "the fishing waters".</summary>
        public static string PlaceName(string use)
        {
            switch (use)
            {
                case Water: return "the watering place";
                case Fishing: return "the fishing waters";
                case Forage: return "the gathering grounds";
                case Hunting: return "the hunting grounds";
                case Timber: return "the woods";
                case Mining: return "the iron vein";
                case Herbs: return "the herb groves";
                default: return "the land";
            }
        }

        /// <summary>Completes "where both villages ...".</summary>
        public static string Verb(string use)
        {
            switch (use)
            {
                case Water: return "draw their water";
                case Fishing: return "fish";
                case Forage: return "gather their food";
                case Hunting: return "hunt and trap";
                case Timber: return "fell their timber";
                case Mining: return "dig for ore";
                case Herbs: return "pick their herbs";
                default: return "live";
            }
        }

        /// <summary>How much people care about sharing it. Water is shared more readily than ore.</summary>
        public static float Worth(string use)
        {
            switch (use)
            {
                case Water: return 0.15f;
                case Forage: return 0.7f;
                case Timber: return 0.8f;
                case Herbs: return 1f;
                case Mining: return 0.8f;
                default: return 1.2f;
            }
        }
    }
}
