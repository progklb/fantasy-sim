using System;
using System.Linq;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Stats
{
    /// <summary>
    /// A creature's six ability scores (typically 3..20, 10 is average).
    /// Immutable value object: use <see cref="With"/> or <see cref="operator +"/> to derive new sets.
    /// </summary>
    public sealed class AbilityScores
    {
        public const int Count = 6;
        private readonly int[] _scores;

        public AbilityScores(int str, int dex, int con, int intel, int wis, int cha)
        {
            _scores = new[] { str, dex, con, intel, wis, cha };
        }

        private AbilityScores(int[] scores) { _scores = scores; }

        public static AbilityScores Average => new AbilityScores(10, 10, 10, 10, 10, 10);

        public int this[Ability a] => _scores[(int)a];

        public int Strength => _scores[0];
        public int Dexterity => _scores[1];
        public int Constitution => _scores[2];
        public int Intelligence => _scores[3];
        public int Wisdom => _scores[4];
        public int Charisma => _scores[5];

        /// <summary>The classic modifier: (score - 10) / 2, rounded down.</summary>
        public int Modifier(Ability a) => (int)Math.Floor((this[a] - 10) / 2.0);

        /// <summary>Score mapped to a 0..1 scale (3 → 0, 20 → 1). Handy for utility AI weights.</summary>
        public float Normalized(Ability a) => MathUtil.Clamp01((this[a] - 3) / 17f);

        public int Total => _scores.Sum();

        public Ability Highest()
        {
            int best = 0;
            for (int i = 1; i < Count; i++) if (_scores[i] > _scores[best]) best = i;
            return (Ability)best;
        }

        public AbilityScores With(Ability a, int value)
        {
            var copy = (int[])_scores.Clone();
            copy[(int)a] = value;
            return new AbilityScores(copy);
        }

        public AbilityScores Clamp(int min, int max)
            => new AbilityScores(_scores.Select(s => Math.Max(min, Math.Min(max, s))).ToArray());

        public static AbilityScores operator +(AbilityScores a, AbilityScores b)
        {
            var r = new int[Count];
            for (int i = 0; i < Count; i++) r[i] = a._scores[i] + b._scores[i];
            return new AbilityScores(r);
        }

        public int[] ToArray() => (int[])_scores.Clone();

        public static AbilityScores FromArray(int[] values)
        {
            if (values.Length != Count) throw new ArgumentException("Need exactly six scores.");
            return new AbilityScores((int[])values.Clone());
        }

        /// <summary>Rolls each ability with 4d6, dropping the lowest die.</summary>
        public static AbilityScores Roll4d6DropLowest(Rng rng)
        {
            var r = new int[Count];
            for (int i = 0; i < Count; i++) r[i] = new DiceRoll(4, 6).RollDropLowest(rng);
            return new AbilityScores(r);
        }

        public override string ToString()
            => $"STR {Strength} DEX {Dexterity} CON {Constitution} INT {Intelligence} WIS {Wisdom} CHA {Charisma}";
    }
}
