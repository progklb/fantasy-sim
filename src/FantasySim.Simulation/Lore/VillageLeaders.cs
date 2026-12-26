using System;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Groundwork.Dice;

namespace FantasySim.Simulation.Lore
{
    /// <summary>Who leads and why, and what becomes of those who had to make way.</summary>
    public sealed partial class VillageStories
    {
        private void OnLeader(LeaderChangedEvent e)
        {
            var village = e.Settlement;
            var (now, before) = (e.Leader, e.Previous);
            long since = _leadsSince.TryGetValue(village.Id, out long t) ? t : village.FoundedTick;
            _leadsSince[village.Id] = Now;
            if (before == null)
            {
                _told.Add($"leader:{village.Id}:{now.Id.Value}:"); // the first leader, who may well come back
                return;
            }

            var back = Ends.Find(LooseEndKind.Ousted, now);
            bool isBack = back != null && back.Other == before.Id && back.Thing == village.Name;
            Ends.RemoveAll(l => l.Kind == LooseEndKind.Ousted && l.Thing == village.Name && (l.Who == now.Id || l.Other == before.Id));

            bool isThere = before.IsAlive && before.SettlementId == village.Id;
            string term = $"leader:{village.Id}:{now.Id.Value}:";
            string again = _told.Any(t => t.StartsWith(term, StringComparison.Ordinal)) ? " again" : "";
            bool isNews = _told.Add($"leader:{village.Id}:{now.Id.Value}:{before.Id.Value}");
            bool isProud = isThere && before.Relationships.Opinion(now.Id) < 50f && !Disposition.IsKin(before, now) && (before.Personality.Aggression + 1f - before.Personality.Altruism > 1.05f || before.Relationships.Opinion(now.Id) < -20f);
            if (isProud)
            {
                Ends.Add(LooseEndKind.Ousted, before, now, null, Now).Thing = village.Name;
                Set(before, now, Math.Min(-25f, before.Relationships.Opinion(now.Id) - 45f));
            }
            bool isUsurper = !before.IsAlive && before.KilledBy == now.Id && Now - before.DeathTick < 3 * Day;
            if (!isNews && !isBack && !isUsurper) return;

            string why = Why(village, now, isThere ? before : null);
            string story;
            if (isBack) story = $"{now.Label} leads {village.Name} again, {Span(Now - back!.Since)} after {before.Label} took their place";
            else if (!before.IsAlive && Now - before.DeathTick < 3 * Day)
                story = Disposition.IsKin(now, before) ? $"After the death of {before.Label}, their {Kinship.WordFor(before, now)}, {now.Label} became the leader of {village.Name}{again}"
                    : isUsurper ? $"The people of {village.Name} chose {now.Label}, who had killed {before.Label}, as their leader{again}"
                    : $"After the death of {before.Label}, the people of {village.Name} chose {now.Label} as their leader{again}{why}";
            else story = $"The people of {village.Name} chose {now.Label} as their leader{again}{why}";
            if (isThere)
            {
                string led = Now - since >= Day * 7 && !isBack ? $", who had led them for {Span(Now - since)}," : "";
                if (isProud) story += ". " + Fresh("proud", $"{before.Label}{led} has not forgiven {now.Name} for it", $"{before.Label}{led} was so angry about losing that they left before the meeting was over",
                    $"{before.Label}{led} says that it was not a fair choice", $"{before.Label}{led} is angry with {now.Name}, and has not said a word to them since", $"{before.Label}{led} is angry about losing the leadership, and tells everyone so");
                else if (before.Personality.Altruism > 0.6f && !Disposition.IsKin(before, now))
                {
                    before.Relationships.Adjust(now.Id, 25f, Now);
                    now.Relationships.Adjust(before.Id, 35f, Now);
                    story += ". " + Fresh("gracious", $"{before.Label}{led} was the first to congratulate them", $"{before.Label}{led} wished them luck, and meant it",
                        $"{before.Label}{led} says that the village has chosen well", $"{before.Label}{led} has offered to help them");
                }
                else if (led != "") story += ". " + Fresh("until then", $"Until then they had been led by {before.Label}", $"{before.Label}{led} went back to being a neighbour like any other",
                    $"{now.Name} takes over from {before.Label}{led.TrimEnd(',')}", $"{before.Label}{led} made no trouble about it");
            }
            Publish("chosen", village, now, story, isProud || isBack || isUsurper ? 3 : 2, "LeaderChanged");
        }

