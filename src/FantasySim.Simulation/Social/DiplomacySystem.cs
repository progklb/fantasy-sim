using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Diplomacy;
using FantasySim.Economy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Species;
using FantasySim.Simulation.Trade;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    /// <summary>
    /// Politics between villages. Killings, thefts and schisms leave grudges; shared blood, customs and enemies build
    /// trust. Each village's leader weighs these by temperament and decides whether to ally, demand tribute, fight or
    /// betray. A new leader can therefore change everything.
    /// </summary>
    public sealed class DiplomacySystem : WorldSystem
    {
        private const int SmallestPower = 8;

        private DiplomacyTuning Tuning => _sim.Config.Tuning.Diplomacy;
        private WarTuning WarTuning => _sim.Config.Tuning.War;
        private readonly Rng _rng;
        private readonly Dictionary<int, List<Creature>> _fighters = new Dictionary<int, List<Creature>>();
        private readonly Dictionary<Relation, long> _lastQuarrel = new Dictionary<Relation, long>();
        private readonly OrderedMap<int, (int Attacker, int Defender)> _armiesAtStart = new OrderedMap<int, (int, int)>();

        /// <summary>Relations, pacts and wars, by settlement id.</summary>
        public DiplomaticLedger Ledger { get; }

        internal DiplomacySystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Diplomacy)
        {
            _rng = rng;
            Ledger = new DiplomaticLedger(isBlank: !IsOn);
            Listen<CreatureDiedEvent>(OnDied);
            Listen<SettlementAbandonedEvent>(e => Ledger.Remove(e.Settlement.Id, e.Tick));
            Listen<SchismEvent>(e =>
            {
                Ledger.Between(e.From.Id, e.To.Id).Wrong(e.From.Id, "the schism", 12f, e.Tick);
                Ledger.Between(e.From.Id, e.To.Id).Wrong(e.To.Id, "the schism", 12f, e.Tick);
            });
            Listen<SeasonChangedEvent>(_ => CollectTribute());
        }

        // ---------------- How relations change ----------------

        private void OnDied(CreatureDiedEvent e)
        {
            var victim = e.Creature; var killer = e.Killer;
            if (killer == null || !victim.Species.IsSapient || !killer.Species.IsSapient) return;
            var home = _sim.Settlements.Get(victim.SettlementId);
            var theirs = _sim.Settlements.Get(killer.SettlementId);
            if (home == null || theirs == null || home == theirs) return;
            var war = Ledger.WarBetween(home.Id, theirs.Id);
            war?.RecordDeath(home.Id);
            bool leader = home.LeaderId == victim.Id;
            float weight = (war != null ? 5f : 22f) + (leader ? 20f : 0f);
            if (war == null || leader)
                Ledger.Between(home.Id, theirs.Id).Wrong(home.Id, $"the killing of {victim.FullName}", weight, e.Tick);
        }

        internal void OnTheft(int victimVillage, Creature thief)
        {
            if (!IsOn || victimVillage == 0 || thief.SettlementId == 0 || victimVillage == thief.SettlementId) return;
            Ledger.Between(victimVillage, thief.SettlementId).Wrong(victimVillage, "stolen food", 5f, _sim.Clock.Tick);
        }

        internal void OnMarriage(int a, int b)
        {
            if (IsOn && a != 0 && b != 0 && a != b) Ledger.Between(a, b).AdjustTrust(12f);
        }

        /// <summary>How these two villages would feel about each other if nothing had ever happened between them.</summary>
        internal float NaturalTrust(Settlement a, Settlement b)
        {
            var sa = _sim.Species.TryGet(a.SpeciesId); var sb = _sim.Species.TryGet(b.SpeciesId);
            float trust = sa == null || sb == null ? 0f : Disposition.Between(_sim, sa, sb) * 45f;
            trust += (CustomSet.Similarity(a.Culture.Customs, b.Culture.Customs) - 0.4f) * 25f;
            if (a.ParentId == b.Id || b.ParentId == a.Id) trust += 25f;
            if (a.Worship > 0.25f && b.Defiance > 0.2f || b.Worship > 0.25f && a.Defiance > 0.2f) trust -= 25f;
            // Nothing brings two villages together like a third they both hate.
            foreach (var third in _sim.Settlements.All)
                if (third != a && third != b && Resents(a, third) && Resents(b, third)) { trust += 25f; break; }
            return trust;
        }

        internal bool Resents(Settlement s, Settlement other) => Ledger.Find(s.Id, other.Id)?.Grudge(s.Id) > 25f;

        internal void OnGrainWithheld(Settlement hungry, Settlement hoarder)
        {
            if (!IsOn) return;
            var r = Ledger.Between(hungry.Id, hoarder.Id);
            if (r.GrievancesOf(hungry.Id).Any(g => g.Reason == "withheld grain")) return;
            r.Wrong(hungry.Id, "withheld grain", 14f, _sim.Clock.Tick);
            _sim.Events.Publish(new QuarrelEvent(_sim.Clock.Tick, hungry, hoarder, "withheld grain",
                _sim.Influence.RefuseFood(hungry, hoarder), hungry.Center));
        }

        /// <summary>
        /// Villages quarrel over real things: land and water that both live from, or what each says about the other's gods.
        /// The more they get in each other's way and the less they like each other, the sooner it comes to words.
        /// </summary>
        private void MaybeQuarrel(Settlement a, Settlement b, List<SharedGround>? shared)
        {
            var r = Ledger.Between(a.Id, b.Id);
            if (r.Pact == Pact.War || r.Pact == Pact.Truce) return;
            if (_lastQuarrel.TryGetValue(r, out var last) && _sim.Clock.Tick - last < _sim.Clock.TicksPerYear) return;
            var la = LeaderOf(a); var lb = LeaderOf(b);
            if (la == null || lb == null) return;

            float friction = 0f; SharedGround worst = new SharedGround(LandUse.Forage, a.Center, 0f); float worstWeight = 0f;
            if (shared != null)
                foreach (var g in shared)
                {
                    float w = Math.Min(6f, g.Overlap) * LandUse.Worth(g.Use) * Strain(g);
                    friction += w;
                    if (w > worstWeight) { worstWeight = w; worst = g; }
                }
            bool blasphemy = a.Worship > 0.25f && b.Defiance > 0.2f || b.Worship > 0.25f && a.Defiance > 0.2f;
            if (blasphemy) friction += 4f;
            if (friction < 1.5f) return;

            float temper = la.Personality.Aggression + lb.Personality.Aggression;
            float coolness = MathUtil.Clamp((45f - r.Trust) / 60f, 0.05f, 1.6f) * (r.Pact == Pact.Alliance ? 0.4f : 1f);
            if (!_rng.Chance(0.05f * Math.Min(1.5f, friction / 10f) * temper * coolness * Tuning.Quarrelsomeness)) return;
            _lastQuarrel[r] = _sim.Clock.Tick;

            string cause, detail; var place = a.Center;
            if (blasphemy && worstWeight < 4f)
            {
                var devout = a.Worship > 0.25f && b.Defiance > 0.2f ? a : b;
                cause = "insults to the gods";
                detail = $"{devout.Name} prays, and {(devout == a ? b : a).Name} mocks it";
            }
            else
            {
                place = worst.Place;
                var near = a.Center.StepsTo(place) <= b.Center.StepsTo(place) ? a : b;
                cause = $"{LandUse.PlaceName(worst.Use)} near {near.Name}";
                detail = $"both villages {LandUse.Verb(worst.Use)} there";
            }
            float weight = 10f + Math.Min(16f, friction * 0.8f);
            r.Wrong(a.Id, cause, weight * (0.5f + la.Personality.Aggression), _sim.Clock.Tick);
            r.Wrong(b.Id, cause, weight * (0.5f + lb.Personality.Aggression), _sim.Clock.Tick);
            _sim.Events.Publish(new QuarrelEvent(_sim.Clock.Tick, a, b, cause, detail, place));
        }

        /// <summary>Sharing plenty is easy. Sharing what is running out is not: 0.5 (plenty) .. 1.5 (nearly gone).</summary>
        private float Strain(SharedGround g)
        {
            float left = 0.5f; int n = 0; float sum = 0f;
            foreach (var t in _sim.World.Map.TilesInRadius(g.Place, 1))
                switch (g.Use)
                {
                    case LandUse.Fishing when TerrainInfo.IsDrinkable(t.Terrain): sum += t.Fish / Tile.MaxFish; n++; break;
                    case LandUse.Timber when TerrainInfo.HasTimber(t.Terrain): sum += t.Timber / Tile.MaxTimber; n++; break;
                    case LandUse.Forage when t.Plant != null && !t.Plant.Spec.GrazersOnly: sum += t.Plant.Fullness; n++; break;
                    case LandUse.Mining when t.Ore > 0f: sum += Math.Min(1f, t.Ore / 80f); n++; break;
                }
            if (n > 0) left = sum / n;
            return 1.5f - left;
        }

        // ---------------- Strength ----------------

        /// <summary>Those able to fight for a village today.</summary>
        internal IReadOnlyList<Creature> FightersOf(int villageId)
            => _fighters.TryGetValue(villageId, out var list) ? list : (IReadOnlyList<Creature>)Array.Empty<Creature>();

        /// <summary>Grown villagers fit to work or travel, whether or not they could be spared for a fight.</summary>
        internal IEnumerable<Creature> AbleBodied(int villageId)
            => _sim.Creatures.All.Where(c => c.SettlementId == villageId && c.IsAlive && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock)
                && c.Pregnancy == null && c.HealthFraction > 0.6f && !c.Status.Has(StatusKind.Diseased));

        private void CountFighters()
        {
            _fighters.Clear();
            foreach (var c in _sim.Creatures.All)
            {
                if (c.SettlementId == 0 || !CanFight(c)) continue;
                if (!_fighters.TryGetValue(c.SettlementId, out var list)) _fighters[c.SettlementId] = list = new List<Creature>();
                list.Add(c);
            }
        }

        private bool CanFight(Creature c)
        {
            if (!c.IsAlive || !c.Species.IsSapient || !c.IsAdult(_sim.Clock) || c.IsElder(_sim.Clock)) return false;
            if (c.Pregnancy != null || c.HealthFraction < 0.6f || c.Status.Has(StatusKind.Diseased)) return false;
            if (c.Sex != Sex.Female) return true;
            foreach (var id in c.Children)
            {
                var child = _sim.Creatures.Get(id);
                if (child != null && child.IsInfant(_sim.Clock)) return false;
            }
            return true;
        }

        private float Power(int village) => FightersOf(village).Sum(c => c.CombatPower);

        private float PowerWithAllies(int village, int against)
            => Power(village) + Ledger.AlliesOf(village).Where(a => a != against && !Ledger.AtWar(a, village)).Sum(a => Power(a) * 0.5f);

        internal static Ruler RulerOf(Creature leader)
            => new Ruler(leader.Personality.Aggression, leader.Personality.Bravery, leader.Personality.Altruism);

        private Creature? LeaderOf(Settlement s) => _sim.Creatures.Get(s.LeaderId);

        // ---------------- Daily politics ----------------

        internal override void DailyUpdate()
        {
            CountFighters();
            Ledger.Age(_sim.Clock.Tick, Tuning.GrudgeFading);
            var powers = _sim.Settlements.All.Where(s => s.Population >= SmallestPower).ToList();
            var overlaps = _sim.Land.Commons.Overlaps();
            for (int i = 0; i < powers.Count; i++)
                for (int j = i + 1; j < powers.Count; j++)
                {
                    if (!InContact(powers[i], powers[j])) continue;
                    Ledger.Between(powers[i].Id, powers[j].Id).Settle(NaturalTrust(powers[i], powers[j]), 0.012f);
                    var pair = (Math.Min(powers[i].Id, powers[j].Id), Math.Max(powers[i].Id, powers[j].Id));
                    MaybeQuarrel(powers[i], powers[j], overlaps.TryGetValue(pair, out var shared) ? shared : null);
                }

            foreach (var war in Ledger.Wars.ToList()) ConsiderPeace(war);
            foreach (var s in powers)
                if (_rng.Chance(0.5f)) Govern(s, powers);
        }

        internal bool InContact(Settlement a, Settlement b)
            => a.Center.StepsTo(b.Center) <= Tuning.Reach && _sim.World.Map.RegionOf(a.Center) == _sim.World.Map.RegionOf(b.Center);

        private void Govern(Settlement s, List<Settlement> powers)
        {
            var leader = LeaderOf(s);
            if (leader == null) return;
            var ruler = RulerOf(leader);
            foreach (var other in powers.Where(o => o != s && InContact(s, o)).OrderByDescending(o => Ledger.Between(s.Id, o.Id).Grudge(s.Id)).ToList())
            {
                var policy = Statecraft.Consider(ruler, Assess(s, other));
                if (policy == Policy.Nothing || !_sim.War.IsOn && (policy == Policy.DeclareWar || policy == Policy.Betray)) continue;
                // A pact is given a fair trial before anyone breaks it.
                if (policy == Policy.RefuseTribute || policy == Policy.Betray)
                    if (_sim.Clock.Tick - Ledger.Between(s.Id, other.Id).PactSince < _sim.Clock.TicksPerYear) continue;
                if (_rng.Chance(Haste(policy)) && Enact(policy, s, leader, other)) return;
            }
        }

        private float Haste(Policy p)
        {
            switch (p)
            {
                case Policy.DeclareWar: return WarTuning.Haste;
                case Policy.Betray: return WarTuning.Treachery;
                case Policy.DemandTribute: return Tuning.TributeHaste;
                case Policy.OfferAlliance: return Tuning.AllianceHaste;
                default: return 0.12f;
            }
        }

        private Situation Assess(Settlement s, Settlement other)
        {
            var r = Ledger.Between(s.Id, other.Id);
            var culture = s.Culture.Customs;
            return new Situation
            {
                TooFewToFight = FightersOf(s.Id).Count < WarTuning.SmallestBand + 1,
                Pact = r.Pact,
                Trust = r.Trust,
                OurGrudge = r.Grudge(s.Id),
                StrengthRatio = PowerWithAllies(s.Id, other.Id) / Math.Max(1f, PowerWithAllies(other.Id, s.Id)),
                WealthRatio = (other.StoredFood + 1f) / (s.StoredFood + 1f),
                CommonEnemy = Ledger.WarsOf(s.Id).Any(w => Ledger.AtWar(other.Id, w.EnemyOf(s.Id))),
                BusyFighting = Ledger.WarsOf(s.Id).Any(),
                WePayTribute = r.Pact == Pact.Tribute && r.TributaryId == s.Id,
                MartialCulture = culture.Strength(Custom.Virtue(Virtues.Valour)) * 0.5f + culture.Strength(Custom.Honour(nameof(Calling.Warrior))) * 0.5f
                                 - culture.Strength(Custom.Virtue(Virtues.Hospitality)) * 0.6f,
            };
        }

        private bool Enact(Policy policy, Settlement s, Creature leader, Settlement other)
        {
            long now = _sim.Clock.Tick;
            var theirLeader = LeaderOf(other);
            switch (policy)
            {
                case Policy.OfferAlliance:
                    if (theirLeader == null || Ledger.AlliesOf(s.Id).Count() >= 2 || Ledger.AlliesOf(other.Id).Count() >= 2) return false;
                    if (Ledger.Between(s.Id, other.Id).Grudge(other.Id) > 25f) return false;
                    Ledger.Ally(s.Id, other.Id, now);
                    Publish(PactChange.Allied, s, other, leader);
                    return true;

                case Policy.DemandTribute:
                    if (theirLeader == null || Ledger.OverlordOf(s.Id) != 0 || Ledger.OverlordOf(other.Id) != 0) return false;
                    float ratio = PowerWithAllies(s.Id, other.Id) / Math.Max(1f, PowerWithAllies(other.Id, s.Id));
                    var relation = Ledger.Between(s.Id, other.Id);
                    if (Statecraft.YieldsToDemand(RulerOf(theirLeader), ratio))
                    {
                        Ledger.PayTribute(other.Id, s.Id, now);
                        relation.Wrong(other.Id, "the tribute", 10f, now);
                        Publish(PactChange.TributeAccepted, s, other, leader);
                    }
                    else
                    {
                        relation.Wrong(s.Id, "a refused demand for tribute", 35f, now);
                        relation.Wrong(other.Id, "a demand for tribute", 10f, now);
                        Publish(PactChange.TributeRefused, s, other, leader);
                    }
                    return true;

                case Policy.RefuseTribute:
                    Ledger.Dissolve(s.Id, other.Id, now);
                    Ledger.Between(s.Id, other.Id).Wrong(other.Id, "withheld tribute", 35f, now);
                    Publish(PactChange.TributeEnded, s, other, leader);
                    return true;

                case Policy.DeclareWar:
                    DeclareWar(s, other, leader, Ledger.Between(s.Id, other.Id).WorstOf(s.Id)?.Reason ?? "old hatred");
                    return true;

                case Policy.Betray:
                    DeclareWar(s, other, leader, Ledger.Between(s.Id, other.Id).WorstOf(s.Id)?.Reason ?? "full granaries");
                    return true;
            }
            return false;
        }

        private void DeclareWar(Settlement attacker, Settlement defender, Creature leader, string cause)
        {
            long now = _sim.Clock.Tick;
            var supporters = Ledger.AlliesOf(defender.Id).Where(a => a != attacker.Id).ToList();
            int overlord = Ledger.OverlordOf(defender.Id);
            if (overlord != 0 && overlord != attacker.Id) supporters.Add(overlord);
            var friends = Ledger.AlliesOf(attacker.Id).Where(a => a != defender.Id).ToList();

            var war = Open(attacker, defender, cause);
            _sim.Events.Publish(new WarDeclaredEvent(now, war, attacker, defender, leader));
            if (war.WasBetrayal)
            {
                leader.Epithet = "the Oathbreaker";
                _sim.Events.Publish(new EpithetEvent(now, leader, leader.Epithet, "betrayed an ally"));
                // Everyone hears about a broken oath.
                foreach (var r in Ledger.Relations.Where(r => r.A == attacker.Id || r.B == attacker.Id)) r.AdjustTrust(-15f);
            }

            foreach (int id in supporters) CallToArms(id, defender, attacker, now);
            foreach (int id in friends)
            {
                // Friends of the aggressor join only if they have a score of their own to settle.
                var friend = _sim.Settlements.Get(id);
                if (friend == null || Ledger.PactBetween(id, defender.Id) != Pact.None || Ledger.Between(id, defender.Id).Grudge(id) < 15f) continue;
                Join(friend, defender, attacker, now);
            }
        }

        /// <summary>What a mad leader goes to war over.</summary>
        internal const string ImaginedInsult = "an insult nobody else heard";

        /// <summary>A leader who has lost their mind sends the village to war, whatever the odds. Returns the victim, or null if there is nobody to fight.</summary>
        internal Settlement? WageMadWar(Settlement s, Creature leader)
        {
            if (!_sim.War.IsOn || FightersOf(s.Id).Count < WarTuning.SmallestBand + 1 || Ledger.WarsOf(s.Id).Any()) return null;
            var victims = _sim.Settlements.All.Where(o => o != s && o.Population >= SmallestPower && InContact(s, o)).OrderBy(o => o.Id).ToList();
            if (victims.Count == 0) return null;
            var victim = _rng.Pick(victims);
            DeclareWar(s, victim, leader, ImaginedInsult);
            return victim;
        }

        private War Open(Settlement attacker, Settlement defender, string cause)
        {
            var war = Ledger.DeclareWar(attacker.Id, defender.Id, cause, _sim.Clock.Tick);
            _armiesAtStart[war.Id] = (FightersOf(attacker.Id).Count, FightersOf(defender.Id).Count);
            return war;
        }

        private void CallToArms(int allyId, Settlement victim, Settlement aggressor, long now)
        {
            var ally = _sim.Settlements.Get(allyId);
            var leader = ally == null ? null : LeaderOf(ally);
            if (ally == null || leader == null || Ledger.AtWar(allyId, aggressor.Id)) return;
            var r = Ledger.Between(allyId, victim.Id);
            float odds = (Power(allyId) + Power(victim.Id)) / Math.Max(1f, Power(aggressor.Id));
            // Those bound to both sides stay out of it.
            bool torn = Ledger.PactBetween(allyId, aggressor.Id) == Pact.Alliance;
            if (!torn && Statecraft.AnswersCall(RulerOf(leader), r.Trust, odds)) { Join(ally, aggressor, victim, now); return; }
            if (r.Pact == Pact.Alliance)
            {
                Ledger.Dissolve(allyId, victim.Id, now);
                r.Wrong(victim.Id, "a call that went unanswered", 18f, now);
                Publish(PactChange.AllyForsaken, ally, victim, leader);
            }
        }

        private void Join(Settlement helper, Settlement enemy, Settlement friend, long now)
        {
            if (Ledger.AtWar(helper.Id, enemy.Id)) return;
            var war = Open(helper, enemy, "its friendship with " + friend.Name);
            _sim.Events.Publish(new WarJoinedEvent(now, war, helper, enemy, friend));
        }

        // ---------------- Peace and tribute ----------------

        private void ConsiderPeace(War war)
        {
            var a = _sim.Settlements.Get(war.AttackerId); var d = _sim.Settlements.Get(war.DefenderId);
            if (a == null || d == null || !_rng.Chance(0.3f) || _sim.War.HasBandInField(war)) return;
            // Nobody sues for peace before the first blow, unless the war never comes to anything.
            if (war.Battles == 0 && _sim.Clock.Tick - war.StartedTick < _sim.Clock.TicksPerYear) return;
            var (startA, startD) = _armiesAtStart.TryGetValue(war.Id, out var n) ? n : _armiesAtStart[war.Id] = (FightersOf(a.Id).Count, FightersOf(d.Id).Count);
            bool Wants(Settlement s, int start)
            {
                var leader = LeaderOf(s);
                float years = _sim.Clock.TicksToYears(_sim.Clock.Tick - war.StartedTick);
                return leader == null || FightersOf(s.Id).Count < 3
                    || Statecraft.WantsPeace(RulerOf(leader), war.LossesOf(s.Id) / (float)Math.Max(1, start), war.ScoreFor(s.Id), years);
            }
            bool wantsA = Wants(a, startA), wantsD = Wants(d, startD);
            if (!wantsA && !wantsD) return;

            int score = war.ScoreFor(a.Id);
            var outcome = score >= 3 ? WarOutcome.AttackerVictory : score <= -3 ? WarOutcome.DefenderVictory : WarOutcome.Stalemate;
            // A winner who smells blood fights on, for a while.
            var winner = outcome == WarOutcome.AttackerVictory ? a : outcome == WarOutcome.DefenderVictory ? d : null;
            if (winner != null && (winner == a ? !wantsA : !wantsD) && LeaderOf(winner)?.Personality.Aggression > 0.6f && _rng.Chance(0.6f)) return;

            var loser = winner == null ? null : winner == a ? d : a;
            bool tribute = loser != null && Math.Abs(score) >= 6 && Ledger.OverlordOf(loser.Id) == 0;
            End(war, a, d, outcome, winner, tribute);
        }

        /// <summary>Someone has talked both sides out of it, whoever was winning.</summary>
        internal void TalkIntoPeace(War war)
        {
            var a = _sim.Settlements.Get(war.AttackerId); var d = _sim.Settlements.Get(war.DefenderId);
            if (a != null && d != null) End(war, a, d, WarOutcome.Stalemate, null, false);
        }

        private void End(War war, Settlement a, Settlement d, WarOutcome outcome, Settlement? winner, bool tribute)
        {
            long now = _sim.Clock.Tick;
            Ledger.MakePeace(war, outcome, tribute, now, now + (long)(Tuning.TruceYears * _sim.Clock.TicksPerYear));
            _armiesAtStart.Remove(war.Id);
            _sim.Events.Publish(new PeaceEvent(now, war, a, d, winner, tribute));
        }

        /// <summary>Tributaries hand over part of their stores each season, and resent it.</summary>
        private void CollectTribute()
        {
            foreach (var r in Ledger.Relations.Where(r => r.Pact == Pact.Tribute).ToList())
            {
                var payer = _sim.Settlements.Get(r.TributaryId); var overlord = _sim.Settlements.Get(r.Other(r.TributaryId));
                if (payer == null || overlord == null) continue;
                float taken = TakeFood(payer, payer.StoredFood * 0.15f);
                GiveFood(overlord, taken);
                if (taken > 1f) r.Wrong(payer.Id, "the tribute", 3f, _sim.Clock.Tick);
            }
        }

        internal float TakeFood(Settlement s, float amount)
        {
            float taken = 0f;
            foreach (var x in Buildings(s))
            {
                if (taken >= amount) break;
                taken += x.WithdrawFood(Math.Min(x.StoredFood, amount - taken));
            }
            return taken;
        }

        internal void GiveFood(Settlement s, float amount)
        {
            foreach (var x in Buildings(s))
            {
                if (amount <= 0f) return;
                if (x.Spec.FoodCapacity > x.StoredFood) amount -= x.DepositFood(amount);
            }
        }

        private IEnumerable<Structure> Buildings(Settlement s)
            => s.Structures.Select(id => _sim.World.Structures.Get(id)).Where(x => x != null && x.IsComplete).Select(x => x!);

        private void Publish(PactChange change, Settlement actor, Settlement other, Creature leader)
            => _sim.Events.Publish(new PactEvent(_sim.Clock.Tick, change, actor, other, leader));
    }
}
