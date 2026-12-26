using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.Simulation.History
{
    /// <summary>Someone's part in a line of history.</summary>
    public sealed class ChronicleRole
    {
        public EntityId Who { get; }
        /// <summary>How the line is told in their own story, with {0} for the line itself. Null if it already says what they did.</summary>
        internal string? Telling { get; }

        internal ChronicleRole(EntityId who, string? telling = null) { Who = who; Telling = telling; }
    }

    /// <summary>One line of history.</summary>
    public sealed class ChronicleEntry
    {
        private IReadOnlyList<ChronicleRole>? _people;
        private IReadOnlyList<Mention>? _mentions, _whyMentions;

        public long Tick { get; }
        public string Date { get; }
        public string Text { get; private set; }
        /// <summary>1 = minor, 2 = notable, 3 = legendary.</summary>
        public int Importance { get; private set; }
        public GridPoint? Location { get; }
        /// <summary>What kind of event it was, for example "Birth", "CreatureDied" or "Battle". Empty for free-form entries.</summary>
        public string Topic { get; private set; }
        /// <summary>The village or gang it was about, if that matters for telling it.</summary>
        public string? Place { get; }
        /// <summary>What led to it, if that is known and the line does not say it all: what had happened before, and who they are. Null for most lines.</summary>
        public string? Why { get; private set; }
        /// <summary>Everyone who had a part in it, also those the text does not name, such as the fighters in a battle.</summary>
        public IReadOnlyList<ChronicleRole> People => _people ?? Array.Empty<ChronicleRole>();

        /// <summary>Every name in <see cref="Text"/>, and whom or what it means, in the order in which they stand there. It was written down with the line.</summary>
        public IReadOnlyList<Mention> Mentions => _mentions ?? Array.Empty<Mention>();
        /// <summary>The same for <see cref="Why"/>.</summary>
        public IReadOnlyList<Mention> WhyMentions => _whyMentions ?? Array.Empty<Mention>();

        public ChronicleEntry(long tick, string date, string text, int importance, GridPoint? location, string topic = "", string? place = null)
        {
            Tick = tick; Date = date; Text = text; Importance = importance; Location = location; Topic = topic; Place = place;
        }

        /// <summary>False in worlds that were saved before the chronicle kept track of people and names.</summary>
        internal bool IsCast => _people != null && _mentions != null;
        /// <summary>Works out who and what the line is about. The event names the people it knows of. Needed again after every change to the text.</summary>
        internal void Cast(Simulation sim, IEnumerable<ChronicleRole> known)
        {
            _people = Casting.Read(sim, Tick, Text, known.ToList());
            _mentions = sim.Names.In(this, Text);
        }
        /// <summary>The same names again, now that it is known whom else the line could mean. For those who are only there by their first name.</summary>
        internal void AlsoAbout(Simulation sim, IEnumerable<EntityId> who) => _mentions = sim.Names.In(Text, Tick, People.Select(p => p.Who).Concat(who));
        internal void Explain(Simulation sim, string? why)
        {
            Why = why;
            _whyMentions = why == null ? null : sim.Names.In(this, why);
        }

        /// <summary>More came of it within the same hour, so that it is told again as one story.</summary>
        internal void Retell(string text, int importance, string topic) { Text = text; Importance = Math.Max(Importance, importance); Topic = topic; }

        public bool Involves(EntityId id) => People.Any(p => p.Who == id);

        /// <summary>The line as it belongs in the story of one person.</summary>
        public string TextFor(EntityId id)
        {
            string? telling = People.FirstOrDefault(p => p.Who == id)?.Telling;
            return telling == null ? Text : telling.Replace("{0}", Text);
        }

        public override string ToString() => $"[{Date}] {Text}";
    }
}
