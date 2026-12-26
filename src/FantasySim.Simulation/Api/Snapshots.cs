using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Trade;
using FantasySim.Stats;

namespace FantasySim.Simulation.Api
{
    /// <summary>
    /// Plain immutable data describing the world at one moment. Snapshots hold no references into the live
    /// simulation, so a renderer (console, Unity, web) can read them while the simulation keeps running.
    /// </summary>
    public sealed class SimulationSnapshot
    {
        public long Tick { get; private set; }
        public string Date { get; private set; } = "";
        public int Year { get; private set; }
        public string Season { get; private set; } = "";
        public int Hour { get; private set; }
        public string Weather { get; private set; } = "";
        public float Daylight { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public IReadOnlyList<CreatureSnapshot> Creatures { get; private set; } = new List<CreatureSnapshot>();
        public IReadOnlyList<StructureSnapshot> Structures { get; private set; } = new List<StructureSnapshot>();
        public IReadOnlyList<SettlementSnapshot> Settlements { get; private set; } = new List<SettlementSnapshot>();
        /// <summary>Living cults, largest first.</summary>
        public IReadOnlyList<CultSnapshot> Cults { get; private set; } = new List<CultSnapshot>();
        /// <summary>Prayers waiting for an answer, loudest first.</summary>
        public IReadOnlyList<PrayerSnapshot> Prayers { get; private set; } = new List<PrayerSnapshot>();
        /// <summary>Dealings between villages that have met, wars first.</summary>
        public IReadOnlyList<RelationSnapshot> Relations { get; private set; } = new List<RelationSnapshot>();
        /// <summary>Every war, past and present, oldest first.</summary>
        public IReadOnlyList<WarSnapshot> Wars { get; private set; } = new List<WarSnapshot>();
        public IReadOnlyList<WarbandSnapshot> Warbands { get; private set; } = new List<WarbandSnapshot>();
        /// <summary>Caravans on the road right now.</summary>
        public IReadOnlyList<CaravanSnapshot> Caravans { get; private set; } = new List<CaravanSnapshot>();
        /// <summary>Every pair of villages that has traded, busiest first.</summary>
        public IReadOnlyList<RouteSnapshot> Routes { get; private set; } = new List<RouteSnapshot>();
        /// <summary>Bands of robbers at large.</summary>
        public IReadOnlyList<GangSnapshot> Gangs { get; private set; } = new List<GangSnapshot>();
        /// <summary>Every named thing, wherever it is, most famous first.</summary>
        public IReadOnlyList<ArtifactSnapshot> Artifacts { get; private set; } = new List<ArtifactSnapshot>();
        /// <summary>The tales people tell, most loved first.</summary>
        public IReadOnlyList<TaleSnapshot> Tales { get; private set; } = new List<TaleSnapshot>();
        /// <summary>Every kind of creature there has ever been and what it descends from. Ancestors come before descendants.</summary>
        public IReadOnlyList<KindSnapshot> Kinds { get; private set; } = new List<KindSnapshot>();
        public IReadOnlyDictionary<string, int> Population { get; private set; } = new Dictionary<string, int>();
        /// <summary>Per-tile data, row-major (index = y * Width + x). Only filled when requested.</summary>
        public IReadOnlyList<TileSnapshot>? Tiles { get; private set; }

        internal static SimulationSnapshot Capture(Simulation sim, bool includeTiles)
        {
            var clock = sim.Clock;
            var map = sim.World.Map;
            var snap = new SimulationSnapshot
            {
                Tick = clock.Tick,
                Date = clock.ToString(),
                Year = clock.Year,
                Season = clock.Season.ToString(),
                Hour = clock.Hour,
                Weather = sim.World.Weather.Current.ToString(),
                Daylight = clock.Daylight,
                Width = map.Width,
                Height = map.Height,
                Creatures = sim.Creatures.All.Select(c => CreatureSnapshot.From(sim, c)).ToList(),
                Structures = sim.World.Structures.All.Select(s => new StructureSnapshot(
                    s.Id.Value, s.Kind.ToString(), s.Position.X, s.Position.Y, s.OwnerId.Value, s.SettlementId,
                    s.IsComplete, s.Progress, s.Durability / s.Spec.MaxDurability, s.StoredFood, s.IsLit)).ToList(),
                Settlements = sim.Settlements.All.Select(s => new SettlementSnapshot(
                    s.Id, s.Name, s.SpeciesId, s.Center.X, s.Center.Y, s.Population, s.LeaderId.Value,
                    sim.FindCreature(s.LeaderId)?.FullName, s.StoredFood, clock.TicksToYears(clock.Tick - s.FoundedTick))
                {
                    ParentId = s.ParentId,
                    Traditions = s.Culture.Traditions.Select(t => new TraditionSnapshot(t.Custom.Kind.ToString(), t.Custom.Subject,
                        t.Custom.Describe(), t.Origin, t.Strength)).ToList(),
                    Worship = s.Worship,
                    Defiance = s.Defiance,
                    Trouble = s.Trouble?.ToString(),
                    ShapedBy = (sim.Evolution.IsOn ? sim.Evolution.PressuresOn(s.Id) : null)?.Strongest(2, 0.2f).Select(p => p.Key).ToList() ?? new List<string>(),
                    Economy = sim.Trade.Of(s.Id) is VillageEconomy economy ? new EconomySnapshot(economy) : null,
                    Rite = s.Gathering != null && s.Gathering.IsOn(clock.Tick) ? s.Gathering.Rite.Subject : null,
                }).ToList(),
                Cults = sim.Religion.Cults.OrderByDescending(c => c.Members).Select(c => new CultSnapshot(c.Id, c.Name, c.Stance.ToString(),
                    c.Symbol, c.Tenet.Describe(), c.Members, c.ProphetId.Value, sim.FindCreature(c.ProphetId)?.FullName,
                    clock.TicksToYears(clock.Tick - c.FoundedTick))).ToList(),
                Prayers = sim.Religion.Prayers.OrderByDescending(p => p.Voices).Select(p => new PrayerSnapshot(p.Id, p.Kind.ToString(),
                    p.CommunityId, sim.Settlements.Find(p.CommunityId)?.Name ?? "", p.PetitionerId.Value, p.Voices,
                    clock.TicksToYears(clock.Tick - p.OpenedTick))).ToList(),
                Relations = sim.Diplomacy.Ledger.Relations.OrderByDescending(r => r.Pact == Pact.War).ThenBy(r => r.A).ThenBy(r => r.B)
                    .Select(r => new RelationSnapshot(r)).ToList(),
                Wars = sim.Diplomacy.Ledger.History.Select(w => new WarSnapshot(w, sim.Settlements.Find(w.AttackerId)?.Name ?? "",
                    sim.Settlements.Find(w.DefenderId)?.Name ?? "", clock.TicksToYears((w.IsOver ? w.EndedTick : clock.Tick) - w.StartedTick))).ToList(),
                Warbands = sim.War.Warbands.Select(b => new WarbandSnapshot(b, sim.FindCreature(b.CaptainId))).ToList(),
                Caravans = sim.Caravans.Caravans.Select(c => new CaravanSnapshot(c, sim.FindCreature(c.MasterId))).ToList(),
                Routes = sim.Caravans.Routes.Where(r => r.Trips > 0).OrderByDescending(r => r.Trips).Select(r => new RouteSnapshot(r)).ToList(),
                Gangs = sim.Bandits.Gangs.Select(g => new GangSnapshot(g, sim.FindCreature(g.LeaderId))).ToList(),
                Artifacts = sim.Artifacts.Registry.All.OrderByDescending(a => a.Fame).Select(a => new ArtifactSnapshot(sim, a)).ToList(),
                Tales = sim.Tales.Book.Tales.OrderByDescending(t => t.Fame).Select(t => new TaleSnapshot(t)).ToList(),
                Population = sim.Census.CountsNow(),
            };
            snap.Kinds = sim.Evolution.Tree.All.Select(l => new KindSnapshot(sim, l, snap.Population.TryGetValue(l.Id, out var n) ? n : 0)).ToList();
            if (includeTiles)
            {
                snap.Tiles = map.AllTiles.Select(t => new TileSnapshot(
                    t.Terrain.ToString(), t.Elevation, t.Moisture, sim.World.AmbientTemperature(t.Position, clock),
                    t.Plant?.Kind.ToString(), t.Plant?.Fullness ?? 0f, t.Timber, t.Fire, t.IsCave, t.LeyEnergy)
                    { Ore = t.Ore, Fish = t.Fish, IsRoad = t.IsRoad, Wear = t.Wear }).ToList();
            }
            return snap;
        }
    }

