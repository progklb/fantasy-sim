using FantasySim.Core;
using FantasySim.World.Flora;
using Groundwork.Foundation;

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

        /// <summary>Iron ore left in the ground. Once a vein is mined out it is gone for good.</summary>
        public float Ore { get; internal set; }

        /// <summary>Fish in the shallows (0..MaxFish). They return if the water is left alone for a while.</summary>
        public float Fish { get; internal set; }
        public const float MaxFish = 10f;

        /// <summary>How well trodden the ground is. Traffic raises it, weather and weeds lower it.</summary>
        public float Wear { get; internal set; }
        public const float MaxWear = 60f, RoadWear = 14f;

        /// <summary>A path walked so often that it has become a road.</summary>
        public bool IsRoad => Wear >= RoadWear && !IsWater;

        /// <summary>The effort of crossing this tile on foot (1 = open ground). Roads tame even rough country.</summary>
        public float MoveCost => IsRoad ? 0.7f : TerrainInfo.MoveCost(Terrain);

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

        public float HarvestOre(float amount)
        {
            float taken = amount < Ore ? amount : Ore;
            Ore -= taken;
            return taken;
        }

        public float HarvestFish(float amount)
        {
            float taken = amount < Fish ? amount : Fish;
            Fish -= taken;
            return taken;
        }

        /// <summary>Feet, hooves and wheels pass over the ground.</summary>
        public void Tread(float amount)
        {
            if (IsWater) return;
            Wear = Wear + amount > MaxWear ? MaxWear : Wear + amount;
        }

        public override string ToString() => $"{Terrain}{Position}";
    }
}
