using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Simulation;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Saving;
using FantasySim.World.Structures;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>Every system can be left out of a world. The rest goes on, and nothing of it is left behind.</summary>
public class WorldSystemsTests
{
    private const int Days = 60;

    /// <summary>A restless world, in which everything that can happen does so within two years.</summary>
    private static SimulationConfig Restless(WorldSystems systems)
    {
        var config = new SimulationConfig { Seed = 2, Systems = systems };
        var t = config.Tuning;
        t.Diplomacy.Quarrelsomeness = 5f;
        t.Diplomacy.AllianceHaste = t.War.Haste = 1f;
        t.Religion.ProphetChance = 1f;
        t.Trade.CaravanChance = 1f;
        t.Bandits.GangChance = 1f;
        t.Bandits.SmallestGang = 1;
        t.Artifacts.MasterworkChance = 0.1f;
        t.Enchantments.Chance = 1f;
        t.Tales.TellingChance = 1f;
        t.Plagues.Chance = 0.2f;
        t.Ambitions.Chance = 0.5f;
        t.Dragons.WakingChance = 1f;
        return config;
    }

    /// <summary>Which systems left a trace in a world.</summary>
    private sealed class Traces
    {
        public WorldSystems Seen { get; private set; }
        private readonly Sim _sim;

        public Traces(Sim sim)
        {
            _sim = sim;
            On<RiteHeldEvent>(WorldSystems.Culture);
            On<TraditionEvent>(WorldSystems.Culture);
            On<TabooBrokenEvent>(WorldSystems.Culture);
            On<PrayerEvent>(WorldSystems.Religion);
            On<CultFoundedEvent>(WorldSystems.Religion);
            On<PactEvent>(WorldSystems.Diplomacy);
            On<QuarrelEvent>(WorldSystems.Diplomacy);
            On<WarDeclaredEvent>(WorldSystems.War);
            On<WarJoinedEvent>(WorldSystems.War);
            On<BattleEvent>(WorldSystems.War);
            On<CaravanDepartedEvent>(WorldSystems.Trade);
            On<GangFormedEvent>(WorldSystems.Bandits);
            On<ArtifactEvent>(WorldSystems.Artifacts);
            On<SpellCastEvent>(WorldSystems.Spells);
            On<KindAroseEvent>(WorldSystems.Evolution);
            On<OutbreakEvent>(WorldSystems.Plagues);
            On<AmbitionFormedEvent>(WorldSystems.Ambitions);
            On<PlanStepEvent>(WorldSystems.Ambitions);
            On<RumourEvent>(WorldSystems.Rumours);
            On<DragonEvent>(WorldSystems.Dragons);
            On<FamilyMomentEvent>(WorldSystems.FamilyStories);
            On<WarMomentEvent>(WorldSystems.WarStories);
            On<VillageMomentEvent>(WorldSystems.VillageStories);
        }

        private void On<T>(WorldSystems system) where T : class => _sim.Events.Subscribe<T>(_ => Seen |= system);

        /// <summary>Adds what can be found in the world itself.</summary>
        public WorldSystems LookAround()
        {
            if (_sim.World.Structures.All.Any(s => s.Kind == StructureKind.Shrine)) Seen |= WorldSystems.Religion;
            if (_sim.Creatures.All.Any(c => c.Customs.All.Any())) Seen |= WorldSystems.Culture;
            if (_sim.Diplomacy.Ledger.Relations.Any()) Seen |= WorldSystems.Diplomacy;
            if (_sim.Trade.Villages.Any()) Seen |= WorldSystems.Trade;
            if (_sim.Artifacts.Registry.All.Any(a => a.Magic != Enchantment.None)) Seen |= WorldSystems.Enchantments;
            if (_sim.Tales.Book.Tales.Any()) Seen |= WorldSystems.Tales;
            return Seen;
        }
    }

