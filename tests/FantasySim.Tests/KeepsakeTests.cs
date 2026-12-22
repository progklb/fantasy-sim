using FantasySim.Core;
using Keepsake;
using Xunit;

namespace FantasySim.Tests;

/// <summary>The save library on its own, without a simulation.</summary>
public sealed class KeepsakeTests : IDisposable
{
    private sealed class Rule
    {
        public static readonly Rule Gravity = new("gravity");
        public string Name { get; }
        private Rule(string name) { Name = name; }
    }

    private struct Spot { public int X; public string? Label; }

    private sealed class Person
    {
        private readonly List<Person> _friends = new();
        public string Name { get; }
        public Person? Partner { get; set; }
        public Rule? Obeys { get; set; }
        public Spot? Home { get; set; }
        public Dictionary<Spot, float[]> Visits { get; } = new();
        public object? Anything { get; set; }
        public IReadOnlyList<Person> Friends => _friends;
        [NonSerialized] public int Cached;
        public Person(string name) { Name = name; }
        public void Befriend(Person p) => _friends.Add(p);
    }

    /// <summary>Connected in its constructor, like the systems of a game.</summary>
    private sealed class Counter
    {
        public event Action? Rang;
        public int Rings { get; private set; }
        public Counter() { Rang += () => Rings++; }
        public void Ring() => Rang?.Invoke();
    }

    private sealed class Clockwork
    {
        public Counter Counter { get; } = new();
        public string Owner { get; set; } = "";
    }

#pragma warning disable CS0649 // filled in by the reader
    private sealed class HeroBefore { public string Title = ""; public int Might; public Spot Gone; public List<Spot> AlsoGone = new(); public int Level; }

    private sealed class HeroNow
    {
        public string Title = "";
        public float Strength;
        public long Level;
        public List<string> Deeds = new();
        public HeroNow(string title) { Title = title; }
    }

    private static readonly GraphSettings Settings = new(typeof(KeepsakeTests).Assembly);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "keepsake-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private static T Copy<T>(T x) where T : class
    {
        var m = new MemoryStream();
        GraphWriter.Write(m, x, Settings);
        m.Position = 0;
        return GraphReader.Read<T>(m, Settings);
    }

    [Fact]
    public void Graph_KeepsCyclesSharedObjectsAndPrivateState()
    {
        var ann = new Person("Ann") { Home = new Spot { X = 3, Label = "mill" }, Obeys = Rule.Gravity, Cached = 5 };
        var bob = new Person("Bob") { Partner = ann };
        ann.Partner = bob;
        ann.Befriend(bob); ann.Befriend(ann);
        ann.Visits[new Spot { X = 1, Label = "well" }] = new[] { 1.5f, -2f };
        ann.Anything = "just text";

        var copy = Copy(ann);

        Assert.NotSame(ann, copy);
        Assert.Equal("Ann", copy.Name);
        Assert.Same(copy, copy.Partner!.Partner);
        Assert.Same(copy.Partner, copy.Friends[0]);
        Assert.Same(copy, copy.Friends[1]);
        Assert.Equal("mill", copy.Home!.Value.Label);
        Assert.Equal(-2f, copy.Visits[new Spot { X = 1, Label = "well" }][1]);
        Assert.Equal("just text", copy.Anything);
        Assert.Same(Rule.Gravity, copy.Obeys);
        Assert.Equal(0, copy.Cached);
    }

    [Fact]
    public void Graph_SurvivesVeryLongChains()
    {
        var first = new Person("0");
        var last = first;
        for (int i = 1; i < 100_000; i++) last = last.Partner = new Person(i.ToString());
        int n = 0;
        for (var p = Copy(first); p != null; p = p.Partner) n++;
        Assert.Equal(100_000, n);
    }

    [Fact]
    public void Graph_FilledIntoAnExistingObject_KeepsItsConnections()
    {
        var before = new Clockwork { Owner = "Ann" };
        before.Counter.Ring(); before.Counter.Ring();
        var m = new MemoryStream();
        GraphWriter.Write(m, before, Settings);
        m.Position = 0;

        var after = new Clockwork();
        var counter = after.Counter;
        GraphReader.Fill(m, after, Settings);
        after.Counter.Ring();

        Assert.Same(counter, after.Counter);
        Assert.Equal("Ann", after.Owner);
        Assert.Equal(3, after.Counter.Rings);
    }

