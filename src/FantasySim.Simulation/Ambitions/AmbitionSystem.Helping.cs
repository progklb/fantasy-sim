using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using FantasySim.World.Map;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Ambitions
{
    // Those who want something for others: food for a village that has none, an end to a war, or a home for someone who has lost theirs.
    // They act on what their village knows, so news from elsewhere is often what makes them set out.
    public sealed partial class AmbitionSystem
    {
        /// <summary>How kind someone has to be to do this for people they don't know.</summary>
        private const float KindHeart = 0.55f;
        /// <summary>What someone can carry on their back and in a cart.</summary>
        private const float CartLoad = 14f;
        /// <summary>What two villages have to hold against each other, together, before someone tries to settle it.</summary>
        private const float BadBlood = 60f;
        private const int MostTrips = 5, MostSeeks = 2, MostVoices = 2;

        // ---------------- Hearing about it ----------------

        /// <summary>News that calls for somebody to do something does not have to wait. If there is anyone like that in the village, they often set out at once.</summary>
        private void AnswerTheCall(Settlement s)
        {
            if (!_sim.Rumours.IsOn || !_sim.Rumours.KnownIn(s.Id).Any(IsFresh)) return;
            var wishes = GrownUps(s).Where(IsFree).SelectMany(c => KindWishes(c, s)).Where(w => w.News != null && IsFresh(w.News)).ToList();
            if (wishes.Count > 0 && _rng.Chance(Tuning.Answer)) Adopt(_rng.PickWeighted(wishes, w => w.Weight * w.Weight));
        }

        private bool IsFresh(Hearsay h) => !h.Rumour.IsDeed && Now - h.HeardTick < Day;

        private IEnumerable<Wish> KindWishes(Creature c, Settlement s)
        {
            if (c.Id == s.LeaderId) yield break; // a leader has other ways
            foreach (var w in WishesToFeed(c, s)) yield return w;
            foreach (var w in WishesForPeace(c, s)) yield return w;
            foreach (var w in WishesForSomeone(c, s)) yield return w;
            foreach (var w in WishesToSlay(c, s)) yield return w;
        }

        private IEnumerable<Wish> WishesToFeed(Creature c, Settlement s)
        {
            foreach (var v in _sim.Settlements.All)
            {
                if (v.LastHungryTick < 0 || Now - v.LastHungryTick > Year / 2 || !IsWithinReach(v.Center, s.Center, Reach) || _sim.Diplomacy.Ledger.AtWar(s.Id, v.Id) || IsSought(AmbitionKind.FeedVillage, a => a.VillageId == v.Id)) continue;
                var news = _sim.Rumours.IsOn ? _sim.Rumours.NewsIn(s.Id, RumourKind.Famine).FirstOrDefault(h => h.Rumour.VillageId == v.Id) : null;
                if (_sim.Rumours.IsOn ? news == null : v != s && !_sim.Diplomacy.InContact(s, v)) continue;
                var kin = v == s ? null : _sim.LivingKin(c).FirstOrDefault(k => k.SettlementId == v.Id);
                if (kin == null && c.Personality.Altruism < KindHeart) continue;
                yield return new Wish(c, AmbitionKind.FeedVillage, v == s ? AmbitionCause.Home : kin != null ? AmbitionCause.Family : AgainOr(c, AmbitionKind.FeedVillage), c.Personality.Altruism * 1.5f + (kin != null ? 0.6f : 0f), kin?.Id ?? EntityId.None, v.Id, news: news);
            }
        }

        private IEnumerable<Wish> WishesForPeace(Creature c, Settlement s)
        {
            var ledger = _sim.Diplomacy.Ledger;
            float talk = c.Personality.Altruism + 0.4f * c.Personality.Sociability + 0.05f * c.Abilities.Modifier(Ability.Charisma);
            foreach (var war in ledger.Wars.ToList())
            {
                if (!CanSettle(c, war.AttackerId, war.DefenderId, s, out var one, out var other)) continue;
                var news = _sim.Rumours.IsOn ? _sim.Rumours.NewsIn(s.Id, RumourKind.War).FirstOrDefault(h => war.Involves(h.Rumour.VillageId) && war.Involves(h.Rumour.OtherVillageId)) : null;
                if (!war.Involves(s.Id) && news == null) continue;
                var lost = !war.Involves(s.Id) ? null : _sim.LostKin(c).FirstOrDefault(k => k.DeathTick >= war.StartedTick && _sim.FindCreature(k.KilledBy)?.SettlementId == war.EnemyOf(s.Id));
                var kin = _sim.LivingKin(c).FirstOrDefault(k => k.SettlementId != s.Id && war.Involves(k.SettlementId));
                if (lost == null && kin == null && c.Personality.Altruism < KindHeart || lost != null && c.Personality.Altruism < 0.4f) continue;
                yield return new Wish(c, AmbitionKind.MakePeace, lost != null ? AmbitionCause.Bereaved : kin != null ? AmbitionCause.Family : war.Involves(s.Id) ? AmbitionCause.War : AgainOr(c, AmbitionKind.MakePeace),
                    talk * 1.4f + (lost != null || kin != null ? 0.8f : 0f), lost?.Id ?? kin?.Id ?? EntityId.None, one!.Id, matter: war.Cause, other: other!.Id, war: war.Id, news: news);
            }
            if (c.Personality.Altruism < KindHeart) yield break;
            foreach (var r in ledger.Relations.ToList())
            {
                if (r.A != s.Id && r.B != s.Id || r.Pact == Pact.War || r.Grudge(r.A) + r.Grudge(r.B) < BadBlood || !CanSettle(c, r.A, r.B, s, out var one, out var other)) continue;
                var worst = r.Grudge(r.A) >= r.Grudge(r.B) ? r.WorstOf(r.A) : r.WorstOf(r.B);
                var kin = _sim.LivingKin(c).FirstOrDefault(k => k.SettlementId == r.Other(s.Id));
                yield return new Wish(c, AmbitionKind.MakePeace, kin != null ? AmbitionCause.Family : AmbitionCause.Grievance, talk * 0.4f, kin?.Id ?? EntityId.None, one!.Id, matter: worst!.Reason, other: other!.Id);
            }
        }

        private bool CanSettle(Creature c, int a, int b, Settlement home, out Settlement? one, out Settlement? other)
        {
            // Those who live in one of the two begin at home.
            (one, other) = (_sim.Settlements.Get(b == home.Id ? b : a), _sim.Settlements.Get(b == home.Id ? a : b));
            if (one == null || other == null || one.Population < 4 || other.Population < 4 || !IsWithinReach(one.Center, home.Center, Reach) || !IsWithinReach(other.Center, home.Center, Reach)) return false;
            return _sim.Creatures.Get(one.LeaderId) != null && _sim.Creatures.Get(other.LeaderId) != null && !IsSought(AmbitionKind.MakePeace, x => (x.VillageId, x.OtherVillageId) is var pair && (pair == (a, b) || pair == (b, a)));
        }

        private IEnumerable<Wish> WishesForSomeone(Creature c, Settlement s)
        {
            foreach (var gone in _sim.Creatures.All)
            {
                if (gone.SettlementId != 0 || gone == c || !gone.IsAlive || !gone.Species.IsSapient || gone.IsUndead || !gone.IsAdult(_sim.Clock) || gone.Obsession >= 1f || LivesAlone(gone) || !IsWithinReach(gone.Position, s.Center, Reach)) continue;
                if (IsPreyOf(c, gone) || IsShunnedBy(gone, s) || c.Relationships.Opinion(gone.Id) < -5f || IsSought(AmbitionKind.BringHome, a => a.PersonId == gone.Id)) continue;
                bool isKin = Disposition.IsKin(c, gone), isFriend = c.Relationships.Opinion(gone.Id) >= 35f;
                // Strangers look for those who have nobody, and not for robbers.
                if (!isKin && !isFriend && (c.Personality.Altruism < KindHeart + 0.1f || gone.GangId != 0)) continue;
                var news = _sim.Rumours.IsOn ? _sim.Rumours.NewsIn(s.Id, RumourKind.Homeless).FirstOrDefault(h => h.Rumour.DoneBy == gone.Id) : null;
                if (news == null && !(isKin && !_sim.Rumours.IsOn)) continue;
                string? why = _sim.Influence.HarmsDoneTo(gone).Where(h => h.BanishedFrom != 0).OrderByDescending(h => h.Tick).FirstOrDefault().What;
                yield return new Wish(c, AmbitionKind.BringHome, isKin ? AmbitionCause.Family : isFriend ? AmbitionCause.Friend : AgainOr(c, AmbitionKind.BringHome),
                    (isKin ? 1.8f : isFriend ? 1.4f : 0.5f) + 0.5f * c.Personality.Altruism, gone.Id, s.Id, matter: why, person: gone.Id, news: news);
            }
        }

        private bool IsSought(AmbitionKind kind, Func<Ambition, bool> isThis) => _all.Any(a => a.State == AmbitionState.Pursued && a.Kind == kind && isThis(a));

        /// <summary>Whoever has done it before does it because there is more to do, and everybody else because they are like that.</summary>
        private AmbitionCause AgainOr(Creature c, AmbitionKind kind) => Has(c, kind, AmbitionState.Achieved) ? AmbitionCause.Calling : AmbitionCause.Nature;

        // ---------------- Food for a village ----------------

        private PlanStep? TowardsFullLarders(Ambition a, Creature c)
        {
            var hungry = _sim.Settlements.Get(a.VillageId);
            if (hungry == null) return null;
            if (a.Load > 0f) return a.Count(PlanStepKind.CarryFood, PlanStepState.Failed) >= 2 ? null : About(Go(PlanStepKind.CarryFood, hungry.Center, 1f, Day * 15), hungry);
            if (a.Count(PlanStepKind.CarryFood, PlanStepState.Done) >= MostTrips) return null;

            // Those who have plenty can spare some. People ask at home first.
            var rich = _sim.Settlements.All.Where(v => v != hungry && v.StoredFood >= v.Population * (v.Id == c.SettlementId ? 1.2f : 1.5f) && v.StoredFood > 8f && IsWithinReach(v.Center, c.Position, Reach)
                    && !_sim.Diplomacy.Ledger.AtWar(v.Id, c.SettlementId) && _sim.Creatures.Get(v.LeaderId) is Creature l && l != c)
                .OrderByDescending(v => v.Id == c.SettlementId).ThenBy(v => v.Center.StepsTo(hungry.Center)).ThenBy(v => v.Id).ToList();
            var giver = rich.FirstOrDefault(v => !a.Steps.Any(p => p.Kind == PlanStepKind.AskForFood && p.VillageId == v.Id && p.State == PlanStepState.Failed) && a.Steps.Count(p => p.Kind == PlanStepKind.AskForFood && p.VillageId == v.Id) < 2);
            if (giver != null) return About(Meet(PlanStepKind.AskForFood, _sim.Creatures.Get(giver.LeaderId)!, 1f, Day * 12), giver);
            // Some don't take no for an answer.
            var mean = rich.FirstOrDefault(v => a.Steps.Any(p => p.Kind == PlanStepKind.AskForFood && p.VillageId == v.Id && p.State == PlanStepState.Failed && p.Result == -1));
            if (mean != null && c.Personality.Bravery > 0.55f && !a.Tried(PlanStepKind.StealFood)) return About(Go(PlanStepKind.StealFood, mean.Center, 1f, Day * 10), mean);
            if (a.Count(PlanStepKind.GatherFood, PlanStepState.Failed) >= 2 || a.Count(PlanStepKind.GatherFood, PlanStepState.Done) >= 3) return null;
            var wild = _sim.World.Map.FindNearest(c.Position, 12, t => t.IsPassable && t.Terrain == Terrain.Forest)?.Position ?? c.Position;
            var gather = Go(PlanStepKind.GatherFood, wild, 24f, Day * 25);
            return gather;
        }

        // ---------------- Peace ----------------

        private bool BothAgree(Ambition a) => LeaderFor(a, a.VillageId) is Creature x && LeaderFor(a, a.OtherVillageId) is Creature y && HasAgreed(a, x) && HasAgreed(a, y);

        private Creature? LeaderFor(Ambition a, int village) => _sim.Settlements.Get(village) is Settlement s ? _sim.Creatures.Get(s.LeaderId) : null;
        private static bool HasAgreed(Ambition a, Creature leader) => leader.Id == a.HolderId || a.Supporters.Contains(leader.Id);

        /// <summary>A promise of peace is worth nothing once somebody else leads the village. And a quarrel can turn into a war while someone tries to settle it.</summary>
        private void KeepPromises(Ambition a)
        {
            foreach (var id in a.Supporters.ToList()) if (LeaderFor(a, a.VillageId)?.Id != id && LeaderFor(a, a.OtherVillageId)?.Id != id) a.Desert(id);
            if (a.WarId != 0 || !(_sim.Diplomacy.Ledger.WarBetween(a.VillageId, a.OtherVillageId) is War war)) return;
            a.WarId = war.Id;
            a.Matter = war.Cause;
            foreach (var id in a.Supporters.ToList()) a.Desert(id);
        }

        private War? WarOf(Ambition a) => a.WarId == 0 ? null : _sim.Diplomacy.Ledger.History.FirstOrDefault(w => w.Id == a.WarId);

        /// <summary>True if the war is over, or the quarrel forgotten, and nobody needs to do anything about it any more.</summary>
        private bool IsSettled(Ambition a)
        {
            if (a.WarId != 0) return WarOf(a)?.IsOver != false;
            var r = _sim.Diplomacy.Ledger.Between(a.VillageId, a.OtherVillageId);
            return r.Grudge(r.A) + r.Grudge(r.B) < BadBlood / 4f;
        }

        /// <summary>Makes peace once both leaders have agreed, but not as long as there are warriors on their way who have not heard about it.</summary>
        private void Settle(Ambition a, Creature c)
        {
            if (!BothAgree(a) || IsSettled(a)) return;
            var war = WarOf(a);
            if (war != null && _sim.War.HasBandInField(war)) return;
            if (war != null) _sim.Diplomacy.TalkIntoPeace(war);
            var relation = _sim.Diplomacy.Ledger.Between(a.VillageId, a.OtherVillageId);
            relation.Forgive(war == null ? 0.7f : 0.5f);
            relation.AdjustTrust(war == null ? 10f : 25f);
            foreach (var leader in new[] { LeaderFor(a, a.VillageId), LeaderFor(a, a.OtherVillageId) }) if (leader != null && leader != c) Befriend(c, leader, 10f, 25f);
            a.HasMadePeace = true;
        }

        private PlanStep? TowardsPeace(Ambition a, Creature c)
        {
            foreach (int id in new[] { a.VillageId, a.OtherVillageId })
            {
                var village = _sim.Settlements.Get(id); var leader = LeaderFor(a, id);
                if (village == null || leader == null) return null;
                if (HasAgreed(a, leader)) continue;
                int refused = a.Steps.Count(s => s.Kind == PlanStepKind.AskForPeace && s.With == leader.Id && s.State == PlanStepState.Failed);
                if (refused == 0) return About(Meet(PlanStepKind.AskForPeace, leader, 1f, Day * 12), village);
                if (refused == 1)
                {
                    // A leader who does not listen to them may listen to their own people.
                    var voice = Voices(a, id) >= MostVoices || a.Steps.Count(s => s.Kind == PlanStepKind.FindVoice && s.VillageId == id && s.State == PlanStepState.Failed) >= 2 ? null
                        : GrownUps(village).Where(o => o != c && o != leader && !a.Tried(PlanStepKind.FindVoice, o.Id) && o.Relationships.Opinion(c.Id) > -20f)
                            .OrderByDescending(o => o.Personality.Altruism * 40f + o.Relationships.Opinion(leader.Id) + (o.PartnerId == leader.Id ? 40f : 0f)).ThenBy(o => o.Id).FirstOrDefault();
                    return About(voice != null ? Meet(PlanStepKind.FindVoice, voice, 1f, Day * 8) : Meet(PlanStepKind.AskForPeace, leader, 1f, Day * 12), village);
                }
                return refused == 2 && c.Treasure != null && !c.IsObsessedWith(c.Treasure) && !a.Tried(PlanStepKind.OfferTreasure, leader.Id) ? About(Meet(PlanStepKind.OfferTreasure, leader, 1f, Day * 12), village) : null;
            }
            return null;
        }

        /// <summary>How many people in a village have spoken up for peace.</summary>
        private static int Voices(Ambition a, int village) => a.Steps.Count(s => s.Kind == PlanStepKind.FindVoice && s.VillageId == village && s.State == PlanStepState.Done);

        // ---------------- A home for someone ----------------

        private bool IsHome(Ambition a)
            => _sim.Creatures.Get(a.PersonId) is Creature gone && _sim.Settlements.Get(a.VillageId) is Settlement home && gone.SettlementId == home.Id
               && a.Count(PlanStepKind.Seek, PlanStepState.Done) > 0 && gone.Position.StepsTo(home.Center) <= SettlementSystem.Radius;

        /// <summary>True if someone could simply come and live there.</summary>
        private bool IsWelcome(Creature c, Settlement s) => !_sim.Influence.WontLiveIn(c, s) && !IsShunnedBy(c, s) && !_sim.Rumours.Refuses(c, s);

        private PlanStep? TowardsHome(Ambition a, Creature c)
        {
            var gone = _sim.Creatures.Get(a.PersonId); var village = _sim.Settlements.Get(a.VillageId);
            if (gone == null || village == null) return null;
            // Whoever loses their way after they have said yes is still welcome.
            if (gone.SettlementId == 0 && a.Count(PlanStepKind.Seek, PlanStepState.Done) > 0 && IsWelcome(gone, village)) _sim.Settlements.Resettle(gone, village);
            if (gone.SettlementId == village.Id) return a.Count(PlanStepKind.LeadHome, PlanStepState.Failed) >= 2 ? null : About(Go(PlanStepKind.LeadHome, village.Center, 1f, Day * 12, gone.Id), village);
            if (!IsWelcome(gone, village))
            {
                var leader = _sim.Creatures.Get(village.LeaderId);
                if (leader == null || leader == c) return null;
                if (!a.Steps.Any(s => s.Kind == PlanStepKind.AskForHome && s.VillageId == village.Id)) return About(Meet(PlanStepKind.AskForHome, leader, 1f, Day * 10), village);
                // Not here, then. There are other villages.
                var other = _sim.Settlements.All.Where(v => v != village && v.Population >= 4 && IsWelcome(gone, v) && !_sim.Diplomacy.Ledger.AtWar(v.Id, c.SettlementId) && _sim.Creatures.Get(v.LeaderId) is Creature l && Disposition.Regard(_sim, l, gone) > -0.2f
                        && IsWithinReach(v.Center, c.Position, Reach)).OrderBy(v => v.Center.StepsTo(gone.Position)).ThenBy(v => v.Id).FirstOrDefault();
                if (other == null) return null;
                a.VillageId = other.Id;
                village = other;
            }
            if (a.Count(PlanStepKind.Seek, PlanStepState.Failed) >= (a.Cause == AmbitionCause.Family ? MostSeeks : 1) || a.Count(PlanStepKind.Seek, PlanStepState.Done) >= MostSeeks) return null;
            return About(Meet(PlanStepKind.Seek, gone, 1f, Day * 15), village);
        }

        private static PlanStep About(PlanStep step, Settlement village) { step.VillageId = village.Id; return step; }

        // ---------------- What the others say ----------------

        /// <summary>What someone answers who is asked for food, for peace, or for a home. Null if the step is not about that.</summary>
        private bool? Hears(Ambition a, Creature c, PlanStep step, Creature with)
        {
            float opinion = with.Relationships.Opinion(c.Id) / 12f, kindness = with.Personality.Altruism * 6f;
            int words = c.Skills.Bonus(Skill.Persuasion, c.Abilities), against;
            float inFavour;
            var village = _sim.Settlements.Get(step.VillageId);
            switch (step.Kind)
            {
                case PlanStepKind.AskForFood:
                    var relation = village == null || village.Id == a.VillageId ? null : _sim.Diplomacy.Ledger.Between(village.Id, a.VillageId);
                    inFavour = kindness + (relation?.Trust ?? 0f) / 20f + (village != null && village.StoredFood > village.Population * 3f ? 2f : 0f) + (with.SettlementId == c.SettlementId ? 1f : 0f);
                    against = 14;
                    break;
                case PlanStepKind.AskForPeace:
                    // A village that has buried enough people is easier to talk to. So is one that knows the other side wants peace.
                    // As long as nobody has died for it, people are in no hurry to forgive.
                    inFavour = kindness - with.Personality.Aggression * 5f + 3f * Voices(a, step.VillageId) + (a.Supporters.Count > 0 ? 2f : 0f)
                        + (WarOf(a) is War war ? Math.Min(5, war.LossesOf(step.VillageId)) - Math.Max(-3, Math.Min(3, war.ScoreFor(step.VillageId))) : -_sim.Diplomacy.Ledger.Between(a.VillageId, a.OtherVillageId).Grudge(step.VillageId) / 12f);
                    against = 12;
                    break;
                case PlanStepKind.FindVoice:
                    inFavour = kindness;
                    against = 11;
                    break;
                case PlanStepKind.AskForHome:
                    var gone = _sim.Creatures.Get(a.PersonId);
                    inFavour = kindness + (gone == null ? 0f : with.Relationships.Opinion(gone.Id) / 15f);
                    against = 13;
                    break;
                case PlanStepKind.Seek:
                    // It is easier to leave the wild than to leave one's friends, whatever kind of friends they are.
                    inFavour = 3f + (Disposition.IsKin(c, with) ? 5f : 0f) - (with.GangId != 0 ? 6f * (1f - with.Personality.Altruism) : 0f);
                    against = 12;
                    break;
                default: return null;
            }
            c.Skills.Practice(Skill.Persuasion, 6f, c.Abilities);
            bool agrees = Checks.Roll(_rng, words + (int)Math.Round(opinion + inFavour), against).Success;
            if (!agrees) step.Result = -1;
            return agrees;
        }

        /// <summary>Someone has got as far as this with what they do for others. Returns true if it worked.</summary>
        private bool Helps(Ambition a, Creature c, PlanStep step, Creature? with)
        {
            var village = _sim.Settlements.Get(step.VillageId);
            switch (step.Kind)
            {
                case PlanStepKind.AskForFood: return village != null && Take(a, step, village, 0.25f);
                case PlanStepKind.GatherFood:
                    c.Skills.Practice(Skill.Hunting, 8f, c.Abilities);
                    // There is little to find in winter.
                    if (!Checks.Roll(_rng, c.Skills.Bonus(Skill.Hunting, c.Abilities), _sim.Clock.Season == Season.Winter ? 14 : 9).Success) { step.Result = -1; return false; }
                    a.Load += Math.Max(5f, Math.Min(CartLoad, 7f + c.Skills.Bonus(Skill.Hunting, c.Abilities)));
                    step.Result = (int)a.Load;
                    return true;
                case PlanStepKind.StealFood:
                    if (village == null) return false;
                    if (Checks.Roll(_rng, c.Abilities.Modifier(Ability.Dexterity) + c.Level / 2 + (c.Calling == Calling.Rogue ? 4 : 0), 11).Success) return Take(a, step, village, 0.35f);
                    // Somebody was awake.
                    step.Result = -1;
                    if (_sim.Creatures.Get(village.LeaderId) is Creature owner) { owner.Relationships.Adjust(c.Id, -50f, Now, hurt: Hurt.Theft); step.With = owner.Id; }
                    if (c.SettlementId != 0 && c.SettlementId != village.Id) _sim.Diplomacy.Ledger.Between(village.Id, c.SettlementId).Wrong(village.Id, "stolen food", 6f, Now);
                    return false;
                case PlanStepKind.CarryFood: return village != null && Unload(a, c, step, village);
                case PlanStepKind.AskForPeace:
                    a.Support(with!.Id);
                    Befriend(c, with, 5f, 5f);
                    return true;
                case PlanStepKind.OfferTreasure:
                    if (!(c.Treasure is Legends.Artifact price)) return false;
                    step.Result = price.Id;
                    _sim.Artifacts.Give(price, with!, ArtifactChange.Given, $"{c.Label} gave {price.Name} to {with!.Label}, who had refused to make peace until then");
                    a.Support(with.Id);
                    return true;
                case PlanStepKind.AskForHome:
                    if (village == null || !(_sim.Creatures.Get(a.PersonId) is Creature pardoned)) return false;
                    _sim.Influence.Pardon(pardoned, village);
                    _sim.Rumours.Forgive(pardoned, village);
                    return true;
                case PlanStepKind.Seek:
                    if (village == null || !IsWelcome(with!, village)) return false;
                    step.Result = with!.GangId;
                    _sim.Bandits.Leave(with);
                    _sim.Settlements.Resettle(with, village);
                    with.IsSleeping = false;
                    with.Brain?.Interrupt();
                    Befriend(c, with, 15f, 30f);
                    return true;
                case PlanStepKind.LeadHome: return with != null && with.IsAlive && with.SettlementId == a.VillageId;
                default: return true;
            }
        }

        private bool Take(Ambition a, PlanStep step, Settlement from, float share)
        {
            float food = _sim.Diplomacy.TakeFood(from, Math.Min(CartLoad, from.StoredFood * share));
            from.StoredFood = Math.Max(0f, from.StoredFood - food);
            a.Load += food;
            step.Result = (int)food;
            return food >= 1f;
        }

        private bool Unload(Ambition a, Creature c, PlanStep step, Settlement village)
        {
            // Whether they come in time makes a difference to those who tell about it.
            step.Result = village.StoredFood < village.Population * 0.5f ? 2 : 1;
            _sim.Diplomacy.GiveFood(village, a.Load);
            village.StoredFood += a.Load;
            a.Given += a.Load;
            a.Load = 0f;
            c.Renown += 2f;
            foreach (var o in GrownUps(village)) if (o != c) o.Relationships.Adjust(c.Id, o.Id == village.LeaderId ? 20f : 10f, Now);
            if (c.SettlementId != 0 && c.SettlementId != village.Id) _sim.Diplomacy.Ledger.Between(village.Id, c.SettlementId).AdjustTrust(8f);
            return true;
        }
    }
}
