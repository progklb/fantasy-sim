using System;

namespace FantasySim.Legends
{
    /// <summary>Numbers the way a storyteller says them.</summary>
    internal static class NumberWords
    {
        private static readonly string[] Small =
        {
            "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen",
            "seventeen", "eighteen", "nineteen",
        };
        private static readonly string[] Tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

        /// <summary>For example "forty-one" or "a hundred and seven". Numbers of a thousand and up stay digits.</summary>
        public static string Of(int n)
        {
            if (n < 0) throw new ArgumentOutOfRangeException(nameof(n));
            if (n < Small.Length) return Small[n];
            if (n < 100) return Tens[n / 10] + (n % 10 == 0 ? "" : "-" + Small[n % 10]);
            if (n < 1000) return (n < 200 ? "a" : Small[n / 100]) + " hundred" + (n % 100 == 0 ? "" : " and " + Of(n % 100));
            return n.ToString();
        }
    }
}
