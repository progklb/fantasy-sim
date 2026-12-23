using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Lore
{
    public sealed partial class WarStories
    {
        // ---------------- While it lasts, and long after ----------------

        private protected override Moments MomentsFor(Creature c, Settlement village)
        {
            var m = new Moments();
            if (!c.IsAdult(_sim.Clock)) return m;
            Waiting(m, c, village);
            Enough(m, c, village);
            OldEnemies(m, c, village);
            OldFriends(m, c);
            Shame(m, c, village);
            Blame(m, c, village);
            WhatWasNotSaid(m, c, village);
            Nights(m, c);
            return m;
        }

        /// <summary>Someone who has lost too much goes to talk to the enemy alone.</summary>
        private void Enough(Moments m, Creature c, Settlement village)
        {
            if (c.Personality.Altruism < 0.5f) return;
            foreach (var war in _sim.Diplomacy.Ledger.WarsOf(village.Id).ToList())
            {
                var enemy = _sim.Settlements.Get(war.EnemyOf(village.Id));
                var host = enemy == null ? null : LeaderOf(enemy);
                var lost = _sim.LostKin(c).Where(x => x.DeathTick >= war.StartedTick && _sim.FindCreature(x.KilledBy)?.SettlementId == enemy?.Id).ToList();
                if (enemy == null || host == null || lost.Count == 0 || _sim.War.HasBandInField(war) || !Reach(village.Center, enemy.Center)) continue;
                m.Add("enough", 6f, () =>
                {
                    c.Renown += 10f;
                    host.Relationships.Adjust(c.Id, 40f, Now);
                    string whom = lost.Count == 1 ? $"{lost[0].Label}, {Word(lost[0], c)}," : NumberWords.Of(lost.Count) + " of their family";
                    Say("enough", c, Fresh("enough",
                        $"{c.Label} had buried {whom} since the war with {enemy.Name} began. They walked there alone, sat down beside the well, and said that they would stay until somebody talked to them. On the third day {host.Label} brought out a second chair",
                        $"{c.Label} had buried {whom} since the war with {enemy.Name} began. They went to {host.Label}, put {(lost.Count == 1 ? lost[0].Name + "'s cap" : "the caps")} on the table, and asked how many more there were going to be. {host.Name} had some caps, too"), 3);
                    _sim.Diplomacy.TalkIntoPeace(war);
                });
                return;
            }
        }

        private void OldEnemies(Moments m, Creature c, Settlement village)
        {
            var scar = Ends.Find(LooseEndKind.Scar, c);
            var o = scar == null ? null : Living(scar.Other);
            if (scar != null && o != null && Now - scar.Since > Year && InPeace(c, o) && Within(c, o) && _sim.War.BandOf(o) == null)
            {
                var theirs = Ends.Find(LooseEndKind.Scar, o, c);
                m.Add("scars", theirs != null ? 7f : 4f, () =>
                {
                    Ends.Remove(scar);
                    Ends.Remove(theirs);
                    Both(c, o, 60f);
                    string where = BattleOf(c, o)?.DefenderName is string name ? $" {Span(Now - scar.Since)} after the battle for {name}" : "";
                    Say("scars", c, theirs != null
                        ? Fresh("scars of both", $"{From(c)} and {From(o)} sat down at the same table{where}, and began to compare scars. It took them half the evening to find out that they had given each other the best ones",
                            $"{From(c)} and {From(o)} have a bet about whose scar is longer, since they gave them to each other. They measured{where}, with a piece of string, and had to call for a longer piece")
                        : Fresh("scars", $"{From(c)} went up to {From(o)}{where}, rolled up a sleeve, and said, \"That was you.\" {o.Name} had a good look, and said that they had been aiming at somebody else",
                            $"{From(o)} asked {From(c)}{where} where they had got that scar. {c.Name} looked at them until they remembered",
                            $"{From(c)} showed {From(o)} the scar that they had from them, and said that it had never healed properly. {o.Name} came back the next day with some ointment",
                            $"{From(c)} limps when it rains, ever since they met {From(o)} in battle. Today it rained, and it was {o.Name} who gave them an arm"));
                });
            }

            var debt = Ends.Find(LooseEndKind.LifeDebt, c);
            var saviour = debt == null ? null : Living(debt.Other);
            if (debt != null && saviour != null && Now - debt.Since > Year && Within(c, saviour))
            {
                bool wasEnemy = BattleOf(c, saviour)?.WereOpposed(c.Id, saviour.Id) ?? saviour.SettlementId != c.SettlementId;
                var home = _sim.Settlements.Get(saviour.SettlementId);
                if (wasEnemy && home != null && home != village && InPeace(c, saviour)) m.Add("paid back", 6f, () =>
                {
                    Ends.Remove(debt);
                    saviour.Relationships.Adjust(c.Id, 50f, Now);
                    string note = debt.Thing switch { "hat" => "For the hat", "boots" => "I have new boots now", _ => "For telling me to lie still" };
                    _sim.Diplomacy.Ledger.Between(village.Id, home.Id).AdjustTrust(6f);
                    _sim.Diplomacy.GiveFood(home, _sim.Diplomacy.TakeFood(village, 4f));
                    Say("paid back", c, Fresh("paid back",
                        $"A sack of grain was left at the door of {From(saviour)}, with a note that said \"{note}\". It is {Span(Now - debt.Since)} since {saviour.Name} let {From(c)} live",
                        $"{From(c)} walked to {home.Name}, mended the roof of {saviour.Label} without being asked, and walked home again. {saviour.Name} could have killed them once, {Span(Now - debt.Since)} ago, and had forgotten about it"));
                });
                else if (!wasEnemy && saviour.SettlementId == c.SettlementId) m.Add("still owes", 2f, () =>
                {
                    Ends.Remove(debt);
                    Both(c, saviour, 30f);
                    Say("still owes", c, Fresh("still owes",
                        $"{saviour.Label} carried {c.Label} out of a battle {Span(Now - debt.Since)} ago. Whenever {saviour.Name} wants the last piece of anything, they put a hand to their back, and groan",
                        $"{c.Label} has mended the fence of {saviour.Label}, who once carried them out of a battle, every spring since. {saviour.Name} breaks it a little each winter, so that {c.Name} will have something to do"));
                });
            }

            var taken = Ends.Find(LooseEndKind.Taken, c);
            var thief = taken == null ? null : Living(taken.Other);
            if (taken != null && thief != null && Now - taken.Since > Year / 2 && InPeace(c, thief) && Within(c, thief) && thief.WarbandId == 0) m.Add("came to ask", 6f, () =>
            {
                Ends.Remove(taken);
                bool shamed = thief.Personality.Sociability > 0.5f;
                Set(c, thief, shamed ? 5f : -20f);
                if (!shamed) { thief.Damage(thief.HitPoints * 0.3f); c.Renown += 2f; }
                string it = taken.Thing == "boots" ? "them" : "it";
                Say("came to ask", c, $"{From(c)} knocked at the door of {From(thief)}, who had taken their {taken.Thing} {Span(Now - taken.Since)} before, and asked for {it} back. " + (shamed
                    ? $"{thief.Name} had to look for a long time, and blushed the whole while, and gave them a cheese as well"
                    : $"{c.Name} came home with the {taken.Thing} and a black eye, and says that {thief.Name} has two"));
            });

            var widows = Ends.Find(LooseEndKind.Widows, c) ?? Ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Widows && l.Other == c.Id);
            var companion = widows == null ? null : Living(widows.Who == c.Id ? widows.Other : widows.Who);
            if (widows != null && companion != null && Now - widows.Since > Year && Within(c, companion) && InPeace(c, companion)) m.Add("heard laughing", 6f, () =>
            {
                Ends.Remove(widows);
                Both(c, companion, 40f);
                foreach (var x in new[] { c, companion }) x.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.5f);
                Say("heard laughing", c, $"{From(c)} and {From(companion)}, whose partners fell on different sides of the same war, visit each other every new moon. Nobody knows what they talk about. Today, for the first time in {Span(Now - widows.Since)}, somebody walking past heard them laughing");
            });
        }

        private void OldFriends(Moments m, Creature c)
        {
            var end = Ends.Find(LooseEndKind.Comrades, c) ?? Ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Comrades && l.Other == c.Id);
            var o = end == null ? null : _sim.FindCreature(end.Who == c.Id ? end.Other : end.Who);
            var battle = o == null ? null : BattleOf(c, o);
            if (end == null || o == null || battle == null || Now - end.Since < Year) return;
            bool isTheDay = Math.Abs((Now - battle.EndedTick + Year / 2) % Year - Year / 2) <= 3 * Day;
            if (!isTheDay) return;
            if (!o.IsAlive) m.Add("two cups", 8f, () =>
            {
                Ends.Remove(end);
                Sadden(c, 0.2f);
                Say("two cups", c, $"On the day of the battle for {battle.DefenderName}, {c.Label} fills two cups. {o.Label}, who was there with them, {Fate(o)} {Ago(o)}. {c.Name} drinks one, waits for a while, and then drinks the other one, too");
            });
            else if (o.SettlementId == c.SettlementId && Now - end.Since > 2 * Year && end.Thing == null) m.Add("who saved whom", 5f, () =>
            {
                end.Thing = "a drink";
                Both(c, o, 20f);
                Say("who saved whom", c, $"{c.Label} and {o.Label} have a drink together every year on the day of the battle for {battle.DefenderName}, and argue about who saved whom. Each of them is quite sure that it was the other one");
            });
        }

        private void Shame(Moments m, Creature c, Settlement village)
        {
            var end = Ends.Find(LooseEndKind.Coward, c);
            if (end == null || Now - end.Since < Year / 2) return;
            string ago = Span(Now - end.Since);
            var kind = Near(c, 14).Where(o => o.SettlementId == c.SettlementId && o.IsAdult(_sim.Clock) && !Disposition.IsKin(o, c) && o.Personality.Altruism > 0.5f && o.WarbandId == 0)
                .OrderByDescending(o => Ends.Find(LooseEndKind.Comrades, o) != null).ThenByDescending(o => o.Personality.Altruism).FirstOrDefault();
            if (kind != null) m.Add("the empty seat", 5f, () =>
            {
                Ends.Remove(end);
                Both(c, kind, 50f);
                VillageThinks(village, c, 12f);
                c.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.6f);
                Say("the empty seat", c, Fresh("the empty seat",
                    $"It is {ago} since {c.Label} ran, and the seat next to them has been empty since. Today {kind.Label} sat down in it, and asked them to pass the salt",
                    $"{kind.Label} moved over to make room for {c.Label}, who ran from a battle {ago} ago. That was all. {c.Name} stood there for so long that the food got cold",
                    $"{kind.Label} asked {c.Label} what it had been like to run. Nobody had asked in {ago}. {c.Name} told them, and it took all evening, and {kind.Name} said that they had wanted to run, too"));
            });

            var fallen = _sim.FindCreature(end.About);
            var mourner = fallen == null ? null : NextOfKin(fallen, village);
            if (fallen != null && mourner != null && mourner != c) m.Add("owned up", 6f, () =>
            {
                Ends.Remove(end);
                bool forgives = mourner.Personality.Altruism > 0.45f;
                if (forgives) Both(c, mourner, 40f); else mourner.Relationships.Adjust(c.Id, -80f, Now);
                if (!forgives) Ends.Add(LooseEndKind.Blames, mourner, c, fallen, Now);
                Say("owned up", c, $"{c.Label} told {mourner.Label} that they had run away, and that {fallen.Label}, {Word(fallen, mourner)}, had been left standing there alone. It took them {ago} to say it. " + (forgives
                    ? $"{mourner.Name} had known since the first day, and had been waiting to see whether they would" : $"{mourner.Name} thanked them for telling the truth, and has not let them past the gate since"), 3);
            });

            if (_sim.Settlements.RefugeFor(c, village) is Settlement away && c.CaravanId == 0) m.Add("somewhere else", 3f, () =>
            {
                Ends.Remove(end);
                _sim.Settlements.Resettle(c, away);
                Say("somewhere else", c, $"{c.Label}, who ran from a battle {ago} ago, has left {village.Name}, and lives in {away.Name} now. They tell everyone there that they have never fought in a battle, and it is quite true");
            });
        }

        private void Blame(Moments m, Creature c, Settlement village)
        {
            var end = Ends.Find(LooseEndKind.Blames, c);
            var o = end == null ? null : Living(end.Other); var dead = end == null ? null : _sim.FindCreature(end.About);
            if (end == null || o == null || dead == null || o.SettlementId != c.SettlementId || Now - end.Since < Year / 2) return;
            string whose = Kinship.WordFor(dead, c) == "partner" && dead.PartnerId != c.Id ? "" : $", {Word(dead, c)}";
            if (c.Personality.Altruism > 0.45f) m.Add("soup", 6f, () =>
            {
                MakeUp(end, c, o, 70f);
                Say("soup", c, Fresh("soup",
                    $"{c.Label} had blamed {o.Label} for the death of {dead.Label}{whose}, for {Span(Now - end.Since)}. Today they took them some soup. It turned out that {o.Name} had not been sleeping much, either",
                    $"{o.Label} goes to the grave of {dead.Label} when they think that nobody is looking. {c.Label}, who blames them for it, was looking. {c.Name} went over, and moved up a little, so that there was room for two"), 3);
            });
            else m.Add("says the name", 4f, () =>
            {
                VillageThinks(village, o, -7f);
                Say("says the name", c, Fresh("says the name",
                    $"Whenever {o.Label} gets up to speak in {village.Name}, {c.Label} says the name of {dead.Label}{whose}, out loud. That is all they say. {o.Name} has begun to keep it short",
                    $"{c.Label} still sets a place for {dead.Label}{whose}, and has invited {o.Label}, whom they blame, to sit across from it"));
            });
        }

        private void WhatWasNotSaid(Moments m, Creature c, Settlement village)
        {
            var lie = Ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Lie && l.Other == c.Id);
            var liar = lie == null ? null : Living(lie.Who); var dead = lie == null ? null : _sim.FindCreature(lie.About);
            if (lie != null && liar != null && dead != null && Now - lie.Since > Year) m.Add("always knew", 7f, () =>
            {
                Ends.Remove(lie);
                bool kind = c.Personality.Altruism > 0.35f;
                Both(c, liar, kind ? 50f : -60f);
                Say("always knew", c, kind
                    ? $"{c.Label} told {liar.Label} that they had always known how {dead.Label}, {Word(dead, c)}, had died. {dead.Name} had been afraid of geese. They had only wanted to see how long {liar.Name} would keep it up, and it had been {Span(Now - lie.Since)}"
                    : $"Somebody who had been there told {c.Label} how {dead.Label}, {Word(dead, c)}, had really died. {c.Name} went to {liar.Label}, who had told them something else {Span(Now - lie.Since)} ago, and asked to hear it again, slowly", 3);
            });

            var secret = Ends.Find(LooseEndKind.Traitor, c);
            var leader = secret == null ? null : Living(secret.Other);
            if (secret != null && leader != null && Now - secret.Since > Year / 2) m.Add("came out", 7f, () =>
            {
                Ends.Remove(secret);
                VillageThinks(village, c, -60f);
                leader.Relationships.Adjust(c.Id, -80f, Now);
                var away = _sim.Settlements.RefugeFor(c, village);
                string story = Fresh("came out", $"{c.Label} talks in their sleep, and the walls in {village.Name} are thin. They had seen the raiders coming, {Span(Now - secret.Since)} ago, and had told nobody",
                    $"{c.Label} had had a few, and asked {leader.Label} whether they still wondered who had been at the gate {Span(Now - secret.Since)} ago, on the day the raiders came. {leader.Name} put down their cup");
                if (away != null) _sim.Settlements.Resettle(c, away);
                Say("came out", c, story + (away != null ? $". {c.Name} lives in {away.Name} now" : $". Nobody in {village.Name} has spoken to {c.Name} since"), 3);
            });
        }

        private void Nights(Moments m, Creature c)
        {
            var battle = _battles.LastOrDefault(b => b.IsOver && b.WasThere(c.Id) && b.Fallen.Count > 0);
            if (battle == null) return;
            int killed = KilledAt(battle.DefenderId, c);
            var partner = Living(c.PartnerId);
            if (partner != null && Now - battle.EndedTick < 2 * Year && (killed > 0 || c.Kills > 0) && c.Personality.Bravery < 0.8f && Now - battle.EndedTick > Year / 4) m.Add("bad nights", 0.9f, () =>
            {
                c.Needs.TryGet(StandardNeeds.Rest)?.Satisfy(-0.4f);
                Both(c, partner, 20f);
                Say("bad nights", c, Fresh("bad nights",
                    $"{c.Label} has not slept through a single night since the battle for {battle.DefenderName}. {partner.Label}, their partner, has stopped asking, and has learned to play cards instead",
                    $"{c.Label} talks in their sleep since the battle for {battle.DefenderName}. It is always the same name, and it is not anyone from here. {partner.Label}, their partner, has not told them",
                    $"{c.Label} says that they sleep very well since {battle.DefenderName}. {partner.Label}, their partner, who lies next to them, says so too, when anyone asks",
                    $"{c.Label} walks around the village every night until the birds begin. {partner.Label} has started to come along, and says that it is good for their back",
                    $"{c.Label} gets up every night to see if the door is shut. {partner.Label}, their partner, gets up after them to see if it is, too, so that {c.Name} will not have to go again",
                    $"Somebody dropped a pan, and {c.Label}, who had been at {battle.DefenderName}, was under the table before it had stopped ringing. {partner.Label} got under it with them, and asked what was for supper"));
            });

            var child = _sim.Creatures.Near(c.Position, 14, c).Where(k => k.IsAlive && k.Species.IsSapient && k.SettlementId == c.SettlementId && !k.IsInfant(_sim.Clock) && k.AgeYears(_sim.Clock) < 13f)
                .OrderByDescending(k => c.Children.Contains(k.Id)).FirstOrDefault();
            if (child != null && Now - battle.EndedTick > Year / 2 && (killed > 0 || c.Personality.Altruism < 0.45f)) m.Add("a child asked", 0.5f, () =>
            {
                child.Relationships.Adjust(c.Id, 20f, Now);
                string whose = c.Children.Contains(child.Id) ? $"{child.Name}, {Word(child, c)}," : child.Label;
                string asked = $"{whose} asked {c.Label} how many people they had killed at {battle.DefenderName}. ";
                bool boasts = c.Personality.Altruism < 0.45f;
                string truth = NumberWords.Of(killed);
                Say("a child asked", c, asked + (boasts
                    ? killed == 0 ? Fresh("asked, none, boasts", $"{c.Name} said eleven. It was none", $"{c.Name} said that they had lost count. It was none, and they have not lost count of it",
                            $"{c.Name} told them about a very big one with a red beard. It was none, and there was nobody there with a red beard", $"{c.Name} asked them to guess, and then said that it was more. It was none")
                        : Fresh("asked, some, boasts", $"{c.Name} said {NumberWords.Of(killed * 5 + 2)}. It was {truth}", $"{c.Name} told them, with all the noises. It was {truth}, but not like that")
                    : Fresh("asked, some", $"{c.Name} said none, and went out to look at the goats. It was {truth}", $"{c.Name} asked how many they thought was a good number. {child.Name} thought about it, and said none. It was {truth}", $"{c.Name} told them, and what they had looked like, too. It was {truth}. {child.Name} has not asked again")));
            });
        }

        /// <summary>How many this person killed in battle at a village. Several villages can come to the same gate in one war, so it may be more than one battle.</summary>
        private int KilledAt(int village, Creature c) => _battles.Where(b => b.DefenderId == village && b.WasThere(c.Id))
            .Sum(b => Known(b.Fallen).Count(x => x.KilledBy == c.Id && b.WereOpposed(x.Id, c.Id)));

        // ---------------- Finding things out ----------------

        /// <summary>When someone dies, those who still owed them something, or who had once fought them, hear of it.</summary>
        private void CloseTheirAccounts(Creature dead)
        {
            var m = new List<(Creature, Moment)>();
            foreach (var end in Ends.All.Where(l => l.Other == dead.Id && l.Kind is LooseEndKind.LifeDebt or LooseEndKind.Scar).ToList())
            {
                var c = Living(end.Who);
                var battle = c == null ? null : BattleOf(c, dead);
                if (c == null || battle == null || !battle.WereOpposed(c.Id, dead.Id) || dead.KilledBy == c.Id || c.SettlementId == dead.SettlementId || Now - end.Since < Year || !Within(c, dead)) continue;
                var one = new Moments();
                one.Add("a stranger at the grave", 6f, () =>
                {
                    Sadden(c, 0.2f);
                    foreach (var k in _sim.LivingKin(dead)) k.Relationships.Adjust(c.Id, 25f, Now);
                    string name = _sim.Settlements.Get(c.SettlementId)?.Name ?? "far away";
                    Say("a stranger at the grave", c, $"Someone from {name} stood at the back when {dead.Label} was buried. It was {c.Label}. When the family asked how they had known {dead.Name}, they said that they had " + (end.Kind == LooseEndKind.LifeDebt
                        ? $"met once, at {battle.DefenderName}, and that {dead.Name} had been very kind" : $"met once, at {battle.DefenderName}, and rolled up a sleeve to show them where"), 3);
                });
                m.AddRange(With(c, one));
            }
            Tell(m);
            Ends.RemoveAll(l => l.Other == dead.Id && l.Kind is LooseEndKind.LifeDebt or LooseEndKind.Scar or LooseEndKind.Taken or LooseEndKind.Blames or LooseEndKind.Widows);
        }

        /// <summary>The last battle in which both of them were.</summary>
        private BattleRecord? BattleOf(Creature a, Creature b) => _battles.LastOrDefault(x => x.WasThere(a.Id) && x.WasThere(b.Id));

        private bool InPeace(Creature a, Creature b) => a.SettlementId == b.SettlementId || a.SettlementId != 0 && b.SettlementId != 0 && !_sim.Diplomacy.Ledger.AtWar(a.SettlementId, b.SettlementId);
    }
}
