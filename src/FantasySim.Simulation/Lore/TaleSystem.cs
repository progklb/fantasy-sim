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
    /// Children who grow up on a hero's tale want to be like them, and some are named after them.
    /// </summary>
    public sealed class TaleSystem
    {
        private const int VillagesForLegend = 3;

        private readonly Simulation _sim;
        private readonly Rng _rng;
        private readonly Dictionary<EntityId, int> _wolves = new Dictionary<EntityId, int>();
        private readonly HashSet<int> _legends = new HashSet<int>(), _grown = new HashSet<int>();

        public TaleBook Book { get; } = new TaleBook();

        internal TaleSystem(Simulation sim, Rng rng)
        {
            _sim = sim;
            _rng = rng;
            var bus = sim.Events;
            bus.Subscribe<CreatureDiedEvent>(e =>
            {
                if (e.Killer != null && e.Killer.Species.IsSapient && e.Creature.Species.Is("wolf"))
                    _wolves[e.Killer.Id] = (_wolves.TryGetValue(e.Killer.Id, out var n) ? n : 0) + 1;
            });
            bus.Subscribe<EpithetEvent>(OnEpithet);
            bus.Subscribe<BattleEvent>(OnBattle);
            bus.Subscribe<ArtifactEvent>(OnArtifact);
            bus.Subscribe<SettlementAbandonedEvent>(e => Book.ForgetCommunity(e.Settlement.Id));
            bus.Subscribe<SettlementFoundedEvent>(e => { foreach (var t in Book.KnownTo(e.Settlement.ParentId).ToList()) t.SpreadTo(e.Settlement.Id); });
            bus.Subscribe<SeasonChangedEvent>(_ => Book.Fade(0.12f));
        }

        // ---------------- Deeds worth telling ----------------

        private void OnEpithet(EpithetEvent e)
        {
            var c = e.Creature;
            if (!c.Species.IsSapient) return;
            switch (e.Epithet)
            {
                case "the Dragonslayer": Tell(c, "slew {0}", "a dragon", "dragons", 1, 60f); break;
                case "the Trollbane": Tell(c, "slew {0}", "a troll", "trolls", 1, 25f); break;
                case "Bearsbane": Tell(c, "slew {0}", "a great bear", "great bears", 1, 12f); break;
                case "the Wolfslayer": Tell(c, "slew {0}", "a wolf", "wolves", Math.Max(2, _wolves.TryGetValue(c.Id, out var n) ? n : 1), 14f); break;
                case "the Valiant": case "the Butcher": Tell(c, "killed {0}", "one foe", "foes", c.Kills, 18f); break;
                case "the Oathbreaker": Tell(c, "broke a sworn oath and turned on their friends", "", "", 0, 30f); break;
            }
        }

        private void OnBattle(BattleEvent e)
        {
            var hero = _sim.Creatures.Get(e.AttackersWon ? e.Band.CaptainId : e.Defender.LeaderId);
            if (hero == null || e.Band.StartingSize < 2) return;
            float fame = 14f + 4f * (e.Band.Losses + e.Band.EnemyLosses);
            if (e.AttackersWon) { if (e.Band.Resisted) Tell(hero, "led {0} into " + e.Defender.Name + " and sacked it", "one fighter", "fighters", e.Band.StartingSize, fame); }
            else Tell(hero, "held " + e.Defender.Name + " against {0}", "one raider", "raiders", e.Band.StartingSize, fame);
        }

        private void OnArtifact(ArtifactEvent e)
        {
            if (e.Bearer == null || !e.Bearer.Species.IsSapient) return;
            if (e.Change == ArtifactChange.Returned) Tell(e.Bearer, $"brought {e.Artifact.Name} home", "", "", 0, 22f);
        }

        private void Tell(Creature hero, string pattern, string one, string many, int count, float fame)
        {
            string deed = hero.FullName + pattern;
            if (Book.Tales.Any(t => t.HeroId == hero.Id && t.Hero + pattern == deed && t.TrueCount == count)) return;
            Book.Add(hero.Id, hero.FullName, pattern, one, many, count, hero.SettlementId, fame, _sim.Clock.Tick);
        }

        // ---------------- Telling them ----------------

        internal void DailyUpdate()
        {
            foreach (var s in _sim.Settlements.All.ToList())
            {
                if (!_rng.Chance(0.2f)) continue;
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
            tale.Tell(skill, _rng);
            teller.Skills.Practice(Skill.Persuasion, 1f, teller.Abilities);
            Admire(tale, youths);

            if (tale.TrueCount > 0 && tale.ToldCount >= Math.Max(4, tale.TrueCount * 3) && _grown.Add(tale.Id))
                _sim.Events.Publish(new TaleGrewEvent(_sim.Clock.Tick, tale, s));

            if (tale.KnownBy.Count >= VillagesForLegend && tale.Fame >= 25f && _legends.Add(tale.Id)) _sim.Events.Publish(new LegendBornEvent(_sim.Clock.Tick, tale));

            // Travellers carry a good story to the next village, unless the two are at war.
            if (!_rng.Chance(0.08f + 0.25f * skill)) return;
            var next = _sim.Diplomacy.Ledger.Relations.Where(r => (r.A == s.Id || r.B == s.Id) && r.Pact != Pact.War).Select(r => _sim.Settlements.Get(r.Other(s.Id)))
                .Where(v => v != null && !tale.KnownBy.Contains(v.Id)).Select(v => v!).ToList();
            if (next.Count == 0) return;
            tale.SpreadTo(_rng.Pick(next).Id);
        }

        private void Admire(Tale tale, List<Creature> youths)
        {
            var hero = _sim.FindCreature(tale.HeroId);
            if (hero == null || hero.Calling <= Calling.Commoner || hero.Epithet == "the Oathbreaker") return;
            foreach (var y in youths)
            {
                y.Customs.Adjust(Custom.Honour(hero.Calling.ToString()), 0.005f);
                y.Customs.Adjust(Custom.Virtue(Virtues.Valour), 0.002f);
            }
        }

        /// <summary>The hero a newborn is named after, if the parents love an old tale enough.</summary>
        internal Creature? NamesakeFor(Creature child)
        {
            if (child.SettlementId == 0 || !_rng.Chance(0.06f)) return null;
            foreach (var t in Book.KnownTo(child.SettlementId).Where(t => t.Fame > 25f).OrderByDescending(t => t.Fame))
            {
                var hero = _sim.FindCreature(t.HeroId);
                if (hero != null && hero.Species.IsRelatedTo(child.Species) && hero.Sex == child.Sex && hero.Epithet != "the Oathbreaker" && hero.Id != child.FatherId && hero.Id != child.MotherId) return hero;
            }
            return null;
        }
    }
}
