namespace FantasySim.Legends
{
    /// <summary>What a magical artifact does. Nobody knows until it shows.</summary>
    public enum Enchantment
    {
        None,
        /// <summary>Its bearer lives longer, on borrowed years.</summary>
        LongLife,
        /// <summary>Someone loves its bearer, for as long as the bearer holds it.</summary>
        Love,
        /// <summary>Its bearer is admired and followed.</summary>
        Glory,
        /// <summary>Its bearer makes songs and wonders.</summary>
        Inspiration,
        /// <summary>It fights better than its bearer does.</summary>
        Battle,
        /// <summary>It does not keep its shape.</summary>
        Shifting,
        /// <summary>Whoever is near it falls ill.</summary>
        Blight,
        /// <summary>Its bearer comes to believe that they should rule.</summary>
        Power,
        /// <summary>Its bearer loses hold of what is real.</summary>
        Confusion,
        /// <summary>Its bearer comes to love nothing else, and suspects everyone.</summary>
        Greed,
    }

    public static class Enchantments
    {
        /// <summary>True if it takes hold of its bearer's mind.</summary>
        public static bool Maddens(this Enchantment e) => e == Enchantment.Power || e == Enchantment.Confusion || e == Enchantment.Greed;

        /// <summary>True if a wise village would want to be rid of it.</summary>
        public static bool IsCurse(this Enchantment e) => e == Enchantment.Blight || e.Maddens();

        /// <summary>What it does, as the end of a sentence that begins with its name. Empty if it is not magical.</summary>
        public static string Describe(this Enchantment e) => e switch
        {
            Enchantment.LongLife => "lengthens the life of whoever holds it",
            Enchantment.Love => "wins its bearer a love that lasts only while they hold it",
            Enchantment.Glory => "makes its bearer shine in the eyes of others",
            Enchantment.Inspiration => "fills its bearer with songs and ideas",
            Enchantment.Battle => "strikes harder than the hand that holds it",
            Enchantment.Shifting => "does not keep its shape",
            Enchantment.Blight => "makes those around it ill",
            Enchantment.Power => "whispers to its bearer of ruling",
            Enchantment.Confusion => "clouds its bearer's mind",
            Enchantment.Greed => "turns its bearer against everyone else",
            _ => "",
        };
    }
}
