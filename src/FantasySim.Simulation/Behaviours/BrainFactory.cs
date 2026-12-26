using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Species;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Assembles the set of behaviours appropriate to a creature's species.</summary>
    public static class BrainFactory
    {
        public static UtilityBrain<CreatureContext> Create(Creature c)
        {
            var s = c.Species;
            var brain = new UtilityBrain<CreatureContext> { Momentum = 1.3f, RethinkInterval = 3 };

            if (c.IsUndead)
            {
                brain.Add(new AttackBehaviour());
                brain.Add(new FollowBehaviour());
                brain.Add(new ExploreBehaviour());
                brain.Add(new IdleBehaviour());
                return brain;
            }

            if (s.Has(Trait.Hoarder))
            {
                // It has a lair to go back to, and does not roam.
                brain.Add(new DragonBehaviour());
                brain.Add(new DrinkBehaviour());
                brain.Add(new SleepBehaviour());
                brain.Add(new AttackBehaviour());
                brain.Add(new HuntBehaviour());
                brain.Add(new ScavengeBehaviour());
                brain.Add(new IdleBehaviour());
                return brain;
            }

            brain.Add(new DrinkBehaviour());
            brain.Add(new SleepBehaviour());
            brain.Add(new SeekWarmthBehaviour());
            brain.Add(new FleeBehaviour());
            brain.Add(new AttackBehaviour());
            brain.Add(new CourtBehaviour());
            brain.Add(new FollowBehaviour());
            brain.Add(new ExploreBehaviour());
            brain.Add(new IdleBehaviour());
            if (s.CanEatPlants) brain.Add(new ForageBehaviour());
            if (s.CanEatMeat) { brain.Add(new HuntBehaviour()); brain.Add(new ScavengeBehaviour()); }
            if (s.Social != SocialStyle.Solitary) brain.Add(new SocializeBehaviour());

            if (s.IsSapient)
            {
                brain.Add(new JoinVillageBehaviour());
                brain.Add(new WarbandBehaviour());
                brain.Add(new CaravanBehaviour());
                brain.Add(new BanditBehaviour());
                brain.Add(new LabourBehaviour());
                brain.Add(new QuestBehaviour());
                brain.Add(new PursueBehaviour());
                brain.Add(new CelebrateBehaviour());
                brain.Add(new PrayBehaviour());
                brain.Add(new PreachBehaviour());
                brain.Add(new DesecrateBehaviour());
                brain.Add(new EatBehaviour());
                brain.Add(new GatherFoodBehaviour());
                brain.Add(new GatherWoodBehaviour());
                brain.Add(new BuildBehaviour());
                brain.Add(new StoreFoodBehaviour());
                brain.Add(new ShareFoodBehaviour());
                brain.Add(new StealBehaviour());
                brain.Add(new HealBehaviour());
                brain.Add(new ArcaneBehaviour());
            }
            return brain;
        }
    }
}
