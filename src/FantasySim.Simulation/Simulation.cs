using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Arcana;
using FantasySim.Simulation.Behaviours;
using FantasySim.Simulation.Combat;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Divine;
using FantasySim.Simulation.Dragons;
using FantasySim.Simulation.Engine;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.History;
using FantasySim.Simulation.Lineages;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.Simulation.Trade;
using FantasySim.World;
using FantasySim.World.Map;
using Groundwork.Events;
using Groundwork.Foundation;

namespace FantasySim.Simulation
{
    /// <summary>
    /// The public entry point. Create one with <see cref="Create"/>, call <see cref="Step"/> (one hour per call)
    /// and observe it through <see cref="Events"/>, <see cref="Chronicle"/>, <see cref="Census"/> or <see cref="TakeSnapshot"/>.
    /// God-game style interventions go through <see cref="Divine"/>.
    /// </summary>
    public sealed class Simulation
    {
        private readonly List<Creature> _pendingAdd = new List<Creature>();
        private readonly List<Creature> _updateOrder = new List<Creature>();
        private readonly OrderedMap<EntityId, Creature> _graveyard = new OrderedMap<EntityId, Creature>();
        private readonly List<Carcass> _carcasses = new List<Carcass>();
        private readonly Queue<IDivineCommand> _commands = new Queue<IDivineCommand>();
        /// <summary>Everything that gets a turn, in the order in which it gets it.</summary>
        private readonly WorldSystem[] _systems;
        private Season _lastSeason;
        private int _lastYear;

        public SimulationConfig Config { get; }
        /// <summary>The systems that take part in this world: those that were asked for, except where something they need is missing.</summary>
        public WorldSystems Systems { get; }
        public Rng Rng { get; }
        public SimClock Clock { get; }
        public EventBus Events { get; } = new EventBus();
        public GameWorld World { get; }
        public SpeciesCatalog Species { get; }
        public IdGenerator Ids { get; } = new IdGenerator();

        public CreatureRegistry Creatures { get; }
        public IReadOnlyList<Carcass> Carcasses => _carcasses;
        public SettlementSystem Settlements { get; }
        /// <summary>Village customs and how they spread.</summary>
        public CultureSystem Culture { get; }
        /// <summary>Faith, prayer and cults: how mortals see the gods.</summary>
        public ReligionSystem Religion { get; }
        /// <summary>Relations between villages: grudges, alliances, tribute and wars.</summary>
        public DiplomacySystem Diplomacy { get; }
        /// <summary>Warbands and battles.</summary>
        public WarSystem War { get; }
        /// <summary>What villages make, store and need, and what it is worth there.</summary>
        public TradeSystem Trade { get; }
        /// <summary>Who lives from which land.</summary>
        public LandUseSystem Land { get; }
        /// <summary>Caravans, trade routes and roads.</summary>
        public CaravanSystem Caravans { get; }
        /// <summary>Robbers on the trade routes.</summary>
        public BanditSystem Bandits { get; }
        /// <summary>How peoples and beasts change with the land they live on, and who descends from whom.</summary>
        public EvolutionSystem Evolution { get; }
        /// <summary>Named things and who has them.</summary>
        public ArtifactSystem Artifacts { get; }
        /// <summary>What the magic in some of them does to people.</summary>
        internal EnchantmentSystem Enchantments { get; }
        /// <summary>What a few people want from life, and their plans to get it.</summary>
        public AmbitionSystem Ambitions { get; }
        /// <summary>What villages have heard about people elsewhere.</summary>
        public RumourSystem Rumours { get; }
        /// <summary>The dragons, asleep or awake, and what they have done.</summary>
        public DragonSystem Dragons { get; }
        /// <summary>What happens in families, and everything between people that is not over yet.</summary>
        public FamilyStories Families { get; }
        public WarStories Wars { get; }
        public VillageStories Villages { get; }
        /// <summary>Tells the life of one person.</summary>
        public Biographer Lives { get; }
        /// <summary>Finds the names in a text, and says whom or what they mean.</summary>
        public NameFinder Names { get; }
        /// <summary>Knows who resents whom, and why.</summary>
        public GrudgeReader Grudges { get; }
        /// <summary>The story of every treasure: who had it, what it did, and where it is.</summary>
        public Antiquary Treasures { get; }
        /// <summary>The stories people tell.</summary>
        public TaleSystem Tales { get; }
        /// <summary>The history of the world, told in ages.</summary>
        public SagaKeeper Saga { get; }
        public Chronicle Chronicle { get; }
        /// <summary>What the core asks of the stories. Nothing else in the core knows about them.</summary>
        public IStoryInfluence Influence { get; }
        /// <summary>What fights between people were about.</summary>
        public FightRecorder Fights { get; }
        /// <summary>Works out why people did what they did when nobody was fighting.</summary>
        internal MotiveFinder Motives { get; }
        /// <summary>Chooses between several ways to say the same thing.</summary>
        internal Phrasebook Phrases { get; }
        public Census Census { get; }
        public DivineInterventions Divine { get; }