        /// <summary>For example ", because nobody there is better known". Empty if there is no good reason to give.</summary>
        private string Why(Settlement village, Creature now, Creature? before)
        {
            var standing = _sim.Settlements.StandingOf(village, now);
            var other = before != null ? _sim.Settlements.StandingOf(village, before) : _sim.Settlements.Standings(village).Where(s => s.Who != now).Select(s => (Standing?)s).FirstOrDefault();
            string calling = now.Calling.ToString().ToLowerInvariant();
            return standing.ReasonOver(other) switch
            {
                StandingReason.Renown when DeedOf(now) is string deed => $", because they {deed}",
                StandingReason.Renown when _sim.Settlements.Standings(village).All(s => s.Renown <= standing.Renown)
                    => Known(now, Fresh("known", ", because nobody there is better known", ", because everyone there knows their name", ", because of all that they had done", "")),
                StandingReason.Treasure => $", because of {now.Treasure!.Name}, the {now.Treasure.Kind.ToString().ToLowerInvariant()} they carry",
                StandingReason.Support when _sim.Ambitions.SupportersOf(now).Count == 0 => ", because people are afraid of them",
                StandingReason.Support => $", because {NumberWords.Of(_sim.Ambitions.SupportersOf(now).Count)} of them had promised to follow them",
                StandingReason.Custom => $", because people there honour the {calling} above all others",
                StandingReason.Charm => Fresh("charm", ", because people like to listen to them", ", because they get on with everyone", ", because they know how to talk to people", ", because they are good at settling a quarrel", ", because it is hard to say no to them"),
                StandingReason.Experience when now.Calling > Calling.Commoner && before?.Calling == now.Calling => $", because they are the better {calling} of the two",
                StandingReason.Experience when now.Calling > Calling.Commoner && before?.Calling <= Calling.Commoner => $", because they are a {calling}, and {before.Name} is not",
                StandingReason.Experience when now.Calling > Calling.Commoner => $", because they are a better {calling} than {(before == null ? "anyone else" : before.Name + " is a " + before.Calling.ToString().ToLowerInvariant())}",
                StandingReason.Reputation when before != null && standing.Reputation <= 0f => $", because of what people had heard about {before.Name}",
                StandingReason.Reputation => ", because of what people had heard about them",
                StandingReason.Age => ", because of their age",
                _ => "",
            };
        }

        /// <summary>What made someone's name, if it was fighting other villages, or else <paramref name="plain"/>.</summary>
        private string Known(Creature c, string plain) => _sim.Fights.DeedsOf(c) is string deeds ? $", because they had {deeds}" : plain;

        /// <summary>The deed they are best known for, as it really happened, but not why they did it. Null if there is none.</summary>
        private string? DeedOf(Creature c)
            => _sim.Tales.Book.Tales.Where(t => t.HeroId == c.Id && t.TrueCount > 0).OrderByDescending(t => t.Fame).ThenBy(t => t.Id).FirstOrDefault()?.TruePhrase.Replace(" because ", "\n").Split('\n')[0];