    public sealed class CreatureSnapshot
    {
        public int Id { get; }
        public string Name { get; }
        public string Species { get; }
        /// <summary>The first species of its line: "goblin" for a frost goblin. Handy for sprites and colours.</summary>
        public string RootSpecies { get; }
        public char Symbol { get; }
        public bool IsSapient { get; }
        public int X { get; }
        public int Y { get; }
        public string Sex { get; }
        public float Age { get; }
        public string Calling { get; }
        public int Level { get; }
        public float HitPoints { get; }
        public int MaxHitPoints { get; }
        public float Mana { get; }
        public string Activity { get; }
        public string? Behaviour { get; }
        public bool IsSleeping { get; }
        public int SettlementId { get; }
        public int PartnerId { get; }
        public int Generation { get; }
        public int[] Abilities { get; }
        public IReadOnlyDictionary<string, float> Needs { get; }
        public IReadOnlyList<string> Status { get; }
        public string Temperament { get; }
        /// <summary>0..1 certainty that the gods exist.</summary>
        public float Faith { get; }
        /// <summary>-1 (hates the gods) .. 1 (loves them).</summary>
        public float Devotion { get; }
        public int CultId { get; }
        /// <summary>The warband it is marching with, or 0.</summary>
        public int WarbandId { get; }
        /// <summary>The caravan it is travelling with, or 0.</summary>
        public int CaravanId { get; }
        /// <summary>The gang of robbers it belongs to, or 0.</summary>
        public int GangId { get; }
        /// <summary>The good it is carrying to the village store, or null.</summary>
        public string? Burden { get; }
        /// <summary>The named thing it carries, or 0.</summary>
        public int ArtifactId { get; }
        /// <summary>The artifact it is searching for or plotting to steal, or 0.</summary>
        public int QuestArtifactId { get; }
        /// <summary>The artifact that has a hold on its mind, or 0.</summary>
        public int ObsessionId { get; }
        /// <summary>How strong that hold is, from 0 to 1 (mad).</summary>
        public float Obsession { get; }
        /// <summary>The customs this person actively keeps, in words.</summary>
        public IReadOnlyList<string> Customs { get; }
        /// <summary>What is not over yet between this person and others, in words: secrets, vows, quarrels and promises.</summary>
        public IReadOnlyList<string> Unfinished { get; }
        /// <summary>The name of their ambition, e.g. "GreatWizard", or null.</summary>
        public string? Ambition { get; }
        /// <summary>What they want from life, e.g. "to be the greatest wizard alive", or null.</summary>
        public string? Wants { get; }
        /// <summary>What they are doing about it, as a sentence, or null.</summary>
        public string? Plan { get; }
        /// <summary>What led to it, in a few sentences, or null.</summary>
        public string? Why { get; }
        /// <summary>How much each ability has grown by training, in the order of <see cref="Abilities"/>.</summary>
        public int[] Trained { get; }

