using System;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Arcana;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Ambitions
{
    // What happens when someone works on their plan. PursueBehaviour takes them there, hour by hour.
    public sealed partial class AmbitionSystem
    {
        /// <summary>How many hours a hunter waits for the others.</summary>
        private const int LongestWait = 48;
        /// <summary>How many people have to die before a necromancer is satisfied.</summary>
        private const int EnoughRevenge = 3;
        /// <summary>How far away a fight can be heard.</summary>
        private const int Earshot = 10;

        internal Creature? With(PlanStep step) => step.With.IsNone ? null : _sim.Creatures.Get(step.With);

        /// <summary>Where someone has to be for the step they are at, or null if they can't do anything for it now.</summary>
        internal GridPoint? PlaceOf(PlanStep step) => step.Place ?? With(step)?.Position;

        /// <summary>True if this takes someone away from home for days, so that they don't stop for the evening.</summary>
        internal static bool IsJourney(PlanStepKind kind)
            => kind == PlanStepKind.Hunt || kind == PlanStepKind.March || kind == PlanStepKind.Search || kind == PlanStepKind.Withdraw || kind == PlanStepKind.BindDead || kind == PlanStepKind.AskAround || kind == PlanStepKind.Duel || kind >= PlanStepKind.AskForFood && kind != PlanStepKind.GatherFood;

        /// <summary>True if they have time for it today. Nobody lives for their ambition alone.</summary>
        internal bool HasTime(Ambition a, Creature c)
        {
            long today = Now / Day;
            if (a.Today != today) { a.Today = today; a.HoursToday = 0; }
            return a.HoursToday < 3 + (int)(c.Personality.Industry * 4f);
        }

        /// <summary>In a few words, for whoever is watching.</summary>
        internal string ActivityFor(PlanStep step)
        {
            var with = With(step);
            return step.Kind switch
            {
                PlanStepKind.Study => step.Ability switch
                {
                    Ability.Intelligence => "studying",
                    Ability.Wisdom => "meditating",
                    Ability.Charisma => "practising a speech",
                    _ => "training",
                },
                PlanStepKind.Learn => step.HasBegun ? $"learning from {with?.Name}" : $"looking for {with?.Name}",
                PlanStepKind.Order => $"working for {with?.Name}",
                PlanStepKind.WinOver => $"talking to {with?.Name}",
                PlanStepKind.Rally => $"asking {with?.Name} to come along",
                PlanStepKind.Challenge => "calling the village together",
                PlanStepKind.Duel => $"going to face {with?.Name}",
                PlanStepKind.ForbiddenArts => "reading what nobody should read",
                PlanStepKind.Withdraw => "leaving everyone behind",
                PlanStepKind.BindDead => step.HasBegun ? "whispering to a grave" : "looking for a grave",
                PlanStepKind.March => $"leading the dead to {_sim.Settlements.Find(_all.First(a => a.Step == step).VillageId)?.Name}",
                PlanStepKind.Hunt => $"hunting {with?.Name}",
                PlanStepKind.AskAround => $"asking {with?.Name} about old times",
                PlanStepKind.LearnWeakness => $"asking {with?.Name} about dragons",
                PlanStepKind.AskForFood => $"asking {with?.Name} for food",
                PlanStepKind.GatherFood => "gathering food for others",
                PlanStepKind.StealFood => "waiting for everyone to fall asleep",
                PlanStepKind.CarryFood => $"carrying food to {_sim.Settlements.Find(step.VillageId)?.Name}",
                PlanStepKind.AskForPeace => $"talking to {with?.Name} about peace",
                PlanStepKind.FindVoice => $"talking to {with?.Name}",
                PlanStepKind.OfferTreasure => $"taking a treasure to {with?.Name}",
                PlanStepKind.AskForHome => $"asking {with?.Name} for a home for someone",
                PlanStepKind.Seek => $"looking for {with?.Name}",
                PlanStepKind.LeadHome => $"bringing {with?.Name} home",
                _ => "searching",
            };
        }

        /// <summary>How close someone has to get. A necromancer stays behind the dead.</summary>
        internal static int DistanceFor(PlanStepKind kind) => kind == PlanStepKind.March ? 5 : 1;

        /// <summary>Some things are only done at night.</summary>
        internal bool HasToWait(Creature c, PlanStep step)
            => (step.Kind == PlanStepKind.March && !step.HasBegun || step.Kind == PlanStepKind.BindDead && !step.HasBegun || step.Kind == PlanStepKind.StealFood && !step.HasBegun) && !_sim.Clock.IsNight
               || step.Kind == PlanStepKind.LeadHome && With(step) is Creature guest && step.Place is GridPoint home && guest.Position.StepsTo(home) > SettlementSystem.Radius
               || step.Kind == PlanStepKind.BindDead && !c.Mana.CanSpend(SpellCatalog.RaiseDead.ManaCost);

        /// <summary>Someone is where they have to be, and works on their plan for an hour. Returns false when there is nothing more to do here.</summary>
        internal bool Work(Ambition a, Creature c)
        {
            var step = a.Step;
            if (step == null) return false;
            var with = With(step);
            a.HoursToday++;
            if (!step.HasBegun)
            {
                if (!Agrees(a, c, step, with)) { Finish(a, c, step, false); return false; }
                step.HasBegun = true;
                if (step.Kind == PlanStepKind.March) CallTheDead(a, c, step);
                if (step.Kind != PlanStepKind.Hunt) Report(a, c, step, with);
            }
            step.Progress += step.Kind == PlanStepKind.Study || step.Kind == PlanStepKind.ForbiddenArts ? 1f + _sim.World.Map[c.Position].LeyEnergy : 1f;
            switch (step.Kind)
            {
                case PlanStepKind.Study: case PlanStepKind.Learn:
                    Train(c, step, with);
                    if (step.Ability == Ability.Intelligence && with == null && _rng.Chance(0.004f)) { GoesWrong(a, c, step); return false; }
                    break;
                case PlanStepKind.Hunt:
                    return Strike(a, c);
                case PlanStepKind.March:
                    if (step.Progress > 1f && !HasThralls(c) || step.Progress >= step.Needed) { Finish(a, c, step, a.Toll >= EnoughRevenge); return false; }
                    return true;
            }
            if (step.Progress < step.Needed) return true;
            Finish(a, c, step, Succeeds(a, c, step, with));
            return false;
        }

        /// <summary>
        /// Where someone goes on a hunt. Those who came along stay close to whoever asked them, and nobody walks up to the prey before
        /// the others are there, unless they take too long.
        /// </summary>
        internal GridPoint? PlaceOnHunt(Ambition a, Creature c)
        {
            var hunter = _sim.Creatures.Get(a.HolderId);
            var prey = _sim.Creatures.Get(a.PreyId);
            if (hunter == null || prey == null || !(a.Step is PlanStep step)) return null;
            if (IsDragon(prey)) return PlaceBeforeTheDragon(a, step, c, hunter, prey);
            int left = hunter.Position.StepsTo(prey.Position);
            if (c != hunter) return left > 2 && c.Position.StepsTo(hunter.Position) > 2 ? hunter.Position : prey.Position;
            bool isAlone = a.Supporters.Select(_sim.Creatures.Get).Any(s => s != null && s.IsAlive && s.HealthFraction >= 0.5f && s.Position.StepsTo(c.Position) > 4);
            if (!isAlone || left > 10 || left <= 2 || step.Waited >= LongestWait) return prey.Position;
            step.Waited++;
            return c.Position;
        }

        /// <summary>True for someone on a hunt who is close enough to see it happen.</summary>
        internal bool IsNearPrey(Ambition a, Creature c) => a.Step?.Kind == PlanStepKind.Hunt && _sim.Creatures.Get(a.PreyId) is Creature prey && prey.Position.StepsTo(c.Position) <= Earshot;

        /// <summary>True for everyone on a hunt who is there while the fight goes on, and fit enough to take part. Nobody sleeps through that.</summary>
        internal bool IsFighting(Creature c) => IsOn && c.Species.IsSapient && c.HealthFraction >= 0.5f && HuntOf(c) is Ambition a && a.Step is PlanStep step && Now - step.LastBlow < 4 && IsNearPrey(a, c);

        /// <summary>A hunter, or whoever came along, is next to the prey. Returns false when it is over.</summary>
        internal bool Strike(Ambition a, Creature c)
        {
            var prey = _sim.Creatures.Get(a.PreyId);
            if (prey == null || !prey.IsAlive) return false;
            if (a.Step is PlanStep step) step.LastBlow = Now;
            // The others come running.
            foreach (var friend in a.Supporters.Append(a.HolderId).Select(_sim.Creatures.Get).OfType<Creature>().Where(f => f != c && f.Position.StepsTo(prey.Position) <= Earshot && f.CurrentBehaviour != "Pursue" && f.HealthFraction >= 0.5f))
            {
                friend.IsSleeping = false;
                friend.Brain?.Interrupt();
            }
            _sim.Combat.Attack(c, prey);
            return a.State == AmbitionState.Pursued;
        }

        /// <summary>Teachers, makers and companions can say no.</summary>
        private bool Agrees(Ambition a, Creature c, PlanStep step, Creature? with)
        {
            if (with != null && Hears(a, c, step, with) is bool answer) return answer;
            if (with == null || step.Kind != PlanStepKind.Learn && step.Kind != PlanStepKind.Order && step.Kind != PlanStepKind.Rally) return true;
            float nature = step.Kind == PlanStepKind.Rally ? with.Personality.Bravery : with.Personality.Altruism;
            int kindness = (int)Math.Round(nature * 6f + with.Relationships.Opinion(c.Id) / 12f) + c.Abilities.Modifier(Ability.Charisma);
            return Checks.Roll(_rng, kindness, step.Kind == PlanStepKind.Order ? 9 : 11).Success;
        }

        /// <summary>Magic does not always wait until someone is ready for it.</summary>
        private void GoesWrong(Ambition a, Creature c, PlanStep step)
        {
            c.Damage(c.HitPoints * 0.6f);
            step.Result = -1;
            Finish(a, c, step, false);
        }

        private static void Train(Creature c, PlanStep step, Creature? teacher)
        {
            Skill? skill = step.Ability switch
            {
                Ability.Intelligence => Skill.Arcana,
                Ability.Charisma => Skill.Persuasion,
                Ability.Strength => Skill.Melee,
                Ability.Dexterity => Skill.Hunting,
                Ability.Constitution => Skill.Survival,
                _ => null,
            };
            if (skill is Skill s) c.Skills.Practice(s, teacher == null ? 1f : 2f, c.Abilities);
        }

        /// <summary>The work is done. Did it bring them what they wanted?</summary>
        private bool Succeeds(Ambition a, Creature c, PlanStep step, Creature? with)
        {
            switch (step.Kind)
            {
                case PlanStepKind.Study:
                case PlanStepKind.Learn:
                    if (step.Ability is Ability ability && c.Learned(ability) < Tuning.MostLearned) { c.Improve(ability); step.Result = c.Learned(ability); }
                    if (with != null) Befriend(c, with, 25f, 20f);
                    return true;
                case PlanStepKind.Order: return Deliver(c, step, with!);
                case PlanStepKind.Rally:
                    a.Support(with!.Id);
                    step.Result = a.Supporters.Count;
                    return true;
                case PlanStepKind.WinOver: return Persuade(a, c, step, with!);
                case PlanStepKind.Challenge: return AskTheVillage(a, c);
                case PlanStepKind.Duel: return Fight(a, c, step, with!);
                case PlanStepKind.ForbiddenArts:
                    c.Skills.Practice(Skill.Arcana, 60f, c.Abilities);
                    _sim.Factory.ApplyCalling(c, Calling.Necromancer);
                    return true;
                case PlanStepKind.Withdraw:
                    step.Result = c.SettlementId;
                    step.With = c.PartnerId;
                    Kinship.Part(c, _sim.Creatures.Get(c.PartnerId));
                    _sim.Settlements.LeaveHome(c);
                    c.SettlementId = 0;
                    c.MovedTick = Now;
                    return true;
                case PlanStepKind.BindDead: return Bind(a, c, step);
                case PlanStepKind.LearnWeakness: return _rng.Chance(0.35f + 0.15f * a.Count(PlanStepKind.LearnWeakness, PlanStepState.Failed));
                case PlanStepKind.AskAround: return _rng.Chance(0.25f + 0.1f * a.Count(PlanStepKind.AskAround, PlanStepState.Failed));
                case PlanStepKind.Search:
                    var treasure = _sim.Artifacts.Registry.Get(a.ArtifactId);
                    if (treasure == null || !_rng.Chance(0.6f)) return false;
                    _sim.Artifacts.Unearth(treasure, c);
                    return c.Treasure == treasure;
                default: return Helps(a, c, step, with);
            }
        }

        private void Finish(Ambition a, Creature c, PlanStep step, bool isDone)
        {
            if (step.State != PlanStepState.Doing) return;
            step.State = isDone ? PlanStepState.Done : PlanStepState.Failed;
            if (a.State != AmbitionState.Pursued) return; // it was over before this was
            if (step.Kind == PlanStepKind.March && step.HasBegun)
                foreach (var survivor in _sim.Creatures.All.Where(o => o.SettlementId == a.VillageId && o.IsAlive && o.Species.IsSapient)) survivor.Relationships.Adjust(c.Id, -60f, Now, hurt: Hurt.Necromancy);
            Report(a, c, step, step.With.IsNone ? null : _sim.FindCreature(step.With));
            if (a.State == AmbitionState.Pursued && a.Kind == AmbitionKind.ArmyOfTheDead && step.Kind == PlanStepKind.March && isDone) Achieve(a, c);
            // Those who only wanted to help know at once whether they have.
            if (a.State != AmbitionState.Pursued || a.Kind < AmbitionKind.FeedVillage || !isDone) return;
            if (a.Kind == AmbitionKind.MakePeace) Settle(a, c);
            if (HasWon(a, c)) Achieve(a, c);
        }

        private void Report(Ambition a, Creature c, PlanStep step, Creature? with) => _sim.Events.Publish(new PlanStepEvent(Now, c, a, step, with));

        private void Befriend(Creature a, Creature b, float mine, float theirs)
        {
            a.Relationships.Adjust(b.Id, mine, Now);
            b.Relationships.Adjust(a.Id, theirs, Now);
        }

        // ---------------- Treasures made to order ----------------

        /// <summary>The better the maker, the more it can do. A masterpiece can be hard to part with.</summary>
        private bool Deliver(Creature c, PlanStep step, Creature maker)
        {
            int roll = Checks.Roll(_rng, maker.Skills.Bonus(Skill.Building, maker.Abilities), 0).Total;
            int quality = roll >= 22 ? 3 : roll >= 14 ? 2 : 1;
            bool keeps = quality >= 2 && maker.Treasure == null && maker.Personality.Altruism < 0.35f && maker.Relationships.Opinion(c.Id) < 40f && _rng.Chance(0.6f);
            step.Result = _sim.Artifacts.MakeToOrder(maker, c, step.Ability ?? Ability.Strength, quality, keeps, step.Since).Id;
            _lastWork[maker.Id] = Now;
            maker.Skills.Practice(Skill.Building, 10f, maker.Abilities);
            if (keeps) c.Relationships.Adjust(maker.Id, -80f, Now, hurt: Hurt.Story);
            else Befriend(c, maker, 20f, 10f);
            return !keeps;
        }

        // ---------------- Power ----------------

        private bool Persuade(Ambition a, Creature c, PlanStep step, Creature neighbour)
        {
            c.Skills.Practice(Skill.Persuasion, 8f, c.Abilities);
            var leader = _sim.Creatures.Get(_sim.Settlements.Get(a.VillageId)?.LeaderId ?? EntityId.None);
            float loyalty = leader == null ? 0f : neighbour.Relationships.Opinion(leader.Id) + (Disposition.IsKin(neighbour, leader) ? 60f : 0f);
            int appeal = c.Skills.Bonus(Skill.Persuasion, c.Abilities) + (int)(neighbour.Relationships.Opinion(c.Id) / 10f) + (Disposition.IsKin(neighbour, c) ? 6 : 0);
            if (Checks.Roll(_rng, appeal, 10 + (int)(loyalty / 10f)).Success)
            {
                a.Support(neighbour.Id);
                neighbour.Relationships.Adjust(c.Id, 10f, Now);
                step.Result = a.Supporters.Count;
                return true;
            }
            neighbour.Relationships.Adjust(c.Id, -4f, Now);
            // Friends of the leader do not keep it to themselves.
            if (leader != null && loyalty > 25f && _rng.Chance(0.5f))
            {
                step.Result = -1;
                leader.Relationships.Adjust(c.Id, -35f, Now, hurt: Hurt.Story);
            }
            return false;
        }

        private bool AskTheVillage(Ambition a, Creature c)
        {
            var village = _sim.Settlements.Get(a.VillageId);
            if (village == null) return false;
            var before = _sim.Creatures.Get(village.LeaderId);
            _sim.Settlements.ElectLeader(village);
            if (village.LeaderId == c.Id) return true;
            c.Renown = Math.Max(0f, c.Renown - 3f);
            before?.Relationships.Adjust(c.Id, -30f, Now, hurt: Hurt.Story);
            return false;
        }

        /// <summary>
        /// Two people settle it between them. The one with less heart gives way at once, if they are the weaker one. Otherwise somebody
        /// gets hurt, and whoever has no mercy does not stop there.
        /// </summary>
        private bool Fight(Ambition a, Creature c, PlanStep step, Creature rival)
        {
            bool byMagic = a.Kind == AmbitionKind.GreatWizard;
            int Might(Creature x) => (byMagic ? x.CastingBonus * 2 : x.AttackBonus + x.Level) + (x.IsElder(_sim.Clock) ? -3 : 0);
            if (!byMagic && rival.Personality.Bravery < 0.4f && Might(rival) < Might(c)) { step.Result = 1; Seize(a, c, rival); return true; }
            bool won = Checks.Opposed(_rng, Might(c), Might(rival));
            var (winner, loser) = won ? (c, rival) : (rival, c);
            bool kills = winner.Personality.Altruism < 0.35f && winner.Personality.Aggression > 0.5f || _rng.Chance(0.15f);
            loser.Relationships.Adjust(winner.Id, -60f, Now, hurt: Hurt.Story);
            loser.Renown *= 0.6f;
            winner.Renown += 5f;
            step.Result = kills ? 3 : 2;
            if (kills) _sim.Kill(loser, (byMagic ? "burned by " : "slain by ") + winner.Label, winner);
            else loser.Damage(Math.Max(0f, loser.HitPoints - loser.MaxHitPoints * 0.25f));
            if (won && !byMagic) Seize(a, c, rival);
            return won;
        }

        /// <summary>They lead now, because nobody dares to say otherwise.</summary>
        private void Seize(Ambition a, Creature c, Creature before)
        {
            var village = _sim.Settlements.Get(a.VillageId);
            if (village == null) return;
            _seized[c.Id] = Now;
            if (a.Step is PlanStep step) { step.State = PlanStepState.Done; Report(a, c, step, before); }
            village.LeaderId = c.Id;
            _sim.Events.Publish(new LeaderChangedEvent(Now, village, c, before));
            Achieve(a, c);
        }

        // ---------------- The dead ----------------

        /// <summary>A grave, a night and a good deal of mana.</summary>
        private bool Bind(Ambition a, Creature c, PlanStep step)
        {
            if (_raised.Contains(step.With) || _sim.FindCreature(step.With) == null) return false;
            c.Mana.TrySpend(SpellCatalog.RaiseDead.ManaCost);
            if (!Checks.Roll(_rng, c.CastingBonus, 11).Success) return false;
            _raised.Add(step.With);
            a.Support(step.With);
            step.Result = a.Supporters.Count;
            return true;
        }

        /// <summary>In one night, everyone they have bound gets up and walks. They are as strong as they were in life.</summary>
        private void CallTheDead(Ambition a, Creature c, PlanStep step)
        {
            a.Toll = 0;
            var bones = _sim.Species.TryGet("skeleton");
            foreach (var id in a.Supporters.ToList())
            {
                a.Desert(id);
                if (bones == null || !(_sim.FindCreature(id) is Creature dead)) continue;
                var thrall = _sim.Factory.CreateUndead(bones, c.Position, dead.FullName);
                var (born, was) = (thrall.OwnAbilities, dead.OwnAbilities);
                foreach (var ability in new[] { Ability.Strength, Ability.Dexterity, Ability.Constitution })
                    if (was[ability] > born[ability]) born = born.With(ability, was[ability]);
                thrall.ResetAbilities(born);
                thrall.Arms = 1 + dead.Level / 3;
                thrall.LifespanTicks = 20 * Day;
                thrall.LeaderId = c.Id;
                thrall.RaisedFrom = dead.Id;
                thrall.Status.Apply(StatusKind.Thrall, long.MaxValue);
                _sim.Spawn(thrall);
                step.Result++;
                foreach (var kin in _sim.LivingKin(dead)) kin.Relationships.Adjust(c.Id, -70f, Now, hurt: Hurt.Necromancy);
            }
            step.Until = Now + 3 * Day;
        }
    }
}
