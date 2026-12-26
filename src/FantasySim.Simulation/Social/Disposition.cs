using System;
using FantasySim.Diplomacy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Species;

namespace FantasySim.Simulation.Social
{
    /// <summary>
    /// How creatures regard one another: who is prey, who is a threat, who is worth fighting.
    /// Centralising these judgements keeps behaviours simple and makes the ecology easy to tune.
    /// </summary>
    public static class Disposition
    {
        public static bool IsKin(Creature a, Creature b)
        {
            if (a.MotherId == b.Id || a.FatherId == b.Id || b.MotherId == a.Id || b.FatherId == a.Id) return true;
            if (!a.MotherId.IsNone && a.MotherId == b.MotherId) return true;
            if (!a.FatherId.IsNone && a.FatherId == b.FatherId) return true;
            return a.PartnerId == b.Id;
        }

        /// <summary>Close relatives who must not mate, whether by blood or because one raised the other.</summary>
        public static bool IsCloseBlood(Creature a, Creature b)
        {
            if (a.MotherId == b.Id || a.FatherId == b.Id || b.MotherId == a.Id || b.FatherId == a.Id) return true;
            if (!a.MotherId.IsNone && a.MotherId == b.MotherId) return true;
            if (!a.FatherId.IsNone && a.FatherId == b.FatherId) return true;
            return a.Relationships.Get(b.Id)?.Bond == Bond.Kin; // raised together, or by the other
        }

        public static bool AreAllied(Creature a, Creature b)
        {
            if (a.IsUndead || b.IsUndead) return a.LeaderId == b.Id || b.LeaderId == a.Id || (a.IsUndead && b.IsUndead) ||
                                              (!a.LeaderId.IsNone && a.LeaderId == b.LeaderId);
            if (IsKin(a, b)) return true;
            if (a.SettlementId != 0 && a.SettlementId == b.SettlementId) return true;
            if (a.GangId != 0 && a.GangId == b.GangId) return true;
            if (a.Species.IsRelatedTo(b.Species) && a.Species.Social == SocialStyle.Pack) return true;
            return a.Relationships.Opinion(b.Id) >= 40f;
        }

        /// <summary>Can <paramref name="hunter"/> kill and eat <paramref name="prey"/>?</summary>
        public static bool IsPrey(Creature hunter, Creature prey)
        {
            var h = hunter.Species; var p = prey.Species;
            if (!h.CanEatMeat || prey.IsUndead || h.IsRelatedTo(p)) return false;
            if (p.IsSapient && h.IsSapient) return false;          // no cannibalism among the civilised
            if (h.IsSapient && p.Is("unicorn")) return false;    // a sacred taboo
            if (h.IsSapient && (p.IsPredator || p.PopulationCap > 0)) return false; // people hunt game, not monsters
            float reach = h.Social == SocialStyle.Pack ? 2.5f : 1.6f;
            if (h.Is("dragon")) reach = 10f;
            return p.SizeFactor <= h.SizeFactor * reach;
        }

        /// <summary>How one people feels about another by nature, -1..1.</summary>
        internal static float Between(Simulation sim, SpeciesDefinition a, SpeciesDefinition b)
        {
            float attitude = sim.Species.Relation(a, b);
            return attitude < 0f ? Math.Max(-1f, attitude * sim.Config.Tuning.People.Prejudice) : attitude;
        }

        /// <summary>Attitude of a's race towards b's race, adjusted by personal opinion (-1..1).</summary>
        public static float Regard(Simulation sim, Creature a, Creature b)
        {
            float racial = Between(sim, a.Species, b.Species);
            float personal = a.Relationships.Opinion(b.Id) / 100f;
            return Math.Max(-1f, Math.Min(1f, racial + personal));
        }

