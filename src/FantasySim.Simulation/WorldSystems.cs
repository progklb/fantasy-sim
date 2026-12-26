using System;
using System.Collections.Generic;
using System.Linq;

namespace FantasySim.Simulation
{
    /// <summary>
    /// Every part of the world that it can do without. Choose which take part with <see cref="SimulationConfig.Systems"/> when you
    /// create a world. Villages, needs, life and death are not here, because everything else stands on them.
    /// </summary>
    [Flags]
    public enum WorldSystems
    {
        None = 0,
        [About("Customs, taboos and feasts, and how they spread.")]
        Culture = 1 << 0,
        [About("Prayer, cults and shrines. Without it nobody minds what the gods do.")]
        Religion = 1 << 1,
        [About("Grudges, alliances and tribute between villages.")]
        Diplomacy = 1 << 2,
        [About("Wars, warbands and battles. Needs diplomacy.")]
        War = 1 << 3,
        [About("Work, markets, caravans and roads.")]
        Trade = 1 << 4,
        [About("Robbers on the trade routes. Needs trade.")]
        Bandits = 1 << 5,
        [About("Treasures with a name, and those who want them.")]
        Artifacts = 1 << 6,
        [About("Magic in some of the treasures, and what it does to people. Needs artifacts.")]
        Enchantments = 1 << 7,
        [About("Spells. Without them wizards and healers have only their hands.")]
        Spells = 1 << 8,
        [About("Tales about great deeds, which grow in the telling.")]
        Tales = 1 << 9,
        [About("Peoples and beasts that change with the land they live on.")]
        Evolution = 1 << 10,
        [About("Outbreaks of disease in crowded villages.")]
        Plagues = 1 << 11,
        [About("Newcomers from beyond the map when a kind is dying out.")]
        Migration = 1 << 12,
        [About("What happens in families: births, marriages, affairs and deaths.")]
        FamilyStories = 1 << 13,
        [About("What wars do to the people in them. Needs war.")]
        WarStories = 1 << 14,
        [About("Leaders, hunger, feasts, quarrels and banishments in a village.")]
        VillageStories = 1 << 15,
        [About("What a few people want from life, and their plans to get it. Without it nobody trains or schemes.")]
        Ambitions = 1 << 16,
        [About("What villages hear about people elsewhere, from traders, settlers and newcomers. Without it nobody is known beyond where they live.")]
        Rumours = 1 << 17,

        [About("Dragons that wake up, burn villages and are hunted for it. Without it they never wake.")]
        Dragons = 1 << 18,

        /// <summary>The three that tell stories.</summary>
        Stories = FamilyStories | WarStories | VillageStories,
        All = (1 << 19) - 1,
    }

    /// <summary>What goes with what.</summary>
    public static class WorldSystemsInfo
    {
        private static readonly (WorldSystems System, WorldSystems Needs)[] Dependencies =
        {
            (WorldSystems.War, WorldSystems.Diplomacy),
            (WorldSystems.WarStories, WorldSystems.War),
            (WorldSystems.Bandits, WorldSystems.Trade),
            (WorldSystems.Enchantments, WorldSystems.Artifacts),
        };

        /// <summary>Each system by itself, in the order in which they are listed.</summary>
        public static IReadOnlyList<WorldSystems> Each { get; } =
            Enum.GetValues(typeof(WorldSystems)).Cast<WorldSystems>().Where(s => s != WorldSystems.None && (s & (s - 1)) == 0).ToArray();

        public static bool Includes(this WorldSystems systems, WorldSystems wanted) => (systems & wanted) == wanted;

        /// <summary>These systems, except those that can't work because something they need is missing.</summary>
        public static WorldSystems ThatCanWork(this WorldSystems systems)
        {
            // The list goes from the ground up, so one pass is enough.
            foreach (var (system, needs) in Dependencies)
                if (!systems.Includes(needs)) systems &= ~system;
            return systems;
        }
    }
}
