using FantasySim.Core;
using FantasySim.Stats;
using Xunit;

namespace FantasySim.Tests;

public class CoreTests
{
    [Fact]
    public void Rng_SameSeed_SameSequence()
    {
        var a = new Rng(42); var b = new Rng(42);
        for (int i = 0; i < 100; i++) Assert.Equal(a.NextUInt(), b.NextUInt());
    }

    [Fact]
    public void Rng_RangeIsInclusive()
    {
        var rng = new Rng(1);
        var seen = new HashSet<int>();
        for (int i = 0; i < 1000; i++) seen.Add(rng.Range(1, 6));
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, seen.OrderBy(x => x));
    }

    [Fact]
    public void EventBus_DeliversToTypedAndGlobalSubscribers_AndUnsubscribes()
    {
        var bus = new EventBus();
        int typed = 0, all = 0;
        var sub = bus.Subscribe<TestEvent>(_ => typed++);
        bus.SubscribeAll(_ => all++);
        bus.Publish(new TestEvent());
        sub.Dispose();
        bus.Publish(new TestEvent());
        Assert.Equal(1, typed);
        Assert.Equal(2, all);
    }

    private sealed class TestEvent : ISimEvent { public long Tick => 0; }

    [Theory]
    [InlineData("2d6+3", 2, 6, 3)]
    [InlineData("d20", 1, 20, 0)]
    [InlineData("3d4-1", 3, 4, -1)]
    public void Dice_Parse(string text, int count, int sides, int bonus)
    {
        var d = Dice.Parse(text);
        Assert.Equal((count, sides, bonus), (d.Count, d.Sides, d.Bonus));
    }

    [Fact]
    public void Dice_RollsStayInRange()
    {
        var rng = new Rng(7); var d = new Dice(3, 6, 2);
        for (int i = 0; i < 500; i++) Assert.InRange(d.Roll(rng), d.Min, d.Max);
    }

    [Fact]
    public void AbilityModifier_FollowsD20Rules()
    {
        var s = new AbilityScores(18, 10, 9, 3, 12, 20);
        Assert.Equal(4, s.Modifier(Ability.Strength));
        Assert.Equal(0, s.Modifier(Ability.Dexterity));
        Assert.Equal(-1, s.Modifier(Ability.Constitution));
        Assert.Equal(-4, s.Modifier(Ability.Intelligence));
        Assert.Equal(5, s.Modifier(Ability.Charisma));
    }
}
