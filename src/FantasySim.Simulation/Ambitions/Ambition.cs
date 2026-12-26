using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Stats;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Ambitions
{
    /// <summary>What someone wants from life, enough to work on it for years.</summary>
    public enum AmbitionKind
    {
        /// <summary>To lead their village.</summary>
        Lead,
        /// <summary>To be the greatest wizard alive.</summary>
        GreatWizard,
        /// <summary>To raise an army of the dead and lead it against a village.</summary>
        ArmyOfTheDead,
        /// <summary>To slay whatever killed someone: a beast, or whoever commands the dead.</summary>
        Slay,
        /// <summary>To find a treasure that nobody has seen for years.</summary>
        FindTreasure,
    }

    /// <summary>Why someone wants it. Every one of these is so in the simulation.</summary>
    public enum AmbitionCause
    {
        /// <summary>It is in their nature.</summary>
        Nature,
        /// <summary>They can't stand About, who has what they want.</summary>
        Dislike,
        /// <summary>About, their parent, had it before them.</summary>
        Inheritance,
        /// <summary>They had it once, and lost it to About.</summary>
        Lost,
        /// <summary>About is better at it than they are.</summary>
        Envy,
        /// <summary>About, who was family, was killed.</summary>
        Bereaved,
        /// <summary>About, a neighbour, was killed.</summary>
        Neighbour,
        /// <summary>They have done this before, and there is more to do.</summary>
        Calling,
        /// <summary>They have become so powerful that nobody can stop them.</summary>
        Power,
        /// <summary>Their village is at war.</summary>
        War,
        /// <summary>Their village would not have them as its leader.</summary>
        Rejected,
        /// <summary>They were sent away from the village when About led it.</summary>
        Banished,
        /// <summary>About, who belongs to the village, did them harm.</summary>
        Wronged,
        /// <summary>Their own village lost a war against it.</summary>
        Defeat,
        /// <summary>Their own village has not forgiven it for something.</summary>
        Grievance,
    }

    public enum AmbitionState { Pursued, Achieved, GivenUp, Overtaken, Died }

    /// <summary>What can be a step in a plan.</summary>
    public enum PlanStepKind
    {
        /// <summary>Train an ability alone.</summary>
        Study,
        /// <summary>Be taught an ability by someone who is better at it.</summary>
        Learn,
        /// <summary>Work for a maker until they have earned a treasure that lends an ability.</summary>
        Order,
        /// <summary>Talk a neighbour into taking their side.</summary>
        WinOver,
        /// <summary>Ask the village to choose between them and its leader.</summary>
        Challenge,
        /// <summary>Settle it by force.</summary>
        Duel,
        /// <summary>Learn what no wizard should know.</summary>
        ForbiddenArts,
        /// <summary>Leave everyone behind and live where nobody comes.</summary>
        Withdraw,
        /// <summary>Go to a grave at night, and bind whoever lies in it.</summary>
        BindDead,
        /// <summary>Go to a village, call everyone they have bound, and lead them against it.</summary>
        March,
        /// <summary>Ask someone brave to come along on a hunt.</summary>
        Rally,
        /// <summary>Track something down and fight it.</summary>
        Hunt,
        /// <summary>Ask someone old or learned what they know about a lost treasure.</summary>
        AskAround,
        /// <summary>Go where the treasure should be.</summary>
        Search,
    }

    public enum PlanStepState { Doing, Done, Failed }

    /// <summary>One thing to do on the way to an ambition.</summary>
    public sealed class PlanStep
    {
        public PlanStepKind Kind { get; }
        public long Since { get; }
        /// <summary>If it is not done by then, it has failed.</summary>
        public long Until { get; internal set; }
        /// <summary>The person or beast it is about, if any: a teacher, a maker, a neighbour, a rival or the prey.</summary>
        public EntityId With { get; internal set; }
        /// <summary>The ability it is meant to raise, if any.</summary>
        public Ability? Ability { get; internal set; }
        /// <summary>Where it happens, if that is a place and not a person.</summary>
        public GridPoint? Place { get; internal set; }
        /// <summary>How many hours it takes.</summary>
        public float Needed { get; internal set; } = 1f;
        public float Progress { get; internal set; }
        /// <summary>True once whoever it is with has agreed, or work on it has begun.</summary>
        public bool HasBegun { get; internal set; }
        /// <summary>When someone on a hunt last struck the prey.</summary>
        internal long LastBlow { get; set; } = long.MinValue / 2;
        /// <summary>How many hours a hunter has waited for whoever comes along.</summary>
        internal int Waited { get; set; }
        public PlanStepState State { get; internal set; }
        /// <summary>What came of it, if that needs saying: a treasure they were given, or a point they gained.</summary>
        public int Result { get; internal set; }

        internal PlanStep(PlanStepKind kind, long since, long until) { Kind = kind; Since = since; Until = until; }
    }

    /// <summary>An ambition, the plan for it, and how far that has got.</summary>
    public sealed class Ambition
    {
        private readonly List<PlanStep> _steps = new List<PlanStep>();
        private readonly List<EntityId> _supporters = new List<EntityId>();

        public AmbitionKind Kind { get; }
        public EntityId HolderId { get; }
        public long Since { get; }
        public AmbitionCause Cause { get; }
        /// <summary>Whom the cause is about, if anyone.</summary>
        public EntityId AboutId { get; }
        /// <summary>What it was about, as words to put in a sentence, if that needs saying: what a war was fought over, why someone was sent
        /// away ("they had stolen food"), or what About did ("attacked them").</summary>
        public string? Matter { get; internal set; }
        /// <summary>The village they want to lead or destroy, or 0.</summary>
        public int VillageId { get; internal set; }
        /// <summary>What they want to slay, if that is what they want.</summary>
        public EntityId PreyId { get; internal set; }
        /// <summary>The treasure they want to find, or 0.</summary>
        public int ArtifactId { get; internal set; }

        public AmbitionState State { get; internal set; }
        public long EndedTick { get; internal set; }
        /// <summary>Everything they have tried so far, the first step first. The last one may still be going on.</summary>
        public IReadOnlyList<PlanStep> Steps => _steps;
        /// <summary>What they are working on now, if anything.</summary>
        public PlanStep? Step => _steps.Count > 0 && _steps[_steps.Count - 1].State == PlanStepState.Doing ? _steps[_steps.Count - 1] : null;
        /// <summary>The neighbours who have promised to follow them, as their leader or on a hunt. A necromancer has nobody but the dead they have bound.</summary>
        public IReadOnlyList<EntityId> Supporters => _supporters;

        /// <summary>Hours of work on the plan today, and which day that was.</summary>
        internal int HoursToday { get; set; }
        internal long Today { get; set; }
        /// <summary>How many people their dead have killed.</summary>
        internal int Toll { get; set; }

        internal Ambition(AmbitionKind kind, EntityId holder, long since, AmbitionCause cause, EntityId about)
        { Kind = kind; HolderId = holder; Since = since; Cause = cause; AboutId = about; }

        internal void Begin(PlanStep step) => _steps.Add(step);
        internal void Support(EntityId who) { if (!_supporters.Contains(who)) _supporters.Add(who); }
        internal void Desert(EntityId who) => _supporters.Remove(who);

        public int Count(PlanStepKind kind, PlanStepState state) => _steps.Count(s => s.Kind == kind && s.State == state);
        internal bool Tried(PlanStepKind kind) => _steps.Any(s => s.Kind == kind);
        internal bool Tried(PlanStepKind kind, EntityId with) => _steps.Any(s => s.Kind == kind && s.With == with);
    }
}
