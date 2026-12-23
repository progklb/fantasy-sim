using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FantasySim.Simulation;
using FantasySim.World.Map;

// Runs a world and writes what the devlog needs: a small file that world.js can draw, and the full chronicle to quote from.
// Usage: dotnet run --project devlog/_tools/WorldExport -c Release -- OUT.json CHRONICLE.txt [seed] [year]
int seed = args.Length > 2 ? int.Parse(args[2]) : 42;
int year = args.Length > 3 ? int.Parse(args[3]) : 12;

const int HoursPerYear = 4 * 7 * 24;
const int ToMidsummerNoon = 7 * 24 + 3 * 24 + 6;
var sim = Simulation.Create(SimulationConfig.Default(seed));
sim.Run((year - 1) * HoursPerYear + ToMidsummerNoon);

var snap = sim.TakeSnapshot(includeTiles: true);
var tiles = snap.Tiles!;
string PerTile(Func<int, char> of) => new string(Enumerable.Range(0, tiles.Count).Select(of).ToArray());

var world = new
{
    w = snap.Width,
    h = snap.Height,
    year = snap.Year,
    date = snap.Date,
    t = PerTile(i => (char)('0' + (int)Enum.Parse<Terrain>(tiles[i].Terrain))),
    e = tiles.Select(t => (int)Math.Round(t.Elevation * 100)),
    n = PerTile(i => tiles[i].Timber <= 0 ? '0' : (char)('0' + Math.Min(9, 1 + (int)(tiles[i].Timber / 2)))),
    p = PerTile(i => tiles[i].Plant switch { "Crops" => 'c', "Berries" => 'b', "FruitTree" => 'f', "WildGrain" => 'g', "Moonpetal" => 'm', _ => '.' }),
    r = PerTile(i => tiles[i].IsRoad ? '1' : '0'),
    s = snap.Structures.Where(s => s.IsComplete).Select(s => new object[] { s.Kind, s.X, s.Y, s.SettlementId }),
    v = snap.Settlements.Select(s => new object[] { s.Id, s.Name, s.Species, s.X, s.Y, s.Population }),
    c = snap.Creatures.Select(c => new object[] { c.RootSpecies, c.X, c.Y, c.IsSapient, c.Id, c.WarbandId, c.CaravanId }),
};
File.WriteAllText(args[0], JsonSerializer.Serialize(world));
File.WriteAllLines(args[1], sim.Chronicle.Entries.Select(e => e.ToString()));
Console.WriteLine($"{snap.Date}: {snap.Creatures.Count(c => c.IsSapient)} people in {snap.Settlements.Count} villages");
