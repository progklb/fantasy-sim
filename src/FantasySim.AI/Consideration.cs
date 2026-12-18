using System;

namespace FantasySim.AI
{
    /// <summary>One factor in an action's utility, e.g. "how hungry am I" or "how far is the food".</summary>
    public interface IConsideration<in TContext>
    {
        string Name { get; }
        float Score(TContext context);
    }

    /// <summary>A consideration built from an input function (normalised 0..1) and a response curve.</summary>
    public sealed class Consideration<TContext> : IConsideration<TContext>
    {
        private readonly Func<TContext, float> _input;
        private readonly ResponseCurve _curve;

        public string Name { get; }

        public Consideration(string name, Func<TContext, float> input, ResponseCurve curve)
        {
            Name = name;
            _input = input ?? throw new ArgumentNullException(nameof(input));
            _curve = curve;
        }

        public Consideration(string name, Func<TContext, float> input) : this(name, input, ResponseCurve.Linear) { }

        public float Score(TContext context) => _curve.Evaluate(_input(context));
    }
}
