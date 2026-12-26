using System;
using System.Collections.Generic;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Magic;
using FantasySim.Needs;
using FantasySim.Simulation.Behaviours;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using Groundwork.Foundation;
using Groundwork.Genetics;
using Groundwork.Needs;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Creatures
{
    public enum Sex { Female, Male, None }

    /// <summary>An unborn child (or litter) carried by a mother.</summary>
    public sealed class Pregnancy
    {
        public EntityId FatherId { get; }
        public Genome FatherGenome { get; }
        public SpeciesDefinition FatherSpecies { get; }
        public long ConceivedTick { get; }
        public long DueTick { get; }

        public Pregnancy(EntityId fatherId, Genome fatherGenome, SpeciesDefinition fatherSpecies, long conceived, long due)
        {
            FatherId = fatherId; FatherGenome = fatherGenome; FatherSpecies = fatherSpecies; ConceivedTick = conceived; DueTick = due;
        }
    }

    /// <summary>
    /// A living (or unliving) being: the aggregate of its species, genes, abilities, needs, mind and history.
    /// State is publicly readable so UIs can inspect anything; mutation happens through simulation systems.
    /// </summary>
    public sealed class Creature
    {
        // ---------- Identity ----------
        public EntityId Id { get; }
        public string Name { get; internal set; }
        public string? FamilyName { get; internal set; }
        /// <summary>For one of the dead who was called by name: who they were.</summary>
        public EntityId RaisedFrom { get; internal set; }
        /// <summary>A title earned through deeds, e.g. "the Wolfslayer".</summary>
        public string? Epithet { get; internal set; }
        public SpeciesDefinition Species { get; internal set; }
        public Sex Sex { get; }
        public Genome Genome { get; }
        public int Generation { get; }
        /// <summary>The village it was born in, or 0 for beasts, founders and strangers from beyond the map.</summary>
        public int BirthVillageId { get; internal set; }
        /// <summary>For beasts, the kind of land that shaped it in the womb, or null. See <see cref="Lineages.LandShape"/>.</summary>
        public string? BirthLand { get; internal set; }
        /// <summary>The hero it was named after, if any.</summary>
        public string? Namesake { get; internal set; }

        // ---------- Abilities ----------
        /// <summary>The ability scores it has today: those it was born with, what it has learnt since, and what its treasure lends it.</summary>
        public AbilityScores Abilities => Treasure?.Lends is Ability lent ? OwnAbilities.With(lent, OwnAbilities[lent] + Treasure.Lending) : OwnAbilities;
        /// <summary>The same without its treasure.</summary>
        public AbilityScores OwnAbilities { get; private set; }
        private int[]? _learned; // null for someone who has never trained, and in saves from before 0.21.0
        public Personality Personality { get; }
        public Calling Calling { get; internal set; }
        public int Level { get; private set; } = 1;
        public float Experience { get; private set; }
        public SkillSet Skills { get; } = new SkillSet();
        /// <summary>True if born with the magical gift.</summary>
        public bool IsGifted { get; internal set; }

        // ---------- Body ----------
        public float HitPoints { get; internal set; }
        public int MaxHitPoints { get; private set; }
        public NeedSet Needs { get; }
        public ManaPool Mana { get; }
        public Spellbook Spells { get; } = new Spellbook();
        public StatusEffects Status { get; } = new StatusEffects();
        public Inventory Inventory { get; } = new Inventory();

        /// <summary>Goods it is bringing to the village store, if any.</summary>
        public FantasySim.Economy.Lot? Burden { get; internal set; }
        /// <summary>1 if its village can equip it with decent iron, else 0.</summary>
        public int Arms { get; internal set; }
        /// <summary>°C of cold kept out by furs from the village store.</summary>
        public float Clothing { get; internal set; }

        /// <summary>The named thing it carries, if any.</summary>
        public Artifact? Treasure { get; internal set; }
        /// <summary>The lost artifact it is searching for, or 0.</summary>
        public int QuestArtifactId { get; internal set; }
        /// <summary>True if that artifact is in someone else's hands and the plan is to steal it.</summary>
        public bool QuestIsHeist { get; internal set; }
        internal long QuestUntil { get; set; }
        /// <summary>The artifact that has a hold on its mind, or 0. It may no longer be the one who has it.</summary>
        public int ObsessionId { get; internal set; }
        /// <summary>How strong that hold is, from 0 to 1 (mad).</summary>
        public float Obsession { get; internal set; }
        /// <summary>The artifact it once lost its mind to, or 0.</summary>
        public int MaddenedById { get; internal set; }
        internal long NextMadActTick { get; set; }
        /// <summary>Nobody tries their luck as a thief too often.</summary>
        internal long NextHeistTick { get; set; }

        // ---------- Mind ----------
        public Memory Memory { get; } = new Memory();
        public Relationships Relationships { get; } = new Relationships();
        internal UtilityBrain<CreatureContext>? Brain { get; set; }
        internal Perception Senses { get; } = new Perception();
        /// <summary>The creature this one is currently hunting, fighting, courting or helping.</summary>
        public EntityId TargetId { get; internal set; }
        /// <summary>The name of the behaviour currently driving the creature.</summary>
        public string? CurrentBehaviour => Brain?.Current?.Name;
        /// <summary>The utility scores from the creature's last decision: why it is doing what it does.</summary>
        public IReadOnlyList<ActionScore> LastDecision => Brain?.LastScores ?? (IReadOnlyList<ActionScore>)Array.Empty<ActionScore>();
        /// <summary>Human-readable description of what the creature is doing right now.</summary>
        public string Activity { get; internal set; } = "idle";
        public bool IsSleeping { get; internal set; }
        /// <summary>True for a dragon that sleeps for years. It needs nothing, and notices nothing until somebody wakes it.</summary>
        public bool IsDormant { get; internal set; }
        /// <summary>What it thinks of the gods, shaped by what it has witnessed and heard.</summary>
        public Belief Belief { get; } = new Belief();
        /// <summary>0..1 certainty that the gods exist. See <see cref="Belief"/> for whether that is love or hatred.</summary>
        public float Faith => Belief.Faith;
        /// <summary>The cult it belongs to, or 0.</summary>
        public int CultId { get; internal set; }
        internal long LastPrayedTick { get; set; } = -100000;
        /// <summary>The ways it was raised in and still keeps.</summary>
        public CustomSet Customs { get; } = new CustomSet();
        /// <summary>Fame earned through deeds; used for leadership and chronicles.</summary>
        public float Renown { get; internal set; }

        // ---------- Place ----------
        public GridPoint Position { get; internal set; }
        internal float MovePoints { get; set; }
        internal List<GridPoint> Path { get; } = new List<GridPoint>();
        internal GridPoint? PathGoal { get; set; }
        public EntityId HomeId { get; internal set; }
        public int SettlementId { get; internal set; }
        /// <summary>When it last moved to a new village, or 0. Newcomers are not trusted to lead.</summary>
        internal long MovedTick { get; set; }
        /// <summary>The warband it is marching with, or 0.</summary>
        public int WarbandId { get; internal set; }
        /// <summary>The caravan it is travelling with, or 0.</summary>
        public int CaravanId { get; internal set; }
        /// <summary>The gang of robbers it belongs to, or 0.</summary>
        public int GangId { get; internal set; }
        /// <summary>Caravans brought safely home as master.</summary>
        public int CaravansLed { get; internal set; }

        // ---------- Family ----------
        public EntityId MotherId { get; internal set; }
        public EntityId FatherId { get; internal set; }
        public EntityId PartnerId { get; internal set; }
        /// <summary>The creature this one follows: a pack alpha, a mother, or a necromancer master.</summary>
        public EntityId LeaderId { get; internal set; }
        public List<EntityId> Children { get; } = new List<EntityId>();
        public Pregnancy? Pregnancy { get; internal set; }
        public long LastMatedTick { get; internal set; } = -100000;
        public long LastAttackedTick { get; internal set; } = -100000;
        public EntityId LastAttackerId { get; internal set; }
        /// <summary>Until then nothing wakes it up, not even a blow.</summary>
        public long SleepsThroughUntil { get; internal set; } = -100000;

        // ---------- Life ----------
        public long BirthTick { get; internal set; }
        public long LifespanTicks { get; internal set; }
        public long? DeathTick { get; private set; }
        public string? CauseOfDeath { get; private set; }
        public EntityId KilledBy { get; private set; }
        public int Kills { get; internal set; }
        /// <summary>Battles won as captain, or as the hero of the defence.</summary>
        public int BattlesWon { get; internal set; }
        public bool IsAlive => DeathTick == null;

        internal Creature(EntityId id, string name, SpeciesDefinition species, Sex sex, Genome genome, AbilityScores abilities,
            GridPoint position, long birthTick, EntityId mother, EntityId father, int generation)
        {
            Id = id;
            Name = name;
            Species = species;
            Sex = sex;
            Genome = genome;
            OwnAbilities = abilities;
            Personality = Personality.FromGenome(genome);
            Position = position;
            BirthTick = birthTick;
            MotherId = mother;
            FatherId = father;
            Generation = generation;
            Needs = new NeedSet();
            Mana = new ManaPool(0f, 0f);
            Calling = species.IsSapient ? Calling.None : Calling.None;
            RecalculateHitPoints(fill: true);
        }

        // ---------- Derived values ----------

        public string FullName
        {
            get
            {
                var n = string.IsNullOrEmpty(FamilyName) ? Name : Name + " " + FamilyName;
                return Epithet == null ? n : n + " " + Epithet;
            }
        }

        public bool IsNamed => Species.IsSapient || Species.PopulationCap > 0;

        /// <summary>A short label suitable for logs: the name of a person, "the wolf Ashfang", or "a skeleton".</summary>
        public string Label => Species.IsSapient || !RaisedFrom.IsNone ? FullName : (IsNamed ? "the " : "a ") + Species.Name.ToLowerInvariant() + (IsNamed ? " " + FullName : "");

        public float AgeYears(SimClock clock) => clock.TicksToYears(clock.Tick - BirthTick);
        public bool IsAdult(SimClock clock) => AgeYears(clock) >= Species.MaturityYears;
        /// <summary>Half-grown, or older: no work, war or marriage yet, but they bring food home (from twelve, for most peoples).</summary>
        public bool IsOldEnoughToHelp(SimClock clock) => AgeYears(clock) >= Species.MaturityYears * 2f / 3f;
        /// <summary>Very young creatures depend on their mother.</summary>
        public bool IsInfant(SimClock clock) => AgeYears(clock) < Species.MaturityYears * 0.25f;
        public bool IsElder(SimClock clock) => clock.Tick - BirthTick > LifespanTicks * 0.8f;

        public float HealthFraction => MaxHitPoints <= 0 ? 0 : HitPoints / MaxHitPoints;

        public bool IsUndead => Species.Has(Trait.Undead);

        public int ArmorClass
        {
            get
            {
                int ac = 10 + Abilities.Modifier(Ability.Dexterity) + Species.NaturalArmor + CallingInfo.ArmorBonus(Calling) + (Treasure?.Guard ?? 0);
                if (Status.Has(StatusKind.Warded)) ac += 3;
                if (IsSleeping) ac -= 4;
                return ac;
            }
        }

        public int RollBonus
        {
            get
            {
                int b = 0;
                if (Status.Has(StatusKind.Blessed)) b += 2;
                if (Status.Has(StatusKind.Cursed)) b -= 2;
                if (Status.Has(StatusKind.Inspired)) b += 1;
                return b;
            }
        }

        public int AttackBonus
        {
            get
            {
                int str = Abilities.Modifier(Ability.Strength), dex = Abilities.Modifier(Ability.Dexterity);
                int ab = Math.Max(str, Calling == Calling.Ranger || Calling == Calling.Rogue ? dex : str);
                return ab + ProficiencyBonus + Skills.Rank(Skill.Melee) / 2 + RollBonus + (Treasure?.Edge ?? 0) + Arms;
            }
        }

        public int ProficiencyBonus => 2 + (Level - 1) / 4;

        public int DamageBonus => Math.Max(0, Abilities.Modifier(Ability.Strength)) + (Calling == Calling.Warrior ? 2 : 0) + (Treasure?.Edge ?? 0) + Arms;

        /// <summary>Rough fighting strength, used for threat assessment.</summary>
        public float CombatPower => Math.Max(1f, HitPoints) * (Species.Attack.Average + DamageBonus + 1f) * (1f + (ArmorClass - 10) * 0.08f);

        public int CastingBonus
        {
            get
            {
                var ab = CallingInfo.PrimaryAbility(Calling);
                if (!CallingInfo.IsCaster(Calling)) ab = Ability.Wisdom;
                return Abilities.Modifier(ab) + ProficiencyBonus + Skills.Rank(Skill.Arcana) / 2 + RollBonus;
            }
        }

        public int PerceptionRadius
        {
            get
            {
                int r = 6 + Abilities.Modifier(Ability.Wisdom);
                if (Calling == Calling.Ranger) r += 3;
                if (Species.Has(Trait.Flying)) r += 4;
                return Math.Max(3, r);
            }
        }

        // ---------- State changes ----------

        internal void RecalculateHitPoints(bool fill = false)
        {
            int con = Abilities.Modifier(Ability.Constitution);
            int perLevel = Math.Max(1, Species.HitDieSides / 2 + 1 + con + CallingInfo.HitDieBonus(Calling));
            int max = Math.Max(1, Species.BaseHitPoints + con + perLevel * (Level - 1));
            float fraction = MaxHitPoints > 0 ? HitPoints / MaxHitPoints : 1f;
            MaxHitPoints = max;
            HitPoints = fill ? max : Math.Min(max, Math.Max(HitPoints, fraction * max));
        }

        public static int LevelForExperience(float xp) => Math.Min(20, 1 + (int)Math.Sqrt(Math.Max(0f, xp) / 40f));

        /// <summary>How many points of an ability it owes to training.</summary>
        public int Learned(Ability ability) => _learned?[(int)ability] ?? 0;

        /// <summary>One point more, through training.</summary>
        internal void Improve(Ability ability)
        {
            int before = OwnAbilities.Modifier(ability);
            (_learned ??= new int[AbilityScores.Count])[(int)ability]++;
            OwnAbilities = OwnAbilities.With(ability, OwnAbilities[ability] + 1);
            if (OwnAbilities.Modifier(ability) == before) return;
            if (ability == Ability.Constitution) RecalculateHitPoints();
            if (CallingInfo.IsCaster(Calling) && ability == CallingInfo.PrimaryAbility(Calling)) Mana.SetMax(Mana.Max + 3f);
        }

        /// <summary>It was born anew, in a way, with other scores. It keeps what it has learnt.</summary>
        internal void ResetAbilities(AbilityScores born)
        {
            for (int i = 0; i < AbilityScores.Count; i++)
                if (Learned((Ability)i) is int learned && learned > 0) born = born.With((Ability)i, born[(Ability)i] + learned);
            OwnAbilities = born;
        }

        /// <summary>Adds experience; returns the number of levels gained.</summary>
        internal int GainExperience(float xp)
        {
            Experience += Math.Max(0f, xp);
            int newLevel = LevelForExperience(Experience);
            int gained = newLevel - Level;
            if (gained > 0)
            {
                Level = newLevel;
                RecalculateHitPoints();
                if (Mana.HasMagic) Mana.SetMax(Mana.Max + 4f * gained);
            }
            return gained;
        }

        /// <summary>True if it cannot bear to be without this.</summary>
        internal bool IsObsessedWith(Artifact a) => ObsessionId == a.Id && Obsession >= 0.35f;

        internal void Heal(float amount) => HitPoints = Math.Min(MaxHitPoints, HitPoints + Math.Max(0f, amount));

        internal void Damage(float amount) => HitPoints -= Math.Max(0f, amount);

        internal void Die(long tick, string cause, EntityId killer)
        {
            if (!IsAlive) return;
            DeathTick = tick;
            CauseOfDeath = cause;
            KilledBy = killer;
            IsSleeping = false;
            Activity = "dead";
            Path.Clear();
        }

        public override string ToString() => $"{Label} ({Species.Name} {Id})";
    }
}