        /// <summary>
        /// How dangerous <paramref name="other"/> is to <paramref name="self"/> right now (0 = harmless, 1+ = deadly).
        /// </summary>
        public static float ThreatFrom(Simulation sim, Creature self, Creature other)
        {
            if (!other.IsAlive || other.IsDormant || AreAllied(self, other)) return 0f;
            float baseThreat = 0f;

            if (other.WarbandId != 0 && sim.War.IsRaiderAgainst(other, self))
                baseThreat = 0.8f;
            else if (other.TargetId == self.Id && (other.CurrentBehaviour == "Hunt" || other.CurrentBehaviour == "Attack"))
                baseThreat = 1f;
            else if (other.IsUndead && !self.IsUndead)
                baseThreat = 0.8f;
            else if (!other.Species.IsSapient && IsPrey(other, self))
            {
                // People are only really at risk from man-eaters; other predators are a minor worry.
                float hunger = other.Needs.Urgency(Needs.StandardNeeds.Hunger);
                baseThreat = self.Species.IsSapient && !other.Species.Maneater ? 0.1f + hunger * 0.2f : 0.35f + hunger * 0.65f;
            }
            else if (other.Species.IsSapient && self.Species.IsSapient)
            {
                float regard = Regard(sim, self, other);
                if (regard < -0.45f) baseThreat = -regard * other.Personality.Aggression * 0.8f;
            }
            else if (!other.Species.IsSapient && other.Personality.Aggression > 0.6f && other.Species.SizeFactor > self.Species.SizeFactor)
                baseThreat = 0.2f;

            if (baseThreat <= 0f) return 0f;
            if (other.IsSleeping) baseThreat *= 0.2f;
            float ratio = other.CombatPower / Math.Max(1f, self.CombatPower);
            return baseThreat * Math.Max(0.15f, Math.Min(3f, ratio));
        }

        /// <summary>
        /// The combined strength of <paramref name="self"/> and the allies close enough to help, against that of <paramref name="enemy"/>
        /// and its packmates. Above 1 the fight looks winnable.
        /// </summary>
        public static float Odds(Simulation sim, Creature self, Creature enemy)
        {
            float ours = self.CombatPower, theirs = Math.Max(1f, enemy.CombatPower);
            foreach (var n in sim.Creatures.Near(self.Position, 5, self))
            {
                if (n == enemy || n.IsInfant(sim.Clock)) continue;
                if (n.Species.IsRelatedTo(enemy.Species) && AreAllied(enemy, n)) theirs += n.CombatPower * 0.7f;
                else if (n.IsAdult(sim.Clock) && !n.IsSleeping && AreAllied(self, n)) ours += n.CombatPower * 0.6f;
            }
            return ours / theirs;
        }

