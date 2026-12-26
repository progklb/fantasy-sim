using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Simulation.History;

namespace FantasySim.Cli
{
    /// <summary>Writes the life of one person as lines of text.</summary>
    internal static class LifeText
    {
        /// <summary>For the terminal, wrapped to this width.</summary>
        public static List<string> Wrapped(LifeStory life, int width)
        {
            var lines = new List<string> { life.Name };
            lines.AddRange(Wrap(life.Summary, width, "  "));
            foreach (var f in life.Family) lines.AddRange(Wrap(f, width, "  "));
            foreach (var chapter in life.Chapters)
            {
                lines.Add("");
                lines.Add(chapter.Title);
                string last = "";
                foreach (var e in chapter.Events)
                {
                    string when = When(e);
                    if (when != last) lines.Add("  " + when);
                    last = when;
                    lines.AddRange(Wrap(e.Text, width, "    "));
                    if (e.Why != null) lines.AddRange(Wrap("Why: " + e.Why, width, "      "));
                }
            }
            if (life.Now.Count > 0)
            {
                lines.Add("");
                lines.Add("Today");
                foreach (var n in life.Now) lines.AddRange(Wrap(n, width, "    "));
            }
            return lines;
        }

        /// <summary>For a file that is easy to read on a screen or on paper.</summary>
        public static IEnumerable<string> Markdown(LifeStory life)
        {
            yield return "## " + life.Name;
            yield return "";
            yield return life.Summary;
            foreach (var f in life.Family) { yield return ""; yield return f + "."; }
            foreach (var chapter in life.Chapters)
            {
                yield return "";
                yield return "### " + chapter.Title;
                yield return "";
                foreach (var e in chapter.Events) yield return $"- **{When(e)}.** {e.Text}{(e.Why == null ? "" : $" *Why: {e.Why}*")}";
            }
            if (life.Now.Count > 0)
            {
                yield return "";
                yield return "### Today";
                yield return "";
                yield return string.Join(" ", life.Now);
            }
            yield return "";
        }

        /// <summary>For example "Year 4, summer, aged 32". The day is left out, because nobody remembers it.</summary>
        private static string When(LifeEvent e)
        {
            var parts = e.Date.Split(' ');
            return $"Year {parts[0].Substring(1)}, {parts[1].ToLowerInvariant()}{(e.Age is int age ? age == 0 ? ", not yet one" : $", aged {age}" : "")}";
        }

        internal static IEnumerable<string> Wrap(string text, int width, string indent)
        {
            string line = indent;
            foreach (var word in text.Split(' '))
            {
                if (line.Length > indent.Length && line.Length + 1 + word.Length > width) { yield return line; line = indent; }
                line += line.Length == indent.Length ? word : " " + word;
            }
            if (line.Length > indent.Length) yield return line;
        }
    }
}
