using System;
using System.Collections.Generic;
using FantasySim.Stats;
using FantasySim.World.Map;
using Groundwork.Dice;

namespace FantasySim.Simulation.Species
{
    public enum Diet
    {
        /// <summary>Eats grass and plants.</summary>
        Grazer,
        /// <summary>Eats plants but not grass.</summary>
        Herbivore,
        Omnivore,
        Carnivore,
        /// <summary>Needs no food at all (undead).</summary>
        None
    }

    public enum CreatureSize { Tiny, Small, Medium, Large, Huge }

    public enum SocialStyle
    {
        Solitary,
        /// <summary>Loose groups of prey animals that flee together.</summary>
        Herd,
        /// <summary>Hunting packs that follow a leader.</summary>
        Pack,
        /// <summary>Sapient communities with relationships, homes and settlements.</summary>
        Community
    }

    /// <summary>Special abilities a species may have. Flags so a species can combine several.</summary>
    [Flags]
    public enum Trait
    {
        None = 0,
        Flying = 1 << 0,
        Darkvision = 1 << 1,
        Nocturnal = 1 << 2,
        Regeneration = 1 << 3,
        FireBreath = 1 << 4,
        Hibernates = 1 << 5,
        /// <summary>Turns to stone (takes damage) in direct sunlight.</summary>
        SunlightWeakness = 1 << 6,
        /// <summary>Aura that slowly heals nearby creatures.</summary>
        HealingAura = 1 << 7,
        Undead = 1 << 8,
        /// <summary>Hoards gold and guards a lair.</summary>
        Hoarder = 1 << 9,
        Swimmer = 1 << 10,
        /// <summary>Immune to disease.</summary>
        Hardy = 1 << 11,
        Burrower = 1 << 12,
    }

    /// <summary>
    /// Data describing a species or race. Everything that differs between an elf, a wolf and a dragon lives here,
    /// so new creatures can be added without touching behaviour code.
    /// </summary>
    public sealed class SpeciesDefinition
    {
        /// <summary>No people counts as grown before this age, so nobody works, fights, marries or has children younger than this.</summary>
        public const float AdultAge = 18f;

        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Plural { get; set; } = "";
        /// <summary>The kind it split off from, or null for the first kinds.</summary>
        public SpeciesDefinition? Parent { get; private set; }
        /// <summary>The first of its line: a frost goblin's root is the goblin.</summary>
        public SpeciesDefinition Root => Parent == null ? this : Parent.Root;
        /// <summary>Single character hint for text renderers.</summary>
        public char Symbol { get; set; } = '?';

        public bool IsSapient { get; set; }
        public Diet Diet { get; set; } = Diet.Omnivore;
        public CreatureSize Size { get; set; } = CreatureSize.Medium;
        public SocialStyle Social { get; set; } = SocialStyle.Solitary;
        public Trait Traits { get; set; }

        /// <summary>Average ability scores for the species (before individual genetics).</summary>
        public AbilityScores AbilityBase { get; set; } = AbilityScores.Average;
        /// <summary>Range of genetic variation on each ability (sapients ≈ 16, beasts ≈ 6).</summary>
        public int AbilitySpread { get; set; } = 6;

        public int BaseHitPoints { get; set; } = 8;
        public int HitDieSides { get; set; } = 8;
        public int NaturalArmor { get; set; }
        public DiceRoll Attack { get; set; } = new DiceRoll(1, 4);
        public string AttackVerb { get; set; } = "strikes";

        /// <summary>Tiles per hour on open ground.</summary>
        public float Speed { get; set; } = 3f;

        public float LifespanYears { get; set; } = 60f;
        /// <summary>When it is grown. Never before <see cref="AdultAge"/> for peoples: the catalog sees to that.</summary>
        public float MaturityYears { get; set; } = AdultAge;
        public float GestationDays { get; set; } = 20f;
        public int LitterMin { get; set; } = 1;
        public int LitterMax { get; set; } = 1;
        /// <summary>Base chance that mating results in pregnancy.</summary>
        public float Fertility { get; set; } = 0.3f;
        /// <summary>Days a mother must wait after giving birth before conceiving again.</summary>
        public float BirthRecoveryDays { get; set; } = 20f;

