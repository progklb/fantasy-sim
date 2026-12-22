using System;

namespace FantasySim.Beliefs
{
    /// <summary>
    /// What one person thinks of the gods. Faith is how sure they are that the gods exist and meddle; devotion is
    /// whether they love them (+1) or hate them (-1). Someone can be certain of the gods and despise them.
    /// </summary>
    public sealed class Belief
    {
        /// <summary>0..1: how firmly they believe.</summary>
        public float Faith { get; private set; }
        /// <summary>-1..1: hatred to love.</summary>
        public float Devotion { get; private set; }

        public float Worship => Faith * Math.Max(0f, Devotion);
        public float Defiance => Faith * Math.Max(0f, -Devotion);

        public Belief() { }
        public Belief(float faith, float devotion) { Set(faith, devotion); }

        public void Set(float faith, float devotion)
        {
            Faith = Math.Max(0f, Math.Min(1f, faith));
            Devotion = Math.Max(-1f, Math.Min(1f, devotion));
        }

        /// <summary>
        /// Experiences something divine. Awe strengthens faith; sentiment moves devotion, with less effect on
        /// those whose minds are nearly made up.
        /// </summary>
        public void Experience(float awe, float sentiment)
        {
            bool confirms = sentiment >= 0f == Devotion >= 0f;
            float room = confirms ? 1f - Math.Abs(Devotion) : 1f;
            Set(Faith + awe * (1f - Faith * 0.5f), Devotion + sentiment * room);
        }

        /// <summary>
        /// Everyday observance: prayer, rites, quiet habit. It keeps belief alive but, unlike a miracle, cannot make
        /// anyone certain.
        /// </summary>
        public void Practise(float faith, float devotion, float ceiling = 0.55f)
        {
            Set(Faith < ceiling ? Math.Min(ceiling, Faith + faith) : Faith,
                Math.Abs(Devotion) < ceiling ? Devotion + devotion : Devotion);
        }

        /// <summary>Talks with another person. The surer they are, the more they sway.</summary>
        public void Hear(Belief other, float rate)
        {
            float pull = rate * other.Faith;
            float faith = other.Faith > Faith ? Faith + (other.Faith - Faith) * pull : Faith;
            Set(faith, Devotion + (other.Devotion - Devotion) * pull);
        }

        /// <summary>Without signs, certainty and feeling both cool with time.</summary>
        public void Fade(float faithLoss, float devotionLoss) => Set(Faith * (1f - faithLoss), Devotion * (1f - devotionLoss));

        /// <summary>What a child of these parents grows up believing.</summary>
        public static Belief Inherit(Belief? mother, Belief? father, float share = 0.7f)
        {
            if (mother == null && father == null) return new Belief();
            var a = mother ?? father!; var b = father ?? mother!;
            return new Belief((a.Faith + b.Faith) * 0.5f * share, (a.Devotion + b.Devotion) * 0.5f * share);
        }
    }
}
