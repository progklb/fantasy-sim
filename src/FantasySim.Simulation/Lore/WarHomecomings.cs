using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Lore
{
    public sealed partial class WarStories
    {
        // ---------------- Coming home ----------------

        private void OnHome(WarbandHomeEvent e)
        {
            var battle = _battles.LastOrDefault(b => b.BandId == e.Band.Id);
            string place = battle?.DefenderName ?? "the war";
            // Whatever was left open at the gate is settled first, whether it is news or not: people have been waiting for it.
            foreach (var end in Ends.All.Where(l => IsAboutComingHome(l.Kind)).ToList())
            {
                var soldier = _sim.FindCreature(end.Other);
                if (soldier == null || soldier.SettlementId != e.Home.Id || !Ends.All.Contains(end)) continue;
                bool fell = !soldier.IsAlive;
                if (!fell && soldier.WarbandId != e.Band.Id && soldier.WarbandId != 0) continue;
                Settle(end, soldier, fell, place, e.Home);
            }
            if (battle != null) TellSome(() => ComingHome(e, battle), 0.9f, 0.4f);
        }

        private void Settle(LooseEnd end, Creature soldier, bool fell, string place, Settlement home)
        {
            Ends.Remove(end);
            var who = _sim.FindCreature(end.Who);
            if (who == null) return;
            switch (end.Kind)
            {
                case LooseEndKind.Begged when who.IsAlive:
                    if (fell) { Sadden(who, 0.6f); BlameTheLeader(who, soldier, home); }
                    else Both(who, soldier, 25f);
                    Say("begged answered", who, WhatBecameOf(end.Thing, who, soldier, fell, place), fell ? 3 : 2);
                    break;

                case LooseEndKind.Unsaid when who.IsAlive:
                    if (fell) Sadden(who, 0.8f); else Both(who, soldier, 50f);
                    Say("goodbye", who, fell
                        ? Fresh("goodbye dead", $"{who.Label} has been trying to remember the last thing they said to {soldier.Label}, their partner, who fell at {place}. It was about the door. It has been standing open since",
                            $"When they told {who.Label} that {soldier.Label}, their partner, was not coming home from {place}, {who.Name} said that they had not been speaking. Then they said it again")
                        : Fresh("goodbye alive", $"{who.Label} had not said goodbye to {soldier.Label}, and was the first at the gate when the warband came home from {place}. They said that the door was still open, and held on until the neighbours had gone in",
                            $"{soldier.Label} came home from {place}, and {who.Label}, their partner, asked if they had wiped their feet. Then {who.Name} had to sit down"), fell ? 3 : 2);
                    break;

                case LooseEndKind.BringHome:
                    var parent = Living(end.About);
                    if (parent == null) break;
                    if (fell && who.IsAlive)
                    {
                        Sadden(who, 0.5f);
                        Sadden(parent, 0.6f);
                        Ends.Add(LooseEndKind.Blames, parent, who, soldier, Now);
                        parent.Relationships.Adjust(who.Id, -60f, Now);
                        Say("broken promise", parent, Fresh("broken promise",
                            $"{who.Label} had promised to bring {soldier.Label} home from {place}. They stood in front of the door of {parent.Label}, {Word(parent, soldier)}, the whole evening, and then went home. {parent.Name} had been watching from the window",
                            $"{who.Label} had promised {parent.Label} to bring {soldier.Name}, {Word(soldier, parent)}, home from {place}, and did. Four people were carrying them"), 3);
                    }
                    else if (!fell && !who.IsAlive)
                    {
                        Say("kept promise", parent, $"{who.Label} had promised {parent.Label} to bring {soldier.Name}, {Word(soldier, parent)}, home from {place}. {soldier.Name} is home. {who.Name} is not, and {parent.Name} puts flowers on the grave of someone they hardly knew", 3);
                    }
                    else if (!fell)
                    {
                        parent.Relationships.Adjust(who.Id, 50f, Now);
                        Say("kept promise", parent, Fresh("kept promise",
                            $"{who.Label} knocked on the door of {parent.Label}, pushed {soldier.Name}, {Word(soldier, parent)}, inside, said \"There,\" and left. They had not slept since the march on {place}",
                            $"{parent.Label} counted the arms and legs of {soldier.Label}, {Word(soldier, parent)}, when the warband came home from {place}, and then sent {who.Label}, who had promised to look after them, a whole ham"));
                    }
                    break;

                case LooseEndKind.Betrothed when who.IsAlive:
                    if (fell)
                    {
                        Sadden(who, 0.6f);
                        Say("never asked again", who, Fresh("never asked again", $"{who.Label} had an answer ready for {soldier.Label}, who fell at {place}. When people ask what it would have been, they say that they had not decided",
                            $"{who.Label} walked beside {soldier.Label}, who fell at {place}, all the way to the grave, and said yes"), 3);
                    }
                    else if (who.PartnerId.IsNone && soldier.PartnerId.IsNone && Suits(who, soldier))
                    {
                        Both(who, soldier, 40f);
                        Say("the answer", who, Fresh("the answer", $"{soldier.Label} came home from {place}, went straight to {who.Label}, and asked again before putting down their spear. {who.Name} said that they had been going to say yes the first time",
                            $"{soldier.Label} came home from {place}. The other half of the loaf was on {who.Label}'s table. It was very hard by then, and they ate all of it, and were married"));
                        _sim.Reproduction.BondIfFree(who, soldier);
                    }
                    break;

                case LooseEndKind.Wager:
                    if (fell && who.IsAlive)
                        Say("the other's axe", who, $"{who.Label} got the axe of {soldier.Label}, who fell at {place}, as they had agreed. They had always said that it was a better one than theirs. It hangs on the wall, and nobody is allowed to touch it", 3);
                    else if (!fell && !who.IsAlive)
                        Say("the other's axe", soldier, $"{soldier.Label} got the axe of {who.Label}, who fell at {place}, as they had agreed. They took it back to the grave, and said that it was no good, and left it there", 3);
                    else if (!fell)
                    {
                        Both(who, soldier, 35f);
                        Say("both came back", who, Fresh("both came back", $"{who.Label} and {soldier.Label} both came back from {place}, so nobody gets anybody's axe. Each of them says that it is a shame, and they have been seen having a drink on it",
                            $"{who.Label} and {soldier.Label} came back from {place} together, each of them looking over the other very carefully, and rather disappointed. They still cannot stand each other, but now they do it at the same table",
                            $"Neither {who.Label} nor {soldier.Label} fell at {place}. They have swapped axes anyway, and each says that they got the worse one"));
                    }
                    break;
            }
        }

        private string WhatBecameOf(string? thing, Creature who, Creature soldier, bool fell, string place) => (thing, fell) switch
        {
            ("boots", true) => Fresh("boots dead", $"Somebody brought {who.Label} the boots that {soldier.Label} had been wearing at {place}. They are {who.Name}'s own, and they do not fit anyone else",
                $"{soldier.Label} was buried at {place} in the boots of {who.Label}, their partner. {who.Name} found the other pair under the hay, where they had hidden them, and wears those now"),
            ("boots", false) => Fresh("boots alive", $"{soldier.Label} came home from {place}, put {who.Label}'s boots back by the door, and said that they pinched. {who.Name} went and got the other pair from under the hay",
                $"{soldier.Label} came home from {place} barefoot, and told {who.Label} that they owed them a pair of boots. {who.Name} said that they knew where there was one"),
            ("coin", true) => Fresh("coin dead", $"{who.Label} got back the coin that they had sewn into the coat of {soldier.Label}, who fell at {place}. It is on the shelf, and nobody may spend it",
                $"{who.Label} asked everyone who had been at {place} about the coat of {soldier.Label}, their partner, who fell there. They did not say why. There had been a coin in it, for the way back"),
            ("coin", false) => Fresh("coin alive", $"{soldier.Label} came home from {place} and gave {who.Label} their coin back. {who.Name} has sewn it into the coat again, in case anybody gets ideas",
                $"{soldier.Label} spent the coin for the way back on a honey cake, somewhere between {place} and home, and brought {who.Label} the half that was left"),
            ("soup", true) => Fresh("soup dead", $"{who.Label} had said that they had a bad feeling about {place}, where {soldier.Label} fell. They have not made soup since",
                $"{who.Label} had said that they had a bad feeling about {place}. People have begun to ask them what they feel about other things, now that {soldier.Label} is dead, and {who.Name} closes the door"),
            ("soup", false) => Fresh("soup alive", $"{soldier.Label} came home from {place}, sat down, and asked whether there was any of that soup left. {who.Label} hit them with the ladle, and then filled the bowl",
                $"{soldier.Label} came home from {place} without a scratch, and was then sick for two days. It had been the soup after all, and {who.Label} has never been so pleased to be insulted"),
            ("key", true) => Fresh("key dead", $"{who.Label} does not lock the door any more. There was only one key, and {soldier.Label} had it with them when they fell at {place}",
                $"They brought {who.Label} the key that {soldier.Label} had carried at {place}. {who.Name} tried it in the lock, to see if it was the right one, and then sat on the step until it was dark"),
            ("key", false) => Fresh("key alive", $"{soldier.Label} came home from {place} in the middle of the night, and unlocked the door very quietly, so as not to wake {who.Label}. {who.Name} was sitting behind it",
                $"{soldier.Label} came home from {place}, and had lost the key. {who.Label} had a second one. They had always had a second one"),
            ("letter", true) => Fresh("letter dead", $"The letter that {who.Label} had put in the pack of {soldier.Label} came back from {place} without them. Something had been written underneath, and {who.Name} has not told anyone what it says",
                $"The people of {place} sent {who.Label} a letter that they had found on {soldier.Label}. It was {who.Name}'s own. Somebody there had read it, and had wrapped it in a clean cloth"),
            ("letter", false) => Fresh("letter alive", $"{soldier.Label} came home from {place} and told {who.Label} that there were two mistakes in the letter. {who.Name} asked for it back, and {soldier.Name} said no",
                $"{soldier.Label} came home from {place}, and {who.Label} wanted their letter back, now that it was not needed. It had been folded and unfolded so often that it came apart in their hands"),
            ("scarf", true) => Fresh("scarf dead", $"{soldier.Label} fell at {place}. {who.Label} is still knitting. The scarf goes twice around the table by now",
                $"{who.Label} pulled in the wool, all of it, the day they heard that {soldier.Label} had fallen at {place}. It took until evening. There was nothing at the end of it"),
            ("scarf", false) => Fresh("scarf alive", $"{soldier.Label} came home from {place} by following the wool, or so they told {who.Label}, their partner. The scarf had two new holes in it, and {who.Name} did not ask about them",
                $"{soldier.Label} came home from {place} without the scarf. They had given it to somebody there who was cold, and told {who.Label} so at once. {who.Name} has started on another one"),
            (_, true) => $"{who.Label} had asked {soldier.Label} not to go to {place}, and was right",
            _ => $"{who.Label} had asked {soldier.Label} not to go to {place}, and has never been so glad to be wrong",
        };

        private void BlameTheLeader(Creature mourner, Creature dead, Settlement home)
        {
            var leader = LeaderOf(home);
            if (leader == null || leader == mourner || Disposition.IsKin(leader, mourner) || mourner.Personality.Altruism > 0.6f) return;
            Ends.Add(LooseEndKind.Blames, mourner, leader, dead, Now);
            mourner.Relationships.Adjust(leader.Id, -40f, Now);
        }

        private IEnumerable<(Creature, Moment)> ComingHome(WarbandHomeEvent e, BattleRecord battle)
        {
            var home = e.Home; string place = battle.DefenderName;
            var survivors = Living(battle.Raiders).Where(c => c.SettlementId == home.Id).ToList();
            var fallen = Known(battle.FallenOf(home.Id));
            var bereaved = fallen.Select(x => (Dead: x, Kin: NextOfKin(x, home))).Where(p => p.Kin != null).ToList();

            if (survivors.Count == 0)
            {
                var leader = LeaderOf(home);
                if (leader == null || fallen.Count == 0) yield break;
                var none = new Moments();
                none.Add("nobody came back", 9f, () =>
                {
                    Sadden(leader, 0.6f);
                    foreach (var (dead, kin) in bereaved) if (kin != leader) { Ends.Add(LooseEndKind.Blames, kin!, leader, dead, Now); kin!.Relationships.Adjust(leader.Id, -40f, Now); }
                    Say("nobody came back", leader, Fresh("nobody came back",
                        $"Nobody came back to {home.Name} from {place}. {leader.Label} had a fire lit on the hill every night, so that they would find the way, until somebody told them how much wood it was costing",
                        $"The people of {home.Name} waited at the gate for the warband that had gone to {place}. On the third day {leader.Label} told them to go in. {leader.Name} stayed out there"), 3);
                });
                foreach (var x in With(leader, none)) yield return x;
                yield break;
            }

            var captain = survivors.FirstOrDefault(c => c.Id == e.Band.CaptainId) ?? survivors[0];
            var m = new Moments();
            if (bereaved.Count > 0)
            {
                var bearer = captain.Personality.Altruism > 0.35f ? captain : survivors.OrderByDescending(c => c.Personality.Altruism).First();
                var (lastDead, lastKin) = bereaved[bereaved.Count - 1];
                bool bitter = lastKin!.Personality.Aggression > 0.45f;
                if (lastKin != bearer) m.Add("doors", 8f, () =>
                {
                    Sadden(bearer, 0.5f);
                    foreach (var (dead, kin) in bereaved) kin!.Relationships.Adjust(bearer.Id, kin.Personality.Aggression > 0.45f ? -30f : 20f, Now);
                    if (bitter && lastKin != captain) Ends.Add(LooseEndKind.Blames, lastKin, captain, lastDead, Now);
                    string whose = $"{lastKin.Label}, the {Kinship.WordFor(lastKin, lastDead)} of {lastDead.Name}";
                    string doors = NumberWords.Of(bereaved.Count) + " doors";
                    string ordinal = bereaved.Count < Ordinals.Length ? Ordinals[bereaved.Count] : "last";
                    Say("doors", bearer, bereaved.Count > 1
                        ? $"{bearer.Label} came home from {place}, and went to {doors} that evening. " + (bitter ? $"At the {ordinal}, {whose}, asked them why it was always the others who died"
                            : Fresh("doors", $"At the {ordinal}, the table was still laid", $"At the {ordinal}, {whose}, already knew, and made them sit down and eat something", $"At the {ordinal} they knocked very quietly, and hoped that nobody was in"))
                        : bitter ? Fresh("bitter door", $"{bearer.Label} had to tell {lastKin.Label} that {lastDead.Label}, {Word(lastDead, lastKin)}, had fallen at {place}. {lastKin.Name} asked who had been standing next to {lastDead.Name}, and why it had not been them",
                                $"{bearer.Label} went to tell {lastKin.Label} that {lastDead.Label}, {Word(lastDead, lastKin)}, was dead. {lastKin.Name} let them say all of it, and then asked what {place} was, and what anybody had wanted there",
                                $"{lastKin.Label} would not open the door to {bearer.Label}, who had come from {place} without {lastDead.Label}, {Word(lastDead, lastKin)}. As long as nobody had told them, they said through the wood, it had not happened")
                            : Fresh("door", $"{bearer.Label} came home from {place} and stood outside the door of {lastKin.Label} until {lastKin.Name} opened it, and said that it was all right, they had counted the people at the gate",
                                $"{bearer.Label} brought {lastKin.Label} the cap of {lastDead.Label}, {Word(lastDead, lastKin)}, who had fallen at {place}. They had washed it. {lastKin.Name} said that they should not have washed it"), 3);
                });

                foreach (var (dead, kin) in bereaved.Where(p => battle.Fled.Contains(p.Dead.Id) && p.Kin != bearer).Take(1)) m.Add("told a lie", 9f, () =>
                {
                    Ends.Add(LooseEndKind.Lie, bearer, kin!, dead, Now, isKnown: false);
                    kin!.Relationships.Adjust(bearer.Id, 25f, Now);
                    Say("told a lie", bearer, $"{dead.Label} had been running away when they died at {place}. {bearer.Label} told {kin.Label}, {Word(kin, dead)}, that {dead.Name} had been the first over the fence, and then went round to everyone else who had been there, and told them that this was how it had been", 3);
                });
            }
            else if (fallen.Count == 0)
            {
                var counting = AtHome(home).FirstOrDefault(p => survivors.Any(s => p.Children.Contains(s.Id) || s.PartnerId == p.Id));
                var back = counting == null ? null : survivors.First(s => counting.Children.Contains(s.Id) || s.PartnerId == counting.Id);
                if (counting != null && back != null) m.Add("all of them", 3f, () =>
                {
                    Both(counting, back, 20f);
                    string n = NumberWords.Of(battle.Raiders.Count);
                    Say("all of them", counting, Fresh("all of them",
                        $"{Capital(n)} went to {place}, and {n} came home. {counting.Label} counted them at the gate, and then counted them again, and only then began to cry",
                        $"{counting.Label} had promised to give up beer if everyone came home from {place}. Everyone did, {back.Label}, {Word(back, counting)}, among them. {counting.Name} says that it depends what you call beer",
                        $"The whole warband came home from {place}. {counting.Label} told {back.Label}, {Word(back, counting)}, off for being late, for having mud on their boots, and for grinning, and did not let go of their sleeve the whole time",
                        $"Everyone who had gone to {place} came home. {counting.Label} had already given away the good chair of {back.Label}, {Word(back, counting)}, and has had to go and ask for it"));
                });
            }

            var pair = (from x in survivors from y in survivors where x.Id.Value < y.Id.Value && !Disposition.IsKin(x, y) && Ends.Between(LooseEndKind.Comrades, x, y) == null orderby Mutual(x, y) descending select (X: x, Y: y)).Take(1).ToList();
            if (pair.Count > 0 && battle.Fallen.Count > 0) m.Add("comrades", 3f, () =>
            {
                var (x, y) = pair[0];
                Ends.Add(LooseEndKind.Comrades, x, y, null, Now);
                Both(x, y, 40f);
                Say("comrades", x, Fresh("comrades",
                    $"{x.Label} and {y.Label} do not talk about {place}. They sit on the wall behind the forge and do not talk about it together",
                    $"Since {place}, {x.Label} and {y.Label} always take the two seats with their backs to the wall. If only one is free, they both stand",
                    $"{x.Label} and {y.Label} tell everyone about {place}, always the same three funny stories. There were more than three things to tell, and only the two of them know which ones are missing"));
            });
            foreach (var x in With(captain, m)) yield return x;
        }

        private static readonly string[] Ordinals = { "", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth" };

        // ---------------- Peace ----------------

        private void OnPeace(PeaceEvent e)
        {
            TellPeace(e);
            TellSome(() => AfterThePeace(e), 0.85f, 0.35f);
            _declaredBy.Remove(e.War.Id);
        }

        /// <summary>How it ended, what was settled, and what it had cost.</summary>
        private void TellPeace(PeaceEvent e)
        {
            string a = e.Attacker.Name, d = e.Defender.Name;
            // Those who fell to somebody else's warband on the same day are buried after the same war.
            int dead = Math.Max(e.War.AttackerLosses + e.War.DefenderLosses, _battles.Where(b => b.War == e.War).SelectMany(b => b.Fallen).Distinct().Count());
            string lasted = Span(Now - e.War.StartedTick);
            string cost = dead == 0 ? "It had cost nobody their life" : dead == 1 ? "It had cost one life" : $"It had cost {NumberWords.Of(dead)} lives";
            var one = LeaderOf(e.Attacker); var other = LeaderOf(e.Defender);
            string met = one != null && other != null ? $"{one.Label} of {a} and {other.Label} of {d}" : $"{a} and {d}";
            string cause = e.War.Cause;
            bool isAboutPeople = cause.StartsWith("the killing of", StringComparison.Ordinal) || cause.StartsWith("the loss of", StringComparison.Ordinal) || cause.StartsWith("its friendship", StringComparison.Ordinal);

            string story;
            if (e.Winner == null) story = dead == 0
                ? Fresh("bloodless peace", $"{met} made peace after {lasted} of war. Nobody had died, and both of them said that they had won", $"{met} agreed that the war had gone on for {lasted}, that nobody had been hurt very much, and that it was nearly time to sow",
                    $"{met} had been at war for {lasted}, and nobody had died of it. They made peace over breakfast, and were done before the eggs",
                    $"After {lasted} of war {met} made peace. They could not agree on who had started it, and agreed on that")
                : Fresh("peace without a winner",
                    $"{met} made peace after {lasted}. They agreed that nothing was settled, and shared the bill for the graves. {cost}",
                    isAboutPeople ? $"{met} sat across from each other for a whole day, and then made peace, because neither could think of anyone else to send. {cost}"
                        : $"{met} made peace after {lasted}. The war had been over {cause}, and it was some time before anyone at the table remembered to bring that up. {cost}",
                    $"{met} had both prepared a speech for the peace. Neither of them gave it. They signed, and went to look at the graves. {cost}",
                    $"After {lasted}, {met} asked each other at the same moment whether that was not enough. {cost}",
                    $"There was no last battle. {met} simply stopped, and after a while somebody called it peace. {cost}",
                    $"{met} made peace, and each of them read out a list of names. The lists took longer than the rest of it. {cost}");
            else
            {
                var loser = e.Winner == e.Attacker ? e.Defender : e.Attacker;
                var proud = LeaderOf(e.Winner); var beaten = LeaderOf(loser);
                string w = proud == null ? e.Winner.Name : $"{proud.Label} of {e.Winner.Name}", l = beaten == null ? loser.Name : $"{beaten.Label} of {loser.Name}";
                string terms = e.WithTribute ? Fresh("tribute", $"From now on part of every harvest in {loser.Name} goes to {e.Winner.Name}", $"{loser.Name} will pay for it every season, and has already begun to count") : Fresh("no tribute", $"There was nothing left in {loser.Name} worth asking for", $"{e.Winner.Name} asked for nothing more, and was not thanked");
                story = Fresh("peace with a winner", $"{l} asked for peace after {lasted}, and {w} let them ask twice", $"{l} came to {w} without a sword, and with their hat in their hand, and the war was over", $"After {lasted} of war {l} gave in to {w}. They would not sit down to do it",
                    $"{l} asked {w} what it would take to make it stop, and was told", $"{w} had won, and said so for most of an hour. {l} listened to all of it, because that was part of the peace") + $". {terms}. {cost}";
            }
            Publish("peace", one ?? other, story, 3, e.Defender.Center);
        }

        private IEnumerable<(Creature, Moment)> AfterThePeace(PeaceEvent e)
        {
            var (a, d) = (e.Attacker, e.Defender);
            var relation = _sim.Diplomacy.Ledger.Between(a.Id, d.Id);
            var battles = _battles.Where(b => b.War == e.War).ToList();
            foreach (var (mine, theirs) in new[] { (a, d), (d, a) })
            {
                var leader = LeaderOf(mine); var counterpart = LeaderOf(theirs);
                var m = new Moments();
                var lost = leader == null ? null : _sim.LostKin(leader).FirstOrDefault(x => x.DeathTick >= e.War.StartedTick && _sim.FindCreature(x.KilledBy)?.SettlementId == theirs.Id);
                if (leader != null && counterpart != null && lost != null) m.Add("the handshake", 7f, () =>
                {
                    Sadden(leader, 0.3f);
                    Say("the handshake", leader, $"{leader.Label} shook hands with {counterpart.Label}, whose people had killed {lost.Label}, {Word(lost, leader)}. Then they went behind the barn, and held the hand under the pump for a long time", 3);
                });

                var people = AtHome(mine).Where(c => c.IsAdult(_sim.Clock)).ToList();
                foreach (var c in people)
                {
                    var dead = battles.Where(b => b.DefenderId == theirs.Id).SelectMany(b => Known(b.FallenOf(mine.Id))).FirstOrDefault(x => _sim.LostKin(c).Contains(x));
                    if (dead != null && c.Personality.Bravery + c.Personality.Altruism > 0.7f && Reach(mine.Center, theirs.Center)) m.Add("fetched home", 5f, () =>
                    {
                        var killer = Living(dead.KilledBy);
                        relation.AdjustTrust(6f);
                        if (killer != null) Set(c, killer, Math.Max(0f, c.Relationships.Opinion(killer.Id)));
                        Say("fetched home", c, $"On the first day of peace {c.Label} walked to {theirs.Name} with a handcart, to fetch {dead.Label}, {Word(dead, c)}, who had fallen there. " + (killer != null && killer.Personality.Altruism > 0.45f
                            ? Fresh("fetched from", $"Somebody had put flowers on the grave. It was {killer.Label}, who had killed {dead.Name}, and who helped to dig",
                                $"{killer.Label}, who had killed {dead.Name}, was waiting at the gate, and asked if they could push. It is a long way, and they did not talk, and at the end of it they shook hands",
                                $"{killer.Label}, who had killed {dead.Name}, had kept their things in a box: a knife, a comb, and half a letter. They had tried to work out who it was for") : Fresh("fetched home", $"Somebody had been putting flowers on the grave, and nobody in {theirs.Name} would say who", $"A child showed them where, and then helped to push")), 3);
                    });

                    var truce = Ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Truce && (l.Who == c.Id || l.Other == c.Id));
                    var friend = truce == null ? null : Living(truce.Who == c.Id ? truce.Other : truce.Who);
                    if (truce != null && friend != null && friend.SettlementId == theirs.Id) m.Add("first day of peace", 6f, () =>
                    {
                        Ends.Remove(truce);
                        Both(c, friend, 35f);
                        relation.AdjustTrust(4f);
                        var bargain = Disposition.IsKin(c, friend) ? null : BargainBetween(c, friend);
                        Say("first day of peace", c, bargain != null
                            ? $"The peace between {a.Name} and {d.Name} was an hour old when {c.Label} and {friend.Label} were seen haggling over {bargain.Good}. They had thrown nothing at each other during the war but insults, and were still using those"
                            : Disposition.IsKin(c, friend) ? $"{c.Label} of {mine.Name} and {friend.Label} of {theirs.Name}, {Word(friend, c)}, had each packed a basket in case there was peace. They met halfway, and it was the same cake"
                            : $"{c.Label} of {mine.Name} and {friend.Label} of {theirs.Name}, who had spared each other the whole war, met on the first day of peace, " + Fresh("first day", "and found that they had not much to say. They are meeting again on Thursday", "and shook hands for so long that people came out to see what was wrong", "and each of them said that they had missed on purpose"));
                    });

                    var vow = Ends.Find(LooseEndKind.Vow, c);
                    var enemy = vow == null || !vow.IsKnown ? null : Living(vow.Other);
                    if (vow != null && enemy != null && enemy.SettlementId == theirs.Id && _sim.FindCreature(vow.About) is Creature mourned && leader != c) m.Add("not my peace", 5f, () =>
                    {
                        if (leader != null) c.Relationships.Adjust(leader.Id, -25f, Now);
                        Say("not my peace", c, $"The war between {a.Name} and {d.Name} is over. {c.Label}, who has sworn to kill {enemy.Label} for the death of {mourned.Label}, says that nobody has asked them");
                    });
                }

                if (mine == a)
                {
                    Creature? Widowed(Settlement village) => battles.SelectMany(b => Known(b.Fallen)).Where(x => x.SettlementId == village.Id).Select(x => Living(x.PartnerId.IsNone ? EntityId.None : x.PartnerId))
                        .FirstOrDefault(w => w != null && w.SettlementId == village.Id);
                    var (one, other) = (Widowed(a), Widowed(d));
                    if (one != null && other != null) m.Add("two widows", 7f, () =>
                    {
                        Ends.Add(LooseEndKind.Widows, one, other, null, Now);
                        Both(one, other, 45f);
                        relation.AdjustTrust(6f);
                        Say("two widows", one, Fresh("two widows",
                            $"Somebody had not thought about it, and {one.Label} of {a.Name} and {other.Label} of {d.Name}, who each lost their partner in the war, were seated next to each other at the peace. They were the last to leave",
                            $"{one.Label} of {a.Name} and {other.Label} of {d.Name} buried their partners after the same war. When peace was made, neither of them cheered, and that is how they noticed each other"), 3);
                    });
                }
                foreach (var x in With(leader ?? people.FirstOrDefault() ?? counterpart!, m)) if (x.Item1 != null) yield return x;
            }
        }

        // ---------------- Marrying the enemy ----------------

        private void OnPartners(PartnershipEvent e)
        {
            var (a, b) = (e.A, e.B);
            Ends.RemoveAll(l => l.Kind == LooseEndKind.Betrothed && (l.Who == a.Id || l.Who == b.Id || l.Other == a.Id || l.Other == b.Id));
            var battle = _battles.LastOrDefault(x => x.IsOver && Side(a, x) is int s && Side(b, x) is int t && s != t);
            if (battle == null) return;
            var m = new Moments();
            m.Add("two tables", 6f, () =>
            {
                _sim.Diplomacy.Ledger.Between(battle.AttackerId, battle.DefenderId).AdjustTrust(8f);
                Say("two tables", a, Fresh("two tables",
                    $"The families of {a.Label} and {b.Label} had last met in the battle for {battle.DefenderName}. There were two tables at the wedding, far apart. By the evening somebody had pushed them together",
                    $"At the wedding of {a.Label} and {b.Label}, their families worked out over the soup who had thrown what at whom in the battle for {battle.DefenderName}. It took until morning, and somebody had to go home for more beer"), 3);
            });
            Tell(a, m);

            int? Side(Creature c, BattleRecord x)
            {
                foreach (var k in Family(c).Append(c)) if (x.WasThere(k.Id)) return x.Raiders.Contains(k.Id) ? 1 : 2;
                return null;
            }
        }
    }
}
