using System;
using FantasySim.Simulation;

namespace FantasySim.Cli
{
    /// <summary>Command-line options for the terminal runner.</summary>
    internal sealed class Options
    {
        public int Seed { get; private set; } = Environment.TickCount & 0xFFFF;
        public int Years { get; private set; } = 20;
        public bool Headless { get; private set; }
        public int Width { get; private set; } = 96;
        public int Height { get; private set; } = 48;
        public bool ShowHelp { get; private set; }
        public string? ChronicleFile { get; private set; }
        /// <summary>Whose life to tell at the end.</summary>
        public string? LifeOf { get; private set; }
        public string? VillagePage { get; private set; }
        /// <summary>Which treasure to tell about at the end.</summary>
        public string? ArtefactPage { get; private set; }
        public string? LivesFile { get; private set; }
        /// <summary>How many of the best stories to tell in short at the end.</summary>
        public int Highlights { get; private set; }
        public string? SaveName { get; private set; }
        public string? LoadName { get; private set; }
        public string? SaveFolder { get; private set; }
        public bool ListSaves { get; private set; }
        /// <summary>Which systems a new world has to do without.</summary>
        public WorldSystems Without { get; private set; }
        /// <summary>A file with the systems and knobs of the world.</summary>
        public string? SettingsFile { get; private set; }
        public string? NewSettingsFile { get; private set; }

        public static Options Parse(string[] args)
        {
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Missing value for {a}");
                switch (a)
                {
                    case "--seed": o.Seed = int.Parse(Next()); break;
                    case "--years": o.Years = int.Parse(Next()); break;
                    case "--headless": o.Headless = true; break;
                    case "--width": o.Width = int.Parse(Next()); break;
                    case "--height": o.Height = int.Parse(Next()); break;
                    case "--chronicle": o.ChronicleFile = Next(); break;
                    case "--life": o.LifeOf = Next(); break;
                    case "--village": o.VillagePage = Next(); break;
                    case "--artefact": case "--artifact": o.ArtefactPage = Next(); break;
                    case "--lives": o.LivesFile = Next(); break;
                    case "--highlights": o.Highlights = int.Parse(Next()); break;
                    case "--without": o.Without |= ParseSystems(Next()); break;
                    case "--settings": o.SettingsFile = Next(); break;
                    case "--write-settings": o.NewSettingsFile = Next(); break;
                    case "--save": o.SaveName = Next(); break;
                    case "--load": o.LoadName = Next(); break;
                    case "--saves": o.ListSaves = true; break;
                    case "--save-folder": o.SaveFolder = Next(); break;
                    case "-h": case "--help": o.ShowHelp = true; break;
                    default: throw new ArgumentException($"Unknown option {a}");
                }
            }
            return o;
        }

        private static WorldSystems ParseSystems(string list)
            => Enum.TryParse<WorldSystems>(list.Replace("-", ""), ignoreCase: true, out var systems)
                ? systems
                : throw new ArgumentException($"There is no system called {list}. Choose from {string.Join(", ", WorldSystemsInfo.Each)}, Stories or All");

        public const string Usage = @"fantasysim - a living fantasy world in your terminal

Usage: fantasysim [options]
  --seed N         World seed (default: random)
  --years N        Years to simulate in headless mode (default 20)
  --headless       Run without the live map; print a yearly census and chronicle
  --chronicle FILE Write the full chronicle to FILE at the end
  --life NAME      Tell the whole life of one person at the end; a part of the name will do
  --lives FILE     Write the lives of everyone with a story to FILE at the end, the most eventful first
  --highlights N   Tell the N best stories of this world in short at the end
  --village NAME   Tell who resents whom in one village at the end, and why; a part of the name will do, or all
  --artefact NAME  Tell the story of one treasure at the end: who had it, what it did and where it is; a part of the name will do, or all
  --without LIST   Leave systems out of a new world (with commas between them): culture, religion, diplomacy, war, trade, bandits,
                   artifacts, enchantments, spells, tales, evolution, plagues, migration, ambitions, familystories, warstories,
                   villagestories, stories for the last three, or all
  --write-settings FILE  Write every switch and knob to FILE, with what it does, and stop
  --settings FILE  Use the switches and knobs in FILE. A loaded world takes the knobs, but keeps its own systems
  --width N        Map width (default 96)
  --height N       Map height (default 48)
  --load NAME      Carry on with a saved world (its own seed and size apply)
  --save NAME      Save the world under this name at the end; also the name the v key uses
  --saves          List the saved worlds
  --save-folder D  Keep saves in folder D instead of the usual place

Live mode keys:
  space pause    +/- speed    f follow next person    g follow a random beast
  b bless        s smite      c curse          p plague    (on the followed creature)
  r rain         o bounty     m famine         w wildfire  x meteor on the largest village
  u summon a unicorn          d raise skeletons            q quit
  a answer the loudest prayer l lore: ages, treasures and tales
  h history: the life of the one you follow in short, and h again for the whole of it (arrow keys scroll)
  k the best stories of this world so far (arrow keys scroll)
  n find someone by name, alive or dead, or a treasure
  j the story of a treasure in short, and j again for the whole of it (arrow keys scroll, left and right for the next one)
  i inside a village: who leads it, and who resents whom (arrow keys scroll, left and right for the next village)
  v save the world            z go back to the last save
  t trade: prices, caravans, roads and robbers
  e evolution: the family tree of peoples and beasts";
    }
}