        private CreatureSnapshot(Simulation sim, Creature c)
        {
            Id = c.Id.Value;
            Name = c.Label;
            Species = c.Species.Id;
            RootSpecies = c.Species.Root.Id;
            Symbol = c.Species.Symbol;
            IsSapient = c.Species.IsSapient;
            X = c.Position.X;
            Y = c.Position.Y;
            Sex = c.Sex.ToString();
            Age = c.AgeYears(sim.Clock);
            Calling = c.Calling.ToString();
            Level = c.Level;
            HitPoints = c.HitPoints;
            MaxHitPoints = c.MaxHitPoints;
            Mana = c.Mana.Current;
            Activity = c.Activity;
            Behaviour = c.CurrentBehaviour;
            IsSleeping = c.IsSleeping;
            SettlementId = c.SettlementId;
            PartnerId = c.PartnerId.Value;
            Generation = c.Generation;
            Abilities = c.Abilities.ToArray();
            Needs = c.Needs.ToDictionary(n => n.Definition.Key, n => n.Satisfaction);
            Status = c.Status.All.Select(s => s.Kind.ToString()).ToList();
            Temperament = c.Personality.Describe();
            Faith = c.Belief.Faith;
            Devotion = c.Belief.Devotion;
            CultId = c.CultId;
            WarbandId = c.WarbandId;
            CaravanId = c.CaravanId;
            GangId = c.GangId;
            Burden = c.Burden?.Good.Id;
            ArtifactId = c.Treasure?.Id ?? 0;
            ObsessionId = c.ObsessionId;
            Obsession = c.Obsession;
            QuestArtifactId = c.QuestArtifactId;
            Customs = c.Customs.All.Where(k => k.Value >= CustomSet.Observed).OrderByDescending(k => k.Value).Select(k => k.Key.Describe()).ToList();
            Unfinished = c.Species.IsSapient ? sim.Families.LooseEnds.Of(c).Select(e => LooseEnds.Describe(sim, e, c)).OfType<string>().ToList() : (IReadOnlyList<string>)Array.Empty<string>();
            Trained = Enumerable.Range(0, AbilityScores.Count).Select(i => c.Learned((Ability)i)).ToArray();
            if (sim.Ambitions.Of(c) is { } ambition)
            {
                Ambition = ambition.Kind.ToString();
                Wants = sim.Chronicle.Ambitions.Goal(ambition);
                Plan = sim.Chronicle.Ambitions.Plan(c, ambition);
                Why = sim.Chronicle.Entries.FirstOrDefault(e => e.Tick == ambition.Since && e.Topic == "AmbitionFormed" && e.People.Count > 0 && e.People[0].Who == c.Id)?.Why;
            }
        }

