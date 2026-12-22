using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Economy;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Trade
{
    public enum CaravanPhase { Loading, Outbound, Bartering, Homebound }

    /// <summary>A few villagers on the road with goods to swap.</summary>
    public sealed class Caravan
    {
        public int Id { get; }
        public int HomeId { get; }
        public int HostId { get; }
        public Bargain Plan { get; }
        /// <summary>True if the goods are a gift to a hungry neighbour.</summary>
        public bool IsRelief { get; }
        public TradeRoute Route { get; }
        public EntityId MasterId { get; internal set; }
        public CaravanPhase Phase { get; internal set; }
        public IReadOnlyList<EntityId> Members => MemberIds;
        public int StartingSize { get; internal set; }
        /// <summary>True while it is being robbed.</summary>
        public bool UnderAttack { get; internal set; }
        public bool WasRobbed { get; internal set; }

        /// <summary>The goods in the packs right now.</summary>
        public IReadOnlyDictionary<Good, float> Cargo => Packs;
        public float Load => Packs.Sum(k => k.Value * k.Key.Bulk);

        internal OrderedMap<Good, float> Packs { get; } = new OrderedMap<Good, float>();
        internal List<EntityId> MemberIds { get; } = new List<EntityId>();
        internal long PhaseSince { get; set; }
        internal HashSet<GridPoint> Trail { get; } = new HashSet<GridPoint>();
        internal HashSet<int> MetGangs { get; } = new HashSet<int>();

        internal Caravan(int id, int home, int host, Bargain plan, bool relief, TradeRoute route, EntityId master, long tick)
        {
            Id = id; HomeId = home; HostId = host; Plan = plan; IsRelief = relief; Route = route; MasterId = master; PhaseSince = tick;
        }

        internal void Pack(Good good, float amount)
        {
            if (amount <= 0f) return;
            Packs.TryGetValue(good, out var have);
            Packs[good] = have + amount;
        }
    }

    /// <summary>The way between two villages, and everything that has happened on it.</summary>
    public sealed class TradeRoute
    {
        public int A { get; }
        public int B { get; }
        /// <summary>Times a caravan has reached the far end.</summary>
        public int Trips { get; internal set; }
        /// <summary>What it is called, once it has become a road.</summary>
        public string? Name { get; internal set; }
        public bool IsRoad { get; internal set; }
        /// <summary>How much people fear robbers on it. Fades with time.</summary>
        public float Danger { get; internal set; }
        public long LastTripTick { get; internal set; }
        /// <summary>How busy it has been lately: one per arrival, fading over the following season or two.</summary>
        public float Traffic { get; internal set; }
        /// <summary>The tiles the last caravan crossed.</summary>
        public IReadOnlyCollection<GridPoint> Trail { get; internal set; } = Array.Empty<GridPoint>();
        internal Dictionary<Good, float> Carried { get; } = new Dictionary<Good, float>();

        /// <summary>The good that has made up most of the trade, by value.</summary>
        public Good? MainGood => Carried.Count == 0 ? null : Carried.OrderByDescending(k => k.Value).ThenBy(k => k.Key.Id).First().Key;

        internal TradeRoute(int a, int b) { A = Math.Min(a, b); B = Math.Max(a, b); }
        public int Other(int village) => village == A ? B : A;
        public bool Joins(int village) => village == A || village == B;
    }
}
