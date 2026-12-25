using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Engine
{
    /// <summary>
    /// Places the first inhabitants, keeps packs organised, brings migrants when a species dwindles,
    /// notices extinctions and occasionally lets plague loose in crowded places.
    /// </summary>
    public sealed class PopulationSystem : WorldSystem
    {
        private readonly List<string> _extinct = new List<string>();
        private readonly Dictionary<string, long> _mourned = new Dictionary<string, long>();

        internal PopulationSystem(Simulation sim) : base(sim) { }

        internal void SeedInitialPopulation()
        {
            foreach (var species in _sim.Species.All.ToList())
            {
                int count = (int)Math.Round(species.InitialPopulation * _sim.Config.Tuning.People.StartingNumbers);
                if (species.PopulationCap > 0) count = Math.Min(count, species.PopulationCap);
                if (count <= 0) continue;
                if (species.IsSapient) SeedClans(species, count);
                else SeedBeasts(species, count);
            }
        }

        private Tile? FindHabitat(SpeciesDefinition s, Func<Tile, bool>? extra = null)
        {
            var map = _sim.World.Map;
            var tile = map.RandomWalkable(_sim.Rng, t => (s.PreferredTerrain.Length == 0 || s.PreferredTerrain.Contains(t.Terrain)) && (extra == null || extra(t)));
            return tile ?? map.RandomWalkable(_sim.Rng);
        }

        private void SeedClans(SpeciesDefinition species, int count)
        {
            var rng = _sim.Rng;
            while (count > 0)
            {
                int size = Math.Min(count, rng.Range(4, 7));
                count -= size;
                var site = FindHabitat(species, t => _sim.World.Map.FindNearest(t.Position, 6, w => TerrainInfo.IsDrinkable(w.Terrain)) != null);
                if (site == null) return;
                var clan = new List<Creature>();
                string family = WorldNames.FamilyName(species.Id, rng) ?? "";
                for (int i = 0; i < size; i++)
                {
                    float age = i < size - 1
                        ? rng.Range(species.MaturityYears, species.MaturityYears + (species.LifespanYears - species.MaturityYears) * 0.5f)
                        : rng.Range(0.1f, species.MaturityYears * 0.95f);
                    var pos = NearbyWalkable(site.Position, 2);
                    var c = _sim.Factory.CreateFounder(species, pos, age, rng.Chance(0.6f) ? family : null);
                    if (c.IsAdult(_sim.Clock))
                    {
                        _sim.Factory.ApplyCalling(c, _sim.Factory.ChooseCalling(c));
                        c.Inventory.AddFood(rng.Range(1f, 3f));
                        c.Inventory.AddWood(rng.Range(2f, 7f));
                    }
                    clan.Add(c);
                }
                // Clan bonds: they know and (mostly) like each other.
                foreach (var a in clan)
                    foreach (var b in clan)
                        if (a != b) a.Relationships.Adjust(b.Id, rng.Range(15f, 45f), _sim.Clock.Tick, 0.5f);
                // Pair up some adults.
                var adults = clan.Where(c => c.IsAdult(_sim.Clock)).ToList();
                var women = adults.Where(c => c.Sex == Sex.Female).ToList();
                var men = adults.Where(c => c.Sex == Sex.Male).ToList();
                for (int i = 0; i < Math.Min(women.Count, men.Count); i++)
                {
                    if (!rng.Chance(0.7f)) continue;
                    women[i].PartnerId = men[i].Id; men[i].PartnerId = women[i].Id;
                    women[i].Relationships.Adjust(men[i].Id, 40f, 0); men[i].Relationships.Adjust(women[i].Id, 40f, 0);
                    women[i].Relationships.GetOrCreate(men[i].Id).Bond = Bond.Partner;
                    men[i].Relationships.GetOrCreate(women[i].Id).Bond = Bond.Partner;
                    women[i].FamilyName = men[i].FamilyName;
                }
                // The youngest is a child of the first couple, if any.
                var child = clan.Last();
                if (!child.IsAdult(_sim.Clock))
                {
                    var mother = women.FirstOrDefault();
                    if (mother != null)
                    {
                        child.LeaderId = mother.Id;
                        var father = clan.FirstOrDefault(c => c.Id == mother.PartnerId);
                        BeGrownBefore(mother, child);
                        if (father != null) BeGrownBefore(father, child);
                        child.MotherId = mother.Id;
                        child.FatherId = father?.Id ?? EntityId.None;
                        mother.Children.Add(child.Id);
                        father?.Children.Add(child.Id);
                        Kinship.Adopt(mother, child, 70f);
                        if (father != null) Kinship.Adopt(father, child, 55f);
                        child.FamilyName = mother.FamilyName;
                    }
                }
                if (_sim.Culture.IsOn) FoundingCustoms.Teach(clan, rng);
                foreach (var c in clan) { KeepApart(c); _sim.Spawn(c); }
            }
        }

        /// <summary>
        /// Gives a newcomer another first name if someone goes by the same full name already. The names come from random numbers of their
        /// own, so that nothing but the name changes in a world.
        /// </summary>
        private void KeepApart(Creature c)
        {
            if (!c.Species.IsSapient) return;
            var names = new Rng(unchecked(_sim.Config.Seed ^ (int)c.Id.Value * 486187739));
            for (int tries = 0; tries < 20 && _sim.HasNamesake(c); tries++) c.Name = WorldNames.FirstName(c.Species.Root.Id, c.Sex, names);
        }

        /// <summary>Makes a founder old enough to be the parent of this child, with as many years left to live as before.</summary>
        private void BeGrownBefore(Creature parent, Creature child)
        {
            long missing = parent.BirthTick + (long)(parent.Species.MaturityYears * _sim.Clock.TicksPerYear) - child.BirthTick;
            if (missing <= 0) return;
            parent.BirthTick -= missing;
            parent.LifespanTicks += missing;
        }

        private void SeedBeasts(SpeciesDefinition species, int count)
        {
            var rng = _sim.Rng;
            while (count > 0)
            {
                int group = species.Social == SocialStyle.Solitary ? 1 : Math.Min(count, rng.Range(3, 6));
                count -= group;
                var site = FindHabitat(species);
                if (site == null) return;
                Creature? leader = null;
                for (int i = 0; i < group; i++)
                {
                    float age = rng.Range(species.MaturityYears * 0.5f, Math.Max(species.MaturityYears + 0.1f, species.LifespanYears * 0.6f));
                    if (species.Id == "dragon") age = rng.Range(200f, 500f);
                    var c = _sim.Factory.CreateFounder(species, NearbyWalkable(site.Position, 2), age);
                    if (species.Has(Trait.Hoarder)) c.Inventory.AddGold(rng.Range(500f, 2000f));
                    if (species.Social == SocialStyle.Pack)
                    {
                        if (leader == null) leader = c; else c.LeaderId = leader.Id;
                    }
                    _sim.Spawn(c);
                }
            }
        }

        private GridPoint NearbyWalkable(GridPoint p, int radius)
        {
            var map = _sim.World.Map;
            for (int i = 0; i < 20; i++)
            {
                var q = map.Clamp(new GridPoint(p.X + _sim.Rng.Range(-radius, radius), p.Y + _sim.Rng.Range(-radius, radius)));
                if (map[q].IsPassable && !map[q].IsWater && map.IsMainland(q)) return q;
            }
            return p;
        }

        internal override void DailyUpdate()
        {
            var counts = new Dictionary<string, int>();
            foreach (var c in _sim.Creatures.All) counts[c.Species.Id] = counts.TryGetValue(c.Species.Id, out var n) ? n + 1 : 1;

            foreach (var s in _sim.Species.All)
            {
                counts.TryGetValue(s.Id, out int n);
                int line = n; // with cousins of other kinds
                foreach (var kv in counts) if (kv.Key != s.Id && _sim.Species.AreRelated(kv.Key, s.Id)) line += kv.Value;
                if (n == 0 && (s.InitialPopulation > 0 || s.Parent != null) && !_extinct.Contains(s.Id))
                {
                    _extinct.Add(s.Id);
                    // Wolves and bears come and go. That is news once in a while, not every season.
                    if (!s.IsSapient && _mourned.TryGetValue(s.Id, out long last) && _sim.Clock.Tick - last < 8 * _sim.Clock.TicksPerYear) continue;
                    _mourned[s.Id] = _sim.Clock.Tick;
                    _sim.Events.Publish(new ExtinctionEvent(_sim.Clock.Tick, s, line > 0));
                }
                if (n > 0) _extinct.Remove(s.Id);

                if (_sim.Systems.Includes(WorldSystems.Migration) && s.MinViablePopulation > 0 && line < s.MinViablePopulation && _sim.Rng.Chance(_sim.Config.Tuning.Migration.Chance))
                    Migrate(s);
            }

            OrganisePacks();
            MaybePlague();
        }

        private void Migrate(SpeciesDefinition s)
        {
            var map = _sim.World.Map;
            var rng = _sim.Rng;
            // Arrive from a random map edge.
            Tile? entry = null;
            for (int i = 0; i < 200 && entry == null; i++)
            {
                int side = rng.Next(4);
                var p = side switch
                {
                    0 => new GridPoint(rng.Next(map.Width), 1),
                    1 => new GridPoint(rng.Next(map.Width), map.Height - 2),
                    2 => new GridPoint(1, rng.Next(map.Height)),
                    _ => new GridPoint(map.Width - 2, rng.Next(map.Height)),
                };
                var probe = map.FindNearest(p, 10, t => t.IsPassable && !t.IsWater && map.IsMainland(t.Position));
                if (probe != null) entry = probe;
            }
            entry ??= map.RandomWalkable(rng);
            if (entry == null) return;

            int group = s.IsSapient ? rng.Range(2, 4) : rng.Range(2, 5);
            Creature? first = null;
            var band = new List<Creature>();
            string? family = s.IsSapient ? WorldNames.FamilyName(s.Id, rng) : null;
            for (int i = 0; i < group; i++)
            {
                float age = rng.Range(s.MaturityYears, s.MaturityYears + (s.LifespanYears - s.MaturityYears) * 0.3f);
                var c = _sim.Factory.CreateFounder(s, NearbyWalkable(entry.Position, 1), age, family);
                if (s.IsSapient)
                {
                    _sim.Factory.ApplyCalling(c, _sim.Factory.ChooseCalling(c));
                    c.Inventory.AddFood(3f);
                    c.Inventory.AddWood(4f);
                }
                if (first != null) { c.Relationships.Adjust(first.Id, 35f, _sim.Clock.Tick, 0.5f); first.Relationships.Adjust(c.Id, 35f, _sim.Clock.Tick, 0.5f); }
                if (s.Social == SocialStyle.Pack && first != null) c.LeaderId = first.Id;
                first ??= c;
                band.Add(c);
                KeepApart(c);
                _sim.Spawn(c);
                if (i == 0) _sim.Events.Publish(new CreatureArrivedEvent(_sim.Clock.Tick, c, $"a band of {NumberWords.Of(group)} {s.Plural.ToLowerInvariant()} migrated into the land"));
            }
            if (s.IsSapient && _sim.Culture.IsOn) FoundingCustoms.Teach(band, rng);
        }

        private void OrganisePacks()
        {
            foreach (var c in _sim.Creatures.All)
            {
                if (c.Species.Social != SocialStyle.Pack || c.IsInfant(_sim.Clock)) continue;
                var leader = _sim.Creatures.Get(c.LeaderId);
                if (leader != null && leader.IsAlive && leader.Position.StepsTo(c.Position) < 20) continue;
                // Join the strongest nearby packmate, or lead.
                Creature? best = null;
                foreach (var o in _sim.Creatures.Near(c.Position, 12, c))
                    if (o.Species.IsRelatedTo(c.Species) && o.LeaderId.IsNone && o.CombatPower > c.CombatPower && (best == null || o.CombatPower > best.CombatPower)) best = o;
                c.LeaderId = best?.Id ?? EntityId.None;
            }
        }

        private void MaybePlague()
        {
            if (!_sim.Systems.Includes(WorldSystems.Plagues) || !_sim.Rng.Chance(_sim.Config.Tuning.Plagues.Chance)) return;
            var crowded = _sim.Settlements.All.Where(s => s.Population >= 10).ToList();
            if (crowded.Count == 0) return;
            var town = _sim.Rng.Pick(crowded);
            var residents = _sim.Creatures.All.Where(c => c.SettlementId == town.Id && !c.Species.Has(Trait.Hardy)).ToList();
            if (residents.Count == 0) return;
            var patientZero = _sim.Rng.Pick(residents);
            patientZero.Status.Apply(StatusKind.Diseased, _sim.Clock.Tick + _sim.Clock.TicksPerDay * 8);
            _sim.Events.Publish(new OutbreakEvent(_sim.Clock.Tick, patientZero));
        }
    }
}
