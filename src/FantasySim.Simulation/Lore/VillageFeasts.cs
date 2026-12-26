using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>Feasts bring everyone to the same place, also those who would rather not meet. Who came and who did not is how it really was.</summary>
    public sealed partial class VillageStories
    {
        /// <summary>True if someone will not go to a feast, because of who else will be there.</summary>
        internal bool StaysAway(Creature c, Settlement village)
        {
            foreach (var l in Ends.All)
            {
                if (l.Kind == LooseEndKind.Ousted && l.Who == c.Id && l.Other == village.LeaderId) return true;
                if (l.Kind == LooseEndKind.Vow && l.Other == c.Id && l.IsKnown && c.Personality.Bravery < 0.6f && _sim.Creatures.Get(l.Who)?.SettlementId == village.Id) return true;
            }
            return false;
        }

        private void OnRite(RiteHeldEvent e)
        {
            var village = e.Settlement;
            var guests = e.Gathering.Attendees.Select(id => _sim.Creatures.Get(id)).OfType<Creature>().Where(c => c.IsAlive && !c.IsInfant(_sim.Clock)).OrderBy(c => c.Id).ToList();
            var absent = Residents(village).Where(c => c.IsAdult(_sim.Clock) && IsAround(c) && !guests.Contains(c) && c.Position.StepsTo(village.Center) <= 20).ToList();
            string rite = e.Gathering.Rite.Subject, feast = $"the {rite} in {village.Name}";
            var possible = new List<(Creature, Moment)>();
            void Add(Creature who, string key, float weight, Action happen) => possible.Add((who, new Moment(key, weight, true, happen)));
            void SayIt(string key, Creature about, string story, int importance = 2) => Publish(key, village, about, story, importance, "RiteHeld");

            Meetings(village, guests, absent, feast, Add, SayIt);
            switch (rite)
            {
                case Rites.DayOfTheDead: OnTheDayOfTheDead(village, guests, absent, Add, SayIt); break;
                case Rites.HarvestFeast: AtTheHarvestFeast(village, guests, Add, SayIt); break;
                case Rites.MidwinterVigil: AtTheVigil(village, guests, Add, SayIt); break;
                case Rites.SpringDance: AtTheDance(village, guests, Add, SayIt); break;
                case Rites.Trial: if (Compete(village, guests, SayIt)) return; break;
            }
            Tell(possible);
        }

        private delegate void Offer(Creature who, string key, float weight, Action happen);
        private delegate void Told(string key, Creature about, string story, int importance = 2);

        private void Meetings(Settlement village, List<Creature> guests, List<Creature> absent, string feast, Offer add, Told say)
        {
            var leader = LeaderOf(village);
            foreach (var c in absent)
            {
                var ousted = Ends.Find(LooseEndKind.Ousted, c);
                if (ousted != null && leader != null && ousted.Other == leader.Id && guests.Contains(leader)) add(c, "stayed away", 7f, () =>
                {
                    leader.Relationships.Adjust(c.Id, -20f, Now);
                    leader.Renown = Math.Max(0f, leader.Renown - 1f);
                    say("stayed away", c, Fresh("stayed away", $"{c.Label} did not come to {feast}, because {leader.Label}, who had taken their place as leader, was there",
                        $"{c.Label} used to open {feast}. This time {leader.Label} did, who had taken their place, and {c.Name} stayed at home", $"There was an empty seat at {feast}. {c.Label} would not sit at the same table as {leader.Label}, who had taken their place as leader"));
                });
            }
            var grown = guests.Where(c => c.IsAdult(_sim.Clock)).ToList();
            for (int i = 0; i < grown.Count; i++)
                for (int j = i + 1; j < grown.Count; j++)
                {
                    var (x, y) = grown[i].Personality.Altruism <= grown[j].Personality.Altruism ? (grown[i], grown[j]) : (grown[j], grown[i]);
                    float worst = Math.Max(x.Relationships.Opinion(y.Id), y.Relationships.Opinion(x.Id));
                    if (worst > -15f || Disposition.IsKin(x, y) || Ends.Between(LooseEndKind.Vow, x, y) != null) continue;
                    if (x.Personality.Altruism + y.Personality.Altruism > 0.9f) add(y, "made peace", 4f, () =>
                    {
                        Ends.RemoveAll(l => IsOurs(l.Kind) && (l.Who == x.Id && l.Other == y.Id || l.Who == y.Id && l.Other == x.Id));
                        Set(x, y, 25f);
                        Set(y, x, 25f);
                        say("made peace", y, Fresh("made peace", $"{x.Label} and {y.Label}, who could not stand each other, sat down at the same table at {feast}, and made peace", $"At {feast}, {y.Label} went over to {x.Label}, whom they could not stand, and offered them a drink. They have made peace"));
                    });
                    else if (Reason(x, y) is string because && x.Personality.Aggression > 0.55f) add(x, "came to blows", 4f, () =>
                    {
                        y.Damage(y.HitPoints * 0.2f);
                        Set(y, x, -70f);
                        VillageThinks(village, x, -6f);
                        say("came to blows", x, Fresh("came to blows", $"At {feast}, {x.Label} hit {y.Label}, {because}, in front of everyone", $"It took four people to hold {x.Label} back at {feast}. They had gone for {y.Label}, {because}",
                            $"{x.Label} and {y.Label}, {because}, ended up on the ground at {feast}, and half of the food with them"));
                    });
                }
        }

        /// <summary>What <paramref name="x"/> has against <paramref name="y"/>, if it is something that can be told.</summary>
        private string? Reason(Creature x, Creature y)
            => Ends.Find(LooseEndKind.Ousted, x, y) != null ? "who had taken their place as leader"
                : Ends.Find(LooseEndKind.TurnedAway, x, y) is LooseEnd no ? $"who had refused them food {Span(Now - no.Since)} ago"
                : Ends.Find(LooseEndKind.Blames, x, y) is LooseEnd blame && _sim.FindCreature(blame.About) is Creature dead ? $"whom they blame for the death of {dead.Label}"
                : null;

        private void OnTheDayOfTheDead(Settlement village, List<Creature> guests, List<Creature> absent, Offer add, Told say)
        {
            var lost = guests.Where(c => c.IsAdult(_sim.Clock)).Select(c => (Who: c, Dead: _sim.LostKin(c).FirstOrDefault(d => d.DeathTick > 0 && Now - d.DeathTick < 3 * Year))).Where(x => x.Dead != null).ToList();
            foreach (var (g, d) in lost)
            {
                var dead = d!;
                string whom = $"{dead.Label}, their {Kinship.WordFor(dead, g)}";
                var killer = _sim.Creatures.Get(dead.KilledBy);
                if (killer != null && killer != g && killer.IsAlive && killer.Species.IsSapient && killer.SettlementId == village.Id && !Disposition.IsKin(killer, g))
                {
                    if (absent.Contains(killer)) add(g, "killer at home", 10f, () =>
                    {
                        VillageThinks(village, killer, -8f);
                        killer.Renown = Math.Max(0f, killer.Renown - 2f);
                        say("killer at home", g, Fresh("killer at home", $"On the day of the dead, {g.Label} spoke about {whom}, in front of all of {village.Name}. {killer.Label}, who had killed {dead.Name}, stayed at home",
                            $"All of {village.Name} came to the day of the dead, except for {killer.Label}. {g.Label} said out loud why: {killer.Name} had killed {whom}"), 3);
                    });
                    else if (guests.Contains(killer) && g.Personality.Altruism > 0.5f) add(g, "killer forgiven", 8f, () =>
                    {
                        Ends.RemoveAll(l => l.Kind == LooseEndKind.Vow && l.Who == g.Id && l.Other == killer.Id);
                        Set(g, killer, 5f);
                        killer.Relationships.Adjust(g.Id, 40f, Now);
                        say("killer forgiven", g, $"{killer.Label}, who had killed {dead.Label}, came to the day of the dead in {village.Name}, and asked {g.Label}, {Whose(dead, g)}, to forgive them. {g.Name} did", 3);
                    });
                    else if (guests.Contains(killer)) add(g, "killer sent home", 8f, () =>
                    {
                        g.Relationships.Adjust(killer.Id, -40f, Now);
                        VillageThinks(village, killer, -8f);
                        say("killer sent home", g, $"{killer.Label}, who had killed {dead.Label}, came to the day of the dead in {village.Name}. {g.Label}, {Whose(dead, g)}, told them to go home, and they went", 3);
                    });
                }
                foreach (var (h, d2) in lost)
                {
                    if (h.Id.Value <= g.Id.Value || d2 == dead || d2!.CauseOfDeath != dead.CauseOfDeath || dead.CauseOfDeath == "old age" || Disposition.IsKin(h, g)) continue;
                    add(g, "mourned together", 2f, () =>
                    {
                        foreach (var (x, y) in new[] { (g, h), (h, g) }) { x.Relationships.Adjust(y.Id, 45f, Now); x.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.4f); }
                        say("mourned together", g, $"{dead.Label} and {d2.Label} {(Fate(dead).StartsWith("was ") ? "were both " + Fate(dead).Substring(4) : "both " + Fate(dead))}. On the day of the dead, {g.Label}, {Whose(dead, g)}, and {h.Label}, {Whose(d2, h)}, sat together until late, and they have been friends since");
                    });
                }
            }
        }

        /// <summary>What <paramref name="of"/> was to the dead, for example "the partner of Gima".</summary>
        private static string Whose(Creature dead, Creature of) => $"the {Kinship.WordFor(of, dead)} of {dead.Name}";

        private void AtTheHarvestFeast(Settlement village, List<Creature> guests, Offer add, Told say)
        {
            var leader = LeaderOf(village);
            var hungriest = guests.Where(c => c != leader).OrderBy(c => c.Needs.Satisfaction(StandardNeeds.Hunger)).ThenBy(c => c.Id).FirstOrDefault();
            if (!IsStarving(village) || leader == null || hungriest == null || !guests.Contains(leader) || leader.Personality.Altruism < 0.45f) return;
            add(leader, "poor harvest", 5f, () =>
            {
                leader.Needs.TryGet(StandardNeeds.Hunger)?.Satisfy(-0.15f);
                _sim.Life.Feed(hungriest, 0.5f);
                hungriest.Relationships.Adjust(leader.Id, 35f, Now);
                leader.Renown += 2f;
                say("poor harvest", leader, Fresh("poor harvest", $"There was not enough to eat at the harvest feast in {village.Name} this year. {leader.Label}, who leads the village, gave their own share to {hungriest.Label}",
                    $"{leader.Label}, who leads {village.Name}, ate nothing at the harvest feast, because the stores were nearly empty. {hungriest.Label} got their share", $"The harvest feast in {village.Name} was a small one this year. {leader.Label}, who leads the village, went without, so that {hungriest.Label} could eat"));
            });
        }

        private void AtTheVigil(Settlement village, List<Creature> guests, Offer add, Told say)
        {
            foreach (var c in guests.Where(c => c.IsAdult(_sim.Clock) && c.PartnerId.IsNone && _sim.LivingKin(c).Count == 0 && _sim.LostKin(c).Count > 0))
            {
                var host = guests.Where(h => h != c && h.IsAdult(_sim.Clock) && h.Personality.Altruism > 0.5f && _sim.LivingKin(h).Any(guests.Contains) && !Disposition.IsKin(h, c) && h.Relationships.Opinion(c.Id) > -10f)
                    .OrderByDescending(h => h.Relationships.Opinion(c.Id)).ThenBy(h => h.Id).FirstOrDefault();
                if (host != null) add(c, "not alone", 4f, () =>
                {
                    foreach (var k in _sim.LivingKin(host).Append(host)) { k.Relationships.Adjust(c.Id, 25f, Now); c.Relationships.Adjust(k.Id, 40f, Now); }
                    c.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.6f);
                    say("not alone", c, $"{c.Label} has no family left. {host.Label} asked them to keep the midwinter vigil in {village.Name} with theirs");
                });
            }
        }

        private void AtTheDance(Settlement village, List<Creature> guests, Offer add, Told say)
        {
            var free = guests.Where(c => c.IsAdult(_sim.Clock) && c.PartnerId.IsNone).ToList();
            foreach (var c in free)
            {
                var other = free.Where(o => Suits(o, c) && o.Relationships.Opinion(c.Id) > 0f).OrderByDescending(o => c.Relationships.Opinion(o.Id)).ThenBy(o => o.Id).FirstOrDefault();
                if (other == null) continue;
                var widowed = Ends.Find(LooseEndKind.Widowed, c);
                var first = widowed == null ? null : _sim.FindCreature(widowed.Other);
                add(c, "asked to dance", first != null ? 4f : 1.5f, () =>
                {
                    foreach (var (x, y) in new[] { (c, other), (other, c) }) x.Relationships.Adjust(y.Id, 35f, Now);
                    say("asked to dance", c, $"{c.Label}{(first == null ? "" : $", who buried {first.Label} {Span(Now - widowed!.Since)} ago,")} asked {other.Label} to dance at the spring dance in {village.Name}. " + Fresh("dance", "They danced until the end", $"{other.Name} said yes before the question was finished", "Neither of them danced with anyone else"));
                });
            }
        }

        /// <summary>The trial of youth has a winner, and winning makes a name. Returns true if it was worth telling.</summary>
        private bool Compete(Settlement village, List<Creature> guests, Told say)
        {
            var contest = guests.Where(c => c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock)).Select(c => (Who: c, Score: c.CombatPower * _rng.Range(0.5f, 1.5f))).OrderByDescending(x => x.Score).ThenBy(x => x.Who.Id).Select(x => x.Who).ToList();
            if (contest.Count < 3) return false;
            var (winner, second) = (contest[0], contest[1]);
            var last = _champions.TryGetValue(village.Id, out var id) ? _sim.FindCreature(id) : null;
            _champions[village.Id] = winner.Id;
            winner.Renown += 3f;
            bool isBeaten = last != null && last != winner && contest.Contains(last);
            if (isBeaten && last!.Personality.Altruism < 0.45f) last.Relationships.Adjust(winner.Id, -30f, Now);
            if (!isBeaten && !IsStillNews("trial")) return false;
            _timesTold["trial"] = TimesTold("trial") + 1;
            say("trial", winner, last == winner
                ? Fresh("trial again", $"{winner.Label} won the trial of youth in {village.Name} again", $"Nobody in {village.Name} could beat {winner.Label} at the trial of youth this time, either", $"{winner.Label} is still the one to beat at the trial of youth in {village.Name}. {second.Label} came closest")
                : isBeaten ? Fresh("trial beaten", $"{winner.Label} won the trial of youth in {village.Name}, and beat {last!.Label}, who had won it the last time", $"{last!.Label} had won the last trial of youth in {village.Name}. This time it was {winner.Label}",
                    $"{last!.Label} wanted to win the trial of youth in {village.Name} once more, and lost to {winner.Label}")
                : Fresh("trial", $"{winner.Label} won the trial of youth in {village.Name}, ahead of {second.Label}", $"It was close, but {winner.Label} beat {second.Label} at the trial of youth in {village.Name}", $"{village.Name} held its trial of youth. {winner.Label} won, and {second.Label} came second"));
            return true;
        }
    }
}
