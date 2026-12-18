namespace FantasySim.World.Flora
{
    public enum PlantKind
    {
        None,
        Grass,
        WildGrain,
        Berries,
        Mushrooms,
        FruitTree,
        CactusFruit,
        Lichen,
        /// <summary>Rare luminous herb that restores mana and heals.</summary>
        Moonpetal,
        /// <summary>Cultivated grain sown on farms.</summary>
        Crops
    }

    /// <summary>Static description of a plant species.</summary>
    public sealed class PlantSpec
    {
        public PlantKind Kind { get; }
        public string Name { get; }
        /// <summary>Hunger satisfaction granted per unit eaten.</summary>
        public float Nutrition { get; }
        public float MaxBiomass { get; }
        /// <summary>Biomass regrown per day under ideal conditions.</summary>
        public float GrowthPerDay { get; }
        /// <summary>Grass can only be digested by grazers.</summary>
        public bool GrazersOnly { get; }
        public bool IsMagical { get; }
        /// <summary>Fraction of growth retained in winter (0 = dormant).</summary>
        public float WinterGrowth { get; }

        public PlantSpec(PlantKind kind, string name, float nutrition, float maxBiomass, float growthPerDay,
            bool grazersOnly = false, bool isMagical = false, float winterGrowth = 0.05f)
        {
            Kind = kind; Name = name; Nutrition = nutrition; MaxBiomass = maxBiomass; GrowthPerDay = growthPerDay;
            GrazersOnly = grazersOnly; IsMagical = isMagical; WinterGrowth = winterGrowth;
        }

        private static readonly PlantSpec[] Specs =
        {
            new PlantSpec(PlantKind.None, "nothing", 0, 0, 0),
            new PlantSpec(PlantKind.Grass, "grass", 0.12f, 12, 2.0f, grazersOnly: true, winterGrowth: 0.1f),
            new PlantSpec(PlantKind.WildGrain, "wild grain", 0.22f, 10, 1.3f),
            new PlantSpec(PlantKind.Berries, "berry bushes", 0.18f, 8, 1.2f),
            new PlantSpec(PlantKind.Mushrooms, "mushrooms", 0.16f, 6, 1.2f, winterGrowth: 0.4f),
            new PlantSpec(PlantKind.FruitTree, "fruit trees", 0.25f, 14, 1.0f, winterGrowth: 0f),
            new PlantSpec(PlantKind.CactusFruit, "cactus fruit", 0.15f, 5, 0.25f, winterGrowth: 0.3f),
            new PlantSpec(PlantKind.Lichen, "lichen", 0.08f, 6, 0.3f, winterGrowth: 0.3f),
            new PlantSpec(PlantKind.Moonpetal, "moonpetal", 0.1f, 3, 0.15f, isMagical: true, winterGrowth: 0.5f),
            new PlantSpec(PlantKind.Crops, "crops", 0.25f, 20, 1.5f, winterGrowth: 0f),
        };

        public static PlantSpec Of(PlantKind kind) => Specs[(int)kind];
    }

    /// <summary>A patch of one plant species growing on a tile.</summary>
    public sealed class PlantPatch
    {
        public PlantSpec Spec { get; }
        public float Biomass { get; private set; }

        public PlantPatch(PlantSpec spec, float biomass)
        {
            Spec = spec;
            Biomass = biomass;
        }

        public PlantKind Kind => Spec.Kind;
        public float Fullness => Spec.MaxBiomass <= 0 ? 0 : Biomass / Spec.MaxBiomass;
        public bool HasFood => Biomass >= 1f;

        public void Grow(float amount)
        {
            Biomass += amount;
            if (Biomass > Spec.MaxBiomass) Biomass = Spec.MaxBiomass;
            if (Biomass < 0f) Biomass = 0f;
        }

        /// <summary>Removes up to <paramref name="units"/> of biomass and returns how much was taken.</summary>
        public float Harvest(float units)
        {
            float taken = units < Biomass ? units : Biomass;
            Biomass -= taken;
            return taken;
        }

        public void Destroy() => Biomass = 0f;
    }
}
