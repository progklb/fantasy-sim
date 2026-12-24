using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Stats;
using FantasySim.World.Map;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Species
{
    /// <summary>
    /// Registry of every species in the world plus the rules for which can interbreed and how
    /// races feel about one another. Create a custom catalog to build an entirely different bestiary.
    /// </summary>
    public sealed class SpeciesCatalog
    {
        private readonly Dictionary<string, SpeciesDefinition> _species = new Dictionary<string, SpeciesDefinition>();
        private readonly Dictionary<(string, string), string> _hybrids = new Dictionary<(string, string), string>();
        private readonly Dictionary<(string, string), float> _relations = new Dictionary<(string, string), float>();

        public IEnumerable<SpeciesDefinition> All => _species.Values;

        public SpeciesDefinition this[string id] => _species[id];
        public SpeciesDefinition? TryGet(string id) => _species.TryGetValue(id, out var s) ? s : null;

        /// <summary>Adds a species. Peoples that would grow up before <see cref="SpeciesDefinition.AdultAge"/> grow up then instead.</summary>
        public SpeciesDefinition Add(SpeciesDefinition s)
        {
            if (s.IsSapient && s.MaturityYears < SpeciesDefinition.AdultAge) s.MaturityYears = SpeciesDefinition.AdultAge;
            _species[s.Id] = s;
            return s;
        }

        /// <summary>Declares that parents of species a and b produce offspring of the given species.</summary>
        public void AddHybrid(string a, string b, string offspring)
        {
            _hybrids[(a, b)] = offspring;
            _hybrids[(b, a)] = offspring;
        }

        /// <summary>
        /// Default attitude between races, -1 (blood enemies) .. +1 (kin). Symmetric.
        /// </summary>
        public void SetRelation(string a, string b, float attitude)
        {
            _relations[(a, b)] = attitude;
            _relations[(b, a)] = attitude;
        }

        public float Relation(SpeciesDefinition a, SpeciesDefinition b)
        {
            if (a.Id == b.Id) return 0.5f;
            if (_relations.TryGetValue((a.Id, b.Id), out var v)) return v;
            if (a.IsRelatedTo(b)) return 0.3f; // cousins, but not quite one of us
            return _relations.TryGetValue((a.Root.Id, b.Root.Id), out v) ? v : 0f;
        }

        /// <summary>The species of offspring between two parents, or null if they cannot breed.</summary>
        public SpeciesDefinition? OffspringSpecies(SpeciesDefinition mother, SpeciesDefinition father, Rng rng)
        {
            if (mother.Id == father.Id) return mother;
            if (mother.IsRelatedTo(father)) return rng.Chance(0.5f) ? mother : father;
            if (!_hybrids.TryGetValue((mother.Root.Id, father.Root.Id), out var id)) return null;
            // A half-elf and a frost elf have a frost elf child.
            return mother.Root.Id == id ? mother : father.Root.Id == id ? father : _species[id];
        }

        public bool CanInterbreed(SpeciesDefinition a, SpeciesDefinition b)
            => a.IsRelatedTo(b) || _hybrids.ContainsKey((a.Root.Id, b.Root.Id));

        /// <summary>The first of its line, e.g. "goblin" for a frost goblin. Unknown ids are returned as they are.</summary>
        public string RootId(string id) => TryGet(id)?.Root.Id ?? id;

        /// <summary>Are these the same people, or cousins?</summary>
        public bool AreRelated(string a, string b) => a == b || RootId(a) == RootId(b);

        /// <summary>A copy that can gain new kinds without changing this one. Every world evolves its own.</summary>
        public SpeciesCatalog Copy()
        {
            var copy = new SpeciesCatalog();
            foreach (var kv in _species) copy._species[kv.Key] = kv.Value;
            foreach (var kv in _hybrids) copy._hybrids[kv.Key] = kv.Value;
            foreach (var kv in _relations) copy._relations[kv.Key] = kv.Value;
            return copy;
        }

        /// <summary>The classic fantasy bestiary used by default.</summary>
        public static SpeciesCatalog CreateDefault()
        {
            var c = new SpeciesCatalog();

            // ---------------- Sapient races ----------------
            c.Add(Sapient("human", "Human", "Humans", 'H', new AbilityScores(11, 11, 11, 11, 11, 11),
                life: 70, maturity: 18, gestation: 14, fertility: 0.38f, comfort: 5f, magic: 0.10f,
                temperament: T(("aggression", 0.45f), ("sociability", 0.6f), ("curiosity", 0.55f), ("industry", 0.6f), ("altruism", 0.5f), ("bravery", 0.5f)),
                terrain: new[] { Terrain.Grassland, Terrain.Forest }, initial: 20, minViable: 6));

            c.Add(Sapient("elf", "Elf", "Elves", 'E', new AbilityScores(10, 13, 9, 12, 11, 11),
                life: 250, maturity: 25, gestation: 22, fertility: 0.14f, comfort: 3f, magic: 0.30f,
                temperament: T(("aggression", 0.3f), ("sociability", 0.5f), ("curiosity", 0.7f), ("industry", 0.45f), ("altruism", 0.55f), ("bravery", 0.55f)),
                terrain: new[] { Terrain.Forest }, initial: 12, minViable: 4, traits: Trait.Darkvision));

            c.Add(Sapient("dwarf", "Dwarf", "Dwarves", 'D', new AbilityScores(12, 10, 13, 10, 11, 9),
                life: 200, maturity: 25, gestation: 18, fertility: 0.18f, comfort: -2f, magic: 0.06f,
                temperament: T(("aggression", 0.5f), ("sociability", 0.55f), ("curiosity", 0.4f), ("industry", 0.8f), ("altruism", 0.45f), ("bravery", 0.75f)),
                terrain: new[] { Terrain.Hills }, initial: 12, minViable: 4, traits: Trait.Darkvision | Trait.Hardy, speed: 2.5f));

            c.Add(Sapient("orc", "Orc", "Orcs", 'O', new AbilityScores(13, 10, 12, 8, 9, 9),
                life: 60, maturity: 18, gestation: 12, fertility: 0.48f, comfort: 0f, magic: 0.05f,
                temperament: T(("aggression", 0.72f), ("sociability", 0.5f), ("curiosity", 0.35f), ("industry", 0.45f), ("altruism", 0.3f), ("bravery", 0.75f)),
                terrain: new[] { Terrain.Hills, Terrain.Grassland, Terrain.Swamp }, initial: 14, minViable: 5, traits: Trait.Darkvision,
                metabolism: 1.15f));

            c.Add(Sapient("halfling", "Halfling", "Halflings", 'h', new AbilityScores(8, 13, 11, 10, 11, 12),
                life: 120, maturity: 20, gestation: 14, fertility: 0.28f, comfort: 6f, magic: 0.08f,
                temperament: T(("aggression", 0.2f), ("sociability", 0.8f), ("curiosity", 0.55f), ("industry", 0.6f), ("altruism", 0.7f), ("bravery", 0.4f)),
                terrain: new[] { Terrain.Grassland }, initial: 10, minViable: 4, size: CreatureSize.Small, speed: 2.5f));

            c.Add(Sapient("goblin", "Goblin", "Goblins", 'g', new AbilityScores(8, 13, 11, 9, 9, 8),
                life: 50, maturity: 18, gestation: 9, fertility: 0.58f, comfort: 2f, magic: 0.07f,
                temperament: T(("aggression", 0.62f), ("sociability", 0.6f), ("curiosity", 0.6f), ("industry", 0.35f), ("altruism", 0.25f), ("bravery", 0.3f)),
                terrain: new[] { Terrain.Swamp, Terrain.Hills, Terrain.Forest }, initial: 14, minViable: 5, size: CreatureSize.Small,
                traits: Trait.Darkvision | Trait.Nocturnal, litterMax: 2));

            c.Add(Sapient("halfelf", "Half-Elf", "Half-Elves", 'e', new AbilityScores(10, 12, 10, 11, 11, 13),
                life: 150, maturity: 18, gestation: 16, fertility: 0.2f, comfort: 4f, magic: 0.2f,
                temperament: T(("aggression", 0.4f), ("sociability", 0.65f), ("curiosity", 0.65f), ("industry", 0.5f), ("altruism", 0.55f), ("bravery", 0.55f)),
                terrain: new[] { Terrain.Forest, Terrain.Grassland }, initial: 0, minViable: 0, traits: Trait.Darkvision));

            c.Add(Sapient("halforc", "Half-Orc", "Half-Orcs", 'o', new AbilityScores(13, 10, 12, 9, 10, 10),
                life: 65, maturity: 18, gestation: 13, fertility: 0.4f, comfort: 2f, magic: 0.06f,
                temperament: T(("aggression", 0.58f), ("sociability", 0.55f), ("curiosity", 0.45f), ("industry", 0.55f), ("altruism", 0.4f), ("bravery", 0.7f)),
                terrain: new[] { Terrain.Grassland, Terrain.Hills }, initial: 0, minViable: 0, traits: Trait.Darkvision));

            // ---------------- Beasts ----------------
            c.Add(new SpeciesDefinition
            {
                Id = "rabbit", Name = "Rabbit", Plural = "Rabbits", Symbol = 'r', Diet = Diet.Grazer, Size = CreatureSize.Tiny,
                Social = SocialStyle.Herd, Traits = Trait.Burrower, AbilityBase = new AbilityScores(2, 16, 8, 2, 12, 5),
                BaseHitPoints = 2, HitDieSides = 4, Attack = new DiceRoll(1, 2), AttackVerb = "nips", Speed = 4f,
                LifespanYears = 4, MaturityYears = 0.4f, GestationDays = 4, LitterMin = 1, LitterMax = 4, Fertility = 0.35f, PopulationCap = 700,
                BirthRecoveryDays = 6, ComfortMin = -10f, Metabolism = 1.1f, BreedingDrive = 2f, InitialPopulation = 40, MinViablePopulation = 10,
                PreferredTerrain = new[] { Terrain.Grassland, Terrain.Hills }
            }.WithTemperament(("aggression", 0.05f), ("bravery", 0.1f), ("sociability", 0.6f), ("curiosity", 0.4f)));

            c.Add(new SpeciesDefinition
            {
                Id = "deer", Name = "Deer", Plural = "Deer", Symbol = 'd', Diet = Diet.Grazer, Size = CreatureSize.Medium,
                Social = SocialStyle.Herd, AbilityBase = new AbilityScores(11, 15, 11, 2, 14, 5),
                BaseHitPoints = 8, HitDieSides = 8, Attack = new DiceRoll(1, 4), AttackVerb = "kicks", Speed = 4.5f,
                LifespanYears = 12, MaturityYears = 1f, GestationDays = 6, LitterMin = 1, LitterMax = 2, Fertility = 0.45f,
                BirthRecoveryDays = 8, ComfortMin = -15f, BreedingDrive = 2f, InitialPopulation = 40, MinViablePopulation = 8, PopulationCap = 150,
                PreferredTerrain = new[] { Terrain.Forest, Terrain.Grassland }
            }.WithTemperament(("aggression", 0.1f), ("bravery", 0.2f), ("sociability", 0.6f)));

            c.Add(new SpeciesDefinition
            {
                Id = "boar", Name = "Boar", Plural = "Boars", Symbol = 'b', Diet = Diet.Grazer, Size = CreatureSize.Medium,
                Social = SocialStyle.Herd, AbilityBase = new AbilityScores(13, 10, 13, 2, 9, 5), NaturalArmor = 1,
                BaseHitPoints = 11, HitDieSides = 8, Attack = new DiceRoll(1, 6), AttackVerb = "gores", Speed = 3.5f,
                LifespanYears = 12, MaturityYears = 1.5f, GestationDays = 6, LitterMin = 2, LitterMax = 4, Fertility = 0.4f,
                BirthRecoveryDays = 20, ComfortMin = -12f, BreedingDrive = 1f, InitialPopulation = 16, MinViablePopulation = 5, PopulationCap = 80,
                PreferredTerrain = new[] { Terrain.Forest, Terrain.Swamp }
            }.WithTemperament(("aggression", 0.45f), ("bravery", 0.6f), ("sociability", 0.5f)));

            c.Add(new SpeciesDefinition
            {
                Id = "wolf", Name = "Wolf", Plural = "Wolves", Symbol = 'w', Diet = Diet.Carnivore, Size = CreatureSize.Medium,
                Social = SocialStyle.Pack, Traits = Trait.Darkvision, AbilityBase = new AbilityScores(12, 15, 12, 3, 12, 6), NaturalArmor = 1,
                BaseHitPoints = 11, HitDieSides = 8, Attack = new DiceRoll(2, 4), AttackVerb = "bites", Speed = 5f,
                LifespanYears = 12, MaturityYears = 2f, GestationDays = 6, LitterMin = 1, LitterMax = 3, Fertility = 0.25f,
                BirthRecoveryDays = 28, ComfortMin = -30f, Metabolism = 0.7f, InitialPopulation = 8, MinViablePopulation = 4, PopulationCap = 20,
                PreferredTerrain = new[] { Terrain.Forest, Terrain.Tundra, Terrain.Hills }
            }.WithTemperament(("aggression", 0.6f), ("bravery", 0.6f), ("sociability", 0.6f)));

            c.Add(new SpeciesDefinition
            {
                Id = "bear", Name = "Bear", Plural = "Bears", Symbol = 'B', Diet = Diet.Omnivore, Size = CreatureSize.Large,
                Social = SocialStyle.Solitary, Traits = Trait.Hibernates, AbilityBase = new AbilityScores(19, 10, 16, 2, 13, 7), NaturalArmor = 2,
                BaseHitPoints = 30, HitDieSides = 10, Attack = new DiceRoll(2, 6), AttackVerb = "mauls", Speed = 3.5f,
                LifespanYears = 25, MaturityYears = 4f, GestationDays = 10, LitterMin = 1, LitterMax = 2, Fertility = 0.3f,
                BirthRecoveryDays = 40, ComfortMin = -35f, Metabolism = 0.8f, InitialPopulation = 5, MinViablePopulation = 2, PopulationCap = 12,
                PreferredTerrain = new[] { Terrain.Forest, Terrain.Hills }
            }.WithTemperament(("aggression", 0.45f), ("bravery", 0.8f), ("sociability", 0.1f)));

            // ---------------- Monsters & magical creatures ----------------
            c.Add(new SpeciesDefinition
            {
                Id = "troll", Name = "Troll", Maneater = true, SleepsThroughChance = 0.02f, Plural = "Trolls", Symbol = 'T', Diet = Diet.Carnivore, Size = CreatureSize.Large,
                Social = SocialStyle.Solitary, Traits = Trait.Regeneration | Trait.Nocturnal | Trait.SunlightWeakness | Trait.Darkvision,
                AbilityBase = new AbilityScores(18, 12, 18, 6, 8, 6), NaturalArmor = 3, BaseHitPoints = 50, HitDieSides = 10,
                Attack = new DiceRoll(2, 6), AttackVerb = "claws", Speed = 3f, LifespanYears = 150, MaturityYears = 20, GestationDays = 30,
                Fertility = 0.08f, BirthRecoveryDays = 90, ComfortMin = -15f, Metabolism = 0.25f, InitialPopulation = 2,
                MinViablePopulation = 1, PopulationCap = 4, PreferredTerrain = new[] { Terrain.Hills, Terrain.Swamp }
            }.WithTemperament(("aggression", 0.74f), ("bravery", 0.8f), ("sociability", 0.1f)));

            c.Add(new SpeciesDefinition
            {
                Id = "unicorn", Name = "Unicorn", Plural = "Unicorns", Symbol = 'U', Diet = Diet.Grazer, Size = CreatureSize.Large,
                Social = SocialStyle.Herd, Traits = Trait.HealingAura | Trait.Hardy, AbilityBase = new AbilityScores(16, 15, 15, 11, 17, 16),
                NaturalArmor = 2, BaseHitPoints = 40, HitDieSides = 10, Attack = new DiceRoll(1, 8, 2), AttackVerb = "impales", Speed = 5f,
                LifespanYears = 300, MaturityYears = 10, GestationDays = 25, Fertility = 0.15f, BirthRecoveryDays = 60, ComfortMin = -20f,
                MagicAffinity = 1f, InitialPopulation = 4, MinViablePopulation = 0, PopulationCap = 12,
                PreferredTerrain = new[] { Terrain.Forest }
            }.WithTemperament(("aggression", 0.2f), ("bravery", 0.6f), ("sociability", 0.5f), ("altruism", 0.9f)));

            c.Add(new SpeciesDefinition
            {
                Id = "dragon", Name = "Dragon", Maneater = true, Plural = "Dragons", Symbol = 'X', Diet = Diet.Carnivore, Size = CreatureSize.Huge,
                Social = SocialStyle.Solitary, Traits = Trait.Flying | Trait.FireBreath | Trait.Darkvision | Trait.Hoarder | Trait.Hardy,
                AbilityBase = new AbilityScores(23, 10, 21, 16, 13, 19), NaturalArmor = 8, BaseHitPoints = 180, HitDieSides = 12,
                Attack = new DiceRoll(2, 10, 4), AttackVerb = "rends", Speed = 8f, LifespanYears = 1000, MaturityYears = 60,
                GestationDays = 80, Fertility = 0.05f, ComfortMin = -30f, Metabolism = 0.07f, MagicAffinity = 0.5f,
                InitialPopulation = 1, MinViablePopulation = 0, PopulationCap = 2,
                PreferredTerrain = new[] { Terrain.Hills, Terrain.Mountain }
            }.WithTemperament(("aggression", 0.75f), ("bravery", 0.95f), ("sociability", 0.0f), ("curiosity", 0.3f)));

            c.Add(new SpeciesDefinition
            {
                Id = "skeleton", Name = "Skeleton", Plural = "Skeletons", Symbol = 's', Diet = Diet.None, Size = CreatureSize.Medium,
                Social = SocialStyle.Solitary, Traits = Trait.Undead | Trait.Darkvision | Trait.Hardy,
                AbilityBase = new AbilityScores(10, 12, 10, 3, 6, 3), NaturalArmor = 2, BaseHitPoints = 13, HitDieSides = 8,
                Attack = new DiceRoll(1, 6), AttackVerb = "slashes", Speed = 2.5f, LifespanYears = 0.5f, MaturityYears = 0f,
                ComfortMin = -200f, ComfortMax = 200f, InitialPopulation = 0
            }.WithTemperament(("aggression", 1f), ("bravery", 1f), ("sociability", 0f)));

            // ---------------- What each race is good at ----------------
            c["human"].WithAptitudes(("food", 1.1f), ("tools", 1.15f), ("timber", 1.1f));
            c["elf"].WithAptitudes(("herbs", 1.7f), ("furs", 1.2f), ("timber", 0.6f), ("ore", 0.6f));
            c["dwarf"].WithAptitudes(("ore", 1.7f), ("tools", 1.6f), ("food", 0.7f), ("herbs", 0.7f));
            c["orc"].WithAptitudes(("furs", 1.4f), ("timber", 1.3f), ("ore", 1.1f), ("herbs", 0.7f));
            c["halfling"].WithAptitudes(("food", 1.4f), ("herbs", 1.2f), ("ore", 0.6f));
            c["goblin"].WithAptitudes(("ore", 1.2f), ("furs", 1.3f), ("tools", 0.8f));
            c["halfelf"].WithAptitudes(("herbs", 1.3f), ("furs", 1.1f), ("tools", 1.1f));
            c["halforc"].WithAptitudes(("furs", 1.2f), ("timber", 1.2f), ("tools", 1.1f));

            // ---------------- Interbreeding ----------------
            c.AddHybrid("human", "elf", "halfelf");
            c.AddHybrid("human", "orc", "halforc");
            c.AddHybrid("halfelf", "human", "human");
            c.AddHybrid("halfelf", "elf", "elf");
            c.AddHybrid("halforc", "human", "human");
            c.AddHybrid("halforc", "orc", "orc");

            // ---------------- Racial attitudes ----------------
            c.SetRelation("human", "elf", 0.2f);
            c.SetRelation("human", "dwarf", 0.2f);
            c.SetRelation("human", "halfling", 0.4f);
            c.SetRelation("human", "orc", -0.3f);
            c.SetRelation("human", "goblin", -0.4f);
            c.SetRelation("elf", "dwarf", -0.1f);
            c.SetRelation("elf", "orc", -0.7f);
            c.SetRelation("elf", "goblin", -0.6f);
            c.SetRelation("elf", "halfling", 0.3f);
            c.SetRelation("dwarf", "orc", -0.6f);
            c.SetRelation("dwarf", "goblin", -0.8f);
            c.SetRelation("dwarf", "halfling", 0.3f);
            c.SetRelation("orc", "goblin", 0.1f);
            c.SetRelation("orc", "halfling", -0.4f);
            c.SetRelation("goblin", "halfling", -0.5f);
            c.SetRelation("halfelf", "human", 0.4f);
            c.SetRelation("halfelf", "elf", 0.3f);
            c.SetRelation("halforc", "orc", 0.3f);
            c.SetRelation("halforc", "human", 0.1f);
            return c;
        }

        private static (string, float)[] T(params (string, float)[] values) => values;

        private static SpeciesDefinition Sapient(string id, string name, string plural, char symbol, AbilityScores abilities,
            float life, float maturity, float gestation, float fertility, float comfort, float magic,
            (string, float)[] temperament, Terrain[] terrain, int initial, int minViable,
            Trait traits = Trait.None, CreatureSize size = CreatureSize.Medium, float speed = 3f, float metabolism = 1f,
            int litterMax = 1)
        {
            var s = new SpeciesDefinition
            {
                Id = id, Name = name, Plural = plural, Symbol = symbol, IsSapient = true, Diet = Diet.Omnivore, Size = size,
                Social = SocialStyle.Community, Traits = traits, AbilityBase = abilities, AbilitySpread = 16,
                BaseHitPoints = 8, HitDieSides = 8, Attack = new DiceRoll(1, 4), AttackVerb = "hits", Speed = speed,
                LifespanYears = life, MaturityYears = maturity, GestationDays = gestation, Fertility = fertility,
                LitterMin = 1, LitterMax = litterMax, BirthRecoveryDays = gestation * 0.8f, ComfortMin = comfort,
                MagicAffinity = magic, PreferredTerrain = terrain, InitialPopulation = initial, MinViablePopulation = minViable,
                Metabolism = metabolism
            };
            s.WithTemperament(temperament);
            return s;
        }
    }

    public static class SpeciesDefinitionExtensions
    {
        public static SpeciesDefinition WithTemperament(this SpeciesDefinition s, params (string gene, float value)[] values)
        {
            foreach (var (gene, value) in values) s.Temperament[gene] = value;
            return s;
        }

        public static SpeciesDefinition WithAptitudes(this SpeciesDefinition s, params (string goodId, float value)[] values)
        {
            foreach (var (good, value) in values) s.Aptitudes[good] = value;
            return s;
        }
    }
}
