// The knobs of the world. The names and texts here are also those in the settings file.
using System;

namespace FantasySim.Simulation
{
    /// <summary>A number that can be turned, what it does, and how far it can go.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class KnobAttribute : AboutAttribute
    {
        public float Min { get; }
        public float Max { get; }
        public KnobAttribute(string text, float min, float max) : base(text) { Min = min; Max = max; }
    }

    /// <summary>
    /// The numbers worth turning while you look for the world you want, by system. The systems read them all the time, so most take effect at
    /// once, also in a world that is already running. All other numbers stay in the code, next to what they are for.
    /// </summary>
    public sealed class WorldTuning
    {
        public PeopleTuning People { get; set; } = new PeopleTuning();
        public CultureTuning Culture { get; set; } = new CultureTuning();
        public ReligionTuning Religion { get; set; } = new ReligionTuning();
        public DiplomacyTuning Diplomacy { get; set; } = new DiplomacyTuning();
        public WarTuning War { get; set; } = new WarTuning();
        public TradeTuning Trade { get; set; } = new TradeTuning();
        public BanditTuning Bandits { get; set; } = new BanditTuning();
        public ArtifactTuning Artifacts { get; set; } = new ArtifactTuning();
        public EnchantmentTuning Enchantments { get; set; } = new EnchantmentTuning();
        public TaleTuning Tales { get; set; } = new TaleTuning();
        public EvolutionTuning Evolution { get; set; } = new EvolutionTuning();
        public PlagueTuning Plagues { get; set; } = new PlagueTuning();
        public MigrationTuning Migration { get; set; } = new MigrationTuning();
        public AmbitionTuning Ambitions { get; set; } = new AmbitionTuning();
        public RumourTuning Rumours { get; set; } = new RumourTuning();
        public DragonTuning Dragons { get; set; } = new DragonTuning();
        public FamilyStoryTuning FamilyStories { get; set; } = new FamilyStoryTuning();
        public WarStoryTuning WarStories { get; set; } = new WarStoryTuning();
        public VillageStoryTuning VillageStories { get; set; } = new VillageStoryTuning();
        public TellingTuning Telling { get; set; } = new TellingTuning();
    }

    /// <summary>Everyone, whatever their people.</summary>
    public sealed class PeopleTuning
    {
        [Knob("How many people and beasts a new world starts with, compared to usual.", 0.1f, 3)]
        public float StartingNumbers { get; set; } = 1f;

        [Knob("How easily people have children, compared to usual.", 0, 4)]
        public float Fertility { get; set; } = 1f;

        [Knob("How fast everyone gets hungry, beasts too, compared to usual.", 0, 3)]
        public float Hunger { get; set; } = 1f;

        [Knob("The chance that a mother does not survive a birth.", 0, 1)]
        public float ChildbirthRisk { get; set; } = 0.015f;

        [Knob("How much peoples who dislike each other by nature do so, compared to usual.", 0, 3)]
        public float Prejudice { get; set; } = 1f;

        [Knob("How much likes and dislikes fade in a day. They go up to 100.", 0, 20)]
        public float Forgetting { get; set; } = 0.6f;

        [Knob("How many people a village has before some may leave to found another.", 10, 200)]
        public int CrowdedVillage { get; set; } = 38;
    }

    /// <summary>Customs and taboos.</summary>
    public sealed class CultureTuning
    {
        [Knob("How strongly a memorable event changes the customs of a village, compared to usual.", 0, 4)]
        public float SpeedOfChange { get; set; } = 1f;

        [Knob("How much people mind when somebody breaks a taboo, compared to usual.", 0, 5)]
        public float TabooAnger { get; set; } = 1f;
    }

    /// <summary>Faith and cults.</summary>
    public sealed class ReligionTuning
    {
        [Knob("The chance per day that a village with a passionate believer gets a prophet.", 0, 1)]
        public float ProphetChance { get; set; } = 0.06f;

        [Knob("How easily people join a cult, compared to usual.", 0, 4)]
        public float Conversion { get; set; } = 1f;

        [Knob("The chance that a divided village breaks apart when it comes to it.", 0, 1)]
        public float SchismChance { get; set; } = 0.35f;

        [Knob("How much faith is lost in a day without prayers or signs. It goes up to 1.", 0, 0.1f)]
        public float FadingFaith { get; set; } = 0.0025f;
    }

    /// <summary>How villages get along.</summary>
    public sealed class DiplomacyTuning
    {
        [Knob("How many steps apart two villages can be and still deal with each other.", 10, 200)]
        public int Reach { get; set; } = 45;

        [Knob("How soon villages quarrel over land and gods, compared to usual.", 0, 5)]
        public float Quarrelsomeness { get; set; } = 1f;

        [Knob("Which part of a village's grudges is forgotten in a day.", 0, 0.2f)]
        public float GrudgeFading { get; set; } = 0.004f;

        [Knob("The chance that a leader who wants an alliance offers one, each time they think about it.", 0, 1)]
        public float AllianceHaste { get; set; } = 0.12f;

        [Knob("The chance that a leader who wants tribute demands it, each time they think about it.", 0, 1)]
        public float TributeHaste { get; set; } = 0.02f;