        internal static CreatureSnapshot From(Simulation sim, Creature c) => new CreatureSnapshot(sim, c);
    }

    /// <summary>A species, or a kind that split off from one.</summary>
    public sealed class KindSnapshot
    {
        public string Id { get; }
        public string Name { get; }
        public string Plural { get; }
        /// <summary>The kind it split off from, or null for the first kinds.</summary>
        public string? ParentId { get; }
        public bool IsSapient { get; }
        public int Population { get; }
        public int PeakPopulation { get; }
        /// <summary>The year it became a kind of its own, or 0 if it was always there.</summary>
        public int SinceYear { get; }
        /// <summary>What changed it, e.g. "cold", or null.</summary>
        public string? Shape { get; }
        /// <summary>What it looks like, for kinds that arose here.</summary>
        public string? Look { get; }
        /// <summary>The village where it began, if it is a people.</summary>
        public string? Homeland { get; }
        /// <summary>Typical ability scores: STR, DEX, CON, INT, WIS, CHA.</summary>
        public int[] Abilities { get; }
        public IReadOnlyList<string> Traits { get; }

        internal KindSnapshot(Simulation sim, FantasySim.Evolution.Lineage line, int population)
        {
            var s = sim.Species[line.Id];
            var record = sim.Evolution.RecordOf(line.Id);
            Id = s.Id; Name = s.Name; Plural = s.Plural; ParentId = s.Parent?.Id; IsSapient = s.IsSapient;
            Population = population;
            PeakPopulation = System.Math.Max(line.Peak, population);
            SinceYear = record?.Year ?? 0;
            Shape = record?.Shape.Id; Look = record?.Shape.Look; Homeland = record?.HomelandName;
            Abilities = CreatureFactory.TypicalAbilities(s).ToArray();
            Traits = s.Traits == Species.Trait.None ? new List<string>() : s.Traits.ToString().Split(',').Select(t => t.Trim()).ToList();
        }
    }

    public sealed class StructureSnapshot
    {
        public int Id { get; }
        public string Kind { get; }
        public int X { get; }
        public int Y { get; }
        public int OwnerId { get; }
        public int SettlementId { get; }
        public bool IsComplete { get; }
        public float Progress { get; }
        public float Condition { get; }
        public float StoredFood { get; }
        public bool IsLit { get; }

