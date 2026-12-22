using System.Collections.Generic;
using FantasySim.Beliefs;
using FantasySim.Simulation.Creatures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    /// <summary>
    /// The old ways each people brings into the world. Every clan starts with a couple of these; everything after
    /// that is learned, invented, forgotten or argued over.
    /// </summary>
    public static class FoundingCustoms
    {
        private static readonly Custom[] Common =
        {
            Custom.Rite(Rites.HarvestFeast), Custom.Rite(Rites.MidwinterVigil), Custom.Rite(Rites.SpringDance), Custom.Rite(Rites.DayOfTheDead),
            Custom.Virtue(Virtues.Hospitality), Custom.Virtue(Virtues.Thrift), Custom.Virtue(Virtues.Valour),
            Custom.Taboo("rabbit"), Custom.Taboo("deer"), Custom.Taboo("boar"),
        };

        private static readonly Dictionary<string, Custom[]> ByPeople = new Dictionary<string, Custom[]>
        {
            ["human"] = new[] { Custom.Rite(Rites.HarvestFeast), Custom.Virtue(Virtues.Hospitality), Honour(Calling.Cleric), Honour(Calling.Warrior) },
            ["elf"] = new[] { Custom.Taboo("deer"), Honour(Calling.Druid), Honour(Calling.Wizard), Custom.Rite(Rites.SpringDance) },
            ["dwarf"] = new[] { Custom.Virtue(Virtues.Thrift), Custom.Rite(Rites.DayOfTheDead), Honour(Calling.Warrior), Custom.Rite(Rites.MidwinterVigil) },
            ["orc"] = new[] { Custom.Rite(Rites.Trial), Custom.Virtue(Virtues.Valour), Honour(Calling.Warrior) },
            ["halfling"] = new[] { Custom.Rite(Rites.HarvestFeast), Custom.Virtue(Virtues.Hospitality), Custom.Taboo("rabbit") },
            ["goblin"] = new[] { Honour(Calling.Rogue), Honour(Calling.Necromancer), Custom.Rite(Rites.Trial), Custom.Taboo("boar") },
        };

        private static Custom Honour(Calling calling) => Custom.Honour(calling.ToString());

        /// <summary>Teaches a clan its founding customs: two typical of its people and, often, one that is all its own.</summary>
        internal static void Teach(IReadOnlyList<Creature> clan, Rng rng)
        {
            if (clan.Count == 0) return;
            var typical = ByPeople.TryGetValue(clan[0].Species.Root.Id, out var known) ? known : Common;
            var customs = new List<Custom> { rng.Pick(typical), rng.Pick(typical) };
            if (rng.Chance(0.6f)) customs.Add(rng.Pick(Common));
            foreach (var custom in customs)
                foreach (var c in clan)
                    c.Customs.Set(custom, rng.Range(0.5f, 0.9f));
        }
    }
}
