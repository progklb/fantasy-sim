using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Species;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    /// <summary>
    /// Keeps households together: children live with their parents, orphans are taken in, the homeless look for a
    /// village of their own kind, and dying hamlets move to a larger neighbour instead of fading away alone.
    /// </summary>
    internal sealed class HouseholdSystem
    {
        /// <summary>How far people will travel to join a village.</summary>
        private const int TravelRange = 60;
        /// <summary>A hamlet this small considers moving to a larger village.</summary>
        private const int DwindlingPopulation = 4;
        private const int ThrivingPopulation = 6;
        private const float MoveChancePerDay = 0.06f;
        private const float ColonyChancePerDay = 0.04f;
        private const int ColonyRange = 40;

        private readonly Simulation _sim;
        private readonly SettlementSystem _settlements;

        internal HouseholdSystem(Simulation sim, SettlementSystem settlements) { _sim = sim; _settlements = settlements; }

        internal void DailyUpdate()
        {
            foreach (var c in _sim.Creatures.All)
            {
                if (!c.IsAlive || !c.Species.IsSapient) continue;
                if (!c.IsAdult(_sim.Clock)) KeepWithFamily(c);
                else if (c.GangId == 0 && (c.SettlementId == 0 || _settlements.Get(c.SettlementId) == null)) SeekVillage(c);
            }
            foreach (var s in _settlements.All.ToList())
            {
                IntroduceSingles(s);
                ConsiderMoving(s);
                ConsiderColony(s);
            }
        }

        /// <summary>Village life throws unattached neighbours together, so few stay strangers for long.</summary>
        private void IntroduceSingles(Settlement s)
        {
            var singles = _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.PartnerId.IsNone && c.IsAdult(_sim.Clock)
                && !c.IsElder(_sim.Clock) && s.Center.StepsTo(c.Position) <= 20).ToList();
            var women = singles.Where(c => c.Sex == Sex.Female).ToList();
            var men = singles.Where(c => c.Sex == Sex.Male).ToList();
            if (men.Count == 0) return;
            foreach (var w in women)
            {
                if (!w.PartnerId.IsNone) continue;
                var m = _sim.Rng.Pick(men);
                if (!m.PartnerId.IsNone || Disposition.IsCloseBlood(w, m) || !_sim.Species.CanInterbreed(w.Species, m.Species)) continue;
                float spark = 2f + 8f * w.Personality.Compatibility(m.Personality);
                w.Relationships.Adjust(m.Id, spark, _sim.Clock.Tick);
                m.Relationships.Adjust(w.Id, spark, _sim.Clock.Tick);
                _sim.Reproduction.ConsiderCourtship(w, m);
            }
        }

        private void KeepWithFamily(Creature child)
        {
            var guardian = _sim.Creatures.Get(child.MotherId) ?? _sim.Influence.Guardian(child) ?? _sim.Creatures.Get(child.FatherId);
            if (guardian != null)
            {
                child.HomeId = guardian.HomeId;
                child.SettlementId = guardian.SettlementId;
                return;
            }
            if (_sim.World.Structures.Get(child.HomeId) != null && child.SettlementId != 0) return;

            // Orphans are taken in by the household that likes them best, or the kindest within reach.
            Creature? best = null; float bestScore = 0f;
            foreach (var o in _sim.Creatures.Near(child.Position, 15, child))
            {
                if (!o.Species.IsSapient || !o.IsAdult(_sim.Clock) || _sim.World.Structures.Get(o.HomeId) == null) continue;
                float score = o.Personality.Altruism + Disposition.Regard(_sim, o, child) + (Disposition.IsKin(o, child) ? 1f : 0f);
                if (score > bestScore) { bestScore = score; best = o; }
            }
            if (best == null) return;
            child.HomeId = best.HomeId;
            child.SettlementId = best.SettlementId;
            child.LeaderId = best.Id;
        }

        /// <summary>Picks a village for someone who belongs to none. They then travel there and build a home.</summary>
        private void SeekVillage(Creature c)
        {
            c.SettlementId = 0;
            if (_sim.Ambitions.LivesAlone(c)) return;
            if (c.Obsession >= 1f) return; // the mad want no company but that of their treasure
            var partner = _sim.Creatures.Get(c.PartnerId);
            if (partner != null && _settlements.Get(partner.SettlementId) is Settlement theirs && !_sim.Ambitions.IsShunnedBy(c, theirs) && !_sim.Rumours.Refuses(c, theirs)) { c.SettlementId = partner.SettlementId; return; }

            var home = _sim.World.Structures.Get(c.HomeId);
            if (home != null && !_sim.Rng.Chance(MoveChancePerDay)) return; // homesteaders are in less of a hurry
            var village = BestVillageFor(c, null, 2);
            if (_sim.Rumours.IsOn && BestVillageFor(c, null, 2, whateverTheySay: true) is Settlement wanted && wanted != village) _sim.Rumours.OnTurnedAway(c, wanted, village);
            if (village == null) return;
            if (home != null) LeaveHome(c);
            c.SettlementId = village.Id;
        }

        internal Settlement? BestVillageFor(Creature c, Settlement? except, int minPopulation, bool whateverTheySay = false)
        {
            Settlement? best = null; float bestScore = 0f;
            int region = _sim.World.Map.RegionOf(c.Position);
            foreach (var s in _settlements.All)
            {
                if (s == except || s.Population < minPopulation || !_sim.Species.AreRelated(s.SpeciesId, c.Species.Id) && !IsHalfKin(c, s) && !Welcomes(s, c)) continue;
                int distance = s.Center.StepsTo(c.Position);
                if (_sim.Influence.WontLiveIn(c, s) || _sim.Ambitions.IsShunnedBy(c, s) || !whateverTheySay && _sim.Rumours.Refuses(c, s)) continue;
                if (distance > TravelRange || _sim.World.Map.RegionOf(s.Center) != region) continue;
                float score = (4f + s.Population) / (20f + distance);
                if (score > bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        /// <summary>Those of mixed blood are welcome among either parent's people.</summary>
        private bool IsHalfKin(Creature c, Settlement s)
            => _sim.Species.TryGet(s.SpeciesId) is SpeciesDefinition other && _sim.Species.CanInterbreed(c.Species, other)
               && Disposition.Between(_sim, c.Species, other) >= 0f;

        /// <summary>Hospitable villages take in friendly strangers of any race.</summary>
        private bool Welcomes(Settlement s, Creature c)
            => s.Culture.Customs.Observes(Custom.Virtue(Virtues.Hospitality))
               && _sim.Species.TryGet(s.SpeciesId) is SpeciesDefinition other && Disposition.Between(_sim, c.Species, other) >= 0f;

        private void ConsiderMoving(Settlement s)
        {
            if (s.Population == 0 || s.Population > DwindlingPopulation) return;
            if (_sim.Clock.Tick - s.FoundedTick < _sim.Clock.TicksPerYear || !_sim.Rng.Chance(MoveChancePerDay)) return;
            var residents = _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive).ToList();
            var speaker = residents.FirstOrDefault(c => c.Id == s.LeaderId) ?? residents.FirstOrDefault(c => c.IsAdult(_sim.Clock));
            if (speaker == null) return;
            var target = BestVillageFor(speaker, s, System.Math.Max(ThrivingPopulation, s.Population + 1));
            if (target == null) return;
            foreach (var c in residents)
            {
                LeaveHome(c);
                c.SettlementId = target.Id;
                c.MovedTick = _sim.Clock.Tick;
            }
            _sim.Events.Publish(new NewsEvent(_sim.Clock.Tick, $"The last {(residents.Count == 1 ? "soul" : residents.Count + " people")} of {s.Name} left to join {target.Name}.", 2, s.Center));
        }

        /// <summary>Crowded villages send out settlers to found a daughter village on good land.</summary>
        private void ConsiderColony(Settlement s)
        {
            if (s.Population < _sim.Config.Tuning.People.CrowdedVillage || _sim.Clock.Season == Season.Winter) return;
            // The more crowded it is, the sooner people go and the more of them.
            if (!_sim.Rng.Chance(ColonyChancePerDay * s.Population / _sim.Config.Tuning.People.CrowdedVillage)) return;
            int most = System.Math.Max(8, s.Population / 5);
            var founders = new List<Creature>();
            foreach (var c in _sim.Creatures.All)
            {
                if (c.SettlementId != s.Id || c.Id == s.LeaderId || !c.IsAdult(_sim.Clock) || c.IsElder(_sim.Clock)) continue;
                var partner = _sim.Creatures.Get(c.PartnerId);
                if (founders.Contains(c) || partner != null && partner.Id == s.LeaderId) continue;
                if (!_sim.Rng.Chance(0.25f + 0.5f * c.Personality.Curiosity)) continue;
                founders.Add(c);
                if (partner != null && partner.SettlementId == s.Id) founders.Add(partner);
                if (founders.Count >= most) break;
            }
            if (founders.Count >= 5) SendSettlers(s, founders, announce: true);
        }

        /// <summary>Settlers take enough wood for a roof over their heads, and as much food as they can still carry.</summary>
        private static void Pack(Inventory bag)
        {
            float missing = StructureSpec.Of(StructureKind.Hut).WoodCost - bag.Wood;
            if (missing > bag.FreeSpace) bag.TakeFood(missing - bag.FreeSpace + 0.1f); // even a splinter too little is no house
            bag.AddWood(missing);
            bag.AddFood(3f);
        }

        internal Settlement? SendSettlers(Settlement s, IReadOnlyList<Creature> founders, bool announce, Creature? leader = null)
        {
            var site = FindColonySite(s, _sim.Species[s.SpeciesId]);
            if (site == null) return null;

            leader ??= founders.OrderByDescending(c => c.Renown + c.Personality.Bravery * 3f + c.Level).First();
            var colony = _settlements.FoundColony(s, site.Value, leader);
            foreach (var c in founders)
            {
                LeaveHome(c);
                c.SettlementId = colony.Id;
                Pack(c.Inventory);
            }
            colony.LeaderId = leader.Id;
            leader.Renown += 2f;
            if (announce) _sim.Events.Publish(new SettlementFoundedEvent(_sim.Clock.Tick, colony, leader));
            else colony.Culture.InheritFrom(s.Culture);
            return colony;
        }

        private GridPoint? FindColonySite(Settlement s, SpeciesDefinition species)
        {
            var map = _sim.World.Map;
            int region = map.RegionOf(s.Center);
            GridPoint? best = null; float bestScore = float.MinValue;
            for (int i = 0; i < 60; i++)
            {
                var p = map.Clamp(new GridPoint(s.Center.X + _sim.Rng.Range(-ColonyRange, ColonyRange), s.Center.Y + _sim.Rng.Range(-ColonyRange, ColonyRange)));
                if (map.RegionOf(p) != region || !_sim.World.Structures.CanBuildAt(p)) continue;
                int nearest = _settlements.All.Min(o => o.Center.StepsTo(p));
                if (nearest < SettlementSystem.Radius * 2) continue;
                var water = map.FindNearest(p, 6, w => TerrainInfo.IsDrinkable(w.Terrain));
                float score = map[p].Fertility * 2f + (water == null ? -3f : 1f)
                    + (species.PreferredTerrain.Contains(map[p].Terrain) ? 1.5f : 0f) - s.Center.StepsTo(p) * 0.02f;
                if (score > bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        internal void LeaveHome(Creature c)
        {
            var home = _sim.World.Structures.Get(c.HomeId);
            if (home != null && home.OwnerId == c.Id) home.OwnerId = EntityId.None;
            c.HomeId = EntityId.None;
        }
    }
}
