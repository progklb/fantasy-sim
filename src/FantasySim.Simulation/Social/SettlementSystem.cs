using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using FantasySim.World.Flora;
using FantasySim.World.Structures;
using Groundwork.Foundation;
using Groundwork.Names;

namespace FantasySim.Simulation.Social
{
    /// <summary>
    /// Detects villages forming as homes cluster together, tracks residents, elects leaders, tends farms,
    /// passes homes to heirs, and records abandonment.
    /// </summary>
    public sealed class SettlementSystem : WorldSystem
    {
        internal const int Radius = 8;
        /// <summary>How much food a village has for each of its people when it is starving.</summary>
        internal const float NextToNothing = 0.4f;
        private readonly NameBook _names = new NameBook();

        private readonly Dictionary<int, Settlement> _settlements = new Dictionary<int, Settlement>();
        private int _nextId = 1;

        private readonly HouseholdSystem _households;

        internal SettlementSystem(Simulation sim) : base(sim) { _households = new HouseholdSystem(sim, this); }

        public IEnumerable<Settlement> All => _settlements.Values.Where(s => !s.IsAbandoned);
        public IEnumerable<Settlement> History => _settlements.Values;

        public Settlement? Get(int id) => id != 0 && _settlements.TryGetValue(id, out var s) && !s.IsAbandoned ? s : null;

        /// <summary>Any village that ever existed, including abandoned ones.</summary>
        /// <summary>Every village there has ever been, also those that nobody lives in any more.</summary>
        internal IEnumerable<Settlement> Everywhere => _settlements.Values;
        public Settlement? Find(int id) => _settlements.TryGetValue(id, out var s) ? s : null;

        public Settlement? NearestOfSpecies(GridPoint p, SpeciesDefinition species, int radius)
            => All.Where(s => _sim.Species.AreRelated(s.SpeciesId, species.Id) && s.Center.StepsTo(p) <= radius)
                  .OrderBy(s => s.Center.StepsTo(p)).FirstOrDefault();

        internal void OnStructureBuilt(Structure s, Creature builder)
        {
            var near = All.Where(x => x.Center.StepsTo(s.Position) <= Radius).OrderBy(x => x.Center.StepsTo(s.Position)).FirstOrDefault();
            if (near != null)
            {
                // An outcast may put up a hut outside the village, but that does not make it their village.
                if (s.Kind == StructureKind.Hut && (_sim.Influence.WontLiveIn(builder, near) || _sim.Ambitions.IsShunnedBy(builder, near) || _sim.Rumours.Refuses(builder, near))) return;
                Attach(near, s);
                if (s.Kind == StructureKind.Hut && builder.HomeId == s.Id) builder.SettlementId = near.Id;
                return;
            }
            if (s.Kind != StructureKind.Hut || _sim.Ambitions.LivesAlone(builder)) return;

            // A second household nearby turns homesteads into a hamlet.
            var neighbours = _sim.World.Structures.Near(s.Position, Radius)
                .Where(o => o != s && o.Kind == StructureKind.Hut && o.IsComplete && o.SettlementId == 0 && o.OwnerId != s.OwnerId)
                .ToList();
            if (neighbours.Count == 0) return;

            var all = neighbours.Append(s).ToList();
            var center = MiddleOf(all);
            var settlement = new Settlement(_nextId++, _names.Take(() => WorldNames.PlaceName(_sim.Rng)), _sim.Clock.Tick, builder.Species.Id, center, builder.Id);
            _settlements[settlement.Id] = settlement;
            foreach (var x in all) Attach(settlement, x);
            Recount(settlement);
            ElectLeader(settlement);
            _sim.Events.Publish(new SettlementFoundedEvent(_sim.Clock.Tick, settlement, builder));
        }

        /// <summary>Founds a daughter village at a chosen site. Its people travel there and build it themselves.</summary>
        internal Settlement FoundColony(Settlement parent, GridPoint site, Creature founder)
        {
            var colony = new Settlement(_nextId++, _names.Take(() => WorldNames.PlaceName(_sim.Rng)), _sim.Clock.Tick, founder.Species.Id, site, founder.Id, parent.Id);
            _settlements[colony.Id] = colony;
            return colony;
        }

        /// <summary>Sends a group out of a village to found a new one. Returns null if there is nowhere good to go.</summary>
        internal Settlement? SendSettlers(Settlement from, IReadOnlyList<Creature> settlers, bool announce = true, Creature? leader = null)
            => _households.SendSettlers(from, settlers, announce, leader);

        private void Attach(Settlement settlement, Structure s)
        {
            s.SettlementId = settlement.Id;
            if (!settlement.StructureIds.Contains(s.Id)) settlement.StructureIds.Add(s.Id);
        }

        /// <summary>Another village that would take someone in, or null. Leaders and their partners stay where they are.</summary>
        internal Settlement? RefugeFor(Creature c, Settlement from)
            => from.LeaderId == c.Id || !c.PartnerId.IsNone && from.LeaderId == c.PartnerId ? null : _households.BestVillageFor(c, from, 1);

