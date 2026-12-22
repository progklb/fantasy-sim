using System;
using Groundwork.Foundation;

namespace FantasySim.Core
{
    public enum Season { Spring, Summer, Autumn, Winter }

    /// <summary>
    /// Converts a raw tick counter into calendar time. One tick is one in-world hour.
    /// </summary>
    public sealed class SimClock
    {
        public const int HoursPerDay = 24;

        public int DaysPerSeason { get; }
        public long Tick { get; private set; }

        public SimClock(int daysPerSeason = 20, long startTick = 0)
        {
            if (daysPerSeason <= 0) throw new ArgumentOutOfRangeException(nameof(daysPerSeason));
            DaysPerSeason = daysPerSeason;
            Tick = startTick;
        }

        public int DaysPerYear => DaysPerSeason * 4;
        public int TicksPerDay => HoursPerDay;
        public int TicksPerYear => DaysPerYear * HoursPerDay;

        public long TotalDays => Tick / HoursPerDay;
        public int Hour => (int)(Tick % HoursPerDay);
        public int DayOfYear => (int)(TotalDays % DaysPerYear);
        public int Year => (int)(TotalDays / DaysPerYear) + 1;
        public Season Season => (Season)(DayOfYear / DaysPerSeason);
        public int DayOfSeason => DayOfYear % DaysPerSeason + 1;

        /// <summary>0..1 brightness, peaking at noon.</summary>
        public float Daylight => MathUtil.Clamp01(MathF.Sin((Hour - 6) / 12f * MathF.PI));
        public bool IsNight => Hour < 6 || Hour >= 21;

        /// <summary>-1 (deep winter) .. +1 (high summer), a smooth seasonal curve.</summary>
        public float SeasonalWarmth
        {
            get
            {
                float yearPhase = DayOfYear / (float)DaysPerYear; // 0 = start of spring
                return MathF.Sin((yearPhase - 0.125f) * 2f * MathF.PI);
            }
        }

        public void Advance() => Tick++;

        /// <summary>Converts years into ticks for this calendar.</summary>
        public long YearsToTicks(float years) => (long)(years * TicksPerYear);
        public float TicksToYears(long ticks) => ticks / (float)TicksPerYear;

        public override string ToString() => $"Year {Year}, {Season} day {DayOfSeason}, {Hour:00}:00";
    }
}
