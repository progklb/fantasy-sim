using System;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.World;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Foundation;
using Groundwork.Pathfinding;
using Groundwork.Needs;

namespace FantasySim.Simulation.Behaviours
{
    public enum MoveResult { Arrived, Moving, Blocked }

    /// <summary>
    /// Everything a behaviour needs: the creature, the simulation and movement/sensing helpers.
    /// Created per update; cheap because perception is cached on the creature.
    /// </summary>
    public sealed class CreatureContext
    {
        public Simulation Sim { get; }
        public Creature Self { get; }

        public CreatureContext(Simulation sim, Creature self)
        {
            Sim = sim;
            Self = self;
        }

        public SimClock Clock => Sim.Clock;
        public GameWorld World => Sim.World;
        public WorldMap Map => Sim.World.Map;
        public Rng Rng => Sim.Rng;
        public long Now => Sim.Clock.Tick;

        public Perception Senses
        {
            get
            {
                if (Self.Senses.Tick != Now) Self.Senses.Refresh(Sim, Self);
                return Self.Senses;
            }
        }

        public float Satisfaction(NeedDefinition need) => Self.Needs.Satisfaction(need);
        public float Urgency(NeedDefinition need) => Self.Needs.Urgency(need);

        public bool IsAdult => Self.IsAdult(Clock);
        public bool IsInfant => Self.IsInfant(Clock);

        public Structure? Home
        {
            get
            {
                if (Self.HomeId.IsNone) return null;
                var h = World.Structures.Get(Self.HomeId);
                if (h == null) Self.HomeId = EntityId.None;
                return h;
            }
        }

        public bool CanFly => Self.Species.Has(Species.Trait.Flying);

        public bool CanEnter(Tile t) => CanFly || t.IsPassable;

        // ---------------- Movement ----------------

        /// <summary>
        /// Spends this tick's movement points walking toward a target. Uses a greedy step when possible and
        /// falls back to A* around obstacles. Returns Arrived once within <paramref name="stopDistance"/>.
        /// Travellers going <paramref name="byRoad"/> always plan the whole way, so they keep to roads where there are any.
        /// </summary>
        public MoveResult MoveTowards(GridPoint target, int stopDistance = 0, bool byRoad = false)
        {
            var c = Self;
            if (c.Position.StepsTo(target) <= stopDistance) return MoveResult.Arrived;
            int guard = 0;
            while (c.MovePoints > 0f && guard++ < 12)
            {
                GridPoint? next = NextStep(target, byRoad);
                if (next == null) return MoveResult.Blocked;
                var tile = Map[next.Value];
                float cost = CanFly ? 1f : tile.MoveCost;
                if (c.MovePoints < cost && c.MovePoints < c.Species.Speed) break;
                c.MovePoints -= cost;
                Sim.Creatures.Move(c, next.Value);
                if (c.Species.IsSapient && !CanFly) tile.Tread(c.CaravanId != 0 ? 1f : 0.01f);
                if (c.CaravanId != 0) Sim.Caravans.OnStep(c);
                if (c.Path.Count > 0 && c.Path[0] == next.Value) c.Path.RemoveAt(0);
                if (c.Position.StepsTo(target) <= stopDistance) return MoveResult.Arrived;
            }
            return MoveResult.Moving;
        }

        private GridPoint? NextStep(GridPoint target, bool byRoad)
        {
            var c = Self;
            if (c.PathGoal != target) { c.Path.Clear(); c.PathGoal = target; }

            // Different land masses: no walking route exists, so don't burn an A* search proving it.
            if (!CanFly)
            {
                int from = Map.RegionOf(c.Position), to = Map.RegionOf(target);
                if (from >= 0 && to >= 0 && from != to) return null;
            }

            if (c.Path.Count > 0)
            {
                var p = c.Path[0];
                if (Map.InBounds(p) && CanEnter(Map[p])) return p;
                c.Path.Clear();
            }

            var greedy = c.Position.StepTowards(target);
            if (!byRoad && Map.InBounds(greedy) && CanEnter(Map[greedy]) && !(Map[greedy].Terrain == Terrain.ShallowWater && greedy != target && c.Position.StepsTo(target) > 2))
                return greedy;

            // Even a path that stops short is worth following, as it leads closer.
            var path = World.Pathfinder.Find(new LandFor(this), c.Position, target).Steps;
            if (path.Count == 0) return null;
            c.Path.AddRange(path);
            return c.Path[0];
        }

        /// <summary>Moves away from a threat, preferring open ground.</summary>
        public void MoveAwayFrom(GridPoint threat)
        {
            var c = Self;
            int guard = 0;
            while (c.MovePoints > 0f && guard++ < 8)
            {
                GridPoint best = c.Position;
                float bestScore = c.Position.DistanceTo(threat);
                foreach (var d in GridPoint.Directions8)
                {
                    var n = c.Position + d;
                    if (!Map.InBounds(n) || !CanEnter(Map[n])) continue;
                    float s = n.DistanceTo(threat) - (CanFly ? 0f : TerrainInfo.MoveCost(Map[n].Terrain) * 0.3f);
                    if (s > bestScore) { bestScore = s; best = n; }
                }
                if (best == c.Position) return;
                float cost = CanFly ? 1f : Map[best].MoveCost;
                if (c.MovePoints < cost && c.MovePoints < c.Species.Speed) return;
                c.MovePoints -= cost;
                Sim.Creatures.Move(c, best);
                c.Path.Clear();
            }
        }

        /// <summary>A random walkable point within a radius of an anchor.</summary>
        public GridPoint RandomPointNear(GridPoint anchor, int radius)
        {
            for (int i = 0; i < 12; i++)
            {
                var p = Map.Clamp(new GridPoint(anchor.X + Rng.Range(-radius, radius), anchor.Y + Rng.Range(-radius, radius)));
                var t = Map[p];
                if (CanEnter(t) && (CanFly || !t.IsWater)) return p;
            }
            return Self.Position;
        }

        // ---------------- Sensing helpers ----------------

        /// <summary>Nearest tile matching a predicate within perception, remembering what was found.</summary>
        public Tile? FindTile(Func<Tile, bool> predicate, int radius, MemoryKind? remember = null)
        {
            var t = Map.FindNearest(Self.Position, radius, predicate);
            if (t != null && remember.HasValue) Self.Memory.Remember(remember.Value, t.Position, Now);
            return t;
        }

        /// <summary>Looks nearby first, then falls back to memory.</summary>
        public GridPoint? Locate(MemoryKind kind, Func<Tile, bool> predicate, int searchRadius)
        {
            var t = FindTile(predicate, searchRadius, kind);
            if (t != null) return t.Position;
            var remembered = Self.Memory.Nearest(kind, Self.Position, Now, Clock.TicksPerYear);
            if (remembered.HasValue)
            {
                if (Self.Position.StepsTo(remembered.Value) <= 1 && !predicate(Map[remembered.Value]))
                {
                    Self.Memory.Forget(kind, remembered.Value);
                    return null;
                }
                return remembered;
            }
            return null;
        }

        public void SetActivity(string text) => Self.Activity = text;

        /// <summary>The map as this creature sees it, for finding a way.</summary>
        private sealed class LandFor : IGridTerrain
        {
            private readonly CreatureContext _traveller;
            private readonly WorldMap _map;

            public int Width => _map.Width;
            public int Height => _map.Height;

            public LandFor(CreatureContext traveller) { _traveller = traveller; _map = traveller.Map; }

            public bool CanEnter(GridPoint point) => _traveller.CanEnter(_map[point]);
            public float MoveCost(GridPoint point) => _map[point].MoveCost;
        }
    }
}