        public StructureSnapshot(int id, string kind, int x, int y, int ownerId, int settlementId, bool isComplete,
            float progress, float condition, float storedFood, bool isLit)
        {
            Id = id; Kind = kind; X = x; Y = y; OwnerId = ownerId; SettlementId = settlementId; IsComplete = isComplete;
            Progress = progress; Condition = condition; StoredFood = storedFood; IsLit = isLit;
        }
    }

    public sealed class SettlementSnapshot
    {
        public int Id { get; }
        public string Name { get; }
        public string Species { get; }
        public int X { get; }
        public int Y { get; }
        public int Population { get; }
        public int LeaderId { get; }
        public string? LeaderName { get; }
        public float StoredFood { get; }
        public float AgeYears { get; }
        /// <summary>The village its founders came from, or 0.</summary>
        public int ParentId { get; internal set; }
        /// <summary>What is changing the children born here, strongest first: cold, deep, shore, wood, marsh, open, ley, war or hunger.</summary>
        public IReadOnlyList<string> ShapedBy { get; internal set; } = new List<string>();
        public IReadOnlyList<TraditionSnapshot> Traditions { get; internal set; } = new List<TraditionSnapshot>();
        /// <summary>Average worship and defiance of the residents, each 0..1.</summary>
        public float Worship { get; internal set; }
        public float Defiance { get; internal set; }
        /// <summary>What the village is suffering from, as a prayer kind (Food, Rain, Healing, Protection), or null.</summary>
        public string? Trouble { get; internal set; }
        /// <summary>Its stores, prices and crafts, or null for a village founded today.</summary>
        public EconomySnapshot? Economy { get; internal set; }
        /// <summary>The rite being held right now, or null.</summary>
        public string? Rite { get; internal set; }

        public SettlementSnapshot(int id, string name, string species, int x, int y, int population, int leaderId,
            string? leaderName, float storedFood, float ageYears)
        {
            Id = id; Name = name; Species = species; X = x; Y = y; Population = population; LeaderId = leaderId;
            LeaderName = leaderName; StoredFood = storedFood; AgeYears = ageYears;
        }
    }

    public sealed class TraditionSnapshot
    {
        public string Kind { get; }
        public string Subject { get; }
        /// <summary>Completes "The people of X ...", e.g. "will not eat boar".</summary>
        public string Description { get; }
        public string? Origin { get; }
        public float Strength { get; }

        public TraditionSnapshot(string kind, string subject, string description, string? origin, float strength)
        {
            Kind = kind; Subject = subject; Description = description; Origin = origin; Strength = strength;
        }
    }

    public sealed class CultSnapshot
    {
        public int Id { get; }
        public string Name { get; }
        /// <summary>"Worship" or "Defiance".</summary>
        public string Stance { get; }
        public string Symbol { get; }
        public string Tenet { get; }
        public int Members { get; }
        public int ProphetId { get; }
        public string? ProphetName { get; }
        public float AgeYears { get; }

        public CultSnapshot(int id, string name, string stance, string symbol, string tenet, int members, int prophetId, string? prophetName, float ageYears)
        {
            Id = id; Name = name; Stance = stance; Symbol = symbol; Tenet = tenet; Members = members;
            ProphetId = prophetId; ProphetName = prophetName; AgeYears = ageYears;
        }
    }

    public sealed class PrayerSnapshot
    {
        public int Id { get; }
        public string Kind { get; }
        public int SettlementId { get; }
        public string SettlementName { get; }
        public int PetitionerId { get; }
        public int Voices { get; }
        public float AgeYears { get; }

        public PrayerSnapshot(int id, string kind, int settlementId, string settlementName, int petitionerId, int voices, float ageYears)
        {
            Id = id; Kind = kind; SettlementId = settlementId; SettlementName = settlementName; PetitionerId = petitionerId;
            Voices = voices; AgeYears = ageYears;
        }
    }