        /// <summary>Comfortable temperature range in °C. Below the minimum, warmth drains.</summary>
        public float ComfortMin { get; set; } = 12f;
        public float ComfortMax { get; set; } = 30f;

        /// <summary>Multiplier on how quickly the urge to mate returns (rabbits breed like rabbits).</summary>
        public float BreedingDrive { get; set; } = 1f;

        /// <summary>Hunger decay multiplier.</summary>
        public float Metabolism { get; set; } = 1f;

        /// <summary>Chance (0..1) that an individual is born with the gift of magic.</summary>
        public float MagicAffinity { get; set; }

        /// <summary>What is typical of the species, by gene. Mostly personality; genes not listed average 0.5.</summary>
        public Dictionary<string, float> Temperament { get; private set; } = new Dictionary<string, float>();

        /// <summary>What the people are good at making or gathering, by good id. 1 is ordinary, 1.5 is a gift for it.</summary>
        public Dictionary<string, float> Aptitudes { get; private set; } = new Dictionary<string, float>();
        public float AptitudeFor(string goodId) => Aptitudes.TryGetValue(goodId, out var v) ? v : 1f;

        public Terrain[] PreferredTerrain { get; set; } = Array.Empty<Terrain>();

        /// <summary>Food (in meals) a carcass of this species provides.</summary>
        public float MeatYield => SizeFactor * 6f;

        /// <summary>Target population the world tries to keep viable through migration (0 = never respawn).</summary>
        public int MinViablePopulation { get; set; }
        /// <summary>Number of individuals placed when a world is created.</summary>
        public int InitialPopulation { get; set; }
        /// <summary>Hard upper bound on population (0 = none). Keeps apex predators rare.</summary>
        public int PopulationCap { get; set; }

        /// <summary>How much food one creature of this size needs relative to a human.</summary>
        public float SizeFactor
        {
            get
            {
                switch (Size)
                {
                    case CreatureSize.Tiny: return 0.3f;
                    case CreatureSize.Small: return 0.6f;
                    case CreatureSize.Large: return 2f;
                    case CreatureSize.Huge: return 5f;
                    default: return 1f;
                }
            }
        }

        /// <summary>Will hunt sapient people for food (trolls, dragons).</summary>
        public bool Maneater { get; set; }

        /// <summary>The chance that a sleeper sleeps on when it is attacked. Everyone else wakes up at the first blow.</summary>
        public float SleepsThroughChance { get; set; }

        /// <summary>Is it this species, or descended from it?</summary>
        public bool Is(string id) => Id == id || Parent != null && Parent.Is(id);
        /// <summary>Do they share an ancestor? Kinds of one line still recognise each other.</summary>
        public bool IsRelatedTo(SpeciesDefinition other) => other == this || Root == other.Root;

        /// <summary>A new kind that starts out exactly like this one. It never arrives from elsewhere: it is born here or not at all.</summary>
        public SpeciesDefinition Branch(string id, string name, string plural)
        {
            var k = (SpeciesDefinition)MemberwiseClone();
            k.Id = id; k.Name = name; k.Plural = plural; k.Parent = this;
            k.InitialPopulation = k.MinViablePopulation = 0;
            k.Temperament = new Dictionary<string, float>(Temperament);
            k.Aptitudes = new Dictionary<string, float>(Aptitudes);
            return k;
        }

        public bool Has(Trait t) => (Traits & t) == t;

        public bool CanEatPlants => Diet == Diet.Grazer || Diet == Diet.Herbivore || Diet == Diet.Omnivore;
        public bool CanEatGrass => Diet == Diet.Grazer;
        public bool CanEatMeat => Diet == Diet.Carnivore || Diet == Diet.Omnivore;
        public bool NeedsFood => Diet != Diet.None;

        public bool IsPredator => Diet == Diet.Carnivore || (Diet == Diet.Omnivore && !IsSapient);

        public float TemperamentOf(string gene, float fallback = 0.5f)
            => Temperament.TryGetValue(gene, out var v) ? v : fallback;

        public override string ToString() => Name;
    }
}
