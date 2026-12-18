using System;

namespace FantasySim.Simulation.Creatures
{
    /// <summary>What a creature is carrying. Food is measured in meals (one meal ≈ half a day's hunger for a human).</summary>
    public sealed class Inventory
    {
        public float Food { get; private set; }
        public float Wood { get; private set; }
        /// <summary>Magical herbs (moonpetal) that restore mana and heal.</summary>
        public float Herbs { get; private set; }
        /// <summary>Treasure; dragons hoard it, sapients trade it for favour.</summary>
        public float Gold { get; private set; }

        public float Capacity { get; set; } = 10f;

        public float Load => Food + Wood + Herbs;
        public float FreeSpace => Math.Max(0f, Capacity - Load);

        public float AddFood(float meals) => Food += Take(meals);
        public float AddWood(float amount) => Wood += Take(amount);
        public float AddHerbs(float amount) => Herbs += Take(amount);
        public void AddGold(float amount) => Gold += Math.Max(0f, amount);

        private float Take(float amount) => Math.Max(0f, Math.Min(FreeSpace, amount));

        public float TakeFood(float meals) { float t = Math.Min(Food, meals); Food -= t; return t; }
        public float TakeWood(float amount) { float t = Math.Min(Wood, amount); Wood -= t; return t; }
        public float TakeHerbs(float amount) { float t = Math.Min(Herbs, amount); Herbs -= t; return t; }
        public float TakeGold(float amount) { float t = Math.Min(Gold, amount); Gold -= t; return t; }

        public void Spoil(float fraction) => Food *= 1f - fraction;

        public void Clear() { Food = 0; Wood = 0; Herbs = 0; Gold = 0; }
    }
}
