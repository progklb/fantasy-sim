using System;
using System.Collections.Generic;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation
{
    /// <summary>Something that someone has done to another, and that is still between them.</summary>
    public readonly struct Harm
    {
        public readonly EntityId By;
        /// <summary>The village that sent them away, if that is what happened, or 0 if it was only between two people.</summary>
        public readonly int BanishedFrom;
        /// <summary>What was done, to follow the name of whoever did it ("gave them a scar in battle"), or why they were sent away ("they had stolen food").</summary>
        public readonly string What;
        public readonly long Tick;
        public Harm(EntityId by, string what, long tick, int banishedFrom = 0) { By = by; What = what; Tick = tick; BanishedFrom = banishedFrom; }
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

        /// <summary>What others have done to someone that they have neither forgotten nor settled.</summary>
        IEnumerable<Harm> HarmsDoneTo(Creature c);

        /// <summary>How much more, or less, a village wants to send food to another because of the past. 0 if nothing lies between them.</summary>
        float Goodwill(Settlement giver, Settlement hungry);

        /// <summary>A village keeps its food from a hungry neighbour. Returns how that is told, without the full stop.</summary>
        string RefuseFood(Settlement hungry, Settlement hoarder);

        /// <summary>
        /// A village sends someone away for good. <paramref name="reason"/> follows the word "because". Returns false if nothing was done, and otherwise
        /// also the village that took them in, or null if none would.
        /// </summary>
        bool Banish(Creature c, Creature leader, Settlement village, string reason, out Settlement? refuge);

        /// <summary>A village no longer minds if someone comes back whom it had sent away.</summary>
        void Pardon(Creature c, Settlement village);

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
        public virtual IEnumerable<Harm> HarmsDoneTo(Creature c) => Array.Empty<Harm>();
        public virtual float Goodwill(Settlement giver, Settlement hungry) => 0f;
        public virtual string RefuseFood(Settlement hungry, Settlement hoarder) => $"{hungry.Name} is starving, and {hoarder.Name} will not share its full larders";
        public virtual bool Banish(Creature c, Creature leader, Settlement village, string reason, out Settlement? refuge) { refuge = null; return false; }
        public virtual void Pardon(Creature c, Settlement village) { }
        public virtual void Betray(Creature cheat, Creature lover, Creature jilted) { }
        public virtual Creature? WhoRaises(Creature mother, Creature? father, Creature child) => father;
        public virtual Creature? Guardian(Creature child) => null;
        public virtual Creature? HeroToNameAfter(Creature child) => null;
        public virtual Creature? NameAfterKin(Creature child, Creature mother, Creature? raiser) => null;
    }
}
