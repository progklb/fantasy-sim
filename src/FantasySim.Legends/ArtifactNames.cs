using System;
using Groundwork.Foundation;

namespace FantasySim.Legends
{
    /// <summary>Invents names for artifacts, from the deed that made them famous where there was one.</summary>
    public static class ArtifactNames
    {
        private static readonly string[] First =
            { "Ash", "Bramble", "Dusk", "Ember", "Gale", "Grief", "Hearth", "Hollow", "Oath", "Raven", "River", "Salt", "Thorn", "Winter", "Cinder", "Mourn" };
        private static readonly string[] BladeEnd = { "bite", "edge", "fang", "kiss", "tongue", "whisper", "render", "gleam", "thirst" };
        private static readonly string[] SlayerEnd = { "bite", "render", "sorrow", "bane", "splitter", "woe" };
        private static readonly string[] Quality = { "Pale", "Weeping", "Burning", "Silent", "Crooked", "Laughing", "Hollow", "Moonlit", "Red", "Patient", "Sleepless", "Oaken" };

        /// <summary>A name for a weapon proven against some kind of foe, e.g. "Trollsorrow".</summary>
        public static string ForSlayer(string foe, Rng rng, Func<string, bool> taken)
            => Unique(() => Capital(foe) + rng.Pick(SlayerEnd), taken);

        /// <summary>A name for a weapon proven in battle, e.g. "the Woe of Ravenglen".</summary>
        public static string ForBattle(string enemy, Rng rng, Func<string, bool> taken)
            => Unique(() => $"the {rng.Pick(new[] { "Woe", "Sorrow", "Reckoning", "Bane", "Lesson" })} of {enemy}", taken);

        /// <summary>A name for a new-made thing.</summary>
        public static string ForWork(ArtifactKind kind, Rng rng, Func<string, bool> taken)
            => Unique(() => kind <= ArtifactKind.Bow ? rng.Pick(First) + rng.Pick(BladeEnd) : $"the {rng.Pick(Quality)} {kind}", taken);

        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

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
