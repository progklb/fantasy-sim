using System;
using System.Collections.Generic;

namespace FantasySim.Core
{
    /// <summary>Integer position on the world grid.</summary>
    public readonly struct GridPoint : IEquatable<GridPoint>
    {
        public readonly int X;
        public readonly int Y;

        public GridPoint(int x, int y) { X = x; Y = y; }

        public static readonly GridPoint Zero = new GridPoint(0, 0);

        public static readonly GridPoint[] Directions8 =
        {
            new GridPoint(1, 0), new GridPoint(-1, 0), new GridPoint(0, 1), new GridPoint(0, -1),
            new GridPoint(1, 1), new GridPoint(-1, -1), new GridPoint(1, -1), new GridPoint(-1, 1)
        };

        public static GridPoint operator +(GridPoint a, GridPoint b) => new GridPoint(a.X + b.X, a.Y + b.Y);
        public static GridPoint operator -(GridPoint a, GridPoint b) => new GridPoint(a.X - b.X, a.Y - b.Y);
        public static bool operator ==(GridPoint a, GridPoint b) => a.X == b.X && a.Y == b.Y;
        public static bool operator !=(GridPoint a, GridPoint b) => !(a == b);

        /// <summary>Chebyshev distance: number of 8-way steps between points.</summary>
        public int StepsTo(GridPoint other) => Math.Max(Math.Abs(X - other.X), Math.Abs(Y - other.Y));

        public float DistanceTo(GridPoint other)
        {
            int dx = X - other.X, dy = Y - other.Y;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>One 8-way step from this point towards a target.</summary>
        public GridPoint StepTowards(GridPoint target)
            => new GridPoint(X + Math.Sign(target.X - X), Y + Math.Sign(target.Y - Y));

        public GridPoint StepAwayFrom(GridPoint threat)
        {
            int dx = Math.Sign(X - threat.X), dy = Math.Sign(Y - threat.Y);
            if (dx == 0 && dy == 0) dx = 1;
            return new GridPoint(X + dx, Y + dy);
        }

        public IEnumerable<GridPoint> Neighbours()
        {
            foreach (var d in Directions8) yield return this + d;
        }

        public bool Equals(GridPoint other) => this == other;
        public override bool Equals(object? obj) => obj is GridPoint p && p == this;
        public override int GetHashCode() => (X * 73856093) ^ (Y * 19349663);
        public override string ToString() => $"({X},{Y})";
    }
}
