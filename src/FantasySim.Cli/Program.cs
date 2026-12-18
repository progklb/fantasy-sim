using System;
using FantasySim.Cli;
using FantasySim.Simulation;

Options options;
try { options = Options.Parse(args); }
catch (Exception e) { Console.Error.WriteLine(e.Message); Console.Error.WriteLine(Options.Usage); return 1; }
if (options.ShowHelp) { Console.WriteLine(Options.Usage); return 0; }

var config = SimulationConfig.Default(options.Seed);
config.World.Width = options.Width;
config.World.Height = options.Height;
var sim = Simulation.Create(config);

bool interactive = !options.Headless && !Console.IsOutputRedirected && !Console.IsInputRedirected;
if (interactive) new LiveRunner(sim).Run();
else new HeadlessRunner(sim, options.Years).Run();

if (options.ChronicleFile != null)
{
    System.IO.File.WriteAllLines(options.ChronicleFile, System.Linq.Enumerable.Select(sim.Chronicle.Entries, e => e.ToString()));
    Console.WriteLine($"Chronicle written to {options.ChronicleFile}");
}
return 0;
