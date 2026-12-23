using System;
using Groundwork.Foundation;
using Groundwork.Names;

namespace FantasySim.Legends
{
    /// <summary>Invents names for artifacts, from the deed that made them famous where there was one.</summary>
    public static class ArtifactNames
    {
        private static readonly Grammar Names = new Grammar()
            .Add("slayer", "{Foe}{slayerEnd}")
            .Add("battle", "the Woe of {enemy}", "the Sorrow of {enemy}", "the Reckoning of {enemy}", "the Bane of {enemy}", "the Lesson of {enemy}")
            .Add("weapon", "{first}{weaponEnd}")
            .Add("work", "the {quality} {kind}")
            .Add("first", "Ash", "Bramble", "Dusk", "Ember", "Gale", "Grief", "Hearth", "Hollow", "Oath", "Raven", "River", "Salt", "Thorn", "Winter", "Cinder", "Mourn")
            .Add("weaponEnd", "bite", "edge", "fang", "kiss", "tongue", "whisper", "render", "gleam", "thirst")
            .Add("slayerEnd", "bite", "render", "sorrow", "bane", "splitter", "woe")
            .Add("quality", "Pale", "Weeping", "Burning", "Silent", "Crooked", "Laughing", "Hollow", "Moonlit", "Red", "Patient", "Sleepless", "Oaken");

        /// <summary>A name for a weapon proven against some kind of foe, e.g. "Trollsorrow".</summary>
        public static string ForSlayer(string foe, Rng rng, Func<string, bool> taken)
            => Unique(() => Names.Invent(rng, "slayer", ("foe", foe)), taken);

        /// <summary>A name for a weapon proven in battle, e.g. "the Woe of Ravenglen".</summary>
        public static string ForBattle(string enemy, Rng rng, Func<string, bool> taken)
            => Unique(() => Names.Invent(rng, "battle", ("enemy", enemy)), taken);

        /// <summary>A name for a new-made thing.</summary>
        public static string ForWork(ArtifactKind kind, Rng rng, Func<string, bool> taken)
            => Unique(() => Names.Invent(rng, kind <= ArtifactKind.Bow ? "weapon" : "work", ("kind", kind.ToString())), taken);

        private static string Unique(Func<string> invent, Func<string, bool> taken)
        {
            string name = "";
            for (int i = 0; i < 20; i++)
            {
                name = invent();
                if (!taken(name)) return name;
            }
            for (int n = 2; ; n++)
                if (!taken($"{name} {Numeral(n)}")) return $"{name} {Numeral(n)}";
        }

        private static string Numeral(int n) => n == 2 ? "the Second" : n == 3 ? "the Third" : "the " + n + "th";
    }
}
