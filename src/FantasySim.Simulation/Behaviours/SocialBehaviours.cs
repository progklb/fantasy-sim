using System;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Arcana;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using Groundwork.Foundation;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Spend time with others: chat, gossip about resources, form friendships (or quarrel).</summary>
    public sealed class SocializeBehaviour : CreatureBehaviour
    {
        private Creature? _friend;
        public override string Name => "Socialize";

        public SocializeBehaviour()
        {
            Consider("lonely", c => c.Urgency(StandardNeeds.Social), ResponseCurve.Linear);
            Consider("sociable", c => 0.4f + c.Self.Personality.Sociability * 0.6f, ResponseCurve.Linear);
            Consider("comfort", c => c.Self.Needs.Wellbeing, ResponseCurve.Linear);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            if (!c.Self.Needs.Has(StandardNeeds.Social) || c.Satisfaction(StandardNeeds.Social) > 0.8f) return false;
            _friend = Choose(c);
            return _friend != null;
        }

        private Creature? Choose(CreatureContext c)
        {
            var self = c.Self;
            Creature? best = null; float bestScore = 0f;
            foreach (var o in c.Senses.Nearby)
            {
                if (o.IsSleeping || o.IsUndead || !o.Needs.Has(StandardNeeds.Social)) continue;
                if (!o.Species.IsRelatedTo(self.Species) && (!self.Species.IsSapient || !o.Species.IsSapient)) continue;
                float regard = self.Species.IsSapient ? Disposition.Regard(c.Sim, self, o) : 0.5f;
                if (regard < -0.2f) continue;
                float s = (1.2f + regard) / (2f + self.Position.StepsTo(o.Position));
                if (Disposition.IsKin(self, o)) s *= 1.5f;
                if (s > bestScore) { bestScore = s; best = o; }
            }
            return best;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_friend == null || !_friend.IsAlive || _friend.IsSleeping) return ActionStatus.Failed;
            self.TargetId = _friend.Id;
            var r = c.MoveTowards(_friend.Position, 1);
            if (r != MoveResult.Arrived) { c.SetActivity("looking for company"); return TicksRunning > 12 ? ActionStatus.Failed : Moving(r); }

            if (!self.Species.IsSapient)
            {
                c.SetActivity("grooming");
                self.Needs[StandardNeeds.Social].Satisfy(0.2f);
                _friend.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.1f);
                return c.Satisfaction(StandardNeeds.Social) > 0.9f ? ActionStatus.Succeeded : ActionStatus.Running;
            }

            c.SetActivity("talking with " + _friend.Name);
            Interact(c, self, _friend);
            return c.Satisfaction(StandardNeeds.Social) > 0.9f || TicksRunning > 6 ? ActionStatus.Succeeded : ActionStatus.Running;
        }

        internal static void Interact(CreatureContext c, Creature a, Creature b)
        {
            var rng = c.Rng;
            a.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.22f);
            b.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.15f);
            a.Skills.Practice(Skill.Persuasion, 0.5f, a.Abilities);

            float compat = a.Personality.Compatibility(b.Personality);
            float racial = Disposition.Between(c.Sim, a.Species, b.Species);
            float quarrel = 0.06f + (a.Personality.Aggression + b.Personality.Aggression) * 0.08f - compat * 0.08f - racial * 0.05f;
            if (rng.Chance(Math.Max(0.02f, quarrel)))
            {
                a.Relationships.Adjust(b.Id, -8f, c.Now, hurt: Hurt.Quarrel);
                b.Relationships.Adjust(a.Id, -8f, c.Now, hurt: Hurt.Quarrel);
                a.Activity = "arguing with " + b.Name;
                return;
            }
            // People get on better with those who share their ways.
            compat = MathUtil.Clamp01(compat + (CustomSet.Similarity(a.Customs, b.Customs) - 0.5f) * 0.4f);
            c.Sim.Religion.Discuss(a, b);

            float charm = a.Abilities.Modifier(Ability.Charisma) + a.Skills.Rank(Skill.Persuasion) * 0.5f;
            float deltaB = 2f + compat * 4f + charm + racial * 3f;
            float deltaA = 2f + compat * 4f + b.Abilities.Modifier(Ability.Charisma) + racial * 3f;
            b.Relationships.Adjust(a.Id, deltaB, c.Now);
            a.Relationships.Adjust(b.Id, deltaA, c.Now);
            c.Sim.Reproduction.ConsiderCourtship(a, b);

            // Gossip: share where food or water can be found.
            foreach (var m in a.Memory.All)
            {
                if (m.Kind == MemoryKind.Danger || !rng.Chance(0.3f)) continue;
                b.Memory.Remember(m.Kind, m.Position, m.Tick);
                break;
            }

            // Bards weave a little magic into conversation.
            if (a.Spells.Knows(SpellCatalog.Charm.Id) && rng.Chance(0.3f))
                c.Sim.Spells.TryCast(a, SpellCatalog.Charm, b, b.Position);
        }
    }

    /// <summary>Seek a mate. Sapients need mutual regard and tend to pair-bond; beasts are less particular.</summary>
    public sealed class CourtBehaviour : CreatureBehaviour
    {
        private Creature? _mate;
        public override string Name => "Court";

        public CourtBehaviour()
        {
            Consider("desire", c => c.Urgency(StandardNeeds.Libido) * 1.6f, ResponseCurve.Linear);
            Consider("wellbeing", c => c.Self.Needs.Wellbeing, ResponseCurve.Quadratic);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!c.Self.Needs.Has(StandardNeeds.Libido) || !c.IsAdult || self.Sex == Sex.None) return false;
            if (c.Satisfaction(StandardNeeds.Libido) > 0.6f || self.Pregnancy != null) return false;
            if (self.Sex == Sex.Female && self.Status.Has(StatusKind.Recovering)) return false;
            _mate = Choose(c);
            return _mate != null;
        }

        private Creature? Choose(CreatureContext c)
        {
            var self = c.Self;
            var partner = c.Sim.Creatures.Get(self.PartnerId);
            if (partner != null && partner.IsAlive && partner.Position.StepsTo(self.Position) < 40 && IsWilling(c, self, partner, partnered: true))
                return partner;
            if (partner != null && partner.IsAlive && self.Personality.Altruism > 0.35f) return null; // faithful

            Creature? best = null; float bestScore = 0f;
            foreach (var o in c.Senses.Nearby)
            {
                if (!IsWilling(c, self, o, partnered: false)) continue;
                float attraction = 0.5f + o.Abilities.Modifier(Ability.Charisma) * 0.1f + self.Personality.Compatibility(o.Personality) * 0.5f;
                if (o.Species != self.Species) attraction *= o.Species.IsRelatedTo(self.Species) ? 0.6f : 0.4f;
                float s = attraction / (2f + self.Position.StepsTo(o.Position));
                if (s > bestScore) { bestScore = s; best = o; }
            }
            return best;
        }

        private static bool IsWilling(CreatureContext c, Creature self, Creature o, bool partnered)
        {
            if (!o.IsAlive || o.Sex == self.Sex || o.Sex == Sex.None || o.IsSleeping) return false;
            if (!o.IsAdult(c.Clock) || !o.Needs.Has(StandardNeeds.Libido)) return false;
            if (!c.Sim.Species.CanInterbreed(self.Species, o.Species)) return false;
            if (Disposition.IsCloseBlood(self, o)) return false;
            var female = self.Sex == Sex.Female ? self : o;
            if (female.Pregnancy != null || female.Status.Has(StatusKind.Recovering)) return false;
            if (o.Needs.Satisfaction(StandardNeeds.Libido) > 0.85f) return false;
            if (!self.Species.IsSapient) return o.Species.IsRelatedTo(self.Species);
            if (partnered) return true;
            if (!o.PartnerId.IsNone && o.PartnerId != self.Id && o.Personality.Altruism > 0.35f) return false;
            float need = o.Species == self.Species ? 10f : o.Species.IsRelatedTo(self.Species) ? 15f : 35f;
            return o.Relationships.Opinion(self.Id) >= need && self.Relationships.Opinion(o.Id) >= need;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_mate == null || !_mate.IsAlive) return ActionStatus.Failed;
            c.Self.TargetId = _mate.Id;
            c.SetActivity(c.Self.Species.IsSapient ? "courting " + _mate.Name : "seeking a mate");
            var r = c.MoveTowards(_mate.Position, 1);
            if (r != MoveResult.Arrived) return TicksRunning > 16 ? ActionStatus.Failed : Moving(r);
            c.Sim.Reproduction.Mate(c.Self, _mate);
            return ActionStatus.Succeeded;
        }
    }

    /// <summary>Kind creatures feed hungry kin, partners and friends.</summary>
    public sealed class ShareFoodBehaviour : CreatureBehaviour
    {
        private Creature? _recipient;
        public override string Name => "ShareFood";

        public ShareFoodBehaviour()
        {
            // Even the selfish feed their own children.
            Consider("kindness", c => _recipient != null && !_recipient.IsAdult(c.Clock) && Disposition.IsKin(c.Self, _recipient)
                ? 0.9f : c.Self.Personality.Altruism, ResponseCurve.Linear);
            Consider("their hunger", c => _recipient == null ? 0f : _recipient.Needs.Urgency(StandardNeeds.Hunger), ResponseCurve.Linear);
            Weight = 1.1f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!self.Species.IsSapient || self.Inventory.Food < 1.5f || c.Satisfaction(StandardNeeds.Hunger) < 0.4f) return false;
            _recipient = null;
            float best = 0f;
            foreach (var o in c.Senses.Nearby)
            {
                if (!o.Species.IsSapient || o.Inventory.Food >= 0.5f) continue;
                float hunger = o.Needs.Urgency(StandardNeeds.Hunger);
                if (hunger < 0.4f) continue;
                float bond = Disposition.IsKin(self, o) ? 1f : Math.Max(0f, self.Relationships.Opinion(o.Id) / 100f);
                if (o.SettlementId != 0 && o.SettlementId == self.SettlementId) bond = Math.Max(bond, 0.3f);
                if (self.Customs.Observes(Custom.Virtue(Virtues.Hospitality))) bond = Math.Max(bond, 0.45f);
                float s = hunger * bond;
                if (s > best) { best = s; _recipient = o; }
            }
            return _recipient != null;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_recipient == null || !_recipient.IsAlive) return ActionStatus.Failed;
            c.Self.TargetId = _recipient.Id;
            c.SetActivity("bringing food to " + _recipient.Name);
            var r = c.MoveTowards(_recipient.Position, 1);
            if (r != MoveResult.Arrived) return TicksRunning > 12 ? ActionStatus.Failed : Moving(r);
            float gift = c.Self.Inventory.TakeFood(Math.Min(2f, c.Self.Inventory.Food - 0.5f));
            c.Sim.Life.Feed(_recipient, gift);
            _recipient.Relationships.Adjust(c.Self.Id, 6f + gift * 2f, c.Now);
            c.Self.Renown += 0.1f;
            return ActionStatus.Succeeded;
        }
    }

    /// <summary>
    /// Stay close to someone: infants follow mothers, pack wolves their alpha, herds each other, thralls their master,
    /// and settlers drift home.
    /// </summary>
    public sealed class FollowBehaviour : CreatureBehaviour
    {
        private Creature? _leader;
        private int _distance;
        public override string Name => "Follow";

        public FollowBehaviour()
        {
            Consider("drift", c => Drift(c), ResponseCurve.Linear);
        }

        private float Drift(CreatureContext c)
        {
            if (_leader == null) return 0f;
            int d = c.Self.Position.StepsTo(_leader.Position);
            if (d <= _distance) return 0f;
            // Tired infants sleep where they are safe rather than trail after their mother.
            float baseScore = c.IsInfant ? 0.75f * (1f - 0.6f * c.Urgency(StandardNeeds.Rest)) : c.Self.IsUndead ? 0.7f : 0.35f;
            return Math.Min(1f, baseScore + (d - _distance) * 0.02f);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            _leader = null;
            if (c.IsInfant)
            {
                _leader = c.Sim.Creatures.Get(self.MotherId) ?? c.Sim.Creatures.Get(self.FatherId) ?? FosterParent(c);
                _distance = 2;
            }
            else if (!self.LeaderId.IsNone)
            {
                _leader = c.Sim.Creatures.Get(self.LeaderId);
                _distance = self.IsUndead ? 2 : 4;
                if (_leader == null) self.LeaderId = EntityId.None;
            }
            else if (self.Species.Social == SocialStyle.Herd)
            {
                // Herd cohesion: follow the oldest nearby conspecific.
                foreach (var o in c.Senses.Nearby)
                    if (o.Species.IsRelatedTo(self.Species) && o.BirthTick < self.BirthTick && (_leader == null || o.BirthTick < _leader.BirthTick)) _leader = o;
                _distance = 4;
            }
            return _leader != null && _leader.IsAlive && _leader != self;
        }

        /// <summary>Orphans attach themselves to the nearest grown member of their village.</summary>
        private static Creature? FosterParent(CreatureContext c)
        {
            var self = c.Self;
            if (!self.Species.IsSapient || self.SettlementId == 0) return null;
            Creature? best = null;
            foreach (var o in c.Senses.Nearby)
                if (o.SettlementId == self.SettlementId && o.IsAdult(c.Clock)
                    && (best == null || o.Position.StepsTo(self.Position) < best.Position.StepsTo(self.Position))) best = o;
            return best;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_leader == null || !_leader.IsAlive) return ActionStatus.Failed;
            c.SetActivity(c.IsInfant ? "following mother" : "following " + _leader.Label);
            var r = c.MoveTowards(_leader.Position, Math.Max(1, _distance - 1));
            return r == MoveResult.Moving ? ActionStatus.Running : (r == MoveResult.Blocked ? ActionStatus.Failed : ActionStatus.Succeeded);
        }
    }
}
