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
    }

    public sealed class LooseEnd
    {
        public LooseEndKind Kind { get; }
        public EntityId Who { get; }
        public EntityId Other { get; }
        public EntityId About { get; }
        public long Since { get; }
        public bool IsKnown { get; internal set; }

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
                LooseEndKind.Jealous => $"Would like to give {other} back",
                _ => null,
            };
        }
    }
}