        [Knob("How many years of truce follow a war.", 0, 50)]
        public float TruceYears { get; set; } = 2f;
    }

    /// <summary>Wars and warbands.</summary>
    public sealed class WarTuning
    {
        [Knob("The chance that a leader who wants a war declares it, each time they think about it.", 0, 1)]
        public float Haste { get; set; } = 0.2f;

        [Knob("The chance that a leader who wants to betray an ally does it, each time they think about it.", 0, 1)]
        public float Treachery { get; set; } = 0.06f;

        [Knob("The chance per day that the side that started a war sends out a warband.", 0, 1)]
        public float AttackerMuster { get; set; } = 0.4f;

        [Knob("The chance per day that the other side does.", 0, 1)]
        public float DefenderMuster { get; set; } = 0.2f;

        [Knob("The fewest fighters who will march.", 1, 20)]
        public int SmallestBand { get; set; } = 4;

        [Knob("The most fighters who march together.", 2, 60)]
        public int LargestBand { get; set; } = 12;

        [Knob("A warband gives up when less than this part of it still stands.", 0, 1)]
        public float BreakingPoint { get; set; } = 0.5f;

        [Knob("How many meals each raider takes from a village that loses.", 0, 50)]
        public float Loot { get; set; } = 4f;
    }

    /// <summary>Work and caravans.</summary>
    public sealed class TradeTuning
    {
        [Knob("How much people bring home from a day's work, compared to usual.", 0.1f, 5)]
        public float WorkYield { get; set; } = 1f;

        [Knob("The chance per day that a village with something to trade sends a caravan.", 0, 1)]
        public float CaravanChance { get; set; } = 0.35f;

        [Knob("The chance per day that a village thinks of a hungry neighbour.", 0, 1)]
        public float ReliefChance { get; set; } = 0.25f;

        [Knob("The most people in one caravan.", 2, 30)]
        public int LargestCaravan { get; set; } = 7;

        [Knob("How much one of them can carry.", 1, 100)]
        public float PackSize { get; set; } = 9f;

        [Knob("What a journey must bring in before anyone bothers.", 0, 100)]
        public float LeastGain { get; set; } = 4f;
    }

    /// <summary>Robbers.</summary>
    public sealed class BanditTuning
    {
        [Knob("The chance per day that robbers gather on a road. Busy roads multiply it.", 0, 1)]
        public float GangChance { get; set; } = 0.03f;

        [Knob("The fewest robbers in a new gang.", 1, 20)]
        public int SmallestGang { get; set; } = 3;

        [Knob("The most robbers in a new gang.", 1, 30)]
        public int LargestGang { get; set; } = 6;

        [Knob("How many steps from their hideout they attack.", 1, 30)]
        public int AmbushRange { get; set; } = 7;
    }

    /// <summary>Treasures with a name.</summary>
    public sealed class ArtifactTuning
    {
        [Knob("How many there can be before new ones become rare.", 0, 200)]
        public int Most { get; set; } = 24;

        [Knob("The chance per day that a large village makes one. Dwarves have twice the chance.", 0, 1)]
        public float MasterworkChance { get; set; } = 0.003f;

        [Knob("How often people try to steal one, compared to usual.", 0, 10)]
        public float Temptation { get; set; } = 1f;

        [Knob("How often heroes set out to find a lost one, compared to usual.", 0, 10)]
        public float Questing { get; set; } = 1f;
    }

    /// <summary>Magic in treasures.</summary>
    public sealed class EnchantmentTuning
    {
        [Knob("The chance that a new treasure is magical.", 0, 1)]
        public float Chance { get; set; } = 0.3f;

        [Knob("How much each point of quality, 1 to 3, adds to that.", 0, 1)]
        public float ChancePerQuality { get; set; } = 0.1f;

        [Knob("How far a day with a maddening treasure drives its bearer. At 1 they are lost.", 0, 1)]
        public float Madness { get; set; } = 0.02f;

        [Knob("The chance per day that someone it has driven mad does something terrible.", 0, 1)]
        public float MadActChance { get; set; } = 0.06f;
    }

    /// <summary>Tales about great deeds.</summary>
    public sealed class TaleTuning
    {
        [Knob("The chance per day that somebody in a village tells a tale.", 0, 1)]
        public float TellingChance { get; set; } = 0.2f;

        [Knob("The chance that a tale that is told also reaches another village. Good storytellers add to it.", 0, 1)]
        public float SpreadChance { get; set; } = 0.08f;

        [Knob("How much the number in a tale can grow beyond the truth. Each tale has its own limit up to this.", 0, 50)]
        public int MostAdded { get; set; } = 50;

        [Knob("How many villages must know a tale before it is a legend.", 1, 20)]
        public int VillagesForLegend { get; set; } = 3;

        [Knob("The chance that a newborn is named after the hero of a tale.", 0, 1)]
        public float NamesakeChance { get; set; } = 0.06f;
    }

    /// <summary>New peoples and beasts.</summary>
    public sealed class EvolutionTuning
    {
        [Knob("How strongly the land shapes the newborn, compared to usual.", 0, 10)]
        public float Speed { get; set; } = 1f;

