namespace FantasySim.Simulation.History
{
    /// <summary>What a name in a text stands for. The id of a mention is the one that this kind of thing has everywhere else.</summary>
    public enum MentionKind
    {
        /// <summary>One of the thinking peoples, alive or dead. The id is that of the creature.</summary>
        Person,
        /// <summary>An animal or a monster that has a name. The id is that of the creature.</summary>
        Beast,
        Village,
        Artifact,
        /// <summary>A road between two villages. The id is that of the village with the lower number, times 100,000, plus that of the other.</summary>
        Road,
        /// <summary>A band of robbers.</summary>
        Gang,
        Cult,
    }

    /// <summary>One name in a text, and exactly whom or what it means.</summary>
    public sealed class Mention
    {
        public MentionKind Kind { get; }
        public int Id { get; }
        /// <summary>Where in the text the name begins.</summary>
        public int Start { get; }
        /// <summary>How long it is, with what people call them: "Edmund Ashmore the Archmage".</summary>
        public int Length { get; }

        internal Mention(MentionKind kind, int id, int start, int length) { Kind = kind; Id = id; Start = start; Length = length; }

        /// <summary>The name as it stands in the text.</summary>
        public string In(string text) => text.Substring(Start, Length);

        public override string ToString() => $"{Kind} {Id} at {Start}";
    }
}
