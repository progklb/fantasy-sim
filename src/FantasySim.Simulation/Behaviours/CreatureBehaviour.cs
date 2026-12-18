using FantasySim.AI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Base class for all creature behaviours. One instance per creature, so behaviours may keep state.</summary>
    public abstract class CreatureBehaviour : UtilityAction<CreatureContext>
    {
        protected int TicksRunning;

        public override void OnEnter(CreatureContext ctx)
        {
            TicksRunning = 0;
            Begin(ctx);
        }

        public override ActionStatus Execute(CreatureContext ctx)
        {
            TicksRunning++;
            return Run(ctx);
        }

        public override void OnExit(CreatureContext ctx)
        {
            ctx.Self.TargetId = Core.EntityId.None;
            End(ctx);
        }

        protected virtual void Begin(CreatureContext ctx) { }
        protected abstract ActionStatus Run(CreatureContext ctx);
        protected virtual void End(CreatureContext ctx) { }

        protected static ActionStatus Moving(MoveResult r)
            => r == MoveResult.Blocked ? ActionStatus.Failed : ActionStatus.Running;
    }
}
