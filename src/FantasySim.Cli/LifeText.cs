using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Simulation.History;

namespace FantasySim.Cli
{
    /// <summary>Writes the life of one person as lines of text.</summary>
    internal static class LifeText
    {
        /// <summary>For the terminal, wrapped to this width, with the names marked for <see cref="NameColours"/>. The moments that matter most have a star.</summary>
        public static List<string> Wrapped(LifeStory life, NameFinder names, int width)
        {
            string Mark(string text) => NameColours.Mark(text, names.In(text, about: new[] { life.Id }), life.Id.Value);
            var lines = new List<string> { life.Name };
            lines.AddRange(Wrap(Mark(life.Summary), width, "  "));
            foreach (var f in life.Family) lines.AddRange(Wrap(Mark(f), width, "  "));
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
                    lines.AddRange(Moment(e, width, hasStar: true, life.Id.Value));
                }
            }
            if (life.Now.Count > 0)
            {
                lines.Add("");
                lines.Add("Today");
                foreach (var n in life.Now) lines.AddRange(Wrap(Mark(n), width, "    "));
            }
            return lines;
        }

        /// <summary>Only the moments that matter most, for the terminal.</summary>
        public static List<string> InShort(LifeStory life, NameFinder names, int width)
        {
            var lines = new List<string> { life.Name };
            lines.AddRange(Wrap(NameColours.Mark(life.Summary, names.In(life.Summary, about: new[] { life.Id }), life.Id.Value), width, "  "));
            string last = "";
            foreach (var e in life.Highlights)
            {
                string when = When(e);
                if (when != last) lines.Add("  " + when);
                last = when;
                lines.AddRange(Moment(e, width, hasStar: false, life.Id.Value));
            }
            return lines;
        }

        /// <summary>One moment, without its date. Highlights can have a star. The name of <paramref name="except"/>, whose story it is, gets no colour.</summary>
        internal static List<string> Moment(LifeEvent e, int width, bool hasStar, int except = 0)
        {
            var lines = Wrap(NameColours.Mark(e.Text, e.Mentions, except), width, "    ").ToList();
            if (hasStar && e.IsHighlight) lines[0] = "  * " + lines[0].Substring(4);
            if (e.Why != null) lines.AddRange(Wrap("Why: " + NameColours.Mark(e.Why, e.WhyMentions, except), width, "      "));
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
                foreach (var e in chapter.Events) yield return $"- {(e.IsHighlight ? "★ " : "")}**{When(e)}.** {e.Text}{(e.Why == null ? "" : $" *Why: {e.Why}*")}";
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
        internal static string When(LifeEvent e)
        {
            var parts = e.Date.Split(' ');
            return $"Year {parts[0].Substring(1)}, {parts[1].ToLowerInvariant()}{(e.Age is int age ? age == 0 ? ", not yet one" : $", aged {age}" : "")}";
        }

        internal static IEnumerable<string> Wrap(string text, int width, string indent)
        {
            string line = indent;
            foreach (var word in text.Split(' '))
            {
                if (line.Length > indent.Length && NameColours.Length(line) + 1 + NameColours.Length(word) > width)
                {
                    yield return line;
                    line = indent + NameColours.Open(line); // a name can go on in the next line
                    line += word;
                    continue;
                }
                line += line.Length == indent.Length ? word : " " + word;
            }
            if (line.Length > indent.Length) yield return line;
        }
    }
}
