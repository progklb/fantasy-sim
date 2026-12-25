using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    public enum WarbandPhase { Mustering, Marching, Raiding, Returning }

    /// <summary>A group of villagers who have left their work to fight another village.</summary>
    public sealed class Warband
    {
        public int Id { get; }
        public War War { get; }
        public int VillageId { get; }
        public int TargetId { get; }
        public EntityId CaptainId { get; internal set; }
        public WarbandPhase Phase { get; internal set; }
        public int StartingSize { get; internal set; }
        public float Loot { get; internal set; }
        public int Losses { get; internal set; }
        public int EnemyLosses { get; internal set; }
        public IReadOnlyList<EntityId> Members => MemberIds;
        internal List<EntityId> MemberIds { get; } = new List<EntityId>();
        internal long PhaseSince { get; set; }
        internal int QuietHours { get; set; }
        /// <summary>True if the people of the target chose to stand and fight rather than run.</summary>
        public bool Resisted { get; internal set; }
        /// <summary>Defenders on their feet when the raid began.</summary>
        internal int DefendersAtStart { get; set; }
        /// <summary>Whoever owned the house that the raiders set fire to.</summary>
        internal EntityId BurnedOutId { get; set; }
        internal bool IsHome { get; set; }

        internal Warband(int id, War war, int village, EntityId captain, long tick)
        {
            Id = id; War = war; VillageId = village; TargetId = war.EnemyOf(village); CaptainId = captain; PhaseSince = tick;
        }
    }

    /// <summary>
    /// Raises warbands for villages at war and moves them through muster, march, raid and the road home. The fighting
    /// itself is ordinary combat between individuals; this decides when a battle starts and who has won it.
    /// </summary>
    public sealed class WarSystem : WorldSystem
    {
        /// <summary>How close to a village's centre the fighting takes place.</summary>
        internal const int BattleRadius = 11;

        private WarTuning Tuning => _sim.Config.Tuning.War;
        private readonly Rng _rng;
        private readonly List<Warband> _bands = new List<Warband>();
        private readonly Dictionary<int, long> _lastMuster = new Dictionary<int, long>();
        private int _nextId = 1;

        internal WarSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.War)
        {
            _rng = rng;
            Listen<CreatureDiedEvent>(OnDied);
        }

        public IReadOnlyList<Warband> Warbands => _bands;

        internal Warband? BandOf(Creature c)
        {
            if (c.WarbandId == 0) return null;
            foreach (var b in _bands) if (b.Id == c.WarbandId) return b;
            c.WarbandId = 0;
            return null;
        }

        internal bool HasBandInField(War war)
        {
            foreach (var b in _bands) if (b.War == war && b.Phase != WarbandPhase.Returning) return true;
            return false;
        }

        /// <summary>
        /// How much a war makes <paramref name="self"/> want to fight <paramref name="other"/>. Raiders fight grown defenders and
        /// defenders fight raiders; children, and civilians who meet away from the battle, are left alone.
        /// </summary>
        internal float BattleHostility(Creature self, Creature other)
        {
            if (_bands.Count == 0 || self.SettlementId == 0 || other.SettlementId == 0 || self.WarbandId == 0 && other.WarbandId == 0) return 0f;
            if (!_sim.Diplomacy.Ledger.AtWar(self.SettlementId, other.SettlementId) || !other.IsAdult(_sim.Clock) || _sim.Influence.WillNotFight(self, other)) return 0f;
            var mine = BandOf(self); var theirs = BandOf(other);
            if (mine != null && mine.Phase != WarbandPhase.Returning && theirs != null && theirs.Phase != WarbandPhase.Returning) return 0.9f;
            if (mine != null) return mine.Phase == WarbandPhase.Raiding && mine.TargetId == other.SettlementId ? 0.9f : 0f;
            bool raided = theirs != null && theirs.Phase == WarbandPhase.Raiding && theirs.TargetId == self.SettlementId;
            return raided && self.HealthFraction > 0.4f && (theirs!.Resisted || Disposition.Odds(_sim, self, other) > 1.3f) ? 0.9f : 0f;
        }

        /// <summary>True if this creature belongs to a band attacking that person's village right now.</summary>
        internal bool IsRaiderAgainst(Creature raider, Creature villager)
        {
            var b = raider.WarbandId == 0 ? null : BandOf(raider);
            if (b == null || b.Phase != WarbandPhase.Raiding || b.TargetId != villager.SettlementId) return false;
            // Those who have resolved to fight run only once they are hurt.
            return !(b.Resisted && villager.IsAdult(_sim.Clock) && villager.Pregnancy == null && villager.HealthFraction > 0.4f);
        }

        private bool IsStandingDefender(Creature c, Settlement target)
            => c.SettlementId == target.Id && c.IsAlive && c.IsAdult(_sim.Clock) && c.Pregnancy == null && c.HealthFraction > 0.4f;

        /// <summary>The village weighs the raiders at its gates and decides, as one, to fight or to run.</summary>
        private bool WillResist(Warband band, List<Creature> raiders, Settlement target)
        {
            float defence = 0f;
            foreach (var c in _sim.Creatures.Near(target.Center, BattleRadius + 4))
                if (IsStandingDefender(c, target)) { defence += c.CombatPower; band.DefendersAtStart++; }
            float nerve = _sim.Creatures.Get(target.LeaderId)?.Personality.Bravery ?? 0.4f;
            return defence >= raiders.Sum(c => c.CombatPower) * (1f - 0.6f * nerve);
        }

        // ---------------- Raising a band ----------------

        internal override void DailyUpdate()
        {
            if (_sim.Clock.Season == Season.Winter) return;
            foreach (var war in _sim.Diplomacy.Ledger.Wars.ToList())
            {
                MaybeMuster(war, war.AttackerId, Tuning.AttackerMuster);
                MaybeMuster(war, war.DefenderId, Tuning.DefenderMuster);
            }
        }

        private void MaybeMuster(War war, int villageId, float chance)
        {
            var village = _sim.Settlements.Get(villageId); var target = _sim.Settlements.Get(war.EnemyOf(villageId));
            if (village == null || target == null || _bands.Any(b => b.VillageId == villageId || b.VillageId == target.Id && b.War == war)) return;
            if (_lastMuster.TryGetValue(villageId, out var last) && _sim.Clock.Tick - last < _sim.Clock.TicksPerDay * 8) return;
            if (!_rng.Chance(chance)) return;

            var fighters = _sim.Diplomacy.FightersOf(villageId).Where(c => c.IsAlive && c.WarbandId == 0 && c.CaravanId == 0
                    && c.Position.StepsTo(village.Center) <= 20 && c.Needs.Wellbeing > 0.4f)
                .OrderByDescending(Mettle).ToList();
            int size = Math.Min(Tuning.LargestBand, (int)Math.Ceiling(fighters.Count * 0.75f));
            if (size < Tuning.SmallestBand) return;
            var chosen = fighters.Take(size).ToList();
            float ours = chosen.Sum(c => c.CombatPower);
            float theirs = _sim.Diplomacy.FightersOf(target.Id).Sum(c => c.CombatPower) * 0.6f; // never everyone at once
            var captain = chosen.OrderByDescending(c => Mettle(c) + c.Renown * 0.3f + (c.Id == village.LeaderId ? 3f : 0f)).First();
            if (ours < theirs * (1.1f - 0.5f * captain.Personality.Bravery)) return;

            var band = new Warband(_nextId++, war, villageId, captain.Id, _sim.Clock.Tick) { StartingSize = size };
            foreach (var c in chosen)
            {
                band.MemberIds.Add(c.Id);
                c.WarbandId = band.Id;
                if (c.Inventory.Food < 3f) c.Inventory.AddFood(_sim.Diplomacy.TakeFood(village, 3f - c.Inventory.Food));
            }
            _bands.Add(band);
            _lastMuster[villageId] = _sim.Clock.Tick;
        }

        private static float Mettle(Creature c)
            => c.Level + c.Personality.Bravery * 4f + c.Personality.Aggression * 2f + (c.Calling == Calling.Warrior ? 4f : c.Calling == Calling.Ranger ? 2f : 0f);

        // ---------------- In the field ----------------

        /// <summary>Called every hour.</summary>
        internal override void HourlyUpdate()
        {
            for (int i = _bands.Count - 1; i >= 0; i--)
            {
                var band = _bands[i];
                var members = Muster(band);
                var home = _sim.Settlements.Get(band.VillageId); var target = _sim.Settlements.Get(band.TargetId);
                if (members.Count == 0 || home == null) { Disband(band, i); continue; }
                bool pointless = target == null || band.War.IsOver;
                if (pointless && band.Phase != WarbandPhase.Returning) SetPhase(band, WarbandPhase.Returning);

                long hours = _sim.Clock.Tick - band.PhaseSince;
                var captain = _sim.Creatures.Get(band.CaptainId)!;
                switch (band.Phase)
                {
                    case WarbandPhase.Mustering:
                        int ready = members.Count(c => c.Position.StepsTo(home.Center) <= 5);
                        if (ready < members.Count * 0.8f && hours < 14) break;
                        foreach (var late in members.Where(c => c.Position.StepsTo(home.Center) > 12).ToList()) Dismiss(band, late);
                        if (band.MemberIds.Count < Tuning.SmallestBand) { Disband(band, i); break; }
                        band.StartingSize = band.MemberIds.Count;
                        SetPhase(band, WarbandPhase.Marching);
                        _sim.Events.Publish(new WarbandMarchedEvent(_sim.Clock.Tick, band, home, target!, _sim.Creatures.Get(band.CaptainId) ?? captain));
                        break;

                    case WarbandPhase.Marching:
                        if (hours > _sim.Clock.TicksPerDay * 6) { SetPhase(band, WarbandPhase.Returning); break; }
                        int arrived = members.Count(c => c.Position.StepsTo(target!.Center) <= BattleRadius + 2);
                        if (captain.Position.StepsTo(target!.Center) <= BattleRadius && arrived >= members.Count * 0.6f)
                        {
                            SetPhase(band, WarbandPhase.Raiding);
                            band.Resisted = WillResist(band, members, target);
                            var defenders = _sim.Creatures.Near(target.Center, BattleRadius + 4).Where(c => IsStandingDefender(c, target)).ToList();
                            _sim.Events.Publish(new BattleBeganEvent(_sim.Clock.Tick, band, home, target, members, defenders));
                            foreach (var c in members) c.Brain?.Interrupt();
                        }
                        break;

                    case WarbandPhase.Raiding:
                        Fight(band, members, home, target!, hours);
                        break;

                    case WarbandPhase.Returning:
                        if (!band.IsHome && members.Any(c => c.Position.StepsTo(home.Center) <= SettlementSystem.Radius)) Welcome(band, home);
                        foreach (var c in members)
                        {
                            if (c.Position.StepsTo(home.Center) > SettlementSystem.Radius) continue;
                            if (band.Loot > 0f) { _sim.Diplomacy.GiveFood(home, band.Loot); band.Loot = 0f; }
                            Dismiss(band, c);
                        }
                        if (band.MemberIds.Count == 0 || hours > _sim.Clock.TicksPerDay * 8) Disband(band, i);
                        break;
                }
            }
        }

        private void Fight(Warband band, List<Creature> members, Settlement home, Settlement target, long hours)
        {
            int standing = members.Count(c => c.HealthFraction > 0.35f);
            if (standing < band.StartingSize * Tuning.BreakingPoint) { Conclude(band, members, home, target, victory: false); return; }

            int defenders = 0;
            foreach (var c in _sim.Creatures.Near(target.Center, BattleRadius))
                if (IsStandingDefender(c, target) && c.CurrentBehaviour != "Flee") defenders++;
            // A defence breaks when most of those who stood have fallen, are hurt or have run.
            bool broken = !band.Resisted || defenders <= band.DefendersAtStart * 0.4f;
            band.QuietHours = broken ? band.QuietHours + 1 : 0;
            if (band.QuietHours >= 4) Conclude(band, members, home, target, victory: true);
            else if (hours >= 24) Conclude(band, members, home, target, victory: false); // they held until nightfall and beyond
        }

        private void Conclude(Warband band, List<Creature> members, Settlement home, Settlement target, bool victory)
        {
            long now = _sim.Clock.Tick;
            band.War.LastBattleTick = now;
            band.War.RecordVictory(victory ? home.Id : target.Id);
            if (victory)
            {
                band.Loot = _sim.Diplomacy.TakeFood(target, members.Count * Tuning.Loot);
                var huts = _sim.World.Structures.Near(target.Center, BattleRadius).Where(s => s.SettlementId == target.Id && s.IsComplete && s.Kind == StructureKind.Hut).ToList();
                if (huts.Count > 3)
                {
                    var hut = _rng.Pick(huts);
                    hut.Damage(80f);
                    band.BurnedOutId = hut.OwnerId;
                }
                _sim.Diplomacy.Ledger.Between(home.Id, target.Id).Wrong(target.Id, "the sack of " + target.Name, 18f, now);
            }
            foreach (var a in members)
            {
                a.GainExperience(victory ? 25f : 10f);
                foreach (var b in members) if (a != b) a.Relationships.Adjust(b.Id, 8f, now); // comrades in arms
            }
            _sim.Events.Publish(new BattleEvent(now, band, home, target, victory));

            var hero = victory ? _sim.Creatures.Get(band.CaptainId) : LeadDefender(target);
            if (hero != null) Celebrate(hero, !victory, now);
            SetPhase(band, WarbandPhase.Returning);
        }

        private Creature? LeadDefender(Settlement target)
        {
            Creature? best = null;
            foreach (var c in _sim.Creatures.Near(target.Center, BattleRadius))
                if (c.SettlementId == target.Id && c.IsAdult(_sim.Clock) && (best == null || c.Kills > best.Kills)) best = c;
            return best;
        }

        private void Celebrate(Creature hero, bool defending, long now)
        {
            hero.Renown += 4f;
            hero.BattlesWon++;
            // Fame in war outshines any fame from hunting beasts.
            if (hero.BattlesWon < 2 || !(hero.Epithet is null or "Bearsbane" or "the Wolfslayer")) return;
            hero.Epithet = defending ? "the Shield" : hero.Personality.Altruism < 0.45f ? "the Conqueror" : "the Victorious";
            _sim.Events.Publish(new EpithetEvent(now, hero, hero.Epithet, "won a second battle"));
        }

        // ---------------- Bookkeeping ----------------

        /// <summary>Drops the dead and those who have moved away, and replaces a fallen captain.</summary>
        private List<Creature> Muster(Warband band)
        {
            var members = new List<Creature>();
            foreach (var id in band.MemberIds.ToList())
            {
                var c = _sim.Creatures.Get(id);
                if (c == null || !c.IsAlive || c.SettlementId != band.VillageId) { band.MemberIds.Remove(id); if (c != null) c.WarbandId = 0; }
                else members.Add(c);
            }
            if (members.Count > 0 && !band.MemberIds.Contains(band.CaptainId)) band.CaptainId = members.OrderByDescending(Mettle).First().Id;
            return members;
        }

        private void SetPhase(Warband band, WarbandPhase phase)
        {
            band.Phase = phase;
            band.PhaseSince = _sim.Clock.Tick;
            band.QuietHours = 0;
        }

        private void Welcome(Warband band, Settlement home)
        {
            band.IsHome = true;
            _sim.Events.Publish(new WarbandHomeEvent(_sim.Clock.Tick, band, home));
        }

        internal void Dismiss(Warband band, Creature c)
        {
            band.MemberIds.Remove(c.Id);
            c.WarbandId = 0;
            if (c.Id == band.CaptainId && band.MemberIds.Count > 0) band.CaptainId = band.MemberIds[0];
        }

        private void Disband(Warband band, int index)
        {
            // Wiped out before the battle was decided: the defenders hold the field.
            if (band.Phase == WarbandPhase.Raiding && band.MemberIds.Count == 0
                && _sim.Settlements.Get(band.VillageId) is Settlement home && _sim.Settlements.Get(band.TargetId) is Settlement target)
                Conclude(band, new List<Creature>(), home, target, victory: false);
            if (!band.IsHome && band.Phase == WarbandPhase.Returning && _sim.Settlements.Get(band.VillageId) is Settlement village) Welcome(band, village);
            foreach (var id in band.MemberIds) { var c = _sim.Creatures.Get(id); if (c != null) c.WarbandId = 0; }
            _bands.RemoveAt(index);
        }

        private void OnDied(CreatureDiedEvent e)
        {
            var c = e.Creature;
            if (e.Killer == null || _bands.Count == 0 || !c.Species.IsSapient) return;
            var own = BandOf(c);
            if (own != null && own.Phase == WarbandPhase.Raiding) { own.Losses++; return; }
            var killers = BandOf(e.Killer);
            if (killers != null && killers.TargetId == c.SettlementId) killers.EnemyLosses++;
        }
    }
}
