using System;
using System.Collections.Generic;

namespace FantasySim.Simulation.Lore
{
    /// <summary>Something that could happen today. These are made fresh every time and never kept, so they need not be saved.</summary>
    internal sealed class Moment
    {
        public string Key { get; }
        public float Weight { get; }
        /// <summary>True if it cannot wait: tomorrow the chance may be gone.</summary>
        public bool IsUrgent { get; }
        public Action Happen { get; }
        public Moment(string key, float weight, bool urgent, Action happen) { Key = key; Weight = weight; IsUrgent = urgent; Happen = happen; }
    }

    internal sealed class Moments : List<Moment>
    {
        public void Add(string key, float weight, Action happen, bool urgent = false) => Add(new Moment(key, weight, urgent, happen));
    }
}