        private void AboutTheLeader(Moments m, Creature c, Settlement village)
        {
            var end = Ends.Find(LooseEndKind.Ousted, c);
            var leader = LeaderOf(village);
            if (end == null || leader == null || end.Other != leader.Id || end.Thing != village.Name || Now - end.Since < 3 * Day) return;
            var p = c.Personality;
            string lost = $"who led {village.Name} until {leader.Label} took their place {Span(Now - end.Since)} ago", used = $"who used to lead {village.Name}";

            m.Add("undermined", 4f * (1f - p.Altruism), () =>
            {
                leader.Renown = Math.Max(0f, leader.Renown - 6f);
                VillageThinks(village, leader, -8f);
                Say("undermined", c, Fresh("undermined", $"{c.Label}, {lost}, goes from door to door and says that {leader.Name} is not fit to lead. People have begun to listen",
                    $"{c.Label}, {lost}, has been telling people about every mistake that {leader.Name} makes. {leader.Name} is not as well liked as before",
                    $"{c.Label}, {lost}, asked {leader.Name} in front of everyone what they had done for the village so far. Nobody spoke up for {leader.Name}",
                    $"Whatever goes wrong in {village.Name}, {c.Label}, {used}, says that it would not have happened before {leader.Label} took over. More and more people think so, too",
                    $"{c.Label}, {used}, laughed out loud while {leader.Label} was speaking to the village. A few others joined in",
                    $"{c.Label} still settles quarrels in {village.Name}, as if {leader.Label} had never taken their place. People have begun to go to {c.Name} first",
                    $"{c.Label}, {used}, makes fun of {leader.Label} by copying their voice at the well. People find it hard to take {leader.Name} seriously now"));
            });
            if (Now - end.Since > Year / 2) m.Add("asked for advice", 5f * leader.Personality.Altruism, () =>
            {
                Ends.Remove(end);
                Set(c, leader, 25f);
                leader.Relationships.Adjust(c.Id, 30f, Now);
                string former = Now - end.Since < Year ? used : $"who had led {village.Name} before them";
                Say("asked for advice", leader, Fresh("asked for advice", $"{leader.Label} went to {c.Label}, {former}, and asked for advice. The two are on good terms again",
                    $"{leader.Label} did not know what to do, and asked {c.Label}, {former}. It was good advice, and there is no more bad blood between them",
                    $"{c.Label}, {former}, had not spoken to {leader.Label} for {Span(Now - end.Since)}. Then {leader.Name} came and asked for advice, and {c.Name} was glad to help. The two are on good terms again"));
            });
            Leaving(m, "would not be led", 2f * p.Bravery, c, leader, village, $"they would not live under {leader.Label}, who had taken their place as leader", Fresh("had enough", $"{c.Label}, {lost}, did not want to live under {leader.Name} any longer",
                    $"{c.Label}, {lost}, could not get used to being led by them"));
            if (p.Aggression > 0.6f && p.Altruism < 0.45f && Now - end.Since > Year / 4 && leader.Position.StepsTo(c.Position) <= 20) m.Add("knife", 2.5f * p.Aggression, () =>
            {
                if (Checks.Opposed(_rng, c.Skills.Bonus(Skill.Stealth, c.Abilities) + c.AttackBonus, leader.Abilities.Modifier(Ability.Wisdom) + leader.AttackBonus))
                {
                    Ends.Remove(end);
                    _sim.Kill(leader, "slain by " + c.Label, c);
                    Publish("usurper", village, c, $"{c.Name} had led {village.Name} until {leader.Name} took their place {Span(Now - end.Since)} ago", 3, "CreatureDied", isAddition: true);
                    return;
                }
                c.Renown = 0f;
                VillageThinks(village, c, -40f);
                leader.Relationships.Adjust(c.Id, -100f, Now);
                Ends.Remove(end);
                var exile = Banish(c, leader, village, $"they had tried to kill {leader.Label}");
                Publish("knife", village, c, $"{c.Label}, {lost}, " + Fresh("knife", $"came to the house of {leader.Name} at night with a knife, and was caught",
                    $"waited for {leader.Name} behind the house with an axe, and was seen in time", $"went for {leader.Name} with a knife in front of half the village, and was held back") + ". " + (exile == null ? "The village sent them away, and no other would take them in" : $"The village sent them away, and they live in {exile.Name} now"), 3);
            });
        }
    }
}
