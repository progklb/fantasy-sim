using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;

namespace FantasySim.Simulation.Lore
{
    /// <summary>Something between people that is not over yet.</summary>
    public enum LooseEndKind
    {
        /// <summary>Who is unfaithful with Other, and About is their partner. Known once About has found out.</summary>
        Affair,
        /// <summary>Who is the child of Other, but was raised as the child of About. Known if About has always known.</summary>
        Parentage,
        /// <summary>Who wants Other to answer for the death of About. Not known if nobody has told Who yet.</summary>
        Vow,
        /// <summary>Who loves Other, who married About.</summary>
        Flame,
        /// <summary>Who and Other, their parent, no longer speak because of About.</summary>
        Estranged,
        /// <summary>Who has buried their partner, Other.</summary>
        Widowed,
        /// <summary>Who was taken in by Other after the death of About.</summary>
        Adopted,
        /// <summary>Who will not accept Other, who took the place of About.</summary>
        Stepchild,
        /// <summary>Who and Other stay together only until About, their youngest, has grown up.</summary>
        UntilGrown,
        /// <summary>Who and Other were partners once.</summary>
        Parted,
        /// <summary>Who was an only child until Other came along.</summary>
        Jealous,
        /// <summary>Who is expecting the child of About, and Other has promised to raise it.</summary>
        Claimed,
        /// <summary>Who did not want Other to march, and gave or did them something. See <see cref="LooseEnd.Thing"/>.</summary>
        Begged,
        /// <summary>Who let Other, their partner, go to war without a kind word.</summary>
        Unsaid,
        /// <summary>Who has promised About to bring Other home from the war.</summary>
        BringHome,
        /// <summary>Who will give Other an answer when they are back from the war.</summary>
        Betrothed,
        /// <summary>Who gets the axe of Other if Other does not come home, and the other way round.</summary>
        Wager,
        /// <summary>Who cheered loudest when Other declared war.</summary>
        Boasted,
        /// <summary>Who and Other are on different sides, and will not hurt each other.</summary>
        Truce,
        /// <summary>Who is alive because of Other, a friend or an enemy.</summary>
        LifeDebt,
        /// <summary>Who has a scar from Other.</summary>
        Scar,
        /// <summary>Other took something from Who when they were lying on the ground. See <see cref="LooseEnd.Thing"/>.</summary>
        Taken,
        /// <summary>Who ran from a battle that Other led. About fell in it.</summary>
        Coward,
        /// <summary>Who and Other fought side by side.</summary>
        Comrades,
        /// <summary>Who blames Other for the death of About.</summary>
        Blames,
        /// <summary>Who told Other that About had died bravely, which is not how it was.</summary>
        Lie,
        /// <summary>Who saw the enemy coming and did not say so, to spite Other. Not known until it comes out.</summary>
        Traitor,
        /// <summary>Who and Other buried their partners after the same war, on different sides.</summary>
        Widows,
        /// <summary>Who led a village, the <see cref="LooseEnd.Thing"/>, until Other took their place, and has not forgiven it.</summary>
        Ousted,
        /// <summary>Who was given food by Other when there was none left.</summary>
        FedBy,
        /// <summary>Who asked Other for food when there was none left, and was turned away.</summary>
        TurnedAway,
        /// <summary>Who left their village, the <see cref="LooseEnd.Thing"/>, because of Other. See <see cref="LooseEnd.Reason"/>.</summary>
        Left,
        /// <summary>Who was sent away from their village, the <see cref="LooseEnd.Thing"/>, when Other led it. See <see cref="LooseEnd.Reason"/>.</summary>
        Banished,
    }

    public sealed class LooseEnd
    {
        public LooseEndKind Kind { get; }
        public EntityId Who { get; }
        public EntityId Other { get; }
        public EntityId About { get; }
        public long Since { get; }
        public bool IsKnown { get; internal set; }
        /// <summary>What it is about, if it is a thing, for example "boots".</summary>
        public string? Thing { get; internal set; }
        /// <summary>Why, if that needs saying, to go after the word "because".</summary>
        public string? Reason { get; internal set; }

        public LooseEnd(LooseEndKind kind, EntityId who, EntityId other, EntityId about, long since, bool isKnown)
        { Kind = kind; Who = who; Other = other; About = about; Since = since; IsKnown = isKnown; }
    }

    /// <summary>Everything between people that still has to come to an end, the oldest first.</summary>
    public sealed class LooseEnds
    {
        private readonly List<LooseEnd> _all = new List<LooseEnd>();

        public IReadOnlyList<LooseEnd> All => _all;

        internal LooseEnd Add(LooseEndKind kind, Creature who, Creature other, Creature? about, long now, bool isKnown = true)
        {
            var end = Find(kind, who, other);
            if (end != null) return end;
            end = new LooseEnd(kind, who.Id, other.Id, about?.Id ?? EntityId.None, now, isKnown);
            _all.Add(end);
            return end;
        }

