using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Economy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Trade
{
    /// <summary>
    /// The economy of each village. People work the land around them for whatever is worth most, at home or to a neighbour,
    /// and get better at what they do often. So a village in the hills drifts into mining and one by the water into fishing,
    /// without anyone deciding it.
    /// </summary>
    public sealed class TradeSystem
    {
        /// <summary>How far from the middle of the village people go to work.</summary>
        internal const int WorkRange = 16;
        /// <summary>Hamlets smaller than this live hand to mouth.</summary>
        internal const int SmallestEconomy = 5;
        private const int MaxSites = 10;
        /// <summary>Below this people would rather sit in the sun.</summary>
        private const float LeastWorth = 0.55f;
        /// <summary>Ore and timber that go into one unit of tools.</summary>
        internal const float OrePerTool = 2f, TimberPerTool = 0.5f;

        private readonly Simulation _sim;
        private readonly Rng _rng;
        private readonly OrderedMap<int, VillageEconomy> _villages = new OrderedMap<int, VillageEconomy>();

        /// <summary>Who has lately been living from which land.</summary>
        public Commons Commons { get; } = new Commons();
        public IEnumerable<VillageEconomy> Villages => _villages.Values;

        internal TradeSystem(Simulation sim, Rng rng)
        {
            _sim = sim;
            _rng = rng;
            sim.Events.Subscribe<SettlementAbandonedEvent>(e => { _villages.Remove(e.Settlement.Id); Commons.Remove(e.Settlement.Id); });
        }

        public VillageEconomy? Of(int villageId) => _villages.TryGetValue(villageId, out var v) ? v : null;

        /// <summary>How much faster this person works thanks to the village's tools.</summary>
        internal float ToolBonus(Creature c) => Of(c.SettlementId)?.ToolBonus ?? 1f;

        /// <summary>Records that someone made use of a place for their village.</summary>
        internal void Use(Creature c, string use, GridPoint place, float amount = 1f)
        {
            if (c.SettlementId != 0 && c.Species.IsSapient) Commons.Visit(c.SettlementId, use, place, amount);
        }

        /// <summary>Where goods are kept and swapped.</summary>
        internal GridPoint StoreOf(Settlement s)
            => _sim.World.Structures.Nearest(s.Center, SettlementSystem.Radius, x => x.Kind == StructureKind.Market && x.IsComplete && x.SettlementId == s.Id)?.Position ?? s.Center;

        // ---------------- The common store ----------------

        internal void Deposit(Settlement s, Good good, float amount)
        {
            var village = Of(s.Id);
            if (village == null || amount <= 0f) return;
            village.Market.Add(good, amount);
            if (good == StandardGoods.Food) _sim.Diplomacy.GiveFood(s, amount);
        }

        internal float Withdraw(Settlement s, Good good, float amount)
        {
            var village = Of(s.Id);
            if (village == null || amount <= 0f) return 0f;
            float taken = village.Market.Take(good, amount);
            return good == StandardGoods.Food ? _sim.Diplomacy.TakeFood(s, taken) : taken;
        }

        // ---------------- The village day ----------------

        internal void DailyUpdate()
        {
            Commons.Fade(0.06f);
            foreach (var s in _sim.Settlements.All.ToList())
            {
                if (!_villages.TryGetValue(s.Id, out var village)) _villages[s.Id] = village = new VillageEconomy(s.Id);
                var people = _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive).ToList();
                CountStores(s, village, people);
                UseUp(s, village, people);
                Equip(village, people);
            }
            // Prices everywhere must be known before anyone decides what is worth making.
            foreach (var s in _sim.Settlements.All) PlanWork(s, _villages[s.Id]);
        }

        private void CountStores(Settlement s, VillageEconomy village, List<Creature> people)
        {
            var m = village.Market;
            int all = people.Count, workers = people.Count(c => c.IsAdult(_sim.Clock));
            int ailing = people.Count(c => c.Status.Has(StatusKind.Diseased) || c.HealthFraction < 0.5f);
            bool coldAhead = _sim.Clock.Season == Season.Autumn || _sim.Clock.Season == Season.Winter;
            float cold = MathUtil.Clamp((18f - _sim.World.Map[s.Center].BaseTemperature) / 12f, 0.2f, 1.5f);

            m.SetStock(StandardGoods.Food, s.StoredFood);
            m.SetWant(StandardGoods.Food, all * (_sim.Clock.Season == Season.Autumn ? 3f : 2f));
            m.SetWant(StandardGoods.Timber, 8f + all * 0.5f);
            m.SetWant(StandardGoods.Tools, workers * 0.7f);
            m.SetWant(StandardGoods.Ore, 1f + OrePerTool * Math.Max(0f, m.Want(StandardGoods.Tools) - m.Stock(StandardGoods.Tools)));
            m.SetWant(StandardGoods.Herbs, all * 0.4f + ailing);
            m.SetWant(StandardGoods.Furs, all * 0.5f * cold * (coldAhead ? 1.4f : 1f));
        }

        /// <summary>Tools wear out, furs get moth-eaten, herbs are used on the sick and timber on leaking roofs.</summary>
        private void UseUp(Settlement s, VillageEconomy village, List<Creature> people)
        {
            var m = village.Market;
            bool winter = _sim.Clock.Season == Season.Winter;
            m.Take(StandardGoods.Tools, m.Stock(StandardGoods.Tools) * 0.035f);
            m.Take(StandardGoods.Furs, m.Stock(StandardGoods.Furs) * (winter ? 0.045f : 0.02f));
            m.Take(StandardGoods.Herbs, m.Stock(StandardGoods.Herbs) * 0.035f);
            // Nobody looks after what nobody needs.
            foreach (var g in m.Goods)
                if (g != StandardGoods.Food && m.Stock(g) > m.Want(g) * 3f + 10f) m.Take(g, (m.Stock(g) - m.Want(g) * 3f - 10f) * 0.05f);
            m.Forget(0.002f);

            foreach (var c in people)
            {
                if (m.Stock(StandardGoods.Herbs) < 0.5f) break;
                bool sick = c.Status.Has(StatusKind.Diseased);
                if (!sick && c.HealthFraction > 0.5f || c.Position.StepsTo(s.Center) > WorkRange) continue;
                m.Take(StandardGoods.Herbs, 0.5f);
                c.Heal(c.MaxHitPoints * 0.2f);
                if (!sick || !_rng.Chance(0.25f)) continue;
                c.Status.Remove(StatusKind.Diseased);
                c.Status.Apply(StatusKind.Immune, _sim.Clock.Tick + _sim.Clock.TicksPerYear * 3);
            }

            foreach (var id in s.Structures)
            {
                if (m.Stock(StandardGoods.Timber) < 1f) break;
                var x = _sim.World.Structures.Get(id);
                if (x == null || !x.IsComplete || x.Spec.WoodCost < 2f || x.Durability > x.Spec.MaxDurability * 0.75f) continue;
                m.Take(StandardGoods.Timber, 0.3f);
                x.Repair(x.Spec.MaxDurability * 0.06f);
            }
        }

        private static void Equip(VillageEconomy village, List<Creature> people)
        {
            var m = village.Market;
            village.Outfitting = MathUtil.Clamp01(m.Stock(StandardGoods.Tools) / Math.Max(1f, m.Want(StandardGoods.Tools)));
            village.Clothing = MathUtil.Clamp01(m.Stock(StandardGoods.Furs) / Math.Max(1f, people.Count * 0.5f));
            foreach (var c in people)
            {
                c.Arms = village.Outfitting >= 0.6f ? 1 : 0;
                c.Clothing = 3f * village.Clothing;
            }
        }

        // ---------------- What to work at ----------------

        private void PlanWork(Settlement s, VillageEconomy village)
        {
            village.JobList.Clear();
            if (s.Population < SmallestEconomy) return;
            if (_sim.Clock.Tick - village.SurveyedTick > _sim.Clock.TicksPerDay * 6) Survey(s, village);

            var m = village.Market;
            var species = _sim.Species.TryGet(s.SpeciesId);
            var customers = _sim.Caravans.Partners(s).Select(p => Of(p.Id)).Where(v => v != null).Select(v => v!.Market).ToList();
            foreach (var info in LivelihoodInfo.All)
            {
                var job = new Job(info);
                if (info.Kind != Livelihood.Smithing)
                {
                    job.Sites.AddRange(village.Sites[info].Where(p => Richness(info.Kind, _sim.World.Map[p]) > 0.15f));
                    if (job.Sites.Count == 0) continue;
                }
                else if (m.Stock(StandardGoods.Ore) < OrePerTool || m.Stock(StandardGoods.Timber) < TimberPerTool) continue;

                // Work is worth what the product fetches here, or a little less than what it fetches next door.
                float price = m.Price(info.Product);
                foreach (var c in customers) price = Math.Max(price, 0.7f * c.Price(info.Product));
                if (info.Kind == Livelihood.Smithing) price -= OrePerTool * m.Price(StandardGoods.Ore) + TimberPerTool * m.Price(StandardGoods.Timber);
                // Nobody forges for the neighbours while their own children are hungry.
                if (info.Product != StandardGoods.Food) price /= Math.Max(1f, m.Dearness(StandardGoods.Food) / 1.5f);
                job.Worth = Math.Max(0f, price) * info.Yield * Craft(village, species, info);
                if (job.Worth > LeastWorth) village.JobList.Add(job);
            }
            village.JobList.Sort((a, b) => b.Worth != a.Worth ? b.Worth.CompareTo(a.Worth) : a.Info.Kind.CompareTo(b.Info.Kind));
            NoteSpeciality(s, village);
            NoteShortages(s, village);
        }

        /// <summary>Talent of the people and experience of the village combined.</summary>
        internal static float Craft(VillageEconomy village, Species.SpeciesDefinition? species, LivelihoodInfo info)
            => (species?.AptitudeFor(info.Product.Id) ?? 1f) * (0.6f + 0.9f * village.Market.Mastery(info.Product));

        /// <summary>Finds the best spots for each kind of work within reach.</summary>
        private void Survey(Settlement s, VillageEconomy village)
        {
            village.SurveyedTick = _sim.Clock.Tick;
            var map = _sim.World.Map;
            int region = map.RegionOf(s.Center);
            var found = LivelihoodInfo.All.ToDictionary(i => i, _ => new List<(GridPoint P, float Score)>());
            foreach (var t in map.TilesInRadius(s.Center, WorkRange))
            {
                if (!t.IsPassable || map.RegionOf(t.Position) != region) continue;
                float distance = t.Position.StepsTo(s.Center);
                foreach (var info in LivelihoodInfo.All)
                {
                    float rich = info.Kind == Livelihood.Smithing ? 0f : Richness(info.Kind, t);
                    if (rich > 0.3f) found[info].Add((t.Position, rich - distance * 0.03f));
                }
            }
            foreach (var kv in found)
                village.Sites[kv.Key] = kv.Value.OrderByDescending(x => x.Score).ThenBy(x => x.P.Y).ThenBy(x => x.P.X).Take(MaxSites).Select(x => x.P).ToList();
        }

        /// <summary>How rewarding a spot is for a kind of work, 0 (nothing there) .. about 1.5. Busy land gives less.</summary>
        internal float Richness(Livelihood kind, Tile t)
        {
            switch (kind)
            {
                case Livelihood.Fishing: return TerrainInfo.IsDrinkable(t.Terrain) ? t.Fish / Tile.MaxFish : 0f;
                case Livelihood.Woodcutting: return t.IsBurning ? 0f : t.Timber / Tile.MaxTimber;
                case Livelihood.Mining: return t.Ore <= 0f ? 0f : 0.5f + Math.Min(1f, t.Ore / 60f);
                case Livelihood.HerbGathering:
                    if (t.IsBurning || t.Scorched > 0 || t.Terrain != Terrain.Forest && t.Terrain != Terrain.Swamp && t.LeyEnergy <= 0.1f || t.IsWater) return 0f;
                    return (0.3f + 0.7f * t.Moisture + t.LeyEnergy) / (1f + Commons.Pressure(LandUse.Herbs, t.Position) / 40f);
                case Livelihood.Trapping:
                    if (t.IsBurning || t.Scorched > 0) return 0f;
                    float wild = t.Terrain == Terrain.Tundra ? 1.2f : t.Terrain == Terrain.Forest ? 0.9f : t.Terrain == Terrain.Hills ? 0.8f : t.Terrain == Terrain.Swamp ? 0.5f : 0f;
                    // Animals in cold country grow thicker coats.
                    return wild * MathUtil.Clamp((26f - t.BaseTemperature) / 16f, 0.4f, 1.3f) / (1f + Commons.Pressure(LandUse.Hunting, t.Position) / 40f);
                default: return 0f;
            }
        }

        /// <summary>A task for this person, the more worthwhile ones more often, or null if nothing needs doing.</summary>
        internal Job? ChooseJob(Creature c)
        {
            var jobs = Of(c.SettlementId)?.JobList;
            if (jobs == null || jobs.Count == 0) return null;
            return _rng.PickWeighted(jobs, j => j.Worth * j.Worth * (1f + 0.15f * c.Abilities.Modifier(j.Info.Ability)));
        }

        /// <summary>A tile gave up the last of its ore. If nothing is left around it either, the vein is finished.</summary>
        internal void OnTileMinedOut(Creature miner, GridPoint place)
        {
            var village = _sim.Settlements.Get(miner.SettlementId);
            if (village == null || _sim.World.Map.TilesInRadius(place, 2).Any(t => t.Ore > 0f)) return;
            _sim.Events.Publish(new VeinExhaustedEvent(_sim.Clock.Tick, village, place));
        }

        internal GridPoint? ChooseSite(Job job) => job.Sites.Count == 0 ? (GridPoint?)null : _rng.Pick(job.Sites);

        // ---------------- News ----------------

        private void NoteSpeciality(Settlement s, VillageEconomy village)
        {
            if (s.Population < 8) return;
            var others = _villages.Values.Where(v => v != village && v.Market.Want(StandardGoods.Food) > 10f).Select(v => v.Market).ToList();
            var best = village.Market.Speciality(others);
            if (best == null || best == village.Speciality) return;
            // A name for something is not lost at the first wobble.
            if (village.Speciality != null && village.Market.Mastery(village.Speciality) > village.Market.Mastery(best) * 0.8f) return;
            village.Speciality = best;
            _sim.Events.Publish(new SpecialityEvent(_sim.Clock.Tick, s, best));
        }

        private void NoteShortages(Settlement s, VillageEconomy village)
        {
            if (s.Population < 8 || _sim.Clock.Tick - s.FoundedTick < _sim.Clock.TicksPerYear) return;
            foreach (var g in village.Market.Goods)
            {
                if (g == StandardGoods.Ore || g == StandardGoods.Timber) continue; // nobody writes songs about these
                bool scarce = village.Market.Dearness(g) >= 2.8f && village.Market.Want(g) >= 2f;
                village.ScarceDays.TryGetValue(g, out int days);
                village.ScarceDays[g] = days = scarce ? days + 1 : 0;
                if (days != 5) continue;
                // It is only news if they once had some, or if they are going hungry.
                if (village.LastShortage.TryGetValue(g, out var last) && _sim.Clock.Tick - last < _sim.Clock.TicksPerYear * 3) continue;
                if (g != StandardGoods.Food && village.CaravansHome == 0 && village.Market.Mastery(g) < 0.1f) continue;
                village.LastShortage[g] = _sim.Clock.Tick;
                _sim.Events.Publish(new ShortageEvent(_sim.Clock.Tick, s, g, village.Market.Dearness(g)));
            }
        }
    }
}
