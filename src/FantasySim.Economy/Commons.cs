using System;
using System.Collections.Generic;
using System.Linq;
using Groundwork.Foundation;

namespace FantasySim.Economy
{
    /// <summary>One patch of land that two communities both live from.</summary>
    public readonly struct SharedGround
    {
        public readonly string Use;
        public readonly GridPoint Place;
        /// <summary>How heavily the less frequent of the two visits it.</summary>
        public readonly float Overlap;
        public SharedGround(string use, GridPoint place, float overlap) { Use = use; Place = place; Overlap = overlap; }
    }

    /// <summary>
    /// Remembers who has lately been using which land, and for what. Nobody owns anything here; it only shows where the
    /// habits of two communities collide, which is where quarrels over land and water come from.
    /// </summary>
    public sealed class Commons
    {
        private readonly int _patch;
        private readonly OrderedMap<(string Use, int X, int Y), OrderedMap<int, float>> _visits = new OrderedMap<(string, int, int), OrderedMap<int, float>>();

        /// <param name="patch">Side of one patch of land, in tiles.</param>
        public Commons(int patch = 3) { _patch = Math.Max(1, patch); }

        /// <summary>Notes that someone of this community made use of a place.</summary>
        public void Visit(int community, string use, GridPoint place, float amount = 1f)
        {
            if (community == 0) return;
            var key = (use, FloorDiv(place.X), FloorDiv(place.Y));
            if (!_visits.TryGetValue(key, out var who)) _visits[key] = who = new OrderedMap<int, float>();
            who.TryGetValue(community, out var v);
            who[community] = v + amount;
        }

        private int FloorDiv(int v) => v >= 0 ? v / _patch : -((-v + _patch - 1) / _patch);

        /// <summary>All the use a place has lately seen, by everyone.</summary>
        public float Pressure(string use, GridPoint place)
            => _visits.TryGetValue((use, FloorDiv(place.X), FloorDiv(place.Y)), out var who) ? who.Values.Sum() : 0f;

        /// <summary>How much one community has lately used a place.</summary>
        public float UseBy(int community, string use, GridPoint place)
            => _visits.TryGetValue((use, FloorDiv(place.X), FloorDiv(place.Y)), out var who) && who.TryGetValue(community, out var v) ? v : 0f;

        /// <summary>Old habits fade. Call regularly.</summary>
        public void Fade(float share)
        {
            foreach (var key in _visits.Keys.ToList())
            {
                var who = _visits[key];
                foreach (int id in who.Keys.ToList())
                {
                    who[id] *= 1f - share;
                    if (who[id] < 0.05f) who.Remove(id);
                }
                if (who.Count == 0) _visits.Remove(key);
            }
        }

        public void Remove(int community)
        {
            foreach (var who in _visits.Values) who.Remove(community);
        }

        /// <summary>For every pair of communities (lower id first), the land they both use, busiest first.</summary>
        public Dictionary<(int A, int B), List<SharedGround>> Overlaps(float atLeast = 1f)
        {
            var result = new Dictionary<(int, int), List<SharedGround>>();
            foreach (var kv in _visits)
            {
                if (kv.Value.Count < 2) continue;
                var ids = kv.Value.Where(v => v.Value >= atLeast).Select(v => v.Key).OrderBy(i => i).ToList();
                for (int i = 0; i < ids.Count; i++)
                    for (int j = i + 1; j < ids.Count; j++)
                    {
                        if (!result.TryGetValue((ids[i], ids[j]), out var list)) result[(ids[i], ids[j])] = list = new List<SharedGround>();
                        var middle = new GridPoint(kv.Key.X * _patch + _patch / 2, kv.Key.Y * _patch + _patch / 2);
                        list.Add(new SharedGround(kv.Key.Use, middle, Math.Min(kv.Value[ids[i]], kv.Value[ids[j]])));
                    }
            }
            foreach (var list in result.Values)
                list.Sort((x, y) => x.Overlap != y.Overlap ? y.Overlap.CompareTo(x.Overlap)
                    : x.Use != y.Use ? string.CompareOrdinal(x.Use, y.Use) : x.Place.X != y.Place.X ? x.Place.X.CompareTo(y.Place.X) : x.Place.Y.CompareTo(y.Place.Y));
            return result;
        }
    }
}
