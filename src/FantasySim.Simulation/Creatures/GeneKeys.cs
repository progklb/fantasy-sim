using System.Collections.Generic;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using Groundwork.Genetics;

namespace FantasySim.Simulation.Creatures
{
    /// <summary>The genes the fantasy simulation expresses, and how founders' genomes are generated.</summary>
    public static class GeneKeys
    {
        public const string Strength = "str";
        public const string Dexterity = "dex";
        public const string Constitution = "con";
        public const string Intelligence = "int";
        public const string Wisdom = "wis";
        public const string Charisma = "cha";

        public const string Aggression = "aggression";
        public const string Sociability = "sociability";
        public const string Curiosity = "curiosity";
        public const string Industry = "industry";
        public const string Altruism = "altruism";
        public const string Bravery = "bravery";
        public const string Libido = "libido";

        /// <summary>The magical gift. High values make spellcasters.</summary>
        public const string Magic = "magic";
        public const string Fertility = "fertility";
        public const string Longevity = "longevity";
        /// <summary>Thick fur, fat or hardiness against cold.</summary>
        public const string ColdResistance = "coldres";
        /// <summary>Cosmetic colouring, for renderers.</summary>
        public const string Hue = "hue";

        public static readonly string[] AbilityGenes = { Strength, Dexterity, Constitution, Intelligence, Wisdom, Charisma };
        public static readonly string[] PersonalityGenes = { Aggression, Sociability, Curiosity, Industry, Altruism, Bravery, Libido };

        public static string ForAbility(Ability a) => AbilityGenes[(int)a];

        /// <summary>Gene templates for a new founder of a species (temperament means come from the species).</summary>
        public static IEnumerable<GeneTemplate> FounderTemplates(SpeciesDefinition s)
        {
            foreach (var g in AbilityGenes) yield return new GeneTemplate(g, s.TemperamentOf(g), 0.14f);
            foreach (var g in PersonalityGenes) yield return new GeneTemplate(g, s.TemperamentOf(g), 0.13f);
            // Magic is rare: low-dominant so the gift can skip generations and resurface.
            yield return new GeneTemplate(Magic, MeanOf(s, Magic), 0.15f, Inheritance.HighDominant);
            yield return new GeneTemplate(Fertility, s.TemperamentOf(Fertility), 0.1f);
            yield return new GeneTemplate(Longevity, s.TemperamentOf(Longevity), 0.1f);
            yield return new GeneTemplate(ColdResistance, s.TemperamentOf(ColdResistance), 0.12f);
            yield return new GeneTemplate(Hue, 0.5f, 0.25f);
        }

        /// <summary>The average of a gene in a species.</summary>
        public static float MeanOf(SpeciesDefinition s, string gene)
            => gene == Magic && !s.Temperament.ContainsKey(Magic) ? MagicMean(s.MagicAffinity) : s.TemperamentOf(gene);

        /// <summary>Every gene the simulation uses.</summary>
        public static IEnumerable<string> All()
        {
            foreach (var g in AbilityGenes) yield return g;
            foreach (var g in PersonalityGenes) yield return g;
            yield return Magic; yield return Fertility; yield return Longevity; yield return ColdResistance; yield return Hue;
        }

        // An allele mean that yields roughly 'affinity' share of gifted (expressed > 0.75) individuals.
        private static float MagicMean(float affinity)
        {
            if (affinity >= 1f) return 0.95f;
            if (affinity <= 0f) return 0.05f;
            return 0.4f + affinity * 0.5f;
        }
    }
}