        internal CreatureFactory Factory { get; }
        internal LifeSystem Life { get; }
        internal CombatSystem Combat { get; }
        internal SpellEffects Spells { get; }
        internal ReproductionSystem Reproduction { get; }
        internal PopulationSystem Population { get; }
        internal DeedKeeper Deeds { get; }

        internal Simulation(SimulationConfig config)
        {
            Config = config;
            Systems = config.Systems.ThatCanWork();
            Rng = new Rng(config.Seed);
            Clock = new SimClock(config.DaysPerSeason, startTick: 6); // dawn of day one
            Species = config.Species?.Copy() ?? SpeciesCatalog.CreateDefault();
            World = GameWorld.Generate(config.World, Rng);
            Creatures = new CreatureRegistry(World.Map.Width, World.Map.Height);
            Factory = new CreatureFactory(Ids, Rng.Fork(10), Clock) { TeachesSpells = Systems.Includes(WorldSystems.Spells) };
            Life = new LifeSystem(this);
            Combat = new CombatSystem(this);
            Spells = new SpellEffects(this);
            Reproduction = new ReproductionSystem(this);
            Population = new PopulationSystem(this);
            Settlements = new SettlementSystem(this);
            Phrases = new Phrasebook(config.Seed);
            Names = new NameFinder(this);
            Fights = new FightRecorder(this); // before the chronicle, which asks it what a fight was about
            Motives = new MotiveFinder(this);
            Chronicle = new Chronicle(this, config.ChronicleCapacity);
            Culture = new CultureSystem(this, Rng.Fork(11));
            Religion = new ReligionSystem(this, Rng.Fork(12));
            Diplomacy = new DiplomacySystem(this, Rng.Fork(13));
            War = new WarSystem(this, Rng.Fork(14));
            Land = new LandUseSystem(this);
            Trade = new TradeSystem(this, Rng.Fork(17));
            Caravans = new CaravanSystem(this, Rng.Fork(18));
            Bandits = new BanditSystem(this, Rng.Fork(19));
            Evolution = new EvolutionSystem(this, Rng.Fork(20));
            Census = new Census(this);
            Saga = new SagaKeeper(this);
            Tales = new TaleSystem(this, Rng.Fork(15));
            Deeds = new DeedKeeper(this, Rng.Fork(21));
            Artifacts = new ArtifactSystem(this, Rng.Fork(16));
            Enchantments = new EnchantmentSystem(this, Rng.Fork(22));
            Ambitions = new AmbitionSystem(this, new Rng(unchecked(config.Seed ^ (26 * 486187739)))); // not a fork of ours, so that a world without ambitions is the same as before there were any
            Rumours = new RumourSystem(this, new Rng(unchecked(config.Seed ^ (27 * 486187739))));
            Dragons = new DragonSystem(this, new Rng(unchecked(config.Seed ^ (28 * 486187739)))); // after the artifacts, so that a dead dragon has nothing left when its gold is divided
            Wars = new WarStories(this, Rng.Fork(24)); // hears of a death before the family forgets what was left unfinished
            Families = new FamilyStories(this, Rng.Fork(23));
            Villages = new VillageStories(this, Rng.Fork(25));
            Influence = new StoryInfluence(this);
            Divine = new DivineInterventions(this);
            Lives = new Biographer(this);
            Grudges = new GrudgeReader(this);
            Treasures = new Antiquary(this);
            _systems = new WorldSystem[]
            {
                Settlements, Culture, Religion, Land, Trade, Diplomacy, War, Caravans, Bandits, Artifacts, Enchantments, Ambitions, Rumours, Dragons,
                Families, Wars, Villages, Tales, Population, Evolution, Census, Divine, Lives,
            };
            _lastSeason = Clock.Season;
            _lastYear = Clock.Year;
        }

        /// <summary>Generates a world and populates it.</summary>
        public static Simulation Create(SimulationConfig? config = null)
        {
            var sim = new Simulation(config ?? SimulationConfig.Default());
            sim.Population.SeedInitialPopulation();
            if (sim.Ambitions.IsOn) sim.Artifacts.HideForgotten(sim.Config.Tuning.Ambitions.ForgottenTreasures);
            sim.FlushPending();
            return sim;
        }

        public long Tick => Clock.Tick;

        /// <summary>Any creature, alive or dead (the dead are kept for family trees and history).</summary>
        public Creature? FindCreature(EntityId id)
            => Creatures.Get(id) ?? (_graveyard.TryGetValue(id, out var c) ? c : null) ?? _pendingAdd.FirstOrDefault(p => p.Id == id);

        /// <summary>Everyone and every beast there has ever been, also those who are only being born in this hour.</summary>
        internal IEnumerable<Creature> Everyone => Creatures.All.Concat(_pendingAdd).Concat(_graveyard.Values);

        public IEnumerable<Creature> Dead => _graveyard.Values;

        /// <summary>True if someone else alive goes by the same full name, so that nobody could tell the two apart in a story.</summary>
        internal bool HasNamesake(Creature c) => Creatures.All.Concat(_pendingAdd).Any(o => o != c && o.IsAlive && o.Name == c.Name && o.FamilyName == c.FamilyName);