        /// <summary>Someone moves to another village, together with their partner. Their children come along, and they build a home when they arrive.</summary>
        internal void Resettle(Creature c, Settlement to)
        {
            var partner = _sim.Creatures.Get(c.PartnerId);
            foreach (var x in partner != null && partner.SettlementId == c.SettlementId ? new[] { c, partner } : new[] { c })
            {
                LeaveHome(x);
                x.SettlementId = to.Id;
                x.MovedTick = _sim.Clock.Tick;
            }
        }

        /// <summary>Someone has to leave, together with their partner, and has nowhere to go.</summary>
        internal void CastOut(Creature c)
        {
            var partner = _sim.Creatures.Get(c.PartnerId);
            foreach (var x in partner != null && partner.SettlementId == c.SettlementId ? new[] { c, partner } : new[] { c })
            {
                LeaveHome(x);
                x.SettlementId = 0;
                x.MovedTick = _sim.Clock.Tick;
            }
        }

        internal void LeaveHome(Creature c) => _households.LeaveHome(c);

        internal void OnDeath(Creature c)
        {
            // Widowhood
            var partner = _sim.Creatures.Get(c.PartnerId);
            if (partner != null && partner.PartnerId == c.Id) partner.PartnerId = EntityId.None;

            // Inheritance of the home
            var home = _sim.World.Structures.Get(c.HomeId);
            if (home != null && home.OwnerId == c.Id)
            {
                Creature? heir = partner;
                if (heir == null || !heir.IsAlive)
                    heir = c.Children.Select(id => _sim.Creatures.Get(id)).FirstOrDefault(ch => ch != null && ch.IsAlive);
                home.OwnerId = heir?.Id ?? EntityId.None;
            }
            // Thralls collapse when their master dies.
            if (c.Calling == Calling.Necromancer)
                foreach (var t in _sim.Creatures.All.Where(x => x.IsUndead && x.LeaderId == c.Id).ToList())
                    _sim.Kill(t, "unbound when its master died");
        }

        /// <summary>
        /// Gives a homeless adult an empty house in their village, if there is one. Those who belong to no village take any house nearby.
        /// Settlers who have just set out don't: they have left empty houses behind, and would move straight back in.
        /// </summary>
        internal Structure? ClaimVacantHome(Creature c)
        {
            var own = Get(c.SettlementId);
            var vacant = _sim.World.Structures.Nearest(c.Position, 20, s => s.Kind == StructureKind.Hut && s.IsComplete
                && (s.OwnerId.IsNone || _sim.Creatures.Get(s.OwnerId) == null)
                && (own != null ? s.SettlementId == own.Id || s.SettlementId == 0 && own.Center.StepsTo(s.Position) <= Radius
                    : (Get(s.SettlementId) is Settlement village ? _sim.Species.AreRelated(village.SpeciesId, c.Species.Id) && !_sim.Influence.WontLiveIn(c, village) && !_sim.Ambitions.IsShunnedBy(c, village) && !_sim.Rumours.Refuses(c, village) : s.SettlementId == 0)));
            if (vacant == null) return null;
            vacant.OwnerId = c.Id;
            c.HomeId = vacant.Id;
            if (own != null && vacant.SettlementId == 0) Attach(own, vacant);
            if (vacant.SettlementId != 0) c.SettlementId = vacant.SettlementId;
            return vacant;
        }

        /// <summary>Whether someone in the village is putting up a house at the moment.</summary>
        private bool IsBuilding(Settlement s)
            => _sim.Creatures.All.Any(c => c.IsAlive && c.SettlementId == s.Id && _sim.World.Structures.Get(c.HomeId) is { IsComplete: false });

        internal override void DailyUpdate()
        {
            TendFarms();
            _households.DailyUpdate();
            foreach (var s in _settlements.Values.Where(x => !x.IsAbandoned).ToList())
            {
                s.StructureIds.RemoveAll(id => _sim.World.Structures.Get(id) == null);
                Recount(s);
                bool newlyFounded = _sim.Clock.Tick - s.FoundedTick < _sim.Clock.TicksPerYear / 2;
                if (s.StructureIds.Count == 0 && !(newlyFounded && s.Population > 0) && !IsBuilding(s) || (s.Population == 0 && _sim.Clock.Tick - s.FoundedTick > _sim.Clock.TicksPerYear / 2))
                {
                    s.IsAbandoned = true;
                    _sim.Events.Publish(new SettlementAbandonedEvent(_sim.Clock.Tick, s));
                    foreach (var id in s.StructureIds) { var st = _sim.World.Structures.Get(id); if (st != null) st.SettlementId = 0; }
                    foreach (var c in _sim.Creatures.All) if (c.SettlementId == s.Id) c.SettlementId = 0;
                    continue;
                }
                var leader = _sim.Creatures.Get(s.LeaderId);
                if (leader == null || leader.SettlementId != s.Id || _sim.Clock.DayOfSeason == 1 && _sim.Clock.Hour == 0)
                    ElectLeader(s);
            }
        }

