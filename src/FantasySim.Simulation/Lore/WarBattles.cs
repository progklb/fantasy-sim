using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Lore
{
    public sealed partial class WarStories
    {
        private const float TraitorChance = 0.6f;

        // ---------------- Before the first blow ----------------

        private void OnBegan(BattleBeganEvent e)
        {
            var battle = Remember(e.Band, e.Attacker, e.Defender, e.Raiders, e.Defenders);
            AtTheGate(e, battle);
            if (e.Band.Resisted) TellSome(() => BeforeTheFirstBlow(e, battle), 0.85f, 0.4f);
        }

        private BattleRecord Remember(Warband band, Settlement attacker, Settlement defender, IEnumerable<Creature> raiders, IEnumerable<Creature> defenders)
        {
            var battle = new BattleRecord(band.War, band.Id, attacker.Id, defender.Id, attacker.Name, defender.Name, band.CaptainId, Now);
            battle.Raiders.AddRange(raiders.Select(c => c.Id));
            battle.Defenders.AddRange(defenders.Select(c => c.Id));
            var champion = defenders.OrderByDescending(c => c.CombatPower * (c.Id == defender.LeaderId ? 2f : 1f)).FirstOrDefault();
            battle.ChampionId = champion?.Id ?? EntityId.None;
            _battles.Add(battle);
            if (_battles.Count > MaxBattles) _battles.RemoveAt(0);
            return battle;
        }

        private IEnumerable<(Creature, Moment)> BeforeTheFirstBlow(BattleBeganEvent e, BattleRecord battle)
        {
            var (band, a, d) = (e.Band, e.Attacker, e.Defender);
            var raiders = Living(battle.Raiders).Where(c => c.WarbandId == band.Id).ToList();
            var defenders = Living(battle.Defenders);
            var captain = Living(band.CaptainId);
            if (captain == null) yield break;

            foreach (var r in raiders)
                foreach (var x in defenders)
                {
                    var m = new Moments();
                    AcrossTheFence(m, r, x, a, d);
                    foreach (var y in With(r, m)) yield return y;
                }

            foreach (var r in raiders.Where(c => c != captain && band.Members.Count > 3))
            {
                var m = new Moments();
                var boast = Ends.Find(LooseEndKind.Boasted, r);
                if (boast != null && r.Personality.Bravery >= 0.45f) m.Add("first over the fence", 6f, () =>
                {
                    Ends.Remove(boast);
                    r.Renown += 2f;
                    Say("first over the fence", r, Fresh("first over the fence",
                        $"{r.Label}, who had cheered the loudest for this war, was the first over the fence of {d.Name}. Then they looked round to see whether anyone was coming, too",
                        $"{r.Label} had promised to be the first into {d.Name}, and was. It was not at all like the pumpkin"));
                });
                else if (r.Personality.Bravery < (boast != null ? 0.45f : 0.3f)) m.Add("ran", boast != null ? 8f : 3f, () =>
                {
                    Ends.Remove(boast);
                    _sim.War.Dismiss(band, r);
                    battle.Raiders.Remove(r.Id);
                    Ends.Add(LooseEndKind.Coward, r, captain, null, Now);
                    VillageThinks(a, r, -15f);
                    Sadden(r, 0.3f);
                    string who = boast != null ? $"{r.Label}, who had cheered the loudest for this war," : r.Label;
                    Say("ran", r, Fresh("ran",
                        $"{who} ran before the first blow fell at {d.Name}, and was home by supper. Nobody has said anything, and nobody has sat next to them since",
                        $"{who} saw the people of {d.Name} standing behind their fence, remembered something that they had to do at home, and went to do it. They were asked what it was, and could not say",
                        $"{who} got as far as the fence of {d.Name}. They came home alone and said that they had been sent for help. {captain.Label} has never sent anyone for help"));
                });
                foreach (var y in With(r, m)) yield return y;
            }
        }

        /// <summary>Someone in the village may have reasons of their own to keep quiet about what is coming.</summary>
        private void AtTheGate(BattleBeganEvent e, BattleRecord battle)
        {
            var (band, a, d) = (e.Band, e.Attacker, e.Defender);
            var leader = LeaderOf(d);
            var sentry = leader == null || !band.Resisted ? null : Living(battle.Defenders).FirstOrDefault(c => c != leader && !Disposition.IsKin(c, leader) && c.Relationships.Opinion(leader.Id) <= -40f && c.Personality.Altruism < 0.5f);
            if (sentry == null || leader == null || !_rng.Chance(TraitorChance)) return;
            var m = new Moments();
            m.Add("saw nothing", 6f, () =>
            {
                band.Resisted = false;
                Ends.Add(LooseEndKind.Traitor, sentry, leader, null, Now, isKnown: false);
                Say("saw nothing", sentry, Fresh("saw nothing",
                    $"{sentry.Label} was looking after the gate of {d.Name}, and saw the warband of {a.Name} from a long way off. They thought about {leader.Label}, whom they cannot stand, and went to bed",
                    $"Someone had left the gate of {d.Name} open for the warband of {a.Name}. {sentry.Label}, who hates {leader.Label}, was the first to ask who could have done such a thing"), 3);
            });
            Tell(sentry, m);
        }

        /// <summary>Two people who would not have chosen to meet like this.</summary>
        private void AcrossTheFence(Moments m, Creature r, Creature x, Settlement a, Settlement d)
        {
            if (Disposition.IsKin(r, x)) m.Add("kin across the fence", 9f, () =>
            {
                Ends.Add(LooseEndKind.Truce, r, x, null, Now);
                Both(r, x, 20f);
                Say("kin across the fence", r, Fresh("kin across the fence",
                    $"{r.Label} came over the fence of {d.Name} with the others, and landed in front of {x.Label}, {Word(x, r)}. They looked at each other. Then {x.Name} said that they looked thin",
                    $"{r.Label} and {x.Label}, {Word(x, r)}, met in the battle for {d.Name}. They stood back to back until it was over, and nobody on either side could work out whom they were fighting"), 3);
            });

            var debt = Ends.Between(LooseEndKind.LifeDebt, r, x);
            if (debt != null && _sim.FindCreature(debt.Who) is Creature debtor && _sim.FindCreature(debt.Other) is Creature saviour) m.Add("debt called in", 9f, () =>
            {
                Ends.Remove(debt);
                Ends.Add(LooseEndKind.Truce, debtor, saviour, null, Now);
                Both(debtor, saviour, 50f);
                Say("debt called in", debtor, $"{debtor.Label} saw {From(saviour)} in the battle for {d.Name}, and knew the face. It had been {Span(Now - debt.Since)} since {saviour.Name} let them live. {debtor.Name} pushed them into a shed, turned the key, and told everyone that it was full of turnips", 3);
            });

            var bargain = Disposition.IsKin(r, x) ? null : BargainBetween(r, x);
            if (bargain != null && Mutual(r, x) > -20f)
            {
                var seller = bargain.SellerId == r.Id ? r : x; var buyer = seller == r ? x : r;
                string when = Span(Now - bargain.Tick) + " before";
                m.Add("old customer", 7f, () =>
                {
                    Ends.Add(LooseEndKind.Truce, seller, buyer, null, Now);
                    Both(r, x, 15f);
                    Say("old customer", r, Fresh("old customer",
                        $"{seller.Label} had sold {buyer.Label} some {bargain.Good} {when}. They saw each other across the fence of {d.Name}, and both went to look for someone else to fight",
                        $"In the middle of the battle for {d.Name}, {buyer.Label} recognised {seller.Label}, and shouted across to them that there had been nothing wrong with the {bargain.Good}. {seller.Name}, who had sold it to them {when}, shouted back that they were glad to hear it",
                        $"{seller.Label} and {buyer.Label} circled each other for most of the battle for {d.Name}. {seller.Name} still wanted to sell them {bargain.Good} next year"));
                });
            }
            else if (!Disposition.IsKin(r, x) && Mutual(r, x) >= 12f) m.Add("friends across the fence", 5f, () =>
            {
                Ends.Add(LooseEndKind.Truce, r, x, null, Now);
                Say("friends across the fence", r, Fresh("friends across the fence",
                    $"{r.Label} and {x.Label} had liked each other before the war. They fenced for an hour in the battle for {d.Name}, very loudly, and neither of them has a scratch",
                    $"{r.Label} of {a.Name} found {x.Label} behind a barrel in {d.Name}. They had always got on well. {r.Name} said that there was nobody behind the barrel"));
            });

            var vow = Ends.Between(LooseEndKind.Vow, r, x);
            if (vow != null && vow.IsKnown && _sim.FindCreature(vow.Who) is Creature avenger && _sim.FindCreature(vow.Other) is Creature enemy && _sim.FindCreature(vow.About) is Creature dead) m.Add("there you are", 6f, () =>
            {
                avenger.Status.Apply(StatusKind.Inspired, Now + Day);
                Say("there you are", avenger, $"{avenger.Label} had sworn to kill {enemy.Label} for the death of {dead.Label}, {Word(dead, avenger)}, and had been wondering how to find them. " + (enemy == r
                    ? $"Today {enemy.Name} came over the fence of {d.Name}" : $"Today they came over the fence of {d.Name}, and {enemy.Name} was standing behind it"));
            });
        }

        // ---------------- When it is over ----------------

        private void OnBattle(BattleEvent e)
        {
            var battle = _battles.LastOrDefault(b => b.BandId == e.Band.Id && !b.IsOver)
                ?? Remember(e.Band, e.Attacker, e.Defender, Living(e.Band.Members), AtHome(e.Defender).Where(c => c.IsAdult(_sim.Clock)));
            battle.EndedTick = Now;
            TellBattle(e, battle);
            RememberScars(battle);
            TellSome(() => Aftermath(e, battle), 0.9f, 0.5f, 0.25f);
            Ends.RemoveAll(l => l.Kind == LooseEndKind.Boasted && battle.Raiders.Contains(l.Who));
        }

        /// <summary>The battle itself, as people will tell it: who came, who stood in their way, how it was decided, and who did not get up again.</summary>
        private void TellBattle(BattleEvent e, BattleRecord battle)
        {
            string a = e.Attacker.Name, d = e.Defender.Name;
            var captain = _sim.FindCreature(battle.CaptainId);
            var champion = _sim.FindCreature(battle.ChampionId);
            if (captain == null) return;
            int others = Math.Max(1, e.Band.StartingSize - 1);
            string band = $"{captain.Label} and {NumberWords.Of(others)} {(others == 1 ? "other" : "others")} from {a}";
            var killer = captain.IsAlive ? null : _sim.FindCreature(captain.KilledBy);
            bool captainFell = battle.Fallen.Contains(captain.Id), championFell = champion != null && battle.Fallen.Contains(champion.Id);
            string when = TimeOfDay(battle.StartedTick);

            string story;
            if (e.AttackersWon && !e.Band.Resisted)
                story = $"{band} came to {d} {when}, and " + Fresh("nobody there", "found the fires burning and nobody there", "nobody stood in their way", "met one goose, and nobody else", "found the gate open and the soup still warm") + ". " + Fresh("no resistance",
                    $"The people of {d} watched from the woods while their stores were carried away", $"They helped themselves. {captain.Name} said later that it had been too easy, and that they had not liked the quiet",
                    $"Everyone who could run had run, and those who had hidden were left where they were", $"They ate what was on the tables, and took what was in the stores");
            else
            {
                int standing = Math.Max(0, battle.Defenders.Count - 1);
                story = $"{band} came to {d} {when}{Weather()}. " + (champion == null ? "" : standing == 0 ? $"{champion.Label} stood in their way, alone. "
                    : $"{champion.Label} stood in their way with {NumberWords.Of(standing)} {(standing == 1 ? "other" : "others")}. ");
                if (e.AttackersWon) story += championFell && captain.IsAlive && champion!.KilledBy == captain.Id ? $"When {captain.Name} had killed {champion.Name}, there was nobody left who wanted to go on, and the stores were emptied"
                    : championFell ? $"After {champion!.Name} fell, the others ran, and the stores were emptied"
                    : captainFell ? $"{captain.Name} did not live to see it, but the village was taken"
                    : Fresh("village taken", $"One after the other the defenders turned and ran, and {captain.Name} was left standing in an empty street", $"It was over sooner than anyone had expected, and then it was very quiet, apart from the sacks being dragged out of the stores",
                        $"They held for a while. Then somebody shouted that it was lost, and that made it so");
                else story += captainFell && killer != null ? Fresh("captain killed", $"{killer.Label} killed {captain.Name}, and after that nobody was in a hurry to be the next captain", $"Then {killer.Label} killed {captain.Name}, and the rest looked at each other, and went home")
                    : Now - battle.StartedTick >= 24 ? Fresh("until dark", "They fought until nobody could tell who was who any more, and then the raiders went home", "It went on for a whole day, and in the end the fence was still there, and so were the people behind it")
                    : champion != null && !championFell ? Fresh("driven off", $"When the raiders had had enough, {champion.Name} was still standing there", $"The raiders tried the fence, and then the gate, and then the road home", $"{captain.Name} shouted for one more try, and found that they were shouting to themselves")
                    : "The village held, and the raiders went home";
            }
            Publish("battle", captain, $"{story}. {Toll(battle)}", 3, e.Defender.Center, battle);
        }

        private void Publish(string key, Creature? about, string story, int importance, Groundwork.Foundation.GridPoint where, BattleRecord? battle = null)
            => _sim.Events.Publish(new WarMomentEvent(Now, key, about, story, importance, where, battle));

        /// <summary>Who died, by name if there are few enough to name them all.</summary>
        private string Toll(BattleRecord battle)
        {
            var dead = Known(battle.Fallen);
            if (dead.Count == 0) return Fresh("nobody died", "Nobody died, which surprised both sides", "Nobody died", "There were bruises on both sides, and no graves", "Everyone who had been there in the morning was still there in the evening");
            var ours = dead.Where(c => battle.Raiders.Contains(c.Id)).ToList(); var theirs = dead.Except(ours).ToList();
            string Names(List<Creature> side) => side.Count <= 3 ? List(side.Select(c => c.Label).ToList()) : $"{side[0].Label} and {NumberWords.Of(side.Count - 1)} others";
            if (dead.Count == 1) return $"{dead[0].Label} of {(ours.Count == 1 ? battle.AttackerName : battle.DefenderName)} was the only one who died";
            if (ours.Count == 0) return $"{battle.DefenderName} buried {Names(theirs)}";
            if (theirs.Count == 0) return $"{Names(ours)} did not go home to {battle.AttackerName}";
            return $"{Names(ours)} did not go home to {battle.AttackerName}, and {battle.DefenderName} buried {Names(theirs)}";
        }

        private string TimeOfDay(long tick)
        {
            int hour = (int)(tick % Day);
            return hour < 5 ? "in the middle of the night" : hour < 9 ? "at dawn" : hour < 12 ? "in the morning" : hour < 14 ? "at noon" : hour < 18 ? "in the afternoon" : hour < 21 ? "at dusk" : "after dark";
        }

        private string Weather() => _sim.World.Weather.Current switch
        {
            World.Climate.WeatherKind.Storm => ", in a storm",
            World.Climate.WeatherKind.Snow => ", through the snow",
            World.Climate.WeatherKind.Fog => ", out of the fog",
            World.Climate.WeatherKind.Rain => ", in the rain",
            World.Climate.WeatherKind.Heatwave => ", in terrible heat",
            _ => "",
        };

        /// <summary>Everyone who was badly hurt keeps something to remember it by.</summary>
        private void RememberScars(BattleRecord battle)
        {
            foreach (var c in Living(battle.Raiders.Concat(battle.Defenders)))
                if (c.HealthFraction < 0.7f && c.LastAttackedTick >= battle.StartedTick && Living(c.LastAttackerId) is Creature other && battle.WereOpposed(c.Id, other.Id))
                    Ends.Add(LooseEndKind.Scar, c, other, null, Now);
        }

        private IEnumerable<(Creature, Moment)> Aftermath(BattleEvent e, BattleRecord battle)
        {
            var (band, a, d) = (e.Band, e.Attacker, e.Defender);
            var alive = Living(battle.Raiders.Concat(battle.Defenders));
            var fallen = Known(battle.Fallen);
            var captain = Living(band.CaptainId);

            foreach (var c in alive)
            {
                var m = new Moments();
                bool isRaider = battle.Raiders.Contains(c.Id);
                var own = isRaider ? a : d;
                Wounded(m, c, battle, own);

                var ran = Ends.Find(LooseEndKind.Coward, c);
                if (ran != null && !battle.Fled.Contains(c.Id)) m.Add("stood", 9f, () =>
                {
                    Ends.Remove(ran);
                    VillageThinks(own, c, 25f);
                    c.Renown += 4f;
                    Say("stood", c, $"{c.Label}, who had run {Span(Now - ran.Since)} before, stood in the front row at {d.Name} and did not move, not even when it was over. Somebody had to go and tell them", 3);
                });
                else if (ran == null && battle.Fled.Contains(c.Id) && band.Resisted) m.Add(isRaider ? "ran away" : "hid", 4f, () =>
                {
                    var leader = Living(isRaider ? battle.CaptainId : d.LeaderId);
                    var left = fallen.FirstOrDefault(x => battle.WereTogether(x.Id, c.Id) && x != c);
                    if (leader != null && leader != c) Ends.Add(LooseEndKind.Coward, c, leader, left, Now);
                    VillageThinks(own, c, -12f);
                    Sadden(c, 0.2f);
                    string beside = left == null ? "" : $" {left.Label}, who had been standing next to them, is dead";
                    string last = left == null ? "" : "." + beside; // the chronicle adds the final full stop itself
                    Say(isRaider ? "ran away" : "hid", c, isRaider
                        ? Fresh("ran away", $"{c.Label} threw away their shield in {d.Name}, because it is easier to run without one.{(left == null ? " They have been asked where it is" : beside)}", $"Nobody had touched {c.Label} yet when they turned and ran from {d.Name}.{(left == null ? " They passed the others on the road home, going the same way, only slower" : beside)}")
                        : Fresh("hid", $"{c.Label} was found at the bottom of a flour barrel an hour after the last raider had left {d.Name}. They said that they had been guarding it{last}", $"When the raiders had gone, {c.Label} climbed down from a tree and asked how it had gone.{(left == null ? " Nobody told them" : beside)}",
                            $"{c.Label} says that they fought at the back fence of {d.Name}. There was no fighting at the back fence{last}"));
                });

                var victim = fallen.FirstOrDefault(x => x.KilledBy == c.Id && battle.WereOpposed(x.Id, c.Id));
                if (victim != null) Killed(m, c, victim, battle, own);
                foreach (var x in With(c, m)) yield return x;
            }

            foreach (var dead in fallen.Where(x => battle.Defenders.Contains(x.Id)))
            {
                var home = _sim.World.Structures.Get(dead.HomeId);
                var child = home == null || home.Position.StepsTo(dead.Position) > 3 ? null : _sim.LivingKin(dead).FirstOrDefault(k => dead.Children.Contains(k.Id) && !k.IsAdult(_sim.Clock));
                if (child == null) continue;
                var m = new Moments();
                m.Add("doorstep", 9f, () =>
                {
                    _sim.Deeds.HeldTheDoor(dead, child, d);
                    child.Status.Apply(StatusKind.Inspired, Now + 10 * Day);
                    Say("doorstep", dead, child.IsInfant(_sim.Clock)
                        ? $"{dead.Label} died on their own doorstep, and nobody got past them. Inside, {child.Name}, {Word(child, dead)}, had slept through all of it"
                        : $"{dead.Label} died on their own doorstep, and nobody got past them. {child.Name}, {Word(child, dead)}, " + Fresh("doorstep", "had been told to stay under the bed and count to a thousand, and was still counting when they were found",
                            "had been told not to open to anyone, and did not open to those who came to say that it was over, either", "was behind the door the whole time, holding it shut from the inside"), 3);
                });
                foreach (var x in With(dead, m)) yield return x;
            }

            var v = new Moments();
            Village(v, e, battle, captain);
            var someone = captain ?? alive.FirstOrDefault();
            if (someone != null) foreach (var x in With(someone, v)) yield return x;
        }

        private void Wounded(Moments m, Creature c, BattleRecord battle, Settlement own)
        {
            if (c.HealthFraction > 0.6f || c.LastAttackedTick < battle.StartedTick) return;
            var foe = Living(c.LastAttackerId);
            if (foe != null && battle.WereOpposed(c.Id, foe.Id) && c.HealthFraction < 0.5f)
            {
                if (foe.Personality.Altruism > 0.48f) m.Add("spared", 7f, () =>
                {
                    Ends.RemoveAll(l => l.Kind == LooseEndKind.Scar && l.Who == c.Id && l.Other == foe.Id);
                    var debt = Ends.Add(LooseEndKind.LifeDebt, c, foe, null, Now);
                    debt.Thing = Fresh("spared", "hat", "boots", "moonlight");
                    c.Relationships.Adjust(foe.Id, 60f, Now);
                    Say("spared", c, debt.Thing switch
                    {
                        "hat" => $"{From(foe)} had {From(c)} on the ground. {c.Name} closed their eyes. When they opened them again {foe.Name} was gone, and so was {c.Name}'s hat",
                        "boots" => $"{From(foe)} stood over {From(c)} with a raised axe, and saw that there were holes in the soles of their boots. They put the axe down again",
                        _ => $"{From(foe)} told {From(c)} to lie still and be dead until it got dark. {c.Name} did as they were told, and walked home by moonlight",
                    }, 3);
                });
                else if (foe.Personality.Altruism < 0.35f) m.Add("trophy", 3f, () =>
                {
                    c.Relationships.Adjust(foe.Id, -80f, Now);
                    foe.Renown += 1f;
                    var taken = Ends.Add(LooseEndKind.Taken, c, foe, null, Now);
                    taken.Thing = Fresh("taken", "belt", "boots", "good knife");
                    Say("trophy", c, Fresh("trophy",
                        $"{From(foe)} took the {taken.Thing} of {From(c)}, who was lying on the ground, and said that they were welcome to come and ask for it. {c.Name} is going to ask",
                        $"{From(foe)} laughed at {From(c)}, who was lying on the ground, and helped themselves to their {taken.Thing}. {c.Name} cannot remember much about the battle, but they remember that"));
                });
            }

            var friend = Living(battle.Raiders.Contains(c.Id) ? battle.Raiders : battle.Defenders)
                .Where(f => f != c && f.HealthFraction > 0.4f && f.Position.StepsTo(c.Position) <= 8 && f.Personality.Altruism + f.Personality.Bravery > 0.8f && !battle.Fled.Contains(f.Id))
                .OrderBy(f => Mutual(f, c)).FirstOrDefault();
            if (friend != null && c.HealthFraction < 0.45f) m.Add("carried", 5f, () =>
            {
                bool foes = Mutual(friend, c) < -8f;
                if (foes) { Set(c, friend, 30f); Set(friend, c, 25f); }
                Ends.Add(LooseEndKind.LifeDebt, c, friend, null, Now);
                c.Relationships.Adjust(friend.Id, 40f, Now);
                c.Heal(c.MaxHitPoints * 0.2f);
                Say("carried", c, foes
                    ? Fresh("carried foe", $"{friend.Label} and {c.Label} could never stand each other. {friend.Name} carried {c.Name} out of the battle for {battle.DefenderName} on their back, and both of them complained the whole way",
                        $"{friend.Label} went back for {c.Label}, of all people, who was lying in the mud of {battle.DefenderName}. \"You still owe me for the fence,\" they said, and picked them up")
                    : Fresh("carried", $"{friend.Label} carried {c.Label} out of the battle for {battle.DefenderName}, and talked about beer all the way, so that they would stay awake",
                        $"{friend.Label} dragged {c.Label} out of the battle for {battle.DefenderName} by the collar, and has been told ever since that it was a good collar",
                        $"{c.Label} told {friend.Label} to leave them behind at {battle.DefenderName}, and {friend.Name} said that they would, just as soon as they were home",
                        $"{c.Label} was sure that they were dying, and told {friend.Label}, who was carrying them, where the money was buried. They are not dying, and now they have to bury it somewhere else"));
            });
        }

        private void Killed(Moments m, Creature c, Creature victim, BattleRecord battle, Settlement own)
        {
            bool knew = victim.Relationships.Opinion(c.Id) >= 8f || BargainBetween(c, victim) != null || Disposition.IsKin(c, victim);
            if (knew) m.Add("did not see who", 9f, () =>
            {
                Sadden(c, 0.7f);
                var leader = _declaredBy.TryGetValue(battle.War.Id, out var by) ? Living(by) : null;
                if (leader != null && leader != c) { Ends.Add(LooseEndKind.Blames, c, leader, victim, Now); c.Relationships.Adjust(leader.Id, -50f, Now); }
                Say("did not see who", c, $"{From(c)} had killed {From(victim)} before they saw who it was. " + (Disposition.IsKin(c, victim) ? $"It was {Word(victim, c)}. " : "They had known each other before the war. ")
                    + $"{c.Name} sat down next to them, and would not get up until the battle was over", 3);
            });
            else if (c.Kills == 1) m.Add("first time", 4f, () =>
            {
                Sadden(c, c.Personality.Altruism > 0.4f ? 0.4f : 0f);
                c.Renown += 1f;
                Say("first time", c, c.Personality.Altruism > 0.4f
                    ? Fresh("first time", $"{c.Label}, who is {Age(c)}, killed {From(victim)} today. It was the first time. People keep patting them on the back, and they keep going to wash their hands",
                        $"{c.Label} had never killed anyone before they killed {From(victim)}. They asked around until somebody could tell them what the dead one had been called")
                    : Fresh("first time cold", $"{c.Label}, who is {Age(c)}, killed {From(victim)} today. It was the first time, and they have already told it in four different ways",
                        $"{c.Label} killed {From(victim)}, and was surprised how little there was to it. They have mentioned this to several people, who have moved away a little"));
            });
        }

        private void Village(Moments m, BattleEvent e, BattleRecord battle, Creature? captain)
        {
            var (band, a, d) = (e.Band, e.Attacker, e.Defender);
            var first = _sim.FindCreature(battle.CaptainId);
            if (captain != null && first != null && battle.Fallen.Contains(first.Id) && captain != first) m.Add("the horn", 6f, () =>
            {
                captain.Renown += 3f;
                Say("the horn", captain, $"When {first.Label} fell, {captain.Label} picked up the horn. They had never blown one before, and what came out of it was a sound that nobody knew. " + (e.AttackersWon
                    ? $"Everyone took it for the attack, and that is how {d.Name} was taken" : "Everyone took it for the retreat, and that is how some of them are still alive"), 3);
            });

            var burned = Living(band.BurnedOutId);
            if (e.AttackersWon && burned != null && captain != null) m.Add("burned out", 5f, () =>
            {
                burned.Relationships.Adjust(captain.Id, -70f, Now);
                Say("burned out", burned, Fresh("burned out",
                    $"The raiders set fire to one house before they left {d.Name}. It belonged to {burned.Label}, who saved the door, and has been carrying it around the village since, looking for somewhere to put it",
                    $"The raiders set fire to one house before they left {d.Name}. {burned.Label}, who lived in it, sat down in front and warmed their hands, and said that it had always been a draughty place",
                    $"The house of {burned.Label} was the only one in {d.Name} that the raiders burned. They would like to know who chose it, and why"));
            });

            if (e.AttackersWon && band.Loot > 4f && captain != null && captain.Personality.Altruism > 0.5f) m.Add("left half", 5f, () =>
            {
                float half = band.Loot / 2f;
                band.Loot -= half;
                _sim.Diplomacy.GiveFood(d, half);
                _sim.Diplomacy.Ledger.Between(a.Id, d.Id).AdjustTrust(8f);
                VillageThinks(d, captain, 15f);
                Say("left half", captain, Fresh("left half", $"{captain.Label} counted the sacks in the stores of {d.Name}, and then the children who were watching from behind the well, and had half of the sacks carried back in",
                    $"{captain.Label} let the others empty the stores of {d.Name}, and stood at the gate. Every second sack had to go back. They did not explain it"));
            });

            var stayed = band.Resisted ? null : AtHome(d).Where(c => c.IsElder(_sim.Clock) && c.Position.StepsTo(d.Center) <= 10 && c.CurrentBehaviour != "Flee").OrderByDescending(c => c.Personality.Bravery).FirstOrDefault();
            if (stayed != null && captain != null) m.Add("stayed behind", 6f, () =>
            {
                stayed.Renown += 4f;
                captain.Relationships.Adjust(stayed.Id, 25f, Now);
                Say("stayed behind", stayed, Fresh("stayed behind",
                    $"Everyone in {d.Name} ran except {stayed.Label}, who is {Age(stayed)}. They were sitting by the fire when {captain.Label} came in, and told them to shut the door",
                    $"{stayed.Label}, who is {Age(stayed)}, was the only one who had stayed in {d.Name}. They followed {captain.Label} from house to house and wrote down everything that was taken. {captain.Name} was made to sign it"));
            });

            var guard = _sim.FindCreature(battle.ChampionId);
            if (!e.AttackersWon && battle.Fallen.Count <= 1 && Now - battle.StartedTick >= 20 && captain != null && guard != null && guard.IsAlive) m.Add("by the fire", 4f, () =>
            {
                Ends.Add(LooseEndKind.Truce, captain, guard, null, Now);
                Both(captain, guard, 35f);
                _sim.Diplomacy.Ledger.Between(a.Id, d.Id).AdjustTrust(5f);
                Say("by the fire", captain, $"It got too dark to fight at {d.Name}, and both sides lit fires. {captain.Label} walked over to ask {guard.Label} if they could borrow a pot. They brought it back clean");
            });
        }
    }
}
