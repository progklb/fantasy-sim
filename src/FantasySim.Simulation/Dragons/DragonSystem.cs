using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using FantasySim.World.Structures;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Dragons
{
    /// <summary>
    /// A dragon sleeps on its hoard, and in most worlds that is all it ever does. If it wakes, because it has slept long enough or because
    /// somebody could not keep their hands off its gold, it comes to the villages around it by night. A village can pay it to go
    /// elsewhere, which the next one does not forget. It goes on until it has had enough, or until somebody kills it.
    /// </summary>
    public sealed partial class DragonSystem : WorldSystem
    {
        /// <summary>How far it flies for a raid.</summary>
        private const int Reach = 50;
        private const int SmallestVillage = 8;
        /// <summary>A raid is over after so many hours.</summary>
        private const int LongestRaid = 9;
        /// <summary>It gives up when it has less than this part of its strength left.</summary>
        private const float Hurt = 0.5f;
        /// <summary>What knowing its weak spot is worth against its scales.</summary>
        internal const int Opening = 6;
        /// <summary>And what a blade does that gets through there.</summary>
        internal static readonly DiceRoll Wound = new DiceRoll(2, 6);
        internal const int WeakSpots = 4;

        private readonly Rng _rng;
        private readonly List<Terror> _all = new List<Terror>();

        private DragonTuning Tuning => _sim.Config.Tuning.Dragons;
        private long Now => _sim.Clock.Tick;
        private int Day => _sim.Clock.TicksPerDay;
        private int Year => _sim.Clock.TicksPerYear;

        internal DragonSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Dragons)
        {
            _rng = rng;
            Listen<CreatureDiedEvent>(OnDied);
            Listen<AttackEvent>(e =>
            {
                if (e.Defender.IsDormant && Of(e.Defender) is Terror t) Wake(e.Defender, t, WakeReason.Disturbed, e.Attacker);
            });
        }

        // ---------------- What others may ask ----------------

        /// <summary>Every dragon there has been, and what it has done.</summary>
        public IReadOnlyList<Terror> All => _all;

        public Terror? Of(Creature dragon) => _all.FirstOrDefault(t => t.DragonId == dragon.Id);

        /// <summary>True if somebody has told this one where the scales of a dragon let a blade through.</summary>
        internal bool KnowsWeakSpot(Creature c, Creature dragon) => IsOn && dragon.Species.Has(Trait.Hoarder) && _sim.Ambitions.HuntOf(c) is Ambition a && a.PreyId == dragon.Id && a.Count(PlanStepKind.LearnWeakness, PlanStepState.Done) > 0;

        /// <summary>Where a dragon that is awake wants to be.</summary>
        internal GridPoint? PlaceFor(Creature dragon)
        {
            if (!(Of(dragon) is Terror t) || !t.IsAwake) return null;
            if (t.Phase == DragonPhase.Raiding && t.Aim is GridPoint house) return house;
            return t.Phase == DragonPhase.FlyingOut || t.Phase == DragonPhase.Raiding ? _sim.Settlements.Get(t.TargetId)?.Center ?? t.Lair : t.Lair;
        }

        // ---------------- Asleep ----------------

        internal override void DailyUpdate()
        {
            foreach (var d in _sim.Creatures.All.Where(c => c.IsAlive && c.Species.Has(Trait.Hoarder)).ToList())
            {
                var t = Of(d) ?? Settle(d);
                if (t.IsAwake) continue;
                if (t.NextTick > 0) // it has turned over in its sleep, and something is missing
                {
                    if (Now >= t.NextTick) Wake(d, t, WakeReason.Theft, _sim.FindCreature(t.WokenBy));
                    continue;
                }
                // Nobody is afraid of a dragon in the first year, and one that has just had its fill sleeps for a long time.
                if (Now < Year || t.Raids.Count > 0 && Now - t.Since < Tuning.LongSleep * (long)Year) continue;
                if (_rng.Chance(Tuning.WakingChance / Year * Day)) Wake(d, t, WakeReason.Hunger, null);
                else if (_rng.Chance(Tuning.ThiefChance / Year * Day)) TemptSomeone(d, t);
            }
        }

        /// <summary>It lies down in the nearest cave, on whatever it has gathered in its long life.</summary>
        private Terror Settle(Creature d)
        {
            var cave = _sim.World.Map.FindNearest(d.Position, 18, x => x.IsCave && x.IsPassable);
            if (cave != null) _sim.Creatures.Move(d, cave.Position);
            var t = new Terror(d.Id, d.Position, _rng.Next(WeakSpots), Now);
            _all.Add(t);
            LieDown(d);
            _sim.Artifacts.FillHoard(d, _rng, _rng.Range(1, 2));
            return t;
        }

        private static void LieDown(Creature d)
        {
            d.IsDormant = d.IsSleeping = true;
            d.TargetId = EntityId.None;
            d.Activity = "asleep on its hoard";
        }

        /// <summary>There is gold up there, and its owner is asleep. Somebody finds that hard to forget.</summary>
        private void TemptSomeone(Creature d, Terror t)
        {
            var prize = _sim.Artifacts.HoardOf(d).OrderByDescending(a => a.Quality).ThenBy(a => a.Id).FirstOrDefault();
            if (prize == null || _sim.Creatures.All.Any(c => c.QuestArtifactId == prize.Id)) return;
            var thief = _sim.Creatures.All.Where(c => c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock) && c.SettlementId != 0 && c.WarbandId == 0 && c.CaravanId == 0 && c.QuestArtifactId == 0
                    && c.Pregnancy == null && c.HealthFraction > 0.8f && c.Treasure == null && Now >= c.NextHeistTick && c.Personality.Bravery > 0.5f && (c.Personality.Altruism < 0.45f || c.Calling == Calling.Rogue)
                    && c.Position.StepsTo(t.Lair) <= Reach && _sim.World.Map.RegionOf(c.Position) == _sim.World.Map.RegionOf(t.Lair))
                .OrderByDescending(c => c.Personality.Bravery + c.Personality.Curiosity - c.Personality.Altruism + c.Skills.Bonus(Skill.Stealth, c.Abilities) * 0.1f).ThenBy(c => c.Id).FirstOrDefault();
            if (thief == null) return;
            thief.QuestArtifactId = prize.Id;
            thief.QuestUntil = Now + 12 * Day;
            _sim.Events.Publish(new QuestBegunEvent(Now, thief, prize, d));
        }

        /// <summary>A thief has reached the hoard. One try, one way or the other.</summary>
        internal void Sneak(Creature thief, Artifact prize, Creature d)
        {
            thief.QuestArtifactId = 0;
            thief.NextHeistTick = Now + 5 * Year; // once is enough for anybody
            if (!(Of(d) is Terror t)) return;
            t.ThiefId = thief.Id;
            if (Checks.Opposed(_rng, thief.Skills.Bonus(Skill.Stealth, thief.Abilities), d.IsDormant ? 1 : d.IsSleeping ? 5 : 9))
            {
                _sim.Artifacts.TakeFromHoard(prize, thief, d);
                thief.Renown += 6f;
                if (t.IsAwake) return; // it knows whom to visit next
                t.WokenBy = thief.Id;
                t.NextTick = Now + _rng.Range(1, 8) * Day;
                return;
            }
            if (d.IsDormant) Wake(d, t, WakeReason.Disturbed, thief);
            else _sim.Events.Publish(new DragonEvent(Now, DragonChange.CaughtThief, d, t) { Person = thief, ArtifactId = prize.Id });
            _sim.Combat.BreatheFire(d, thief.Position);
        }

        internal void Wake(Creature d, Terror t, WakeReason why, Creature? by)
        {
            if (t.IsAwake) return;
            d.IsDormant = d.IsSleeping = false;
            t.Phase = DragonPhase.InLair;
            t.WasSeen = true;
            (t.Since, t.PhaseSince) = (Now, Now);
            t.Reason = why;
            t.WokenBy = by?.Id ?? EntityId.None;
            t.Appetite = _rng.Range(Tuning.FewestRaids, Math.Max(Tuning.FewestRaids, Tuning.MostRaids));
            t.NextTick = Now + _rng.Range(1, 5) * Day;
            _sim.Events.Publish(new DragonEvent(Now, DragonChange.Woke, d, t) { Person = by, Village = NearestTo(t.Lair) });
        }

        private Settlement? NearestTo(GridPoint place) => _sim.Settlements.All.Where(s => s.Population > 0).OrderBy(s => s.Center.StepsTo(place)).ThenBy(s => s.Id).FirstOrDefault();

        // ---------------- Awake ----------------

        internal override void HourlyUpdate()
        {
            foreach (var t in _all)
            {
                if (!t.IsAwake || !(_sim.Creatures.Get(t.DragonId) is Creature d) || !d.IsAlive) continue;
                switch (t.Phase)
                {
                    case DragonPhase.InLair: Rest(d, t); break;
                    case DragonPhase.FlyingOut:
                        var target = _sim.Settlements.Get(t.TargetId);
                        if (target == null || Now - t.PhaseSince > 2 * Day) FlyHome(d, t);
                        else if (d.Position.StepsTo(target.Center) <= 4) Descend(d, t, target);
                        break;
                    case DragonPhase.Raiding: Ravage(d, t); break;
                    case DragonPhase.FlyingHome:
                        if (d.Position.StepsTo(t.Lair) <= 1 || Now - t.PhaseSince > 3 * Day) Go(t, DragonPhase.InLair);
                        break;
                }
            }
        }

        /// <summary>True if a dragon is burning a village here right now.</summary>
        internal bool IsRaiding(GridPoint place) => _all.Any(t => t.Current != null && _sim.Settlements.Find(t.Current.VillageId) is Settlement s && s.Center.StepsTo(place) <= 15);

        private void Go(Terror t, DragonPhase phase) => (t.Phase, t.PhaseSince) = (phase, Now);

        private void Rest(Creature d, Terror t)
        {
            // Somebody is standing in front of it with a sword.
            if (Now < t.NextTick || _sim.Clock.Hour < 19 || Now - d.LastAttackedTick < Day / 2 || d.HealthFraction < 0.8f) return;
            if (t.RaidsNow.Count() >= t.Appetite || Now - t.Since > Tuning.LongestTerror * (long)Year)
            {
                t.Phase = DragonPhase.Asleep;
                t.Since = Now;
                t.NextTick = 0;
                LieDown(d);
                _sim.Events.Publish(new DragonEvent(Now, DragonChange.Slept, d, t) { Village = NearestTo(t.Lair) });
                return;
            }
            var village = ChooseVillage(t);
            if (village == null) { t.NextTick = Now + 4 * Day; return; }
            t.TargetId = village.Id;
            Go(t, DragonPhase.FlyingOut);
            d.IsSleeping = false;
            d.Brain?.Interrupt();
        }

        /// <summary>Close, with many people and full larders. If somebody from a village has robbed it, that is where it goes first.</summary>
        private Settlement? ChooseVillage(Terror t)
        {
            var near = _sim.Settlements.All.Where(s => s.Population >= SmallestVillage && s.Center.StepsTo(t.Lair) <= Reach && !(t.Spared.TryGetValue(s.Id, out long until) && Now < until)).ToList();
            if (near.Count == 0) return null;
            if (_sim.FindCreature(t.ThiefId) is Creature robber && near.FirstOrDefault(s => s.Id == robber.SettlementId) is Settlement first) return first;
            if (t.Reason != WakeReason.Hunger && !t.RaidsNow.Any() && _sim.FindCreature(t.WokenBy) is Creature thief && near.FirstOrDefault(s => s.Id == thief.SettlementId) is Settlement theirs) return theirs;
            return _rng.PickWeighted(near, s => (10f + s.Population) / (12f + s.Center.StepsTo(t.Lair)) * (t.TargetId == s.Id ? 0.6f : 1f));
        }

        private void Descend(Creature d, Terror t, Settlement village)
        {
            t.Current = new DragonRaid(village.Id, Now) { Earlier = t.Raids.Count(r => r.VillageId == village.Id) };
            // It would not be here if the last village had not paid it.
            var payer = t.RaidsNow.LastOrDefault() is DragonRaid last && last.VillageId != village.Id && t.Spared.TryGetValue(last.VillageId, out long until) && Now < until ? _sim.Settlements.Get(last.VillageId) : null;
            if (payer != null && _sim.Diplomacy.IsOn && _sim.Diplomacy.InContact(payer, village)) t.Current.PaidById = payer.Id;
            Go(t, DragonPhase.Raiding);
            foreach (var c in _sim.Creatures.Near(village.Center, 12, d)) if (c.Species.IsSapient) { c.IsSleeping = false; c.Brain?.Interrupt(); }
            Aim(t, village);
        }

        private void Aim(Terror t, Settlement village)
        {
            var houses = Houses(village).ToList();
            t.Aim = houses.Count == 0 ? village.Center : _rng.Pick(houses).Position;
        }

        private IEnumerable<Structure> Houses(Settlement s)
            => s.Structures.Select(_sim.World.Structures.Get).OfType<Structure>().Where(x => x.IsComplete && !x.IsRuined && x.Kind != StructureKind.Farm && x.Kind != StructureKind.Campfire && x.Kind != StructureKind.Well);

        private void Ravage(Creature d, Terror t)
        {
            var village = _sim.Settlements.Get(t.TargetId);
            var raid = t.Current;
            if (village == null || raid == null) { FlyHome(d, t); return; }
            long hours = Now - t.PhaseSince;
            raid.WasDrivenOff = d.HealthFraction < Hurt;
            if (raid.WasDrivenOff || hours >= LongestRaid) { Leave(d, t, village, raid); return; }
            if (!(t.Aim is GridPoint aim) || d.Position.StepsTo(aim) > 2) return;
            if (_sim.Combat.BreatheFire(d, aim))
            {
                foreach (var house in _sim.World.Structures.Near(aim, 1).Where(x => x.SettlementId == village.Id && x.IsComplete && x.Kind != StructureKind.Farm && x.Kind != StructureKind.Campfire && x.Kind != StructureKind.Well).ToList())
                {
                    raid.Burned(house.OwnerId);
                    _sim.World.Structures.Remove(house);
                    _sim.Events.Publish(new World.StructureCollapsedEvent(Now, house, "dragonfire"));
                }
                Aim(t, village);
            }
            else if (raid.FoodTaken == 0f && village.StoredFood > 4f)
            {
                float before = village.StoredFood, taken = _sim.Diplomacy.TakeFood(village, before * _rng.Range(0.2f, 0.45f));
                village.StoredFood = Math.Max(0f, before - taken);
                raid.FoodTaken = taken / before;
                _sim.Life.Feed(d, taken);
            }
            else if (raid.ArtifactId == 0 && _rng.Chance(0.2f)) raid.ArtifactId = _sim.Artifacts.CarryOff(d, village)?.Id ?? 0;
        }

        private void Leave(Creature d, Terror t, Settlement village, DragonRaid raid)
        {
            t.Add(raid);
            t.Current = null;
            t.NextTick = Now + _rng.Range(Tuning.DaysBetweenRaids / 2, Tuning.DaysBetweenRaids * 3 / 2) * Day;
            FlyHome(d, t);
            if (_sim.FindCreature(t.ThiefId) is Creature thief && thief.SettlementId == village.Id) Blame(thief, t, raid);
            if (raid.PaidById != 0)
                _sim.Diplomacy.Ledger.Between(village.Id, raid.PaidById).Wrong(village.Id, "the dragon that " + _sim.Settlements.Find(raid.PaidById)!.Name + " had paid to go elsewhere", 18f, Now);
            _sim.Events.Publish(new DragonEvent(Now, DragonChange.Raided, d, t) { Village = village, Raid = raid });
            if (!raid.WasDrivenOff) MaybePay(d, t, village);
        }

        /// <summary>Everyone in the village knows who went to the dragon's cave, and why it came here.</summary>
        private void Blame(Creature thief, Terror t, DragonRaid raid)
        {
            t.ThiefId = EntityId.None;
            if (!thief.IsAlive) return;
            raid.BlamedId = thief.Id;
            foreach (var c in _sim.Creatures.All.Where(c => c.IsAlive && c != thief && c.SettlementId == raid.VillageId && c.IsAdult(_sim.Clock)))
                c.Relationships.Adjust(thief.Id, raid.Homeless.Contains(c.Id) ? -35f : Disposition.IsKin(c, thief) ? -5f : -15f, Now);
        }

        private void FlyHome(Creature d, Terror t)
        {
            (t.Aim, t.Current) = (null, null);
            Go(t, DragonPhase.FlyingHome);
            d.Brain?.Interrupt();
        }

        /// <summary>A leader who is afraid gives it what it wants, so that it goes to somebody else.</summary>
        private void MaybePay(Creature d, Terror t, Settlement village)
        {
            if (!(_sim.Creatures.Get(village.LeaderId) is Creature leader) || !leader.IsAlive) return;
            float fear = Tuning.Tribute * (1.2f - leader.Personality.Bravery) + 0.15f * t.RaidsNow.Count(r => r.VillageId == village.Id);
            if (!_rng.Chance(MathUtil.Clamp01(fear))) return;
            var treasure = _sim.Artifacts.Registry.KeptBy(village.Id).OrderByDescending(a => a.Quality).ThenBy(a => a.Id).FirstOrDefault();
            if (treasure == null && village.StoredFood < village.Population * 0.5f) return; // there is nothing left to give
            if (treasure == null)
            {
                float before = village.StoredFood;
                village.StoredFood = Math.Max(0f, before - _sim.Diplomacy.TakeFood(village, before * 0.6f));
            }
            t.Spared[village.Id] = Now + (long)(Tuning.YearsOfPeace * Year);
            var e = new DragonEvent(Now, DragonChange.Paid, d, t) { Village = village, Person = leader, ArtifactId = treasure?.Id ?? 0 };
            if (treasure != null) _sim.Artifacts.PayWith(treasure, d, village);
            _sim.Events.Publish(e);
        }

        // ---------------- The end of it ----------------

        private void OnDied(CreatureDiedEvent e)
        {
            if (e.Killer != null && e.Creature.Species.IsSapient && e.Killer.Species.Has(Trait.Hoarder) && Of(e.Killer) is Terror by)
            {
                by.Toll++;
                by.Current?.Killed(e.Creature.Id);
            }
            if (!e.Creature.Species.Has(Trait.Hoarder) || !(Of(e.Creature) is Terror t)) return;
            bool wasFeared = t.Raids.Count > 0;
            if (t.Current != null) t.Add(t.Current);
            t.Phase = DragonPhase.Asleep;
            t.Since = Now;
            (t.Current, t.Aim) = (null, null);
            if (!(e.Killer is Creature killer) || !killer.IsAlive || !killer.Species.IsSapient || !wasFeared) return;
            // Whoever led the hunt has the last word about the gold.
            var hunt = _sim.Ambitions.All.LastOrDefault(a => a.PreyId == e.Creature.Id && (a.HolderId == killer.Id || a.Supporters.Contains(killer.Id)));
            var hero = hunt != null && _sim.Creatures.Get(hunt.HolderId) is Creature h && h.IsAlive ? h : killer;
            Divide(e.Creature, t, hero);
        }

        private void Divide(Creature d, Terror t, Creature hero)
        {
            var home = _sim.Settlements.Get(hero.SettlementId);
            var others = t.Raids.Select(r => r.VillageId).Distinct().Select(id => _sim.Settlements.Get(id)).OfType<Settlement>().Where(s => s != home && s.Population > 0).ToList();
            bool shares = hero.Personality.Altruism >= 0.5f;
            foreach (var s in others)
            {
                if (_sim.Creatures.Get(s.LeaderId) is Creature leader && shares) { leader.Inventory.AddGold(Gold / others.Count); leader.Relationships.Adjust(hero.Id, 40f, Now); }
                if (home == null || !_sim.Diplomacy.IsOn || !_sim.Diplomacy.InContact(home, s)) continue;
                var relation = _sim.Diplomacy.Ledger.Between(home.Id, s.Id);
                if (shares) relation.AdjustTrust(25f);
                else relation.Wrong(s.Id, "the gold of the dragon " + d.Name, 14f, Now);
            }
            hero.Inventory.AddGold(shares ? Gold * 0.2f : Gold);
            if (shares) _sim.Artifacts.ReturnStolen(d, hero);
            _sim.Events.Publish(new DragonEvent(Now, shares ? DragonChange.HoardShared : DragonChange.HoardKept, d, t) { Person = hero, Village = home, Others = others });
        }

        private const float Gold = 1200f;
    }
}
