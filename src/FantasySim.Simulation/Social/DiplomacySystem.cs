using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Species;
using FantasySim.World.Structures;

namespace FantasySim.Simulation.Social
{
    /// <summary>
    /// Politics between villages. Killings, thefts and schisms leave grudges; shared blood, customs and enemies build
    /// trust. Each village's leader weighs these by temperament and decides whether to ally, demand tribute, fight or
    /// betray. A new leader can therefore change everything.
    /// </summary>
    public sealed class DiplomacySystem
    {
        /// <summary>Villages further apart than this ignore each other.</summary>
        private const int ContactRange = 45;
        private const int SmallestPower = 8;
        private const float TruceYears = 2f;

        private readonly Simulation _sim;
        private readonly Rng _rng;
        private readonly Dictionary<int, List<Creature>> _fighters = new Dictionary<int, List<Creature>>();
        private readonly Dictionary<Relation, long> _lastQuarrel = new Dictionary<Relation, long>();
        private readonly Dictionary<int, (int Attacker, int Defender)> _armiesAtStart = new Dictionary<int, (int, int)>();

        /// <summary>Relations, pacts and wars, by settlement id.</summary>
        public DiplomaticLedger Ledger { get; } = new DiplomaticLedger();

        internal DiplomacySystem(Simulation sim, Rng rng)
        {
            _sim = sim;
            _rng = rng;
            sim.Events.Subscribe<CreatureDiedEvent>(OnDied);
            sim.Events.Subscribe<SettlementAbandonedEvent>(e => Ledger.Remove(e.Settlement.Id, e.Tick));
            sim.Events.Subscribe<SchismEvent>(e =>
            {
                Ledger.Between(e.From.Id, e.To.Id).Wrong(e.From.Id, "the schism", 12f, e.Tick);
                Ledger.Between(e.From.Id, e.To.Id).Wrong(e.To.Id, "the schism", 12f, e.Tick);
            });
            sim.Events.Subscribe<SeasonChangedEvent>(_ => CollectTribute());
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
            if (victimVillage == 0 || thief.SettlementId == 0 || victimVillage == thief.SettlementId) return;
            Ledger.Between(victimVillage, thief.SettlementId).Wrong(victimVillage, "stolen food", 5f, _sim.Clock.Tick);
        }

        internal void OnMarriage(int a, int b)
        {
            if (a != 0 && b != 0 && a != b) Ledger.Between(a, b).AdjustTrust(12f);
        }

        /// <summary>How these two villages would feel about each other if nothing had ever happened between them.</summary>
        private float NaturalTrust(Settlement a, Settlement b)
        {
            var sa = _sim.Species.TryGet(a.SpeciesId); var sb = _sim.Species.TryGet(b.SpeciesId);
            float trust = sa == null || sb == null ? 0f : _sim.Species.Relation(sa, sb) * 45f;
            trust += (CustomSet.Similarity(a.Culture.Customs, b.Culture.Customs) - 0.4f) * 25f;
            if (a.ParentId == b.Id || b.ParentId == a.Id) trust += 25f;
            if (a.Worship > 0.25f && b.Defiance > 0.2f || b.Worship > 0.25f && a.Defiance > 0.2f) trust -= 25f;
            // Nothing brings two villages together like a third they both hate.
            foreach (var third in _sim.Settlements.All)
                if (third != a && third != b && Resents(a, third) && Resents(b, third)) { trust += 25f; break; }
            return trust;
        }

        private bool Resents(Settlement s, Settlement other) => Ledger.Find(s.Id, other.Id)?.Grudge(s.Id) > 25f;

        private static readonly string[] Quarrels =
        {
            "the hunting grounds", "a disputed boundary", "an insult at a feast", "the best fishing water", "a broken promise", "felled trees", "a poisoned well",
        };

