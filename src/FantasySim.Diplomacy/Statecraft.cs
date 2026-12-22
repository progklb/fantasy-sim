using System;

namespace FantasySim.Diplomacy
{
    /// <summary>The temperament of whoever decides, each trait 0..1.</summary>
    public readonly struct Ruler
    {
        public readonly float Aggression, Bravery, Honour;
        public Ruler(float aggression, float bravery, float honour) { Aggression = aggression; Bravery = bravery; Honour = honour; }
    }

    /// <summary>What a ruler knows when looking at one neighbour.</summary>
    public struct Situation
    {
        public Pact Pact;
        public float Trust;
        /// <summary>What we hold against them, 0..100.</summary>
        public float OurGrudge;
        /// <summary>Our fighting strength over theirs, allies included.</summary>
        public float StrengthRatio;
        /// <summary>Their food stores over ours.</summary>
        public float WealthRatio;
        /// <summary>True if both of us have the same enemy.</summary>
        public bool CommonEnemy;
        /// <summary>True if we are already fighting someone else.</summary>
        public bool BusyFighting;
        /// <summary>True if we could not put a warband in the field at all.</summary>
        public bool TooFewToFight;
        /// <summary>True if we pay tribute to them.</summary>
        public bool WePayTribute;
        /// <summary>How warlike our customs are, roughly -1..1.</summary>
        public float MartialCulture;
    }

    public enum Policy { Nothing, OfferAlliance, DemandTribute, DeclareWar, Betray, RefuseTribute }

    /// <summary>
    /// The judgement of rulers as pure functions: no state, no randomness. The same neighbours look different to
    /// an aggressive ruler and an honourable one.
    /// </summary>
    public static class Statecraft
    {
        /// <summary>The grudge needed before this ruler goes to war.</summary>
        public static float WarThreshold(Ruler ruler, float martialCulture) => 65f - 40f * ruler.Aggression - 10f * martialCulture;

        /// <summary>The strength ratio this ruler wants before starting a fight.</summary>
        public static float OddsWanted(Ruler ruler) => 1.35f - 0.6f * ruler.Bravery;

        public static Policy Consider(Ruler ruler, Situation s)
        {
            if (s.Pact == Pact.War || s.Pact == Pact.Truce) return Policy.Nothing;
            bool strongEnough = !s.BusyFighting && !s.TooFewToFight && s.StrengthRatio >= OddsWanted(ruler);

            if (s.Pact == Pact.Tribute)
                {
                // The longer the payments rankle, the worse the odds a ruler will accept to be rid of them.
                float wanted = 1.5f - 0.5f * ruler.Bravery - 0.008f * s.OurGrudge;
                return s.WePayTribute && s.StrengthRatio > wanted ? Policy.RefuseTribute : Policy.Nothing;
            }

            if (s.Pact == Pact.Alliance)
            {
                bool treacherous = ruler.Honour < 0.45f && ruler.Aggression > 0.4f;
                bool tempted = s.WealthRatio > 1.2f || s.OurGrudge > 30f;
                return treacherous && tempted && strongEnough && s.StrengthRatio > 1.1f ? Policy.Betray : Policy.Nothing;
            }

            if (strongEnough && s.Trust < 10f && s.OurGrudge >= WarThreshold(ruler, s.MartialCulture)) return Policy.DeclareWar;
            if (s.Trust >= 16f || s.CommonEnemy && s.Trust >= 5f) return Policy.OfferAlliance;
            if (!s.BusyFighting && ruler.Aggression > 0.5f && ruler.Honour < 0.6f && s.Trust < 5f && s.StrengthRatio > 1.8f) return Policy.DemandTribute;
            return Policy.Nothing;
        }

        /// <summary>Would this ruler rather pay than fight? The ratio is the demander's strength over ours.</summary>
        public static bool YieldsToDemand(Ruler ruler, float theirStrengthRatio) => theirStrengthRatio * (1.2f - ruler.Bravery) > 1.6f;

        /// <summary>Does this ruler honour an alliance when the call comes?</summary>
        public static bool AnswersCall(Ruler ruler, float trust, float oddsTogether)
            => ruler.Honour * 0.6f + ruler.Bravery * 0.2f + trust * 0.003f + Math.Min(1.5f, oddsTogether) * 0.2f > 0.6f;

        /// <summary>
        /// Is it time to end the war? Losses, a losing record and sheer weariness all push towards peace.
        /// </summary>
        /// <param name="lossShare">Our dead as a share of the fighters we started with.</param>
        /// <param name="score">From <see cref="War.ScoreFor"/>.</param>
        /// <param name="yearsAtWar">How long it has lasted.</param>
        public static bool WantsPeace(Ruler ruler, float lossShare, int score, float yearsAtWar)
            => lossShare * 2.2f + Math.Max(0, -score) * 0.07f + yearsAtWar * 0.35f > 0.6f + 0.5f * ruler.Aggression;
    }
}