        [Knob("How many years a village must stand before its people can become a new people.", 0, 200)]
        public int YearsToBelong { get; set; } = 7;

        [Knob("How many years pass between one new people and the next.", 0, 200)]
        public int YearsBetweenPeoples { get; set; } = 3;
    }

    /// <summary>Outbreaks.</summary>
    public sealed class PlagueTuning
    {
        [Knob("The chance per day that a plague breaks out somewhere crowded.", 0, 1)]
        public float Chance { get; set; } = 0.004f;
    }

    /// <summary>Newcomers.</summary>
    public sealed class MigrationTuning
    {
        [Knob("The chance per day that newcomers arrive when a kind is dying out.", 0, 1)]
        public float Chance { get; set; } = 0.08f;
    }

    /// <summary>Ambitions and plans.</summary>
    public sealed class AmbitionTuning
    {
        [Knob("The chance per day that somebody in a village finds out what they want from life.", 0, 1)]
        public float Chance { get; set; } = 0.025f;

        [Knob("The largest part of a village's grown-ups with an ambition at the same time.", 0, 1)]
        public float Share { get; set; } = 0.15f;

        [Knob("The chance that somebody sets out at once when news comes in of a famine, a war or someone without a home.", 0, 1)]
        public float Answer { get; set; } = 0.6f;

        [Knob("How fast people learn, compared to usual.", 0.1f, 20)]
        public float Learning { get; set; } = 1f;

        [Knob("The most points that training can add to an ability.", 0, 10)]
        public int MostLearned { get; set; } = 4;

        [Knob("How many years someone works on an ambition before they give it up.", 1, 100)]
        public int Patience { get; set; } = 8;

        [Knob("How many of the dead a necromancer wants before they march.", 1, 30)]
        public int ArmySize { get; set; } = 6;

        [Knob("How many treasures from before the first year lie hidden in a new world.", 0, 30)]
        public int ForgottenTreasures { get; set; } = 4;
    }

    /// <summary>News that travels from village to village.</summary>
    public sealed class RumourTuning
    {
        [Knob("The chance that somebody who knows a piece of news tells it when they come to another village.", 0, 1)]
        public float Talk { get; set; } = 0.75f;

        [Knob("The chance that someone gets the name wrong when they pass on what they were told themselves.", 0, 1)]
        public float Mistakes { get; set; } = 0.02f;

        [Knob("How many years it takes before nobody minds any more.", 1, 100)]
        public float Memory { get; set; } = 12f;
    }

    /// <summary>Dragons.</summary>
    public sealed class DragonTuning
    {
        [Knob("The chance per year that a sleeping dragon wakes up by itself.", 0, 1)]
        public float WakingChance { get; set; } = 0.02f;

        [Knob("The chance per year that somebody sets out to steal from its hoard while it sleeps, which may wake it.", 0, 1)]
        public float ThiefChance { get; set; } = 0.02f;

        [Knob("How many days there are between two raids, on average.", 2, 200)]
        public int DaysBetweenRaids { get; set; } = 12;

        [Knob("The fewest raids it takes until a dragon has had enough and goes back to sleep.", 1, 50)]
        public int FewestRaids { get; set; } = 3;

        [Knob("The most raids it takes.", 1, 50)]
        public int MostRaids { get; set; } = 6;

        [Knob("After so many years it goes back to sleep in any case.", 1, 50)]
        public float LongestTerror { get; set; } = 5f;

        [Knob("How many years it sleeps at least after that.", 0, 200)]
        public float LongSleep { get; set; } = 15f;

        [Knob("How likely a frightened leader is to pay a dragon to go elsewhere.", 0, 1)]
        public float Tribute { get; set; } = 0.35f;

        [Knob("For how many years a dragon leaves a village alone that has paid it.", 0, 50)]
        public float YearsOfPeace { get; set; } = 2f;
    }

    /// <summary>Stories in families.</summary>
    public sealed class FamilyStoryTuning
    {
        [Knob("The chance per day that something happens in the families of a village.", 0, 1)]
        public float Chance { get; set; } = 0.12f;
    }

    /// <summary>Stories about war.</summary>
    public sealed class WarStoryTuning
    {
        [Knob("The chance per day that an old or present war shows in a village.", 0, 1)]
        public float Chance { get; set; } = 0.12f;

        [Knob("The chance per day that something happens to a warband on the road.", 0, 1)]
        public float RoadChance { get; set; } = 0.25f;
    }

    /// <summary>Stories in village life.</summary>
    public sealed class VillageStoryTuning
    {
        [Knob("The chance per day that something happens in the life of a village.", 0, 1)]
        public float Chance { get; set; } = 0.15f;
    }

    /// <summary>How all stories are told.</summary>
    public sealed class TellingTuning
    {
        [Knob("The chance that a line has its extra detail.", 0, 1)]
        public float ExtraDetail { get; set; } = 0.35f;

        [Knob("How often something happens in a world before it slowly stops being news.", 1, 1000)]
        public float StaysNews { get; set; } = 3f;
    }
}
