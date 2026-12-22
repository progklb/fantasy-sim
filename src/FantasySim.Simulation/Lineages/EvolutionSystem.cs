using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Evolution;
using FantasySim.Genetics;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lineages
{
    /// <summary>
    /// Lets species change. Every newborn is shaped a little by where and how its parents live. Where people stay put and
    /// marry among themselves this adds up over the generations, while newcomers water it down. Once the children of a place
    /// are different enough from their ancestors they become a kind of their own.
    /// </summary>
    public sealed class EvolutionSystem
    {
        /// <summary>Share of the way to its adapted form a newborn is taken where conditions are extreme.</summary>
        private const float PeopleShare = 0.3f, BeastShare = 0.12f;
        /// <summary>How far a population must have come before it counts as a new kind.</summary>
        private const float PeopleApart = 0.3f, BeastsApart = 0.45f;
        private const int LeastPeople = 10, LeastBeasts = 8;
        /// <summary>Living kinds of one line, and new kinds of beast altogether. Too many would blur into each other.</summary>
        private const int MostKindsPerLine = 3, MostBeastKinds = 5;
        /// <summary>Years a village needs before its people can be called native, and between one new people and the next.</summary>
        private const int RootedYears = 7, YearsBetweenPeoples = 3;

        private readonly Simulation _sim;
        private readonly Rng _rng;
        private readonly LandReader _land;
        private readonly Dictionary<int, Pressures> _villages = new Dictionary<int, Pressures>();
        private readonly Dictionary<int, float> _bloodshed = new Dictionary<int, float>();
        private readonly Dictionary<string, KindRecord> _records = new Dictionary<string, KindRecord>();
        private long _lastPeople = long.MinValue / 2;
        private readonly Dictionary<string, long> _lastBeastSplit = new Dictionary<string, long>();

        /// <summary>Every species there has ever been and what it came from.</summary>
        public FamilyTree Tree { get; } = new FamilyTree();
        /// <summary>The kinds that arose in this world, oldest first.</summary>
        public IReadOnlyCollection<KindRecord> NewKinds => _records.Values;

        internal EvolutionSystem(Simulation sim, Rng rng)
        {
            _sim = sim; _rng = rng;
            _land = new LandReader(sim.World);
            foreach (var s in sim.Species.All) Tree.Plant(s.Id, Typical(s));
            sim.Events.Subscribe<CreatureDiedEvent>(e =>
            {
                if (e.Killer != null && e.Killer.Species.IsSapient && e.Creature.SettlementId != 0 && e.Creature.Species.IsSapient) Bleed(e.Creature.SettlementId, 1f);
            });
            sim.Events.Subscribe<BattleEvent>(e => { Bleed(e.Attacker.Id, 1f); Bleed(e.Defender.Id, 1f); });
        }

        /// <summary>How a new kind came to be, or null for species that were always there.</summary>
        public KindRecord? RecordOf(string speciesId) => _records.TryGetValue(speciesId, out var r) ? r : null;

        /// <summary>What living in this village does to its children, or null if nobody has been born there yet.</summary>
        public Pressures? PressuresOn(int settlementId) => _villages.TryGetValue(settlementId, out var p) ? p : null;

        private static GenePool Typical(SpeciesDefinition s)
            => new GenePool(GeneKeys.All().Select(g => new KeyValuePair<string, float>(g, GeneKeys.MeanOf(s, g))));

        private GenePool OriginOf(SpeciesDefinition s) => Tree.Find(s.Id)?.Origin ?? Typical(s);

        // ---------------- Birth ----------------

        internal void ShapeNewborn(Genome genome, SpeciesDefinition species, Creature mother)
        {
            if (_sim.Config.EvolutionSpeed <= 0f || species.Has(Trait.Undead)) return;
            var pressures = Shaping(species, mother);
            if (pressures == null) return;
            var ancestors = OriginOf(species.Root);
            // Those who grow up slowly are shaped more by each generation, or elves would never change.
            float share = species.IsSapient ? PeopleShare + species.MaturityYears * 0.005f : BeastShare;
            float weight = share * _sim.Config.EvolutionSpeed;
            foreach (var kv in pressures.Strongest(2, 0.15f))
            {
                LandShape.Of(kv.Key).Adaptation.Shape(genome, ancestors, weight * kv.Value);
                weight *= 0.5f;
            }
        }

        internal void RecordBirthplace(Creature child, Creature mother)
        {
            if (child.Species.IsSapient) { child.BirthVillageId = mother.SettlementId; return; }
            child.BirthLand = _land.Wilds(mother.Position).Strongest(1, 0.3f).Select(kv => kv.Key).FirstOrDefault();
        }

        private Pressures? Shaping(SpeciesDefinition species, Creature mother)
            => species.IsSapient ? PressuresOn(mother.SettlementId) : _land.Wilds(mother.Position);

        // ---------------- Passing time ----------------

        private void Bleed(int village, float amount)
            => _bloodshed[village] = (_bloodshed.TryGetValue(village, out var v) ? v : 0f) + amount;

        internal void DailyUpdate()
        {
            foreach (var s in _sim.Settlements.All) Feel(s);
            if (_sim.Clock.DayOfSeason != 1) return;
            Tree.Count(_sim.Census.CountsNow(), _sim.Clock.Tick);
            if (_sim.Config.EvolutionSpeed <= 0f) return;
            if (_sim.Clock.Season == Season.Spring) _land.Forget();
            foreach (var s in _sim.Settlements.All.ToList()) ConsiderPeople(s);
            ConsiderBeasts();
        }

        /// <summary>Villages remember their hardships for years, and so do their children's bones.</summary>
        private void Feel(Settlement s)
        {
            int hungry = 0, people = 0;
            foreach (var c in _sim.Creatures.All)
            {
                if (c.SettlementId != s.Id || !c.Species.IsSapient) continue;
                people++;
                if (c.Needs.Satisfaction(StandardNeeds.Hunger) < 0.3f) hungry++;
            }
            if (people == 0) return;
            _bloodshed.TryGetValue(s.Id, out float blood);
            _bloodshed[s.Id] = blood * 0.985f;

            bool isNew = !_villages.TryGetValue(s.Id, out var felt);
            // The land itself is only surveyed once a season.
            if (isNew || _sim.Clock.DayOfSeason == 1)
            {
                var land = _land.Around(s.Center);
                if (felt == null) _villages[s.Id] = felt = land;
                else foreach (var kv in land.All.ToList()) felt[kv.Key] = MathUtil.Lerp(felt[kv.Key], kv.Value, 0.25f);
            }
            felt![LandShape.War.Id] = MathUtil.Lerp(felt[LandShape.War.Id], blood * 6f / (people + 10f), 0.02f);
            felt[LandShape.Hunger.Id] = MathUtil.Lerp(felt[LandShape.Hunger.Id], MathUtil.Clamp01(hungry / (float)people * 4f - 0.2f), 0.01f);
        }

        // ---------------- Peoples ----------------

        private void ConsiderPeople(Settlement village)
        {
            var pressures = PressuresOn(village.Id);
            if (pressures == null) return;
            foreach (var group in _sim.Creatures.All.Where(c => c.SettlementId == village.Id && c.Species.IsSapient)
                .GroupBy(c => c.Species).OrderByDescending(g => g.Count()).ToList())
            {
                var species = group.Key;
                var native = group.Where(c => c.BirthVillageId == village.Id).ToList();
                if (JoinKind(village, species, native)) continue;
                if (_sim.Clock.Tick - village.FoundedTick < RootedYears * _sim.Clock.TicksPerYear) continue;
                if (_sim.Clock.Tick - _lastPeople < YearsBetweenPeoples * _sim.Clock.TicksPerYear) continue;
                if (native.Count < LeastPeople || native.Count * 2 < group.Count()) continue;
                // There must be others left for them to be different from.
                if (_sim.Census.Count(species.Id) - native.Count < 4 || LivingKinds(species) >= MostKindsPerLine) continue;

                var origin = OriginOf(species);
                var ancestors = OriginOf(species.Root);
                var now = GenePool.Of(native.Select(c => c.Genome));
                var shape = Leading(pressures, now, origin, ancestors, species, PeopleApart, out _);
                if (shape == null || !_rng.Chance(0.2f)) continue;
                var members = native.Where(c => shape.Adaptation.Progress(c.Genome, origin, ancestors) >= PeopleApart * 0.5f).ToList();
                if (members.Count < LeastPeople) continue;
                _lastPeople = _sim.Clock.Tick;
                Split(species, shape, members, village);
            }
        }

        /// <summary>Where a new kind has its home, children born to the old kind grow up as the new.</summary>
        private bool JoinKind(Settlement village, SpeciesDefinition species, List<Creature> native)
        {
            var home = _records.Values.FirstOrDefault(r => r.Kind.Parent == species
                && (r.HomelandId == village.Id || r.Kind.Id == village.SpeciesId));
            if (home == null) return false;
            var kind = home.Kind;
            var shape = home.Shape;
            var origin = OriginOf(species);
            var ancestors = OriginOf(species.Root);
            foreach (var c in native)
                if (shape.Adaptation.Progress(c.Genome, origin, ancestors) >= PeopleApart * 0.5f) CreatureFactory.Become(c, kind);
            return true;
        }

        // ---------------- Beasts ----------------

        private void ConsiderBeasts()
        {
            if (_sim.Clock.Year < 5) return; // the first litters only show what their founders happened to be like
            foreach (var group in _sim.Creatures.All
                .Where(c => !c.Species.IsSapient && !c.IsUndead && (c.Species.PopulationCap == 0 || c.Species.PopulationCap >= 20))
                .GroupBy(c => c.Species).OrderBy(g => g.Key.Id, StringComparer.Ordinal).ToList())
            {
                var species = group.Key;
                int total = group.Count();
                if (LivingKinds(species) >= 3 || _records.Values.Count(r => !r.Kind.IsSapient && !Tree.Find(r.Kind.Id)!.IsExtinct) >= MostBeastKinds) continue;
                if (_lastBeastSplit.TryGetValue(species.Root.Id, out long last) && _sim.Clock.Tick - last < 6 * _sim.Clock.TicksPerYear) continue;
                var origin = OriginOf(species);
                var ancestors = OriginOf(species.Root);
                foreach (var home in group.Where(c => c.BirthLand != null).GroupBy(c => c.BirthLand!).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    var born = home.ToList();
                    if (born.Count < Math.Max(LeastBeasts, total / 12) || born.Count * 5 > total * 3) continue;
                    var shape = LandShape.Of(home.Key);
                    if (shape.Haunt == null || Descended(species, shape)) continue;
                    if (shape.Adaptation.Progress(GenePool.Of(born.Select(c => c.Genome)), origin, ancestors) < BeastsApart || !_rng.Chance(0.4f)) continue;
                    var members = born.Where(c => shape.Adaptation.Progress(c.Genome, origin, ancestors) >= BeastsApart * 0.6f).ToList();
                    if (members.Count < LeastBeasts) continue;
                    _lastBeastSplit[species.Root.Id] = _sim.Clock.Tick;
                    Split(species, shape, members, null);
                    break;
                }
            }
        }

        // ---------------- New kinds ----------------

        private int LivingKinds(SpeciesDefinition species)
            => Tree.Find(species.Root.Id)!.WithDescendants().Count(l => l.Living > 0);

        /// <summary>Has this line already been shaped this way? The frost goblins do not split into frost goblins.</summary>
        private bool Descended(SpeciesDefinition species, LandShape shape)
        {
            for (var l = Tree.Find(species.Id); l != null; l = l.Parent) if (l.Adaptation == shape.Adaptation) return true;
            return false;
        }

        private LandShape? Leading(Pressures pressures, GenePool now, GenePool origin, GenePool ancestors, SpeciesDefinition species, float atLeast, out float progress)
        {
            LandShape? best = null; progress = atLeast;
            foreach (var kv in pressures.Strongest(2, 0.2f))
            {
                var shape = LandShape.Of(kv.Key);
                if (Descended(species, shape)) continue;
                float p = shape.Adaptation.Progress(now, origin, ancestors);
                if (p >= progress) { progress = p; best = shape; }
            }
            return best;
        }

        private void Split(SpeciesDefinition from, LandShape shape, List<Creature> members, Settlement? homeland)
        {
            string? word = (from.IsSapient ? shape.Names : shape.BeastNames).FirstOrDefault(w => _sim.Species.TryGet(IdFor(w, from.Root)) == null);
            if (word == null) return;
            var kind = from.Branch(IdFor(word, from.Root), word + " " + from.Root.Name, word + " " + from.Root.Plural);
            var pool = GenePool.Of(members.Select(c => c.Genome));
            foreach (var kv in pool.Means) kind.Temperament[kv.Key] = kv.Value;
            shape.Endow(kind);
            _sim.Species.Add(kind);
            Tree.Branch(kind.Id, Tree.Find(from.Id)!, _sim.Clock.Tick, shape.Adaptation, pool, members.Count);
            _records[kind.Id] = new KindRecord(kind, shape, _sim.Clock.Year, homeland?.Id ?? 0, homeland?.Name, members.Count);
            foreach (var c in members) CreatureFactory.Become(c, kind);
            _sim.Events.Publish(new KindAroseEvent(_sim.Clock.Tick, kind, shape, homeland, members.Count));
        }

        private static string IdFor(string word, SpeciesDefinition root) => word.ToLowerInvariant() + "-" + root.Id;
    }

    /// <summary>How a new kind came to be.</summary>
    public sealed class KindRecord
    {
        public SpeciesDefinition Kind { get; }
        public LandShape Shape { get; }
        public int Year { get; }
        /// <summary>The village where it began, or 0 for beasts.</summary>
        public int HomelandId { get; }
        public string? HomelandName { get; }
        public int Founders { get; }

        internal KindRecord(SpeciesDefinition kind, LandShape shape, int year, int homelandId, string? homelandName, int founders)
        { Kind = kind; Shape = shape; Year = year; HomelandId = homelandId; HomelandName = homelandName; Founders = founders; }
    }
}
