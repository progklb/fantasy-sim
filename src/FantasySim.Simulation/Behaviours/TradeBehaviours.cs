using System;
using FantasySim.Economy;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Trade;
using FantasySim.Stats;
using FantasySim.World.Flora;
using FantasySim.World.Structures;
using Groundwork.Foundation;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Work for the village: fish, fell, mine, forge, pick herbs or trap, and carry the result to the common store.</summary>
    public sealed class LabourBehaviour : CreatureBehaviour
    {
        private const float FullLoad = 5f;
        private const int LongestShift = 14;
        private Job? _job;
        private GridPoint? _site;
        private int _hours;
        public override string Name => "Labour";

        public LabourBehaviour()
        {
            Consider("industry", c => 0.35f + c.Self.Personality.Industry * 0.65f, ResponseCurve.Linear);
            Consider("worth", c => c.Self.Burden != null ? 0.9f : BestWorth(c), ResponseCurve.Linear);
            Weight = 0.62f;
        }

        private static float BestWorth(CreatureContext c)
        {
            var jobs = c.Sim.Trade.Of(c.Self.SettlementId)?.Jobs;
            return jobs == null || jobs.Count == 0 ? 0f : MathUtil.Clamp01(0.3f + jobs[0].Worth / 4f);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!self.Species.IsSapient || !c.IsAdult || self.Pregnancy != null || c.Satisfaction(StandardNeeds.Hunger) < 0.4f) return false;
            // The sick and the hurt stay in bed, or go and pray.
            if (self.Status.Has(StatusKind.Diseased) || self.HealthFraction < 0.5f) return false;
            var village = c.Sim.Settlements.Get(self.SettlementId);
            if (village == null || village.Center.StepsTo(self.Position) > TradeSystem.WorkRange + 6) return false;
            return self.Burden != null || c.Sim.Trade.Of(village.Id)?.Jobs.Count > 0;
        }

        protected override void Begin(CreatureContext c)
        {
            _hours = 0;
            _site = null;
            _job = c.Self.Burden != null ? null : c.Sim.Trade.ChooseJob(c.Self);
            if (_job != null && _job.Info.Kind != Livelihood.Smithing) _site = c.Sim.Trade.ChooseSite(_job);
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            var village = c.Sim.Settlements.Get(self.SettlementId);
            if (village == null) return ActionStatus.Failed;
            bool laden = self.Burden != null && (_job == null || self.Burden.Value.Amount >= FullLoad || _hours >= LongestShift);
            if (laden) return Deliver(c, village);
            if (_job == null) return ActionStatus.Failed;
            return _job.Info.Kind == Livelihood.Smithing ? Forge(c, village) : Gather(c);
        }

        private ActionStatus Deliver(CreatureContext c, Social.Settlement village)
        {
            var load = c.Self.Burden!.Value;
            c.SetActivity($"carrying {load.Good.Name} to the store");
            var r = c.MoveTowards(c.Sim.Trade.StoreOf(village), 1);
            if (r != MoveResult.Arrived) return Moving(r);
            c.Sim.Trade.Deposit(village, load.Good, load.Amount);
            c.Self.Burden = null;
            return ActionStatus.Succeeded;
        }

        private ActionStatus Gather(CreatureContext c)
        {
            if (_site == null) return ActionStatus.Failed;
            var info = _job!.Info;
            c.SetActivity("going to work");
            // One fishes from the bank.
            var r = c.MoveTowards(_site.Value, info.Kind == Livelihood.Fishing ? 1 : 0);
            if (r != MoveResult.Arrived) return Moving(r);
            c.SetActivity(info.Activity);
            _hours++;
            var tile = c.Map[_site.Value];
            float rich = c.Sim.Trade.Richness(info.Kind, tile);
            float amount = info.Yield * rich * Effort(c, info) * c.Sim.Config.Tuning.Trade.WorkYield;
            switch (info.Kind)
            {
                case Livelihood.Fishing: amount = tile.HarvestFish(amount); break;
                case Livelihood.Woodcutting: amount = tile.HarvestTimber(amount); break;
                case Livelihood.Mining:
                    amount = tile.HarvestOre(amount);
                    if (amount > 0f && tile.Ore <= 0f) c.Sim.Trade.OnTileMinedOut(c.Self, tile.Position);
                    break;
            }
            c.Sim.Land.Use(c.Self, info.Use, _site.Value);
            Take(c, info.Product, amount);
            // Worked out: carry home what there is.
            if (rich < 0.1f) _hours = LongestShift;
            return c.Self.Burden == null && _hours >= LongestShift ? ActionStatus.Failed : ActionStatus.Running;
        }

        private ActionStatus Forge(CreatureContext c, Social.Settlement village)
        {
            var smithy = c.World.Structures.Nearest(village.Center, Social.SettlementSystem.Radius, s => s.Kind == StructureKind.Smithy && s.IsComplete && s.SettlementId == village.Id);
            c.SetActivity("going to the forge");
            var r = c.MoveTowards(smithy?.Position ?? village.Center, 1);
            if (r != MoveResult.Arrived) return Moving(r);
            var market = c.Sim.Trade.Of(village.Id)!.Market;
            // Without a proper smithy, half the heat is lost to the wind.
            float amount = _job!.Info.Yield * Effort(c, _job.Info) * (smithy == null ? 0.5f : 1f) * c.Sim.Config.Tuning.Trade.WorkYield;
            amount = Math.Min(amount, Math.Min(market.Stock(StandardGoods.Ore) / TradeSystem.OrePerTool, market.Stock(StandardGoods.Timber) / TradeSystem.TimberPerTool));
            if (amount < 0.02f) { _hours = LongestShift; return c.Self.Burden == null ? ActionStatus.Failed : ActionStatus.Running; }
            market.Take(StandardGoods.Ore, amount * TradeSystem.OrePerTool);
            market.Take(StandardGoods.Timber, amount * TradeSystem.TimberPerTool);
            c.SetActivity(_job.Info.Activity);
            _hours++;
            c.Self.Skills.Practice(Skill.Building, 0.5f, c.Self.Abilities);
            Take(c, StandardGoods.Tools, amount);
            return ActionStatus.Running;
        }

        private static float Effort(CreatureContext c, LivelihoodInfo info)
        {
            var village = c.Sim.Trade.Of(c.Self.SettlementId);
            float skill = 1f + 0.08f * c.Self.Abilities.Modifier(info.Ability);
            return Math.Max(0.4f, skill) * (village == null ? 1f : TradeSystem.Craft(village, c.Self.Species, info) * (info.Kind == Livelihood.Smithing ? 1f : village.ToolBonus));
        }

        private static void Take(CreatureContext c, Good good, float amount)
        {
            if (amount <= 0f) return;
            var self = c.Self;
            self.Burden = new Lot(good, amount + (self.Burden is Lot b && b.Good == good ? b.Amount : 0f), good.BaseValue);
            c.Sim.Trade.Of(self.SettlementId)?.Market.Practise(good, amount * good.BaseValue, 0.0015f);
        }
    }

    /// <summary>Travel with a caravan: gather at home, keep together on the road, barter, and come home.</summary>
    public sealed class CaravanBehaviour : CreatureBehaviour
    {
        private Caravan? _caravan;
        public override string Name => "Caravan";

        public CaravanBehaviour() { Consider("duty", c => 0.72f, ResponseCurve.Linear); }

        protected override bool IsAvailable(CreatureContext c)
        {
            _caravan = c.Sim.Caravans.CaravanOf(c.Self);
            return _caravan != null && !_caravan.UnderAttack;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var x = c.Sim.Caravans.CaravanOf(c.Self);
            var home = x == null ? null : c.Sim.Settlements.Get(x.HomeId);
            if (x == null || home == null) return ActionStatus.Succeeded;
            var host = c.Sim.Settlements.Get(x.HostId);
            if (x.Phase == CaravanPhase.Loading) { c.SetActivity("loading the caravan"); return Go(c, home.Center, 3); }
            if (x.Phase == CaravanPhase.Bartering && host != null) { c.SetActivity("bartering in " + host.Name); return Go(c, host.Center, 3); }

            var goal = x.Phase == CaravanPhase.Homebound || host == null ? home : host;
            c.SetActivity(goal == home ? "travelling home with a caravan" : "taking goods to " + goal.Name);
            var master = c.Sim.Creatures.Get(x.MasterId);
            if (master == null || master == c.Self)
            {
                foreach (var id in x.Members)
                    if (c.Sim.Creatures.Get(id) is Creature m && m.Position.StepsTo(c.Self.Position) > 6 && TicksRunning % 12 < 6) { c.SetActivity("waiting for the caravan"); return ActionStatus.Running; }
                return Go(c, goal.Center, 3);
            }
            if (master.Position.StepsTo(c.Self.Position) > 2) return Go(c, master.Position, 1);
            // The others keep to the master's pace.
            return c.Self.Position.StepsTo(goal.Center) < master.Position.StepsTo(goal.Center) ? ActionStatus.Running : Go(c, goal.Center, 3);
        }

        private static ActionStatus Go(CreatureContext c, GridPoint to, int near)
            => c.MoveTowards(to, near, byRoad: true) == MoveResult.Blocked ? ActionStatus.Failed : ActionStatus.Running;
    }

    /// <summary>Wait in hiding beside a trade route.</summary>
    public sealed class BanditBehaviour : CreatureBehaviour
    {
        private Gang? _gang;
        public override string Name => "LieInWait";

        public BanditBehaviour()
        {
            Consider("patience", c => c.Self.Position.StepsTo(_gang!.Hideout) > 5 ? 0.6f : 0.4f, ResponseCurve.Linear);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            _gang = c.Sim.Bandits.GangOf(c.Self);
            return _gang != null && _gang.FightingCaravanId == 0;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var gang = c.Sim.Bandits.GangOf(c.Self);
            if (gang == null) return ActionStatus.Succeeded;
            c.SetActivity("lying in wait beside " + (gang.Route.Name ?? "the road"));
            return c.MoveTowards(gang.Hideout, 3) == MoveResult.Blocked ? ActionStatus.Failed : ActionStatus.Running;
        }
    }
}
