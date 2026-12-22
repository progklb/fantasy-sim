using Groundwork.Foundation;

namespace FantasySim.Genetics
{
    public enum Inheritance
    {
        /// <summary>Expressed value is the mean of both alleles (blending).</summary>
        CoDominant,
        /// <summary>The higher allele is expressed.</summary>
        HighDominant,
        /// <summary>The lower allele is expressed.</summary>
        LowDominant
    }

    /// <summary>A diploid gene: two alleles in 0..1, one inherited from each parent.</summary>
    public sealed class Gene
    {
        public string Key { get; }
        public float AlleleA { get; }
        public float AlleleB { get; }
        public Inheritance Mode { get; }

        public Gene(string key, float a, float b, Inheritance mode = Inheritance.CoDominant)
        {
            Key = key;
            AlleleA = MathUtil.Clamp01(a);
            AlleleB = MathUtil.Clamp01(b);
            Mode = mode;
        }

        /// <summary>The phenotypic value 0..1.</summary>
        public float Expressed
        {
            get
            {
                switch (Mode)
                {
                    case Inheritance.HighDominant: return AlleleA > AlleleB ? AlleleA : AlleleB;
                    case Inheritance.LowDominant: return AlleleA < AlleleB ? AlleleA : AlleleB;
                    default: return (AlleleA + AlleleB) * 0.5f;
                }
            }
        }

        /// <summary>What it passes on to children on average, whichever allele shows.</summary>
        public float Heritable => (AlleleA + AlleleB) * 0.5f;

        /// <summary>Picks one of the two alleles at random (meiosis).</summary>
        public float Gamete(Rng rng) => rng.Chance(0.5f) ? AlleleA : AlleleB;

        public override string ToString() => $"{Key}={Expressed:0.00}";
    }
}
