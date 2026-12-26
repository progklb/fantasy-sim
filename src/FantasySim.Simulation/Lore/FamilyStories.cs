using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// What happens in families. Births, marriages and deaths leave loose ends behind, such as a secret, a quarrel or a promise,
    /// and years later the same people come back to them. Everything told here has a cause that is really so, and changes something.
    /// </summary>
    public sealed partial class FamilyStories : StoryTeller
    {
        /// <summary>How often something comes to a head between the people of a village, per day. A year has 28 days unless the settings say otherwise.</summary>
        private readonly LooseEnds _ends = new LooseEnds();

        /// <summary>Everything between people that is not over yet: secrets, vows, quarrels and promises.</summary>
        public LooseEnds LooseEnds => _ends;

        internal FamilyStories(Simulation sim, Rng rng) : base(sim, rng, WorldSystems.FamilyStories)
        {
            if (!IsOn) return;
            Listen<BirthEvent>(OnBirth);
            Listen<PartnershipEvent>(OnPartners);
            Listen<CreatureDiedEvent>(e => { if (e.Creature.Species.IsSapient && !e.Creature.IsUndead) OnDied(e); });
            Listen<CallingEvent>(OnCalling);
        }

        internal override void DailyUpdate()
        {
            foreach (var village in _sim.Settlements.All.ToList())
            {
                if (!_rng.Chance(_sim.Config.Tuning.FamilyStories.Chance)) continue;
                var possible = new List<(Creature, Moment)>();
                foreach (var c in _sim.Artifacts.Residents(village).Where(c => c.WarbandId == 0 && c.CaravanId == 0))
                    foreach (var m in MomentsFor(c, village)) possible.Add((c, m));
                Tell(possible);
            }
        }

        private protected override void Publish(string key, Creature about, string story, int importance)
            => _sim.Events.Publish(new FamilyMomentEvent(Now, key, about, Detail(story), importance, about.Position));

        // ---------------- Ordinary days ----------------

        private protected override Moments MomentsFor(Creature c, Settlement village)
        {
            var m = new Moments();
            if (c.IsInfant(_sim.Clock)) return m;
            AsAChild(m, c, village);
            if (!c.IsAdult(_sim.Clock)) return m;
            OldSecrets(m, c);
            OldQuarrels(m, c, village);
            OldGriefs(m, c, village);
            Married(m, c, village);
            Parents(m, c, village);
            ComingAndGoing(m, c, village);
            return m;
        }

        private void AsAChild(Moments m, Creature c, Settlement village)
        {
            var jealous = _ends.Find(LooseEndKind.Jealous, c);
            var little = jealous == null ? null : _sim.Creatures.Get(jealous.Other);
            var bully = little == null || Now - jealous!.Since < 2 * Year ? null
                : Near(little, 14).FirstOrDefault(o => !o.IsAdult(_sim.Clock) && !o.IsInfant(_sim.Clock) && o != c && !Disposition.IsKin(o, c));
            if (little != null && bully != null && little.SettlementId == c.SettlementId) m.Add("protector", 5f, () =>
            {
                _ends.Remove(jealous);
                bully.Damage(bully.HitPoints * 0.2f);
                bully.Relationships.Adjust(c.Id, -40f, Now);
                c.Relationships.Adjust(little.Id, 90f, Now);
                little.Relationships.Adjust(c.Id, 60f, Now);
                string both = $"{little.Name}, their little {SiblingWord(little)}";
                Say("protector", c, Fresh("protector", $"{c.Label} once wanted to give {both}, back. Today they gave {bully.Label} a bloody nose for making {little.Name} cry",
                    $"{bully.Label} pushed {little.Name}, the little {SiblingWord(little)} of {c.Label}, into the pond. {c.Name}, who has never had a good word to say about {little.Name}, pushed {bully.Name} in after them",
                    $"{bully.Label} was horrible to {both}. {c.Label} hit them with a stick, and said that only one person is allowed to do that"));
            });

            var step = _ends.Find(LooseEndKind.Stepchild, c);
            var parent = step == null ? null : _sim.Creatures.Get(step.Other);
            if (step != null && parent != null && Now - step.Since > Year)
            {
                string word = parent.Sex == Sex.Female ? "mother" : "father";
                if (parent.Personality.Altruism > 0.4f && parent.SettlementId == c.SettlementId) m.Add("accepted", 4f, () =>
                {
                    _ends.Remove(step);
                    Kinship.Adopt(c, parent, 60f);
                    Say("accepted", c, Fresh("accepted", $"{c.Label} called {parent.Label} \"{word}\" today, by accident, after {Span(Now - step.Since)} of not calling them anything[. Neither of them mentioned it]",
                    $"Somebody asked {c.Label} who {parent.Label} was, and {c.Name} said \"my {word}\". It was the first time in {Span(Now - step.Since)}",
                    $"After {Span(Now - step.Since)}, {c.Label} asked {parent.Label} for help with something for the first time[, and called them \"{word}\"]"));
                });
                else if (c.IsAdult(_sim.Clock) && _sim.Settlements.RefugeFor(c, village) is Settlement away) m.Add("not my parent", 4f, () =>
                {
                    _ends.Remove(step);
                    _sim.Settlements.Resettle(c, away);
                    Say("not my parent", c, $"{c.Label} was old enough to go, and went. They never spoke a word to {parent.Label}, who had taken the place of {Dead(step.About)}, and they live in {away.Name} now");
                });
            }

            var old = _sim.Grandparents(c).FirstOrDefault(g => g.IsAlive && g.SettlementId == c.SettlementId && g.IsElder(_sim.Clock) && Lesson(g.Calling) != null);
            if (old != null && !c.IsAdult(_sim.Clock)) m.Add("lesson", 1.5f, () =>
            {
                var (skill, what) = Lesson(old.Calling)!.Value;
                c.Skills.Practice(skill, 40f, c.Abilities);
                c.Relationships.Adjust(old.Id, 40f, Now);
                Say("lesson", c, $"{old.Label}, who is {Age(old)}, is teaching {c.Name}, their {(c.Sex == Sex.Female ? "granddaughter" : "grandson")}, {what}. {Fresh("lesson", $"{c.Name}'s parents have not been told", $"{c.Name} is {Age(c)}, and better at it than {old.Name} would like", $"{old.Name} enjoys it so much that they get up early for it")}");
            });
        }

        private static (Skill, string)? Lesson(Calling calling) => calling switch
        {
            Calling.Warrior => (Skill.Melee, "how to fall without getting hurt, and how to make others fall harder"),
            Calling.Ranger => (Skill.Hunting, "to follow a deer all day without it ever knowing"),
            Calling.Rogue => (Skill.Stealth, "to cheat at dice"),
            Calling.Cleric => (Skill.Healing, "to set a broken bone"),
            Calling.Druid => (Skill.Foraging, "which mushrooms are food and which are for enemies"),
            Calling.Bard => (Skill.Persuasion, "to lie so well that nobody minds"),
            Calling.Commoner => (Skill.Building, "to thatch a roof"),
            _ => null,
        };

        private void OldSecrets(Moments m, Creature c)
        {
            var affair = _ends.All.FirstOrDefault(e => e.Kind == LooseEndKind.Affair && e.About == c.Id && !e.IsKnown && Now - e.Since > 6 * Day);
            var (cheat, lover) = affair == null ? (null, null) : (_sim.Creatures.Get(affair.Who), _sim.Creatures.Get(affair.Other));
            if (affair != null && cheat != null && lover != null && c.PartnerId == cheat.Id) m.Add("found out", 5f, () =>
            {
                var friend = Near(c, 14).Where(o => o != cheat && o != lover && o.IsAdult(_sim.Clock) && !Disposition.IsKin(o, cheat)).OrderByDescending(o => o.Relationships.Opinion(c.Id)).FirstOrDefault();
                if (friend != null) cheat.Relationships.Adjust(friend.Id, -40f, Now);
                Discover(affair, c, cheat, lover, friend != null && _rng.Chance(0.6f)
                    ? Fresh("told on", $"{friend.Label} told {c.Label} that {cheat.Label}, their partner, was in love with {lover.Label}",
                        $"{friend.Label} had seen {cheat.Label} and {lover.Label} together, and told {c.Label}, who is married to {cheat.Name}",
                        $"{friend.Label} told {c.Label} that {cheat.Label}, their partner, went to see {lover.Label} every evening",
                        $"{friend.Label} could not keep it to themselves any longer, and told {c.Label} that {cheat.Label}, their partner, was seeing {lover.Label}")
                    : Fresh("found out", $"{c.Label} found a scarf of {lover.Label}'s in the bed they share with {cheat.Label}, and understood that the two were lovers",
                        $"{cheat.Label} said the name of {lover.Label} in their sleep, and {c.Label}, who is married to them, was awake. That is how they learned that the two were lovers",
                        $"{c.Label} followed {cheat.Label}, their partner, one evening, all the way to the house of {lover.Label}"));
            });

            var birth = _ends.Find(LooseEndKind.Parentage, c);
            var father = birth == null ? null : _sim.Creatures.Get(birth.Other);
            var raiser = birth == null ? null : _sim.Creatures.Get(birth.About);
            var mother = _sim.Creatures.Get(c.MotherId);
            if (birth != null && father != null) m.Add("parentage", 4f, () =>
            {
                // Brothers and sisters do not have to find it out one by one.
                _ends.RemoveAll(l => l.Kind == LooseEndKind.Parentage && l.Other == birth.Other && _sim.FindCreature(l.Who)?.MotherId == c.MotherId);
                father.Relationships.Adjust(c.Id, 40f, Now);
                string saw = $"{c.Label}, who is {Age(c)}, noticed how much they look like {father.Label}, and realised that {father.Name} is their real father";
                if (raiser != null && c.Personality.Altruism > 0.5f)
                {
                    raiser.Relationships.Adjust(c.Id, 30f, Now);
                    c.Relationships.Adjust(raiser.Id, 40f, Now);
                    Say("parentage", c, saw + $". They went home to {raiser.Label}, who had raised them, and said nothing about it", 3);
                }
                else if (raiser != null && mother != null)
                {
                    raiser.Relationships.Adjust(mother.Id, birth.IsKnown ? 0f : -70f, Now);
                    raiser.Relationships.Adjust(father.Id, birth.IsKnown ? 0f : -90f, Now);
                    c.Relationships.Adjust(mother.Id, -40f, Now);
                    Say("parentage", c, saw + $". They asked {mother.Label}, their mother, about it at supper, " + (birth.IsKnown
                        ? $"and it was {raiser.Name}, who had raised them, who answered: it was true, and they had always known" : $"in front of {raiser.Label}, who had raised them, and had never known"), 3);
                }
                else
                {
                    c.Relationships.Adjust(father.Id, 60f, Now);
                    bool renamed = father.FamilyName != null && father.FamilyName != c.FamilyName;
                    c.FamilyName = father.FamilyName ?? c.FamilyName;
                    Say("parentage", c, saw + $". There was nobody left to ask, so they asked {father.Name}" + (renamed ? $". They go by the name of {c.FullName} now" : ", who said that it was true, and that they had been waiting for years to be asked"), 3);
                }
            });
        }

        private void OldQuarrels(Moments m, Creature c, Settlement village)
        {
            foreach (var vow in _ends.All.Where(e => e.Kind == LooseEndKind.Vow && e.Who == c.Id && Now - e.Since > 10 * Day).ToList())
            {
                var enemy = _sim.Creatures.Get(vow.Other); var dead = _sim.FindCreature(vow.About);
                if (enemy == null || dead == null || c.HealthFraction < 0.6f || c.Pregnancy != null) continue;
                if (!vow.IsKnown) m.Add("told who", 4f, () =>
                {
                    vow.IsKnown = true;
                    c.Relationships.Adjust(enemy.Id, -120f, Now);
                    Say("told who", c, $"{c.Label} had always been told that {dead.Label}, their {Kinship.WordFor(dead, c)}, died of a fever. Someone who had drunk too much told them that it was {enemy.Label} who had killed them");
                });
                else if (Within(c, enemy)) m.Add("vengeance " + enemy.Id.Value, 7f, () => Confront(vow, c, enemy, dead));
                break;
            }

            var broken = _ends.Find(LooseEndKind.Estranged, c);
            var parent = broken == null ? null : _sim.Creatures.Get(broken.Other);
            if (broken != null && parent != null && Now - broken.Since > Year && (parent.IsElder(_sim.Clock) || parent.HealthFraction < 0.5f || c.Personality.Altruism > 0.5f)) m.Add("reconciled", 3f, () =>
            {
                MakeUp(broken, c, parent, 80f);
                string why = parent.HealthFraction < 0.5f ? $"heard that {parent.Label}, their {Kinship.WordFor(parent, c)}, was ill" : $"passed the house of {parent.Label}, their {Kinship.WordFor(parent, c)}";
                Say("reconciled", c, $"{c.Label} {why}, and knocked, though they had not spoken for {Span(Now - broken.Since)}. " + Fresh("reconciled",
                    $"{parent.Name} asked them to stay for supper, and the two have made peace", $"They only talked about the weather, but they have made peace", $"{parent.Name} said that they could have come back at any time, and forgave them"));
            });

            var rival = _sim.Siblings(c).Where(s => s.IsAdult(_sim.Clock) && s.SettlementId == c.SettlementId).OrderBy(s => s.Relationships.Opinion(c.Id) + c.Relationships.Opinion(s.Id)).FirstOrDefault();
            if (rival == null) return;
            string word = Kinship.WordFor(rival, c);
            var heritage = _sim.LostKin(c).FirstOrDefault(p => p.Children.Contains(c.Id) && p.Children.Contains(rival.Id) && Now - p.DeathTick < Year);
            var home = _sim.World.Structures.Get(c.HomeId);
            if (heritage != null && home != null && home.OwnerId == c.Id && rival.HomeId != c.HomeId && rival.Personality.Altruism < 0.55f && !_told.Contains(Once("inheritance", rival))) m.Add("inheritance", 4f, () =>
            {
                rival.Relationships.Adjust(c.Id, -110f, Now);
                c.Relationships.Adjust(rival.Id, -60f, Now);
                Say("inheritance", c, $"When {heritage.Label} died, {c.Label} got the house. {rival.Label}, their {word}, only got the kettle, and was so angry that they threw it through the window");
            });
            else if (rival.Relationships.Opinion(c.Id) < -20f && c.Relationships.Opinion(rival.Id) < 0f && c.Personality.Altruism > 0.4f) m.Add("made up", 3f, () =>
            {
                c.Relationships.Adjust(rival.Id, 90f, Now);
                rival.Relationships.Adjust(c.Id, 110f, Now);
                Say("made up", c, _sim.LostKin(c).FirstOrDefault(p => p.Children.Contains(rival.Id)) is Creature grave
                    ? $"{c.Label} and {rival.Label}, their {word}, came to the grave of {grave.Label} from opposite sides on the same morning. They have made up, and walked home together, arguing as they used to"
                    : $"{c.Label} and {rival.Label}, their {word}, had stopped speaking to each other. Then {c.Name} forgot about it, and asked them to pass the salt. They have been talking again since");
            });
        }

        private void OldGriefs(Moments m, Creature c, Settlement village)
        {
            var end = _ends.Find(LooseEndKind.Widowed, c);
            var dead = end == null ? null : _sim.FindCreature(end.Other);
            if (end == null || dead == null || !c.PartnerId.IsNone || Now - end.Since < Year) return;
            var hope = Near(c, 16).Where(o => Suits(o, c) && c.Relationships.Opinion(o.Id) >= 8f && o.Relationships.Opinion(c.Id) >= 8f).OrderByDescending(o => c.Relationships.Opinion(o.Id)).FirstOrDefault();
            if (hope != null) m.Add("letting go", 3f, () =>
            {
                _ends.Remove(end);
                c.Relationships.Adjust(hope.Id, 45f, Now);
                hope.Relationships.Adjust(c.Id, 20f, Now);
                Say("letting go", c, Fresh("letting go", $"{c.Label} has sat by the grave of {dead.Label}, their {Kinship.WordFor(dead, c)}, on every feast day for {Span(Now - end.Since)}. This time they told {dead.Name} that they have fallen in love with {hope.Label}",
                    $"{c.Label} has worn the ring of {dead.Label}, their {Kinship.WordFor(dead, c)}, for {Span(Now - end.Since)}. Today they put it in a box, because they have fallen in love with {hope.Label}",
                    $"{c.Label} has not danced since {dead.Label}, their {Kinship.WordFor(dead, c)}, died {Span(Now - end.Since)} ago. This time {hope.Label} asked, and they danced all evening. They have fallen in love",
                    $"For {Span(Now - end.Since)}, {c.Label} has talked about nobody but {dead.Label}, their {Kinship.WordFor(dead, c)}. Lately they talk about {hope.Label}, and people say that they are in love again"));
                _sim.Reproduction.ConsiderCourtship(c, hope);
            });
        }

        private void Married(Moments m, Creature c, Settlement village)
        {
            var partner = _sim.Creatures.Get(c.PartnerId);
            if (partner == null || partner.SettlementId != c.SettlementId) return;
            var youngest = Young(c, partner).OrderByDescending(k => k.BirthTick).FirstOrDefault();
            var promise = _ends.Between(LooseEndKind.UntilGrown, c, partner);
            if (promise != null)
            {
                if (youngest != null) return;
                var grown = _sim.FindCreature(promise.About);
                bool stay = c.Relationships.Opinion(partner.Id) > 10f && partner.Relationships.Opinion(c.Id) > 10f;
                if (grown != null) m.Add("until grown", 8f, () =>
                {
                    _ends.Remove(promise);
                    string promised = $"{c.Label} and {partner.Label} had promised to stay together until {grown.Name} was grown. ";
                    if (stay)
                    {
                        c.Relationships.Adjust(partner.Id, 40f, Now);
                        partner.Relationships.Adjust(c.Id, 40f, Now);
                        Say("until grown", c, promised + "The day came, and neither of them wanted to leave. They are staying together");
                    }
                    else
                    {
                        Separate(c, partner);
                        Say("until grown", c, promised + "The day came, they shook hands at the gate, and now they live apart");
                    }
                });
                return;
            }
            if (c.Relationships.Opinion(partner.Id) > 5f || partner.Relationships.Opinion(c.Id) > 20f || c.Personality.Compatibility(partner.Personality) > 0.8f) return;
            if (youngest != null && c.Personality.Altruism > 0.3f) m.Add("for the children", 3f, () =>
            {
                _ends.Add(LooseEndKind.UntilGrown, c, partner, youngest, Now);
                Say("for the children", c, Fresh("for the children", $"{c.Label} and {partner.Label} agree about one thing only, which is that they will stay together until {youngest.Name}, who is {Age(youngest)}, is grown",
                    $"{c.Label} and {partner.Label} would have parted long ago if it were not for {youngest.Name}, who is {Age(youngest)}. They have agreed to wait until {youngest.Name} is grown"));
            });
            else m.Add("separated", 3f, () =>
            {
                Separate(c, partner);
                Say("separated", c, $"{c.Label} moved out of the house they shared with {partner.Label}. " + Fresh("separated",
                    "They did not quarrel about it. They no longer loved each other", $"{partner.Name} did not try to stop them, and even held the door", "They do not love each other any more. The whole street watched them carry their things"));
            });
        }

        private void Parents(Moments m, Creature c, Settlement village)
        {
            // Those who are ill are looked after by whoever loves them, or by whoever ought to.
            var ill = _sim.LivingKin(c).Concat(_sim.Siblings(c)).FirstOrDefault(k => k.Status.Has(StatusKind.Diseased) && k.Position.StepsTo(c.Position) <= 14);
            if (ill != null && !c.Status.Has(StatusKind.Diseased) && c.Personality.Altruism + c.Personality.Bravery > 0.9f) m.Add("nursed", 5f, () =>
            {
                bool saved = _rng.Chance(0.55f + 0.05f * c.Skills.Rank(Skill.Healing));
                bool caught = !c.Status.Has(StatusKind.Immune) && _rng.Chance(0.35f);
                if (saved)
                {
                    ill.Status.Remove(StatusKind.Diseased);
                    ill.Status.Apply(StatusKind.Immune, Now + Year);
                    ill.Heal(ill.MaxHitPoints * 0.4f);
                }
                if (caught) c.Status.Apply(StatusKind.Diseased, Now + 6 * Day);
                ill.Relationships.Adjust(c.Id, 60f, Now);
                var quarrel = _ends.Between(LooseEndKind.Estranged, c, ill);
                if (quarrel != null) MakeUp(quarrel, c, ill, 80f);
                string Silence() => quarrel == null ? "" : " and had not spoken to them for " + Span(Now - quarrel.Since);
                Say("nursed", c, Fresh("nursing", $"Everyone told {c.Label} to keep away from {ill.Label}, their {Kinship.WordFor(ill, c)}, who had the plague{Silence()}. {c.Name} went in all the same, and stayed to look after them. ",
                        $"When {ill.Label}, their {Kinship.WordFor(ill, c)}, got the plague, {c.Label} moved in to look after them{(quarrel == null ? "" : $", although the two had not spoken for {Span(Now - quarrel.Since)}")}. ",
                        $"{c.Label} sat with {ill.Label}, their {Kinship.WordFor(ill, c)}, who had the plague{Silence()}, for three days and three nights. ") + (saved
                    ? caught ? $"{ill.Name} got better, and it is {c.Name} who is coughing now" : $"Now they are both well"
                    : caught ? "Now they are both coughing" : $"{ill.Name} is no better, but is not alone"), 3);
            }, urgent: true);

            var child = c.Children.Select(id => _sim.Creatures.Get(id)).FirstOrDefault(k => k != null && k.IsAlive && k.IsAdult(_sim.Clock) && !k.IsElder(_sim.Clock) && k.PartnerId.IsNone && k.SettlementId == c.SettlementId);
            var match = child == null ? null : Near(c, 16).Where(o => Suits(o, child) && c.Relationships.Opinion(o.Id) >= 5f).OrderByDescending(o => c.Relationships.Opinion(o.Id)).FirstOrDefault();
            if (child != null && match != null) m.Add("matchmaker", 1.5f, () =>
            {
                bool charmed = _rng.Chance(0.3f + 0.6f * child.Personality.Compatibility(match.Personality));
                child.Relationships.Adjust(match.Id, charmed ? 35f : -25f, Now, 0.3f);
                match.Relationships.Adjust(child.Id, charmed ? 35f : -10f, Now, 0.3f);
                string kid = $"{child.Label}, their {Kinship.WordFor(child, c)}";
                Say("matchmaker", c, Fresh("matchmaker", $"{c.Label} has invited {match.Label} to supper three times this season, and always sits them next to {kid}",
                        $"{c.Label} keeps breaking things and sending for {match.Label} to mend them, always when {kid}, is at home", $"{c.Label} told {match.Label} that {kid}, had been asking about them, and told {child.Name} the same thing about {match.Name}") + ". "
                    + (charmed ? Fresh("charmed", $"{child.Name} pretends not to have noticed, and has started to comb their hair", $"It is the worst kept secret in {village.Name}, and it is working", $"{child.Name} and {match.Name} saw through it at once, and laughed about it until late")
                        : Fresh("not charmed", $"The last time, {child.Name} climbed out of the window", $"{match.Name} has started to leave by the back door", $"{child.Name} has asked them to stop, in front of everyone")));
                _sim.Reproduction.ConsiderCourtship(child, match);
            });
        }

        private void ComingAndGoing(Moments m, Creature c, Settlement village)
        {
            var parents = new[] { c.MotherId, c.FatherId }.Where(id => !id.IsNone).Select(id => _sim.Creatures.Get(id)).Where(p => p != null).Select(p => p!).ToList();
            bool free = c.PartnerId.IsNone && c.Pregnancy == null && c.QuestArtifactId == 0;

            var here = parents.FirstOrDefault(p => p.SettlementId == village.Id);
            if (free && here != null && c.Personality.Curiosity > 0.6f && c.AgeYears(_sim.Clock) < c.Species.MaturityYears * 1.6f && _sim.Settlements.RefugeFor(c, village) is Settlement away) m.Add("left home", 2f, () =>
            {
                _sim.Settlements.Resettle(c, away);
                here.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-0.4f);
                Say("left home", c, $"{c.Label}, who is {Age(c)}, left {village.Name} before sunrise to live in {away.Name}. " + Fresh("left home",
                    $"{here.Label}, their {Kinship.WordFor(here, c)}, had not wanted them to go. They had lain awake listening to them pack, and had put bread by the door for them",
                    $"{here.Label}, their {Kinship.WordFor(here, c)}, is sad about it, and tells everyone that it was their own idea", $"{here.Label}, their {Kinship.WordFor(here, c)}, ran after them with a pair of socks"));
            });

            var old = parents.FirstOrDefault(p => p.SettlementId != village.Id && p.SettlementId != 0 && p.SettlementId == c.BirthVillageId && p.IsElder(_sim.Clock) && _ends.Find(LooseEndKind.Estranged, c, p) == null);
            var home = old == null ? null : _sim.Settlements.Get(old.SettlementId);
            if (old != null && home != null && village.LeaderId != c.Id && c.Personality.Altruism > 0.4f && c.MovedTick > 0 && Reach(village.Center, home.Center)) m.Add("came home", 4f, () =>
            {
                string away = Span(Now - c.MovedTick);
                _sim.Settlements.Resettle(c, home);
                old.Relationships.Adjust(c.Id, 40f, Now);
                old.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.6f);
                Say("came home", c, Fresh("came home to help", $"{c.Label} came home to {home.Name} after {away}, because {old.Label}, their {Kinship.WordFor(old, c)}, is {Age(old)} now and can no longer lift the axe[. {old.Name} said that they could, and dropped it]",
                    $"{old.Label} is {Age(old)}, and the wood no longer chops itself. {c.Label}, their {Kinship.WordFor(c, old)}, has come home to {home.Name} after {away} to do it for them",
                    $"After {away}, {c.Label} has moved back to {home.Name}, to look after {old.Label}, their {Kinship.WordFor(old, c)}, who is {Age(old)}"));
            });

            foreach (var kin in _sim.Siblings(c).Concat(parents).Where(k => k.IsAdult(_sim.Clock) && k.SettlementId != 0 && k.SettlementId != village.Id && _sim.Diplomacy.Ledger.AtWar(k.SettlementId, village.Id)))
            {
                var theirs = _sim.Settlements.Get(kin.SettlementId);
                if (theirs == null || c.Relationships.Opinion(kin.Id) < 0f) continue;
                m.Add("across the border", 4f, () =>
                {
                    _sim.Diplomacy.Ledger.Between(village.Id, theirs.Id).AdjustTrust(8f);
                    c.Relationships.Adjust(kin.Id, 30f, Now);
                    kin.Relationships.Adjust(c.Id, 30f, Now);
                    Say("across the border", c, Fresh("across the border", $"{village.Name} and {theirs.Name} are at war. {c.Label} of {village.Name} and {kin.Label} of {theirs.Name}, their {Kinship.WordFor(kin, c)}, met halfway in the dark, and shared a loaf without saying much",
                    $"The war between {village.Name} and {theirs.Name} runs right through one family. {c.Label} went to the border at night to see {kin.Label}, their {Kinship.WordFor(kin, c)}, who lives on the other side"));
                });
                break;
            }
        }

        // ---------------- Settling things ----------------

        /// <summary>Someone stands before whoever killed their family, after all this time.</summary>
        private void Confront(LooseEnd vow, Creature c, Creature enemy, Creature dead)
        {
            if (_ends.Find(LooseEndKind.Adopted, c, enemy) != null && c.Personality.Altruism > 0.3f && _rng.Chance(0.8f))
            {
                _ends.Remove(vow);
                Set(c, enemy, 30f);
                Say("forgave", c, $"{c.Label} stood by the bed of {enemy.Label}, who had raised them, and who had killed {dead.Label}, their {Kinship.WordFor(dead, c)}. " + Fresh("knife put down",
                    $"{enemy.Name} was awake, saw the knife, and said that they had been waiting for this for {Span(Now - dead.DeathTick!.Value)}. {c.Name} could not do it, and put the knife down",
                    $"They stood there with a knife until it began to get light. They could not do it. They put the knife back in the kitchen, and made breakfast for two",
                    $"{enemy.Name} woke up, looked at the knife, and did not call for help. {c.Name} could not do it, dropped the knife and went outside"), 3);
                _sim.Deeds.Forgave(c, enemy, dead);
                return;
            }
            string raised = _ends.Find(LooseEndKind.Adopted, c, enemy) != null ? "who had raised them, and " : "";
            string whom = $"{enemy.Label}, {raised}who had killed {dead.Label}, their {Kinship.WordFor(dead, c)}, {Ago(dead)}";
            string where = enemy.SettlementId != c.SettlementId && _sim.Settlements.Get(enemy.SettlementId) is Settlement s ? $"walked to {s.Name} with a knife, to find " : "went with a knife to the house of ";
            var young = enemy.Children.Select(id => _sim.Creatures.Get(id)).FirstOrDefault(k => k != null && k.IsAlive && !k.IsAdult(_sim.Clock));

            if (c.Personality.Altruism > 0.45f && (young != null || enemy.IsElder(_sim.Clock)) && _rng.Chance(0.7f))
            {
                _ends.Remove(vow);
                Set(c, enemy, 0f);
                enemy.Relationships.Adjust(c.Id, 40f, Now);
                c.Renown += 3f;
                Say("forgave", c, $"{c.Label} {where}{whom}. " + (young != null
                    ? Fresh("a child at the door", $"{young.Name}, who is {Age(young)}, opened the door. {c.Name} could not do it in front of a child, and went home",
                        $"{young.Name}, who is {Age(young)}, was playing in front of the house. {c.Name} could not do it in front of a child, put the knife away and turned round",
                        $"{young.Name}, who is {Age(young)}, asked what the knife was for. {c.Name} could not do it in front of a child. They said that it was for cutting bread, and left")
                    : Fresh("too old", $"They found someone of {Age(enemy)} who could not even remember it. They let them live, and walked home again",
                        $"{enemy.Name} is {Age(enemy)} now, and could hardly get up to open the door. {c.Name} could not kill someone like that. They helped them back into their chair, and left",
                        $"They had not expected to find someone of {Age(enemy)}, who took them for a neighbour and offered them soup. {c.Name} ate it, let them live, and never said why they had come")), 3);
                _sim.Deeds.Forgave(c, enemy, dead);
            }
            else if (Checks.Opposed(_rng, c.AttackBonus + c.Level / 2 + 3, enemy.AttackBonus + enemy.Level / 2))
                _sim.Kill(enemy, "slain by " + c.Label, c); // what it meant is told when the news of the death arrives
            else if (enemy.Personality.Altruism > 0.45f)
            {
                _ends.Remove(vow);
                Set(c, enemy, 0f);
                Say("spared", c, $"{c.Label} {where}{whom}. " + Fresh("the true story",
                    $"{enemy.Name} took the knife out of their hand, sat them down, and told them how it had really been. They talked until morning",
                    $"{enemy.Name} was the stronger of the two, but did not strike back. They sat down together, and {enemy.Name} told the true story from the beginning. Neither of them slept that night",
                    $"{enemy.Name} got hold of the knife, threw it out of the window, and said that {c.Name} should at least hear what had happened first. It was a long story, and {c.Name} heard all of it",
                    $"{enemy.Name} held them by the wrists until they stopped fighting, and then told them about the day when {dead.Name} died. {c.Name} asked questions all night, and walked home when it got light",
                    $"There was a struggle, and {enemy.Name} won it. They gave the knife back, handle first, and said what they had wanted to say for years. {c.Name} believed them, and the two were still talking when the fire went out"), 3);
            }
            else
            {
                _ends.Remove(vow);
                c.Damage(c.HitPoints * 0.6f);
                enemy.Relationships.Adjust(c.Id, -80f, Now);
                Say("beaten", c, $"{c.Label} {where}{whom}. " + Fresh("beaten", $"They lost the fight, and came back without the knife and with a scar that everyone asks about",
                    $"{enemy.Name} was the better fighter, and threw them out into the street, bleeding",
                    $"{enemy.Name} had been expecting them, won the fight, and {c.Name} had to be carried home",
                    $"{enemy.Name} took the knife from them, cut them with it, and kept it"), 3);
            }
        }

        /// <summary>They part, and whoever does not own the house leaves it.</summary>
        private void Separate(Creature a, Creature b)
        {
            Kinship.Part(a, b);
            Set(a, b, Math.Min(0f, a.Relationships.Opinion(b.Id)));
            Set(b, a, Math.Min(0f, b.Relationships.Opinion(a.Id)));
            var home = _sim.World.Structures.Get(a.HomeId);
            if (a.HomeId == b.HomeId) (home != null && home.OwnerId == a.Id ? b : a).HomeId = EntityId.None;
            _ends.Add(LooseEndKind.Parted, a, b, null, Now);
        }

        // ---------------- Finding things out ----------------

        /// <summary>The children two people have together who are not grown up yet.</summary>
        private List<Creature> Young(Creature a, Creature b)
            => a.Children.Where(b.Children.Contains).Select(id => _sim.Creatures.Get(id)).Where(k => k != null && k.IsAlive && !k.IsAdult(_sim.Clock)).Select(k => k!).ToList();

        private static string SiblingWord(Creature c) => c.Sex == Sex.Female ? "sister" : "brother";
        private string Dead(EntityId id) => _sim.FindCreature(id)?.Label ?? "someone who died";
    }
}