        /// <summary>Villages that dislike each other and live close by find things to quarrel about.</summary>
        private void MaybeQuarrel(Settlement a, Settlement b)
        {
            var r = Ledger.Between(a.Id, b.Id);
            if (r.Pact != Pact.None && r.Pact != Pact.Tribute || r.Trust > 5f) return;
            if (_lastQuarrel.TryGetValue(r, out var last) && _sim.Clock.Tick - last < _sim.Clock.TicksPerYear) return;
            var la = LeaderOf(a); var lb = LeaderOf(b);
            if (la == null || lb == null) return;
            float nearness = Math.Max(0.2f, 1f - a.Center.StepsTo(b.Center) / (float)ContactRange);
            float heat = (5f - r.Trust) / 60f * nearness * (la.Personality.Aggression + lb.Personality.Aggression);
            if (!_rng.Chance(0.035f * heat)) return;
            _lastQuarrel[r] = _sim.Clock.Tick;
            string cause = _rng.Pick(Quarrels);
            float weight = _rng.Range(12f, 28f);
            r.Wrong(a.Id, cause, weight * (0.5f + la.Personality.Aggression), _sim.Clock.Tick);
            r.Wrong(b.Id, cause, weight * (0.5f + lb.Personality.Aggression), _sim.Clock.Tick);
            _sim.Chronicle.Note(_sim.Clock.Tick, $"{a.Name} and {b.Name} quarrelled over {cause}.", 2, a.Center);
        }

        // ---------------- Strength ----------------

        /// <summary>Those able to fight for a village today.</summary>
        internal IReadOnlyList<Creature> FightersOf(int villageId)
            => _fighters.TryGetValue(villageId, out var list) ? list : (IReadOnlyList<Creature>)Array.Empty<Creature>();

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

        internal void DailyUpdate()
        {
            CountFighters();
            Ledger.Age(_sim.Clock.Tick, 0.004f);
            var powers = _sim.Settlements.All.Where(s => s.Population >= SmallestPower).ToList();
            for (int i = 0; i < powers.Count; i++)
                for (int j = i + 1; j < powers.Count; j++)
                {
                    if (!InContact(powers[i], powers[j])) continue;
                    Ledger.Between(powers[i].Id, powers[j].Id).Settle(NaturalTrust(powers[i], powers[j]), 0.012f);
                    MaybeQuarrel(powers[i], powers[j]);
                }

            foreach (var war in Ledger.Wars.ToList()) ConsiderPeace(war);
            foreach (var s in powers)
                if (_rng.Chance(0.5f)) Govern(s, powers);
        }

        private bool InContact(Settlement a, Settlement b)
            => a.Center.StepsTo(b.Center) <= ContactRange && _sim.World.Map.RegionOf(a.Center) == _sim.World.Map.RegionOf(b.Center);

        private void Govern(Settlement s, List<Settlement> powers)
        {
            var leader = LeaderOf(s);
            if (leader == null) return;
            var ruler = RulerOf(leader);
            foreach (var other in powers.Where(o => o != s && InContact(s, o)).OrderByDescending(o => Ledger.Between(s.Id, o.Id).Grudge(s.Id)).ToList())
            {
                var policy = Statecraft.Consider(ruler, Assess(s, other));
                if (policy == Policy.Nothing) continue;
                // A pact is given a fair trial before anyone breaks it.
                if (policy == Policy.RefuseTribute || policy == Policy.Betray)
                    if (_sim.Clock.Tick - Ledger.Between(s.Id, other.Id).PactSince < _sim.Clock.TicksPerYear) continue;
                if (_rng.Chance(Haste(policy)) && Enact(policy, s, leader, other)) return;
            }
        }

        private static float Haste(Policy p)
        {
            switch (p)
            {
                case Policy.DeclareWar: return 0.2f;
                case Policy.Betray: return 0.03f;
                case Policy.DemandTribute: return 0.02f;
                default: return 0.12f;
            }
        }

        private Situation Assess(Settlement s, Settlement other)
        {
            var r = Ledger.Between(s.Id, other.Id);
            var culture = s.Culture.Customs;
            return new Situation
            {
                TooFewToFight = FightersOf(s.Id).Count < WarSystem.MinBandSize + 1,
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
            long now = _sim.Clock.Tick;
            Ledger.MakePeace(war, outcome, tribute, now, now + (long)(TruceYears * _sim.Clock.TicksPerYear));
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
