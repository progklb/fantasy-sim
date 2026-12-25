using FantasySim.Core;
using FantasySim.Simulation;
using FantasySim.Simulation.Saving;
using Groundwork.Saves;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

public class SaveTests
{
    private static Sim NewWorld(int seed) => Sim.Create(SimulationConfig.Default(seed));

    private static byte[] Save(Sim sim)
    {
        var m = new MemoryStream();
        WorldSave.Write(sim, m);
        return m.ToArray();
    }

    private static Sim Load(byte[] save) => WorldSave.Read(new MemoryStream(save));

    /// <summary>Everything the two worlds remember, down to the last private field.</summary>
    private static byte[] State(Sim sim)
    {
        byte[] state = Array.Empty<byte>();
        SaveFile.Read(new MemoryStream(Save(sim)), (_, s) => { var m = new MemoryStream(); s.CopyTo(m); state = m.ToArray(); });
        return state;
    }

    [Theory]
    [InlineData(42, 1, 40)]
    [InlineData(7, 90, 20)]
    [InlineData(11, 60, 25)]
    public void ALoadedWorld_CarriesOnExactlyLikeTheOriginal(int seed, int daysBefore, int daysAfter)
    {
        var original = NewWorld(seed);
        original.RunDays(daysBefore);
        original.Run(5); // in the middle of a day, with people halfway through things
        var loaded = Load(Save(original));
        Assert.True(State(original).AsSpan().SequenceEqual(State(loaded)), "The loaded world is not the one that was saved.");

        for (int day = 0; day < daysAfter; day++)
        {
            original.RunDays(1);
            loaded.RunDays(1);
            Assert.Equal(original.Creatures.All.Select(c => (c.Id, c.Position, c.HitPoints)), loaded.Creatures.All.Select(c => (c.Id, c.Position, c.HitPoints)));
        }

        Assert.Equal(original.Chronicle.Entries.Select(e => e.ToString()), loaded.Chronicle.Entries.Select(e => e.ToString()));
        Assert.True(State(original).AsSpan().SequenceEqual(State(loaded)), "The worlds have drifted apart.");
    }

    [Fact]
    public void Saving_ChangesNothing_AndCarriesOutWaitingCommands()
    {
        var saved = NewWorld(5);
        var untouched = NewWorld(5);
        saved.RunDays(5); untouched.RunDays(5);
        Save(saved);
        saved.RunDays(5); untouched.RunDays(5);
        Assert.Equal(untouched.Creatures.All.Select(c => (c.Id, c.Position)), saved.Creatures.All.Select(c => (c.Id, c.Position)));

        int unicorns = saved.Creatures.All.Count(c => c.Species.Id == "unicorn");
        saved.Divine.Spawn("unicorn", saved.Creatures.All[0].Position, 2);
        var loaded = Load(Save(saved));
        loaded.Step();
        Assert.Equal(unicorns + 2, loaded.Creatures.All.Count(c => c.Species.Id == "unicorn"));
    }

    /// <summary>Made by 0.7.0, before the random numbers, grid and ordered map moved to Groundwork: seed 42, 40 by 24, one year.</summary>
    [Fact]
    public void ASave_FromBeforeGroundwork_StillLoads()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Saves", "0.7.0.save"));
        var loaded = WorldSave.Read(file);

        Assert.Equal(42, loaded.Config.Seed);
        Assert.Equal(2, loaded.Clock.Year);
        // Anything whose type is no longer known is left out without a word, so look at one of each kind that moved.
        Assert.True(loaded.Creatures.All.Select(c => c.Position).Distinct().Count() > 20, "The creatures lost their positions.");
        Assert.Equal(491312644u, loaded.Rng.NextUInt()); // the next number when it was saved
        Assert.NotEmpty(loaded.Diplomacy.Ledger.Relations);
        // People there have never heard of training or ambitions, which came in 0.21.0.
        Assert.All(loaded.TakeSnapshot().Creatures, c => Assert.All(c.Trained, points => Assert.Equal(0, points)));
        Assert.True(loaded.Ambitions.IsOn, "Nobody left ambitions out on purpose.");
        loaded.RunDays(5);
    }

    [Fact]
    public void ASave_FromANewerVersion_IsRefused()
    {
        var save = new MemoryStream();
        SaveFile.Write(save, new SaveInfo { Game = WorldSave.Game, GameVersion = "99.0.0" }, _ => { });
        save.Position = 0;
        Assert.Contains("newer", Assert.Throws<SaveException>(() => WorldSave.Read(save)).Message);
    }
}
