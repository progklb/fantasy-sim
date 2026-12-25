using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// Great deeds become tales. Villages tell them in the evenings, travellers carry them on, and tellers improve them.
    /// People care how they are spoken of, and a hero whose good deed is told as greed does not take it well.
    /// Children who grow up on a hero's tale want to be like them, and some are named after them.
    /// </summary>
    public sealed class TaleSystem : WorldSystem
    {
        private TaleTuning Tuning => _sim.Config.Tuning.Tales;

        private readonly Rng _rng;
        private readonly HashSet<int> _legends = new HashSet<int>(), _grown = new HashSet<int>();

        public TaleBook Book { get; } = new TaleBook();

        internal TaleSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Tales)
        {
            _rng = rng;
            Listen<SettlementAbandonedEvent>(e => Book.ForgetCommunity(e.Settlement.Id));
            Listen<SettlementFoundedEvent>(e => { foreach (var t in Book.KnownTo(e.Settlement.ParentId).ToList()) t.SpreadTo(e.Settlement.Id); });
            Listen<SeasonChangedEvent>(_ => Book.Fade(0.12f));
        }

        /// <summary>A new story to tell. The truth in it never changes again.</summary>
        internal void Add(Creature hero, Deed deed, float fame)
        {
            if (!IsOn || Book.Tales.Any(t => t.IsAbout(hero.Id, deed))) return;
            Book.Add(hero.Id, hero.FullName, deed, _rng.Range(0, Tuning.MostAdded), hero.SettlementId, fame, _sim.Clock.Tick);
        }

        // ---------------- Telling them ----------------

        internal override void DailyUpdate()
        {
            foreach (var s in _sim.Settlements.All.ToList())
            {
                if (!_rng.Chance(Tuning.TellingChance)) continue;
                var known = Book.KnownTo(s.Id).ToList();
                if (known.Count > 0) TellIn(s, _rng.PickWeighted(known, t => t.Fame + 2f));
            }
        }

        private void TellIn(Settlement s, Tale tale)
        {
            Creature? teller = null; float best = float.MinValue;
            var youths = new List<Creature>();
            foreach (var c in _sim.Creatures.All)
            {
                if (c.SettlementId != s.Id || !c.IsAlive || c.IsInfant(_sim.Clock)) continue;
                if (!c.IsAdult(_sim.Clock)) { youths.Add(c); continue; }
                float gift = c.Skills.Bonus(Skill.Persuasion, c.Abilities) + (c.Calling == Calling.Bard ? 6f : 0f);
                if (gift > best) { best = gift; teller = c; }
            }
            if (teller == null) return;
            float skill = MathUtil.Clamp01(best / 12f);
            if (tale.Tell(skill, _rng) == Embellishment.Motive) Offend(tale, s, teller);
            teller.Skills.Practice(Skill.Persuasion, 1f, teller.Abilities);
            Admire(tale, youths);

            if (tale.TrueCount > 0 && tale.ToldCount >= Math.Max(4, Math.Min(tale.TrueCount * 3, tale.TrueCount + 15)) && _grown.Add(tale.Id))
                _sim.Events.Publish(new TaleGrewEvent(_sim.Clock.Tick, tale, s));

            if (tale.KnownBy.Count >= Tuning.VillagesForLegend && tale.Fame >= 25f && _legends.Add(tale.Id)) _sim.Events.Publish(new LegendBornEvent(_sim.Clock.Tick, tale));

            // Travellers carry a good story to the next village, unless the two are at war.
            if (!_rng.Chance(Tuning.SpreadChance + 0.25f * skill)) return;
            var next = _sim.Diplomacy.Ledger.Relations.Where(r => (r.A == s.Id || r.B == s.Id) && r.Pact != Pact.War).Select(r => _sim.Settlements.Get(r.Other(s.Id)))
                .Where(v => v != null && !tale.KnownBy.Contains(v.Id)).Select(v => v!).ToList();
            if (next.Count == 0) return;
            tale.SpreadTo(_rng.Pick(next).Id);
        }

        /// <summary>People now believe the wrong reason. The hero minds being thought worse of, and others mind the hero being thought better of.</summary>
        private void Offend(Tale tale, Settlement s, Creature teller)
        {
            int change = tale.ToldMotive.Honour() - tale.TrueMotive.Honour();
            var hero = _sim.FindCreature(tale.HeroId);
            if (hero == null || change == 0 || hero == teller && change < 0) return;
            long now = _sim.Clock.Tick;
            var villagers = _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock) && c != hero && c != teller).ToList();
            Creature? upset;
            if (change < 0)
            {
                // Those who value kindness think less of the hero for it.
                hero.Renown = Math.Max(0f, hero.Renown + 2f * change);
                foreach (var c in villagers) if (c.Personality.Altruism > 0.55f) c.Relationships.Adjust(hero.Id, 5f * change, now);
                bool hears = hero.IsAlive && tale.KnownBy.Contains(hero.SettlementId);
                upset = hears ? hero : villagers.Where(c => Disposition.IsKin(c, hero)).OrderBy(c => c.BirthTick).FirstOrDefault();
                upset?.Relationships.Adjust(teller.Id, 15f * change, now);
            }
            else
            {
                hero.Renown += change;
                upset = !hero.IsAlive ? null : villagers.Where(c => c.Personality.Altruism < 0.5f && c.Relationships.Opinion(hero.Id) < 15f && !Disposition.IsKin(c, hero))
                    .OrderBy(c => c.Relationships.Opinion(hero.Id)).ThenBy(c => c.BirthTick).FirstOrDefault();
                upset?.Relationships.Adjust(hero.Id, -12f * change, now);
            }
            _sim.Events.Publish(new TaleTwistedEvent(now, tale, s, teller, upset, change < 0));
        }

        /// <summary>A gifted hand turns a tale into a song, and songs travel. Returns null if there is nothing to sing about.</summary>
        internal Tale? Sing(Settlement s, Creature singer)
        {
            var known = Book.KnownTo(s.Id).Where(t => t.HeroId != singer.Id).ToList();
            if (known.Count == 0) return null;
            var tale = _rng.PickWeighted(known, t => t.Fame + 2f);
            for (int i = 0; i < 5; i++) if (tale.Tell(1f, _rng) == Embellishment.Motive) Offend(tale, s, singer);
            var near = _sim.Settlements.All.Where(v => !tale.KnownBy.Contains(v.Id) && _sim.Diplomacy.Ledger.PactBetween(s.Id, v.Id) != Pact.War)
                .OrderBy(v => v.Center.StepsTo(s.Center)).ThenBy(v => v.Id).Take(2).ToList();
            foreach (var v in near) tale.SpreadTo(v.Id);
            return tale;
        }

        private void Admire(Tale tale, List<Creature> youths)
        {
            var hero = _sim.FindCreature(tale.HeroId);
            if (hero == null || hero.Calling <= Calling.Commoner || hero.Epithet == "the Oathbreaker") return;
            foreach (var y in youths)
            {
                _sim.Culture.Impress(y, Custom.Honour(hero.Calling.ToString()), 0.005f);
                _sim.Culture.Impress(y, Custom.Virtue(Virtues.Valour), 0.002f);
            }
        }

        /// <summary>The hero a newborn is named after, if the parents love an old tale enough.</summary>
        internal Creature? NamesakeFor(Creature child)
        {
            if (child.SettlementId == 0 || !_rng.Chance(Tuning.NamesakeChance)) return null;
            foreach (var t in Book.KnownTo(child.SettlementId).Where(t => t.Fame > 25f).OrderByDescending(t => t.Fame))
            {
                var hero = _sim.FindCreature(t.HeroId);
                if (hero != null && hero.Species.IsRelatedTo(child.Species) && hero.Sex == child.Sex && hero.Epithet != "the Oathbreaker" && hero.Id != child.FatherId && hero.Id != child.MotherId) return hero;
            }
            return null;
        }
    }
}
