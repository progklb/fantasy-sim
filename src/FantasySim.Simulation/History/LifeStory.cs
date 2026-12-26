using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;

namespace FantasySim.Simulation.History
{
    /// <summary>Everything that is known about one person, from the first day to what came after the last.</summary>
    public sealed class LifeStory
    {
        public EntityId Id { get; }
        public string Name { get; }
        /// <summary>Who this is, in a sentence or two.</summary>
        public string Summary { get; }
        /// <summary>Parents, partners and children, one line each.</summary>
        public IReadOnlyList<string> Family { get; }
        public IReadOnlyList<LifeChapter> Chapters { get; }
        /// <summary>How things stand with someone who is still alive. Empty for the dead.</summary>
        public IReadOnlyList<string> Now { get; }

        internal LifeStory(EntityId id, string name, string summary, IReadOnlyList<string> family, IReadOnlyList<LifeChapter> chapters, IReadOnlyList<string> now, double greatness)
        { Id = id; Name = name; Summary = summary; Family = family; Chapters = chapters; Now = now; Greatness = greatness; }

        public IEnumerable<LifeEvent> Events => Chapters.SelectMany(c => c.Events);
        /// <summary>The life in short: the few moments that matter most, in the order in which they happened. While someone lives, what happens next can change which ones these are.</summary>
        public IReadOnlyList<LifeEvent> Highlights => Events.Where(e => e.IsHighlight).ToList();
        /// <summary>How good a story the highlights make. Only good for comparing lives of the same world.</summary>
        public double Greatness { get; }
    }

    /// <summary>A part of a life, such as childhood.</summary>
    public sealed class LifeChapter
    {
        public string Title { get; }
        public IReadOnlyList<LifeEvent> Events { get; }
        internal LifeChapter(string title, IReadOnlyList<LifeEvent> events) { Title = title; Events = events; }
    }

    /// <summary>One thing that happened to someone, or to a treasure.</summary>
    public sealed class LifeEvent
    {
        public long Tick { get; }
        /// <summary>For example "Y4 Summer 1".</summary>
        public string Date { get; }
        /// <summary>How old they were, or null if they were dead by then, or if this is the story of a treasure.</summary>
        public int? Age { get; }
        public string Text { get; }
        /// <summary>1 = minor, 2 = notable, 3 = legendary.</summary>
        public int Importance { get; }
        /// <summary>True for the few moments that tell this story in short. The same line can be a highlight in one life and not in another.</summary>
        public bool IsHighlight { get; internal set; }
        /// <summary>What led to it, in a few sentences, if this was the moment when they found out what they want from life. Null for everything else.</summary>
        public string? Why { get; }
        /// <summary>Every name in <see cref="Text"/>, and whom or what it means, in the order in which they stand there.</summary>
        public IReadOnlyList<Mention> Mentions => _names(Text);
        /// <summary>The same for <see cref="Why"/>.</summary>
        public IReadOnlyList<Mention> WhyMentions => Why == null ? Array.Empty<Mention>() : _names(Why);

        /// <summary>The line of the chronicle that it comes from. Null for what only the biographer knows, such as moving house.</summary>
        internal ChronicleEntry? Entry { get; }

        private readonly Func<string, IReadOnlyList<Mention>> _names;

        internal LifeEvent(long tick, string date, int? age, string text, int importance, Func<string, IReadOnlyList<Mention>> names, string? why = null, ChronicleEntry? entry = null)
        { Tick = tick; Date = date; Age = age; Text = text; Importance = importance; _names = names; Why = why; Entry = entry; }
    }
}
