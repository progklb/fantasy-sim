using System.Collections.Generic;
using FantasySim.Genetics;
using Groundwork.Foundation;

namespace FantasySim.Evolution
{
    /// <summary>What is typical of a population: the mean of each gene. Genes it does not mention average 0.5.</summary>
    public sealed class GenePool
    {
        private readonly Dictionary<string, float> _means;

        /// <summary>Individuals it was measured from, or 0 if it was declared.</summary>
        public int Count { get; }
        public IReadOnlyDictionary<string, float> Means => _means;

        public GenePool(IEnumerable<KeyValuePair<string, float>> means, int count = 0)
        {
            _means = new Dictionary<string, float>();
            foreach (var kv in means) _means[kv.Key] = MathUtil.Clamp01(kv.Value);
            Count = count;
        }

        public float Mean(string gene) => _means.TryGetValue(gene, out var v) ? v : 0.5f;

        /// <summary>Measures a living population by what it can pass on, not by what happens to show.</summary>
        public static GenePool Of(IEnumerable<Genome> population)
        {
            var sums = new Dictionary<string, float>();
            int n = 0;
            foreach (var genome in population)
            {
                n++;
                foreach (var g in genome.Genes) sums[g.Key] = (sums.TryGetValue(g.Key, out var v) ? v : 0f) + g.Heritable;
            }
            var means = new Dictionary<string, float>();
            foreach (var kv in sums) means[kv.Key] = kv.Value / n;
            return new GenePool(means, n);
        }
    }
}