    /// <summary>How two villages stand with each other.</summary>
    public sealed class RelationSnapshot
    {
        public int SettlementA { get; }
        public int SettlementB { get; }
        /// <summary>"None", "Truce", "Alliance", "Tribute" or "War".</summary>
        public string Pact { get; }
        /// <summary>The village paying tribute, or 0.</summary>
        public int TributaryId { get; }
        /// <summary>-100 (hatred) .. 100 (brotherhood).</summary>
        public float Trust { get; }
        /// <summary>What A holds against B, 0..100, and the worst of its reasons.</summary>
        public float GrudgeOfA { get; }
        public string? ReasonOfA { get; }
        /// <summary>What B holds against A, 0..100, and the worst of its reasons.</summary>
        public float GrudgeOfB { get; }
        public string? ReasonOfB { get; }

        internal RelationSnapshot(Relation r)
        {
            SettlementA = r.A; SettlementB = r.B; Pact = r.Pact.ToString(); TributaryId = r.TributaryId; Trust = r.Trust;
            GrudgeOfA = r.Grudge(r.A); ReasonOfA = r.WorstOf(r.A)?.Reason;
            GrudgeOfB = r.Grudge(r.B); ReasonOfB = r.WorstOf(r.B)?.Reason;
        }
    }

    public sealed class WarSnapshot
    {
        public int Id { get; }
        public int AttackerId { get; }
        public string AttackerName { get; }
        public int DefenderId { get; }
        public string DefenderName { get; }
        public string Cause { get; }
        public bool WasBetrayal { get; }
        /// <summary>"Ongoing", "Stalemate", "AttackerVictory", "DefenderVictory" or "Ended" (one side is gone).</summary>
        public string Outcome { get; }
        public int AttackerLosses { get; }
        public int DefenderLosses { get; }
        public int AttackerVictories { get; }
        public int DefenderVictories { get; }
        public float Years { get; }

        internal WarSnapshot(War w, string attacker, string defender, float years)
        {
            Id = w.Id; AttackerId = w.AttackerId; AttackerName = attacker; DefenderId = w.DefenderId; DefenderName = defender;
            Cause = w.Cause; WasBetrayal = w.WasBetrayal; Outcome = w.Outcome.ToString(); Years = years;
            AttackerLosses = w.AttackerLosses; DefenderLosses = w.DefenderLosses;
            AttackerVictories = w.AttackerVictories; DefenderVictories = w.DefenderVictories;
        }
    }

    public sealed class WarbandSnapshot
    {
        public int Id { get; }
        public int WarId { get; }
        public int SettlementId { get; }
        public int TargetId { get; }
        public int CaptainId { get; }
        /// <summary>The captain's position.</summary>
        public int X { get; }
        public int Y { get; }
        /// <summary>"Mustering", "Marching", "Raiding" or "Returning".</summary>
        public string Phase { get; }
        public IReadOnlyList<int> MemberIds { get; }
        public float Loot { get; }

        internal WarbandSnapshot(Warband b, Creature? captain)
        {
            Id = b.Id; WarId = b.War.Id; SettlementId = b.VillageId; TargetId = b.TargetId; CaptainId = b.CaptainId.Value;
            X = captain?.Position.X ?? 0; Y = captain?.Position.Y ?? 0; Phase = b.Phase.ToString();
            MemberIds = b.Members.Select(m => m.Value).ToList(); Loot = b.Loot;
        }
    }

    /// <summary>One good in a village's store.</summary>
    public sealed class GoodSnapshot
    {
        public string Good { get; }
        public string Name { get; }
        public float Stock { get; }
        /// <summary>What people would like to have in store.</summary>
        public float Want { get; }
        public float Price { get; }
        /// <summary>The price as a multiple of normal: above 1 is dear, below 1 is cheap.</summary>
        public float Dearness { get; }
        /// <summary>0..1, how good the village is at producing it.</summary>
        public float Mastery { get; }

        internal GoodSnapshot(FantasySim.Economy.Market m, FantasySim.Economy.Good g)
        {
            Good = g.Id; Name = g.Name; Stock = m.Stock(g); Want = m.Want(g); Price = m.Price(g); Dearness = m.Dearness(g); Mastery = m.Mastery(g);
        }
    }

