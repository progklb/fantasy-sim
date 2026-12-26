using System;
using System.Linq;
using FantasySim.Cli;
using FantasySim.Simulation;
using FantasySim.Simulation.Saving;
using Groundwork.Saves;

Options options;
try { options = Options.Parse(args); }
catch (Exception e) { Console.Error.WriteLine(e.Message); Console.Error.WriteLine(Options.Usage); return 1; }
if (options.ShowHelp) { Console.WriteLine(Options.Usage); return 0; }

var store = options.SaveFolder == null ? WorldSave.DefaultStore() : new SaveStore(options.SaveFolder, WorldSave.Game);
if (options.ListSaves) { ListSaves(store); return 0; }
if (options.NewSettingsFile != null) return WriteSettings(options.NewSettingsFile);

try
{
    Simulation sim;
    if (options.LoadName != null)
    {
        sim = store.Load(options.LoadName, out bool fromBackup);
        if (fromBackup) Console.WriteLine($"The save \"{options.LoadName}\" is damaged, so the one before it was loaded.");
        // The knobs work in a running world. The systems were chosen when it was made.
        if (options.SettingsFile != null) ReadSettings(new SimulationConfig { Tuning = sim.Config.Tuning }, options.SettingsFile);
    }
    else
    {
        var config = SimulationConfig.Default(options.Seed);
        config.World.Width = options.Width;
        config.World.Height = options.Height;
        if (options.SettingsFile != null) ReadSettings(config, options.SettingsFile);
        config.Systems &= ~options.Without;
        sim = Simulation.Create(config);
    }

    bool interactive = !options.Headless && !Console.IsOutputRedirected && !Console.IsInputRedirected;
    if (interactive) sim = new LiveRunner(sim, store, options.SaveName ?? options.LoadName ?? $"Seed {sim.Config.Seed}").Run();
    else new HeadlessRunner(sim, options.Years).Run();

    if (options.SaveName != null) Console.WriteLine($"World saved as \"{options.SaveName}\" in {store.Save(options.SaveName, sim).Path}");
    if (options.ChronicleFile != null)
    {
        System.IO.File.WriteAllLines(options.ChronicleFile, sim.Chronicle.Entries.Select(e => e.ToString()));
        Console.WriteLine($"Chronicle written to {options.ChronicleFile}");
    }
    if (options.LivesFile != null)
    {
        var lives = sim.Lives.All();
        System.IO.File.WriteAllLines(options.LivesFile, new[] { $"# The lives of seed {sim.Config.Seed}, until year {sim.Clock.Year}", "" }.Concat(lives.SelectMany(LifeText.Markdown)));
        Console.WriteLine($"{lives.Count} lives written to {options.LivesFile}");
    }
    if (options.Highlights > 0)
        foreach (var life in sim.Lives.Best(options.Highlights))
        {
            Console.WriteLine();
            foreach (var line in LifeText.InShort(life, sim.Names, 100)) NameColours.Write(line);
        }
    if (options.LifeOf != null)
    {
        var found = sim.Lives.Find(options.LifeOf);
        Console.WriteLine();
        if (found.Count == 0) Console.WriteLine($"Nobody called {options.LifeOf} ever lived here.");
        else foreach (var line in LifeText.Wrapped(sim.Lives.Of(found[0].Id)!, sim.Names, 100)) NameColours.Write(line);
        if (found.Count > 1) Console.WriteLine($"\nThere were others: {string.Join(", ", found.Skip(1).Take(8).Select(c => c.FullName))}{(found.Count > 9 ? $" and {found.Count - 9} more" : "")}.");
    }
    if (options.VillagePage != null)
    {
        var found = sim.Settlements.All.Where(s => options.VillagePage == "all" || s.Name.StartsWith(options.VillagePage, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) Console.WriteLine($"\nThere is no village called {options.VillagePage}.");
        foreach (var s in found)
        {
            Console.WriteLine();
            foreach (var line in VillageText.Wrapped(sim.Grudges.Of(s.Id)!, sim.Names, 100)) NameColours.Write(line);
        }
    }
    if (options.ArtefactPage != null)
    {
        var found = options.ArtefactPage == "all" ? sim.Artifacts.Registry.All : sim.Treasures.Find(options.ArtefactPage).Take(1);
        if (!found.Any()) Console.WriteLine($"\nThere is no treasure called {options.ArtefactPage}.");
        foreach (var a in found)
        {
            Console.WriteLine();
            foreach (var line in ArtifactText.Wrapped(sim.Treasures.Of(a.Id)!, sim.Names, 100, inShort: false)) NameColours.Write(line);
        }
    }
    return 0;
}
catch (SaveException e) { Console.Error.WriteLine(e.Message); return 1; }
catch (FormatException e) { Console.Error.WriteLine($"{options.SettingsFile}: {e.Message}"); return 1; }
catch (System.IO.IOException e) { Console.Error.WriteLine(e.Message); return 1; }

static void ReadSettings(SimulationConfig config, string file)
{
    using var from = System.IO.File.OpenText(file);
    SettingsFile.Read(config, from);
}

static int WriteSettings(string file)
{
    if (System.IO.File.Exists(file)) { Console.Error.WriteLine($"{file} is already there. Choose another name, so that your settings are not lost."); return 1; }
    using var to = System.IO.File.CreateText(file);
    SettingsFile.Write(new SimulationConfig(), to);
    Console.WriteLine($"Settings written to {file}");
    return 0;
}

static void ListSaves(SaveStore store)
{
    var saves = store.List();
    if (saves.Count == 0) { Console.WriteLine($"No saved worlds in {store.Folder}."); return; }
    foreach (var s in saves)
    {
        if (s.Info == null) { Console.WriteLine($"  {s.Name,-20} damaged, or not a world"); continue; }
        string Detail(string key) => s.Info.Details.TryGetValue(key, out var v) ? v : "?";
        Console.WriteLine($"  {s.Name,-20} seed {Detail("Seed")}, year {Detail("Year")}, {Detail("Season").ToLowerInvariant()}: {Detail("People")} people in {Detail("Villages")} villages. Saved {s.Info.SavedAt.ToLocalTime():yyyy-MM-dd HH:mm}, {s.Bytes / 1048576.0:0.0} MB");
    }
}
