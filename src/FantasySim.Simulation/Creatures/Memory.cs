using System.Collections.Generic;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Creatures
{
    public enum MemoryKind { Water, Food, Shelter, Timber, Danger, Herb }

    public readonly struct Remembered
    {
        public readonly MemoryKind Kind;
        public readonly GridPoint Position;
        public readonly long Tick;
        public Remembered(MemoryKind kind, GridPoint position, long tick) { Kind = kind; Position = position; Tick = tick; }
    }

    /// <summary>
    /// Spatial memory: creatures remember where they last saw water, food and danger, so they can
    /// travel back to resources beyond their senses. Memories fade and are capped per kind.
    /// </summary>
    public sealed class Memory
    {
        private readonly Dictionary<MemoryKind, List<Remembered>> _byKind = new Dictionary<MemoryKind, List<Remembered>>();
        public int CapacityPerKind { get; set; } = 6;

        public void Remember(MemoryKind kind, GridPoint p, long tick)
        {
            if (!_byKind.TryGetValue(kind, out var list)) { list = new List<Remembered>(); _byKind[kind] = list; }
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Position.StepsTo(p) <= 2) { list[i] = new Remembered(kind, p, tick); return; }
            }
            if (list.Count >= CapacityPerKind)
            {
                int oldest = 0;
                for (int i = 1; i < list.Count; i++) if (list[i].Tick < list[oldest].Tick) oldest = i;
                list.RemoveAt(oldest);
            }
            list.Add(new Remembered(kind, p, tick));
        }

        public void Forget(MemoryKind kind, GridPoint p)
        {
            if (_byKind.TryGetValue(kind, out var list)) list.RemoveAll(r => r.Position.StepsTo(p) <= 1);
        }

        /// <summary>The closest remembered place of a kind, if any (and not older than maxAge ticks).</summary>
        public GridPoint? Nearest(MemoryKind kind, GridPoint from, long now, long maxAge)
        {
            if (!_byKind.TryGetValue(kind, out var list)) return null;
            GridPoint? best = null;
            int bestD = int.MaxValue;
            foreach (var r in list)
            {
                if (now - r.Tick > maxAge) continue;
                int d = r.Position.StepsTo(from);
                if (d < bestD) { bestD = d; best = r.Position; }
            }
            return best;
        }

        public IEnumerable<Remembered> All
        {
            get { foreach (var l in _byKind.Values) foreach (var r in l) yield return r; }
        }
    }
}