    [Fact]
    public void Graph_SavedByAnOlderVersion_StillLoads()
    {
        string was = typeof(HeroBefore).FullName!, now = typeof(HeroNow).FullName!;
        var m = new MemoryStream();
        GraphWriter.Write(m, new HeroBefore { Title = "Wolfslayer", Might = 14, Level = 3, AlsoGone = { new Spot { X = 1 } } }, Settings);
        m.Position = 0;
        var newer = new GraphSettings(typeof(KeepsakeTests).Assembly).Renamed(was, now).Renamed(now + ".Might", now + ".Strength");

        var hero = GraphReader.Read<HeroNow>(m, newer);

        Assert.Equal("Wolfslayer", hero.Title);
        Assert.Equal(14f, hero.Strength);
        Assert.Equal(3L, hero.Level);
        Assert.Empty(hero.Deeds);
    }

    [Fact]
    public void Graph_RefusesTypesItWasNotTold()
    {
        var e = Assert.Throws<SaveException>(() => Copy(new Person("Ann") { Anything = new System.Text.StringBuilder() }));
        Assert.Contains("Person.Anything", e.Message);
    }

    private static void Text(Stream s, string text) => s.Write(System.Text.Encoding.UTF8.GetBytes(text));
    private static string Text(Stream s) => new StreamReader(s).ReadToEnd();

    [Fact]
    public void Store_ListsLoadsAndDeletes()
    {
        var store = new SaveStore(_folder, "Test");
        Assert.Empty(store.List());
        store.Save("one", new SaveInfo { Title = "First", SavedAt = new DateTime(2020, 1, 1), Details = { ["Year"] = "4" } }, s => Text(s, "hello"));
        store.Save("two", new SaveInfo { Title = "Second" }, s => Text(s, "world"));

        Assert.Equal(new[] { "two", "one" }, store.List().Select(s => s.Name));
        Assert.Equal("4", store.List()[1].Info!.Details["Year"]);
        string found = "";
        store.Load("one", (_, s) => found = Text(s));
        Assert.Equal("hello", found);
        Assert.Throws<SaveException>(() => new SaveStore(_folder, "Another game").Load("one", (_, _) => { }));

        store.Delete("one");
        Assert.False(store.Exists("one"));
        Assert.Throws<SaveException>(() => store.Load("one", (_, _) => { }));
        foreach (var bad in new[] { "../up", "a/b", "", " ", ".hidden", "what?" }) Assert.Throws<SaveException>(() => store.Exists(bad));
    }

    [Fact]
    public void Store_FallsBackToTheSaveBefore_WhenTheLastIsDamaged()
    {
        var store = new SaveStore(_folder, "Test");
        store.Save("one", new SaveInfo(), s => Text(s, "old"));
        var slot = store.Save("one", new SaveInfo(), s => Text(s, "new"));
        var bytes = File.ReadAllBytes(slot.Path);
        bytes[^3] ^= 0xFF;
        File.WriteAllBytes(slot.Path, bytes);

        string found = "";
        store.Load("one", (_, s) => found = Text(s), out bool fromBackup);

        Assert.True(fromBackup);
        Assert.Equal("old", found);
    }

    [Fact]
    public void Store_AFailedSave_LeavesTheOldOneAlone()
    {
        var store = new SaveStore(_folder, "Test");
        store.Save("one", new SaveInfo(), s => Text(s, "old"));
        Assert.Throws<InvalidOperationException>(() => store.Save("one", new SaveInfo(), s => { Text(s, "ne"); throw new InvalidOperationException(); }));

        string found = "";
        store.Load("one", (_, s) => found = Text(s), out bool fromBackup);
        Assert.Equal("old", found);
        Assert.False(fromBackup);
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void OrderedMap_IsAlwaysWalkedInTheOrderKeysWereAdded()
    {
        var map = new OrderedMap<int, string>();
        var expected = new List<int>();
        var rng = new Rng(3);
        for (int i = 0; i < 2000; i++)
        {
            map[i] = "v" + i; expected.Add(i);
            if (expected.Count > 5 && rng.Chance(0.7f)) { int gone = rng.Pick(expected); Assert.True(map.Remove(gone)); expected.Remove(gone); }
        }
        map[expected[0]] = "changed";

        Assert.Equal(expected, map.Keys);
        Assert.Equal(expected.Count, map.Count);
        Assert.Equal("changed", map.Values.First());
        foreach (var kv in map) map.Remove(kv.Key);
        Assert.Empty(map);
        map[1] = "a";
        Assert.Throws<InvalidOperationException>(() => { foreach (var kv in map) map[kv.Key + 1] = "b"; });
    }
}
