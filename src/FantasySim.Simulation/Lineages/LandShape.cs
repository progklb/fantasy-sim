using System;
using System.Collections.Generic;
using FantasySim.Evolution;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Species;
using FantasySim.Stats;

namespace FantasySim.Simulation.Lineages
{
    /// <summary>
    /// One thing that can make a people or a kind of beast different from its ancestors: the cold, the deep places, war and
    /// so on. It says which genes are pulled where, and what a kind born of it is called and can do.
    /// </summary>
    public sealed class LandShape
    {
        public string Id => Adaptation.Id;
        public Adaptation Adaptation { get; }
        /// <summary>First words for a name, best first: "Frost" makes Frost Elves.</summary>
        public IReadOnlyList<string> Names { get; }
        public IReadOnlyList<string> BeastNames { get; }
        /// <summary>Completes "they have lived so long ...".</summary>
        public string Life { get; }
        /// <summary>What they look like, e.g. "pale, broad and thick-blooded".</summary>
        public string Look { get; }
        /// <summary>Where beasts of this kind live, or null if only peoples are shaped this way.</summary>
        public string? Haunt { get; }
        private readonly Action<SpeciesDefinition> _gifts;

        private LandShape(Adaptation adaptation, string names, string? beastNames, string life, string look, string? haunt, Action<SpeciesDefinition> gifts)
        {
            Adaptation = adaptation; Names = names.Split(' '); BeastNames = (beastNames ?? names).Split(' ');
            Life = life; Look = look; Haunt = haunt; _gifts = gifts;
        }

        /// <summary>Gives a new kind what sets it apart, on top of the genes its members already carry.</summary>
        internal void Endow(SpeciesDefinition kind) => _gifts(kind);

        public static readonly LandShape Cold = new LandShape(
            new Adaptation("cold", (GeneKeys.ColdResistance, 0.4f), (GeneKeys.Constitution, 0.2f), (GeneKeys.Sociability, 0.15f)),
            "Frost Snow Winter Ice", null, "in the cold", "pale, broad and thick-blooded", "in the cold lands", k =>
            {
                Adjust(k, con: 2, dex: -1);
                k.ComfortMin -= 7f;
                Skill(k, "furs", 1.3f);
            });

        public static readonly LandShape Deep = new LandShape(
            new Adaptation("deep", (GeneKeys.Strength, 0.2f), (GeneKeys.Constitution, 0.15f), (GeneKeys.Industry, 0.2f), (GeneKeys.Charisma, -0.2f), (GeneKeys.Curiosity, -0.15f)),
            "Cave Deep Stone Hollow", "Rock Hill Crag Stone", "among the caves and hills", "grey, squat and at home in the dark", "in the high hills", k =>
            {
                Adjust(k, str: 1, con: 1, cha: -1);
                k.Traits |= Trait.Darkvision;
                k.NaturalArmor += 1;
                Skill(k, "ore", 1.4f); Skill(k, "tools", 1.15f);
            });

        public static readonly LandShape Shore = new LandShape(
            new Adaptation("shore", (GeneKeys.Dexterity, 0.25f), (GeneKeys.Curiosity, 0.25f), (GeneKeys.Wisdom, 0.1f)),
            "River Tide Lake Shore", null, "by the water", "sleek, long-limbed and web-fingered", null, k =>
            {
                Adjust(k, dex: 1, wis: 1, str: -1);
                k.Traits |= Trait.Swimmer;
                Skill(k, "food", 1.3f);
            });

        public static readonly LandShape Wood = new LandShape(
            new Adaptation("wood", (GeneKeys.Dexterity, 0.2f), (GeneKeys.Wisdom, 0.25f), (GeneKeys.Sociability, -0.15f)),
            "Wood Moss Thorn Shade", "Forest Moss Thorn Shade", "under the trees", "lean, quiet and brown as bark", "deep in the forests", k =>
            {
                Adjust(k, wis: 1, dex: 1, cha: -1);
                Skill(k, "timber", 1.3f); Skill(k, "herbs", 1.2f); Skill(k, "furs", 1.2f);
            });

