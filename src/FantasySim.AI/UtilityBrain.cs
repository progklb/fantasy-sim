using System;
using System.Collections.Generic;

namespace FantasySim.AI
{
    /// <summary>Score recorded for one action during the last decision (useful for debugging/UI).</summary>
    public readonly struct ActionScore
    {
        public readonly string Action;
        public readonly float Score;
        public ActionScore(string action, float score) { Action = action; Score = score; }
        public override string ToString() => $"{Action}={Score:0.00}";
    }

    /// <summary>
    /// Picks and runs the highest-utility action. The current action receives a momentum bonus
    /// so agents don't dither between near-equal options every tick.
    /// </summary>
    public sealed class UtilityBrain<TContext>
    {
        private readonly List<IUtilityAction<TContext>> _actions = new List<IUtilityAction<TContext>>();
        private readonly List<ActionScore> _lastScores = new List<ActionScore>();
        private int _ticksSinceDecision;

        public IUtilityAction<TContext>? Current { get; private set; }

        /// <summary>Multiplier applied to the running action's score when re-evaluating.</summary>
        public float Momentum { get; set; } = 1.25f;

        /// <summary>How often (in ticks) a running action is re-evaluated against alternatives.</summary>
        public int RethinkInterval { get; set; } = 3;

        public IReadOnlyList<ActionScore> LastScores => _lastScores;
        public IReadOnlyList<IUtilityAction<TContext>> Actions => _actions;

        public event Action<IUtilityAction<TContext>?, IUtilityAction<TContext>>? ActionChanged;

        public UtilityBrain() { }

        public UtilityBrain(IEnumerable<IUtilityAction<TContext>> actions)
        {
            _actions.AddRange(actions);
        }

        public void Add(IUtilityAction<TContext> action) => _actions.Add(action);

        /// <summary>Forces a fresh decision on the next update (e.g. after being attacked).</summary>
        public void Interrupt() => _ticksSinceDecision = int.MaxValue / 2;

        public void Update(TContext context)
        {
            _ticksSinceDecision++;
            if (Current == null || _ticksSinceDecision >= RethinkInterval)
                Decide(context);

            if (Current == null) return;

            var status = Current.Execute(context);
            if (status != ActionStatus.Running)
            {
                Current.OnExit(context);
                Current = null;
            }
        }

        private void Decide(TContext context)
        {
            _ticksSinceDecision = 0;
            _lastScores.Clear();

            IUtilityAction<TContext>? best = null;
            float bestScore = 0f;
            foreach (var action in _actions)
            {
                float s = action.Score(context);
                if (ReferenceEquals(action, Current)) s *= Momentum;
                _lastScores.Add(new ActionScore(action.Name, s));
                if (s > bestScore) { best = action; bestScore = s; }
            }

            if (best == null || ReferenceEquals(best, Current)) return;

            var previous = Current;
            previous?.OnExit(context);
            Current = best;
            best.OnEnter(context);
            ActionChanged?.Invoke(previous, best);
        }
    }
}
