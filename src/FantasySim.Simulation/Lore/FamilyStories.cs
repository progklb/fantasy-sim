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
    public sealed partial class FamilyStories
    {
        /// <summary>How often something comes to a head between the people of a village, per day. A year has 28 days unless the settings say otherwise.</summary>
        private const float QuietDayChance = 0.12f;

        private readonly Simulation _sim;
        private readonly Rng _rng;
        private readonly LooseEnds _ends = new LooseEnds();
        private readonly HashSet<string> _told = new HashSet<string>();
        private readonly Dictionary<string, int> _timesTold = new Dictionary<string, int>();

        /// <summary>Everything between people that is not over yet: secrets, vows, quarrels and promises.</summary>
        public LooseEnds LooseEnds => _ends;

        internal FamilyStories(Simulation sim, Rng rng)
        {
            _sim = sim;
            _rng = rng;
            var bus = sim.Events;
            bus.Subscribe<BirthEvent>(OnBirth);
            bus.Subscribe<PartnershipEvent>(OnPartners);
            bus.Subscribe<CreatureDiedEvent>(e => { if (e.Creature.Species.IsSapient && !e.Creature.IsUndead) OnDied(e); });
            bus.Subscribe<CallingEvent>(OnCalling);
        }

        private long Now => _sim.Clock.Tick;
        private int Day => _sim.Clock.TicksPerDay;
        private int Year => _sim.Clock.TicksPerYear;

        internal void DailyUpdate()
        {
            foreach (var village in _sim.Settlements.All.ToList())
            {
                if (!_rng.Chance(QuietDayChance)) continue;
                var possible = new List<(Creature, Moment)>();
                foreach (var c in _sim.Artifacts.Residents(village).Where(c => c.WarbandId == 0 && c.CaravanId == 0))
                    foreach (var m in MomentsFor(c, village)) possible.Add((c, m));
                Tell(possible);
            }
        }

        // ---------------- Choosing what to tell ----------------

        /// <summary>Lets one of these happen, if any still can. What has been told often in this world is less likely to be told again.</summary>
        private void Tell(IEnumerable<(Creature Who, Moment What)> possible)
        {
            var fresh = possible.Where(p => !_told.Contains(Once(p.What.Key, p.Who))).ToList();
            if (fresh.Count == 0) return;
            var (who, what) = _rng.PickWeighted(fresh, p => p.What.Weight / (1f + TimesTold(p.What.Key)));
            if (IsStillNews(what.Key)) Happen(who, what);
        }

        private void Tell(Creature who, Moments possible) => Tell(possible.Select(m => (who, m)));

        /// <summary>The first few times something happens in a world it is always a story. After that it slowly becomes ordinary.</summary>
        private bool IsStillNews(string key) => _rng.Chance(3f / (1f + TimesTold(key)));

        private void Happen(Creature who, Moment what)
        {
            _told.Add(Once(what.Key, who));
            _timesTold[what.Key] = TimesTold(what.Key) + 1;
            what.Happen();
        }

        private static string Once(string key, Creature who) => key + ":" + who.Id.Value;
        private int TimesTold(string key) => _timesTold.TryGetValue(key, out int n) ? n : 0;

        private void Say(string key, Creature about, string story, int importance = 2)
            => _sim.Events.Publish(new FamilyMomentEvent(Now, key, about, story, importance, about.Position));

        /// <summary>One of several ways to tell something, avoiding those this world has already heard.</summary>
        private string Fresh(string what, params string[] ways)
        {
            var unused = Enumerable.Range(0, ways.Length).Where(i => !_told.Contains(what + "#" + i)).ToList();
            int pick = unused.Count > 0 ? _rng.Pick(unused) : _rng.Next(ways.Length);
            _told.Add(what + "#" + pick);
            return ways[pick];
        }

        /// <summary>Makes one of the moments that are possible for someone today happen, for tests. Returns false if it is not possible.</summary>
        internal bool Force(Creature c, string key)
        {
            var village = _sim.Settlements.Get(c.SettlementId);
            var moment = village == null ? null : MomentsFor(c, village).FirstOrDefault(m => m.Key == key);
            if (moment != null) Happen(c, moment);
            return moment != null;
        }

        internal List<string> Possible(Creature c) => _sim.Settlements.Get(c.SettlementId) is Settlement village ? MomentsFor(c, village).Select(m => m.Key).ToList() : new List<string>();

        // ---------------- Ordinary days ----------------

        private Moments MomentsFor(Creature c, Settlement village)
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
                    $"{bully.Label} pushed {little.Name}, the little {SiblingWord(little)} of {c.Label}, into the pond. {c.Name}, who has never had a good word to say about {little.Name}, pushed {bully.Name} in after them, and held them there for a bit",
                    $"{c.Label} has explained to {bully.Label}, with a stick, that only one person is allowed to be horrible to {both}"));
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
                    Say("accepted", c, $"{c.Label} called {parent.Label} \"{word}\" today, by accident, after {Span(Now - step.Since)} of not calling them anything. Neither of them mentioned it");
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
                Say("lesson", c, $"{old.Label}, who is {Age(old)}, is teaching {c.Name}, their {(c.Sex == Sex.Female ? "granddaughter" : "grandson")}, {what}. {Fresh("lesson", $"{c.Name}'s parents have not been told", $"{c.Name} is {Age(c)}, and better at it than {old.Name} would like", $"It is the first thing {old.Name} has got up early for in years")}");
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
                    ? $"{friend.Label} thought that {c.Label} ought to know about {cheat.Label} and {lover.Label}"
                    : Fresh("found out", $"{c.Label} found a scarf of {lover.Label}'s in the bed they share with {cheat.Label}",
                        $"{cheat.Label} said the name of {lover.Label} in their sleep, and {c.Label}, who is married to them, was awake",
                        $"{c.Label} followed {cheat.Label}, their partner, one evening, and it was not far to the house of {lover.Label}"));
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
                string saw = $"{c.Label}, who is {Age(c)}, looked at {father.Label} across the fire and saw their own face";
                if (raiser != null && c.Personality.Altruism > 0.5f)
                {
                    raiser.Relationships.Adjust(c.Id, 30f, Now);
                    c.Relationships.Adjust(raiser.Id, 40f, Now);
                    Say("parentage", c, saw + $". They went home to {raiser.Label}, who had raised them, and asked if there was any wood to be chopped", 3);
                }
                else if (raiser != null && mother != null)
                {
                    raiser.Relationships.Adjust(mother.Id, birth.IsKnown ? 0f : -70f, Now);
                    raiser.Relationships.Adjust(father.Id, birth.IsKnown ? 0f : -90f, Now);
                    c.Relationships.Adjust(mother.Id, -40f, Now);
                    Say("parentage", c, saw + $". They asked {mother.Label}, their mother, about it at supper, " + (birth.IsKnown
                        ? $"and it was {raiser.Name} who answered: they had always known" : $"in front of {raiser.Label}, who had never thought to wonder"), 3);
                }
                else
                {
                    c.Relationships.Adjust(father.Id, 60f, Now);
                    bool renamed = father.FamilyName != null && father.FamilyName != c.FamilyName;
                    c.FamilyName = father.FamilyName ?? c.FamilyName;
                    Say("parentage", c, saw + $". There was nobody left to ask, so they asked {father.Name}" + (renamed ? $". They go by the name of {c.FullName} now" : ", who had been wondering for years when they would"), 3);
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
                    Say("told who", c, $"{c.Label} had always been told that {dead.Label}, their {Kinship.WordFor(dead, c)}, died of a fever. Someone who had drunk too much told them about {enemy.Label}");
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
                    $"{parent.Name} opened the door, went back in and set another place", $"They talked about the weather until it was dark, and that was enough", $"{parent.Name} said that the door had never been locked"));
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
                Say("inheritance", c, $"When {heritage.Label} died, {c.Label} got the house. {rival.Label}, their {word}, got the kettle, and threw it through the window");
            });
            else if (rival.Relationships.Opinion(c.Id) < -20f && c.Relationships.Opinion(rival.Id) < 0f && c.Personality.Altruism > 0.4f) m.Add("made up", 3f, () =>
            {
                c.Relationships.Adjust(rival.Id, 90f, Now);
                rival.Relationships.Adjust(c.Id, 110f, Now);
                Say("made up", c, _sim.LostKin(c).FirstOrDefault(p => p.Children.Contains(rival.Id)) is Creature grave
                    ? $"{c.Label} and {rival.Label}, their {word}, came to the grave of {grave.Label} from opposite sides on the same morning. They walked home together, arguing"
                    : $"{c.Label} and {rival.Label}, their {word}, had stopped speaking to each other. {c.Name} forgot about it, and asked them to pass the salt");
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
                Say("letting go", c, $"{c.Label} has sat by the grave of {dead.Label}, their {Kinship.WordFor(dead, c)}, on every feast day for {Span(Now - end.Since)}. This time they told {dead.Name} about {hope.Label}");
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
                        Say("until grown", c, promised + $"The day came, and {partner.Name} asked what was for supper");
                    }
                    else
                    {
                        Separate(c, partner);
                        Say("until grown", c, promised + "The day came, and they shook hands at the gate");
                    }
                });
                return;
            }
            if (c.Relationships.Opinion(partner.Id) > 5f || partner.Relationships.Opinion(c.Id) > 20f || c.Personality.Compatibility(partner.Personality) > 0.8f) return;
            if (youngest != null && c.Personality.Altruism > 0.3f) m.Add("for the children", 3f, () =>
            {
                _ends.Add(LooseEndKind.UntilGrown, c, partner, youngest, Now);
                Say("for the children", c, $"{c.Label} and {partner.Label} agree about one thing only, which is that they will stay together until {youngest.Name}, who is {Age(youngest)}, is grown");
            });
            else m.Add("separated", 3f, () =>
            {
                Separate(c, partner);
                Say("separated", c, $"{c.Label} moved out of the house they shared with {partner.Label}. " + Fresh("separated",
                    "There was no quarrel. That, they said, was how they knew", $"{partner.Name} held the door", "It took them one trip, and nobody in the street pretended not to look"));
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
                Say("nursed", c, $"Everyone told {c.Label} to keep away from {ill.Label}, their {Kinship.WordFor(ill, c)}, who had the plague{(quarrel == null ? "" : " and had not spoken to them for " + Span(Now - quarrel.Since))}. {c.Name} went in and shut the door. " + (saved
                    ? caught ? $"{ill.Name} got better, and it is {c.Name} who is coughing now" : $"Three days later they both came out"
                    : caught ? "Now they are both coughing" : $"{ill.Name} is no better, but does not have to be afraid alone"), 3);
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
                    $"{here.Label}, their {Kinship.WordFor(here, c)}, had lain awake listening to them pack, and had put bread by the door",
                    $"{here.Label}, their {Kinship.WordFor(here, c)}, tells everyone that it was their own idea", $"{here.Label}, their {Kinship.WordFor(here, c)}, ran after them with a pair of socks"));
            });

            var old = parents.FirstOrDefault(p => p.SettlementId != village.Id && p.SettlementId != 0 && p.SettlementId == c.BirthVillageId && p.IsElder(_sim.Clock) && _ends.Find(LooseEndKind.Estranged, c, p) == null);
            var home = old == null ? null : _sim.Settlements.Get(old.SettlementId);
            if (old != null && home != null && village.LeaderId != c.Id && c.Personality.Altruism > 0.4f && c.MovedTick > 0 && Reach(village.Center, home.Center)) m.Add("came home", 4f, () =>
            {
                string away = Span(Now - c.MovedTick);
                _sim.Settlements.Resettle(c, home);
                old.Relationships.Adjust(c.Id, 40f, Now);
                old.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.6f);
                Say("came home", c, $"{c.Label} came home to {home.Name} after {away}, because {old.Label}, their {Kinship.WordFor(old, c)}, is {Age(old)} now and can no longer lift the axe. {old.Name} said that they could, and dropped it");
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
                    Say("across the border", c, $"{village.Name} and {theirs.Name} are at war. {c.Label} of {village.Name} and {kin.Label} of {theirs.Name}, their {Kinship.WordFor(kin, c)}, met halfway in the dark, and shared a loaf without saying much");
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
                Say("forgave", c, $"{c.Label} stood by the bed of {enemy.Label}, who had raised them, and who had killed {dead.Label}, their {Kinship.WordFor(dead, c)}. {enemy.Name} was awake, saw the knife, and said that they had been waiting for this for {Span(Now - dead.DeathTick!.Value)}. {c.Name} put it down", 3);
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
                    ? $"It was {young.Name}, who is {Age(young)}, who opened the door. {c.Name} said that they had the wrong house"
                    : $"They found someone of {Age(enemy)} who could not remember it, and walked home again"), 3);
                _sim.Deeds.Forgave(c, enemy, dead);
            }
            else if (Checks.Opposed(_rng, c.AttackBonus + c.Level / 2 + 3, enemy.AttackBonus + enemy.Level / 2))
                _sim.Kill(enemy, "slain by " + c.Label, c); // what it meant is told when the news of the death arrives
            else if (enemy.Personality.Altruism > 0.45f)
            {
                _ends.Remove(vow);
                Set(c, enemy, 0f);
                Say("spared", c, $"{c.Label} {where}{whom}. {enemy.Name} took the knife out of their hand, sat them down, and told them how it had really been. They talked until morning", 3);
            }
            else
            {
                _ends.Remove(vow);
                c.Damage(c.HitPoints * 0.6f);
                enemy.Relationships.Adjust(c.Id, -80f, Now);
                Say("beaten", c, $"{c.Label} {where}{whom}. They came back without the knife, and with a scar that everyone asks about", 3);
            }
        }

        private void MakeUp(LooseEnd quarrel, Creature a, Creature b, float warmth)
        {
            _ends.Remove(quarrel);
            a.Relationships.Adjust(b.Id, warmth, Now);
            b.Relationships.Adjust(a.Id, warmth, Now);
        }

        private static void Set(Creature a, Creature b, float opinion) => a.Relationships.GetOrCreate(b.Id).Opinion = opinion;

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

        private List<Creature> Near(Creature c, int radius) => _sim.Creatures.Near(c.Position, radius, c).Where(o => o.IsAlive && o.Species.IsSapient && !o.IsUndead).ToList();

        /// <summary>Free, grown up and not family.</summary>
        private bool Suits(Creature o, Creature c) => o != c && o.IsAlive && o.IsAdult(_sim.Clock) && o.PartnerId.IsNone && o.Sex != c.Sex && o.Sex != Sex.None && c.Sex != Sex.None
            && !Disposition.IsCloseBlood(o, c) && _sim.Species.CanInterbreed(o.Species, c.Species);

        /// <summary>The children two people have together who are not grown up yet.</summary>
        private List<Creature> Young(Creature a, Creature b)
            => a.Children.Where(b.Children.Contains).Select(id => _sim.Creatures.Get(id)).Where(k => k != null && k.IsAlive && !k.IsAdult(_sim.Clock)).Select(k => k!).ToList();

        private bool Within(Creature a, Creature b) => Reach(a.Position, b.Position);
        private bool Reach(GridPoint a, GridPoint b) => a.StepsTo(b) <= 50 && _sim.World.Map.RegionOf(a) == _sim.World.Map.RegionOf(b);

        private static string SiblingWord(Creature c) => c.Sex == Sex.Female ? "sister" : "brother";
        private string Dead(EntityId id) => _sim.FindCreature(id)?.Label ?? "someone who died";
        private string Age(Creature c) { int years = (int)c.AgeYears(_sim.Clock); return years < 1 ? "not yet one" : NumberWords.Of(years); }

        /// <summary>For example "four years", "two seasons" or "a few days".</summary>
        private string Span(long ticks)
        {
            int years = (int)(ticks / Year), seasons = (int)(ticks * 4 / Year);
            return years >= 2 ? NumberWords.Of(years) + " years" : years == 1 ? "a year" : seasons >= 2 ? NumberWords.Of(seasons) + " seasons" : seasons == 1 ? "a season" : "a few days";
        }

        private string Ago(Creature dead) => Span(Now - dead.DeathTick!.Value) + " ago";

        /// <summary>For example "was slain by Gorra Redmaw" or "died of plague".</summary>
        private static string Fate(Creature dead) => dead.CauseOfDeath == "old age" ? "died" : History.Chronicle.Fate(dead.CauseOfDeath ?? "old age");
    }
}