        public static readonly LandShape Marsh = new LandShape(
            new Adaptation("marsh", (GeneKeys.Constitution, 0.3f), (GeneKeys.Dexterity, 0.1f), (GeneKeys.Charisma, -0.15f)),
            "Marsh Bog Fen Reed", null, "in the marshes", "clammy, sallow and never ill", "in the marshes", k =>
            {
                Adjust(k, con: 1, dex: 1, cha: -1);
                k.Traits |= Trait.Hardy;
                Skill(k, "herbs", 1.3f);
            });

        public static readonly LandShape Open = new LandShape(
            new Adaptation("open", (GeneKeys.Sociability, 0.2f), (GeneKeys.Bravery, 0.2f), (GeneKeys.Constitution, 0.1f), (GeneKeys.Fertility, 0.15f)),
            "Plains Sun Wind Grass", null, "on the open plains", "tall, sun-browned and long-legged", "on the open plains", k =>
            {
                Adjust(k, cha: 1, con: 1, @int: -1);
                k.Speed += 0.5f;
                Skill(k, "food", 1.15f);
            });

        public static readonly LandShape Ley = new LandShape(
            new Adaptation("ley", (GeneKeys.Magic, 0.25f), (GeneKeys.Intelligence, 0.2f), (GeneKeys.Wisdom, 0.15f), (GeneKeys.Longevity, 0.3f), (GeneKeys.Strength, -0.15f)),
            "Moon Star Dusk Dream", null, "where the ley lines cross", "slight and strange, with eyes that shine at night", "where the ley lines cross", k =>
            {
                Adjust(k, @int: 1, wis: 1, con: -1);
                k.MagicAffinity = Math.Min(0.6f, k.MagicAffinity + 0.2f);
                k.LifespanYears *= 1.25f;
                Skill(k, "herbs", 1.2f);
            });

        public static readonly LandShape War = new LandShape(
            new Adaptation("war", (GeneKeys.Aggression, 0.25f), (GeneKeys.Bravery, 0.3f), (GeneKeys.Strength, 0.25f), (GeneKeys.Altruism, -0.15f)),
            "Blood Iron Red Scar", null, "with war", "hard-faced, heavy-boned and quick to anger", null, k =>
            {
                Adjust(k, str: 2, wis: -1);
                k.BaseHitPoints += 2;
            });

        public static readonly LandShape Hunger = new LandShape(
            new Adaptation("hunger", (GeneKeys.Industry, 0.2f), (GeneKeys.Dexterity, 0.2f), (GeneKeys.Altruism, -0.15f), (GeneKeys.Strength, -0.15f)),
            "Lean Dust Ash Bone", null, "with hunger", "small, wiry and content with very little", null, k =>
            {
                Adjust(k, dex: 1, wis: 1, str: -1);
                k.Metabolism *= 0.8f;
            });

        public static readonly IReadOnlyList<LandShape> All = new[] { Cold, Deep, Shore, Wood, Marsh, Open, Ley, War, Hunger };

        public static LandShape Of(string id)
        {
            foreach (var s in All) if (s.Id == id) return s;
            throw new ArgumentException("Unknown shape: " + id);
        }

        private static void Adjust(SpeciesDefinition k, int str = 0, int dex = 0, int con = 0, int @int = 0, int wis = 0, int cha = 0)
        {
            var a = k.AbilityBase.ToArray();
            int[] change = { str, dex, con, @int, wis, cha };
            for (int i = 0; i < a.Length; i++) a[i] += change[i];
            k.AbilityBase = AbilityScores.FromArray(a).Clamp(1, 30);
        }

        private static void Skill(SpeciesDefinition k, string good, float factor)
        {
            if (k.IsSapient) k.Aptitudes[good] = Math.Min(2f, k.AptitudeFor(good) * factor);
        }

        public override string ToString() => Id;
    }
}
