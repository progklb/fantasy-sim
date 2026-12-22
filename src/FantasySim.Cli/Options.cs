using System;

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
                    case "-h": case "--help": o.ShowHelp = true; break;
                    default: throw new ArgumentException($"Unknown option {a}");
                }
            }
            return o;
        }

        public const string Usage = @"fantasysim - a living fantasy world in your terminal

Usage: fantasysim [options]
  --seed N         World seed (default: random)
  --years N        Years to simulate in headless mode (default 20)
  --headless       Run without the live map; print a yearly census and chronicle
  --chronicle FILE Write the full chronicle to FILE at the end
  --width N        Map width (default 96)
  --height N       Map height (default 48)

Live mode keys:
  space pause    +/- speed    f follow next person    g follow a random beast
  b bless        s smite      c curse          p plague    (on the followed creature)
  r rain         o bounty     m famine         w wildfire  x meteor on the largest village
  u summon a unicorn          d raise skeletons            q quit
  a answer the loudest prayer l lore: ages, treasures and tales
  t trade: prices, caravans, roads and robbers
  e evolution: the family tree of peoples and beasts";
    }
}
