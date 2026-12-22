using System;
using System.Collections.Generic;

namespace FantasySim.Diplomacy
{
    public enum Pact { None, Truce, Alliance, Tribute, War }

    /// <summary>Something one community holds against another. Grievances fade slowly but are quoted when war comes.</summary>
    public sealed class Grievance
    {
        /// <summary>Completes "over ...", e.g. "the killing of Brunhild".</summary>
        public string Reason { get; }
        public float Weight { get; internal set; }
        public long Tick { get; }
        public Grievance(string reason, float weight, long tick) { Reason = reason; Weight = weight; Tick = tick; }
    }

    /// <summary>
    /// How two communities stand with each other. Trust and pacts are shared; grievances belong to one side.
    /// The lower id is always <see cref="A"/>.
    /// </summary>
    public sealed class Relation
    {
        private const int MaxGrievances = 8;
        private readonly List<Grievance> _byA = new List<Grievance>();
        private readonly List<Grievance> _byB = new List<Grievance>();

        public int A { get; }
        public int B { get; }
        /// <summary>-100..100.</summary>
        public float Trust { get; private set; }
        public Pact Pact { get; private set; }
        public long PactSince { get; private set; }
        /// <summary>When a truce runs out. Unused by other pacts.</summary>
        public long PactUntil { get; private set; }
        /// <summary>Who pays, when the pact is <see cref="Diplomacy.Pact.Tribute"/>.</summary>
        public int TributaryId { get; private set; }

        public Relation(int a, int b)
        {
            if (a == b) throw new ArgumentException("A community has no relation with itself.");
            A = Math.Min(a, b); B = Math.Max(a, b);
        }

        public int Other(int id) => id == A ? B : A;

        public void AdjustTrust(float amount) => Trust = Math.Max(-100f, Math.Min(100f, Trust + amount));

        /// <summary>Drifts trust towards what these two peoples would naturally feel.</summary>
        public void Settle(float natural, float rate) => Trust += (natural - Trust) * rate;

        // ---------------- Grievances ----------------

        public IReadOnlyList<Grievance> GrievancesOf(int id) => id == A ? _byA : _byB;

        /// <summary>Everything <paramref name="id"/> holds against the other side, 0..100.</summary>
        public float Grudge(int id)
        {
            float sum = 0f;
            foreach (var g in GrievancesOf(id)) sum += g.Weight;
            return Math.Min(100f, sum);
        }

        public void Wrong(int victim, string reason, float weight, long tick)
        {
            var list = victim == A ? _byA : _byB;
            var same = list.Find(g => g.Reason == reason);
            if (same != null) same.Weight += weight;
            else
            {
                if (list.Count >= MaxGrievances) list.Remove(Lightest(list));
                list.Add(new Grievance(reason, weight, tick));
            }
            AdjustTrust(-weight * 0.5f);
        }

        /// <summary>The grievance that rankles most, or null.</summary>
        public Grievance? WorstOf(int id)
        {
            Grievance? worst = null;
            foreach (var g in GrievancesOf(id)) if (worst == null || g.Weight > worst.Weight) worst = g;
            return worst;
        }

        /// <summary>Time (or a peace treaty) heals. A share of 1 forgets everything.</summary>
        public void Forgive(float share)
        {
            foreach (var list in new[] { _byA, _byB })
            {
                foreach (var g in list) g.Weight *= 1f - share;
                list.RemoveAll(g => g.Weight < 1f);
            }
        }

        private static Grievance Lightest(List<Grievance> list)
        {
            var least = list[0];
            foreach (var g in list) if (g.Weight < least.Weight) least = g;
            return least;
        }

        // ---------------- Pacts ----------------

        internal void SetPact(Pact pact, long tick, long until = long.MaxValue, int tributary = 0)
        {
            Pact = pact; PactSince = tick; PactUntil = until; TributaryId = tributary;
        }
    }
}
