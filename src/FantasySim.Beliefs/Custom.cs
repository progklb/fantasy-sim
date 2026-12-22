using System;

namespace FantasySim.Beliefs
{
    public enum CustomKind
    {
        /// <summary>Something the community will not eat. The subject is a species id.</summary>
        FoodTaboo,
        /// <summary>A profession held in special regard. The subject is the profession's name.</summary>
        HonouredCalling,
        /// <summary>A yearly gathering. The subject is one of <see cref="Rites"/>.</summary>
        Rite,
        /// <summary>A shared value. The subject is one of <see cref="Virtues"/>.</summary>
        Virtue
    }

    /// <summary>Well-known rites. Any other string works too; the game decides what a rite does.</summary>
    public static class Rites
    {
        public const string HarvestFeast = "harvest feast";
        public const string MidwinterVigil = "midwinter vigil";
        public const string SpringDance = "spring dance";
        public const string DayOfTheDead = "day of the dead";
        public const string Trial = "trial of youth";
    }

    /// <summary>Well-known virtues.</summary>
    public static class Virtues
    {
        public const string Hospitality = "hospitality";
        public const string Thrift = "thrift";
        public const string Valour = "valour";
    }

    /// <summary>One thing a community does or refuses to do, such as "will not eat boar" or "keeps the harvest feast".</summary>
    public readonly struct Custom : IEquatable<Custom>
    {
        public CustomKind Kind { get; }
        public string Subject { get; }

        public Custom(CustomKind kind, string subject)
        {
            Kind = kind;
            Subject = subject ?? throw new ArgumentNullException(nameof(subject));
        }

        public static Custom Taboo(string species) => new Custom(CustomKind.FoodTaboo, species);
        public static Custom Honour(string calling) => new Custom(CustomKind.HonouredCalling, calling);
        public static Custom Rite(string rite) => new Custom(CustomKind.Rite, rite);
        public static Custom Virtue(string virtue) => new Custom(CustomKind.Virtue, virtue);

        /// <summary>Completes a sentence that starts with a plural subject: "The people of Oakreach ...".</summary>
        public string Describe()
        {
            switch (Kind)
            {
                case CustomKind.FoodTaboo: return "will not eat " + Subject;
                case CustomKind.HonouredCalling: return "honour the " + Subject.ToLowerInvariant() + " above all others";
                case CustomKind.Rite: return "keep the " + Subject;
                default: return "prize " + Subject;
            }
        }

        public bool Equals(Custom other) => Kind == other.Kind && Subject == other.Subject;
        public override bool Equals(object? obj) => obj is Custom c && Equals(c);
        public override int GetHashCode() => ((int)Kind * 397) ^ Subject.GetHashCode();
        public static bool operator ==(Custom a, Custom b) => a.Equals(b);
        public static bool operator !=(Custom a, Custom b) => !a.Equals(b);
        public override string ToString() => Describe();
    }
}
