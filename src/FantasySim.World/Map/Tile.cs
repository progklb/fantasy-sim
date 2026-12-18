using FantasySim.Core;
using FantasySim.World.Flora;

namespace FantasySim.World.Map
{
    /// <summary>One cell of the world map.</summary>
    public sealed class Tile
    {
        public GridPoint Position { get; }
        public Terrain Terrain { get; internal set; }

        /// <summary>0 (sea floor) .. 1 (peak).</summary>
        public float Elevation { get; internal set; }

        /// <summary>0 (arid) .. 1 (soaked). Raised by rain, lowered by sun.</summary>
        public float Moisture { get; internal set; }

        /// <summary>Annual mean temperature in °C, before season, weather and time of day.</summary>
        public float BaseTemperature { get; internal set; }

        public PlantPatch? Plant { get; internal set; }

        /// <summary>Harvestable timber (0..MaxTimber). Only forests and swamps carry wood.</summary>
        public float Timber { get; internal set; }
        public const float MaxTimber = 20f;

        /// <summary>A natural cave mouth: dry, sheltered sleeping place.</summary>
        public bool IsCave { get; internal set; }

        /// <summary>A tile touched by ley lines amplifies magic.</summary>
        public float LeyEnergy { get; internal set; }

        /// <summary>Fire intensity 0..1. Zero when not burning.</summary>
        public float Fire { get; internal set; }

        /// <summary>Ticks of scorched earth remaining after a fire (nothing grows).</summary>
        public int Scorched { get; internal set; }

        /// <summary>Id of a structure occupying this tile, if any.</summary>
        public EntityId StructureId { get; internal set; }

        public Tile(GridPoint position) { Position = position; }

        public bool IsPassable => TerrainInfo.IsPassable(Terrain);
        public bool IsWater => TerrainInfo.IsWater(Terrain);
        public bool IsBurning => Fire > 0f;

        public float Fertility => TerrainInfo.Fertility(Terrain) * (0.5f + 0.5f * Moisture) * (Scorched > 0 ? 0f : 1f);

        /// <summary>Changes ley energy (meteors, rituals, divine acts).</summary>
        public void SetLeyEnergy(float value) => LeyEnergy = value < 0f ? 0f : value;

        /// <summary>Replaces (or clears) the plant growing here. Used by farming and gods.</summary>
        public void SetPlant(Flora.PlantPatch? plant) => Plant = plant;

        public float HarvestTimber(float amount)
        {
            float taken = amount < Timber ? amount : Timber;
            Timber -= taken;
            return taken;
        }

        public override string ToString() => $"{Terrain}{Position}";
    }
}
