using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Stats;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    /// <summary>What a village has been through this season. Hardship and plenty are what new customs are made of.</summary>
    internal sealed class SeasonTally
    {
        public int Frozen, Starved, Slain, Weddings;
        public void Reset() { Frozen = Starved = Slain = Weddings = 0; }
    }

    /// <summary>A rite in progress: villagers who keep it gather at the village centre between these hours.</summary>
    public sealed class Gathering
    {
        public Custom Rite { get; }
        public long StartsAt { get; }
        public long EndsAt { get; }
        internal HashSet<EntityId> Attendees { get; } = new HashSet<EntityId>();
        public int Attendance => Attendees.Count;
        /// <summary>True if the village had never held this feast before.</summary>
        public bool IsFirst { get; internal set; }

        internal Gathering(Custom rite, long starts, long ends) { Rite = rite; StartsAt = starts; EndsAt = ends; }
        public bool IsOn(long tick) => tick >= StartsAt && tick < EndsAt;
    }

    /// <summary>
    /// Customs live in people, not in villages. Children learn them from their parents and neighbours, newcomers slowly
    /// take up local ways, and a village's culture is simply what its people hold in common. Memorable events
    /// (a plague, a hero, a cruel winter) plant new customs, and customs nobody keeps are forgotten.
    /// </summary>
    public sealed class CultureSystem : WorldSystem
    {
        private CultureTuning Tuning => _sim.Config.Tuning.Culture;
        private readonly Rng _rng;

        internal CultureSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Culture)
        {
            _rng = rng;
            Listen<CreatureBornEvent>(OnBorn);
            Listen<CreatureDiedEvent>(OnDied);
            Listen<PartnershipEvent>(e => { var s = VillageOf(e.A); if (s != null) s.Tally.Weddings++; });
            Listen<EpithetEvent>(OnHero);
            Listen<OutbreakEvent>(OnOutbreak);
            Listen<SettlementFoundedEvent>(OnFounded);
            Listen<SeasonChangedEvent>(_ => OnSeason());
        }

        // ---------------- What customs do ----------------

        /// <summary>True if this person will not eat that animal. Real starvation overrides any taboo.</summary>
        internal bool Shuns(Creature self, string speciesId)
            => self.Species.IsSapient && self.Customs.Observes(Custom.Taboo(_sim.Species.RootId(speciesId))) && self.Needs.Satisfaction(StandardNeeds.Hunger) > 0.12f;

        /// <summary>Called when someone eats meat. Villages remember what was on the table, and neighbours notice broken taboos.</summary>
        internal void OnMeatEaten(Creature eater, string speciesId)
        {
            var village = VillageOf(eater);
            if (village == null) return;
            village.LastMeat = speciesId;
            speciesId = _sim.Species.RootId(speciesId); // rabbit is rabbit, whatever hills it came from
            var taboo = Custom.Taboo(speciesId);
            if (!village.Culture.Keeps(taboo)) return;

            bool seen = false;
            foreach (var w in _sim.Creatures.Near(eater.Position, 5, eater))
            {
                if (!w.Species.IsSapient || w.IsSleeping || !w.Customs.Observes(taboo) || w.Relationships.Get(eater.Id)?.Opinion < -60f) continue;
                w.Relationships.Adjust(eater.Id, (Disposition.IsKin(w, eater) ? -4f : -10f) * Tuning.TabooAnger, _sim.Clock.Tick, hurt: Hurt.Taboo);
                seen = true;
            }
            if (seen && _sim.Clock.Tick - village.LastTabooScandal > _sim.Clock.TicksPerYear)
            {
                village.LastTabooScandal = _sim.Clock.Tick;
                _sim.Events.Publish(new TabooBrokenEvent(_sim.Clock.Tick, eater, village, speciesId));
            }
        }

        /// <summary>Young people in a village that honours a calling often follow it, if they have any talent for it.</summary>
        internal Calling? GuideCalling(Creature youth)
        {
            foreach (var kv in youth.Customs.All.ToList())
            {
                if (kv.Key.Kind != CustomKind.HonouredCalling || kv.Value < CustomSet.Observed) continue;
                if (!Enum.TryParse<Calling>(kv.Key.Subject, out var calling)) continue;
                if (CallingInfo.IsCaster(calling) && !youth.IsGifted) continue;
                if (youth.Abilities.Modifier(CallingInfo.PrimaryAbility(calling)) < 1) continue;
                if (_rng.Chance(kv.Value * 0.6f)) return calling;
            }
            return null;
        }

        /// <summary>Extra standing a person enjoys because the village honours their calling.</summary>
        internal static float Esteem(Settlement s, Creature c) => (s.Culture.Find(Custom.Honour(c.Calling.ToString()))?.Strength ?? 0f) * 5f;

        // ---------------- How customs begin ----------------

        /// <summary>One person is moved towards a custom, by a tale, a preacher or a treasure.</summary>
        internal void Impress(Creature person, Custom custom, float amount)
        {
            if (IsOn) person.Customs.Adjust(custom, amount);
        }

        /// <summary>Something memorable happened: everyone in the village is moved towards a custom, some more than others.</summary>
        internal void Inspire(Settlement village, Custom custom, float amount, string story)
        {
            village.Culture.Explain(custom, story);
            foreach (var c in Residents(village)) c.Customs.Adjust(custom, amount * _rng.Range(0.6f, 1.2f) * Tuning.SpeedOfChange);
        }

        private void OnHero(EpithetEvent e)
        {
            var village = VillageOf(e.Creature);
            if (village == null || !e.Creature.Species.IsSapient) return;
            if (e.Creature.Calling > Calling.Commoner)
                Inspire(village, Custom.Honour(e.Creature.Calling.ToString()), 0.3f, "after the example of " + e.Creature.FullName);
            Inspire(village, Custom.Virtue(Virtues.Valour), 0.2f, "since the deeds of " + e.Creature.FullName);
        }

        private void OnOutbreak(OutbreakEvent e)
        {
            var village = VillageOf(e.PatientZero);
            // Nobody knows where plague comes from, so people blame whatever they ate last.
            if (village?.LastMeat != null && _rng.Chance(0.7f))
                Inspire(village, Custom.Taboo(village.LastMeat), 0.45f, $"which was blamed for the plague of year {_sim.Clock.Year}");
        }

        private void OnDied(CreatureDiedEvent e)
        {
            var c = e.Creature;
            var village = c.Species.IsSapient ? VillageOf(c) : null;
            if (village == null) return;
            if (e.Cause == "the cold") village.Tally.Frozen++;
            else if (e.Cause == "starvation") village.Tally.Starved++;
            else if (e.Killer != null || e.Cause.StartsWith("slain")) { village.Tally.Slain++; village.RecentlySlain += 1f; }

            // Killed by game animals: the beast is cursed, or sacred, and best left alone.
            if (e.Killer != null && !e.Killer.Species.IsSapient && !e.Killer.Species.IsPredator && Disposition.IsPrey(c, e.Killer) && _rng.Chance(0.6f))
                Inspire(village, Custom.Taboo(e.Killer.Species.Root.Id), 0.4f, $"since one killed {c.FullName}");

            if (c.Calling > Calling.Commoner && (c.Id == village.LeaderId && c.Renown > 6f || c.Level >= 6))
                Inspire(village, Custom.Honour(c.Calling.ToString()), 0.2f, "in memory of " + c.FullName);
        }

        private void ReflectOnSeason(Settlement s, Season ended)
        {
            var t = s.Tally;
            int year = ended == Season.Winter ? _sim.Clock.Year - 1 : _sim.Clock.Year;
            if (s.Population >= 6)
            {
                if (ended == Season.Winter && t.Frozen >= 2)
                    Inspire(s, Custom.Rite(Rites.MidwinterVigil), 0.35f, $"for those the winter of year {year} took");
                if (ended == Season.Autumn && s.StoredFood > s.Population * 1.5f && _rng.Chance(0.35f))
                    Inspire(s, Custom.Rite(Rites.HarvestFeast), 0.3f, $"since the rich harvest of year {year}");
                if (t.Slain >= 3)
                    Inspire(s, Custom.Rite(Rites.DayOfTheDead), 0.35f, $"to remember the dead of year {year}");
                if (t.Weddings >= 3)
                    Inspire(s, Custom.Rite(Rites.SpringDance), 0.3f, $"since the many weddings of year {year}");
                if (t.Starved >= 2)
                {
                    Inspire(s, Custom.Virtue(Virtues.Thrift), 0.3f, $"since the hungry {ended.ToString().ToLowerInvariant()} of year {year}");
                    // Hungry people cannot afford to be particular.
                    foreach (var c in Residents(s))
                        foreach (var kv in c.Customs.All.ToList())
                            if (kv.Key.Kind == CustomKind.FoodTaboo) c.Customs.Adjust(kv.Key, -0.12f);
                }
            }
            t.Reset();
        }

        // ---------------- How customs spread ----------------

        private void OnBorn(CreatureBornEvent e)
        {
            if (!e.Child.Species.IsSapient) return;
            var parents = new List<(CustomSet, float)> { (e.Mother.Customs, 1f) };
            if (e.Father != null) parents.Add((e.Father.Customs, 1f));
            e.Child.Customs.BlendTowards(CustomSet.Average(parents), 0.85f);
        }

        private void OnFounded(SettlementFoundedEvent e)
        {
            var parent = _sim.Settlements.Find(e.Settlement.ParentId);
            if (parent != null) e.Settlement.Culture.InheritFrom(parent.Culture);
            var known = new HashSet<Custom>(e.Settlement.Culture.Traditions.Select(t => t.Custom));
            UpdateCulture(e.Settlement, announce: false);
            var kept = e.Settlement.Culture.Traditions.Where(t => !known.Contains(t.Custom)).Select(t => t.Custom.Describe()).Take(3).ToList();
            if (kept.Count > 0)
                _sim.Events.Publish(new NewsEvent(_sim.Clock.Tick, $"The people of {e.Settlement.Name} {JoinWords(kept)}.", 2, e.Settlement.Center));
        }

        private void OnSeason()
        {
            var ended = (Season)(((int)_sim.Clock.Season + 3) % 4);
            foreach (var s in _sim.Settlements.All.ToList())
            {
                ReflectOnSeason(s, ended);
                // People grow a little more like their neighbours; children learn fastest.
                foreach (var c in Residents(s))
                    c.Customs.BlendTowards(s.Culture.Customs, c.IsAdult(_sim.Clock) ? 0.05f : 0.2f);
                UpdateCulture(s, announce: true);
            }
        }

        private void UpdateCulture(Settlement s, bool announce)
        {
            var members = new List<(CustomSet, float)>();
            foreach (var c in Residents(s))
            {
                if (!c.IsAdult(_sim.Clock)) continue;
                // Leaders set the tone.
                members.Add((c.Customs, c.Id == s.LeaderId ? 3f : 1f));
            }
            if (members.Count == 0) return;
            var change = s.Culture.Update(members, _sim.Clock.Tick);
            if (!announce) return;
            foreach (var t in change.Adopted) _sim.Events.Publish(new TraditionEvent(_sim.Clock.Tick, s, t, adopted: true));
            foreach (var t in change.Lapsed) _sim.Events.Publish(new TraditionEvent(_sim.Clock.Tick, s, t, adopted: false));
        }

        // ---------------- Rites ----------------

        internal override void DailyUpdate()
        {
            foreach (var s in _sim.Settlements.All)
            {
                s.RecentlySlain *= 0.85f;
                if (s.Gathering != null && _sim.Clock.Tick >= s.Gathering.EndsAt) Conclude(s, s.Gathering);
                if (s.Gathering != null || s.Population < 4) continue;
                foreach (var t in s.Culture.Traditions)
                {
                    if (t.Custom.Kind != CustomKind.Rite || !IsDay(t.Custom.Subject)) continue;
                    // Rites begin at dusk and last into the night.
                    s.Gathering = new Gathering(t.Custom, _sim.Clock.Tick + 16, _sim.Clock.Tick + 22);
                    break;
                }
            }
        }

        private bool IsDay(string rite)
        {
            var clock = _sim.Clock;
            int length = clock.DaysPerSeason;
            int Day(float fraction) => Math.Max(1, (int)Math.Ceiling(length * fraction));
            switch (rite)
            {
                case Rites.SpringDance: return clock.Season == Season.Spring && clock.DayOfSeason == Day(0.5f);
                case Rites.Trial: return clock.Season == Season.Summer && clock.DayOfSeason == Day(0.5f);
                case Rites.HarvestFeast: return clock.Season == Season.Autumn && clock.DayOfSeason == Day(0.6f);
                case Rites.DayOfTheDead: return clock.Season == Season.Autumn && clock.DayOfSeason == length;
                case Rites.MidwinterVigil: return clock.Season == Season.Winter && clock.DayOfSeason == Day(0.5f);
                default: return false;
            }
        }

        /// <summary>One hour of taking part in a rite.</summary>
        internal void Celebrate(Creature self, Settlement village)
        {
            var rite = village.Gathering;
            if (rite == null) return;
            rite.Attendees.Add(self.Id);
            long now = _sim.Clock.Tick;
            self.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.25f);
            self.Customs.Adjust(rite.Rite, 0.01f);

            Creature? companion = null;
            foreach (var o in _sim.Creatures.Near(self.Position, 3, self))
                if (rite.Attendees.Contains(o.Id) && _rng.Chance(0.4f)) { companion = o; break; }
            if (companion != null)
            {
                self.Relationships.Adjust(companion.Id, 2.5f, now);
                companion.Relationships.Adjust(self.Id, 2.5f, now);
            }

            switch (rite.Rite.Subject)
            {
                case Rites.HarvestFeast:
                    self.Activity = "feasting at the harvest feast";
                    var larder = _sim.World.Structures.Nearest(self.Position, 16, x => x.SettlementId == village.Id && x.StoredFood >= 2f);
                    if (larder != null) _sim.Life.Feed(self, larder.WithdrawFood(0.5f));
                    self.Belief.Practise(0.005f, 0.01f);
                    break;
                case Rites.MidwinterVigil:
                    self.Activity = "keeping the midwinter vigil";
                    self.Needs.TryGet(StandardNeeds.Warmth)?.Satisfy(0.3f);
                    self.Belief.Practise(0.01f, 0.005f);
                    break;
                case Rites.SpringDance:
                    self.Activity = "dancing at the spring dance";
                    if (companion != null && companion.PartnerId.IsNone && self.PartnerId.IsNone && companion.IsAdult(_sim.Clock) && self.IsAdult(_sim.Clock))
                    {
                        self.Relationships.Adjust(companion.Id, 8f, now);
                        companion.Relationships.Adjust(self.Id, 8f, now);
                        _sim.Reproduction.ConsiderCourtship(self, companion);
                    }
                    break;
                case Rites.DayOfTheDead:
                    self.Activity = "remembering the dead";
                    self.Belief.Practise(0.01f, 0f);
                    break;
                case Rites.Trial:
                    self.Activity = "competing in the trial of youth";
                    if (self.IsAdult(_sim.Clock) && !self.IsElder(_sim.Clock))
                    {
                        self.GainExperience(4f);
                        self.Skills.Practice(Skill.Melee, 2f, self.Abilities);
                    }
                    break;
                default:
                    self.Activity = "keeping the " + rite.Rite.Subject;
                    break;
            }
        }

        private void Conclude(Settlement s, Gathering g)
        {
            s.Gathering = null;
            if (g.Attendance >= 3) { g.IsFirst = s.FeastsHeld.Add(g.Rite.Subject); _sim.Events.Publish(new RiteHeldEvent(_sim.Clock.Tick, s, g)); return; }
            foreach (var c in Residents(s)) c.Customs.Adjust(g.Rite, -0.1f); // nobody came
        }

        // ---------------- Helpers ----------------

        private Settlement? VillageOf(Creature c) => _sim.Settlements.Get(c.SettlementId);

        private List<Creature> Residents(Settlement s) => _sim.Creatures.All.Where(c => c.IsAlive && c.SettlementId == s.Id && c.Species.IsSapient).ToList();

        internal static string JoinWords(IReadOnlyList<string> parts)
            => parts.Count <= 1 ? string.Concat(parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
    }
}
