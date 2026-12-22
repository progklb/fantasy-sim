using System;
using System.Collections.Generic;
using FantasySim.World.Flora;
using FantasySim.World.Map;
using Groundwork.Foundation;

namespace FantasySim.World.Generation
{
    public sealed class WorldGenSettings
    {
        public int Width { get; set; } = 96;
        public int Height { get; set; } = 48;
        /// <summary>0..1, fraction of the map that is sea.</summary>
        public float SeaLevel { get; set; } = 0.36f;
        public float MountainLevel { get; set; } = 0.80f;
        public float HillLevel { get; set; } = 0.68f;
        /// <summary>Temperature at the equator and poles in °C (the map spans north → south).</summary>
        public float EquatorTemperature { get; set; } = 24f;
        public float PoleTemperature { get; set; } = -4f;
        public int RiverCount { get; set; } = 7;
        public float CaveChance { get; set; } = 0.08f;
        public float MoonpetalChance { get; set; } = 0.012f;
        /// <summary>Iron ore veins for every hill tile.</summary>
        public float OreVeinsPerHill { get; set; } = 0.05f;
        /// <summary>Scale of the noise; larger values give more, smaller continents.</summary>
        public float FeatureScale { get; set; } = 1f;
    }

    /// <summary>Procedurally generates terrain, climate, rivers, caves, flora and ley lines.</summary>
    public static class WorldGenerator
    {
        public static WorldMap Generate(WorldGenSettings s, Rng rng)
        {
            var map = new WorldMap(s.Width, s.Height);
            var elevNoise = new ValueNoise(rng.Range(1, int.MaxValue - 1));
            var moistNoise = new ValueNoise(rng.Range(1, int.MaxValue - 1));
            var leyNoise = new ValueNoise(rng.Range(1, int.MaxValue - 1));
            float scale = 10f / Math.Max(s.Width, s.Height) * 1.6f * s.FeatureScale;

            foreach (var t in map.AllTiles)
            {
                float nx = t.Position.X * scale, ny = t.Position.Y * scale * 1.6f;
                float e = elevNoise.Fractal(nx, ny, 5);
                // Island falloff keeps the map edges wet.
                float dx = (t.Position.X / (float)(s.Width - 1)) * 2f - 1f;
                float dy = (t.Position.Y / (float)(s.Height - 1)) * 2f - 1f;
                float edge = MathF.Max(MathF.Abs(dx), MathF.Abs(dy));
                e = e * 1.15f - MathF.Pow(edge, 3f) * 0.55f;
                t.Elevation = MathUtil.Clamp01(e);

                t.Moisture = MathUtil.Clamp01(moistNoise.Fractal(nx * 1.3f + 50f, ny * 1.3f, 4) * 1.2f - 0.05f);

                float latitude = MathF.Abs(dy); // 0 at equator (middle), 1 at poles (top/bottom)
                float temp = MathUtil.Lerp(s.EquatorTemperature, s.PoleTemperature, latitude);
                temp -= MathF.Max(0f, t.Elevation - s.SeaLevel) * 18f; // lapse rate
                t.BaseTemperature = temp;

                float ley = leyNoise.Fractal(nx * 2f, ny * 2f, 3);
                t.LeyEnergy = MathF.Max(0f, (ley - 0.68f) * 3f);
            }

            ClassifyTerrain(map, s);
            CarveRivers(map, s, rng);
            PlaceCaves(map, s, rng);
            PlantFlora(map, s, rng);
            BuryOre(map, s, rng);
            foreach (var t in map.AllTiles) if (TerrainInfo.IsDrinkable(t.Terrain)) t.Fish = Tile.MaxFish;
            return map;
        }

        private static void ClassifyTerrain(WorldMap map, WorldGenSettings s)
        {
            foreach (var t in map.AllTiles)
            {
                float e = t.Elevation;
                if (e < s.SeaLevel - 0.06f) t.Terrain = Terrain.DeepWater;
                else if (e < s.SeaLevel) t.Terrain = Terrain.ShallowWater;
                else if (e < s.SeaLevel + 0.025f) t.Terrain = Terrain.Beach;
                else if (e > s.MountainLevel) t.Terrain = Terrain.Mountain;
                else if (e > s.HillLevel) t.Terrain = Terrain.Hills;
                else if (t.BaseTemperature < 2f) t.Terrain = Terrain.Tundra;
                else if (t.Moisture < 0.25f && t.BaseTemperature > 14f) t.Terrain = Terrain.Desert;
                else if (t.Moisture > 0.72f && e < s.SeaLevel + 0.1f) t.Terrain = Terrain.Swamp;
                else if (t.Moisture > 0.48f) t.Terrain = Terrain.Forest;
                else t.Terrain = Terrain.Grassland;

                if (TerrainInfo.HasTimber(t.Terrain)) t.Timber = Tile.MaxTimber * (0.5f + 0.5f * t.Moisture);
            }
        }

