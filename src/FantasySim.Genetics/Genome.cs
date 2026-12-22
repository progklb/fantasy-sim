using System;
using System.Collections.Generic;
using System.Linq;
using Groundwork.Foundation;

namespace FantasySim.Genetics
{
    /// <summary>
    /// A set of named genes. Supports random generation, sexual reproduction (crossover) and mutation.
    /// The library knows nothing about what genes mean; the host game decides how to express them.
    /// </summary>
    public sealed class Genome
    {
        private readonly Dictionary<string, Gene> _genes = new Dictionary<string, Gene>();

        public IEnumerable<Gene> Genes => _genes.Values;
        public int Count => _genes.Count;

        public void Set(Gene gene) => _genes[gene.Key] = gene;

        public bool Has(string key) => _genes.ContainsKey(key);

        /// <summary>Expressed value 0..1, or the fallback if the gene is absent.</summary>
        public float Get(string key, float fallback = 0.5f)
            => _genes.TryGetValue(key, out var g) ? g.Expressed : fallback;

        /// <summary>Expressed value remapped to [min, max].</summary>
        public float Get(string key, float min, float max)
            => min + (max - min) * Get(key);

        public Gene? GetGene(string key) => _genes.TryGetValue(key, out var g) ? g : null;

        /// <summary>Creates a genome with alleles normally distributed around each template's mean.</summary>
        public static Genome Random(Rng rng, IEnumerable<GeneTemplate> templates)
        {
            var genome = new Genome();
            foreach (var t in templates)
            {
                genome.Set(new Gene(t.Key,
                    rng.Gaussian(t.Mean, t.Spread),
                    rng.Gaussian(t.Mean, t.Spread),
                    t.Mode));
            }
            return genome;
        }

        /// <summary>
        /// Sexual reproduction: the child receives one allele per gene from each parent.
        /// Genes only one parent carries are inherited from that parent alone (hybrids keep novelties).
        /// </summary>
        public static Genome Cross(Genome mother, Genome father, Rng rng, MutationSettings? mutation = null)
        {
            var m = mutation ?? MutationSettings.Default;
            var child = new Genome();
            var keys = mother._genes.Keys.Union(father._genes.Keys).OrderBy(k => k, StringComparer.Ordinal);
            foreach (var key in keys)
            {
                var gm = mother.GetGene(key);
                var gf = father.GetGene(key);
                var any = gm ?? gf!;
                float a = (gm ?? gf!).Gamete(rng);
                float b = (gf ?? gm!).Gamete(rng);
                a = Mutate(a, rng, m);
                b = Mutate(b, rng, m);
                child.Set(new Gene(key, a, b, any.Mode));
            }
            return child;
        }

        private static float Mutate(float allele, Rng rng, MutationSettings m)
        {
            if (!rng.Chance(m.Rate)) return allele;
            return MathUtil.Clamp01(allele + rng.Gaussian(0f, m.Strength));
        }

        /// <summary>Genetic distance 0..1 (mean absolute difference of expressed values over shared genes).</summary>
        public float DistanceTo(Genome other)
        {
            float total = 0f; int n = 0;
            foreach (var g in _genes.Values)
            {
                var o = other.GetGene(g.Key);
                if (o == null) continue;
                total += Math.Abs(g.Expressed - o.Expressed);
                n++;
            }
            return n == 0 ? 1f : total / n;
        }

        public override string ToString() => string.Join(", ", _genes.Values.Select(g => g.ToString()));
    }

    /// <summary>Describes how to randomly generate a gene for a population.</summary>
    public sealed class GeneTemplate
    {
        public string Key { get; }
        public float Mean { get; }
        public float Spread { get; }
        public Inheritance Mode { get; }

        public GeneTemplate(string key, float mean = 0.5f, float spread = 0.15f, Inheritance mode = Inheritance.CoDominant)
        {
            Key = key; Mean = mean; Spread = spread; Mode = mode;
        }
    }

    public sealed class MutationSettings
    {
        public float Rate { get; }
        public float Strength { get; }
        public MutationSettings(float rate, float strength) { Rate = rate; Strength = strength; }
        public static readonly MutationSettings Default = new MutationSettings(0.05f, 0.1f);
    }
}
