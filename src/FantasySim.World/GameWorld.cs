using System;
using FantasySim.Core;
using FantasySim.World.Climate;
using FantasySim.World.Flora;
using FantasySim.World.Generation;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Events;
using Groundwork.Foundation;
using Groundwork.Pathfinding;

namespace FantasySim.World
{
    public sealed class StructureCollapsedEvent : ISimEvent
    {
        public long Tick { get; }
        public Structure Structure { get; }
        public string Cause { get; }
        public StructureCollapsedEvent(long tick, Structure structure, string cause) { Tick = tick; Structure = structure; Cause = cause; }
    }

    /// <summary>
    /// Facade over the physical world: map, weather, flora and structures.
    /// Knows nothing about creatures, so it can be reused for any game set on a tile map.
    /// </summary>
    public sealed class GameWorld
    {
        public WorldMap Map { get; }
        public WeatherSystem Weather { get; }
        public EcologySystem Ecology { get; }
        public StructureRegistry Structures { get; }
        /// <summary>Creatures ask for paths all the time, so each search is kept small.</summary>
        public GridPathfinder Pathfinder { get; }

        public GameWorld(WorldMap map, Rng rng)
        {
            Map = map;
            Weather = new WeatherSystem(rng.Fork(1));
            Ecology = new EcologySystem(map, rng.Fork(2));
            Structures = new StructureRegistry(map);
            Pathfinder = new GridPathfinder(map.Width, map.Height) { NodeBudget = 1500 };
        }

        public static GameWorld Generate(WorldGenSettings settings, Rng rng)
            => new GameWorld(WorldGenerator.Generate(settings, rng.Fork(99)), rng);

        /// <summary>Outdoor air temperature at a tile.</summary>
        public float AmbientTemperature(GridPoint p, SimClock clock)
            => Weather.TemperatureAt(Map[p].BaseTemperature, clock);

        /// <summary>
        /// Temperature actually felt at a tile, including fires, shelters, caves, tree cover and burning ground.
        /// </summary>
        public float FeltTemperature(GridPoint p, SimClock clock)
        {
            var tile = Map[p];
            float t = AmbientTemperature(p, clock);
            float shelterBonus = Structures.WarmthAt(p);
            if (tile.IsCave) shelterBonus = Math.Max(shelterBonus, 9f);
            // Shelter brings you towards a comfortable 18°C rather than heating without limit.
            if (shelterBonus > 0f && t < 18f) t = Math.Min(18f + shelterBonus * 0.2f, t + shelterBonus);
            if (shelterBonus <= 0f && Weather.IsPrecipitating && !tile.IsCave) t -= 2f; // wet and cold
            t += TerrainInfo.Shelter(tile.Terrain) * 3f;
            if (tile.IsBurning) t += 40f * tile.Fire;
            return t;
        }

        public bool IsSheltered(GridPoint p)
        {
            if (Map[p].IsCave) return true;
            var s = Structures.At(p);
            return s != null && s.IsComplete && s.Spec.IsShelter;
        }

        public void Update(SimClock clock, EventBus bus)
        {
            var wc = Weather.Update(clock);
            if (wc != null) bus.Publish(wc);

            Ecology.Update(clock, Weather, bus);
            UpdateStructures(clock, bus);
        }

        private void UpdateStructures(SimClock clock, EventBus bus)
        {
            float days = 1f / clock.TicksPerDay;
            float severity = Weather.Current == WeatherKind.Storm ? 4f : Weather.IsPrecipitating ? 1.5f : 1f;
            var toRemove = new System.Collections.Generic.List<(Structure, string)>();
            foreach (var s in Structures.All)
            {
                var tile = Map[s.Position];
                if (s.Kind == StructureKind.Campfire && s.IsComplete)
                {
                    s.Fuel -= 1f;
                    if (Weather.Rainfall > 0.5f) s.Fuel -= 1f;
                    if (s.Fuel <= -24f) toRemove.Add((s, "burned out"));
                    continue;
                }
                if (tile.IsBurning)
                {
                    s.Damage(15f * tile.Fire);
                }
                if (s.IsComplete) s.Weather(days, severity);
                if (s.Kind == StructureKind.Hut || s.Kind == StructureKind.Longhouse) s.Spoil(0.0008f);
                // Abandoned construction sites eventually rot away.
                if (!s.IsComplete && clock.Tick - s.BuiltTick > clock.TicksPerDay * 30) toRemove.Add((s, "abandoned"));
                else if (s.IsRuined) toRemove.Add((s, tile.IsBurning ? "fire" : "decay"));
            }
            foreach (var (s, cause) in toRemove)
            {
                Structures.Remove(s);
                if (s.Kind != StructureKind.Campfire && s.IsComplete) bus.Publish(new StructureCollapsedEvent(clock.Tick, s, cause));
            }
        }
    }
}
