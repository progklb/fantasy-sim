using System;
using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.World.Structures
{
    public enum StructureKind
    {
        /// <summary>Burns wood to give warmth and light. Burns out unless refuelled.</summary>
        Campfire,
        /// <summary>Simple shelter for a family. Stores food.</summary>
        Hut,
        /// <summary>Communal hall built once a settlement grows.</summary>
        Longhouse,
        /// <summary>Built by wizards on ley lines; boosts mana regeneration.</summary>
        WizardTower,
        /// <summary>Holy site raised by clerics and druids; heals and inspires.</summary>
        Shrine,
        /// <summary>Tilled field that grows grain faster.</summary>
        Farm,
        /// <summary>Gives fresh water inside a village.</summary>
        Well,
        /// <summary>Where ore becomes tools.</summary>
        Smithy,
        /// <summary>The village store, where caravans unload and goods are swapped.</summary>
        Market
    }

    /// <summary>Static data for each structure kind.</summary>
    public sealed class StructureSpec
    {
        public StructureKind Kind { get; }
        public string Name { get; }
        public float WoodCost { get; }
        public float WorkRequired { get; }
        /// <summary>°C added to the temperature felt by occupants/neighbours.</summary>
        public float Warmth { get; }
        public int WarmthRadius { get; }
        public int Capacity { get; }
        public float MaxDurability { get; }
        /// <summary>Durability lost per day from weathering.</summary>
        public float DecayPerDay { get; }
        public bool IsShelter { get; }
        public float FoodCapacity { get; }

        public StructureSpec(StructureKind kind, string name, float woodCost, float work, float warmth, int warmthRadius,
            int capacity, float maxDurability, float decayPerDay, bool isShelter, float foodCapacity)
        {
            Kind = kind; Name = name; WoodCost = woodCost; WorkRequired = work; Warmth = warmth; WarmthRadius = warmthRadius;
            Capacity = capacity; MaxDurability = maxDurability; DecayPerDay = decayPerDay; IsShelter = isShelter;
            FoodCapacity = foodCapacity;
        }

        private static readonly StructureSpec[] Specs =
        {
            new StructureSpec(StructureKind.Campfire, "campfire", 2, 2, 14f, 2, 6, 10, 0f, false, 0),
            new StructureSpec(StructureKind.Hut, "hut", 6, 20, 12f, 0, 4, 100, 0.4f, true, 20),
            new StructureSpec(StructureKind.Longhouse, "longhouse", 24, 80, 16f, 1, 12, 250, 0.3f, true, 60),
            new StructureSpec(StructureKind.WizardTower, "wizard tower", 16, 60, 8f, 0, 2, 300, 0.2f, true, 10),
            new StructureSpec(StructureKind.Shrine, "shrine", 6, 30, 0f, 0, 0, 200, 0.2f, false, 0),
            new StructureSpec(StructureKind.Farm, "farm", 1, 10, 0f, 0, 0, 60, 0.5f, false, 0),
            new StructureSpec(StructureKind.Well, "well", 4, 30, 0f, 0, 0, 400, 0.1f, false, 0),
            new StructureSpec(StructureKind.Smithy, "smithy", 10, 40, 10f, 0, 2, 200, 0.2f, true, 0),
            new StructureSpec(StructureKind.Market, "market", 12, 40, 0f, 0, 0, 200, 0.2f, false, 0),
        };

        public static StructureSpec Of(StructureKind kind) => Specs[(int)kind];
    }

    /// <summary>A built object in the world.</summary>
    public sealed class Structure
    {
        public EntityId Id { get; }
        public StructureSpec Spec { get; }
        public GridPoint Position { get; }
        public EntityId BuilderId { get; }
        public long BuiltTick { get; }

        /// <summary>Owner household (usually the builder). May change through inheritance.</summary>
        public EntityId OwnerId { get; set; }

        /// <summary>0..1 construction progress. Not usable until complete.</summary>
        public float Progress { get; private set; }
        public float Durability { get; private set; }
        /// <summary>Hours of burn time left (campfires only).</summary>
        public float Fuel { get; set; }
        public float StoredFood { get; private set; }
        public string? Name { get; set; }
        /// <summary>Settlement this structure belongs to, if any.</summary>
        public int SettlementId { get; set; }

        public Structure(EntityId id, StructureKind kind, GridPoint position, EntityId builder, long tick)
        {
            Id = id;
            Spec = StructureSpec.Of(kind);
            Position = position;
            BuilderId = builder;
            OwnerId = builder;
            BuiltTick = tick;
            Durability = Spec.MaxDurability;
            if (kind == StructureKind.Campfire) Fuel = 12f;
        }

        public StructureKind Kind => Spec.Kind;
        public bool IsComplete => Progress >= 1f;
        public bool IsRuined => Durability <= 0f;
        public bool IsLit => Kind == StructureKind.Campfire && IsComplete && Fuel > 0f;

        /// <summary>Effective warmth provided right now.</summary>
        public float CurrentWarmth
        {
            get
            {
                if (!IsComplete) return 0f;
                if (Kind == StructureKind.Campfire) return IsLit ? Spec.Warmth : 0f;
                return Spec.Warmth * (0.4f + 0.6f * Durability / Spec.MaxDurability);
            }
        }

        public void AddWork(float amount)
        {
            if (Spec.WorkRequired <= 0) { Progress = 1f; return; }
            Progress = Math.Min(1f, Progress + amount / Spec.WorkRequired);
        }

        public void CompleteInstantly() => Progress = 1f;

        public void Weather(float days, float severity)
            => Durability = Math.Max(0f, Durability - Spec.DecayPerDay * days * severity);

        public void Repair(float amount) => Durability = Math.Min(Spec.MaxDurability, Durability + amount);

        public void Damage(float amount) => Durability = Math.Max(0f, Durability - amount);

        public float DepositFood(float amount)
        {
            float space = Spec.FoodCapacity - StoredFood;
            float stored = Math.Max(0f, Math.Min(space, amount));
            StoredFood += stored;
            return stored;
        }

        public float WithdrawFood(float amount)
        {
            float taken = Math.Min(StoredFood, Math.Max(0f, amount));
            StoredFood -= taken;
            return taken;
        }

        /// <summary>Food slowly spoils.</summary>
        public void Spoil(float fraction) => StoredFood *= (1f - fraction);

        public override string ToString() => $"{Name ?? Spec.Name} {Position}";
    }
}
