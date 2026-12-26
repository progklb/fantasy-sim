using System.Text.RegularExpressions;
using FantasySim.Core;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.History;
using FantasySim.Simulation.Saving;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>Every line says whom and what its names mean, also when two people share one.</summary>
public class MentionTests
{
    private readonly Sim _sim = Sim.Create(SimulationConfig.Default(7));

    public MentionTests() => _sim.RunDays(3);

    private List<Creature> Adults() => _sim.Creatures.All.Where(c => c.Species.IsSapient && c.IsAlive && c.IsAdult(_sim.Clock) && c.SettlementId != 0).ToList();
    private static void Call(Creature c, string name, string family) { typeof(Creature).GetProperty("Name")!.SetValue(c, name); c.FamilyName = family; }
    private static string Full(Creature c) => $"{c.Name} {c.FamilyName}";
    private int[] Ids(string text, params Creature[] about) => _sim.Names.In(text, about: about.Select(c => c.Id)).Select(m => m.Id).ToArray();

    /// <summary>Someone who has died, and their living child of the same name.</summary>
    private (Creature Parent, Creature Child, Creature Other) Namesakes()
    {
        var all = Adults();
        var child = all.First(c => c.Children.Count == 0);
        var parent = all.First(c => c != child && c.PartnerId.IsNone);
        var other = all.First(c => c != child && c != parent);
        Call(parent, "Zorbek", "Quill"); Call(child, "Zorbek", "Quill");
        typeof(Creature).GetProperty("FatherId")!.SetValue(child, parent.Id);
        parent.Children.Add(child.Id);
        parent.BirthTick = child.BirthTick - 100;
        _sim.Kill(parent, "plague", null);
        _sim.Step();
        return (parent, child, other);
    }

    [Fact]
    public void EveryName_InAWholeWorld_IsFound()
    {
        _sim.RunYears(3);
        var spells = new HashSet<string>(_sim.Chronicle.Entries.Select(e => Regex.Match(e.Text, " cast (.*) for the first time")).Where(m => m.Success).SelectMany(m => m.Groups[1].Value.Split(' ')));
        var kinds = new HashSet<MentionKind>();
        void Check(string text, IReadOnlyList<Mention> mentions)
        {
            int last = 0;
            foreach (var m in mentions)
            {
                Assert.True(m.Start >= last, text);
                last = m.Start + m.Length;
                string name = m.Kind switch
                {
                    MentionKind.Person or MentionKind.Beast => _sim.FindCreature(new EntityId(m.Id))!.Name,
                    MentionKind.Village => _sim.Settlements.Find(m.Id)!.Name,
                    MentionKind.Artifact => _sim.Artifacts.Registry.Get(m.Id)!.Name,
                    _ => "",
                };
                Assert.StartsWith(name, m.In(text), StringComparison.OrdinalIgnoreCase);
                kinds.Add(m.Kind);
            }
            // Whatever has a capital in the middle of a sentence is a name, a title that someone has just been given, or a spell.
            foreach (Match word in Regex.Matches(text, @"(?<=[a-z,;:] )[A-Z][\w'-]*"))
                if (!mentions.Any(m => word.Index >= m.Start && word.Index < m.Start + m.Length)) Assert.True(spells.Contains(word.Value) || text.Contains("known as the " + word.Value), $"{word.Value}: {text}");
        }
        foreach (var e in _sim.Chronicle.Entries) { Check(e.Text, e.Mentions); if (e.Why != null) Check(e.Why, e.WhyMentions); }
        foreach (var c in Adults().Take(25)) foreach (var e in _sim.Lives.Of(c.Id)!.Events) { Check(e.Text, e.Mentions); if (e.Why != null) Check(e.Why, e.WhyMentions); }
        Assert.Superset(new HashSet<MentionKind> { MentionKind.Person, MentionKind.Beast, MentionKind.Village, MentionKind.Artifact }, kinds);
    }

    [Fact]
    public void TwoPeople_WithTheSameName_AreToldApart()
    {
        var (parent, child, other) = Namesakes();
        int p = parent.Id.Value, c = child.Id.Value, o = other.Id.Value;

        Assert.Equal(new[] { c }, Ids("Zorbek Quill found a hat."));
        Assert.Equal(new[] { p }, Ids("Zorbek Quill found a hat.", parent));
        Assert.Equal(new[] { o, c, p }, Ids($"{Full(other)} named the child Zorbek, after Zorbek Quill, their partner, who died of plague a year ago.", other, parent));
        Assert.Equal(new[] { p, c }, Ids("Zorbek Quill, the father of Zorbek, was slain by a wolf.", parent));
        Assert.Equal(new[] { c, o, p }, Ids($"Zorbek Quill was born to {Full(other)} and Zorbek Quill.", child, other, parent));
        Assert.Equal(new[] { o, p }, Ids($"{Full(other)} sat at the grave of Zorbek Quill all night."));
    }

    [Fact]
    public void FirstNames_MeanWhoeverTheLineIsAbout_AndNobodyIfItCouldBeEither()
    {
        var all = Adults();
        var village = all.GroupBy(c => c.SettlementId).First(g => g.Count() >= 4).ToList();
        Call(village[0], "Zorbek", "Quill"); Call(village[1], "Zorbek", "Hatter");
        string place = _sim.Settlements.Get(village[0].SettlementId)!.Name;

        Assert.Equal(new[] { village[1].Id.Value }, Ids("Zorbek found a hat.", village[1]));
        Assert.Equal(new[] { village[1].Id.Value, village[1].Id.Value }, Ids("Zorbek Hatter found a hat. Zorbek kept it."));
        Assert.Equal(new[] { village[0].SettlementId }, Ids($"Somebody in {place} saw how Zorbek found a hat."));
    }

    [Fact]
    public void TitlesAreAPartOfTheName_AndOldSavesFindTheirNamesAgain()
    {
        var c = Adults()[0];
        c.Epithet = "the Hatless";
        _sim.Chronicle.Note(_sim.Clock.Tick, $"{Full(c)} the Hatless lost a hat.", 2, null);
        var line = _sim.Chronicle.Entries.Last();
        Assert.Equal($"{Full(c)} the Hatless", line.Mentions.Single().In(line.Text));

        typeof(ChronicleEntry).GetField("_mentions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(line, null);
        var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
        Assert.Equal(_sim.Chronicle.Entries.SkipLast(1).SelectMany(e => e.Mentions).Select(m => m.ToString()).Append($"Person {c.Id.Value} at 0"),
            loaded.Chronicle.Entries.SelectMany(e => e.Mentions).Select(m => m.ToString()));
    }

    [Fact]
    public void ABeastWithTheSameFirstName_IsNotTakenForThePerson()
    {
        var person = Adults()[0];
        var beast = _sim.Factory.CreateFounder(_sim.Species["troll"], person.Position, 1f);
        Call(beast, person.Name, "");
        _sim.Spawn(beast);
        Assert.Equal(new[] { person.Id.Value }, Ids($"{person.Name} went home.", person));
        Assert.Equal(new[] { beast.Id.Value }, Ids($"{person.Name} the troll went home.", person));
    }
}