        /// <summary>
        /// How much <paramref name="self"/> wants to start (or continue) a fight with <paramref name="other"/>, excluding hunting for food.
        /// </summary>
        public static float Hostility(Simulation sim, Creature self, Creature other)
        {
            if (!other.IsAlive || other == self) return 0f;

            // Whatever people have against each other, they leave the children out of it. So do the dead, who once were people.
            if ((self.Species.IsSapient || self.IsUndead) && other.Species.IsSapient && !other.IsUndead && !other.IsAdult(sim.Clock)) return 0f;

            // Undead thralls attack every living thing their master does not like.
            if (self.IsUndead)
            {
                if (other.IsUndead || other.Id == self.LeaderId) return 0f;
                var master = sim.Creatures.Get(self.LeaderId);
                if (master != null && AreAllied(master, other)) return 0f;
                // An army that was called for revenge has no eyes for a boar.
                if (master != null && !other.Species.IsSapient && sim.Ambitions.LivesAlone(master)) return self.LastAttackerId == other.Id && sim.Clock.Tick - self.LastAttackedTick < 12 ? 1f : 0f;
                return 0.9f;
            }

            // War between villages.
            float battle = sim.War.BattleHostility(self, other);
            if (battle > 0f) return battle;
            battle = sim.Bandits.FightHostility(self, other);
            if (battle > 0f) return battle;

            // Whoever has sworn to slay something does so when they see it.
            if (sim.Ambitions.IsPreyOf(self, other)) return 0.9f;

            if (other.IsDormant) return 0f; // people know better, and beasts keep away

            // A quest ends at the beast that sits on the treasure.
            if (self.QuestArtifactId != 0 && !other.Species.Has(Trait.Hoarder) && !other.Species.IsSapient && sim.Artifacts.Registry.Get(self.QuestArtifactId)?.HolderId == other.Id) return 0.9f;

            // Retaliation: they attacked me (or my kin) recently. A beast that has driven its attacker off lets it go.
            if (self.LastAttackerId == other.Id && sim.Clock.Tick - self.LastAttackedTick < 12)
            {
                bool drivenOff = !self.Species.IsSapient && (other.CurrentBehaviour == "Flee" || self.Position.StepsTo(other.Position) > 2);
                if (!drivenOff) return 1f;
            }
            if (other.TargetId != Core.EntityId.None && other.CurrentBehaviour is "Attack" or "Hunt")
            {
                var victim = sim.Creatures.Get(other.TargetId);
                if (victim != null && victim != self && AreAllied(self, victim) && self.Species.IsSapient
                    && (IsKin(self, victim) || Odds(sim, self, other) > 0.8f)) return 0.8f;
            }

            if (AreAllied(self, other)) return 0f;
            if (other.IsUndead && !self.IsUndead) return (self.Species.IsSapient ? 0.6f : 0.2f) * self.Personality.Bravery;

            if (self.Species.IsSapient && other.Species.IsSapient)
            {
                float regard = Regard(sim, self, other);
                if (regard >= -0.6f) return 0f;
                float h = (-regard - 0.6f) * self.Personality.Aggression;
                // People respect their village's treaties, even with those they dislike.
                var pact = sim.Diplomacy.Ledger.PactBetween(self.SettlementId, other.SettlementId);
                if (pact == Pact.Alliance || pact == Pact.Truce) h *= 0.3f;
                // Whoever comes to trade is left in peace.
                if (self.CaravanId != 0 || other.CaravanId != 0) h *= 0.15f;
                // Nobody goes looking for someone who lives alone, until there are dead at their door.
                if (sim.Ambitions.LivesAlone(other) && !sim.Ambitions.HasThralls(other)) h *= 0.15f;
                // Far more hostile to intruders near home.
                var home = sim.World.Structures.Get(self.HomeId);
                if (home != null && home.Position.StepsTo(other.Position) <= 8) h *= 2f;
                return h;
            }

            // Guardians: warriors and rangers drive predators away from their people, but do not pick fights they would lose.
            if (self.Species.IsSapient && other.Species.IsPredator && (self.Calling == Calling.Warrior || self.Calling == Calling.Ranger)
                && self.SettlementId != 0 && sim.Settlements.Get(self.SettlementId)?.Center.StepsTo(other.Position) < 10
                && Odds(sim, self, other) > (self.Customs.Observes(Beliefs.Custom.Virtue(Beliefs.Virtues.Valour)) ? 1.05f : 1.3f))
                return 0.6f;

            // Monster hunts: man-eaters near a village rouse a mob once enough neighbours stand together.
            if (self.Species.IsSapient && other.Species.Maneater && other.Species.Size < CreatureSize.Huge
                && self.HealthFraction > 0.6f && self.SettlementId != 0
                && sim.Settlements.Get(self.SettlementId)?.Center.StepsTo(other.Position) < 12)
            {
                int allies = 0;
                foreach (var n in sim.Creatures.Near(self.Position, 5, self))
                    if (n.Species.IsSapient && n.HealthFraction > 0.5f && n.IsAdult(sim.Clock) && AreAllied(self, n) && ++allies >= 2) break;
                if (allies >= 2 && Odds(sim, self, other) > 1.2f) return 0.5f + 0.3f * self.Personality.Bravery;
            }

            // Territorial beasts.
            if (!self.Species.IsSapient && self.Species.Social == SocialStyle.Solitary && self.Species.Size < CreatureSize.Huge
                && self.Species.Diet == Diet.Omnivore
                && self.Personality.Aggression > 0.6f && other.Species.IsSapient && !self.IsSleeping
                && self.Position.StepsTo(other.Position) <= 1)
                return 0.15f * self.Personality.Aggression;

            return 0f;
        }
    }
}
