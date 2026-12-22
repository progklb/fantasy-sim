using System;
using System.Collections.Generic;
using Groundwork.Foundation;
using Groundwork.Genetics;

namespace FantasySim.Evolution
{
    /// <summary>
    /// One way of life that changes bodies and minds, such as cold or hunger: the genes it favours and how far it would
    /// take them, measured from what was typical of the ancestors. A finite reach means nothing evolves without limit.
    /// </summary>
    public sealed class Adaptation
    {
        public string Id { get; }
        /// <summary>How far each gene would move in the end, -1..1.</summary>
        public IReadOnlyDictionary<string, float> Reach { get; }

        public Adaptation(string id, params (string gene, float reach)[] reach)
        {
            Id = id;
            var d = new Dictionary<string, float>();
            foreach (var (gene, r) in reach) d[gene] = r;
            Reach = d;
        }

        /// <summary>
        /// Moves a newborn's genes a share of the way (0..1) towards the adapted form. Alleles already past it are left
        /// alone, so exceptional parents still have exceptional children.
        /// </summary>
        public void Shape(Genome genome, GenePool ancestors, float share)
        {
            if (share <= 0f) return;
            share = Math.Min(1f, share);
            foreach (var kv in Reach)
            {
                var gene = genome.GetGene(kv.Key);
                if (gene == null) continue;
                float goal = MathUtil.Clamp01(ancestors.Mean(kv.Key) + kv.Value);
                genome.Set(new Gene(gene.Key, Pull(gene.AlleleA, goal, kv.Value, share), Pull(gene.AlleleB, goal, kv.Value, share), gene.Mode));
            }
        }

        private static float Pull(float allele, float goal, float direction, float share)
            => (goal - allele) * direction <= 0f ? allele : allele + (goal - allele) * share;

        /// <summary>
        /// How far a population has gone down this road since <paramref name="start"/>: 0 is not at all, 1 is all the way.
        /// </summary>
        public float Progress(GenePool now, GenePool start, GenePool ancestors) => Progress(now.Mean, start, ancestors);

        /// <summary>The same for one individual.</summary>
        public float Progress(Genome individual, GenePool start, GenePool ancestors) => Progress(g => individual.GetGene(g)?.Heritable ?? 0.5f, start, ancestors);

        private float Progress(Func<string, float> value, GenePool start, GenePool ancestors)
        {
            // Weighted by reach: the genes that matter most to this way of life count for most.
            float moved = 0f, whole = 0f;
            foreach (var kv in Reach)
            {
                float room = MathUtil.Clamp01(ancestors.Mean(kv.Key) + kv.Value) - ancestors.Mean(kv.Key);
                float shift = value(kv.Key) - start.Mean(kv.Key);
                moved += Math.Sign(kv.Value) * shift;
                whole += Math.Abs(room);
            }
            return whole <= 0f ? 0f : moved / whole;
        }

        public override string ToString() => Id;
    }
}
