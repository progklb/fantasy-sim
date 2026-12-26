using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Groundwork.Foundation;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Remembers which words this world has heard. The same thing happens in every world, but it should not sound the same: each world
    /// goes through the ways to say something in its own order, and hears all of them before it hears one again. It takes no random
    /// numbers from anybody, so a new way to say something never changes what happens.
    /// </summary>
    internal sealed class Phrasebook
    {
        private readonly int _seed;
        private readonly Dictionary<string, int> _said = new Dictionary<string, int>();

        internal Phrasebook(int seed) { _seed = seed; }

        /// <summary>One of several ways to say the same thing.</summary>
        internal string Pick(string key, params string[] ways)
        {
            if (ways.Length == 1) return ways[0];
            int n = Count(key), turn = n % ways.Length, round = ways.Length == 2 ? 0 : n / ways.Length; // two just take turns
            var order = Order(key, round, ways.Length);
            if (round > 0 && Order(key, round - 1, ways.Length)[ways.Length - 1] == order[0]) (order[0], order[1]) = (order[1], order[0]); // not twice in a row
            return ways[order[turn]];
        }

        /// <summary>
        /// Some lines have an extra detail, written [in brackets] with the punctuation in front of it. It is only told some of the
        /// time, so that not every line ends on one.
        /// </summary>
        internal string Detail(string text, float chance)
        {
            if (text.IndexOf('[') < 0) return text;
            bool isTold = new Rng(_seed ^ Hash("detail") ^ Count("detail") * 486187739).Chance(chance);
            return Regex.Replace(text, @"\[([^\[\]]*)\]", isTold ? "$1" : "");
        }

        private int Count(string key)
        {
            int n = _said.TryGetValue(key, out int said) ? said : 0;
            _said[key] = n + 1;
            return n;
        }

        private int[] Order(string key, int round, int length)
        {
            var rng = new Rng(_seed ^ Hash(key) ^ round * 16777619);
            var order = new int[length];
            for (int i = 0; i < length; i++)
            {
                int j = rng.Next(i + 1);
                order[i] = order[j];
                order[j] = i;
            }
            return order;
        }

        /// <summary>The same on every computer, which <see cref="string.GetHashCode()"/> is not.</summary>
        private static int Hash(string s)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in s) hash = (hash ^ c) * 16777619;
                return (int)hash;
            }
        }
    }
}
