using System;
using System.Collections.Generic;
using FantasySim.Core;
using FantasySim.Magic;
using FantasySim.Needs;
using FantasySim.Simulation.Arcana;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using Groundwork.Dice;
using Groundwork.Foundation;
using Groundwork.Genetics;
using Groundwork.Names;
using Groundwork.Needs;

namespace FantasySim.Simulation.Creatures
{
    /// <summary>Builds creatures: founders with rolled stats, offspring through genetics, and undead.</summary>
    public sealed class CreatureFactory
    {
        private readonly IdGenerator _ids;
        private readonly Rng _rng;
        private readonly SimClock _clock;
        private readonly NameBook _beastNames = new NameBook();
        public MutationSettings Mutation { get; set; } = MutationSettings.Default;

        public CreatureFactory(IdGenerator ids, Rng rng, SimClock clock)
        {
            _ids = ids; _rng = rng; _clock = clock;
        }

        /// <summary>
        /// A first-generation creature. Sapient founders roll 4d6-drop-lowest per ability; the rolls are written
        /// into their genes so that their children inherit them.
        /// </summary>
        public Creature CreateFounder(SpeciesDefinition species, GridPoint position, float ageYears, string? familyName = null)
        {
            var genome = Genome.Random(_rng, GeneKeys.FounderTemplates(species));
            if (species.IsSapient)
            {
                foreach (Ability a in Enum.GetValues(typeof(Ability)))
                {
                    int roll = new DiceRoll(4, 6).RollDropLowest(_rng);
                    float g = species.TemperamentOf(GeneKeys.ForAbility(a)) + (roll - 12.24f) / species.AbilitySpread;
                    genome.Set(new Gene(GeneKeys.ForAbility(a), g + _rng.Gaussian(0, 0.03f), g + _rng.Gaussian(0, 0.03f)));
                }
            }
            var sex = species.Has(Trait.Undead) ? Sex.None : (_rng.Chance(0.5f) ? Sex.Female : Sex.Male);
            long birth = _clock.Tick - _clock.YearsToTicks(ageYears);
            var c = Build(species, sex, genome, position, birth, EntityId.None, EntityId.None, 0);
            if (species.IsSapient)
            {
                c.FamilyName = familyName ?? WorldNames.FamilyName(species.Root.Id, _rng);
                c.Belief.Set(_rng.Range(0.05f, 0.3f), _rng.Gaussian(0.1f, 0.15f));
            }
            return c;
        }

        public Creature CreateOffspring(Creature mother, Pregnancy pregnancy, SpeciesDefinition childSpecies, GridPoint position, Action<Genome>? shape = null)
        {
            var genome = Genome.Cross(mother.Genome, pregnancy.FatherGenome, _rng, Mutation);
            shape?.Invoke(genome);
            var sex = _rng.Chance(0.5f) ? Sex.Female : Sex.Male;
            int generation = mother.Generation + 1;
            var c = Build(childSpecies, sex, genome, position, _clock.Tick, mother.Id, pregnancy.FatherId, generation);
            return c;
        }

        public Creature CreateUndead(SpeciesDefinition undead, GridPoint position, string? formerName)
        {
            var genome = Genome.Random(_rng, GeneKeys.FounderTemplates(undead));
            var c = Build(undead, Sex.None, genome, position, _clock.Tick, EntityId.None, EntityId.None, 0);
            if (formerName != null) c.Name = "the bones of " + formerName;
            return c;
        }

        /// <summary>Worlds saved before 0.13.0 did not keep track of which beasts had which name.</summary>
        internal void KeepNames(IEnumerable<Creature> creatures)
        {
            foreach (var c in creatures) if (WorldNames.IsLegendary(c.Species.Root.Id)) _beastNames.TryTake(c.Name);
        }

        private Creature Build(SpeciesDefinition species, Sex sex, Genome genome, GridPoint position, long birthTick,
            EntityId mother, EntityId father, int generation)
        {
            var abilities = AbilitiesFromGenome(species, genome);
            string name = WorldNames.IsLegendary(species.Root.Id) ? _beastNames.Take(() => WorldNames.FirstName(species.Root.Id, sex, _rng)) : WorldNames.FirstName(species.Root.Id, sex, _rng);
            var c = new Creature(_ids.Next(), name, species, sex, genome, abilities, position, birthTick, mother, father, generation);

            float longevity = 0.75f + genome.Get(GeneKeys.Longevity) * 0.5f;
            c.LifespanTicks = Math.Max(_clock.TicksPerDay * 2,
                _clock.YearsToTicks(species.LifespanYears * longevity * _rng.Range(0.85f, 1.1f)));

            InstallNeeds(c);

            c.IsGifted = species.MagicAffinity >= 1f || genome.Get(GeneKeys.Magic) > 0.75f;
            if (c.IsGifted && !species.IsSapient) c.Mana.SetMax(20f, fill: true);
            c.Mana.RegenPerHour = 0.5f;
            c.Inventory.Capacity = species.IsSapient ? 6f + Math.Max(0, abilities.Modifier(Ability.Strength)) * 2f : 0f;

            // Elders and founders come with some experience.
            float age = _clock.TicksToYears(_clock.Tick - birthTick);
            if (age > species.MaturityYears && species.IsSapient)
            {
                float years = age - species.MaturityYears;
                c.GainExperience(years * _rng.Range(4f, 14f));
                foreach (Skill s in Enum.GetValues(typeof(Skill)))
                    c.Skills.SetExperience(s, years * _rng.Range(0f, 6f));
            }
            return c;
        }

