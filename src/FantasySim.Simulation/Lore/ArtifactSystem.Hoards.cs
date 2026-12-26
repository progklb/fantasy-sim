using Groundwork.Foundation;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;

namespace FantasySim.Simulation.Lore
{
    // Treasures that belong to a dragon, and how they get there and away again.
    public sealed partial class ArtifactSystem
    {
        internal IEnumerable<Artifact> HoardOf(Creature beast) => Registry.All.Where(a => a.State == ArtifactState.Held && a.HolderId == beast.Id);

        /// <summary>What a dragon has gathered long before the first year.</summary>
        internal void FillHoard(Creature beast, Rng rng, int count)
        {
            for (int i = 0; IsOn && i < count; i++)
            {
                var kind = (ArtifactKind)rng.Next(System.Enum.GetValues(typeof(ArtifactKind)).Length);
                var a = Registry.Create(ArtifactNames.ForWork(kind, rng, Registry.IsNameTaken), kind, "made before the first year, by hands that nobody remembers", 3, _sim.Clock.Tick, _sim.Enchantments.Choose(3), (Ability)rng.Next(AbilityScores.Count));
                a.IsForgotten = true;
                a.GiveTo(beast.Id, _sim.Clock.Tick, $"has lain in the hoard of the dragon {beast.Name} since before the first year");
            }
        }

        internal void TakeFromHoard(Artifact a, Creature thief, Creature beast)
        {
            a.AddFame(15f);
            Give(a, thief, ArtifactChange.Stolen, _sim.Phrases.Pick("hoard-stolen",
                $"{thief.Label} crept into the cave of the dragon {beast.Name} and took {a.Name} from its hoard. The dragon {(beast.IsSleeping ? "slept on" : "did not notice")}",
                $"while the dragon {beast.Name} {(beast.IsSleeping ? "slept" : "was looking the other way")}, {thief.Label} took {a.Name} out of its hoard, and got away"));
        }

        /// <summary>During a raid it takes what shines most: a treasure of the village, or of somebody close by.</summary>
        internal Artifact? CarryOff(Creature beast, Settlement village)
        {
            if (!IsOn) return null;
            var a = Registry.KeptBy(village.Id).Concat(_sim.Creatures.Near(beast.Position, 5).Where(c => c.IsAlive && c.SettlementId == village.Id && c.Treasure != null).Select(c => c.Treasure!))
                .OrderByDescending(Worth).ThenBy(x => x.Id).FirstOrDefault();
            if (a == null) return null;
            var owner = a.State == ArtifactState.Held ? _sim.Creatures.Get(a.HolderId) : null;
            a.AddFame(10f);
            Give(a, beast, ArtifactChange.Looted, $"the dragon {beast.Name} carried off {a.Name}, which had belonged to {owner?.Label ?? "the people of " + village.Name}");
            if (a.ClaimantId == 0) a.ClaimantId = village.Id;
            return a;
        }

        internal void PayWith(Artifact a, Creature beast, Settlement village)
        {
            Give(a, beast, ArtifactChange.Given, $"{village.Name} gave {a.Name} to the dragon {beast.Name}, so that it would leave them alone");
            if (a.ClaimantId == 0) a.ClaimantId = village.Id;
        }

        /// <summary>Someone who has killed a dragon brings back what it had stolen, if it is in their hands or those of their village.</summary>
        internal void ReturnStolen(Creature beast, Creature hero)
        {
            foreach (var a in Registry.All.Where(a => a.ClaimantId != 0 && a.State != ArtifactState.Broken && a.History.Count > 1 && a.History[a.History.Count - 1].Tick == _sim.Clock.Tick && a.BearerIds.Contains(beast.Id)).ToList())
                if (VillageOf(a) != a.ClaimantId && _sim.Settlements.Get(a.ClaimantId) is Settlement owners)
                    Enshrine(a, owners, $"{hero.Label} brought {a.Name}, which the dragon {beast.Name} had taken, back to {owners.Name}");
        }

    }
}
