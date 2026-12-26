using System.Collections.Generic;
using System.Linq;
using FantasySim.Simulation.History;

namespace FantasySim.Cli
{
    /// <summary>Writes the story of one treasure as lines of text.</summary>
    internal static class ArtifactText
    {
        /// <summary>For the terminal, wrapped to this width. In short it has only the moments that matter most; otherwise it has all of them, and those have a star.</summary>
        public static List<string> Wrapped(ArtifactStory story, NameFinder names, int width, bool inShort)
        {
            var lines = new List<string> { story.Name };
            void Say(string text, string indent = "  ") => lines.AddRange(LifeText.Wrap(NameColours.Mark(text, names.In(text)), width, indent));
            Say(story.Summary);
            Title(lines, "Who had it");
            foreach (var k in story.Keepers) Say(k.FromYear == null ? char.ToUpperInvariant(k.Text[0]) + k.Text.Substring(1) : $"{Years(k)}: {k.Text}", "    ");
            Title(lines, "What happened");
            string last = "";
            foreach (var e in inShort ? story.Highlights : story.Events)
            {
                string when = LifeText.When(e);
                if (when != last) lines.Add("  " + when);
                last = when;
                lines.AddRange(LifeText.Moment(e, width, hasStar: !inShort));
            }
            Title(lines, "Today");
            foreach (var n in story.Now) Say(n, "    ");
            return lines;
        }

        private static void Title(List<string> lines, string title)
        {
            lines.Add("");
            lines.Add(title);
        }

        private static string Years(ArtifactKeeper k)
            => k.ToYear == null ? $"Since year {k.FromYear}" : k.ToYear == k.FromYear ? $"Year {k.FromYear}" : $"Year {k.FromYear} to {k.ToYear}";
    }
}