    /// <summary>The working life of a village.</summary>
    public sealed class EconomySnapshot
    {
        public IReadOnlyList<GoodSnapshot> Goods { get; }
        /// <summary>The good it is known for, or null.</summary>
        public string? Speciality { get; }
        /// <summary>The work most worth doing today, best first: "Fishing", "Mining", "Smithing"...</summary>
        public IReadOnlyList<string> Work { get; }
        /// <summary>0..1, how well its people are equipped with tools and clothed in furs.</summary>
        public float Outfitting { get; }
        public float Clothing { get; }

        internal EconomySnapshot(VillageEconomy v)
        {
            Goods = v.Market.Goods.Select(g => new GoodSnapshot(v.Market, g)).ToList();
            Speciality = v.Speciality?.Id; Work = v.Jobs.Select(j => j.Info.Kind.ToString()).ToList();
            Outfitting = v.Outfitting; Clothing = v.Clothing;
        }
    }

    public sealed class CaravanSnapshot
    {
        public int Id { get; }
        public int HomeId { get; }
        public int HostId { get; }
        public int MasterId { get; }
        /// <summary>The master's position.</summary>
        public int X { get; }
        public int Y { get; }
        /// <summary>"Loading", "Outbound", "Bartering" or "Homebound".</summary>
        public string Phase { get; }
        /// <summary>True if it carries food to a starving neighbour, for nothing in return.</summary>
        public bool IsRelief { get; }
        public bool UnderAttack { get; }
        public IReadOnlyList<int> MemberIds { get; }
        /// <summary>Units carried, by good id.</summary>
        public IReadOnlyDictionary<string, float> Cargo { get; }

        internal CaravanSnapshot(Caravan c, Creature? master)
        {
            Id = c.Id; HomeId = c.HomeId; HostId = c.HostId; MasterId = c.MasterId.Value; Phase = c.Phase.ToString();
            X = master?.Position.X ?? 0; Y = master?.Position.Y ?? 0; IsRelief = c.IsRelief; UnderAttack = c.UnderAttack;
            MemberIds = c.Members.Select(m => m.Value).ToList(); Cargo = c.Cargo.ToDictionary(k => k.Key.Id, k => k.Value);
        }
    }

    public sealed class RouteSnapshot
    {
        public int SettlementA { get; }
        public int SettlementB { get; }
        public int Trips { get; }
        /// <summary>The name of the road, once there is one.</summary>
        public string? Name { get; }
        public bool IsRoad { get; }
        public float Danger { get; }
        /// <summary>The good that makes up most of the trade.</summary>
        public string? MainGood { get; }
        /// <summary>The tiles it runs over, as x,y pairs.</summary>
        public IReadOnlyList<(int X, int Y)> Tiles { get; }

        internal RouteSnapshot(TradeRoute r)
        {
            SettlementA = r.A; SettlementB = r.B; Trips = r.Trips; Name = r.Name; IsRoad = r.IsRoad; Danger = r.Danger; MainGood = r.MainGood?.Id;
            Tiles = r.Trail.Select(p => (p.X, p.Y)).ToList();
        }
    }

    public sealed class GangSnapshot
    {
        public int Id { get; }
        public string Name { get; }
        public int LeaderId { get; }
        public string? LeaderName { get; }
        /// <summary>The village most of them came from, or 0.</summary>
        public int OriginId { get; }
        /// <summary>Where they hide.</summary>
        public int X { get; }
        public int Y { get; }
        public int Robberies { get; }
        public IReadOnlyList<int> MemberIds { get; }

        internal GangSnapshot(Gang g, Creature? leader)
        {
            Id = g.Id; Name = g.Name; LeaderId = g.LeaderId.Value; LeaderName = leader?.FullName; OriginId = g.OriginId;
            X = g.Hideout.X; Y = g.Hideout.Y; Robberies = g.Robberies; MemberIds = g.Members.Select(m => m.Value).ToList();
        }
    }

