using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Economy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.World.Map;
using Groundwork.Foundation;
using Groundwork.Names;

namespace FantasySim.Simulation.Trade
{
    /// <summary>People who have left their villages to live off other people's caravans.</summary>
    public sealed class Gang
    {
        public int Id { get; }
        public string Name { get; }
        public TradeRoute Route { get; }
        /// <summary>The village most of them came from, or 0.</summary>
        public int OriginId { get; }
        public GridPoint Hideout { get; }
        public EntityId LeaderId { get; internal set; }
        public long FormedTick { get; }
        public int Robberies { get; internal set; }
        public IReadOnlyList<EntityId> Members => MemberIds;
        /// <summary>Stolen food still in the hideout.</summary>
        public float Larder { get; internal set; }

        internal List<EntityId> MemberIds { get; } = new List<EntityId>();
        internal long LastRobberyTick { get; set; }
        internal int FightingCaravanId { get; set; }
        internal long FightSince { get; set; }
        internal int FightersAtStart { get; set; }
        internal int CaravanAtStart { get; set; }

        internal Gang(int id, string name, TradeRoute route, int origin, GridPoint hideout, EntityId leader, long tick)
        {
            Id = id; Name = name; Route = route; OriginId = origin; Hideout = hideout; LeaderId = leader; FormedTick = LastRobberyTick = tick;
        }
    }

    /// <summary>
    /// Hungry, homeless and hard-hearted people near a busy trade route may take to robbery. They stop caravans they can
    /// frighten or beat. When the caravans grow too strong, or nobody travels any more, the gang falls apart.
    /// </summary>
    public sealed class BanditSystem : WorldSystem
    {
        private BanditTuning Tuning => _sim.Config.Tuning.Bandits;

        private readonly Rng _rng;
        private readonly List<Gang> _gangs = new List<Gang>();
        private readonly NameBook _names = new NameBook();
        private int _nextId = 1;

        public IReadOnlyList<Gang> Gangs => _gangs;
        private readonly List<Gang> _broken = new List<Gang>();
        /// <summary>Those that have gone their separate ways. People still talk about them.</summary>
        internal IReadOnlyList<Gang> Broken => _broken;

        internal BanditSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Bandits) { _rng = rng; }

        internal Gang? GangOf(Creature c)
        {
            if (c.GangId == 0) return null;
            foreach (var g in _gangs) if (g.Id == c.GangId) return g;
            c.GangId = 0;
            return null;
        }

        /// <summary>Someone has had enough of robbing people.</summary>
        internal void Leave(Creature c)
        {
            var gang = GangOf(c);
            c.GangId = 0;
            if (gang == null) return;
            gang.MemberIds.Remove(c.Id);
            Muster(gang);
        }

        /// <summary>How much two people on opposite sides of a robbery want to fight.</summary>
        internal float FightHostility(Creature a, Creature b)
        {
            if (_gangs.Count == 0 || (a.GangId == 0) == (b.GangId == 0)) return 0f;
            var bandit = a.GangId != 0 ? a : b; var traveller = a.GangId != 0 ? b : a;
            var gang = GangOf(bandit);
            return gang != null && gang.FightingCaravanId != 0 && traveller.CaravanId == gang.FightingCaravanId ? 0.9f : 0f;
        }

        // ---------------- Taking to the road ----------------

        internal override void DailyUpdate()
        {
            foreach (var g in _gangs.ToList()) Live(g);
            if (_gangs.Count >= 3) return;
            // Robbers go where the goods are.
            var route = _sim.Caravans.Routes.Where(r => r.Traffic > 1.2f && r.Trail.Count >= 10 && _gangs.All(g => g.Route != r)).OrderByDescending(r => r.Traffic).ThenBy(r => r.A).ThenBy(r => r.B).FirstOrDefault();
            if (route != null && _rng.Chance(Tuning.GangChance * route.Traffic)) TryForm(route);
        }

        private void TryForm(TradeRoute route)
        {
            var hideout = ChooseHideout(route);
            if (hideout == null) return;
            var recruits = _sim.Creatures.Near(hideout.Value, 25).Where(c => c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock)
                    && c.WarbandId == 0 && c.CaravanId == 0 && c.GangId == 0 && c.Pregnancy == null && c.HealthFraction > 0.6f
                    && c.Id != _sim.Settlements.Get(c.SettlementId)?.LeaderId && Temptation(c) > 0.75f && !HasDependants(c))
                .OrderByDescending(Temptation).ToList();
            if (recruits.Count == 0) return;
            // Outlaws run with those they can stand: the boldest picks companions among people like themselves.
            var leader = recruits.Take(5).OrderByDescending(c => c.Personality.Bravery + c.Personality.Aggression).First();
            var gang = recruits.Where(c => c == leader || Disposition.Between(_sim, c.Species, leader.Species) >= 0f).Take(Tuning.LargestGang).ToList();
            if (!gang.Contains(leader)) gang[gang.Count - 1] = leader;
            if (gang.Count < Tuning.SmallestGang) return;

