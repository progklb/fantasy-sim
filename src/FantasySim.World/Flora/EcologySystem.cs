using System;
using FantasySim.Core;
using FantasySim.World.Climate;
using FantasySim.World.Map;
using Groundwork.Events;
using Groundwork.Foundation;

namespace FantasySim.World.Flora
{
    public sealed class FireStartedEvent : ISimEvent
    {
        public long Tick { get; }
        public GridPoint Position { get; }
        public string Cause { get; }
        public FireStartedEvent(long tick, GridPoint position, string cause) { Tick = tick; Position = position; Cause = cause; }
    }

    public sealed class FireBurnedOutEvent : ISimEvent
    {
        public long Tick { get; }
        public int TilesBurned { get; }
        public FireBurnedOutEvent(long tick, int tilesBurned) { Tick = tick; TilesBurned = tilesBurned; }
    }

    /// <summary>
    /// Plant growth, moisture, seed dispersal, timber regrowth and wildfires.
    /// Plants grow with fertility, moisture, season and temperature; this is the bottom of the food chain.
    /// </summary>
    public sealed class EcologySystem
    {
        private readonly WorldMap _map;
        private readonly Rng _rng;
        private int _burningTiles;
        private int _burnedThisFire;

        /// <summary>Global growth multiplier (divine blessing or famine).</summary>
        public float GrowthMultiplier { get; set; } = 1f;

        public float SeedDispersalChancePerDay { get; set; } = 0.04f;

        /// <summary>How quickly fished-out shallows recover.</summary>
        public float FishReturningPerDay { get; set; } = 0.6f;

        public int BurningTiles => _burningTiles;

        public EcologySystem(WorldMap map, Rng rng)
        {
            _map = map;
            _rng = rng;
        }

        public void Update(SimClock clock, WeatherSystem weather, EventBus bus)
        {
            const float hours = 1f;
            float rain = weather.Rainfall;
            float seasonFactor = SeasonFactor(clock.Season);
            bool isWinter = clock.Season == Season.Winter;
            int burning = 0;

            foreach (var t in _map.AllTiles)
            {
                if (t.IsWater)
                {
                    if (t.Fish < Tile.MaxFish && TerrainInfo.IsDrinkable(t.Terrain))
                        t.Fish = Math.Min(Tile.MaxFish, t.Fish + FishReturningPerDay / 24f * (isWinter ? 0.4f : 1f));
                    continue;
                }
                if (t.Wear > 0f) t.Wear = Math.Max(0f, t.Wear * (1f - 0.008f / 24f) - 0.03f / 24f);

                // Moisture: rain wets, sun dries, water-adjacent tiles stay damp.
                float evaporation = 0.004f * (weather.Current == WeatherKind.Heatwave ? 3f : 1f);
                t.Moisture = MathUtil.Clamp01(t.Moisture + rain * 0.02f - evaporation * (1f - t.Moisture * 0.5f));

                if (t.Scorched > 0) t.Scorched--;

                if (t.IsBurning)
                {
                    burning++;
                    UpdateFire(t, weather, clock, bus);
                    continue;
                }

                var plant = t.Plant;
                if (plant != null)
                {
                    float temp = weather.TemperatureAt(t.BaseTemperature, clock);
                    float tempFactor = temp < 0f ? 0.1f : temp > 38f ? 0.3f : MathUtil.InverseLerp(0f, 14f, temp);
                    float season = isWinter ? plant.Spec.WinterGrowth : seasonFactor;
                    float growth = plant.Spec.GrowthPerDay / 24f * hours * t.Fertility * season * tempFactor * GrowthMultiplier;
                    if (t.LeyEnergy > 0f) growth *= 1f + t.LeyEnergy;
                    plant.Grow(growth);
                }
                else if (t.Scorched == 0 && TerrainInfo.Fertility(t.Terrain) > 0.3f && !isWinter
                         && _rng.Chance(SeedDispersalChancePerDay / 24f))
                {
                    // Re-colonise bare ground from a neighbour.
                    var n = t.Position + GridPoint.Directions8[_rng.Next(8)];
                    var src = _map.TryGet(n)?.Plant;
                    var kind = src != null ? src.Kind : PlantKind.Grass;
                    if (kind == PlantKind.Moonpetal && t.LeyEnergy <= 0f) kind = PlantKind.Grass;
                    t.Plant = new PlantPatch(PlantSpec.Of(kind), 0.5f);
                }

                if (TerrainInfo.HasTimber(t.Terrain) && t.Timber < Tile.MaxTimber && t.Scorched == 0)
                    t.Timber = Math.Min(Tile.MaxTimber, t.Timber + 0.25f / 24f * seasonFactor * GrowthMultiplier);
            }

            // Lightning
            if (_rng.Chance(weather.LightningChancePerHour))
            {
                var target = _map[_rng.Next(_map.Width), _rng.Next(_map.Height)];
                if (TerrainInfo.IsFlammable(target.Terrain) && target.Moisture < 0.55f && !target.IsBurning)
                    Ignite(target.Position, clock.Tick, bus, "lightning");
            }

            if (_burningTiles > 0 && burning == 0)
            {
                bus.Publish(new FireBurnedOutEvent(clock.Tick, _burnedThisFire));
                _burnedThisFire = 0;
            }
            _burningTiles = burning;
        }

        public bool Ignite(GridPoint p, long tick, EventBus bus, string cause)
        {
            var t = _map.TryGet(p);
            if (t == null || t.IsWater || t.IsBurning) return false;
            bool wasCalm = _burningTiles == 0;
            t.Fire = 0.5f;
            _burningTiles++;
            _burnedThisFire++;
            if (wasCalm) bus.Publish(new FireStartedEvent(tick, p, cause));
            return true;
        }

        private void UpdateFire(Tile t, WeatherSystem weather, SimClock clock, EventBus bus)
        {
            float fuel = (t.Plant?.Biomass ?? 0f) + t.Timber;
            t.Plant?.Harvest(1.5f);
            t.HarvestTimber(1.5f);
            t.Fire = MathUtil.Clamp01(t.Fire + (fuel > 2f ? 0.15f : -0.25f) - weather.Rainfall * 0.5f);

            if (t.Fire <= 0f)
            {
                t.Fire = 0f;
                t.Scorched = clock.TicksPerDay * 6;
                t.Moisture = MathUtil.Clamp01(t.Moisture - 0.2f);
                if (t.Plant != null && t.Plant.Biomass <= 0.01f && t.Plant.Kind != PlantKind.FruitTree) t.Plant = null;
                return;
            }

            // Spread
            foreach (var n in t.Position.Neighbours())
            {
                var nt = _map.TryGet(n);
                if (nt == null || nt.IsBurning || nt.IsWater || !TerrainInfo.IsFlammable(nt.Terrain)) continue;
                float nFuel = (nt.Plant?.Biomass ?? 0f) + nt.Timber;
                if (nFuel < 2f) continue;
                float chance = 0.06f * t.Fire * (1f - nt.Moisture) * (weather.Current == WeatherKind.Heatwave ? 2f : 1f);
                if (_rng.Chance(chance))
                {
                    nt.Fire = 0.3f;
                    _burnedThisFire++;
                }
            }
        }

        private static float SeasonFactor(Season s)
        {
            switch (s)
            {
                case Season.Spring: return 1.3f;
                case Season.Summer: return 1.0f;
                case Season.Autumn: return 0.6f;
                default: return 0.1f;
            }
        }
    }
}