    [Fact]
    public void ARestlessWorld_ShowsTracesOfNearlyEverySystem()
    {
        var sim = Sim.Create(Restless(WorldSystems.All));
        var traces = new Traces(sim);
        sim.RunDays(Days);
        // New peoples and newcomers take longer than two years.
        Assert.Equal(WorldSystems.All & ~(WorldSystems.Evolution | WorldSystems.Migration), traces.LookAround() & ~WorldSystems.Evolution);
    }

    [Theory]
    [InlineData(WorldSystems.Culture)]
    [InlineData(WorldSystems.Religion)]
    [InlineData(WorldSystems.Diplomacy)]
    [InlineData(WorldSystems.War)]
    [InlineData(WorldSystems.Trade)]
    [InlineData(WorldSystems.Bandits)]
    [InlineData(WorldSystems.Artifacts)]
    [InlineData(WorldSystems.Enchantments)]
    [InlineData(WorldSystems.Spells)]
    [InlineData(WorldSystems.Tales)]
    [InlineData(WorldSystems.Evolution)]
    [InlineData(WorldSystems.Plagues)]
    [InlineData(WorldSystems.Migration)]
    [InlineData(WorldSystems.Ambitions)]
    [InlineData(WorldSystems.Rumours)]
    [InlineData(WorldSystems.Dragons)]
    [InlineData(WorldSystems.All)]
    public void AWorldWithoutASystem_GoesOn_WithNoTraceOfIt(WorldSystems without)
    {
        var sim = Sim.Create(Restless(WorldSystems.All & ~without));
        var traces = new Traces(sim);
        sim.RunDays(Days);

        Assert.True(sim.Creatures.All.Count(c => c.Species.IsSapient) > 40);
        Assert.Equal(WorldSystems.None, traces.LookAround() & ~sim.Systems);
        sim.TakeSnapshot();

        var file = new MemoryStream();
        WorldSave.Write(sim, file);
        var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
        var after = new Traces(loaded);
        loaded.RunDays(1);
        Assert.Equal(sim.Systems, loaded.Systems);
        Assert.Equal(WorldSystems.None, after.LookAround() & ~loaded.Systems);
    }

    [Fact]
    public void EverySystem_IsTried()
    {
        var tried = typeof(WorldSystemsTests).GetMethod(nameof(AWorldWithoutASystem_GoesOn_WithNoTraceOfIt))!.GetCustomAttributesData()
            .Where(a => a.AttributeType == typeof(InlineDataAttribute))
            .Select(a => (WorldSystems)((IReadOnlyList<System.Reflection.CustomAttributeTypedArgument>)a.ConstructorArguments[0].Value!)[0].Value!);
        // The stories have a test of their own, in StoryBoundaryTests.
        Assert.Empty(WorldSystemsInfo.Each.Where(s => !WorldSystems.Stories.Includes(s)).Except(tried));
    }

    [Theory]
    [InlineData(WorldSystems.Diplomacy, WorldSystems.Diplomacy | WorldSystems.War | WorldSystems.WarStories)]
    [InlineData(WorldSystems.War, WorldSystems.War | WorldSystems.WarStories)]
    [InlineData(WorldSystems.Trade, WorldSystems.Trade | WorldSystems.Bandits)]
    [InlineData(WorldSystems.Artifacts, WorldSystems.Artifacts | WorldSystems.Enchantments)]
    [InlineData(WorldSystems.Culture, WorldSystems.Culture)]
    public void ASystem_IsLeftOut_WhenWhatItNeedsIsMissing(WorldSystems without, WorldSystems missing)
        => Assert.Equal(WorldSystems.All & ~missing, (WorldSystems.All & ~without).ThatCanWork());

    [Fact]
    public void WithoutWar_NotEvenTheMadGoToWar()
    {
        var sim = Sim.Create(Restless(WorldSystems.All & ~WorldSystems.War));
        sim.RunDays(3);
        foreach (var s in sim.Settlements.All.ToList())
            if (sim.Creatures.Get(s.LeaderId) is { } leader) Assert.Null(sim.Diplomacy.WageMadWar(s, leader));
        Assert.Empty(sim.Diplomacy.Ledger.Wars);
    }
}
