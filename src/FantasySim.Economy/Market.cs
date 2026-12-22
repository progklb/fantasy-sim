using System;
using System.Collections.Generic;

namespace FantasySim.Economy
{
    /// <summary>
    /// The stores of one community and what its people would give for more. Prices are not set by anyone: they follow from
    /// how much there is against how much is wanted.
    /// </summary>
    public sealed class Market
    {
        /// <summary>Prices never leave this range, as a multiple of the base value.</summary>
        public const float CheapestPrice = 0.25f, DearestPrice = 5f;
        private const float Elasticity = 0.8f;

        private readonly Dictionary<Good, float> _stock = new Dictionary<Good, float>();
        private readonly Dictionary<Good, float> _want = new Dictionary<Good, float>();
        private readonly Dictionary<Good, float> _mastery = new Dictionary<Good, float>();
        private readonly List<Good> _goods;

        public Market(IEnumerable<Good> goods) { _goods = new List<Good>(goods); }

        public IReadOnlyList<Good> Goods => _goods;

        // ---------------- Stores ----------------

        public float Stock(Good good) => _stock.TryGetValue(good, out var v) ? v : 0f;
        public void SetStock(Good good, float amount) => _stock[good] = Math.Max(0f, amount);
        public void Add(Good good, float amount) => _stock[good] = Stock(good) + Math.Max(0f, amount);

        /// <summary>Removes up to this much and returns what there was.</summary>
        public float Take(Good good, float amount)
        {
            float taken = Math.Min(Stock(good), Math.Max(0f, amount));
            _stock[good] = Stock(good) - taken;
            return taken;
        }

        /// <summary>The amount people would like to have in store.</summary>
        public float Want(Good good) => _want.TryGetValue(good, out var v) ? v : 0f;
        public void SetWant(Good good, float amount) => _want[good] = Math.Max(0f, amount);

        // ---------------- Prices ----------------

        public float Price(Good good) => PriceAt(good, Stock(good));

        /// <summary>What a unit would be worth if this much were in store.</summary>
        public float PriceAt(Good good, float stock)
        {
            // The small constant keeps tiny stores from swinging wildly.
            const float calm = 0.5f;
            double ratio = (Want(good) + calm) / (Math.Max(0f, stock) + calm);
            return good.BaseValue * (float)Math.Max(CheapestPrice, Math.Min(DearestPrice, Math.Pow(ratio, Elasticity)));
        }

        /// <summary>The price compared with normal: above 1 is dear, below 1 is cheap.</summary>
        public float Dearness(Good good) => Price(good) / good.BaseValue;

        /// <summary>0 (plenty) .. 1 (none at all, and wanted).</summary>
        public float Shortage(Good good) => Want(good) <= 0f ? 0f : Math.Max(0f, 1f - Stock(good) / Want(good));

        // ---------------- Craft ----------------

        /// <summary>How well this community has learned to produce a good, 0..1.</summary>
        public float Mastery(Good good) => _mastery.TryGetValue(good, out var v) ? v : 0f;

        /// <summary>
        /// Making things is how a community gets better at making them. Each unit teaches a little less, and time spent on one
        /// craft is time not spent on the others, so communities drift apart into specialists.
        /// </summary>
        public void Practise(Good good, float amount, float rate = 0.004f, float crowding = 0.35f)
        {
            float effort = Math.Max(0f, amount) * rate;
            _mastery[good] = Math.Min(1f, Mastery(good) + effort * (1f - Mastery(good)));
            foreach (var other in _goods)
                if (other != good && _mastery.TryGetValue(other, out var v)) _mastery[other] = v * Math.Max(0f, 1f - effort * crowding);
        }

        /// <summary>Crafts that are not kept up are slowly forgotten.</summary>
        public void Forget(float share)
        {
            foreach (var g in _goods) if (_mastery.TryGetValue(g, out var v)) _mastery[g] = v * (1f - share);
        }

        /// <summary>
        /// The good this community is known for: one it makes well, and clearly better than its neighbours do. Being good at
        /// what everyone is good at makes nobody famous.
        /// </summary>
        public Good? Speciality(IReadOnlyCollection<Market> neighbours, float threshold = 0.35f, float lead = 0.15f)
        {
            Good? best = null; float bestLead = lead;
            foreach (var g in _goods)
            {
                float mine = Mastery(g), theirs = 0f;
                if (mine < threshold) continue;
                foreach (var n in neighbours) theirs += n.Mastery(g) / neighbours.Count;
                if (mine - theirs > bestLead) { bestLead = mine - theirs; best = g; }
            }
            return best;
        }
    }
}
