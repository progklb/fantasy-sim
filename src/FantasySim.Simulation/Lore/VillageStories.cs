using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// What happens in villages: who leads and who had to make way, who fed whom and who refused, who came to the feast and who stayed
    /// at home. Whatever is told here about people is so in the simulation too, so that a player could find it and make use of it.
    /// </summary>
    public sealed partial class VillageStories : StoryTeller
    {
        private const float QuietDayChance = 0.15f;

        private readonly List<FoodMemory> _food = new List<FoodMemory>();
        private readonly Dictionary<int, long> _leadsSince = new Dictionary<int, long>();
        private readonly Dictionary<int, EntityId> _champions = new Dictionary<int, EntityId>();
        private readonly Dictionary<EntityId, EntityId> _namedAfter = new Dictionary<EntityId, EntityId>();

        /// <summary>Which villages have fed each other in hungry times, and which have refused to.</summary>
        public IReadOnlyList<FoodMemory> FoodMemories => _food;

        internal VillageStories(Simulation sim, Rng rng) : base(sim, rng, StorySystems.Villages)
        {
            if (!IsOn) return;
            var bus = sim.Events;
            bus.Subscribe<LeaderChangedEvent>(OnLeader);
            bus.Subscribe<CaravanTradedEvent>(OnFoodBrought);
            bus.Subscribe<WarDeclaredEvent>(OnWar);
            bus.Subscribe<RiteHeldEvent>(OnRite);
            bus.Subscribe<StructureBuiltEvent>(OnBuilt);
            HearAboutDepartures(bus);
            bus.Subscribe<CreatureDiedEvent>(e => Ends.RemoveAll(l => l.Other == e.Creature.Id && IsOurs(l.Kind)));
        }

        private static bool IsOurs(LooseEndKind kind) => kind is LooseEndKind.Ousted or LooseEndKind.FedBy or LooseEndKind.TurnedAway;

        internal void DailyUpdate()
        {
            if (!IsOn) return;
            // Whoever lives there again, for example because they married into it, is no longer away.
            Ends.RemoveAll(l => l.Kind is (LooseEndKind.Left or LooseEndKind.Banished) && _sim.Creatures.Get(l.Who) is Creature c && VillageNamed(l.Thing) is Settlement old && c.SettlementId == old.Id);
            foreach (var village in _sim.Settlements.All.ToList())
            {
                if (!_rng.Chance(QuietDayChance)) continue;
                var possible = new List<(Creature, Moment)>();
                foreach (var c in Residents(village).Where(IsAround))
                    foreach (var m in MomentsFor(c, village)) possible.Add((c, m));
                Tell(possible);
            }
        }

        private protected override Moments MomentsFor(Creature c, Settlement village)
        {
            var m = new Moments();
            if (!c.IsAdult(_sim.Clock)) return m;
            AboutTheLeader(m, c, village);
            AboutFood(m, c, village);
            AboutQuarrels(m, c, village);
            AboutOffences(m, c, village);
            AboutTheVillageTheyLeft(m, c, village);
            return m;
        }

        private protected override void Publish(string key, Creature about, string story, int importance)
        {
            var village = _sim.Settlements.Get(about.SettlementId);
            if (village != null) Publish(key, village, about, story, importance);
        }

        private void Publish(string key, Settlement village, Creature about, string story, int importance, string? topic = null, bool isAddition = false)
            => _sim.Events.Publish(new VillageMomentEvent(Now, key, village, about, Detail(story), importance, topic, isAddition));

        // ---------------- Buildings ----------------

        /// <summary>The first of its kind changes how people live. After that it is only work.</summary>
        private void OnBuilt(StructureBuiltEvent e)
        {
            var s = e.Structure;
            var village = _sim.Settlements.Get(e.Builder.SettlementId);
            if (village == null || s.Kind is StructureKind.Hut or StructureKind.Farm or StructureKind.Campfire) return;
            string what = s.Spec.Name;
            bool isFirst = !village.Structures.Any(id => id != s.Id && _sim.World.Structures.Get(id) is Structure x && x.Kind == s.Kind && x.IsComplete) && _told.Add($"built:{village.Id}:{s.Kind}");
            var dead = _sim.LostKin(e.Builder).FirstOrDefault(d => Now - d.DeathTick < 2 * Year && !_namedAfter.ContainsValue(d.Id));
            if (dead != null && _rng.Chance(0.5f))
            {
                _namedAfter[s.Id] = dead.Id;
                Publish("named building", village, e.Builder, $"{e.Builder.Label} built a {what} in {village.Name}, and named it after {dead.Label}, their {Kinship.WordFor(dead, e.Builder)}, who {Fate(dead)} {Ago(dead)}", 2, "StructureBuilt");
            }
            else if (isFirst)
            {
                e.Builder.Renown += 1f;
                bool wasFar = s.Kind == StructureKind.Well && _sim.World.Map.FindNearest(village.Center, 6, t => t.IsWater) == null;
                Publish("first building", village, e.Builder, $"{e.Builder.Label} built the first {what} in {village.Name}" + (wasFar ? ". Until then, everyone had to leave the village to get water" : ""), s.Kind is StructureKind.Well or StructureKind.Shrine or StructureKind.WizardTower ? 2 : 1, "StructureBuilt");
            }
        }

        /// <summary>Whoever a building was named after, or null.</summary>
        internal Creature? NamesakeOf(EntityId building) => _namedAfter.TryGetValue(building, out var id) ? _sim.FindCreature(id) : null;

        // ---------------- Finding things out ----------------

        private List<Creature> Residents(Settlement village) => _sim.Artifacts.Residents(village).ToList();

        /// <summary>At home in the village, and not on the road, at war or ill in bed.</summary>
        private static bool IsAround(Creature c) => c.IsAlive && c.WarbandId == 0 && c.CaravanId == 0 && c.QuestArtifactId == 0;

        private Creature? LeaderOf(Settlement village) => _sim.Creatures.Get(village.LeaderId) is Creature c && c.IsAlive && c.SettlementId == village.Id ? c : null;

        /// <summary>Everyone in the village thinks better or worse of someone. Family keeps its own opinion.</summary>
        private void VillageThinks(Settlement village, Creature of, float change)
        {
            foreach (var o in Residents(village)) if (o != of && !Disposition.IsKin(o, of)) o.Relationships.Adjust(of.Id, change, Now);
        }

        private static readonly string[] Ordinals = { "", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth" };
        private static string Nth(int n) => n < Ordinals.Length ? $"for the {Ordinals[n]} time" : "once again";
    }
}
