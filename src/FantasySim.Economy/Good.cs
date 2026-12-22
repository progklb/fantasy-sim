using System;
using System.Collections.Generic;

namespace FantasySim.Economy
{
    /// <summary>Something that can be made, stored, used and traded. Games may define their own.</summary>
    public sealed class Good
    {
        public string Id { get; }
        /// <summary>How people speak of it, e.g. "iron ore".</summary>
        public string Name { get; }
        /// <summary>What one unit is worth where there is exactly enough of it.</summary>
        public float BaseValue { get; }
        /// <summary>Room one unit takes up in a pack.</summary>
        public float Bulk { get; }

        public Good(string id, string name, float baseValue, float bulk = 1f)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A good needs an id.", nameof(id));
            if (baseValue <= 0f || bulk <= 0f) throw new ArgumentOutOfRangeException(nameof(baseValue), "Value and bulk must be positive.");
            Id = id; Name = name; BaseValue = baseValue; Bulk = bulk;
        }

        public override string ToString() => Name;
    }

    /// <summary>The goods of a simple village economy.</summary>
    public static class StandardGoods
    {
        public static readonly Good Food = new Good("food", "food", 1f);
        public static readonly Good Timber = new Good("timber", "timber", 0.9f);
        public static readonly Good Ore = new Good("ore", "iron ore", 1.8f);
        public static readonly Good Tools = new Good("tools", "tools", 5f);
        public static readonly Good Herbs = new Good("herbs", "healing herbs", 2.5f, 0.5f);
        public static readonly Good Furs = new Good("furs", "furs", 2.5f);

        public static IReadOnlyList<Good> All { get; } = new[] { Food, Timber, Ore, Tools, Herbs, Furs };
    }
}
