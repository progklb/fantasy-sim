using System;

namespace FantasySim.Core
{
    /// <summary>Stable identifier for any simulated entity. Ids are never reused within a world.</summary>
    public readonly struct EntityId : IEquatable<EntityId>, IComparable<EntityId>
    {
        public readonly int Value;
        public EntityId(int value) { Value = value; }

        public static readonly EntityId None = new EntityId(0);
        public bool IsNone => Value == 0;

        public bool Equals(EntityId other) => Value == other.Value;
        public override bool Equals(object? obj) => obj is EntityId o && o.Value == Value;
        public override int GetHashCode() => Value;
        public int CompareTo(EntityId other) => Value.CompareTo(other.Value);
        public static bool operator ==(EntityId a, EntityId b) => a.Value == b.Value;
        public static bool operator !=(EntityId a, EntityId b) => a.Value != b.Value;
        public override string ToString() => "#" + Value;
    }

    /// <summary>Hands out monotonically increasing entity ids.</summary>
    public sealed class IdGenerator
    {
        private int _next = 1;
        public EntityId Next() => new EntityId(_next++);
    }
}
