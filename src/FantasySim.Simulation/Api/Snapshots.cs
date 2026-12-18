using System.Collections.Generic;
using System.Linq;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;

namespace FantasySim.Simulation.Api
{
    /// <summary>
    /// Plain immutable data describing the world at one moment. Snapshots hold no references into the live
    /// simulation, so a renderer (console, Unity, web) can read them while the simulation keeps running.
    /// </summary>
    public sealed class SimulationSnapshot
    {
        public long Tick { get; private set; }
        public string Date { get; private set; } = "";
        public int Year { get; private set; }
        public string Season { get; private set; } = "";
        public int Hour { get; private set; }
        public string Weather { get; private set; } = "";
        public float Daylight { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public IReadOnlyList<CreatureSnapshot> Creatures { get; private set; } = new List<CreatureSnapshot>();
        public IReadOnlyList<StructureSnapshot> Structures { get; private set; } = new List<StructureSnapshot>();
        public IReadOnlyList<SettlementSnapshot> Settlements { get; private set; } = new List<SettlementSnapshot>();
        public IReadOnlyDictionary<string, int> Population { get; private set; } = new Dictionary<string, int>();
        /// <summary>Per-tile data, row-major (index = y * Width + x). Only filled when requested.</summary>
        public IReadOnlyList<TileSnapshot>? Tiles { get; private set; }

        internal static SimulationSnapshot Capture(Simulation sim, bool includeTiles)
        {
            var clock = sim.Clock;
            var map = sim.World.Map;
            var snap = new SimulationSnapshot
            {
                Tick = clock.Tick,
                Date = clock.ToString(),
                Year = clock.Year,
                Season = clock.Season.ToString(),
                Hour = clock.Hour,
                Weather = sim.World.Weather.Current.ToString(),
                Daylight = clock.Daylight,
                Width = map.Width,
                Height = map.Height,
                Creatures = sim.Creatures.All.Select(c => CreatureSnapshot.From(sim, c)).ToList(),
                Structures = sim.World.Structures.All.Select(s => new StructureSnapshot(
                    s.Id.Value, s.Kind.ToString(), s.Position.X, s.Position.Y, s.OwnerId.Value, s.SettlementId,
                    s.IsComplete, s.Progress, s.Durability / s.Spec.MaxDurability, s.StoredFood, s.IsLit)).ToList(),
                Settlements = sim.Settlements.All.Select(s => new SettlementSnapshot(
                    s.Id, s.Name, s.SpeciesId, s.Center.X, s.Center.Y, s.Population, s.LeaderId.Value,
                    sim.FindCreature(s.LeaderId)?.FullName, s.StoredFood, clock.TicksToYears(clock.Tick - s.FoundedTick))).ToList(),
                Population = sim.Census.CountsNow(),
            };
            if (includeTiles)
            {
                snap.Tiles = map.AllTiles.Select(t => new TileSnapshot(
                    t.Terrain.ToString(), t.Elevation, t.Moisture, sim.World.AmbientTemperature(t.Position, clock),
                    t.Plant?.Kind.ToString(), t.Plant?.Fullness ?? 0f, t.Timber, t.Fire, t.IsCave, t.LeyEnergy)).ToList();
            }
            return snap;
        }
    }

    public sealed class CreatureSnapshot
    {
        public int Id { get; }
        public string Name { get; }
        public string Species { get; }
        public char Symbol { get; }
        public bool IsSapient { get; }
        public int X { get; }
        public int Y { get; }
        public string Sex { get; }
        public float Age { get; }
        public string Calling { get; }
        public int Level { get; }
        public float HitPoints { get; }
        public int MaxHitPoints { get; }
        public float Mana { get; }
        public string Activity { get; }
        public string? Behaviour { get; }
        public bool IsSleeping { get; }
        public int SettlementId { get; }
        public int PartnerId { get; }
        public int Generation { get; }
        public int[] Abilities { get; }
        public IReadOnlyDictionary<string, float> Needs { get; }
        public IReadOnlyList<string> Status { get; }
        public string Temperament { get; }

        private CreatureSnapshot(Simulation sim, Creature c)
        {
            Id = c.Id.Value;
            Name = c.Label;
            Species = c.Species.Id;
            Symbol = c.Species.Symbol;
            IsSapient = c.Species.IsSapient;
            X = c.Position.X;
            Y = c.Position.Y;
            Sex = c.Sex.ToString();
            Age = c.AgeYears(sim.Clock);
            Calling = c.Calling.ToString();
            Level = c.Level;
            HitPoints = c.HitPoints;
            MaxHitPoints = c.MaxHitPoints;
            Mana = c.Mana.Current;
            Activity = c.Activity;
            Behaviour = c.CurrentBehaviour;
            IsSleeping = c.IsSleeping;
            SettlementId = c.SettlementId;
            PartnerId = c.PartnerId.Value;
            Generation = c.Generation;
            Abilities = c.Abilities.ToArray();
            Needs = c.Needs.ToDictionary(n => n.Definition.Key, n => n.Satisfaction);
            Status = c.Status.All.Select(s => s.Kind.ToString()).ToList();
            Temperament = c.Personality.Describe();
        }

        internal static CreatureSnapshot From(Simulation sim, Creature c) => new CreatureSnapshot(sim, c);
    }

    public sealed class StructureSnapshot
    {
        public int Id { get; }
        public string Kind { get; }
        public int X { get; }
        public int Y { get; }
        public int OwnerId { get; }
        public int SettlementId { get; }
        public bool IsComplete { get; }
        public float Progress { get; }
        public float Condition { get; }
        public float StoredFood { get; }
        public bool IsLit { get; }

        public StructureSnapshot(int id, string kind, int x, int y, int ownerId, int settlementId, bool isComplete,
            float progress, float condition, float storedFood, bool isLit)
        {
            Id = id; Kind = kind; X = x; Y = y; OwnerId = ownerId; SettlementId = settlementId; IsComplete = isComplete;
            Progress = progress; Condition = condition; StoredFood = storedFood; IsLit = isLit;
        }
    }

    public sealed class SettlementSnapshot
    {
        public int Id { get; }
        public string Name { get; }
        public string Species { get; }
        public int X { get; }
        public int Y { get; }
        public int Population { get; }
        public int LeaderId { get; }
        public string? LeaderName { get; }
        public float StoredFood { get; }
        public float AgeYears { get; }

        public SettlementSnapshot(int id, string name, string species, int x, int y, int population, int leaderId,
            string? leaderName, float storedFood, float ageYears)
        {
            Id = id; Name = name; Species = species; X = x; Y = y; Population = population; LeaderId = leaderId;
            LeaderName = leaderName; StoredFood = storedFood; AgeYears = ageYears;
        }
    }

    public sealed class TileSnapshot
    {
        public string Terrain { get; }
        public float Elevation { get; }
        public float Moisture { get; }
        public float Temperature { get; }
        public string? Plant { get; }
        public float PlantFullness { get; }
        public float Timber { get; }
        public float Fire { get; }
        public bool IsCave { get; }
        public float LeyEnergy { get; }

        public TileSnapshot(string terrain, float elevation, float moisture, float temperature, string? plant,
            float plantFullness, float timber, float fire, bool isCave, float leyEnergy)
        {
            Terrain = terrain; Elevation = elevation; Moisture = moisture; Temperature = temperature; Plant = plant;
            PlantFullness = plantFullness; Timber = timber; Fire = fire; IsCave = isCave; LeyEnergy = leyEnergy;
        }
    }
}
