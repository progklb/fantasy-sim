using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    /// <summary>Works out who a line of history is about. The event names the people it knows of; everyone else is found by name in the text.</summary>
    internal static class Casting
    {
        public static List<ChronicleRole> Read(Simulation sim, long tick, string text, IEnumerable<ChronicleRole> known)
        {
            var cast = new List<ChronicleRole>();
            var people = new List<Creature>();
            void Add(ChronicleRole role)
            {
                if (role.Who.IsNone || cast.Any(r => r.Who == role.Who)) return;
                var c = sim.FindCreature(role.Who);
                cast.Add(role.Telling != null && c != null && IsNamedIn(text, FullName(c)) ? new ChronicleRole(role.Who) : role); // the text already says what they did
                if (c != null && c.Species.IsSapient) people.Add(c);
            }
            foreach (var role in known) Add(role);

            foreach (var namesakes in sim.Creatures.All.Concat(sim.Dead).Where(c => c.Species.IsSapient && c.BirthTick <= tick && IsNamedIn(text, FullName(c))).GroupBy(FullName).ToList())
            {
                // Children can have the name of someone the family lost. Most lines are about the living one.
                if (people.Any(p => FullName(p) == namesakes.Key)) continue;
                Add(new ChronicleRole(namesakes.OrderByDescending(c => c.DeathTick == null || c.DeathTick >= tick).ThenByDescending(c => c.DeathTick ?? long.MaxValue).First().Id));
            }

            // "Balak, their son, asked Gimin Oakforge": family is often mentioned by first name only.
            foreach (var c in people.ToList())
                foreach (var kin in sim.LivingKin(c).Concat(sim.LostKin(c)))
                    if (kin.BirthTick <= tick && people.All(p => p.Name != kin.Name) && IsNamedIn(text, kin.Name)) Add(new ChronicleRole(kin.Id));
            return cast;
        }

        private static string FullName(Creature c) => string.IsNullOrEmpty(c.FamilyName) ? c.Name : c.Name + " " + c.FamilyName;

        /// <summary>True if the text names this person, with or without their family name.</summary>
        internal static bool IsMentioned(string text, Creature c) => IsNamedIn(text, FullName(c)) || IsNamedIn(text, c.Name);

        /// <summary>True if the name is there as a whole, and not as the first half of somebody else's.</summary>
        internal static bool IsNamedIn(string text, string name)
        {
            bool isFirstNameOnly = name.IndexOf(' ') < 0;
            for (int i = text.IndexOf(name, StringComparison.Ordinal); i >= 0; i = text.IndexOf(name, i + 1, StringComparison.Ordinal))
            {
                int end = i + name.Length;
                bool isWhole = (i == 0 || !char.IsLetter(text[i - 1])) && (end == text.Length || !char.IsLetter(text[end]));
                if (isWhole && !(isFirstNameOnly && end + 1 < text.Length && text[end] == ' ' && char.IsUpper(text[end + 1]))) return true;
            }
            return false;
        }
    }
}
