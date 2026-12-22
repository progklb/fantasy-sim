using FantasySim.Economy;
using FantasySim.Simulation;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Trade;
using FantasySim.World.Map;
using FantasySim.World.Navigation;
using Groundwork.Foundation;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

public class EconomyTests
{
    private static Market NewMarket(params (Good Good, float Stock, float Want)[] goods)
    {
        var m = new Market(StandardGoods.All);
        foreach (var (g, stock, want) in goods) { m.SetStock(g, stock); m.SetWant(g, want); }
        return m;
    }

    [Fact]
    public void Prices_RiseWithShortage_AndFallWithPlenty()
    {
        var m = NewMarket((StandardGoods.Tools, 10, 10));
        Assert.Equal(1.0, (double)m.Dearness(StandardGoods.Tools), 2);
        m.Take(StandardGoods.Tools, 9);
        Assert.True(m.Dearness(StandardGoods.Tools) > 3f);
        Assert.InRange(m.Shortage(StandardGoods.Tools), 0.89f, 0.91f);
        m.Add(StandardGoods.Tools, 500);
        Assert.Equal(Market.CheapestPrice, m.Dearness(StandardGoods.Tools));
        Assert.Equal(501.0, (double)m.Take(StandardGoods.Tools, 9999), 2);
        Assert.Equal(0f, m.Stock(StandardGoods.Tools));
    }

    [Fact]
    public void Barter_SendsWhatIsPlentiful_AndBringsBackWhatIsLacking()
    {
        var hills = NewMarket((StandardGoods.Tools, 30, 5), (StandardGoods.Food, 5, 40));
        var river = NewMarket((StandardGoods.Tools, 0, 8), (StandardGoods.Food, 90, 30));
        var deal = Barter.Plan(hills, river, 20f);
        Assert.True(deal.IsWorthwhile);
        Assert.Equal(StandardGoods.Tools, deal.Exports[0].Good);
        Assert.Equal(StandardGoods.Food, deal.Imports[0].Good);
        Assert.True(deal.Exports.Sum(l => l.Amount * l.Good.Bulk) <= 20f);
        Assert.True(deal.Imports.Sum(l => l.Amount * l.Good.Bulk) <= 20f);
        // Neither side gives far more than it gets.
        Assert.InRange(deal.Imports.Sum(l => l.Value) / deal.Exports.Sum(l => l.Value), 0.5f, 1.3f);

        Assert.False(Barter.Plan(hills, hills, 20f).IsWorthwhile);
    }

    [Fact]
    public void Hosts_DoNotSellWhatTheyNeedThemselves()
    {
        var home = NewMarket((StandardGoods.Tools, 30, 5), (StandardGoods.Food, 5, 40));
        var plan = Barter.Plan(home, NewMarket((StandardGoods.Tools, 0, 8), (StandardGoods.Food, 90, 30)), 20f);
        var starving = NewMarket((StandardGoods.Tools, 0, 8), (StandardGoods.Food, 4, 30));
        Assert.DoesNotContain(Barter.Repay(20f, plan, home, starving, 20f), l => l.Good == StandardGoods.Food);
    }

    [Fact]
    public void Practice_MakesSpecialists_KnownForWhatTheirNeighboursCannotDo()
    {
        Market a = NewMarket(), b = NewMarket();
        for (int i = 0; i < 300; i++)
        {
            a.Practise(StandardGoods.Food, 1f); b.Practise(StandardGoods.Food, 1f);
            a.Practise(StandardGoods.Ore, 1f);
        }
        Assert.Equal(StandardGoods.Ore, a.Speciality(new[] { b }));
        Assert.True(b.Mastery(StandardGoods.Food) > a.Mastery(StandardGoods.Food)); // time spent mining is not spent fishing
        a.Forget(0.9f);
        Assert.Null(a.Speciality(new[] { b }));
    }

    [Fact]
    public void Commons_ShowsWhereTwoCommunitiesLiveFromTheSameLand()
    {
        var land = new Commons(patch: 3);
        var lake = new GridPoint(10, 10);
        for (int i = 0; i < 5; i++) { land.Visit(1, "fishing", lake); land.Visit(2, "fishing", new GridPoint(11, 11)); }
        land.Visit(1, "hunting", new GridPoint(30, 30), 20f);
        var shared = Assert.Single(land.Overlaps());
        Assert.Equal((1, 2), shared.Key);
        var ground = Assert.Single(shared.Value);
        Assert.Equal("fishing", ground.Use);
        Assert.True(ground.Place.StepsTo(lake) <= 2);
        for (int i = 0; i < 60; i++) land.Fade(0.1f);
        Assert.Empty(land.Overlaps());
    }

    [Fact]
    public void Traffic_WearsRoads_WhichTravellersThenPrefer()
    {
        var sim = Sim.Create(SimulationConfig.Default(5));
        var forest = sim.World.Map.AllTiles.First(t => t.Terrain == Terrain.Forest);
        Assert.False(forest.IsRoad);
        float before = forest.MoveCost;
        for (int i = 0; i < 30; i++) forest.Tread(1f);
        Assert.True(forest.IsRoad);
        Assert.True(forest.MoveCost < before);
    }

    [Fact]
    public void Villages_Trade_AndEveryLandQuarrelIsOverLandBothUse()
    {
        var sim = Sim.Create(SimulationConfig.Default(11));
        int home = 0, traded = 0, quarrels = 0;
        sim.Events.Subscribe<CaravanReturnedEvent>(_ => home++);
        sim.Events.Subscribe<CaravanTradedEvent>(e =>
        {
            traded++;
            Assert.NotEmpty(e.Given);
            Assert.False(sim.Diplomacy.Ledger.AtWar(e.Home.Id, e.Host.Id));
        });
        sim.Events.Subscribe<QuarrelEvent>(e =>
        {
            if (!e.Cause.Contains(" near ")) return;
            quarrels++;
            var uses = new[] { LandUse.Water, LandUse.Fishing, LandUse.Forage, LandUse.Hunting, LandUse.Timber, LandUse.Mining, LandUse.Herbs };
            string use = uses.Single(u => e.Cause.StartsWith(LandUse.PlaceName(u)));
            Assert.True(sim.Trade.Commons.UseBy(e.A.Id, use, e.Place) >= 1f);
            Assert.True(sim.Trade.Commons.UseBy(e.B.Id, use, e.Place) >= 1f);
        });
        sim.RunYears(3);

        Assert.True(traded > 0 && home > 0, $"traded {traded}, home {home}");
        Assert.True(quarrels > 0);
        var snap = sim.TakeSnapshot();
        Assert.NotEmpty(snap.Routes);
        Assert.All(snap.Settlements.Where(s => s.Economy != null).SelectMany(s => s.Economy!.Goods), g => Assert.True(g.Stock >= 0f && g.Price > 0f));
        // Nobody is on the road for a caravan or a gang that no longer exists.
        Assert.All(sim.Creatures.All.Where(c => c.CaravanId != 0), c => Assert.Contains(sim.Caravans.Caravans, x => x.Members.Contains(c.Id)));
        Assert.All(sim.Creatures.All.Where(c => c.GangId != 0), c => Assert.Contains(sim.Bandits.Gangs, g => g.Members.Contains(c.Id)));
    }
}
