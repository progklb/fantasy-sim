using System;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation
{
    /// <summary>The story systems that can be switched off with <see cref="SimulationConfig.Stories"/>.</summary>
    [Flags]
    public enum StorySystems
    {
        None = 0,
        /// <summary>Births, marriages, affairs and deaths.</summary>
        Families = 1,
        /// <summary>What wars do to the people in them.</summary>
        Wars = 2,
        /// <summary>Leaders, hunger, feasts and buildings.</summary>
        Villages = 4,
        All = Families | Wars | Villages,
    }

    /// <summary>
    /// Everything the core of the simulation asks of the stories. The core announces what happens as events, and this is the only way
    /// in which the past of people and villages reaches back into what it decides. <see cref="NoStories"/> has the plain answers.
    /// </summary>
    public interface IStoryInfluence
    {
        // ---------------- War ----------------

        /// <summary>True if these two have a reason of their own not to fight, whatever their villages want.</summary>
        bool WillNotFight(Creature a, Creature b);

        // ---------------- Villages ----------------

        /// <summary>True if someone will not go to a feast, because of who else will be there.</summary>
        bool StaysAway(Creature guest, Settlement village);

        /// <summary>True if someone can't live in a village, because it sent them away or because of who lives there.</summary>
        bool WontLiveIn(Creature c, Settlement village);

        /// <summary>How much more, or less, a village wants to send food to another because of the past. 0 if nothing lies between them.</summary>
        float Goodwill(Settlement giver, Settlement hungry);

        /// <summary>A village keeps its food from a hungry neighbour. Returns how that is told, without the full stop.</summary>
        string RefuseFood(Settlement hungry, Settlement hoarder);

        // ---------------- Families ----------------

        /// <summary>Someone has been with a person who is not their partner.</summary>
        void Betray(Creature cheat, Creature lover, Creature jilted);

        /// <summary>Whoever will raise a newborn with its mother. That is not always the father.</summary>
        Creature? WhoRaises(Creature mother, Creature? father, Creature child);

        /// <summary>Whoever took in a child without a mother, if anyone did.</summary>
        Creature? Guardian(Creature child);

        /// <summary>The hero of a tale whom a newborn is named after, if any.</summary>
        Creature? HeroToNameAfter(Creature child);

        /// <summary>Names a newborn after someone the family has lost, if they wish to. Returns whom.</summary>
        Creature? NameAfterKin(Creature child, Creature mother, Creature? raiser);
    }

    /// <summary>A world in which the past has no hold on anyone. Start from this to write stories of your own.</summary>
    public class NoStories : IStoryInfluence
    {
        public virtual bool WillNotFight(Creature a, Creature b) => false;
        public virtual bool StaysAway(Creature guest, Settlement village) => false;
        public virtual bool WontLiveIn(Creature c, Settlement village) => false;
        public virtual float Goodwill(Settlement giver, Settlement hungry) => 0f;
        public virtual string RefuseFood(Settlement hungry, Settlement hoarder) => $"{hungry.Name} is starving, and {hoarder.Name} will not share its full larders";
        public virtual void Betray(Creature cheat, Creature lover, Creature jilted) { }
        public virtual Creature? WhoRaises(Creature mother, Creature? father, Creature child) => father;
        public virtual Creature? Guardian(Creature child) => null;
        public virtual Creature? HeroToNameAfter(Creature child) => null;
        public virtual Creature? NameAfterKin(Creature child, Creature mother, Creature? raiser) => null;
    }
}
