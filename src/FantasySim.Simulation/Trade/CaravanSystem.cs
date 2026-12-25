using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Economy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Trade
{
    /// <summary>
    /// Sends caravans between villages that each have what the other lacks, moves them there and back, and keeps the history
    /// of every route. Trade builds trust, wears paths into roads, and can save a hungry neighbour.
    /// </summary>
    public sealed class CaravanSystem : WorldSystem
    {
        private TradeTuning Tuning => _sim.Config.Tuning.Trade;

        private readonly Rng _rng;
        private readonly List<Caravan> _caravans = new List<Caravan>();
        private readonly Dictionary<(int, int), TradeRoute> _routes = new Dictionary<(int, int), TradeRoute>();
        private int _nextId = 1;

        public IReadOnlyList<Caravan> Caravans => _caravans;
        public IEnumerable<TradeRoute> Routes => _routes.Values;

        internal CaravanSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Trade) { _rng = rng; }

        internal Caravan? CaravanOf(Creature c)
        {
            if (c.CaravanId == 0) return null;
            foreach (var x in _caravans) if (x.Id == c.CaravanId) return x;
            c.CaravanId = 0;
            return null;
        }

        /// <summary>The villages this one could trade with: near enough, and on speaking terms.</summary>
        internal IEnumerable<Settlement> Partners(Settlement s)
            => _sim.Settlements.All.Where(o => o != s && o.Population >= TradeSystem.SmallestEconomy && _sim.Diplomacy.InContact(s, o) && OnSpeakingTerms(s, o));

        private bool OnSpeakingTerms(Settlement a, Settlement b)
        {
            var r = _sim.Diplomacy.Ledger.Find(a.Id, b.Id);
            return r == null ? _sim.Diplomacy.NaturalTrust(a, b) > -30f
                : r.Pact != Pact.War && r.Trust > -30f && r.Grudge(a.Id) < 45f && r.Grudge(b.Id) < 45f;
        }

        private TradeRoute RouteBetween(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (!_routes.TryGetValue(key, out var r)) _routes[key] = r = new TradeRoute(a, b);
            return r;
        }

        // ---------------- Setting out ----------------

        internal override void DailyUpdate()
        {
            foreach (var r in _routes.Values) { r.Danger *= 0.985f; r.Traffic *= 0.97f; }
            ForgetOldRoads();
            foreach (var s in _sim.Settlements.All.ToList())
            {
                if (s.Population < 8 || _caravans.Any(c => c.HomeId == s.Id)) continue;
                var village = _sim.Trade.Of(s.Id);
                if (village == null || _sim.Clock.Tick < village.NextCaravanTick) continue;
                if (_rng.Chance(Tuning.ReliefChance) && SendRelief(s)) continue;
                if (_sim.Clock.Season != Season.Winter && _rng.Chance(Tuning.CaravanChance)) SendTraders(s, village);
            }
        }

        private void SendTraders(Settlement s, VillageEconomy village)
        {
            // Food in the larders today is needed today.
            Settlement? best = null; Bargain? deal = null; float bestScore = 0f;
            foreach (var other in Partners(s))
            {
                var plan = Barter.Plan(village.Market, _sim.Trade.Of(other.Id)?.Market ?? village.Market, Tuning.PackSize * 3f);
                if (!plan.IsWorthwhile || plan.Gain < Tuning.LeastGain) continue;
                var route = RouteBetween(s.Id, other.Id);
                float score = plan.Gain / (12f + s.Center.StepsTo(other.Center)) / (1f + route.Danger * 0.4f);
                if (score > bestScore) { bestScore = score; best = other; deal = plan; }
            }
            if (best == null) return;
            var r = RouteBetween(s.Id, best.Id);
            var crew = Crew(s, 3 + (int)Math.Min(4f, r.Danger * 1.5f));
            if (crew.Count >= 2) SetOut(s, best, deal!, r, crew, relief: false);
        }

        /// <summary>A generous village with full larders does not let a friend starve. A mean one is remembered for it.</summary>
        private bool SendRelief(Settlement s)
        {
            var leader = _sim.Creatures.Get(s.LeaderId);
            if (leader == null || s.StoredFood < s.Population * 1.8f) return false;
            foreach (var other in _sim.Settlements.All)
            {
                if (other == s || other.Population < 8 || other.StoredFood > other.Population * 0.35f || !_sim.Diplomacy.InContact(s, other)) continue;
                var relation = _sim.Diplomacy.Ledger.Between(s.Id, other.Id);
                if (relation.Pact == Pact.War) continue;
                float nature = leader.Personality.Altruism + 0.3f * s.Culture.Customs.Strength(Custom.Virtue(Virtues.Hospitality)) + relation.Trust * 0.006f;
                float memory = _sim.Influence.Goodwill(s, other), kindness = nature + memory; // who fed us, and who did not
                if (kindness > 0.55f)
                {
                    var crew = Crew(s, 3);
                    if (crew.Count < 2) return false;
                    float grain = Math.Min(Tuning.PackSize * 3f, s.StoredFood * 0.3f);
                    SetOut(s, other, Bargain.Gift(new[] { new Lot(StandardGoods.Food, grain, 1f) }), RouteBetween(s.Id, other.Id), crew, relief: true);
                    return true;
                }
                if (kindness < 0.35f && (s.StoredFood > s.Population * 3f || memory < 0f)) _sim.Diplomacy.OnGrainWithheld(other, s);
            }
            return false;
        }

        /// <summary>The best talker leads, and strong arms go along if the road is dangerous.</summary>
        private List<Creature> Crew(Settlement s, int size)
        {
            var able = _sim.Diplomacy.AbleBodied(s.Id).Where(c => c.IsAlive && c.WarbandId == 0 && c.CaravanId == 0 && c.QuestArtifactId == 0
                && c.Id != s.LeaderId && c.Position.StepsTo(s.Center) <= 20 && c.Needs.Wellbeing > 0.4f && !HasLittleOnes(c)).ToList();
            size = Math.Min(Math.Min(size, Tuning.LargestCaravan), able.Count / 2);
            if (size < 2) return new List<Creature>();
            var master = able.OrderByDescending(c => c.Skills.Bonus(Skill.Persuasion, c.Abilities) + c.CaravansLed * 2f + c.Personality.Curiosity * 3f).First();
            var crew = new List<Creature> { master };
            crew.AddRange(able.Where(c => c != master).OrderByDescending(c => c.CombatPower * (0.5f + c.Personality.Curiosity)).Take(size - 1));
            return crew;
        }

        private bool HasLittleOnes(Creature c)
            => c.Sex == Sex.Female && c.Children.Any(id => _sim.Creatures.Get(id) is Creature child && !child.IsAdult(_sim.Clock));

        private void SetOut(Settlement home, Settlement host, Bargain plan, TradeRoute route, List<Creature> crew, bool relief)
        {
            var caravan = new Caravan(_nextId++, home.Id, host.Id, plan, relief, route, crew[0].Id, _sim.Clock.Tick) { StartingSize = crew.Count };
            foreach (var lot in plan.Exports) caravan.Pack(lot.Good, _sim.Trade.Withdraw(home, lot.Good, lot.Amount));
            foreach (var c in crew)
            {
                caravan.MemberIds.Add(c.Id);
                c.CaravanId = caravan.Id;
                Provision(home, c);
            }
            _caravans.Add(caravan);
            _sim.Trade.Of(home.Id)!.NextCaravanTick = _sim.Clock.Tick + _sim.Clock.TicksPerDay * 4;
        }

        private void Provision(Settlement s, Creature c)
        {
            if (c.Inventory.Food < 4f) c.Inventory.AddFood(_sim.Diplomacy.TakeFood(s, 4f - c.Inventory.Food));
        }

        // ---------------- On the road ----------------

        /// <summary>Called every hour.</summary>
        internal override void HourlyUpdate()
        {
            for (int i = _caravans.Count - 1; i >= 0; i--)
            {
                var x = _caravans[i];
                var home = _sim.Settlements.Get(x.HomeId); var host = _sim.Settlements.Get(x.HostId);
                var members = Muster(x);
                if (home == null || members.Count == 0)
                {
                    if (home != null) _sim.Events.Publish(new CaravanLostEvent(_sim.Clock.Tick, x, home, host));
                    x.Route.Danger += 0.5f;
                    Disband(i);
                    continue;
                }
                var master = _sim.Creatures.Get(x.MasterId)!;
                long hours = _sim.Clock.Tick - x.PhaseSince;
                bool pointless = host == null || _sim.Diplomacy.Ledger.AtWar(home.Id, host.Id);
                if (pointless && x.Phase != CaravanPhase.Homebound) SetPhase(x, CaravanPhase.Homebound);

                switch (x.Phase)
                {
                    case CaravanPhase.Loading:
                        if (members.Count(c => c.Position.StepsTo(home.Center) <= 5) < members.Count && hours < 12) break;
                        SetPhase(x, CaravanPhase.Outbound);
                        _sim.Events.Publish(new CaravanDepartedEvent(_sim.Clock.Tick, x, home, host!, master));
                        break;

                    case CaravanPhase.Outbound:
                        if (hours > _sim.Clock.TicksPerDay * 7) SetPhase(x, CaravanPhase.Homebound);
                        else if (master.Position.StepsTo(host!.Center) <= 4) SetPhase(x, CaravanPhase.Bartering);
                        break;

                    case CaravanPhase.Bartering:
                        if (hours < 8) break;
                        Exchange(x, home, host!, master, members);
                        SetPhase(x, CaravanPhase.Homebound);
                        break;

                    case CaravanPhase.Homebound:
                        if (master.Position.StepsTo(home.Center) <= 5) Welcome(x, home, master, members, i);
                        else if (hours > _sim.Clock.TicksPerDay * 10) Disband(i);
                        break;
                }
            }
        }

        internal void OnStep(Creature c)
        {
            var x = CaravanOf(c);
            if (x != null && x.MasterId == c.Id && x.Phase == CaravanPhase.Outbound) x.Trail.Add(c.Position);
        }

        private void Exchange(Caravan x, Settlement home, Settlement host, Creature master, List<Creature> members)
        {
            long now = _sim.Clock.Tick;
            var relation = _sim.Diplomacy.Ledger.Between(home.Id, host.Id);
            var hostMarket = _sim.Trade.Of(host.Id)?.Market; var homeMarket = _sim.Trade.Of(home.Id)?.Market;
            if (hostMarket == null || homeMarket == null || x.Packs.Count == 0) return;

            var given = new List<Lot>(); float value = 0f;
            foreach (var lot in x.Plan.Exports)
            {
                if (!x.Packs.TryGetValue(lot.Good, out var amount) || amount < 0.1f) continue;
                given.Add(new Lot(lot.Good, amount, lot.UnitPrice));
                value += amount * lot.UnitPrice;
                _sim.Trade.Deposit(host, lot.Good, amount);
                x.Packs.Remove(lot.Good);
            }
            if (given.Count == 0) return;

            var received = x.IsRelief ? new List<Lot>() : Barter.Repay(value, x.Plan, homeMarket, hostMarket, Tuning.PackSize * members.Count);
            foreach (var lot in received) x.Pack(lot.Good, _sim.Trade.Withdraw(host, lot.Good, lot.Amount));
            foreach (var c in members) Provision(host, c);

            bool shorted = !x.IsRelief && received.Sum(l => l.Value) < value * 0.5f;
            if (x.IsRelief) relation.AdjustTrust(20f);
            else if (shorted) relation.Wrong(home.Id, "a crooked bargain", 9f, now);
            else relation.AdjustTrust(relation.Trust > 50f ? 1f : 5f);

            var route = x.Route;
            bool first = route.Trips == 0;
            route.Trips++;
            route.Traffic++;
            route.LastTripTick = now;
            route.Trail = x.Trail.ToArray();
            foreach (var lot in given.Concat(received))
            {
                route.Carried.TryGetValue(lot.Good, out var sum);
                route.Carried[lot.Good] = sum + lot.Value;
            }
            master.Skills.Practice(Skill.Persuasion, 6f, master.Abilities);
            _sim.Events.Publish(new CaravanTradedEvent(now, x, home, host, master, given, received, first, shorted));
            NameRoad(route);
        }

        private void Welcome(Caravan x, Settlement home, Creature master, List<Creature> members, int index)
        {
            foreach (var kv in x.Packs) _sim.Trade.Deposit(home, kv.Key, kv.Value);
            var village = _sim.Trade.Of(home.Id);
            if (village != null) village.CaravansHome++;
            foreach (var a in members)
            {
                a.GainExperience(8f);
                foreach (var b in members) if (a != b) a.Relationships.Adjust(b.Id, 5f, _sim.Clock.Tick);
            }
            _sim.Events.Publish(new CaravanReturnedEvent(_sim.Clock.Tick, x, home));
            if (!x.WasRobbed && ++master.CaravansLed == 6 && master.Epithet == null)
            {
                master.Epithet = "the Far-Travelled";
                master.Renown += 4f;
                _sim.Events.Publish(new EpithetEvent(_sim.Clock.Tick, master, master.Epithet, "brought a sixth caravan safely home"));
            }
            Disband(index);
        }

        // ---------------- Roads ----------------

        private void NameRoad(TradeRoute route)
        {
            if (route.IsRoad || route.Trips < 5 || route.Trail.Count < 6) return;
            var map = _sim.World.Map;
            int land = route.Trail.Count(p => !map[p].IsWater);
            if (land == 0 || route.Trail.Count(p => map[p].IsRoad) < land * 0.6f) return;
            route.IsRoad = true;
            bool returning = route.Name != null;
            route.Name ??= ChooseName(route);
            if (!returning) _sim.Events.Publish(new RoadEvent(_sim.Clock.Tick, route, _sim.Settlements.Find(route.A), _sim.Settlements.Find(route.B), opened: true));
        }

        private string ChooseName(TradeRoute route)
        {
            string name = RoadNames.TryGetValue(route.MainGood?.Id ?? "", out var n) ? n : "Long Road";
            if (_routes.Values.All(r => r.Name != "the " + name)) return "the " + name;
            foreach (int id in new[] { route.B, route.A })
            {
                string other = $"the {_sim.Settlements.Find(id)?.Name} Road";
                if (_routes.Values.All(r => r.Name != other)) return other;
            }
            return $"the {_sim.Settlements.Find(route.A)?.Name} {name}";
        }

        private static readonly Dictionary<string, string> RoadNames = new Dictionary<string, string>
        {
            [StandardGoods.Food.Id] = "Grain Road", [StandardGoods.Timber.Id] = "Timber Road", [StandardGoods.Ore.Id] = "Iron Road",
            [StandardGoods.Tools.Id] = "Smiths' Road", [StandardGoods.Herbs.Id] = "Healers' Road", [StandardGoods.Furs.Id] = "Fur Road",
        };

        /// <summary>Grass grows over roads nobody uses any more.</summary>
        private void ForgetOldRoads()
        {
            foreach (var r in _routes.Values)
            {
                if (!r.IsRoad || _sim.Clock.Tick - r.LastTripTick < _sim.Clock.TicksPerYear * 2) continue;
                if (r.Trail.Count(p => _sim.World.Map[p].IsRoad) > r.Trail.Count * 0.3f) continue; // still in use by someone
                r.IsRoad = false;
                _sim.Events.Publish(new RoadEvent(_sim.Clock.Tick, r, _sim.Settlements.Find(r.A), _sim.Settlements.Find(r.B), opened: false));
            }
        }

        // ---------------- Bookkeeping ----------------

        private List<Creature> Muster(Caravan x)
        {
            var members = new List<Creature>();
            foreach (var id in x.MemberIds.ToList())
            {
                var c = _sim.Creatures.Get(id);
                if (c == null || !c.IsAlive || c.SettlementId != x.HomeId) { x.MemberIds.Remove(id); if (c != null) c.CaravanId = 0; }
                else members.Add(c);
            }
            if (members.Count > 0 && !x.MemberIds.Contains(x.MasterId)) x.MasterId = members[0].Id;
            return members;
        }

        private void SetPhase(Caravan x, CaravanPhase phase) { x.Phase = phase; x.PhaseSince = _sim.Clock.Tick; }

        private void Disband(int index)
        {
            foreach (var id in _caravans[index].MemberIds) { var c = _sim.Creatures.Get(id); if (c != null) c.CaravanId = 0; }
            _caravans.RemoveAt(index);
        }
    }
}
