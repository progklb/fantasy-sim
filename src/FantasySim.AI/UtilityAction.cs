using System;
using System.Collections.Generic;

namespace FantasySim.AI
{
    public enum ActionStatus { Running, Succeeded, Failed }

    /// <summary>Something an agent can decide to do. Actions may span many ticks.</summary>
    public interface IUtilityAction<TContext>
    {
        string Name { get; }

        /// <summary>Utility in 0..1 (may exceed 1 via weight). Zero means "not possible now".</summary>
        float Score(TContext context);

        void OnEnter(TContext context);
        ActionStatus Execute(TContext context);
        void OnExit(TContext context);
    }

    /// <summary>
    /// Base class combining multiplicative considerations with the "compensation factor" so that
    /// actions with many considerations aren't unfairly penalised. Subclasses implement the behaviour.
    /// </summary>
    public abstract class UtilityAction<TContext> : IUtilityAction<TContext>
    {
        /// <summary>Rules, not state: a subclass always sets these up in its constructor.</summary>
        [NonSerialized] private readonly List<IConsideration<TContext>> _considerations = new List<IConsideration<TContext>>();

        public abstract string Name { get; }

        /// <summary>Multiplier applied after considerations; lets designers bias whole behaviours.</summary>
        public float Weight { get; set; } = 1f;

        public IReadOnlyList<IConsideration<TContext>> Considerations => _considerations;

        protected UtilityAction<TContext> Consider(IConsideration<TContext> c)
        {
            _considerations.Add(c);
            return this;
        }

        protected UtilityAction<TContext> Consider(string name, Func<TContext, float> input, ResponseCurve curve)
            => Consider(new Consideration<TContext>(name, input, curve));

        protected UtilityAction<TContext> Consider(string name, Func<TContext, float> input)
            => Consider(new Consideration<TContext>(name, input));

        /// <summary>Cheap pre-check. Return false to skip scoring entirely.</summary>
        protected virtual bool IsAvailable(TContext context) => true;

        /// <summary>
        /// Final multiplier applied after considerations. Override for cross-cutting effects such as
        /// a cooldown after failure, so agents do not retry an impossible action forever.
        /// </summary>
        protected virtual float Modifier(TContext context) => 1f;

        public float Score(TContext context)
        {
            if (!IsAvailable(context)) return 0f;
            if (_considerations.Count == 0) return Weight * Modifier(context);

            float score = 1f;
            foreach (var c in _considerations)
            {
                float s = c.Score(context);
                if (s <= 0f) return 0f;
                score *= s;
            }
            // Compensation factor (Dave Mark, "Building a Better Centaur").
            float modFactor = 1f - 1f / _considerations.Count;
            float makeUp = (1f - score) * modFactor;
            score += makeUp * score;
            return score * Weight * Modifier(context);
        }

        public virtual void OnEnter(TContext context) { }
        public abstract ActionStatus Execute(TContext context);
        public virtual void OnExit(TContext context) { }

        public override string ToString() => Name;
    }
}
