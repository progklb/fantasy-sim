using System.Linq;
using FantasySim.Legends;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Dragons;

namespace FantasySim.Simulation.History
{
    // Those who want to kill a dragon.
    internal sealed partial class AmbitionTeller
    {
        private string WantsTheDragon(Creature c, Ambition a, Creature dragon, Terror terror, string who, string place)
        {
            var last = terror.Raids.LastOrDefault(r => r.VillageId == a.VillageId);
            string name = $"the dragon {dragon.Name}", done = last == null ? "has come to villages around here" : $"has burned {place}";
            switch (a.Cause)
            {
                case AmbitionCause.Home:
                    return Pick("dragon-home", $"{who} has promised everyone in {place} to kill {name} before it comes back.", $"{Upper(name)} will come back to {place} one day. {who} wants to kill it before it does.");
                case AmbitionCause.Calling: return $"{who} has killed a beast before, and wants to kill {name} next, because it {done}.";
                case AmbitionCause.Neighbour when _sim.FindCreature(a.AboutId) is Creature dead: return $"After {name} had killed {dead.Label}, {who} promised the village to kill it.";
                default:
                    string heard = _sim.FindCreature(a.HeardFrom) is Creature teller && teller != c ? $" has heard from {teller.Label} that {name} {done}. They want" : $" knows that {name} {done}, and wants";
                    return $"{who}{heard} to be the one who kills it.";
            }
        }
    }
}
