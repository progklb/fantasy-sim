using FantasySim.Needs;
using Groundwork.Needs;
using Groundwork.UtilityAI;
using Xunit;

namespace FantasySim.Tests;

public class NeedsAndAiTests
{
    [Fact]
    public void Need_DecaysAndHarmsWhenCritical()
    {
        var def = new NeedDefinition("food", "Food", 0.1f, 0.2f, 1f, 1f);
        var needs = new NeedSet(new[] { def });
        Assert.Equal(0f, needs.Tick(1f));
        Assert.Equal(0.9, (double)needs.Satisfaction(def), 3);
        needs.Tick(8f);
        Assert.True(needs[def].IsCritical);
        Assert.True(needs.Tick(1f) > 0f);
    }

    [Fact]
    public void Need_UrgencyRisesAsSatisfactionFalls()
    {
        var need = new Need(StandardNeeds.Hunger, 0.9f);
        float low = need.Urgency;
        need.Set(0.2f);
        Assert.True(need.Urgency > low);
    }

    private sealed class Ctx { public float Hunger; public float Tired; public string? Ran; }

    private sealed class TestAction : UtilityAction<Ctx>
    {
        private readonly string _name;
        public TestAction(string name, Func<Ctx, float> input) { _name = name; Consider(name, input); }
        public override string Name => _name;
        public override ActionStatus Execute(Ctx c) { c.Ran = _name; return ActionStatus.Running; }
    }

    [Fact]
    public void UtilityBrain_PicksHighestScoringAction()
    {
        var brain = new UtilityBrain<Ctx>(new IUtilityAction<Ctx>[]
        {
            new TestAction("eat", c => c.Hunger),
            new TestAction("sleep", c => c.Tired),
        });
        var ctx = new Ctx { Hunger = 0.9f, Tired = 0.2f };
        brain.Update(ctx);
        Assert.Equal("eat", ctx.Ran);

        ctx.Hunger = 0.1f; ctx.Tired = 0.95f;
        brain.Interrupt();
        brain.Update(ctx);
        Assert.Equal("sleep", ctx.Ran);
    }

    [Fact]
    public void UtilityBrain_MomentumPreventsDithering()
    {
        var brain = new UtilityBrain<Ctx>(new IUtilityAction<Ctx>[]
        {
            new TestAction("eat", c => c.Hunger),
            new TestAction("sleep", c => c.Tired),
        }) { Momentum = 1.3f };
        var ctx = new Ctx { Hunger = 0.6f, Tired = 0.5f };
        brain.Update(ctx);
        ctx.Tired = 0.65f; // slightly higher, but within momentum
        brain.Interrupt();
        brain.Update(ctx);
        Assert.Equal("eat", ctx.Ran);
    }

    [Fact]
    public void ResponseCurves_AreClampedToUnitRange()
    {
        foreach (var curve in new[] { ResponseCurve.Linear, ResponseCurve.InverseLinear, ResponseCurve.Quadratic, ResponseCurve.Sigmoid })
            for (float x = -0.5f; x <= 1.5f; x += 0.1f)
                Assert.InRange(curve.Evaluate(x), 0f, 1f);
    }
}
