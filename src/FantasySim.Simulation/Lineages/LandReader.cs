using System;
using System.Collections.Generic;
using FantasySim.Evolution;
using FantasySim.World;
using FantasySim.World.Map;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lineages
{
    /// <summary>Judges how strongly the land around a place shapes those who live there.</summary>
    internal sealed class LandReader
    {
        private const int Cell = 4, BeastRange = 4, VillageRange = 9;
        private readonly GameWorld _world;
        private readonly Dictionary<GridPoint, Pressures> _wilds = new Dictionary<GridPoint, Pressures>();

        internal LandReader(GameWorld world) { _world = world; }

        /// <summary>What beasts born here are shaped by. The land changes slowly, so this is remembered.</summary>
        internal Pressures Wilds(GridPoint p)
        {
            var cell = new GridPoint(p.X / Cell, p.Y / Cell);
            if (_wilds.TryGetValue(cell, out var known)) return known;
            var land = Survey(new GridPoint(cell.X * Cell + Cell / 2, cell.Y * Cell + Cell / 2), BeastRange);
            // Beasts wander, so only country that is strongly one thing or another leaves a mark.
            land[LandShape.Shore.Id] = 0f;
            return _wilds[cell] = land;
        }

        internal Pressures Around(GridPoint village) => Survey(village, VillageRange);

        internal void Forget() => _wilds.Clear();

        private Pressures Survey(GridPoint center, int range)
        {
            var map = _world.Map;
            int n = 0, hills = 0, forest = 0, swamp = 0, water = 0, open = 0;
            float warmth = 0f, ley = 0f;
            for (int dy = -range; dy <= range; dy++)
                for (int dx = -range; dx <= range; dx++)
                {
                    var p = new GridPoint(center.X + dx, center.Y + dy);
                    if (!map.InBounds(p)) continue;
                    var t = map[p];
                    n++;
                    warmth += t.BaseTemperature;
                    ley += t.LeyEnergy;
                    if (t.IsWater) water++;
                    else if (t.Terrain == Terrain.Hills || t.Terrain == Terrain.Mountain) hills++;
                    else if (t.Terrain == Terrain.Forest) forest++;
                    else if (t.Terrain == Terrain.Swamp) swamp++;
                    else if (t.Terrain == Terrain.Grassland) open++;
                }
            var land = new Pressures();
            if (n == 0) return land;
            float Share(int count, float from, float full) => MathUtil.Clamp01((count / (float)n - from) / (full - from));
            land[LandShape.Cold.Id] = MathUtil.Clamp01((10f - warmth / n) / 7f);
            land[LandShape.Deep.Id] = Share(hills, 0.08f, 0.38f);
            land[LandShape.Wood.Id] = Share(forest, 0.25f, 0.65f);
            land[LandShape.Marsh.Id] = Share(swamp, 0.02f, 0.2f);
            land[LandShape.Shore.Id] = Share(water, 0.25f, 0.7f);
            land[LandShape.Open.Id] = Share(open, 0.2f, 0.6f);
            land[LandShape.Ley.Id] = MathUtil.Clamp01((ley / n - 0.02f) / 0.08f);
            return land;
        }
    }
}