        public static AbilityScores AbilitiesFromGenome(SpeciesDefinition species, Genome genome)
        {
            var a = new int[AbilityScores.Count];
            for (int i = 0; i < AbilityScores.Count; i++)
            {
                float g = genome.Get(GeneKeys.AbilityGenes[i]);
                a[i] = species.AbilityBase[(Ability)i] + (int)MathF.Round((g - 0.5f) * species.AbilitySpread);
            }
            return AbilityScores.FromArray(a).Clamp(1, 30);
        }

        /// <summary>The ability scores of an average member of a species.</summary>
        public static AbilityScores TypicalAbilities(SpeciesDefinition species)
        {
            var a = new int[AbilityScores.Count];
            for (int i = 0; i < a.Length; i++)
                a[i] = species.AbilityBase[(Ability)i] + (int)MathF.Round((species.TemperamentOf(GeneKeys.AbilityGenes[i]) - 0.5f) * species.AbilitySpread);
            return AbilityScores.FromArray(a).Clamp(1, 30);
        }

        /// <summary>From now on this creature counts as one of a new kind, with whatever sets that kind apart.</summary>
        internal static void Become(Creature c, SpeciesDefinition kind)
        {
            c.Species = kind;
            c.ResetAbilities(AbilitiesFromGenome(kind, c.Genome));
            c.RecalculateHitPoints();
            var hunger = c.Needs.TryGet(StandardNeeds.Hunger);
            if (hunger != null) hunger.DecayMultiplier = kind.Metabolism;
        }

        private static void InstallNeeds(Creature c)
        {
            var s = c.Species;
            if (s.Has(Trait.Undead)) return;
            c.Needs.Add(new Need(StandardNeeds.Hunger, 0.95f) { DecayMultiplier = s.Metabolism });
            c.Needs.Add(new Need(StandardNeeds.Thirst, 0.95f));
            c.Needs.Add(new Need(StandardNeeds.Rest, 0.8f) { DecayMultiplier = s.Size == CreatureSize.Huge ? 0.6f : 1f });
            c.Needs.Add(new Need(StandardNeeds.Warmth, 1f));
            c.Needs.Add(new Need(StandardNeeds.Safety, 1f));
            if (s.Social != SocialStyle.Solitary)
                c.Needs.Add(new Need(StandardNeeds.Social, 0.7f) { DecayMultiplier = 0.5f + c.Personality.Sociability });
            c.Needs.Add(new Need(StandardNeeds.Libido, 1f) { DecayMultiplier = (0.4f + c.Personality.Libido * 1.2f) * s.BreedingDrive });
        }

        /// <summary>
        /// Chooses a calling when a sapient comes of age, based on its strongest abilities, gift and temperament.
        /// </summary>
        public Calling ChooseCalling(Creature c)
        {
            if (!c.Species.IsSapient) return Calling.None;
            var a = c.Abilities;
            var p = c.Personality;

            if (c.IsGifted)
            {
                int intl = a.Intelligence, wis = a.Wisdom, cha = a.Charisma;
                if (intl >= wis && intl >= cha)
                    return p.Altruism < 0.35f && p.Aggression > 0.5f && _rng.Chance(0.6f) ? Calling.Necromancer : Calling.Wizard;
                if (wis >= cha)
                    return (c.Species.Is("elf") || p.Curiosity > 0.6f || p.Altruism < 0.45f) ? Calling.Druid : Calling.Cleric;
                return Calling.Bard;
            }

            int str = a.Strength, dex = a.Dexterity, wisd = a.Wisdom;
            int best = Math.Max(str, Math.Max(dex, wisd));
            if (best < 13 && !_rng.Chance(0.15f)) return Calling.Commoner;
            if (str == best && (p.Bravery > 0.4f || p.Aggression > 0.5f)) return Calling.Warrior;
            if (dex == best) return p.Altruism < 0.4f ? Calling.Rogue : Calling.Ranger;
            if (wisd == best) return Calling.Ranger;
            return Calling.Commoner;
        }

        /// <summary>Applies a calling: hit points, mana and starting spells.</summary>
        public void ApplyCalling(Creature c, Calling calling)
        {
            c.Calling = calling;
            c.RecalculateHitPoints();
            // Priests are believers first.
            if (calling == Calling.Cleric) c.Belief.Set(Math.Max(c.Belief.Faith, 0.6f), Math.Max(c.Belief.Devotion, 0.45f));
            else if (calling == Calling.Druid) c.Belief.Set(Math.Max(c.Belief.Faith, 0.45f), Math.Max(c.Belief.Devotion, 0.25f));
            if (CallingInfo.IsCaster(calling))
            {
                int mod = c.Abilities.Modifier(CallingInfo.PrimaryAbility(calling));
                c.Mana.SetMax(12f + mod * 3f + c.Level * 4f, fill: true);
                c.Mana.RegenPerHour = 0.6f + Math.Max(0, mod) * 0.15f;
                LearnSpells(c);
            }
        }

        /// <summary>False in a world without spells.</summary>
        internal bool TeachesSpells { get; set; } = true;

        public void LearnSpells(Creature c)
        {
            if (!TeachesSpells) return;
            foreach (var s in SpellCatalog.SpellsFor(c.Calling, c.Level)) c.Spells.Learn(s);
        }
    }
}
