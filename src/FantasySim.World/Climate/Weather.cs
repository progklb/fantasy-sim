using System;
using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.World.Climate
{
    public enum WeatherKind { Clear, Cloudy, Rain, Storm, Snow, Fog, Heatwave }

    public sealed class WeatherChangedEvent : ISimEvent
    {
        public long Tick { get; }
        public WeatherKind Previous { get; }
        public WeatherKind Current { get; }
        public WeatherChangedEvent(long tick, WeatherKind previous, WeatherKind current)
        {
            Tick = tick; Previous = previous; Current = current;
        }
    }

    /// <summary>
    /// Global weather driven by a seasonal Markov chain. Provides temperature offsets, rainfall
    /// and lightning chance to the rest of the world.
    /// </summary>
    public sealed class WeatherSystem
    {
        private readonly Rng _rng;
        private int _hoursRemaining;

        public WeatherKind Current { get; private set; } = WeatherKind.Clear;

        /// <summary>Amplitude of the seasonal temperature swing in °C.</summary>
        public float SeasonalAmplitude { get; set; } = 11f;

        /// <summary>Amplitude of the day/night temperature swing in °C.</summary>
        public float DailyAmplitude { get; set; } = 5f;

        /// <summary>Divine/global offset added to every temperature (e.g. an endless winter).</summary>
        public float ClimateShift { get; set; }

        public WeatherSystem(Rng rng) { _rng = rng; _hoursRemaining = 12; }

        public float TemperatureOffset
        {
            get
            {
                switch (Current)
                {
                    case WeatherKind.Cloudy: return -1f;
                    case WeatherKind.Rain: return -3f;
                    case WeatherKind.Storm: return -5f;
                    case WeatherKind.Snow: return -7f;
                    case WeatherKind.Fog: return -1.5f;
                    case WeatherKind.Heatwave: return 9f;
                    default: return 0f;
                }
            }
        }

        /// <summary>Rainfall intensity 0..1 this hour.</summary>
        public float Rainfall
        {
            get
            {
                switch (Current)
                {
                    case WeatherKind.Rain: return 0.6f;
                    case WeatherKind.Storm: return 1f;
                    case WeatherKind.Snow: return 0.3f;
                    case WeatherKind.Fog: return 0.1f;
                    default: return 0f;
                }
            }
        }

        public bool IsPrecipitating => Rainfall > 0.2f;

        /// <summary>Visibility multiplier for perception (fog and storms hide things).</summary>
        public float Visibility => Current == WeatherKind.Fog ? 0.5f : Current == WeatherKind.Storm ? 0.7f : 1f;

        public float LightningChancePerHour => Current == WeatherKind.Storm ? 0.25f : 0f;

        /// <summary>Temperature for a tile's base temperature at the current time.</summary>
        public float TemperatureAt(float baseTemperature, SimClock clock)
        {
            float daily = MathF.Sin((clock.Hour - 9) / 24f * 2f * MathF.PI) * DailyAmplitude;
            return baseTemperature + clock.SeasonalWarmth * SeasonalAmplitude + daily + TemperatureOffset + ClimateShift;
        }

        /// <summary>Advances one hour. Returns an event when the weather changes.</summary>
        public WeatherChangedEvent? Update(SimClock clock)
        {
            if (--_hoursRemaining > 0) return null;
            var previous = Current;
            Current = Next(clock.Season);
            _hoursRemaining = _rng.Range(6, 36);
            return previous != Current ? new WeatherChangedEvent(clock.Tick, previous, Current) : null;
        }

        /// <summary>Forces weather for a duration (divine intervention).</summary>
        public void Force(WeatherKind kind, int hours, long tick)
        {
            Current = kind;
            _hoursRemaining = Math.Max(1, hours);
        }

        private WeatherKind Next(Season season)
        {
            // Weighted transitions per season: Clear, Cloudy, Rain, Storm, Snow, Fog, Heatwave
            float[] w;
            switch (season)
            {
                case Season.Spring: w = new[] { 30f, 25f, 30f, 6f, 1f, 8f, 0f }; break;
                case Season.Summer: w = new[] { 45f, 20f, 15f, 10f, 0f, 2f, 8f }; break;
                case Season.Autumn: w = new[] { 25f, 30f, 25f, 8f, 3f, 12f, 0f }; break;
                default: w = new[] { 25f, 30f, 8f, 4f, 30f, 8f, 0f }; break;
            }
            // Persistence: weather tends to continue.
            w[(int)Current] *= 1.5f;
            float total = 0f;
            foreach (var x in w) total += x;
            float roll = _rng.NextFloat() * total;
            for (int i = 0; i < w.Length; i++)
            {
                roll -= w[i];
                if (roll <= 0f) return (WeatherKind)i;
            }
            return WeatherKind.Clear;
        }
    }
}