    public sealed class ArtifactSnapshot
    {
        public int Id { get; }
        public string Name { get; }
        public string Kind { get; }
        /// <summary>1 (fine work) to 3 (a wonder).</summary>
        public int Quality { get; }
        public float Fame { get; }
        /// <summary>"Held", "Enshrined", "Lost", "Buried" or "Broken".</summary>
        public string State { get; }
        public int HolderId { get; }
        public string? HolderName { get; }
        /// <summary>The village it is in, or 0.</summary>
        public int SettlementId { get; }
        /// <summary>The village that wants it back, or 0.</summary>
        public int ClaimantId { get; }
        /// <summary>The name of the magic in it, e.g. "LongLife", or null if it is an ordinary thing. A god can see it before people can.</summary>
        public string? Magic { get; }
        /// <summary>What the magic does, as the end of a sentence that begins with its name, or null.</summary>
        public string? MagicEffect { get; }
        /// <summary>True once people know about it.</summary>
        public bool IsMagicKnown { get; }
        /// <summary>The ability it lends to whoever carries it, e.g. "Intelligence", or null.</summary>
        public string? Lends { get; }
        /// <summary>How much of that ability it lends.</summary>
        public int Lending { get; }
        public int X { get; }
        public int Y { get; }
        /// <summary>Its story, one line per change of hands, oldest first.</summary>
        public IReadOnlyList<ProvenanceSnapshot> History { get; }

        internal ArtifactSnapshot(Simulation sim, Artifact a)
        {
            Id = a.Id; Name = a.Name; Kind = a.Kind.ToString(); Quality = a.Quality; Fame = a.Fame; State = a.State.ToString();
            HolderId = a.HolderId.Value; HolderName = sim.FindCreature(a.HolderId)?.FullName; SettlementId = sim.Artifacts.VillageOf(a); ClaimantId = a.ClaimantId;
            if (a.Magic != Enchantment.None) { Magic = a.Magic.ToString(); MagicEffect = a.Magic.Describe(); }
            IsMagicKnown = a.IsMagicKnown;
            Lends = a.Lends?.ToString();
            Lending = a.Lending;
            var p = sim.Artifacts.PositionOf(a);
            X = p.X; Y = p.Y;
            History = a.History.Select(h => new ProvenanceSnapshot((int)(h.Tick / sim.Clock.TicksPerYear) + 1, h.Text)).ToList();
        }
    }

    public sealed class ProvenanceSnapshot
    {
        public int Year { get; }
        public string Text { get; }
        internal ProvenanceSnapshot(int year, string text) { Year = year; Text = text; }
    }

    public sealed class TaleSnapshot
    {
        public int Id { get; }
        public int HeroId { get; }
        /// <summary>What people say happened.</summary>
        public string Told { get; }
        /// <summary>What really happened.</summary>
        public string Truth { get; }
        public float Fame { get; }
        public IReadOnlyList<int> KnownBy { get; }

        internal TaleSnapshot(Tale t)
        {
            Id = t.Id; HeroId = t.HeroId.Value; Told = t.Told; Truth = t.Truth; Fame = t.Fame; KnownBy = t.KnownBy.OrderBy(k => k).ToList();
        }
    }

    public sealed class TileSnapshot
    {
        public string Terrain { get; }
        public float Elevation { get; }
        public float Moisture { get; }
        public float Temperature { get; }
        public string? Plant { get; }
        public float PlantFullness { get; }
        public float Timber { get; }
        public float Fire { get; }
        public bool IsCave { get; }
        public float LeyEnergy { get; }
        /// <summary>Iron ore left in the ground.</summary>
        public float Ore { get; internal set; }
        /// <summary>Fish in the shallows, 0..10.</summary>
        public float Fish { get; internal set; }
        /// <summary>True where feet have worn a road.</summary>
        public bool IsRoad { get; internal set; }
        public float Wear { get; internal set; }

        public TileSnapshot(string terrain, float elevation, float moisture, float temperature, string? plant,
            float plantFullness, float timber, float fire, bool isCave, float leyEnergy)
        {
            Terrain = terrain; Elevation = elevation; Moisture = moisture; Temperature = temperature; Plant = plant;
            PlantFullness = plantFullness; Timber = timber; Fire = fire; IsCave = isCave; LeyEnergy = leyEnergy;
        }
    }
}