        private void Recount(Settlement s)
        {
            var homes = new HashSet<EntityId>(s.StructureIds);
            int pop = 0;
            var species = new Dictionary<string, int>();
            float food = 0f;
            foreach (var id in s.StructureIds) food += _sim.World.Structures.Get(id)?.StoredFood ?? 0f;
            foreach (var c in _sim.Creatures.All)
            {
                if (!c.IsAlive || !c.Species.IsSapient) continue;
                bool resident = homes.Contains(c.HomeId) && !_sim.Ambitions.LivesAlone(c);
                if (resident) c.SettlementId = s.Id;
                // Those who have a house somewhere else have moved away. Those whose house fell down or is still being built have not.
                else if (c.SettlementId == s.Id && _sim.World.Structures.Get(c.HomeId) is Structure elsewhere && elsewhere.IsComplete) c.SettlementId = 0;
                if (c.SettlementId != s.Id) continue;
                pop++;
                species[c.Species.Id] = species.TryGetValue(c.Species.Id, out var n) ? n + 1 : 1;
            }
            s.Population = pop;
            s.PeakPopulation = Math.Max(s.PeakPopulation, pop);
            s.StoredFood = food;
            s.HungryDays = pop >= 8 && food < pop * NextToNothing ? s.HungryDays + 1 : 0;
            if (s.HungryDays >= 2) s.LastHungryTick = _sim.Clock.Tick;
            if (species.Count > 0) s.SpeciesId = species.OrderByDescending(kv => kv.Value).First().Key;
            var structs = s.StructureIds.Select(id => _sim.World.Structures.Get(id)).Where(x => x != null).ToList();
            if (structs.Count > 0)
                s.Center = MiddleOf(structs!);
        }

        /// <summary>The middle of a group of buildings, moved to dry ground people can stand on if it falls in a lake or on a cliff.</summary>
        private GridPoint MiddleOf(IReadOnlyCollection<Structure> buildings)
        {
            var middle = new GridPoint((int)buildings.Average(x => x.Position.X), (int)buildings.Average(x => x.Position.Y));
            return _sim.World.Map.FindNearest(middle, Radius, t => t.IsPassable && !t.IsWater)?.Position ?? middle;
        }

        /// <summary>What the people of a village think of one of them, and what for.</summary>
        public Standing StandingOf(Settlement s, Creature c)
            => new Standing(c, c.Renown, c.Level * 2f, c.Abilities.Modifier(Ability.Charisma) * 3f, c.AgeYears(_sim.Clock) * 0.05f, CultureSystem.Esteem(s, c), c.Treasure?.Majesty ?? 0f, _sim.Ambitions.SupportFor(c, s),
                c.MovedTick > 0 && _sim.Clock.Tick - c.MovedTick < 2 * _sim.Clock.TicksPerYear ? 15f : 0f, _sim.Rumours.StandingOf(c, s));

        /// <summary>Everyone who could lead the village, whoever would be chosen today first.</summary>
        public IReadOnlyList<Standing> Standings(Settlement s)
            => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock)).Select(c => StandingOf(s, c)).OrderByDescending(x => x.Total).ToList();

        /// <summary>Whoever the people would choose today, or null if there is nobody.</summary>
        internal Creature? BestLeader(Settlement s) => Standings(s).Select(x => x.Who).FirstOrDefault();

        internal void ElectLeader(Settlement s)
        {
            var best = BestLeader(s);
            if (best == null || best.Id == s.LeaderId) return;
            var previous = _sim.FindCreature(s.LeaderId);
            s.LeaderId = best.Id;
            best.Renown += 1f;
            _sim.Events.Publish(new LeaderChangedEvent(_sim.Clock.Tick, s, best, previous));
        }

        /// <summary>Fields owned by a living farmer are tended: replanted, watered and weeded.</summary>
        private void TendFarms()
        {
            if (_sim.Clock.Season == Season.Winter) return;
            foreach (var st in _sim.World.Structures.All)
            {
                if (st.Kind != StructureKind.Farm || !st.IsComplete) continue;
                var owner = _sim.Creatures.Get(st.OwnerId);
                if (owner == null && st.SettlementId == 0) continue; // abandoned fields go wild
                var tile = _sim.World.Map[st.Position];
                if (tile.Plant == null || tile.Plant.Kind != PlantKind.Crops)
                    tile.SetPlant(new PlantPatch(PlantSpec.Of(PlantKind.Crops), 1f));
                tile.Plant!.Grow(3.8f * (tile.Scorched > 0 ? 0f : 1f) * (_sim.Trade.Of(st.SettlementId)?.ToolBonus ?? 1f));
                st.Repair(0.5f);
            }
        }
    }
}