        public LooseEnd? Find(LooseEndKind kind, Creature who, Creature? other = null)
            => _all.FirstOrDefault(e => e.Kind == kind && e.Who == who.Id && (other == null || e.Other == other.Id));

        /// <summary>The same, whichever of the two it began with.</summary>
        public LooseEnd? Between(LooseEndKind kind, Creature a, Creature b) => Find(kind, a, b) ?? Find(kind, b, a);

        /// <summary>Everything that <paramref name="c"/> has a part in, whether they know it or not.</summary>
        public IEnumerable<LooseEnd> Of(Creature c) => _all.Where(e => e.Who == c.Id || e.Other == c.Id || e.About == c.Id);

        internal void Remove(LooseEnd? end) { if (end != null) _all.Remove(end); }
        internal void RemoveAll(Predicate<LooseEnd> which) => _all.RemoveAll(which);

        /// <summary>What someone looking over a person's shoulder would know about it, from the side of <paramref name="c"/>, or null.</summary>
        internal static string? Describe(Simulation sim, LooseEnd e, Creature c)
        {
            string Name(EntityId id) => sim.FindCreature(id)?.FullName ?? "someone";
            string other = Name(e.Other), about = Name(e.About);
            if (e.Who != c.Id) return e.Kind switch
            {
                LooseEndKind.Affair when e.About == c.Id && !e.IsKnown => $"Does not know about {Name(e.Who)} and {other}",
                LooseEndKind.Parentage when e.About == c.Id && !e.IsKnown => $"Does not know that {Name(e.Who)} is the child of {other}",
                LooseEndKind.BringHome when e.About == c.Id => $"Was promised that {other} would come home from the war",
                LooseEndKind.Truce when e.Other == c.Id => $"Will not raise a hand against {Name(e.Who)}, war or no war",
                LooseEndKind.Comrades when e.Other == c.Id => $"Fought side by side with {Name(e.Who)}",
                LooseEndKind.Widows when e.Other == c.Id => $"Mourns with {Name(e.Who)}, who was on the other side",
                LooseEndKind.UntilGrown when e.Other == c.Id => $"Stays with {Name(e.Who)} until {about} is grown",
                _ => null,
            };
            return e.Kind switch
            {
                LooseEndKind.Affair => e.IsKnown ? null : $"Is seeing {other} in secret",
                LooseEndKind.Parentage => $"Does not know that {other} is their parent",
                LooseEndKind.Vow => e.IsKnown ? $"Has not forgiven {other} for the death of {about}" : $"Does not know that {other} killed {about}",
                LooseEndKind.Flame => $"Loves {other} in silence",
                LooseEndKind.Estranged => $"Does not speak to {other}, their parent",
                LooseEndKind.Widowed => $"Mourns {other}",
                LooseEndKind.Adopted => $"Was taken in by {other}",
                LooseEndKind.Stepchild => $"Will not accept {other} in the place of {about}",
                LooseEndKind.UntilGrown => $"Stays with {other} until {about} is grown",
                LooseEndKind.Parted => $"Was married to {other} once",
                LooseEndKind.Begged => $"Did not want {other} to go to war",
                LooseEndKind.Unsaid => $"Did not say goodbye to {other}",
                LooseEndKind.BringHome => $"Has promised to bring {other} home from the war",
                LooseEndKind.Betrothed => $"Will give {other} an answer after the war",
                LooseEndKind.Boasted => "Cheered loudest for the war",
                LooseEndKind.Truce => $"Will not raise a hand against {other}, war or no war",
                LooseEndKind.LifeDebt => $"Is alive because of {other}",
                LooseEndKind.Scar => $"Has a scar from {other}",
                LooseEndKind.Taken => $"Wants the {e.Thing} back that {other} took",
                LooseEndKind.Coward => "Ran from a battle",
                LooseEndKind.Comrades => $"Fought side by side with {other}",
                LooseEndKind.Blames => $"Blames {other} for the death of {about}",
                LooseEndKind.Lie => $"Has not told {other} how {about} really died",
                LooseEndKind.Traitor => "Saw the enemy coming, and has told nobody",
                LooseEndKind.Widows => $"Mourns with {other}, who was on the other side",
                LooseEndKind.Ousted => $"Has not forgiven {other} for taking their place as the leader of {e.Thing}",
                LooseEndKind.FedBy => $"Was fed by {other} when there was no food",
                LooseEndKind.TurnedAway => $"Was turned away by {other} when there was no food",
                LooseEndKind.Left => $"Left {e.Thing}, because {e.Reason}",
                LooseEndKind.Banished => $"Was sent away from {e.Thing}, because {e.Reason}",
                LooseEndKind.Jealous => $"Would like to give {other} back",
                _ => null,
            };
        }
    }
}
