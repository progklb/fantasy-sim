using System;
using System.Collections.Generic;
using System.Linq;
using Groundwork.Genetics;

namespace FantasySim.Evolution
{
    /// <summary>One branch of the family tree: a species, or a kind that split off from it.</summary>
    public sealed class Lineage
    {
        private readonly List<Lineage> _branches = new List<Lineage>();

        public string Id { get; }
        public Lineage? Parent { get; }
        public IReadOnlyList<Lineage> Branches => _branches;
        /// <summary>When it became a kind of its own. The first kinds have been there since the beginning.</summary>
        public long BornTick { get; }
        public long? ExtinctTick { get; private set; }
        /// <summary>What made it different, or null for the first kinds.</summary>
        public Adaptation? Adaptation { get; }
        /// <summary>What was typical of it when it began.</summary>
        public GenePool Origin { get; }
        /// <summary>How many there were at the start.</summary>
        public int Founders { get; }
        public int Living { get; private set; }
        public int Peak { get; private set; }

        public bool IsExtinct => ExtinctTick != null;
        public Lineage Root => Parent == null ? this : Parent.Root;
        /// <summary>Splits between it and the first of its line.</summary>
        public int Depth => Parent == null ? 0 : Parent.Depth + 1;

        internal Lineage(string id, Lineage? parent, long tick, Adaptation? adaptation, GenePool origin, int founders)
        {
            Id = id; Parent = parent; BornTick = tick; Adaptation = adaptation; Origin = origin; Founders = founders;
            Living = Peak = founders;
            parent?._branches.Add(this);
        }

        /// <summary>Updates the head count. Returns true if this was the moment it died out.</summary>
        public bool Count(int living, long tick)
        {
            bool dies = living == 0 && Living > 0;
            Living = living;
            Peak = Math.Max(Peak, living);
            if (dies) ExtinctTick = tick;
            else if (living > 0) ExtinctTick = null;
            return dies;
        }

        /// <summary>This kind and everything that descends from it.</summary>
        public IEnumerable<Lineage> WithDescendants()
        {
            yield return this;
            foreach (var b in _branches)
                foreach (var d in b.WithDescendants()) yield return d;
        }

        public bool DescendsFrom(Lineage other)
        {
            for (var l = this; l != null; l = l.Parent) if (l == other) return true;
            return false;
        }

        public override string ToString() => Id;
    }

    /// <summary>Who came from whom, for every kind that ever lived.</summary>
    public sealed class FamilyTree
    {
        private readonly Dictionary<string, Lineage> _all = new Dictionary<string, Lineage>();

        public IEnumerable<Lineage> All => _all.Values;
        public IEnumerable<Lineage> Roots => _all.Values.Where(l => l.Parent == null);
        public Lineage? Find(string id) => _all.TryGetValue(id, out var l) ? l : null;

        /// <summary>Records a kind that was there from the start.</summary>
        public Lineage Plant(string id, GenePool origin, int living = 0)
            => Add(new Lineage(id, null, 0, null, origin, living));

        /// <summary>Records a new kind splitting off from an existing one.</summary>
        public Lineage Branch(string id, Lineage parent, long tick, Adaptation adaptation, GenePool origin, int founders)
            => Add(new Lineage(id, parent, tick, adaptation, origin, founders));

        private Lineage Add(Lineage l)
        {
            if (_all.ContainsKey(l.Id)) throw new ArgumentException("There is already a kind called " + l.Id);
            _all[l.Id] = l;
            return l;
        }

        /// <summary>Updates head counts and returns the kinds that have just died out.</summary>
        public List<Lineage> Count(IReadOnlyDictionary<string, int> living, long tick)
            => _all.Values.Where(l => l.Count(living.TryGetValue(l.Id, out var n) ? n : 0, tick)).ToList();

        /// <summary>The most recent kind both descend from, or null if they are not related.</summary>
        public Lineage? CommonAncestor(string a, string b)
        {
            var other = Find(b);
            if (other == null) return null;
            for (var l = Find(a); l != null; l = l.Parent) if (other.DescendsFrom(l)) return l;
            return null;
        }
    }
}
