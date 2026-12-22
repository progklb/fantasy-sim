using Groundwork.Foundation;

namespace FantasySim.Stats
{
    public readonly struct CheckResult
    {
        public readonly int Roll;
        public readonly int Total;
        public readonly int Difficulty;

        public CheckResult(int roll, int total, int difficulty)
        {
            Roll = roll; Total = total; Difficulty = difficulty;
        }

        public bool IsCriticalSuccess => Roll == 20;
        public bool IsCriticalFailure => Roll == 1;
        public bool Success => IsCriticalSuccess || (!IsCriticalFailure && Total >= Difficulty);
        public int Margin => Total - Difficulty;
    }

    /// <summary>d20 ability/skill checks and opposed rolls.</summary>
    public static class Checks
    {
        public static CheckResult Roll(Rng rng, int modifier, int difficulty)
        {
            int roll = Dice.D20.Roll(rng);
            return new CheckResult(roll, roll + modifier, difficulty);
        }

        /// <summary>Returns true when side A wins (ties go to the defender, B).</summary>
        public static bool Opposed(Rng rng, int modifierA, int modifierB)
            => Dice.D20.Roll(rng) + modifierA > Dice.D20.Roll(rng) + modifierB;

        /// <summary>Probability (0..1) that a d20 + modifier meets the difficulty.</summary>
        public static float Probability(int modifier, int difficulty)
        {
            int needed = difficulty - modifier;
            if (needed <= 2) return 0.95f;
            if (needed > 20) return 0.05f;
            return (21 - needed) / 20f;
        }
    }
}