            int origin = gang.GroupBy(c => c.SettlementId).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
            var g = new Gang(_nextId++, _names.Take(() => GangNames.Invent(_rng, "gang")), route, origin, hideout.Value, leader.Id, _sim.Clock.Tick);
            foreach (var c in gang)
            {
                g.MemberIds.Add(c.Id);
                c.GangId = g.Id;
                c.SettlementId = 0;
                c.HomeId = EntityId.None;
                c.Arms = 0; c.Clothing = 0f;
            }
            _gangs.Add(g);
            _sim.Events.Publish(new GangFormedEvent(_sim.Clock.Tick, g, leader, _sim.Settlements.Get(origin), route));
        }

        /// <summary>Hunger and having nothing to lose make robbers of the selfish. The kind go hungry instead.</summary>
        private float Temptation(Creature c)
        {
            var home = _sim.Settlements.Get(c.SettlementId);
            float need = (1f - c.Needs.Satisfaction(Needs.StandardNeeds.Hunger)) * 0.5f + (home == null ? 0.35f : c.HomeId.IsNone ? 0.2f : 0f)
                         + (home != null && home.StoredFood < home.Population * 0.5f ? 0.25f : 0f);
            float greed = (1f - c.Personality.Altruism) * 0.7f + c.Personality.Aggression * 0.2f + (c.Calling == Calling.Rogue ? 0.25f : 0f)
                          - 0.3f * c.Personality.Industry;
            return need + greed;
        }

        private bool HasDependants(Creature c)
            => c.Children.Any(id => _sim.Creatures.Get(id) is Creature child && !child.IsAdult(_sim.Clock) && (child.MotherId == c.Id || _sim.Creatures.Get(child.MotherId) == null));

        /// <summary>Good cover beside the road, far from either village.</summary>
        private GridPoint? ChooseHideout(TradeRoute route)
        {
            var a = _sim.Settlements.Get(route.A); var b = _sim.Settlements.Get(route.B);
            if (a == null || b == null) return null;
            var map = _sim.World.Map;
            Tile? best = null; float bestScore = 0f;
            foreach (var p in route.Trail)
            {
                if (_sim.Settlements.All.Any(s => s.Center.StepsTo(p) < 9)) continue;
                foreach (var t in map.TilesInRadius(p, 2))
                {
                    if (!t.IsPassable || t.IsWater || t.IsRoad) continue;
                    float score = (t.IsCave ? 2f : t.Terrain == Terrain.Forest ? 1.2f : t.Terrain == Terrain.Hills ? 1.1f : t.Terrain == Terrain.Swamp ? 0.9f : 0.4f)
                                  + Math.Min(a.Center.StepsTo(t.Position), b.Center.StepsTo(t.Position)) * 0.05f;
                    if (score > bestScore) { bestScore = score; best = t; }
                }
            }
            return best?.Position;
        }

        private static readonly Grammar GangNames = new Grammar().Add("gang", "the {colour} {thing}")
            .Add("colour", "Black", "Grey", "Red", "Ragged", "Silent", "Crooked", "Hollow", "Ash")
            .Add("thing", "Hoods", "Knives", "Crows", "Lanterns", "Hands", "Boots", "Foxes", "Cloaks");

        // ---------------- Living as outlaws ----------------

        private void Live(Gang g)
        {
            Muster(g);
            foreach (var id in g.MemberIds)
            {
                var c = _sim.Creatures.Get(id);
                if (c == null || g.Larder < 1f || c.Inventory.Food >= 1f || c.Position.StepsTo(g.Hideout) > 6) continue;
                g.Larder -= 1f;
                c.Inventory.AddFood(1f);
            }
            g.Larder *= 0.95f;
            if (g.FightingCaravanId != 0) return;
            if (g.MemberIds.Count < 2) Break(g, beaten: false);
            else if (_sim.Clock.Tick - g.LastRobberyTick > _sim.Clock.TicksPerYear && _rng.Chance(0.1f)) Break(g, beaten: false);
        }

        /// <summary>Called every hour.</summary>
        internal override void HourlyUpdate()
        {
            for (int i = _gangs.Count - 1; i >= 0; i--)
            {
                var g = _gangs[i];
                if (g.FightingCaravanId != 0) { Fight(g); continue; }
                foreach (var x in _sim.Caravans.Caravans)
                {
                    if (x.UnderAttack || x.IsRelief && x.Load < 1f || x.Load < 1f || x.Phase != CaravanPhase.Outbound && x.Phase != CaravanPhase.Homebound || x.MetGangs.Contains(g.Id)) continue;
                    var master = _sim.Creatures.Get(x.MasterId);
                    if (master == null || master.Position.StepsTo(g.Hideout) > Tuning.AmbushRange) continue;
                    var robbers = Ready(g);
                    if (robbers.Count < 2) continue;
                    x.MetGangs.Add(g.Id);
                    Stop(g, robbers, x, master);
                    break;
                }
            }
        }

        private List<Creature> Ready(Gang g)
            => g.MemberIds.Select(id => _sim.Creatures.Get(id)).Where(c => c != null && c.IsAlive && c.HealthFraction > 0.45f && c.Position.StepsTo(g.Hideout) <= 11).Select(c => c!).ToList();

        private List<Creature> Standing(Caravan x, GridPoint place)
            => x.MemberIds.Select(id => _sim.Creatures.Get(id)).Where(c => c != null && c.IsAlive && c.HealthFraction > 0.4f && c.Position.StepsTo(place) <= 12).Select(c => c!).ToList();

        private void Stop(Gang g, List<Creature> robbers, Caravan x, Creature master)
        {
            var guards = Standing(x, master.Position);
            float ours = robbers.Sum(c => c.CombatPower), theirs = Math.Max(1f, guards.Sum(c => c.CombatPower));
            if (ours < theirs * 0.6f) return; // not worth dying for
            foreach (var c in robbers.Concat(guards)) { c.Brain?.Interrupt(); c.IsSleeping = false; }
            // A master with nerve and decent odds fights for the cargo; others hand it over and live.
            if (theirs * (0.5f + master.Personality.Bravery) < ours) { Conclude(g, x, succeeded: true, fought: false, master.Position); return; }
            g.FightingCaravanId = x.Id;
            g.FightSince = _sim.Clock.Tick;
            g.FightersAtStart = robbers.Count;
            g.CaravanAtStart = guards.Count;
            x.UnderAttack = true;
        }

        private void Fight(Gang g)
        {
            var x = _sim.Caravans.Caravans.FirstOrDefault(c => c.Id == g.FightingCaravanId);
            var robbers = Ready(g);
            if (x == null) { g.FightingCaravanId = 0; g.LastRobberyTick = _sim.Clock.Tick; g.Robberies++; Muster(g); return; } // they killed everyone
            var guards = Standing(x, g.Hideout);
            long hours = _sim.Clock.Tick - g.FightSince;
            var place = _sim.Creatures.Get(x.MasterId)?.Position ?? g.Hideout;
            if (robbers.Count < g.FightersAtStart * 0.6f || robbers.Count == 0) Conclude(g, x, false, true, place);
            else if (guards.Count < g.CaravanAtStart * 0.6f || guards.Count == 0) Conclude(g, x, true, true, place);
            else if (hours > 10) Conclude(g, x, false, true, place);
        }

        private void Conclude(Gang g, Caravan x, bool succeeded, bool fought, GridPoint place)
        {
            long now = _sim.Clock.Tick;
            int robbersBefore = g.MemberIds.Count, crewBefore = x.MemberIds.Count(id => _sim.Creatures.Get(id) != null);
            int banditDead = fought ? g.MemberIds.Count(id => _sim.Creatures.Get(id) == null) : 0;
            int crewDead = fought ? Math.Max(0, x.StartingSize - crewBefore) : 0;
            Muster(g);
            g.FightingCaravanId = 0;
            x.UnderAttack = false;
            g.LastRobberyTick = now;
            var home = _sim.Settlements.Get(x.HomeId);
            if (succeeded)
            {
                g.Robberies++;
                x.WasRobbed = true;
                g.Larder += x.Packs.TryGetValue(StandardGoods.Food, out var food) ? food : 0f;
                // The rest is sold off quietly for something to eat.
                g.Larder += x.Packs.Where(k => k.Key != StandardGoods.Food).Sum(k => k.Value * k.Key.BaseValue) * 0.3f;
                x.Packs.Clear();
                x.Route.Danger += 1f;
                if (home != null && g.OriginId != 0 && g.OriginId != home.Id && _sim.Settlements.Get(g.OriginId) != null)
                    _sim.Diplomacy.Ledger.Between(home.Id, g.OriginId).Wrong(home.Id, "a robbed caravan", 8f, now);
                foreach (var id in g.MemberIds) _sim.Creatures.Get(id)?.GainExperience(10f);
            }
            else
            {
                x.Route.Danger += 0.3f;
                foreach (var id in x.MemberIds)
                {
                    var c = _sim.Creatures.Get(id);
                    if (c == null) continue;
                    c.GainExperience(20f);
                    c.Renown += 1f;
                }
            }
            if (home != null) _sim.Events.Publish(new RobberyEvent(now, g, x, home, succeeded, fought, crewDead, banditDead, place));
            if (g.MemberIds.Count < 2 || !succeeded && banditDead > 0 && _rng.Chance(0.5f)) Break(g, beaten: !succeeded);
        }

        private void Muster(Gang g)
        {
            g.MemberIds.RemoveAll(id => _sim.Creatures.Get(id) == null);
            if (g.MemberIds.Count > 0 && !g.MemberIds.Contains(g.LeaderId))
                g.LeaderId = g.MemberIds.OrderByDescending(id => _sim.Creatures.Get(id)!.Personality.Bravery).First();
        }

        private void Break(Gang g, bool beaten)
        {
            foreach (var id in g.MemberIds) { var c = _sim.Creatures.Get(id); if (c != null) c.GangId = 0; }
            _gangs.Remove(g);
            _broken.Add(g);
            _sim.Events.Publish(new GangBrokenEvent(_sim.Clock.Tick, g, beaten));
        }
    }
}
