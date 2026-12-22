using System;
using System.Collections.Generic;
using System.Linq;

namespace FantasySim.Economy
{
    /// <summary>An amount of one good, at the price both sides agreed on.</summary>
    public readonly struct Lot
    {
        public readonly Good Good;
        public readonly float Amount;
        public readonly float UnitPrice;
        public Lot(Good good, float amount, float unitPrice) { Good = good; Amount = amount; UnitPrice = unitPrice; }
        public float Value => Amount * UnitPrice;
        public override string ToString() => $"{Amount:0.#} {Good.Name}";
    }

    /// <summary>A planned exchange of goods between two communities.</summary>
    public sealed class Bargain
    {
        /// <summary>What the travellers take with them, most valuable first.</summary>
        public IReadOnlyList<Lot> Exports { get; }
        /// <summary>What they hope to bring back, most valuable first.</summary>
        public IReadOnlyList<Lot> Imports { get; }
        /// <summary>How much better off both sides are together, in units of value.</summary>
        public float Gain { get; }

        internal Bargain(IEnumerable<Lot> exports, IEnumerable<Lot> imports, float gain)
        {
            Exports = exports.OrderByDescending(l => l.Value).ToList();
            Imports = imports.OrderByDescending(l => l.Value).ToList();
            Gain = gain;
        }

        /// <summary>Goods given away for nothing in return.</summary>
        public static Bargain Gift(IEnumerable<Lot> goods) => new Bargain(goods, Array.Empty<Lot>(), 0f);

        public bool IsWorthwhile => Exports.Count > 0 && Imports.Count > 0 && Gain > 0f;
    }

    /// <summary>
    /// Works out who should send what to whom. There is no coin: goods are swapped at the price halfway between what they are
    /// worth in either place, so both sides profit from every unit that changes hands.
    /// </summary>
    public static class Barter
    {
        /// <summary>A good must be worth this many times more at the far end to be worth carrying.</summary>
        public const float WorthCarrying = 1.25f;

        /// <summary>The best exchange that fits in the packs of a caravan travelling from one market to the other and back.</summary>
        public static Bargain Plan(Market home, Market host, float capacity, float unit = 0.5f)
        {
            var atHome = home.Goods.ToDictionary(g => g, home.Stock);
            var atHost = home.Goods.ToDictionary(g => g, host.Stock);
            var exports = new Dictionary<Good, (float Amount, float Value)>();
            var imports = new Dictionary<Good, (float Amount, float Value)>();
            float outLoad = 0f, backLoad = 0f, owed = 0f, gain = 0f;

            for (int guard = 0; guard < 400; guard++)
            {
                // While the host owes us, take something back; otherwise offer something more.
                bool buying = owed > 0f;
                var from = buying ? host : home; var to = buying ? home : host;
                var fromStock = buying ? atHost : atHome; var toStock = buying ? atHome : atHost;
                float room = capacity - (buying ? backLoad : outLoad);
                var ledger = buying ? imports : exports; var opposite = buying ? exports : imports;

                Good? best = null; float bestRatio = WorthCarrying, bestFrom = 0f, bestTo = 0f;
                foreach (var g in home.Goods)
                {
                    if (fromStock[g] < unit || g.Bulk * unit > room || opposite.ContainsKey(g)) continue;
                    float a = from.PriceAt(g, fromStock[g]), b = to.PriceAt(g, toStock[g]);
                    if (b / a > bestRatio) { bestRatio = b / a; best = g; bestFrom = a; bestTo = b; }
                }
                if (best == null) break;

                float price = (bestFrom + bestTo) * 0.5f * unit;
                fromStock[best] -= unit; toStock[best] += unit;
                ledger.TryGetValue(best, out var sum);
                ledger[best] = (sum.Amount + unit, sum.Value + price);
                gain += (bestTo - bestFrom) * unit;
                if (buying) { backLoad += best.Bulk * unit; owed -= price; }
                else { outLoad += best.Bulk * unit; owed += price; }
            }
            return new Bargain(Lots(exports), Lots(imports), gain);
        }

        /// <summary>
        /// What the host really hands over when the caravan arrives, given what it has by then. Planned goods come first, then
        /// whatever else home could use, until the value of the cargo is matched or the host has nothing suitable left.
        /// </summary>
        public static List<Lot> Repay(float cargoValue, Bargain plan, Market home, Market host, float capacity)
        {
            var paid = new List<Lot>();
            float room = capacity;
            var wanted = plan.Imports.Select(l => (l.Good, l.UnitPrice)).ToList();
            foreach (var g in home.Goods.OrderByDescending(g => home.Price(g) / host.Price(g)))
                if (home.Price(g) > host.Price(g) && wanted.All(w => w.Good != g) && plan.Exports.All(e => e.Good != g))
                    wanted.Add((g, (home.Price(g) + host.Price(g)) * 0.5f));
            foreach (var (good, price) in wanted)
            {
                if (cargoValue <= 0.05f || room <= 0.05f) break;
                // Nobody sells what they are themselves short of.
                float spare = Math.Max(0f, host.Stock(good) - host.Want(good) * 0.35f);
                float amount = Math.Min(Math.Min(spare, cargoValue / price), room / good.Bulk);
                if (amount < 0.1f) continue;
                paid.Add(new Lot(good, amount, price));
                cargoValue -= amount * price;
                room -= amount * good.Bulk;
            }
            return paid;
        }

        private static IEnumerable<Lot> Lots(Dictionary<Good, (float Amount, float Value)> goods)
            => goods.Select(k => new Lot(k.Key, k.Value.Amount, k.Value.Value / k.Value.Amount));
    }
}
