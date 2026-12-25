using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace FantasySim.Simulation
{
    /// <summary>
    /// Writes the systems and knobs of a world to a text file that explains itself, and reads them back. There is a section for each
    /// system, with its switch and its numbers. Whatever a file leaves out stays as it is, so a game mode only needs the lines that
    /// it changes.
    /// </summary>
    public static class SettingsFile
    {
        private const string Switch = "on";

        public static void Write(SimulationConfig config, TextWriter to)
        {
            to.WriteLine("# The settings of a Fantasy Sim world. Leave out what you don't want to change.");
            foreach (var section in Sections())
            {
                to.WriteLine();
                to.WriteLine($"[{section.Name}]");
                if (section.System is WorldSystems system)
                {
                    to.WriteLine($"# {AboutOf(typeof(WorldSystems).GetField(system.ToString())!)}");
                    to.WriteLine($"{Switch} = {(config.Systems.Includes(system) ? "yes" : "no")}");
                }
                if (section.Group == null) continue;
                object group = section.Group.GetValue(config.Tuning)!;
                foreach (var knob in KnobsOf(section.Group))
                {
                    var about = knob.GetCustomAttribute<KnobAttribute>()!;
                    to.WriteLine($"# {about.Text} ({Text(about.Min)} to {Text(about.Max)})");
                    to.WriteLine($"{Words(knob.Name)} = {Text(knob.GetValue(group)!)}");
                }
            }
        }

        /// <summary>Changes a config to what the file says. If anything in the file is wrong, nothing changes.</summary>
        /// <exception cref="FormatException">Something in the file is not a setting, or can't have that value. The message says where.</exception>
        public static void Read(SimulationConfig config, TextReader from)
        {
            var sections = Sections().ToList();
            var systems = config.Systems;
            var knobs = new List<(PropertyInfo Knob, object Group, object Value)>();
            Section? section = null;
            int number = 0;
            for (string? line = from.ReadLine(); line != null; line = from.ReadLine())
            {
                number++;
                line = line.Split('#')[0].Trim();
                if (line.Length == 0) continue;
                FormatException Wrong(string what) => new FormatException($"Line {number}: {what}");

                if (line[0] == '[')
                {
                    string name = line.Trim('[', ']');
                    section = sections.FirstOrDefault(s => IsSame(s.Name, name)) ?? throw Wrong($"there is no section called {name}. The sections are {string.Join(", ", sections.Select(s => s.Name))}");
                    continue;
                }
                int equals = line.IndexOf('=');
                if (equals < 0) throw Wrong($"\"{line}\" should be a name, an equals sign and a value");
                if (section == null) throw Wrong("this line comes before the first [section]");
                string key = line.Substring(0, equals).Trim(), value = line.Substring(equals + 1).Trim();

                if (section.System is WorldSystems system && IsSame(key, Switch))
                {
                    if (IsSame(value, "yes")) systems |= system;
                    else if (IsSame(value, "no")) systems &= ~system;
                    else throw Wrong($"{Switch} is yes or no, not {value}");
                    continue;
                }
                var knob = section.Group == null ? null : KnobsOf(section.Group).FirstOrDefault(k => IsSame(k.Name, key));
                if (knob == null) throw Wrong($"{section.Name} has no setting called {key}");
                var range = knob.GetCustomAttribute<KnobAttribute>()!;
                bool whole = knob.PropertyType == typeof(int);
                if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) || float.IsNaN(n) || whole && n != (int)n) throw Wrong($"{key} should be a {(whole ? "whole " : "")}number, not {value}");
                if (n < range.Min || n > range.Max) throw Wrong($"{key} goes from {Text(range.Min)} to {Text(range.Max)}, so it can't be {value}");
                knobs.Add((knob, section.Group!.GetValue(config.Tuning)!, whole ? (object)(int)n : n));
            }
            config.Systems = systems;
            foreach (var (knob, group, value) in knobs) knob.SetValue(group, value);
        }

        // ---------------- What there is to set ----------------

        private sealed class Section
        {
            public string Name { get; }
            public WorldSystems? System { get; }
            /// <summary>The part of <see cref="WorldTuning"/> with its numbers, if it has any.</summary>
            public PropertyInfo? Group { get; }
            public Section(string name, WorldSystems? system, PropertyInfo? group) { Name = name; System = system; Group = group; }
        }

        /// <summary>The systems with their numbers. What belongs to no system comes first.</summary>
        private static IEnumerable<Section> Sections()
        {
            var groups = typeof(WorldTuning).GetProperties();
            var systems = WorldSystemsInfo.Each.Select(s => (System: s, Name: s.ToString())).ToList();
            foreach (var g in groups.Where(g => systems.All(s => s.Name != g.Name))) yield return new Section(Words(g.Name), null, g);
            foreach (var (system, name) in systems) yield return new Section(Words(name), system, groups.FirstOrDefault(g => g.Name == name));
        }

        private static IEnumerable<PropertyInfo> KnobsOf(PropertyInfo group) => group.PropertyType.GetProperties().Where(p => p.GetCustomAttribute<KnobAttribute>() != null);

        private static string AboutOf(MemberInfo member) => member.GetCustomAttribute<AboutAttribute>()?.Text ?? "";

        private static string Text(object number) => Convert.ToString(number, CultureInfo.InvariantCulture)!;

        /// <summary>"LargestBand" becomes "largest band".</summary>
        private static string Words(string name)
        {
            var words = new StringBuilder();
            foreach (char c in name)
            {
                if (char.IsUpper(c) && words.Length > 0) words.Append(' ');
                words.Append(char.ToLowerInvariant(c));
            }
            return words.ToString();
        }

        private static bool IsSame(string a, string b) => string.Equals(a.Replace(" ", ""), b.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
    }
}
