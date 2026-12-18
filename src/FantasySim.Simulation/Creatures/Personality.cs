using System;
using FantasySim.Genetics;

namespace FantasySim.Simulation.Creatures
{
    /// <summary>
    /// Inherited temperament, each trait 0..1. Personality biases utility scores so that two creatures with
    /// identical needs still behave differently: the brave fight, the curious explore, the kind share.
    /// </summary>
    public sealed class Personality
    {
        public float Aggression { get; }
        public float Sociability { get; }
        public float Curiosity { get; }
        public float Industry { get; }
        public float Altruism { get; }
        public float Bravery { get; }
        public float Libido { get; }

        public Personality(float aggression, float sociability, float curiosity, float industry, float altruism, float bravery, float libido)
        {
            Aggression = aggression; Sociability = sociability; Curiosity = curiosity; Industry = industry;
            Altruism = altruism; Bravery = bravery; Libido = libido;
        }

        public static Personality FromGenome(Genome g) => new Personality(
            g.Get(GeneKeys.Aggression), g.Get(GeneKeys.Sociability), g.Get(GeneKeys.Curiosity), g.Get(GeneKeys.Industry),
            g.Get(GeneKeys.Altruism), g.Get(GeneKeys.Bravery), g.Get(GeneKeys.Libido));

        /// <summary>0..1 similarity; like attracts like.</summary>
        public float Compatibility(Personality o)
        {
            float d = Math.Abs(Aggression - o.Aggression) + Math.Abs(Sociability - o.Sociability) + Math.Abs(Curiosity - o.Curiosity)
                    + Math.Abs(Industry - o.Industry) + Math.Abs(Altruism - o.Altruism) + Math.Abs(Bravery - o.Bravery);
            return Math.Max(0f, 1f - d / 3f);
        }

        /// <summary>A short adjective describing the most pronounced trait.</summary>
        public string Describe()
        {
            (float v, string hi, string lo)[] traits =
            {
                (Aggression, "fierce", "gentle"), (Sociability, "gregarious", "reclusive"), (Curiosity, "curious", "cautious"),
                (Industry, "industrious", "idle"), (Altruism, "kind", "selfish"), (Bravery, "bold", "timid")
            };
            float best = 0f; string word = "ordinary";
            foreach (var t in traits)
            {
                float dev = Math.Abs(t.v - 0.5f);
                if (dev > best && dev > 0.12f) { best = dev; word = t.v > 0.5f ? t.hi : t.lo; }
            }
            return word;
        }
    }
}
