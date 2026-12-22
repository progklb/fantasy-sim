using System;
using System.Globalization;
using Groundwork.Foundation;

namespace FantasySim.Stats
{
    /// <summary>
    /// A dice expression such as "2d6+3". Parsed once, rolled many times.
    /// </summary>
    public readonly struct Dice
    {
        public readonly int Count;
        public readonly int Sides;
        public readonly int Bonus;

        public Dice(int count, int sides, int bonus = 0)
        {
            Count = Math.Max(0, count);
            Sides = Math.Max(1, sides);
            Bonus = bonus;
        }

        public static readonly Dice D20 = new Dice(1, 20);

        public int Min => Count + Bonus;
        public int Max => Count * Sides + Bonus;
        public float Average => Count * (Sides + 1) / 2f + Bonus;

        public int Roll(Rng rng)
        {
            int total = Bonus;
            for (int i = 0; i < Count; i++) total += rng.Range(1, Sides);
            return total;
        }

        public Dice WithBonus(int extra) => new Dice(Count, Sides, Bonus + extra);

        /// <summary>Parses "XdY", "XdY+Z" or "XdY-Z". A bare number is a constant.</summary>
        public static Dice Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new FormatException("Empty dice expression.");
            text = text.Trim().ToLowerInvariant();
            int d = text.IndexOf('d');
            if (d < 0) return new Dice(0, 1, int.Parse(text, CultureInfo.InvariantCulture));

            int count = d == 0 ? 1 : int.Parse(text.Substring(0, d), CultureInfo.InvariantCulture);
            string rest = text.Substring(d + 1);
            int bonus = 0;
            int sign = rest.IndexOfAny(new[] { '+', '-' });
            if (sign >= 0)
            {
                bonus = int.Parse(rest.Substring(sign), CultureInfo.InvariantCulture);
                rest = rest.Substring(0, sign);
            }
            return new Dice(count, int.Parse(rest, CultureInfo.InvariantCulture), bonus);
        }

        public static int Roll4d6DropLowest(Rng rng)
        {
            int sum = 0, lowest = int.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                int r = rng.Range(1, 6);
                sum += r;
                if (r < lowest) lowest = r;
            }
            return sum - lowest;
        }

        public override string ToString()
            => Count == 0 ? Bonus.ToString(CultureInfo.InvariantCulture)
             : Bonus == 0 ? $"{Count}d{Sides}"
             : $"{Count}d{Sides}{(Bonus > 0 ? "+" : "")}{Bonus}";
    }
}
