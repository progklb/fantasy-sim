using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Base class for all creature behaviours. One instance per creature, so behaviours may keep state.</summary>
    public abstract class CreatureBehaviour : UtilityAction<CreatureContext>
    {
        protected int TicksRunning;
        private long _failedAt = long.MinValue / 2;

        /// <summary>Ticks after a failure during which this behaviour is heavily discounted.</summary>
        protected virtual int FailureCooldown => 8;

        public override void OnEnter(CreatureContext ctx)
        {
            TicksRunning = 0;
            Begin(ctx);
        }

        public override ActionStatus Execute(CreatureContext ctx)
        {
            TicksRunning++;
            var status = Run(ctx);
            if (status == ActionStatus.Failed) _failedAt = ctx.Now;
            return status;
        }

        protected override float Modifier(CreatureContext ctx) => ctx.Now - _failedAt < FailureCooldown ? 0.2f : 1f;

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
