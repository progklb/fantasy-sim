namespace FantasySim.World.Map
{
    public enum Terrain
    {
        DeepWater,
        ShallowWater,
        Beach,
        Grassland,
        Forest,
        Swamp,
        Desert,
        Hills,
        Mountain,
        Tundra
    }

    /// <summary>Gameplay properties of each terrain type.</summary>
    public static class TerrainInfo
    {
        public static bool IsPassable(Terrain t) => t != Terrain.DeepWater && t != Terrain.Mountain;

        /// <summary>True for terrain that flying creatures can cross but walkers cannot.</summary>
        public static bool IsBlocking(Terrain t) => !IsPassable(t);

        public static bool IsWater(Terrain t) => t == Terrain.DeepWater || t == Terrain.ShallowWater;

        public static bool IsDrinkable(Terrain t) => t == Terrain.ShallowWater;

        /// <summary>Movement cost multiplier (1 = open ground).</summary>
        public static float MoveCost(Terrain t)
        {
            switch (t)
            {
                case Terrain.ShallowWater: return 3f;
                case Terrain.Forest: return 1.5f;
                case Terrain.Swamp: return 2.5f;
                case Terrain.Hills: return 2f;
                case Terrain.Tundra: return 1.5f;
                case Terrain.Desert: return 1.3f;
                case Terrain.Mountain: return 6f;
                case Terrain.DeepWater: return 10f;
                default: return 1f;
            }
        }

        /// <summary>Base fertility 0..1 for plant growth.</summary>
        public static float Fertility(Terrain t)
        {
            switch (t)
            {
                case Terrain.Grassland: return 0.8f;
                case Terrain.Forest: return 0.9f;
                case Terrain.Swamp: return 0.7f;
                case Terrain.Hills: return 0.45f;
                case Terrain.Beach: return 0.15f;
                case Terrain.Desert: return 0.1f;
                case Terrain.Tundra: return 0.2f;
                default: return 0f;
            }
        }

        /// <summary>Natural cover reduces wind chill (0..1).</summary>
        public static float Shelter(Terrain t)
        {
            switch (t)
            {
                case Terrain.Forest: return 0.35f;
                case Terrain.Hills: return 0.15f;
                case Terrain.Swamp: return 0.1f;
                default: return 0f;
            }
        }

        public static bool HasTimber(Terrain t) => t == Terrain.Forest || t == Terrain.Swamp;

        public static bool IsFlammable(Terrain t) => t == Terrain.Forest || t == Terrain.Grassland;
    }
}
