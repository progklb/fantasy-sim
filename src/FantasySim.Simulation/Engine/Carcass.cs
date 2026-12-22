using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Engine
{
    /// <summary>The remains of a dead creature: food for scavengers and raw material for necromancers.</summary>
    public sealed class Carcass
    {
        public EntityId Id { get; }
        public GridPoint Position { get; }
        public string Description { get; }
        public string SpeciesId { get; }
        public float Meat { get; private set; }
        public long DiedTick { get; }
        public bool WasSapient { get; }

        public Carcass(EntityId id, GridPoint position, string description, string speciesId, float meat, long tick, bool sapient)
        {
            Id = id; Position = position; Description = description; SpeciesId = speciesId; Meat = meat; DiedTick = tick; WasSapient = sapient;
        }

        public float Eat(float meals)
        {
            float t = meals < Meat ? meals : Meat;
            Meat -= t;
            return t;
        }

        public void Rot(float amount) => Meat = Meat - amount < 0 ? 0 : Meat - amount;

        public bool IsGone => Meat <= 0.05f;
    }
}
