using FantasySim.Genetics;
using Groundwork.Foundation;
using Xunit;

namespace FantasySim.Tests;

public class GeneticsTests
{
    private static readonly GeneTemplate[] Templates =
    {
        new GeneTemplate("size", 0.5f, 0.2f),
        new GeneTemplate("speed", 0.5f, 0.2f, Inheritance.HighDominant),
    };

    [Fact]
    public void Cross_ChildInheritsAllelesFromParents()
    {
        var rng = new Rng(3);
        var mum = Genome.Random(rng, Templates);
        var dad = Genome.Random(rng, Templates);
        var child = Genome.Cross(mum, dad, rng, new MutationSettings(0f, 0f));
        Assert.Equal(mum.Count, child.Count);
        foreach (var gene in child.Genes)
        {
            var parentAlleles = new[] { mum.GetGene(gene.Key)!, dad.GetGene(gene.Key)! }
                .SelectMany(g => new[] { g.AlleleA, g.AlleleB }).ToList();
            Assert.Contains(gene.AlleleA, parentAlleles);
            Assert.Contains(gene.AlleleB, parentAlleles);
        }
    }

    [Fact]
    public void Distance_IsZeroToSelf_AndPositiveToStranger()
    {
        var rng = new Rng(5);
        var a = Genome.Random(rng, Templates);
        var b = Genome.Random(rng, Templates);
        Assert.Equal(0f, a.DistanceTo(a));
        Assert.True(a.DistanceTo(b) > 0f);
    }
}
