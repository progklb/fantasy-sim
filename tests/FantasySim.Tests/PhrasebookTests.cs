using FantasySim.Simulation.History;
using Xunit;

namespace FantasySim.Tests;

/// <summary>The same thing happens in every world, but it should not always sound the same.</summary>
public class PhrasebookTests
{
    private static readonly string[] Ways = { "a", "b", "c", "d" };

    private static List<string> Say(int seed, int times, params string[] ways)
    {
        var book = new Phrasebook(seed);
        return Enumerable.Range(0, times).Select(_ => book.Pick("key", ways)).ToList();
    }

    [Fact]
    public void EveryWayIsHeard_BeforeOneComesBack_AndNeverTwiceInARow()
    {
        for (int seed = 0; seed < 200; seed++)
            foreach (var ways in new[] { Ways, Ways[..3], Ways[..2] })
            {
                var said = Say(seed, ways.Length * 6, ways);
                for (int i = 0; i < said.Count; i += ways.Length) Assert.Equal(ways, said.Skip(i).Take(ways.Length).OrderBy(w => w));
                for (int i = 1; i < said.Count; i++) Assert.NotEqual(said[i - 1], said[i]);
            }
    }

    [Fact]
    public void EachWorldHasItsOwnOrder_AndAlwaysTheSameOne()
    {
        Assert.Equal(Say(7, 20, Ways), Say(7, 20, Ways));
        var first = Enumerable.Range(0, 200).Select(seed => Say(seed, 1, Ways)[0]).GroupBy(w => w).ToList();
        Assert.Equal(Ways.Length, first.Count);
        Assert.All(first, g => Assert.InRange(g.Count(), 25, 80));
    }

    [Fact]
    public void TheDetailInBrackets_IsToldSomeOfTheTime()
    {
        var book = new Phrasebook(3);
        var told = Enumerable.Range(0, 300).Select(_ => book.Detail("They left[, and took the kettle].", 0.35f)).ToList();
        Assert.Equal(new[] { "They left, and took the kettle.", "They left." }, told.Distinct().OrderBy(t => t.Length).Reverse());
        Assert.InRange(told.Count(t => t.Contains("kettle")), 75, 135);
    }
}