        /// <summary>Queues a command (e.g. a divine intervention) to run at the start of the next step. Thread-safe enqueue.</summary>
        public void Enqueue(IDivineCommand command)
        {
            lock (_commands) _commands.Enqueue(command);
        }

        /// <summary>Advances the world by one hour.</summary>
        public void Step()
        {
            Clock.Advance();
            RunCommands();

            World.Update(Clock, Events);

            // Shuffle update order so no creature always acts first.
            _updateOrder.Clear();
            _updateOrder.AddRange(Creatures.All);
            Rng.Shuffle(_updateOrder);
            foreach (var c in _updateOrder)
            {
                if (!c.IsAlive) continue;
                Life.Update(c);
                if (!c.IsAlive) continue;
                if (!c.IsDormant) c.Brain?.Update(new CreatureContext(this, c));
            }

            RemoveDead();
            FlushPending();
            UpdateCarcasses();
            foreach (var system in _systems) if (system.IsOn) system.HourlyUpdate();

            if (Clock.Hour == 0) DailyUpdate();
            CheckCalendar();
        }

        public void Run(int hours)
        {
            for (int i = 0; i < hours; i++) Step();
        }

        public void RunDays(int days) => Run(days * Clock.TicksPerDay);
        public void RunYears(int years) => Run(years * Clock.TicksPerYear);

        /// <summary>Immutable copy of the current state, safe to hand to a UI or another thread.</summary>
        public Api.SimulationSnapshot TakeSnapshot(bool includeTiles = false) => Api.SimulationSnapshot.Capture(this, includeTiles);

        // ---------------------------------------------------------------------------------

        internal void Spawn(Creature c)
        {
            c.Brain = BrainFactory.Create(c);
            _pendingAdd.Add(c);
        }

        internal void Kill(Creature c, string cause, Creature? killer = null)
        {
            if (!c.IsAlive) return;
            c.Die(Clock.Tick, cause, killer?.Id ?? EntityId.None);
            if (!c.IsUndead)
            {
                var carcass = new Carcass(Ids.Next(), c.Position, c.Label, c.Species.Id,
                    c.Species.MeatYield * (cause == "old age" ? 0.6f : 1f), Clock.Tick, c.Species.IsSapient);
                _carcasses.Add(carcass);
            }
            // Dropped belongings
            c.Inventory.Clear();
            c.Burden = null;
            Events.Publish(new CreatureDiedEvent(Clock.Tick, c, cause, killer));
        }

        internal Carcass? NearestCarcass(GridPoint p, int radius)
        {
            Carcass? best = null; int bestD = int.MaxValue;
            foreach (var k in _carcasses)
            {
                if (k.IsGone) continue;
                int d = k.Position.StepsTo(p);
                if (d <= radius && d < bestD) { best = k; bestD = d; }
            }
            return best;
        }

        internal void RemoveCarcass(Carcass c) => _carcasses.Remove(c);

        internal void RunCommands()
        {
            while (true)
            {
                IDivineCommand cmd;
                lock (_commands)
                {
                    if (_commands.Count == 0) break;
                    cmd = _commands.Dequeue();
                }
                cmd.Execute(this);
            }
        }

        private void RemoveDead()
        {
            var dead = new List<Creature>();
            foreach (var c in Creatures.All) if (!c.IsAlive) dead.Add(c);
            foreach (var c in dead)
            {
                Creatures.Remove(c);
                _graveyard[c.Id] = c;
                Settlements.OnDeath(c);
            }
        }

        private void FlushPending()
        {
            foreach (var c in _pendingAdd) Creatures.Add(c);
            _pendingAdd.Clear();
        }

        private void UpdateCarcasses()
        {
            for (int i = _carcasses.Count - 1; i >= 0; i--)
            {
                var k = _carcasses[i];
                k.Rot(0.04f + (World.AmbientTemperature(k.Position, Clock) > 15f ? 0.04f : 0f));
                if (k.IsGone) _carcasses.RemoveAt(i);
            }
        }

        private void DailyUpdate()
        {
            foreach (var c in Creatures.All)
            {
                c.Relationships.Fade(Config.Tuning.People.Forgetting);
                c.Inventory.Spoil(0.02f);
            }
            foreach (var system in _systems) if (system.IsOn) system.DailyUpdate();
            // Prune old dead from memory for very long runs (keep notable ones).
            if (_graveyard.Count > 20000)
            {
                var forget = _graveyard.Values.Where(d => !d.IsNamed && d.DeathTick < Clock.Tick - Clock.TicksPerYear * 5).Select(d => d.Id).ToList();
                foreach (var id in forget) _graveyard.Remove(id);
            }
        }

        private void CheckCalendar()
        {
            if (Clock.Season != _lastSeason)
            {
                _lastSeason = Clock.Season;
                Events.Publish(new SeasonChangedEvent(Clock.Tick, Clock.Season));
            }
            if (Clock.Year != _lastYear)
            {
                _lastYear = Clock.Year;
                Events.Publish(new NewYearEvent(Clock.Tick, Clock.Year));
            }
        }
    }
}
