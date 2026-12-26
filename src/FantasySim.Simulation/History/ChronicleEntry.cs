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
        public string? Why { get; internal set; }
        /// <summary>Everyone who had a part in it, also those the text does not name, such as the fighters in a battle.</summary>
        public IReadOnlyList<ChronicleRole> People => _people ?? Array.Empty<ChronicleRole>();

        public ChronicleEntry(long tick, string date, string text, int importance, GridPoint? location, string topic = "", string? place = null)
        {
            Tick = tick; Date = date; Text = text; Importance = importance; Location = location; Topic = topic; Place = place;
        }

        /// <summary>False in worlds that were saved before the chronicle kept track of people.</summary>
        internal bool IsCast => _people != null;
        internal void Cast(IReadOnlyList<ChronicleRole> people) => _people = people;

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
