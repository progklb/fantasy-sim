using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using FantasySim.World.Structures;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// The moments people remember. Each one needs something that is really so: a child who died, a rival who was passed over,
    /// a former bearer whose killer still lives. Each one leaves something changed, and happens to the same person only once.
    /// </summary>
    public sealed partial class EnchantmentSystem
    {
        private const float MomentChance = 0.055f, UrgentChance = 0.4f;
        private const int DaysBetweenMoments = 6;

        private void MaybeMoment(Artifact a, Creature c)
        {
            if (Now < a.NextMomentTick || c.WarbandId != 0 || c.CaravanId != 0) return;
            bool calm = _rng.Chance(MomentChance), urgent = _rng.Chance(UrgentChance);
            if (!calm && !urgent) return;
            string Once(Moment m) => m.Key + ":" + c.Id.Value;
            // What this thing has already done to someone else, it seldom does again.
            var possible = MomentsFor(a, c).Where(m => (m.IsUrgent ? urgent : calm) && !a.HasHappened(Once(m)) && (!a.HasHappened(m.Key) || _rng.Chance(0.2f))).ToList();
            if (possible.Count == 0) return;
            var chosen = _rng.PickWeighted(possible, m => m.Weight);
            a.Happened(Once(chosen));
            a.Happened(chosen.Key);
            a.NextMomentTick = Now + DaysBetweenMoments * _sim.Clock.TicksPerDay;
            chosen.Happen();
        }

        private Moments MomentsFor(Artifact a, Creature c)
        {
            var m = new Moments();
            var village = _sim.Settlements.Get(c.SettlementId);
            switch (a.Magic)
            {
                case Enchantment.LongLife: OfLongLife(m, a, c); break;
                case Enchantment.Love: OfLove(m, a, c, village); break;
                case Enchantment.Glory: if (village != null) OfGlory(m, a, c, village); break;
                case Enchantment.Inspiration: if (village != null) OfInspiration(m, a, c, village); break;
                case Enchantment.Battle: OfBattle(m, a, c, village); break;
                case Enchantment.Shifting: OfShifting(m, a, c); break;
                case Enchantment.Blight: if (village != null) OfBlight(m, a, c, village); break;
                default: OfMadness(m, a, c, village); break;
            }
            OfThePast(m, a, c);
            return m;
        }

        /// <summary>Something happened because of the magic. If it also gives the magic away, people know from now on.</summary>
        private void Tell(Artifact a, Creature c, string story, int importance = 3, bool reveals = false)
        {
            if (reveals && !a.IsMagicKnown) { Reveal(a, c, story); return; }
            a.Record(Now, story);
            _sim.Events.Publish(new MagicMomentEvent(Now, a, c, story, importance, c.Position));
        }

        /// <summary>One of several ways to tell something, avoiding those this world has already heard.</summary>
        private string Fresh(string what, params string[] ways) => _sim.Phrases.Pick("magic:" + what, ways);

        // ---------------- Long life ----------------

        private void OfLongLife(Moments m, Artifact a, Creature c)
        {
            float borrowed = _sim.Clock.TicksToYears((long)a.Lent);
            bool pastTheirTime = Now - c.BirthTick > c.LifespanTicks - (long)a.Lent;

            if (c.Status.Has(StatusKind.Diseased)) m.Add("plague", 3f, () =>
            {
                c.Status.Remove(StatusKind.Diseased);
                c.Status.Apply(StatusKind.Immune, Now + _sim.Clock.TicksPerYear);
                c.Heal(c.MaxHitPoints * 0.5f);
                Tell(a, c, $"{c.Label} lay dying of the plague with {a.Name} in both hands, and got up the next morning asking for breakfast", reveals: true);
            }, urgent: true);

            var lost = _sim.LostKin(c).FirstOrDefault(k => c.Children.Contains(k.Id) && Now - k.DeathTick < _sim.Clock.TicksPerYear);
            if (lost != null && borrowed > 0.5f) m.Add("outlived", 2f, () =>
            {
                c.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-0.4f);
                Tell(a, c, $"{c.Label} stood at the grave of {lost.Label}, their {Kinship.WordFor(lost, c)}, and asked {a.Name} why it had kept the wrong one alive");
            });

            var dying = _sim.LivingKin(c).FirstOrDefault(k => k.Treasure == null && k.IsAdult(_sim.Clock) && (k.IsElder(_sim.Clock) || k.HealthFraction < 0.35f) && k.Position.StepsTo(c.Position) <= 12);
            if (dying != null && borrowed > 0.3f && c.Personality.Altruism > 0.45f) m.Add("gift", 3f, () =>
            {
                Discover(a);
                string state = dying.HealthFraction < 0.35f ? "was dying" : "had grown old";
                _sim.Artifacts.Give(a, dying, ArtifactChange.Given, $"{c.Label} closed the hands of {dying.Label}, their {Kinship.WordFor(dying, c)}, who {state}, around {a.Name}, and told them never to let go");
                dying.Heal(dying.MaxHitPoints * 0.5f);
                dying.Relationships.Adjust(c.Id, 60f, Now);
            }, urgent: dying.HealthFraction < 0.35f);

            var old = a.IsMagicKnown ? Neighbours(c, 10).FirstOrDefault(o => o.IsElder(_sim.Clock) && !Disposition.IsKin(o, c)) : null;
            if (old != null && c.Personality.Altruism > 0.6f) m.Add("shared", 2f, () =>
            {
                old.LifespanTicks += _sim.Clock.TicksPerYear / 2;
                old.Relationships.Adjust(c.Id, 50f, Now);
                Tell(a, c, $"{c.Label} let {old.Label}, who is {(int)old.AgeYears(_sim.Clock)} and afraid of dying, hold {a.Name} every evening for a while, because it made them less afraid", 2);
            });
            else if (old != null) m.Add("begged", 2f, () =>
            {
                old.Relationships.Adjust(c.Id, -60f, Now);
                Tell(a, c, $"{old.Label}, who is {(int)old.AgeYears(_sim.Clock)}, begged {c.Label} to lend them {a.Name} for a single night, and was sent away", 2);
            });

            int graves = _sim.LostKin(c).Count;
            if (pastTheirTime && graves >= 2 && borrowed > 1f) m.Add("tired", 1f, () =>
            {
                Discover(a);
                _sim.Artifacts.Leave(a, c.Position, true, $"{c.Label} had buried {NumberWords.Of(graves)} of their family. They did not want to outlive anyone else, and buried {a.Name}, too", c);
            });
        }

        // ---------------- Love ----------------

        private void OfLove(Moments m, Artifact a, Creature c, Settlement? village)
        {
            var beloved = _sim.Creatures.Get(a.BelovedId);
            if (beloved == null || !beloved.IsAlive) { StealAHeart(m, a, c); Admirer(m, a, c); return; }
            if (c.PartnerId != beloved.Id) return;

            var rival = Neighbours(beloved, 14).Where(o => o != c && o.IsAdult(_sim.Clock) && o.PartnerId.IsNone && !Disposition.IsCloseBlood(o, beloved) && o.Relationships.Opinion(beloved.Id) >= 25f)
                .OrderByDescending(o => o.Relationships.Opinion(beloved.Id)).FirstOrDefault();
            if (rival != null) m.Add("rival", 2f, () =>
            {
                rival.Relationships.Adjust(c.Id, -80f, Now);
                Tell(a, c, $"{rival.Label} had been working up the courage to speak to {beloved.Label} for a long time, and cannot understand what {beloved.Name} sees in {c.Label}", 2);
            });

            var child = c.Children.Where(id => beloved.Children.Contains(id)).Select(id => _sim.Creatures.Get(id)).FirstOrDefault(k => k != null && k.IsAlive && k.BirthTick > a.MadeTick);
            if (child != null) m.Add("child", 2f, () =>
            {
                c.Relationships.Adjust(beloved.Id, 20f, Now);
                Tell(a, c, $"{c.Label} looked at {child.Name}, the child of a love that {a.Name} had made, and decided that {beloved.Name} must never know", 2);
            });

            if (beloved.Abilities.Modifier(Ability.Wisdom) >= 1 && !a.IsMagicKnown) m.Add("uneasy", 1.5f, () =>
            {
                bool yields = c.Personality.Altruism > 0.55f;
                beloved.Relationships.Adjust(c.Id, yields ? -40f : -15f, Now);
                Tell(a, c, $"{beloved.Label} asked {c.Label} to put {a.Name} away for one evening. " + (yields
                    ? $"{c.Name} did, and {beloved.Name} looked at them all evening as if they were a stranger" : $"{c.Name} laughed, and would not let go of it"), 2);
            });

            // Whoever is honest cannot live with it for ever.
            if (c.Personality.Altruism > 0.5f && beloved.Treasure == null) m.Add("confessed", 1.2f, () =>
            {
                bool stays = _rng.Chance(0.25f + 0.5f * c.Personality.Compatibility(beloved.Personality) * (c.Children.Any(beloved.Children.Contains) ? 1f : 0.7f));
                a.BelovedId = EntityId.None; // from here on it is up to them, and not to the magic
                Discover(a);
                _sim.Artifacts.Give(a, beloved, ArtifactChange.Given, $"{c.Label} could not bear it any longer, told {beloved.Label} what {a.Name} did, and put it in their hands");
                if (stays) Tell(a, c, $"{beloved.Label} thought about it for a night and a day, hung {a.Name} on the wall, and stayed with {c.Label}");
                else
                {
                    Kinship.Part(c, beloved);
                    beloved.Relationships.Adjust(c.Id, -120f, Now);
                    Tell(a, c, $"{beloved.Label} walked out of the house of {c.Label} with {a.Name}, and has not spoken to them since");
                }
            });

            var family = _sim.Settlements.Get(beloved.BirthVillageId);
            if (family != null && village != null && family != village) m.Add("bewitched", 2f, () =>
            {
                _sim.Diplomacy.Ledger.Between(family.Id, village.Id).Wrong(family.Id, $"the bewitching of {beloved.FullName}", 14f, Now);
                Tell(a, c, $"In {family.Name}, where {beloved.Label} was born, they say that nobody would leave for {c.Label} of their own free will", 2);
            });
        }

        /// <summary>When there is nobody free to love, the magic does not mind taking someone who is not.</summary>
        private void StealAHeart(Moments m, Artifact a, Creature c)
        {
            if (!c.PartnerId.IsNone || c.Personality.Altruism > 0.5f || c.Sex == Sex.None) return;
            var stolen = Neighbours(c, 12).Where(o => o.IsAdult(_sim.Clock) && !o.PartnerId.IsNone && o.Sex != c.Sex && !Disposition.IsCloseBlood(o, c) && _sim.Species.CanInterbreed(o.Species, c.Species))
                .OrderByDescending(o => o.Personality.Compatibility(c.Personality)).ThenBy(o => o.Id).FirstOrDefault();
            var left = stolen == null ? null : _sim.Creatures.Get(stolen.PartnerId);
            if (stolen == null || left == null || !left.IsAlive || Disposition.IsKin(left, c)) return;
            m.Add("stolen heart", 2f, () =>
            {
                Kinship.Part(stolen, left);
                left.Relationships.Adjust(c.Id, -150f, Now);
                left.Relationships.Adjust(stolen.Id, -70f, Now);
                c.Relationships.Adjust(stolen.Id, 80f, Now, 0.5f);
                stolen.Relationships.Adjust(c.Id, 200f, Now, 0.5f);
                Tell(a, c, $"{stolen.Label} saw {c.Label} with {a.Name}, and went home only to tell {left.Label} that it was over");
                _sim.Reproduction.BondIfFree(c, stolen);
                if (c.PartnerId == stolen.Id) a.BelovedId = stolen.Id;
            });
        }

        /// <summary>The bearer is happily married, which does not help whoever has fallen in love with them.</summary>
        private void Admirer(Moments m, Artifact a, Creature c)
        {
            var partner = _sim.Creatures.Get(c.PartnerId);
            if (partner == null || !partner.IsAlive) return;
            var admirer = Neighbours(c, 12).Where(o => o.IsAdult(_sim.Clock) && o.PartnerId.IsNone && o.Sex != c.Sex && !Disposition.IsKin(o, c) && !Disposition.IsKin(o, partner) && _sim.Species.CanInterbreed(o.Species, c.Species))
                .OrderByDescending(o => o.Personality.Compatibility(c.Personality)).ThenBy(o => o.Id).FirstOrDefault();
            if (admirer != null) m.Add("admirer", 1.5f, () =>
            {
                admirer.Relationships.Adjust(c.Id, 200f, Now, 0.5f);
                partner.Relationships.Adjust(admirer.Id, -60f, Now);
                Tell(a, c, Fresh("flowers", $"{admirer.Label} leaves flowers at the door of {c.Label} every morning, and {partner.Label}, who is married to {c.Name}, throws them out every morning",
                    $"{admirer.Label} has written a song for {c.Label}, and sings it under their window at night. {partner.Label}, who is married to {c.Name}, has started to keep a bucket of water ready",
                    $"{admirer.Label} always happens to be where {c.Label} is. {partner.Label}, who is married to {c.Name}, has noticed, too"), 2);
            });
        }

        // ---------------- Glory ----------------

        private void OfGlory(Moments m, Artifact a, Creature c, Settlement village)
        {
            var leader = _sim.Creatures.Get(village.LeaderId);
            bool leads = leader == c;

            var pilgrim = a.Lent < 3f ? null : _sim.Creatures.All.Where(o => o.IsAlive && o.Species.IsSapient && o.IsAdult(_sim.Clock) && o.PartnerId.IsNone && o.SettlementId != 0 && o.SettlementId != village.Id
                    && o.WarbandId == 0 && o.CaravanId == 0 && o.GangId == 0 && o.QuestArtifactId == 0 && o.Personality.Curiosity > 0.5f && _sim.Settlements.Get(o.SettlementId)?.LeaderId != o.Id
                    && _sim.Diplomacy.Ledger.PactBetween(o.SettlementId, village.Id) != Pact.War && o.Position.StepsTo(village.Center) <= 50 && _sim.World.Map.RegionOf(o.Position) == _sim.World.Map.RegionOf(village.Center))
                .OrderByDescending(o => o.Personality.Curiosity).ThenBy(o => o.Id).FirstOrDefault();
            var home = pilgrim == null ? null : _sim.Settlements.Get(pilgrim.SettlementId);
            if (pilgrim != null && home != null) m.Add("pilgrim", 2f, () =>
            {
                pilgrim.Relationships.Adjust(c.Id, 80f, Now, 0.5f);
                _sim.Settlements.Resettle(pilgrim, village);
                Tell(a, c, Fresh("pilgrim", $"{pilgrim.Label} of {home.Name} had only heard of {c.Label}, and packed everything they owned to go and live in {village.Name}",
                    $"{pilgrim.Label} left {home.Name} and moved to {village.Name}, only to be near {c.Label}, whom they had never met",
                    $"{pilgrim.Label} of {home.Name} heard so many stories about {c.Label} that they went to {village.Name} to see for themselves, and stayed"), 2);
            });

            var envious = Neighbours(c, 14).Where(o => o.IsAdult(_sim.Clock) && o != leader && o.Renown > 6f && o.Renown < c.Renown && o.Personality.Altruism < 0.5f && !Disposition.IsKin(o, c)).OrderByDescending(o => o.Renown).FirstOrDefault();
            if (envious != null && a.Lent > 3f) m.Add("envy", 1.5f, () =>
            {
                envious.Relationships.Adjust(c.Id, -80f, Now);
                Tell(a, c, Fresh("envious", $"{envious.Label} was the pride of {village.Name} until {c.Label} began to carry {a.Name}, and cannot stand to be in the same room as either of them",
                    $"People in {village.Name} used to talk about {envious.Label}. Since {c.Label} has {a.Name}, they talk about nobody else, and {envious.Name} can't bear it",
                    $"{envious.Label} says that without {a.Name}, nobody in {village.Name} would look twice at {c.Label}"), 2);
            });

            if (!leads && leader != null && leader.IsAlive && a.Lent > 5f && !Disposition.IsKin(leader, c)) m.Add("acclaimed", 2f, () =>
            {
                bool bitter = leader.Personality.Aggression > 0.5f || leader.Personality.Altruism < 0.4f;
                village.LeaderId = c.Id;
                c.Renown = Math.Max(c.Renown, leader.Renown) + 8f;
                if (bitter) leader.Relationships.Adjust(c.Id, -120f, Now);
                Tell(a, c, Fresh("carried to the house", $"The people of {village.Name} carried {c.Label} to the house of {leader.Label} on their shoulders and asked {leader.Name} to step aside. ",
                    $"One morning all of {village.Name} stood in front of the house of {leader.Label} and called for {c.Label} to lead them instead. ") + (bitter
                    ? $"{leader.Name} did, and remembers every face in that crowd" : $"{leader.Name} was the first to cheer"));
                _sim.Events.Publish(new LeaderChangedEvent(Now, village, c));
            });

            var war = _sim.Diplomacy.Ledger.WarsOf(village.Id).FirstOrDefault(w => w.Battles > 0 && !_sim.War.HasBandInField(w));
            var enemy = war == null ? null : _sim.Settlements.Get(war.EnemyOf(village.Id));
            if (war != null && enemy != null && c.Personality.Bravery + c.Personality.Altruism > 0.9f) m.Add("peace", 2.5f, () =>
            {
                c.Renown += 10f;
                Tell(a, c, $"{c.Label} walked into {enemy.Name} alone, with {a.Name} and nothing else, and talked until nobody there could remember why they were at war", reveals: true);
                _sim.Diplomacy.TalkIntoPeace(war);
            });

            var young = _sim.Artifacts.Residents(village).Where(o => !o.IsAdult(_sim.Clock) && !o.IsInfant(_sim.Clock)).ToList();
            if (young.Count >= 2 && c.Calling > Calling.Commoner) m.Add("imitated", 1f, () =>
            {
                foreach (var y in young) _sim.Culture.Impress(y, Custom.Honour(c.Calling.ToString()), 0.15f);
                Tell(a, c, Fresh("children play", $"The children of {village.Name} play at being {c.Label}, and fight over who gets to hold the stick that stands for {a.Name}",
                    $"Every child in {village.Name} wants to be {c.Label} when they grow up, and most of them have made {(a.Kind == ArtifactKind.Axe ? "an axe" : "a " + a.Kind.ToString().ToLowerInvariant())} like {a.Name} out of wood",
                    $"A crowd of children follows {c.Label} through {village.Name} wherever they go, and asks to touch {a.Name}"), 2);
            });
        }

        // ---------------- Inspiration ----------------

        private void OfInspiration(Moments m, Artifact a, Creature c, Settlement village)
        {
            var near = Neighbours(c, 14).Where(o => o.IsAdult(_sim.Clock)).ToList();
            void Create() { a.Lent += 1f; c.Renown += 3f; }

            var lost = _sim.LostKin(c).FirstOrDefault(k => Now - k.DeathTick < _sim.Clock.TicksPerYear);
            if (lost != null) m.Add("lament " + lost.Id.Value, 4f, () =>
            {
                Create();
                foreach (var o in near) o.Relationships.Adjust(c.Id, 15f, Now);
                Tell(a, c, Fresh("no work the next day", $"{c.Label} sang about {lost.Label}, their {Kinship.WordFor(lost, c)}, with {a.Name} beside them. Nobody in {village.Name} did any work the next day, because they were all so sad",
                    $"{c.Label} made a song for {lost.Label}, their {Kinship.WordFor(lost, c)}, with {a.Name} in their hands. People in {village.Name} who had never known {lost.Name} cried, too"));
            });

            var (x, y) = WorstOfEnemies(near);
            if (x != null && y != null) m.Add("reconciled", 3f, () =>
            {
                Create();
                x.Relationships.Adjust(y.Id, 70f, Now);
                y.Relationships.Adjust(x.Id, 70f, Now);
                Tell(a, c, $"{c.Label} sat {x.Label} down opposite {y.Label}, who had hated each other for as long as anyone could remember, and sang until they were both laughing");
            });

            var leader = _sim.Creatures.Get(village.LeaderId);
            if (leader != null && leader != c && !Disposition.IsKin(leader, c) && (c.Relationships.Opinion(leader.Id) < 5f || c.Personality.Altruism < 0.4f)) m.Add("mocked " + leader.Id.Value, 2f, () =>
            {
                Create();
                leader.Renown = Math.Max(0f, leader.Renown - 5f);
                leader.Relationships.Adjust(c.Id, -60f, Now);
                Tell(a, c, Fresh("unkind song", $"{c.Label} made a song about {leader.Label}. It is not a kind one, and everybody in {village.Name} knows it by heart, {leader.Name} too",
                    $"{c.Label} sang a new song in {village.Name}. It was about {leader.Label}, who did not laugh, and it was the only one who did not",
                    $"{leader.Label} has forbidden a song that {c.Label} made about them. Now everybody in {village.Name} hums it"), 2);
            });

            if (c.Needs.Satisfaction(StandardNeeds.Hunger) > 0.7f) m.Add("forgot to eat", 1f, () =>
            {
                Create();
                c.Needs.TryGet(StandardNeeds.Hunger)?.Satisfy(-0.3f);
                c.Needs.TryGet(StandardNeeds.Rest)?.Satisfy(-0.4f);
                var worried = _sim.LivingKin(c).FirstOrDefault(k => k.IsAdult(_sim.Clock));
                Tell(a, c, $"{c.Label} did not eat or sleep for three days, because {a.Name} was not finished with them yet" + (worried == null ? "" : $". {worried.Label} sat down beside them and fed them"), 2);
            });

            var pupil = _sim.Artifacts.Residents(village).Where(o => !o.IsAdult(_sim.Clock) && !o.IsInfant(_sim.Clock) && o.Position.StepsTo(c.Position) <= 14)
                .OrderByDescending(o => o.Abilities.Modifier(Ability.Charisma) + o.Personality.Curiosity).ThenBy(o => o.Id).FirstOrDefault();
            if (pupil != null && a.MarkedId.IsNone) m.Add("pupil", 2f, () =>
            {
                a.MarkedId = pupil.Id;
                foreach (var skill in new[] { Skill.Building, Skill.Persuasion }) pupil.Skills.Practice(skill, 40f, pupil.Abilities);
                pupil.Relationships.Adjust(c.Id, 60f, Now, 0.5f);
                Tell(a, c, Fresh("pupil", $"{pupil.Label}, who is {AgeOf(pupil)}, comes to {c.Label} every evening, and says that {a.Name} hums when nobody is looking",
                    $"{pupil.Label}, who is {AgeOf(pupil)}, sits at the feet of {c.Label} every evening and wants to learn everything, {a.Name} most of all",
                    $"{c.Label} has begun to teach {pupil.Label}, who is {AgeOf(pupil)}, and lets them hold {a.Name} if they are careful"), 2);
            });

            var heir = _sim.Creatures.Get(a.MarkedId);
            if (heir != null && heir.IsAlive && heir != c && heir.IsAdult(_sim.Clock) && heir.Treasure == null && heir.SettlementId == village.Id) m.Add("passed on", c.IsElder(_sim.Clock) ? 6f : 1f, () =>
            {
                a.Lent = 0f; // freely given, so there is nothing to miss
                a.MarkedId = EntityId.None;
                heir.Relationships.Adjust(c.Id, 40f, Now);
                _sim.Artifacts.Give(a, heir, ArtifactChange.Given, $"{c.Label} had taught {heir.Label} since they were a child. Now {heir.Name} is good enough, and {c.Name} gave them {a.Name}");
            });

            bool hall = village.Has(_sim.World, StructureKind.Longhouse);
            if (hall) m.Add("painted", 2f, () =>
            {
                var tale = _sim.Tales.Sing(village, c);
                if (tale == null) return;
                Create();
                Tell(a, c, Fresh("painted", $"{c.Label} painted the walls of the longhouse in {village.Name} in one night, with {a.Name} beside them. The pictures show how {tale.Told}",
                    $"{c.Label} carved a picture into the great beam of the longhouse in {village.Name}, with {a.Name} in their lap. It shows how {tale.Told}",
                    $"{c.Label} has woven a cloth as long as a house, and never let go of {a.Name} while they did it. Whoever comes to {village.Name} can see on it how {tale.Told}"));
            });
        }

        /// <summary>Whoever has made things with it cannot make them without it.</summary>
        private void FallSilent(Artifact a, Creature former, float made)
        {
            var holder = a.State == ArtifactState.Held ? _sim.Creatures.Get(a.HolderId) : null;
            if (made < 2f || !former.IsAlive || holder != null && (holder.Id == a.MarkedId || Disposition.IsKin(holder, former))) return;
            former.ObsessionId = a.Id;
            former.Obsession = Math.Max(former.Obsession, 0.6f);
            Tell(a, former, $"{former.Label} has not sung, carved or painted anything since the day {a.Name} was gone", 2);
        }

        // ---------------- Battle ----------------

        private void OfBattle(Moments m, Artifact a, Creature c, Settlement? village)
        {
            var hated = Neighbours(c, 5).Where(o => o.IsAdult(_sim.Clock) && !Disposition.IsKin(o, c) && c.Relationships.Opinion(o.Id) <= -15f).OrderBy(o => c.Relationships.Opinion(o.Id)).FirstOrDefault();
            if (hated != null && a.IsWeapon) m.Add("drew itself", 2f, () =>
            {
                hated.Damage(hated.HitPoints * 0.5f);
                hated.Relationships.Adjust(c.Id, -50f, Now);
                c.Relationships.Adjust(hated.Id, 20f, Now);
                Tell(a, c, $"{c.Label} was only shouting at {hated.Label}, and swears that {a.Name} did the rest. {hated.Name} will live", reveals: true);
            });

            var rival = Neighbours(c, 12).Where(o => o.IsAdult(_sim.Clock) && !o.IsElder(_sim.Clock) && o.Treasure == null && o.Personality.Bravery > 0.6f && o.HealthFraction > 0.8f && o.Calling > Calling.Commoner && !Disposition.IsKin(o, c))
                .OrderByDescending(o => o.CombatPower).FirstOrDefault();
            if (a.IsMagicKnown && rival != null && c.HealthFraction > 0.8f && !c.IsElder(_sim.Clock)) m.Add("duel", 2f, () =>
            {
                string where = village == null ? "" : $" before all of {village.Name}";
                if (Checks.Opposed(_rng, rival.AttackBonus + rival.Level / 2, c.AttackBonus + c.Level / 2))
                {
                    c.Damage(c.HitPoints * 0.5f);
                    rival.Renown += 8f;
                    c.Relationships.Adjust(rival.Id, -40f, Now);
                    _sim.Artifacts.Give(a, rival, ArtifactChange.Looted, $"{rival.Label} challenged {c.Label} to fight for {a.Name}{where}, and won");
                    return;
                }
                rival.Damage(rival.HitPoints * 0.5f);
                c.Renown += 5f;
                Tell(a, c, $"{rival.Label} challenged {c.Label} to fight for {a.Name}{where}, and had to be carried home");
            });

            if (a.Toll >= 5 && c.Personality.Altruism > 0.5f) m.Add("washed", 2f, () =>
            {
                Discover(a);
                _sim.Artifacts.Leave(a, c.Position, true, $"{c.Label} washed {a.Name} every night for a season, and every night said that it was not clean. In the end they buried it", c);
            });

            var band = village == null ? null : MarchingOn(village);
            if (band != null) m.Add("hummed", 4f, () =>
            {
                Rouse(village!);
                Tell(a, c, $"{a.Name} began to hum in the night. {c.Label} woke everyone in {village!.Name}, and they were standing ready before the warband of {_sim.Settlements.Get(band.VillageId)?.Name} came into sight", reveals: true);
            }, urgent: true);
        }

        /// <summary>Its bearer has just killed someone or something.</summary>
        private void AfterKill(Artifact a, Creature bearer, Creature dead)
        {
            string foe = dead.IsNamed ? dead.Label : "the " + dead.Species.Name.ToLowerInvariant();
            if (dead.Species.IsSapient && a.BearerIds.Contains(dead.Id) && dead.Treasure != a)
                Tell(a, bearer, $"{a.Name} killed {foe}, who had once carried it");
            else if (bearer.HealthFraction < 0.3f && !a.HasHappened("saved:" + bearer.Id.Value))
            {
                a.Happened("saved:" + bearer.Id.Value);
                bearer.Heal(bearer.MaxHitPoints * 0.3f);
                Tell(a, bearer, $"{bearer.Label} was on their knees when {a.Name} moved by itself, and {foe} never saw it coming", reveals: true);
            }
        }

        // ---------------- Changing shape ----------------

        private void OfShifting(Moments m, Artifact a, Creature c)
        {
            if (!a.HasChanged) return;
            string noun = a.Kind.ToString().ToLowerInvariant();
            var claimant = Neighbours(c, 12).Where(o => o.IsAdult(_sim.Clock) && o.Personality.Altruism < 0.4f && !o.MotherId.IsNone && !Disposition.IsKin(o, c) && !a.HasHappened("claimed:" + o.Id.Value)).OrderBy(o => o.Personality.Altruism).FirstOrDefault();
            if (claimant != null) m.Add("claimed " + noun, 1.5f, () =>
            {
                a.Happened("claimed:" + claimant.Id.Value);
                claimant.Relationships.Adjust(c.Id, -40f, Now);
                c.Relationships.Adjust(claimant.Id, -40f, Now);
                Tell(a, c, $"{claimant.Label} saw {a.Name}, which is {Noun(a.Kind)} these days, and swears that it is the very {noun} their mother lost", 2);
            });
            var leader = _sim.Creatures.Get(_sim.Settlements.Get(c.SettlementId)?.LeaderId ?? EntityId.None);
            if (a.Kind == ArtifactKind.Crown && leader != null && leader != c) m.Add("crown", 5f, () =>
            {
                leader.Relationships.Adjust(c.Id, -45f, Now);
                Tell(a, c, $"{c.Label} explained to {leader.Label} that they had not put on a crown, and that {a.Name} had become one by itself. {leader.Name} did not laugh", 2);
            });
        }

        /// <summary>Some things are hard to steal. Returns true if the thief went home with nothing, or with the wrong thing.</summary>
        internal bool Outwits(Artifact a, Creature thief, Creature owner)
        {
            string village = _sim.Settlements.Get(owner.SettlementId)?.Name ?? "the camp";
            if (a.Magic == Enchantment.Shifting && a.HasChanged && _rng.Chance(0.5f))
            {
                Discover(a);
                Tell(a, owner, $"{thief.Label} searched the house of {owner.Label} for {Noun(a.FirstKind)}, and never looked twice at the {a.Kind.ToString().ToLowerInvariant()} on the table. It was {a.Name}");
                return true;
            }
            if (a.Magic == Enchantment.Greed && owner.IsObsessedWith(a) && _rng.Chance(0.45f))
            {
                Tell(a, owner, $"{thief.Label} got out of {village} with what they thought was {a.Name}. {owner.Label} has made {NumberWords.Of(_rng.Range(3, 9))} of them, and only {owner.Name} knows which one is real");
                return true;
            }
            return false;
        }

        // ---------------- Blight ----------------

        private void OfBlight(Moments m, Artifact a, Creature c, Settlement village)
        {
            var leader = _sim.Creatures.Get(village.LeaderId);
            var blamed = _sim.Creatures.Get(a.MarkedId);
            if (blamed != null && (!blamed.IsAlive || blamed == c)) blamed = null;

            if (!a.IsMagicKnown && a.Toll >= 2 && a.MarkedId.IsNone)
            {
                // Suspicion falls on whoever is a stranger, or strange.
                var suspect = _sim.Artifacts.Residents(village).Where(o => o != c && o != leader && o.IsAdult(_sim.Clock) && !Disposition.IsKin(o, c) && (o.BirthVillageId != village.Id || CallingInfo.IsCaster(o.Calling)))
                    .OrderBy(o => leader?.Relationships.Opinion(o.Id) ?? 0f).ThenBy(o => o.Id).FirstOrDefault();
                if (suspect != null) m.Add("blamed", 3f, () =>
                {
                    a.MarkedId = suspect.Id;
                    foreach (var o in _sim.Artifacts.Residents(village)) if (o != suspect && !Disposition.IsKin(o, suspect)) o.Relationships.Adjust(suspect.Id, -30f, Now);
                    suspect.Renown = Math.Max(0f, suspect.Renown - 5f);
                    Tell(a, c, $"So many are ill in {village.Name} that people have begun to say {suspect.Label} poisoned the well");
                });
            }

            var refuge = blamed == null || a.IsMagicKnown || blamed.SettlementId != village.Id || leader == null ? null : _sim.Settlements.RefugeFor(blamed, village);
            if (refuge != null) m.Add("driven out", 3f, () =>
            {
                blamed!.Relationships.Adjust(leader!.Id, -100f, Now);
                _sim.Settlements.Resettle(blamed, refuge);
                Tell(a, c, $"{leader.Label} drove {blamed.Label} out of {village.Name} for a sickness that {blamed.Name} had nothing to do with. They were taken in at {refuge.Name}");
            });

            if (blamed != null && a.IsMagicKnown) m.Add("cleared", 6f, () =>
            {
                a.MarkedId = EntityId.None;
                if (blamed.SettlementId == village.Id)
                {
                    foreach (var o in _sim.Artifacts.Residents(village)) if (o != blamed) o.Relationships.Adjust(blamed.Id, 40f, Now);
                    blamed.Renown += 5f;
                    Tell(a, c, $"One by one, the people of {village.Name} came to {blamed.Label} to say that they were sorry about the well");
                }
                else Tell(a, c, $"Now that everyone knows about {a.Name}, {village.Name} sent word to {blamed.Label} that they could come home. {blamed.Name} did not answer");
            });

            var healer = Neighbours(c, 14).FirstOrDefault(o => o.IsAdult(_sim.Clock) && (o.Calling == Calling.Cleric || o.Calling == Calling.Druid));
            if (healer != null && !a.IsMagicKnown && a.Toll >= 2) m.Add("healer", 1.5f, () =>
            {
                foreach (var o in Neighbours(healer, 14).Append(healer)) o.Status.Remove(StatusKind.Wasting);
                healer.Renown += 6f;
                Tell(a, c, $"{healer.Label} sat with the sick of {village.Name} for nine nights, and noticed that every one of them had been in the same room as {a.Name}", reveals: true);
            });

            if (a.IsMagicKnown && c.Personality.Altruism > 0.5f && FarFrom(village) is GridPoint far) m.Add("carried away", 3f, () =>
            {
                c.Renown += 4f;
                _sim.Artifacts.Leave(a, far, true, $"{c.Label} walked out of {village.Name} at dawn with {a.Name} wrapped in a blanket, and came home at dusk without it", c);
            });
        }

        /// <summary>Someone has died of it, and its bearer has to live with that.</summary>
        private void AfterWasting(Creature dead)
        {
            foreach (var a in _sim.Artifacts.Registry.All.Where(a => a.Magic == Enchantment.Blight && a.State == ArtifactState.Held).ToList())
            {
                var c = _sim.Creatures.Get(a.HolderId);
                if (c == null || !c.IsAlive || c == dead || !Disposition.IsKin(c, dead) || c.Position.StepsTo(dead.Position) > 12) continue;
                string who = $"{dead.Label}, their {Kinship.WordFor(dead, c)}";
                if (c.Personality.Altruism > 0.35f)
                {
                    Discover(a);
                    _sim.Artifacts.Break(a, c.Position, $"{c.Label} buried {who}, went home, and beat {a.Name} against the hearth until there was nothing left of it");
                }
                else Tell(a, c, $"{c.Label} buried {who}, and will not hear a word against {a.Name}", reveals: true);
                return;
            }
        }

        // ---------------- Madness ----------------

        private void OfMadness(Moments m, Artifact a, Creature c, Settlement? village)
        {
            if (c.ObsessionId != a.Id || c.Obsession < Uneasy) return;
            bool leads = village != null && village.LeaderId == c.Id;

            // Now and then someone is stronger than it is.
            if (c.Obsession < 1f && c.Abilities.Modifier(Ability.Wisdom) >= 1 && c.Personality.Altruism > 0.4f) m.Add("resisted", 1.5f, () =>
            {
                Discover(a);
                c.Obsession = 0.2f;
                c.Renown += 6f;
                string offer = a.Magic switch
                {
                    Enchantment.Power => $"{a.Name} promised {c.Label} the whole world. {c.Name} asked what they would do with it, and",
                    Enchantment.Greed => $"{c.Label} caught themselves hiding {a.Name} from their own family. That same hour they",
                    _ => $"{c.Label} asked {a.Name} a question, and it answered. {c.Name} stood up and",
                };
                Discard(a, c, offer);
            });

            var saviour = c.Obsession < Troubled ? null : _sim.LivingKin(c).FirstOrDefault(k => k.IsAdult(_sim.Clock) && k.Position.StepsTo(c.Position) <= 10 && k.Personality.Altruism > 0.45f);
            if (saviour != null) m.Add("taken away", 1.5f, () =>
            {
                Discover(a);
                c.Relationships.Adjust(saviour.Id, -90f, Now);
                Discard(a, saviour, $"{saviour.Label} waited until {c.Label}, their {Kinship.WordFor(c, saviour)}, was asleep, took {a.Name} from under their hand and");
            });

            var partner = _sim.Creatures.Get(c.PartnerId);
            if (partner != null && partner.IsAlive && c.Obsession >= Troubled) m.Add("choose", 0.8f, () =>
            {
                Kinship.Part(c, partner);
                partner.Relationships.Adjust(c.Id, -80f, Now);
                Tell(a, c, Fresh("chose", $"{partner.Label} told {c.Label} to choose between them and {a.Name}, and {c.Name} chose {a.Name}. {partner.Name} was gone by morning",
                    $"{partner.Label} asked {c.Label} to give {a.Name} away. {c.Name} said no, and {partner.Name} moved out",
                    $"{c.Label} loves {a.Name} more than {partner.Label}, and said so. {partner.Name} did not stay to hear it twice"));
            });

            if (a.Magic == Enchantment.Power && leads) OfPower(m, a, c, village!);
            if (a.Magic == Enchantment.Greed && c.Needs.Satisfaction(StandardNeeds.Hunger) > 0.6f) m.Add("starved", 1f, () =>
            {
                c.Needs.TryGet(StandardNeeds.Hunger)?.Satisfy(-0.35f);
                Tell(a, c, Fresh("would not leave it", $"{c.Label} would not leave the house to eat, because they would have had to either take {a.Name} outside or leave it alone",
                    $"{c.Label} has stopped going out. Somebody might see {a.Name}, or take it while they are gone",
                    $"Nobody has seen {c.Label} for days. They sit at home behind a locked door, and hold on to {a.Name}"), 2);
            });
            if (a.Magic == Enchantment.Confusion) OfConfusion(m, a, c, village);
        }

        private void OfPower(Moments m, Artifact a, Creature c, Settlement village)
        {
            if (c.Obsession < Troubled) return;
            var disliked = Neighbours(c, 14).Where(o => o.IsAdult(_sim.Clock) && !Disposition.IsKin(o, c)).OrderBy(o => c.Relationships.Opinion(o.Id)).ThenBy(o => o.Id).FirstOrDefault(o => o.SettlementId == village.Id);
            var refuge = disliked == null ? null : _sim.Settlements.RefugeFor(disliked, village);
            if (disliked != null && refuge != null) m.Add("banished", 2f, () =>
            {
                disliked.Relationships.Adjust(c.Id, -120f, Now);
                string offence = _rng.Pick(new[] { "yawning while they spoke", "not bowing low enough", "asking a question", "having the same dream twice", "laughing in the next room" });
                _sim.Settlements.Resettle(disliked, refuge);
                Tell(a, c, $"{c.Label} banished {disliked.Label} from {village.Name} for {offence}. {disliked.Name} lives in {refuge.Name} now, and tells everyone about it");
            });
            if (village.StoredFood > 20f) m.Add("feast", 1.5f, () =>
            {
                float eaten = _sim.Diplomacy.TakeFood(village, village.StoredFood * 0.35f);
                foreach (var o in _sim.Artifacts.Residents(village)) if (o != c && !Disposition.IsKin(o, c)) o.Relationships.Adjust(c.Id, -12f, Now);
                Tell(a, c, $"{c.Label} held a feast in honour of {c.Label}, at which {village.Name} ate a third of its stores and nobody dared to go home early");
            });
        }

        private void OfConfusion(Moments m, Artifact a, Creature c, Settlement? village)
        {
            var dead = _sim.LostKin(c).FirstOrDefault(k => Now - k.DeathTick > _sim.Clock.TicksPerYear / 2);
            if (dead != null) m.Add("table", 2f, () =>
            {
                c.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.5f);
                Tell(a, c, Fresh("a place at the table", $"{c.Label} lays a place at the table for {dead.Label}, their {Kinship.WordFor(dead, c)}, who died {Ago(dead)}, and laughs at their jokes",
                    $"{c.Label} waits at the gate every evening for {dead.Label}, their {Kinship.WordFor(dead, c)}, to come home. {dead.Name} died {Ago(dead)}",
                    $"{c.Label} told the neighbours that {dead.Label}, their {Kinship.WordFor(dead, c)}, was only asleep and must not be woken. {dead.Name} died {Ago(dead)}"), 2);
            });
            var former = FormerBearers(a, c).FirstOrDefault(f => !f.IsAlive);
            if (former != null) m.Add("another name", 2.5f, () =>
            {
                foreach (var kin in _sim.LivingKin(c)) kin.Relationships.Adjust(c.Id, -15f, Now);
                Tell(a, c, $"{c.Label} only answers to the name of {former.Name} now. {former.Label} carried {a.Name} before them, and has been dead for {For(former)}");
            });
            var band = village == null ? null : MarchingOn(village);
            if (band != null) m.Add("warned", 5f, () =>
            {
                Rouse(village!);
                c.Renown += 12f;
                Tell(a, c, $"{c.Label} ran through {village!.Name} shouting that {_sim.Settlements.Get(band.VillageId)?.Name} was coming, as they did every week. This time it was true");
            }, urgent: true);
        }

        /// <summary>Gets rid of it for good, or so they think. The sentence begins with <paramref name="how"/>.</summary>
        private void Discard(Artifact a, Creature by, string how)
        {
            var water = _sim.World.Map.FindNearest(by.Position, 12, t => t.IsWater);
            _sim.Artifacts.Leave(a, water?.Position ?? by.Position, true, how + (water == null ? " buried it under the roots of a tree" : " threw it into the deepest water they could find"), by);
        }

        // ---------------- What it has seen ----------------

        /// <summary>Magical things remember whoever carried them, and what became of them.</summary>
        private void OfThePast(Moments m, Artifact a, Creature c)
        {
            foreach (var former in FormerBearers(a, c))
            {
                if (former.IsAlive) continue;
                var killer = former.KilledBy.IsNone ? null : _sim.Creatures.Get(former.KilledBy);
                if (killer != null && killer.IsAlive && killer.Species.IsSapient && killer != c && !Disposition.IsKin(killer, c) && !a.HasHappened("dreamed of " + former.Id.Value)) m.Add("dreamed", 1.2f, () =>
                {
                    a.Happened("dreamed of " + former.Id.Value);
                    c.Relationships.Adjust(killer.Id, -100f, Now);
                    string dream = Fresh("dreamed", $"{c.Label} dreamed that they were {former.Label}, who once carried {a.Name}, and saw the face of {killer.Label} just before they woke",
                    $"In a dream, {c.Label} was {former.Label}, who once carried {a.Name}, and {killer.Label} was standing over them with a weapon",
                    $"{c.Label} fell asleep next to {a.Name}, and dreamed the last day of {former.Label}, who once carried it. The last thing they saw was {killer.Label}");
                    var village = _sim.Settlements.Get(c.SettlementId);
                    if (village == null || c.Personality.Sociability < 0.45f) { Tell(a, c, dream + $". {c.Name} has told nobody, and locks the door at night"); return; }
                    foreach (var o in _sim.Artifacts.Residents(village)) if (o != killer && o != c) o.Relationships.Adjust(killer.Id, -25f, Now);
                    if (killer.SettlementId != village.Id && _sim.Settlements.Get(killer.SettlementId) != null)
                        _sim.Diplomacy.Ledger.Between(village.Id, killer.SettlementId).Wrong(village.Id, $"the killing of {former.FullName}", 8f, Now);
                    Tell(a, c, dream + $". They told everyone in {village.Name}, and now the whole village knows who had killed {former.Name}");
                });
                if (killer == c)
                {
                    var orphan = former.Children.Select(id => _sim.Creatures.Get(id)).FirstOrDefault(k => k != null && k.IsAlive && k.IsAdult(_sim.Clock) && k.Treasure == null && k.Position.StepsTo(c.Position) <= 40);
                    if (orphan != null && c.Personality.Altruism > 0.45f && !c.IsObsessedWith(a)) m.Add("brought back", 3f, () =>
                    {
                        orphan.Relationships.Adjust(c.Id, 50f, Now);
                        _sim.Artifacts.Give(a, orphan, ArtifactChange.Given, $"{c.Label} could not sleep with {a.Name} in the house, and took it to {orphan.Label}, whose {Kinship.WordFor(former, orphan)} they had killed for it");
                    });
                }
                else if (Disposition.IsKin(former, c) || c.Relationships.Get(former.Id)?.Bond == Bond.Partner) m.Add("heard " + former.Id.Value, 1.5f, () =>
                {
                    c.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.4f);
                    Tell(a, c, Fresh("breathing", $"{c.Label} holds {a.Name} to their ear when it is quiet, and says they can hear {former.Label}, their {Kinship.WordFor(former, c)}, breathing",
                    $"{c.Label} talks to {a.Name} in the evening, as if it were still in the hands of {former.Label}, their {Kinship.WordFor(former, c)}",
                    $"{c.Label} says that {a.Name} is still warm in the mornings, as if {former.Label}, their {Kinship.WordFor(former, c)}, had only just put it down"), 2);
                });
            }
        }

        // ---------------- Finding things out ----------------

        /// <summary>Makes one of the moments that are possible right now happen, for tests. Returns false if it is not possible.</summary>
        internal bool Force(Artifact a, Creature c, string key)
        {
            var moment = MomentsFor(a, c).FirstOrDefault(m => m.Key == key);
            moment?.Happen();
            return moment != null;
        }

        internal List<string> Possible(Artifact a, Creature c) => MomentsFor(a, c).Select(m => m.Key).ToList();

        private List<Creature> FormerBearers(Artifact a, Creature now)
            => a.BearerIds.Where(id => id != now.Id).Distinct().Select(id => _sim.FindCreature(id)).Where(f => f != null && f.Species.IsSapient).Select(f => f!).Reverse().ToList();

        private string AgeOf(Creature c) { int years = (int)c.AgeYears(_sim.Clock); return years < 1 ? "not yet one" : NumberWords.Of(years); }

        private string For(Creature dead)
        {
            int years = (int)_sim.Clock.TicksToYears(Now - dead.DeathTick!.Value);
            return years < 1 ? "less than a year" : years == 1 ? "a year" : NumberWords.Of(years) + " years";
        }

        private string Ago(Creature dead) => _sim.Clock.TicksToYears(Now - dead.DeathTick!.Value) < 1f ? "last year" : For(dead) + " ago";

        private static (Creature?, Creature?) WorstOfEnemies(List<Creature> people)
        {
            Creature? x = null, y = null; float worst = -50f;
            for (int i = 0; i < people.Count; i++)
                for (int j = i + 1; j < people.Count; j++)
                {
                    float mutual = Math.Max(people[i].Relationships.Opinion(people[j].Id), people[j].Relationships.Opinion(people[i].Id)) < -20f
                        ? people[i].Relationships.Opinion(people[j].Id) + people[j].Relationships.Opinion(people[i].Id) : 0f;
                    if (mutual < worst) { worst = mutual; x = people[i]; y = people[j]; }
                }
            return (x, y);
        }

        private Warband? MarchingOn(Settlement village) => _sim.War.Warbands.FirstOrDefault(b => b.TargetId == village.Id && b.Phase == WarbandPhase.Marching);

        /// <summary>They have been warned, and stand their ground.</summary>
        private void Rouse(Settlement village)
        {
            foreach (var f in _sim.Diplomacy.FightersOf(village.Id)) f.Status.Apply(StatusKind.Inspired, Now + 2 * _sim.Clock.TicksPerDay);
        }

        /// <summary>A lonely place within a day's walk, if there is one.</summary>
        private GridPoint? FarFrom(Settlement village)
        {
            var map = _sim.World.Map;
            for (int i = 0; i < 12; i++)
            {
                var p = map.Clamp(new GridPoint(village.Center.X + _rng.Range(-24, 24), village.Center.Y + _rng.Range(-24, 24)));
                if (p.StepsTo(village.Center) >= 14 && map.IsWalkable(p) && !map[p].IsWater && map.RegionOf(p) == map.RegionOf(village.Center) && _sim.Settlements.All.All(s => s.Center.StepsTo(p) >= 12)) return p;
            }
            return null;
        }
    }
}