        /// <summary>Rivers start high and flow downhill to the sea, becoming drinkable shallow water.</summary>
        private static void CarveRivers(WorldMap map, WorldGenSettings s, Rng rng)
        {
            var sources = new List<Tile>();
            foreach (var t in map.AllTiles)
                if (t.Elevation > s.HillLevel - 0.04f && t.Terrain != Terrain.Mountain) sources.Add(t);
            if (sources.Count == 0) return;

            for (int r = 0; r < s.RiverCount; r++)
            {
                var current = rng.Pick(sources);
                var visited = new HashSet<GridPoint>();
                for (int step = 0; step < map.Width * 2; step++)
                {
                    if (current.IsWater && step > 0) break;
                    visited.Add(current.Position);
                    if (current.Terrain != Terrain.Mountain)
                    {
                        current.Terrain = Terrain.ShallowWater;
                        current.Timber = 0f;
                    }
                    foreach (var n in current.Position.Neighbours())
                        if (map.InBounds(n)) map[n].Moisture = MathUtil.Clamp01(map[n].Moisture + 0.15f);

                    Tile? next = null;
                    float best = float.MaxValue;
                    foreach (var d in new[] { new GridPoint(1, 0), new GridPoint(-1, 0), new GridPoint(0, 1), new GridPoint(0, -1) })
                    {
                        var p = current.Position + d;
                        if (!map.InBounds(p) || visited.Contains(p)) continue;
                        float e = map[p].Elevation + rng.NextFloat() * 0.02f;
                        if (e < best) { best = e; next = map[p]; }
                    }
                    if (next == null) break;
                    current = next;
                }
            }
        }

        private static void PlaceCaves(WorldMap map, WorldGenSettings s, Rng rng)
        {
            foreach (var t in map.AllTiles)
            {
                if (t.Terrain != Terrain.Hills) continue;
                bool nearMountain = false;
                foreach (var n in t.Position.Neighbours())
                    if (map.InBounds(n) && map[n].Terrain == Terrain.Mountain) { nearMountain = true; break; }
                float chance = nearMountain ? s.CaveChance * 3f : s.CaveChance;
                if (rng.Chance(chance)) t.IsCave = true;
            }
        }

        /// <summary>Veins of iron ore run through the hills, richest where they meet the mountains.</summary>
        private static void BuryOre(WorldMap map, WorldGenSettings s, Rng rng)
        {
            var hills = new List<Tile>();
            foreach (var t in map.AllTiles) if (t.Terrain == Terrain.Hills) hills.Add(t);
            if (hills.Count == 0) return;
            int veins = Math.Max(1, (int)(hills.Count * s.OreVeinsPerHill));
            for (int i = 0; i < veins; i++)
            {
                var heart = rng.Pick(hills).Position;
                float richness = rng.Range(100f, 350f);
                foreach (var t in map.TilesInRadius(heart, 1))
                {
                    if (t.Terrain != Terrain.Hills) continue;
                    bool deep = false;
                    foreach (var n in t.Position.Neighbours()) if (map.InBounds(n) && map[n].Terrain == Terrain.Mountain) deep = true;
                    t.Ore += richness * (t.Position == heart ? 1f : rng.Range(0f, 0.5f)) * (deep ? 1.5f : 1f);
                }
            }
        }

        private static void PlantFlora(WorldMap map, WorldGenSettings s, Rng rng)
        {
            foreach (var t in map.AllTiles)
            {
                PlantKind kind = ChoosePlant(t, rng);
                if (kind != PlantKind.Moonpetal && t.LeyEnergy > 0.2f && rng.Chance(s.MoonpetalChance * 10f)
                    && (t.Terrain == Terrain.Forest || t.Terrain == Terrain.Grassland || t.Terrain == Terrain.Hills))
                    kind = PlantKind.Moonpetal;
                if (kind == PlantKind.None) continue;
                var spec = PlantSpec.Of(kind);
                t.Plant = new PlantPatch(spec, spec.MaxBiomass * rng.Range(0.4f, 1f));
            }
        }

        private static PlantKind ChoosePlant(Tile t, Rng rng)
        {
            float r = rng.NextFloat();
            switch (t.Terrain)
            {
                case Terrain.Grassland:
                    if (r < 0.15f) return PlantKind.WildGrain;
                    if (r < 0.24f) return PlantKind.Berries;
                    return PlantKind.Grass;
                case Terrain.Forest:
                    if (r < 0.15f) return PlantKind.Berries;
                    if (r < 0.26f) return PlantKind.Mushrooms;
                    if (r < 0.35f) return PlantKind.FruitTree;
                    if (r < 0.60f) return PlantKind.Grass;
                    return PlantKind.None;
                case Terrain.Swamp:
                    return r < 0.25f ? PlantKind.Mushrooms : (r < 0.6f ? PlantKind.Grass : PlantKind.None);
                case Terrain.Hills:
                    return r < 0.08f ? PlantKind.Berries : (r < 0.7f ? PlantKind.Grass : PlantKind.None);
                case Terrain.Desert:
                    return r < 0.07f ? PlantKind.CactusFruit : PlantKind.None;
                case Terrain.Tundra:
                    return r < 0.35f ? PlantKind.Lichen : PlantKind.None;
                case Terrain.Beach:
                    return r < 0.1f ? PlantKind.Grass : PlantKind.None;
                default:
                    return PlantKind.None;
            }
        }
    }
}
