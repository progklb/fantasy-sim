using System;
using System.Collections.Generic;
using System.Text;
using FantasySim.Simulation.History;

namespace FantasySim.Cli
{
    /// <summary>
    /// Gives every kind of name its own colour. A text first gets invisible marks around its names, so that it can still be measured
    /// and wrapped, and the marks become colours when it is shown.
    /// </summary>
    internal static class NameColours
    {
        private const char End = '\uE000', First = '\uE001'; // from the part of Unicode that no text uses
        /// <summary>One for each <see cref="MentionKind"/>. Readable on a dark and on a light terminal.</summary>
        private static readonly int[] Colours = { 75, 173, 71, 178, 137, 168, 140 };

        public static bool IsMark(char c) => c >= End && c <= First + Colours.Length;

        /// <summary>Marks the names in a text, except those of <paramref name="except"/>, whose story it is.</summary>
        public static string Mark(string text, IReadOnlyList<Mention> names, int except = 0)
        {
            var sb = new StringBuilder();
            int at = 0;
            foreach (var m in names)
            {
                if (m.Kind == MentionKind.Person && m.Id == except) continue;
                sb.Append(text, at, m.Start - at).Append((char)(First + (int)m.Kind)).Append(text, m.Start, m.Length).Append(End);
                at = m.Start + m.Length;
            }
            return sb.Append(text, at, text.Length - at).ToString();
        }

        /// <summary>How much room a text takes up.</summary>
        public static int Length(string text)
        {
            int n = 0;
            foreach (char c in text) if (!IsMark(c)) n++;
            return n;
        }

        /// <summary>The mark of the name that the text breaks off in, or null.</summary>
        public static char? Open(string text)
        {
            int i = text.Length - 1;
            while (i >= 0 && !IsMark(text[i])) i--;
            return i < 0 || text[i] == End ? (char?)null : text[i];
        }

        /// <summary>The text with its colours, or without them if they would end up in a file.</summary>
        public static string Show(string text, bool inColour, int width = int.MaxValue)
        {
            var sb = new StringBuilder();
            int n = 0;
            foreach (char c in text)
            {
                if (!IsMark(c)) { if (n++ < width) sb.Append(c); }
                else if (inColour) sb.Append(c == End ? "\u001b[0m" : $"\u001b[38;5;{Colours[c - First]}m");
            }
            if (inColour && Open(text) != null) sb.Append("\u001b[0m");
            return sb.ToString();
        }

        /// <summary>For text that goes to the console and not to the live view.</summary>
        public static void Write(string text) => Console.WriteLine(Show(text, !Console.IsOutputRedirected && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"))));
    }
}
