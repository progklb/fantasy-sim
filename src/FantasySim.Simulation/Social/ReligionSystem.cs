using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Stats;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    /// <summary>Something the gods did, as mortals see it.</summary>
    internal readonly struct DivineSign
    {
        public readonly bool Kind;
        /// <summary>What people will call it, e.g. "the falling star". Cults take their names from this.</summary>
        public readonly string Symbol;
        /// <summary>Where it happened. Null if the whole land saw it.</summary>
        public readonly GridPoint? At;
        public readonly Creature? Target;
        /// <summary>How awe-inspiring it was, 0..1.</summary>
        public readonly float Awe;
        /// <summary>The kind of prayer this act answers, if any.</summary>
        public readonly PrayerKind? Answers;

        public DivineSign(bool kind, string symbol, GridPoint? at, Creature? target, float awe, PrayerKind? answers)
        {
            Kind = kind; Symbol = symbol; At = at; Target = target; Awe = awe; Answers = answers;
        }
    }

    /// <summary>
    /// How mortals respond to the gods. People form beliefs from what they witness and hear, pray when times are hard,
    /// and gather into cults around prophets who love or loathe the divine. The gods can earn worship by answering
    /// prayers, but every act is judged by whoever it helped or hurt.
    /// </summary>
    public sealed class ReligionSystem : WorldSystem
    {
        private const int WitnessRadius = 10;
        private const int ProtectionRadius = 20;

        private ReligionTuning Tuning => _sim.Config.Tuning.Religion;
        private readonly Rng _rng;
        private readonly List<Cult> _cults = new List<Cult>();
        private readonly List<Prayer> _prayers = new List<Prayer>();
        private int _nextCult = 1, _nextPrayer = 1;
        private string? _lastSign;

        internal ReligionSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Religion)
        {
            _rng = rng;
            Listen<CreatureBornEvent>(OnBorn);
            Listen<CreatureDiedEvent>(OnDied);
            Listen<OutbreakEvent>(OnOutbreak);
        }

        /// <summary>Cults with living members.</summary>
        public IEnumerable<Cult> Cults => _cults.Where(c => !c.IsForgotten);
        /// <summary>Every cult there has ever been.</summary>
        public IReadOnlyList<Cult> CultHistory => _cults;
        /// <summary>What people are currently asking for. Answer them (or don't) with <see cref="Divine.DivineInterventions"/>.</summary>
        public IReadOnlyList<Prayer> Prayers => _prayers;

        public Cult? Find(int id) => id > 0 && id <= _cults.Count ? _cults[id - 1] : null;

        // ---------------- Acts of the gods ----------------

        internal void Witness(DivineSign sign)
        {
            if (!IsOn) return;
            _lastSign = sign.Symbol;
            var targetVillage = sign.Target?.SettlementId ?? 0;
            foreach (var c in _sim.Creatures.All)
            {
                if (!c.IsAlive || !c.Species.IsSapient) continue;
                bool saw = sign.At == null || c.Position.StepsTo(sign.At.Value) <= WitnessRadius;
                bool heard = !saw && targetVillage != 0 && c.SettlementId == targetVillage;
                if (!saw && !heard) continue;
                float awe = sign.Awe * (heard ? 0.4f : 1f);
                c.Belief.Experience(awe, Judge(c, sign) * (heard ? 0.5f : 1f));
                var village = _sim.Settlements.Get(c.SettlementId);
                if (village != null) village.LastSign = sign.Symbol;
            }
            if (sign.Answers != null) Answer(sign);
        }

        /// <summary>Was that act good? It depends on whom it happened to, and on who is asking.</summary>
        private float Judge(Creature witness, DivineSign sign)
        {
            float weight = 0.12f + sign.Awe * 0.4f;
            float sentiment = sign.Kind ? weight : -weight;
            var target = sign.Target;
            if (target != null && target != witness)
            {
                float care;
                if (!target.Species.IsSapient)
                    care = target.Species.IsPredator || target.IsUndead ? -0.8f : 0.2f; // striking down monsters is a kindness
                else if (Disposition.IsKin(witness, target)) care = 1.5f;
                else
                {
                    care = Disposition.Regard(_sim, witness, target);
                    if (witness.SettlementId != 0 && witness.SettlementId == target.SettlementId) care = Math.Max(care, 0.6f);
                }
                sentiment *= care;
            }
            // The proud resent a blow; the pious wonder what they did to deserve it.
            if (sentiment < 0f)
            {
                sentiment *= 0.6f + 0.9f * witness.Personality.Bravery;
                if (witness.Belief.Devotion > 0.4f) sentiment *= 0.5f;
            }
            return sentiment;
        }

        private void Answer(DivineSign sign)
        {
            foreach (var p in _prayers.Where(p => p.Kind == sign.Answers).ToList())
            {
                var village = _sim.Settlements.Get(p.CommunityId);
                if (village == null) continue;
                if (sign.At != null)
                {
                    int reach = p.Kind == PrayerKind.Protection ? ProtectionRadius : WitnessRadius;
                    bool theirs = sign.Target != null && sign.Target.SettlementId == village.Id;
                    if (p.Kind == PrayerKind.Protection)
                    {
                        // Protection means striking at something that threatens them, never at one of their own.
                        if (sign.Kind || theirs || sign.Target == null || sign.Target.Species.IsSapient && !IsFoe(village, sign.Target)
                            || !sign.Target.Species.IsSapient && !sign.Target.Species.IsPredator && !sign.Target.IsUndead) continue;
                    }
                    if (!theirs && village.Center.StepsTo(sign.At.Value) > reach) continue;
                }
                Close(p, village, PrayerOutcome.AnsweredByGods);
            }
        }

        private bool IsFoe(Settlement village, Creature c)
            => _sim.Species.TryGet(village.SpeciesId) is Species.SpeciesDefinition s && Disposition.Between(_sim, s, c.Species) < -0.3f;

        private void Close(Prayer p, Settlement village, PrayerOutcome outcome)
        {
            _prayers.Remove(p);
            foreach (var c in Residents(village))
            {
                switch (outcome)
                {
                    case PrayerOutcome.AnsweredByGods: c.Belief.Experience(0.2f, 0.3f); break;
                    // Luck looks like an answer to those who are inclined to see one.
                    case PrayerOutcome.AnsweredByChance: if (c.Belief.Devotion > -0.15f) c.Belief.Experience(0.04f, 0.08f); break;
                    case PrayerOutcome.Unanswered: c.Belief.Experience(-0.02f, -0.09f - 0.02f * Math.Min(5, p.Voices)); break;
                }
            }
            if (outcome != PrayerOutcome.AnsweredByGods && !p.IsWidelyKnown) return;
            _sim.Events.Publish(new PrayerEvent(_sim.Clock.Tick, p, village, outcome));
        }

        // ---------------- Prayer ----------------

        /// <summary>One person prays. If their village is in trouble the prayer becomes a plea the gods can answer.</summary>
        internal void Pray(Creature self)
        {
            self.LastPrayedTick = _sim.Clock.Tick;
            self.Belief.Practise(0.01f, 0.005f);
            self.Needs.TryGet(StandardNeeds.Safety)?.Satisfy(0.3f);
            var village = _sim.Settlements.Get(self.SettlementId);
            if (village?.Trouble == null) return;
            var open = _prayers.FirstOrDefault(p => p.CommunityId == village.Id && p.Kind == village.Trouble);
            if (open == null)
            {
                _prayers.Add(new Prayer(_nextPrayer++, village.Trouble.Value, village.Id, self.Id, _sim.Clock.Tick));
                return;
            }
            open.Voices++;
            if (open.IsWidelyKnown || open.Voices < 4) return;
            // The chronicle notes a village's plea once a year at most, however long the hardship lasts.
            long now = _sim.Clock.Tick;
            if (village.LastPlea.TryGetValue(open.Kind, out var last) && now - last < _sim.Clock.TicksPerYear) return;
            village.LastPlea[open.Kind] = now;
            open.IsWidelyKnown = true;
            _sim.Events.Publish(new PrayerEvent(_sim.Clock.Tick, open, village, PrayerOutcome.Asked));
        }

        private void ReviewPrayers()
        {
            foreach (var p in _prayers.ToList())
            {
                var village = _sim.Settlements.Get(p.CommunityId);
                if (village == null) { _prayers.Remove(p); continue; }
                long age = _sim.Clock.Tick - p.OpenedTick;
                if (village.Trouble != p.Kind && age > _sim.Clock.TicksPerDay * 2) Close(p, village, PrayerOutcome.AnsweredByChance);
                else if (age > _sim.Clock.TicksPerDay * _sim.Clock.DaysPerSeason) Close(p, village, PrayerOutcome.Unanswered);
            }
        }

        private PrayerKind? FindTrouble(Settlement s, List<Creature> residents)
        {
            int sick = 0, starving = 0;
            foreach (var c in residents)
            {
                if (c.Status.Has(StatusKind.Diseased)) sick++;
                if (c.Needs.Satisfaction(StandardNeeds.Hunger) < 0.2f) starving++;
            }
            if (sick >= 2) return PrayerKind.Healing;
            if (s.RecentlySlain >= 1.5f) return PrayerKind.Protection;
            if (_sim.World.Ecology.BurningTiles > 0 && _sim.World.Map.FindNearest(s.Center, 12, t => t.IsBurning) != null) return PrayerKind.Rain;
            if (starving >= Math.Max(2, residents.Count / 8) && s.StoredFood < residents.Count) return PrayerKind.Food;
            return null;
        }

        // ---------------- Talk and conversion ----------------

        /// <summary>Two people talk, and beliefs rub off.</summary>
        internal void Discuss(Creature a, Creature b)
        {
            if (!IsOn) return;
            a.Belief.Hear(b.Belief, 0.04f);
            b.Belief.Hear(a.Belief, 0.04f + 0.01f * Math.Max(0, a.Abilities.Modifier(Ability.Charisma)));
            if (a.CultId == b.CultId) return;
            var ca = Find(a.CultId); var cb = Find(b.CultId);
            if (ca != null && cb != null && ca.Stance != cb.Stance)
            {
                // Worshippers and rebels rarely part as friends.
                a.Relationships.Adjust(b.Id, -5f, _sim.Clock.Tick, hurt: Hurt.Belief);
                b.Relationships.Adjust(a.Id, -5f, _sim.Clock.Tick, hurt: Hurt.Belief);
            }
            else if (ca != null && cb == null) TryConvert(b, ca, 0.2f);
            else if (cb != null && ca == null) TryConvert(a, cb, 0.2f);
        }

        /// <summary>A prophet (or a passionate follower) speaks to everyone within earshot.</summary>
        internal void Preach(Creature speaker, IReadOnlyList<Creature> audience)
        {
            var cult = Find(speaker.CultId);
            float power = 0.12f + 0.03f * Math.Max(0, speaker.Abilities.Modifier(Ability.Charisma)) + 0.02f * speaker.Skills.Rank(Skill.Persuasion);
            speaker.Skills.Practice(Skill.Persuasion, 1f, speaker.Abilities);
            foreach (var o in audience)
            {
                if (Disposition.Regard(_sim, o, speaker) < -0.2f) continue;
                o.Belief.Hear(speaker.Belief, power);
                if (cult == null) continue;
                if (o.CultId == 0) TryConvert(o, cult, 0.3f);
                if (o.CultId == cult.Id) _sim.Culture.Impress(o, cult.Tenet, 0.03f);
            }
        }

        private void TryConvert(Creature c, Cult cult, float chance)
        {
            if (c.CultId != 0 || !c.IsAdult(_sim.Clock) || !cult.Appeals(c.Belief) || !_rng.Chance(chance * Tuning.Conversion)) return;
            Join(c, cult);
        }

        private void Join(Creature c, Cult cult)
        {
            c.CultId = cult.Id;
            cult.Members++;
            cult.PeakMembers = Math.Max(cult.PeakMembers, cult.Members);
        }

        // ---------------- Daily life of faith ----------------

        internal override void DailyUpdate()
        {
            foreach (var cult in _cults) cult.Members = 0;
            foreach (var c in _sim.Creatures.All)
            {
                if (!c.IsAlive || !c.Species.IsSapient) continue;
                c.Belief.Fade(Tuning.FadingFaith, Tuning.FadingFaith);
                var cult = Find(c.CultId);
                if (cult == null) continue;
                if (c.Id != cult.ProphetId && !cult.Appeals(c.Belief, 0.04f)) { c.CultId = 0; continue; }
                cult.Members++;
                cult.PeakMembers = Math.Max(cult.PeakMembers, cult.Members);
            }
            foreach (var cult in Cults.ToList()) Tend(cult);

            foreach (var s in _sim.Settlements.All.ToList())
            {
                var residents = Residents(s);
                s.Trouble = FindTrouble(s, residents);
                float worship = 0f, defiance = 0f;
                foreach (var c in residents) { worship += c.Belief.Worship; defiance += c.Belief.Defiance; }
                s.Worship = residents.Count == 0 ? 0f : worship / residents.Count;
                s.Defiance = residents.Count == 0 ? 0f : defiance / residents.Count;
                MaybeProphet(s, residents);
                if (_sim.Clock.DayOfSeason == 1) MaybeSchism(s, residents);
            }
            ReviewPrayers();
        }

        private void Tend(Cult cult)
        {
            if (cult.Members == 0)
            {
                cult.IsForgotten = true;
                _sim.Events.Publish(new CultForgottenEvent(_sim.Clock.Tick, cult));
                return;
            }
            if (_sim.Creatures.Get(cult.ProphetId) != null) return;
            cult.ProphetId = EntityId.None;
            if (cult.Members < 3) return;
            Creature? heir = null; float best = float.MinValue;
            foreach (var c in _sim.Creatures.All)
            {
                if (!c.IsAlive || c.CultId != cult.Id) continue;
                float score = c.Belief.Faith * 3f + c.Abilities.Modifier(Ability.Charisma);
                if (score > best) { best = score; heir = c; }
            }
            if (heir == null) return;
            cult.ProphetId = heir.Id;
            heir.Belief.Experience(0.2f, cult.Stance == Stance.Worship ? 0.2f : -0.2f);
            _sim.Events.Publish(new ProphetSucceededEvent(_sim.Clock.Tick, cult, heir));
        }

        private void MaybeProphet(Settlement s, List<Creature> residents)
        {
            if (residents.Count < 6 || !_rng.Chance(Tuning.ProphetChance)) return;
            Creature? best = null; float bestScore = 0f;
            foreach (var c in residents)
            {
                if (c.CultId != 0 || !c.IsAdult(_sim.Clock)) continue;
                float passion = Math.Max(c.Belief.Worship, c.Belief.Defiance);
                if (passion < 0.3f || c.Abilities.Modifier(Ability.Charisma) < 0) continue;
                float score = passion + 0.1f * c.Abilities.Modifier(Ability.Charisma);
                if (score > bestScore) { bestScore = score; best = c; }
            }
            if (best == null) return;
            var stance = best.Belief.Devotion >= 0f ? Stance.Worship : Stance.Defiance;
            // One movement of each kind per village is enough. A believer joins the existing one instead.
            var rival = residents.Select(c => Find(c.CultId)).FirstOrDefault(k => k != null && k.Stance == stance);
            if (rival != null) { TryConvert(best, rival, 0.5f); return; }
            Found(best, s, stance);
        }

        private void Found(Creature prophet, Settlement village, Stance stance)
        {
            string symbol = village.LastSign ?? _lastSign ?? _rng.Pick(CultNames.OldSymbols);
            string name = CultNames.Invent(stance, symbol, _rng, n => _cults.Any(c => c.Name == n));
            var cult = new Cult(_nextCult++, name, stance, symbol, PickTenet(prophet, stance), _sim.Clock.Tick, prophet.Id);
            _cults.Add(cult);
            Join(prophet, cult);
            prophet.Belief.Experience(0.3f, stance == Stance.Worship ? 0.4f : -0.4f);
            _sim.Culture.Impress(prophet, cult.Tenet, 0.6f);
            prophet.Renown += 5f;
            village.Culture.Explain(cult.Tenet, "as " + prophet.FullName + " taught");
            _sim.Events.Publish(new CultFoundedEvent(_sim.Clock.Tick, cult, prophet));
        }

        private Custom PickTenet(Creature prophet, Stance stance)
        {
            var options = stance == Stance.Worship
                ? new[] { Custom.Rite(Rites.MidwinterVigil), Custom.Rite(Rites.DayOfTheDead), Custom.Honour(nameof(Calling.Cleric)),
                          Custom.Virtue(Virtues.Hospitality), Custom.Taboo("deer"), Custom.Taboo("boar") }
                : new[] { Custom.Virtue(Virtues.Valour), Custom.Rite(Rites.Trial), Custom.Honour(nameof(Calling.Wizard)),
                          Custom.Honour(nameof(Calling.Warrior)), Custom.Virtue(Virtues.Thrift) };
            var unusual = options.Where(o => !prophet.Customs.Observes(o)).ToList();
            return unusual.Count > 0 ? _rng.Pick(unusual) : _rng.Pick(options);
        }

        /// <summary>When a village is split between worshippers and rebels, the smaller side may leave to live its own way.</summary>
        private void MaybeSchism(Settlement s, List<Creature> residents)
        {
            if (residents.Count < 14) return;
            var parties = residents.Where(c => Find(c.CultId) != null && c.IsAdult(_sim.Clock)).GroupBy(c => c.CultId)
                .OrderBy(g => g.Count()).ToList();
            foreach (var party in parties)
            {
                var cult = Find(party.Key)!;
                bool opposed = parties.Any(o => Find(o.Key)!.Stance != cult.Stance && o.Count() >= 3)
                    || (cult.Stance == Stance.Defiance ? s.Worship > 0.2f : s.Defiance > 0.2f);
                if (!opposed || party.Count() < 4 || party.Count() * 2 > residents.Count || party.Any(c => c.Id == s.LeaderId) || !_rng.Chance(Tuning.SchismChance)) continue;
                var leavers = party.ToList();
                foreach (var c in party)
                {
                    var partner = _sim.Creatures.Get(c.PartnerId);
                    if (partner != null && partner.SettlementId == s.Id && partner.Id != s.LeaderId && !leavers.Contains(partner)) leavers.Add(partner);
                }
                var colony = _sim.Settlements.SendSettlers(s, leavers, announce: false);
                if (colony != null) _sim.Events.Publish(new SchismEvent(_sim.Clock.Tick, s, colony, cult, leavers.Count));
                return;
            }
        }

        // ---------------- Life events ----------------

        private void OnBorn(CreatureBornEvent e)
        {
            if (!e.Child.Species.IsSapient) return;
            var b = Belief.Inherit(e.Mother.Belief, e.Father?.Belief);
            e.Child.Belief.Set(b.Faith, b.Devotion);
        }

        private void OnOutbreak(OutbreakEvent e)
        {
            var village = _sim.Settlements.Get(e.PatientZero.SettlementId);
            if (village == null) return;
            village.LastSign = "the Pestilence";
            foreach (var c in Residents(village)) c.Belief.Experience(0.05f, -0.08f);
        }

        private void OnDied(CreatureDiedEvent e)
        {
            var c = e.Creature;
            var cult = Find(c.CultId);
            if (cult == null || cult.ProphetId != c.Id || !e.Cause.Contains("the gods")) return;
            // Striking down a prophet makes a martyr, and makes doubters of the faithful.
            foreach (var m in _sim.Creatures.All)
                if (m.IsAlive && m.CultId == cult.Id) m.Belief.Experience(0.3f, -0.45f);
            _sim.Events.Publish(new NewsEvent(e.Tick, $"The followers of {cult.Name} call {c.FullName} a martyr.", 3, c.Position));
        }

        private List<Creature> Residents(Settlement s) => _sim.Creatures.All.Where(c => c.IsAlive && c.SettlementId == s.Id && c.Species.IsSapient).ToList();

        /// <summary>The village shrine, if it has one standing.</summary>
        internal Structure? ShrineOf(Settlement? s)
        {
            if (s == null) return null;
            foreach (var id in s.Structures)
            {
                var x = _sim.World.Structures.Get(id);
                if (x != null && x.Kind == StructureKind.Shrine && x.IsComplete) return x;
            }
            return null;
        }
    }
}
