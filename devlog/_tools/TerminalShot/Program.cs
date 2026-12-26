using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FantasySim.Simulation;

// Plays a world to midsummer of year 12 and writes exactly what the terminal game shows then, colours and all.
// Usage: dotnet run --project devlog/_tools/TerminalShot -c Release -- OUT.ansi [page] [person]
//   page    none, lore, trade, kinds, life, short, best or village: the side page to open
//   person  who to follow, by the start of their name; NAME:40 also scrolls their life down by 40 lines
// To play the world with other settings, put --settings FILE first. For more shots of the same world, repeat the three arguments. Then turn them into pictures with screens.mjs.
const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
var runnerType = Assembly.Load("fantasysim").GetType("FantasySim.Cli.LiveRunner")!;
var constructor = runnerType.GetConstructors(Hidden)[0];

// The live view collects news from the moment it opens, so it has to be there from the start.
var config = SimulationConfig.Default(42);
if (args.Length > 1 && args[0] == "--settings")
{
    using var settings = File.OpenText(args[1]);
    SettingsFile.Read(config, settings);
    args = args[2..];
}
var sim = Simulation.Create(config);
var runner = constructor.Invoke(constructor.GetParameters().Select((_, k) => k == 0 ? (object?)sim : null).ToArray());
sim.Run(11 * 672 + 7 * 24 + 3 * 24 + 6);

void Set(string field, object value) => runnerType.GetField(field, Hidden)!.SetValue(runner, value);
var pages = new[] { "_lore", "_trade", "_kinds", "_life", "_village" }.Where(p => runnerType.GetField(p, Hidden) != null).ToList();

for (int i = 0; i < args.Length; i += 3)
{
    string page = i + 1 < args.Length ? args[i + 1] : "none", person = i + 2 < args.Length ? args[i + 2] : "";
    int colon = person.IndexOf(':');
    Set("_scroll", colon < 0 ? 0 : int.Parse(person[(colon + 1)..]));
    if (colon >= 0) person = person[..colon];
    foreach (var p in pages) Set(p, p == "_" + (page == "short" ? "life" : page));
    Set("_inShort", page == "short");
    runnerType.GetField("_best", Hidden)!.SetValue(runner, page == "best" ? sim.Lives.Best(8).ToList() : null);
    var followed = person == "" ? null : sim.Lives.Find(person).FirstOrDefault();
    if (person != "" && followed == null) Console.Error.WriteLine($"{person} never lived in this world");
    if (followed != null) { Set("_followed", followed.Id.Value); Set("_status", $"Following {followed.FullName}."); }

    if (page == "village") runnerType.GetMethod("HasVillage", Hidden)!.Invoke(runner, null);

    var screen = Console.Out;
    using (var file = new StreamWriter(args[i]))
    {
        Console.SetOut(file);
        runnerType.GetMethod("Draw", Hidden)!.Invoke(runner, null);
        Console.SetOut(screen);
    }
}
