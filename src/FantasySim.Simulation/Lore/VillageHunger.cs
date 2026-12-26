using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>What one village did for another when it was starving.</summary>
    public sealed class FoodMemory
    {
        /// <summary>The village that was starving.</summary>
        public int HungryId { get; }
        /// <summary>The village that had food.</summary>
        public int OtherId { get; }
        /// <summary>How often food was sent since the last refusal. Zero if it was refused.</summary>
        public int TimesFed { get; internal set; }
        public bool WasRefused => TimesFed == 0;
        public long LastTick { get; internal set; }
        /// <summary>Who last brought the food, or refused it.</summary>
        public EntityId PersonId { get; internal set; }
        /// <summary>True if the same person has brought it every time.</summary>
        public bool IsAlwaysTheSame { get; internal set; }

        internal FoodMemory(int hungry, int other) { HungryId = hungry; OtherId = other; }
    }

    /// <summary>Hunger, and what people do with the last of the food.</summary>
    public sealed partial class VillageStories
    {
        private const float FullLarder = 2f, EmptyLarder = 0.25f;

        // ---------------- Between villages ----------------

        private FoodMemory? Memory(int hungry, int other) => _food.FirstOrDefault(f => f.HungryId == hungry && f.OtherId == other);

        /// <summary>How much more, or less, <paramref name="giver"/> wants to help because of what the other once did for them.</summary>
        internal float Owes(Settlement giver, Settlement hungry) => !(Memory(giver.Id, hungry.Id) is FoodMemory past) ? 0f : past.WasRefused ? -0.35f : 0.25f;

        /// <summary>How the refusal is told. Those who were refused themselves say so.</summary>
        internal string Refuse(Settlement hungry, Settlement hoarder)
        {
            var leader = LeaderOf(hoarder);
            var past = Memory(hoarder.Id, hungry.Id);
            var memory = Memory(hungry.Id, hoarder.Id);
            if (memory == null) _food.Add(memory = new FoodMemory(hungry.Id, hoarder.Id));
            memory.TimesFed = 0;
            memory.LastTick = Now;
            memory.PersonId = leader?.Id ?? EntityId.None;
            if (leader == null) return $"{hungry.Name} is starving, and {hoarder.Name} will not share its full larders";
            if (past != null && past.WasRefused)
            {
                string story = $"{hungry.Name} is starving. {leader.Label} of {hoarder.Name} reminded them that they had refused to share their own food {Span(Now - past.LastTick)} ago, and sent nothing";
                _food.Remove(past); // now they are even
                return story;
            }
            return $"{hungry.Name} is starving. {hoarder.Name} has full larders, but {leader.Label}, who leads it, will not share them";
        }

        private void OnFoodBrought(CaravanTradedEvent e)
        {
            if (!e.Caravan.IsRelief) return;
            var memory = Memory(e.Host.Id, e.Home.Id);
            if (memory == null) _food.Add(memory = new FoodMemory(e.Host.Id, e.Home.Id));
            bool isFirst = memory.TimesFed == 0;
            memory.IsAlwaysTheSame = isFirst || memory.IsAlwaysTheSame && memory.PersonId == e.Master.Id;
            memory.TimesFed++;
            memory.LastTick = Now;
            memory.PersonId = e.Master.Id;
            e.Master.Renown += 0.5f;

            var owed = Memory(e.Home.Id, e.Host.Id);
            int times = memory.TimesFed;
            string story;
            if (owed != null && owed.WasRefused)
            {
                story = $"{e.Master.Label} brought food from {e.Home.Name} to {e.Host.Name}, where people were starving, although {e.Host.Name} had refused to feed them {Span(Now - owed.LastTick)} ago";
                _food.Remove(owed);
                _sim.Diplomacy.Ledger.Between(e.Home.Id, e.Host.Id).AdjustTrust(20f);
            }
            else if (owed != null && isFirst)
                story = $"{e.Master.Label} brought food from {e.Home.Name} to {e.Host.Name}. {Span2(Now - owed.LastTick)} ago it had been {e.Host.Name} that fed {e.Home.Name}";
            else if (isFirst) story = $"{e.Master.Label} brought food from {e.Home.Name} to {e.Host.Name}, where people were starving";
            else
            {
                story = memory.IsAlwaysTheSame ? $"{e.Master.Label} brought food from {e.Home.Name} to {e.Host.Name} {Nth(times)}" : $"{e.Home.Name} sent food to {e.Host.Name} {Nth(times)}. {e.Master.Label} led the way";
                var child = !memory.IsAlwaysTheSame ? null : Residents(e.Host).Where(c => c.AgeYears(_sim.Clock) >= 4f && c.AgeYears(_sim.Clock) < 12f && !c.IsSleeping && c.Position.StepsTo(e.Master.Position) <= 14 && !_told.Contains(Once("ran to meet", c)))
                    .OrderBy(c => c.Position.StepsTo(e.Master.Position)).ThenBy(c => c.Id).FirstOrDefault();
                if (child != null)
                {
                    _told.Add(Once("ran to meet", child));
                    child.Relationships.Adjust(e.Master.Id, 40f, Now);
                    story += $". {child.Label}, who is {Age(child)}, ran out to meet them";
                }
            }
            Publish("food brought", e.Host, e.Master, story, times == 1 || times == 5 ? 3 : 2, "CaravanTraded");
        }

        private string Span2(long ticks) => Capital(Span(ticks));

        private void OnWar(WarDeclaredEvent e)
        {
            var memory = Memory(e.Attacker.Id, e.Defender.Id);
            if (memory == null || memory.WasRefused) return;
            var grateful = Residents(e.Attacker).Where(c => c != e.Leader && c.IsAdult(_sim.Clock) && c.Personality.Altruism > 0.5f && !Disposition.IsKin(c, e.Leader)).OrderByDescending(c => c.Personality.Altruism).ThenBy(c => c.Id).FirstOrDefault();
            _food.Remove(memory);
            if (grateful == null) return;
            grateful.Relationships.Adjust(e.Leader.Id, -40f, Now);
            e.Leader.Renown = Math.Max(0f, e.Leader.Renown - 3f);
            Publish("bit the hand", e.Attacker, grateful, $"{grateful.Label} was against it, and reminded everyone that {e.Defender.Name} had sent them food {Span(Now - memory.LastTick)} ago", 3, "WarDeclared", isAddition: true);
        }

        // ---------------- Between neighbours ----------------

        private bool IsStarving(Settlement village) => village.Population >= 4 && village.StoredFood < village.Population * 0.5f;

        private Structure? HomeOf(Creature c) => _sim.World.Structures.Get(c.HomeId) is Structure s && s.IsComplete ? s : null;
        private float LarderOf(Creature c) => HomeOf(c)?.StoredFood ?? 0f;
        private bool HasNothing(Creature c) => LarderOf(c) < EmptyLarder && c.Inventory.Food < EmptyLarder && c.Needs.Satisfaction(StandardNeeds.Hunger) < 0.45f;

        /// <summary>Moves half of what one household has left to somebody who has nothing.</summary>
        private void Share(Creature from, Creature to)
        {
            float food = HomeOf(from)!.WithdrawFood(LarderOf(from) / 2f);
            float eaten = Math.Min(food, 0.5f);
            _sim.Life.Feed(to, eaten);
            float left = food - eaten;
            left -= HomeOf(to)?.DepositFood(left) ?? 0f;
            if (left > 0f) to.Inventory.AddFood(left);
        }

        private void AboutFood(Moments m, Creature c, Settlement village)
        {
            float larder = LarderOf(c);
            var p = c.Personality;
            bool leads = village.LeaderId == c.Id;
            if (larder >= FullLarder)
            {
                var hungry = Near(c, 16).Where(o => o.SettlementId == village.Id && o.HomeId != c.HomeId && o.IsAdult(_sim.Clock) && IsAround(o) && !Disposition.IsKin(o, c) && HasNothing(o)).OrderBy(o => o.Needs.Satisfaction(StandardNeeds.Hunger)).ThenBy(o => o.Id).ToList();
                var poor = hungry.FirstOrDefault();
                foreach (var o in hungry) OldFavours(m, c, o);
                if (poor == null) return;
                if (leads && p.Altruism > 0.5f && IsStarving(village)) m.Add("leader shares", 6f, () =>
                {
                    Share(c, poor);
                    c.Renown += 3f;
                    VillageThinks(village, c, 10f);
                    poor.Relationships.Adjust(c.Id, 60f, Now);
                    Ends.Add(LooseEndKind.FedBy, poor, c, null, Now);
                    Say("leader shares", c, Fresh("leader shares", $"There is hardly any food left in {village.Name}. {c.Label}, who leads the village, took half of their own and carried it to {poor.Label}, who had none",
                    $"{village.Name} is running out of food. {c.Label}, who leads the village, went from house to house to see who had it worst. It was {poor.Label}, and {c.Name} gave them half of their own food",
                    $"{c.Label}, who leads {village.Name}, could still have eaten well in this famine. They gave half of it to {poor.Label}, who had nothing"), 3);
                });
                else if (leads && p.Altruism < 0.45f && IsStarving(village)) m.Add("leader hoards", 6f, () =>
                {
                    c.Renown = Math.Max(0f, c.Renown - 8f);
                    VillageThinks(village, c, -15f);
                    poor.Relationships.Adjust(c.Id, -50f, Now);
                    Say("leader hoards", c, Fresh("leader hoards", $"There is hardly any food left in {village.Name}. {poor.Label} found out that the larder of {c.Label}, who leads the village, is still full, and told everyone",
                    $"{village.Name} is starving, but {c.Label}, who leads it, is not. {poor.Label} looked through the window, saw a full larder, and told everyone",
                    $"{c.Label}, who leads {village.Name}, asked everyone to eat less, because the stores are nearly empty. {poor.Label} has seen what is in {c.Name}'s own larder, and the whole village knows it now"), 3);
                });
                else if (p.Altruism > 0.55f && Ends.Find(LooseEndKind.FedBy, poor, c) == null) m.Add("shared", 3f * p.Altruism, () =>
                {
                    Share(c, poor);
                    poor.Relationships.Adjust(c.Id, 60f, Now);
                    c.Relationships.Adjust(poor.Id, 15f, Now);
                    Ends.Add(LooseEndKind.FedBy, poor, c, null, Now);
                    Say("shared", c, Fresh("shared", $"{poor.Label} had nothing left to eat. {c.Label} gave them half of what was in their own larder", $"{c.Label} found out that {poor.Label} had not eaten properly for days, and brought them half of their own food",
                        $"{poor.Label} had nothing left to eat, and told nobody. {c.Label} noticed, and left half of their own food at the door",
                        $"{c.Label} saw {poor.Label} scrape out an empty barrel, went home, and came back with half of everything they had",
                        $"{poor.Label} had nothing left to eat. {c.Label} asked them to supper, and sent them home with a full basket",
                        $"{poor.Label} had been living on water and roots, because there was nothing else left. {c.Label} heard about it and carried a sack of food over",
                        $"There was nothing left to eat in the house of {poor.Label}. {c.Label} said that they had cooked too much, which was not so, and brought them half of it"));
                });
                else if (p.Altruism < 0.35f && Ends.Find(LooseEndKind.TurnedAway, poor, c) == null) m.Add("turned away", 3f * (1f - p.Altruism), () =>
                {
                    poor.Relationships.Adjust(c.Id, -55f, Now);
                    Ends.Add(LooseEndKind.TurnedAway, poor, c, null, Now);
                    Say("turned away", poor, Fresh("turned away", $"{poor.Label} had nothing left to eat, and asked {c.Label} for food. {c.Name} has a full larder, and said no",
                        $"{c.Label} told {poor.Label}, who had nothing left to eat, that there was no food in the house. That was a lie, and {poor.Name} could see the food from the door",
                        $"{poor.Label}, who had nothing left to eat, knocked at the door of {c.Label}. {c.Name} did not want to share any food, and did not open",
                        $"{poor.Label} was starving, and asked {c.Label} for a loaf of bread. {c.Name}, who has plenty, refused, and told them to try next door",
                        $"{poor.Label} had nothing left to eat. {c.Label} said that they should have thought of that at harvest time, and gave them nothing",
                        $"{poor.Label} offered to work for {c.Label} for a meal, because there was nothing left to eat at home. {c.Name} has a full larder, and sent them away",
                        $"{c.Label} has food for a whole season. {poor.Label}, who had none at all, asked for some of it. {c.Name} refused, and said that they had counted every loaf"));
                });
            }
        }

        /// <summary>Someone with a full larder meets someone hungry who once fed them, or once sent them away.</summary>
        private void OldFavours(Moments m, Creature c, Creature hungry)
        {
            var fed = Ends.Find(LooseEndKind.FedBy, c, hungry);
            if (fed != null) m.Add("fed in turn", 12f, () =>
            {
                Ends.Remove(fed);
                Share(c, hungry);
                foreach (var (x, y) in new[] { (c, hungry), (hungry, c) }) x.Relationships.Adjust(y.Id, 50f, Now);
                string ago = Span(Now - fed.Since) + " ago";
                Say("fed in turn", c, Fresh("fed in turn", $"{c.Label} brought food to {hungry.Label}, who had none left, and who had fed {c.Name} {ago}",
                    $"{hungry.Label} had fed {c.Label} {ago}. Now {hungry.Name} had nothing, and {c.Name} came to the door with a full basket",
                    $"{hungry.Label} had nothing left to eat. {c.Label} had not forgotten who had fed them {ago}, and gave {hungry.Name} half of their own food"));
            });
            var refused = Ends.Find(LooseEndKind.TurnedAway, c, hungry);
            if (refused == null) return;
            if (c.Personality.Altruism > 0.55f) m.Add("fed all the same", 10f, () =>
            {
                Ends.Remove(refused);
                Share(c, hungry);
                Set(hungry, c, 50f);
                Set(c, hungry, 15f);
                Say("fed all the same", c, Fresh("fed all the same", $"{hungry.Label} once turned {c.Label} away hungry. Now it was {hungry.Name} who had nothing left, and {c.Name} brought them half of their own food",
                    $"{c.Label} was once sent away hungry by {hungry.Label}, who had nothing left to eat now. {c.Name} gave them half of their own food, and did not mention it",
                    $"{hungry.Label} had nothing left to eat, but did not dare to ask {c.Label}, whom they had once turned away. {c.Name} came by with food all the same"));
            });
            else m.Add("turned away in turn", 10f, () =>
            {
                Ends.Remove(refused);
                hungry.Relationships.Adjust(c.Id, -40f, Now);
                string ago = Span(Now - refused.Since) + " ago";
                Say("turned away in turn", c, Fresh("turned away in turn", $"{hungry.Label} had nothing left to eat, and asked {c.Label} for food. {c.Name}, whom they had turned away {ago}, said no",
                    $"{c.Label} was hungry {ago}, and {hungry.Label} sent them away. Now {hungry.Name} was the one who came to ask, and {c.Name} shut the door",
                    $"{hungry.Label}, who had nothing left to eat, asked {c.Label} for help. {c.Name} reminded them of what they had said {ago}, when it was the other way round, and gave them nothing"));
            });
        }
    }
}
