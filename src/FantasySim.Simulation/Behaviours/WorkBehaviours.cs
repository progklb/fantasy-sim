using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Economy;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using FantasySim.World.Flora;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Dice;
using Groundwork.Foundation;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Decides what (if anything) a sapient wants to build next.</summary>
    internal static class BuildPlanner
    {
        public static StructureKind? WantedProject(CreatureContext c)
        {
            var self = c.Self;
            if (!self.Species.IsSapient || !c.IsAdult || self.GangId != 0) return null;
            var home = c.Home;
            if (home == null)
            {
                // Partners share a home.
                var partner = c.Sim.Creatures.Get(self.PartnerId);
                if (partner != null && !partner.HomeId.IsNone) { self.HomeId = partner.HomeId; return null; }
                if (c.Sim.Settlements.ClaimVacantHome(self) != null) return null;
                // Travellers on their way to join a village build only once they get there.
                var destination = c.Sim.Settlements.Get(self.SettlementId);
                if (destination != null && destination.Center.StepsTo(self.Position) > SettlementSystem.Radius) return null;
                return StructureKind.Hut;
            }
            // Couples living under someone else's roof want their own.
            if (!self.PartnerId.IsNone && home.OwnerId != self.Id && home.OwnerId != self.PartnerId && self.Sex == Sex.Male
                && c.Sim.Creatures.Get(home.OwnerId) != null)
            {
                if (c.Sim.Settlements.ClaimVacantHome(self) != null) return null;
                return StructureKind.Hut;
            }
            var settlement = c.Sim.Settlements.Get(self.SettlementId);
            if (settlement != null)
            {
                if (settlement.Population >= 12 && !IsPlanned(c, settlement, StructureKind.Longhouse) && self.Personality.Industry > 0.5f)
                    return StructureKind.Longhouse;
                if (c.Sim.Religion.IsOn && (self.Calling == Calling.Cleric || self.Calling == Calling.Druid || self.Belief.Worship > 0.35f) && self.Belief.Devotion > 0f && !settlement.Has(c.World, StructureKind.Shrine))
                    return StructureKind.Shrine;
                if (settlement.Population >= 4 && !settlement.Has(c.World, StructureKind.Well)
                    && c.Map.FindNearest(settlement.Center, 4, t => TerrainInfo.IsDrinkable(t.Terrain)) == null)
                    return StructureKind.Well;
                var economy = c.Sim.Trade.Of(settlement.Id);
                if (economy != null && settlement.Population >= 8 && self.Personality.Industry > 0.5f)
                {
                    if (economy.Market.Mastery(StandardGoods.Tools) + economy.Market.Stock(StandardGoods.Ore) * 0.05f > 0.2f && !IsPlanned(c, settlement, StructureKind.Smithy))
                        return StructureKind.Smithy;
                    if (economy.CaravansHome > 0 && !IsPlanned(c, settlement, StructureKind.Market)) return StructureKind.Market;
                }
            }
            if (self.Calling == Calling.Wizard && self.Level >= 3 &&
                !c.World.Structures.All.Any(s => s.Kind == StructureKind.WizardTower && s.OwnerId == self.Id))
                return StructureKind.WizardTower;
            if (c.Clock.Season == Season.Winter) return null;
            // Hungry villages break new ground; well-fed ones leave farming to the industrious.
            bool scarce = settlement != null && settlement.StoredFood < settlement.Population * 2f;
            if (self.Personality.Industry > (scarce ? 0.35f : 0.55f) &&
                c.World.Structures.Near(home.Position, 3).Count(s => s.Kind == StructureKind.Farm) < (scarce ? 4 : 2))
                return StructureKind.Farm;
            return null;
        }

        /// <summary>True if the village has one, finished or not.</summary>
        private static bool IsPlanned(CreatureContext c, Settlement s, StructureKind kind)
            => s.Has(c.World, kind) || c.World.Structures.Near(s.Center, SettlementSystem.Radius).Any(x => x.Kind == kind);

        public static GridPoint? ChooseSite(CreatureContext c, StructureKind kind)
        {
            var self = c.Self;
            var map = c.Map;
            var structures = c.World.Structures;
            GridPoint anchor = self.Position;
            int radius = 6;
            var settlement = c.Sim.Settlements.Get(self.SettlementId) ?? c.Sim.Settlements.NearestOfSpecies(self.Position, self.Species, 30);

            switch (kind)
            {
                case StructureKind.Farm:
                    anchor = c.Home?.Position ?? anchor; radius = 3;
                    return map.FindNearest(anchor, radius, t => structures.CanBuildAt(t.Position) && t.Terrain == Terrain.Grassland
                        && t.Position.StepsTo(anchor) >= 1 && (t.Plant == null || t.Plant.Kind == PlantKind.Grass))?.Position;
                case StructureKind.WizardTower:
                    return map.FindNearest(anchor, 12, t => structures.CanBuildAt(t.Position) && t.LeyEnergy > 0.1f)?.Position
                        ?? map.FindNearest(anchor, 4, t => structures.CanBuildAt(t.Position))?.Position;
                case StructureKind.Longhouse:
                case StructureKind.Shrine:
                case StructureKind.Well:
                case StructureKind.Smithy:
                case StructureKind.Market:
                    if (settlement != null) anchor = settlement.Center;
                    radius = 4;
                    break;
                case StructureKind.Hut:
                    if (settlement != null && settlement.Center.StepsTo(self.Position) < 30) { anchor = settlement.Center; radius = SettlementSystem.Radius - 1; }
                    break;
            }

            Tile? best = null; float bestScore = float.MinValue;
            foreach (var t in map.TilesInRadius(anchor, radius))
            {
                if (!structures.CanBuildAt(t.Position) || t.Terrain == Terrain.Swamp) continue;
                if (structures.Near(t.Position, 1).Any(x => x.Kind != StructureKind.Campfire)) continue; // breathing room
                float s = -t.Position.DistanceTo(anchor) * 0.5f;
                var water = map.FindNearest(t.Position, 6, w => TerrainInfo.IsDrinkable(w.Terrain));
                if (water != null) s += 4f - t.Position.StepsTo(water.Position) * 0.5f; else s -= 3f;
                s += t.Fertility * 2f;
                if (t.Terrain == Terrain.Hills && self.Species.Is("dwarf")) s += 2f;
                if (t.Terrain == Terrain.Forest && self.Species.Is("elf")) s += 2f;
                if (s > bestScore) { bestScore = s; best = t; }
            }
            return best?.Position;
        }
    }

    /// <summary>Chop timber for building and fires.</summary>
    public sealed class GatherWoodBehaviour : CreatureBehaviour
    {
        private GridPoint? _tree;
        public override string Name => "GatherWood";

        public GatherWoodBehaviour()
        {
            Consider("industry", c => 0.3f + c.Self.Personality.Industry * 0.7f, ResponseCurve.Linear);
            Consider("need", c => WoodNeed(c), ResponseCurve.Linear);
            Weight = 0.55f;
        }

        internal static float WoodTarget(CreatureContext c)
        {
            var project = BuildPlanner.WantedProject(c);
            if (project != null) return Math.Min(c.Self.Inventory.Capacity, StructureSpec.Of(project.Value).WoodCost);
            return c.Clock.Season == Season.Autumn || c.Clock.Season == Season.Winter ? 3f : 0f;
        }

        private static float WoodNeed(CreatureContext c)
        {
            float target = WoodTarget(c);
            if (target <= 0f || c.Self.Inventory.Wood >= target) return 0f;
            // A roof over one's head is a priority; other projects can wait.
            bool homeless = c.Home == null;
            return homeless ? 0.9f : MathUtil.Clamp01(1f - c.Self.Inventory.Wood / target);
        }

        protected override bool IsAvailable(CreatureContext c)
            => c.Self.Species.IsSapient && c.IsAdult && c.Self.Inventory.FreeSpace > 0.5f;

        protected override void Begin(CreatureContext c) => _tree = null;

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            // There may be a stack of it in the village already.
            var village = c.Sim.Settlements.Get(self.SettlementId);
            if (village != null && _tree == null && c.Sim.Trade.Of(village.Id)?.Market.Stock(StandardGoods.Timber) >= 2f && village.Center.StepsTo(self.Position) <= 15)
            {
                c.SetActivity("fetching timber from the store");
                var s = c.MoveTowards(c.Sim.Trade.StoreOf(village), 1);
                if (s != MoveResult.Arrived) return Moving(s);
                self.Inventory.AddWood(c.Sim.Trade.Withdraw(village, StandardGoods.Timber, Math.Min(self.Inventory.FreeSpace, Math.Max(0f, WoodTarget(c) - self.Inventory.Wood))));
                if (self.Inventory.Wood >= WoodTarget(c) || self.Inventory.FreeSpace < 0.5f) return ActionStatus.Succeeded;
            }
            if (_tree == null || c.Map[_tree.Value].Timber < 1f)
            {
                _tree = c.Locate(MemoryKind.Timber, t => t.Timber >= 1f && !t.IsBurning, c.Senses.Radius + 6);
                if (_tree == null) return ActionStatus.Failed;
            }
            c.SetActivity("chopping wood");
            var r = c.MoveTowards(_tree.Value);
            if (r != MoveResult.Arrived) return Moving(r);
            c.Sim.Land.Use(self, Trade.LandUse.Timber, _tree.Value);
            float amount = (1f + Math.Max(0, self.Abilities.Modifier(Ability.Strength)) * 0.25f) * c.Sim.Trade.ToolBonus(self);
            self.Inventory.AddWood(c.Map[_tree.Value].HarvestTimber(amount));
            self.Needs[StandardNeeds.Rest].Satisfy(-0.01f);
            return self.Inventory.Wood >= WoodTarget(c) || self.Inventory.FreeSpace < 0.5f ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }

    /// <summary>Build huts, farms, shrines, towers and longhouses, or help finish a neighbour's.</summary>
    public sealed class BuildBehaviour : CreatureBehaviour
    {
        private Structure? _site;
        private StructureKind? _project;
        public override string Name => "Build";

        public BuildBehaviour()
        {
            Consider("industry", c => 0.35f + c.Self.Personality.Industry * 0.65f, ResponseCurve.Linear);
            Consider("wellbeing", c => c.Self.Needs.Wellbeing, ResponseCurve.Quadratic);
            Weight = 0.75f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!self.Species.IsSapient || !c.IsAdult) return false;
            _site = c.World.Structures.Nearest(self.Position, 12, s => !s.IsComplete &&
                (s.OwnerId == self.Id || s.OwnerId == self.PartnerId || (s.SettlementId != 0 && s.SettlementId == self.SettlementId)));
            if (_site != null) { _project = _site.Kind; return true; }
            _project = BuildPlanner.WantedProject(c);
            if (_project == null) return false;
            return self.Inventory.Wood + SharedTimber(c, _project.Value) >= StructureSpec.Of(_project.Value).WoodCost;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_site == null)
            {
                if (_project == null) return ActionStatus.Failed;
                var spec = StructureSpec.Of(_project.Value);
                if (self.Inventory.Wood + SharedTimber(c, _project.Value) < spec.WoodCost) return ActionStatus.Failed;
                var pos = BuildPlanner.ChooseSite(c, _project.Value);
                if (pos == null) return ActionStatus.Failed;
                var r0 = c.MoveTowards(pos.Value);
                if (r0 != MoveResult.Arrived) return Moving(r0);
                if (!c.World.Structures.CanBuildAt(pos.Value)) return ActionStatus.Failed;
                float missing = spec.WoodCost - self.Inventory.TakeWood(spec.WoodCost);
                if (missing > 0f) c.Sim.Trade.Withdraw(c.Sim.Settlements.Get(self.SettlementId)!, StandardGoods.Timber, missing);
                _site = c.World.Structures.Add(new Structure(c.Sim.Ids.Next(), _project.Value, pos.Value, self.Id, c.Now));
                if (_project == StructureKind.Hut && c.Home == null) self.HomeId = _site.Id;
            }

            c.SetActivity("building a " + _site.Spec.Name);
            var r = c.MoveTowards(_site.Position, 1);
            if (r != MoveResult.Arrived) return Moving(r);

            float work = 1f + self.Skills.Rank(Skill.Building) * 0.2f + Math.Max(0, self.Abilities.Modifier(Ability.Intelligence)) * 0.1f
                       + Math.Max(0, self.Abilities.Modifier(Ability.Strength)) * 0.1f;
            _site.AddWork(work * c.Sim.Trade.ToolBonus(self));
            self.Skills.Practice(Skill.Building, 1f, self.Abilities);
            if (!_site.IsComplete) return TicksRunning > 10 ? ActionStatus.Succeeded : ActionStatus.Running;

            OnCompleted(c, _site);
            return ActionStatus.Succeeded;
        }

        /// <summary>Timber from the common store may go into buildings the whole village will use.</summary>
        private static float SharedTimber(CreatureContext c, StructureKind kind)
        {
            if (kind == StructureKind.Hut || kind == StructureKind.Farm || kind == StructureKind.WizardTower) return 0f;
            return c.Sim.Settlements.Get(c.Self.SettlementId) == null ? 0f : c.Sim.Trade.Of(c.Self.SettlementId)?.Market.Stock(StandardGoods.Timber) ?? 0f;
        }

        private static void OnCompleted(CreatureContext c, Structure s)
        {
            var self = c.Self;
            self.GainExperience(s.Spec.WorkRequired * 0.5f);
            if (s.Kind == StructureKind.Farm)
            {
                var tile = c.Map[s.Position];
                tile.SetPlant(new PlantPatch(PlantSpec.Of(PlantKind.Crops), 2f));
            }
            if (s.Kind == StructureKind.Hut)
            {
                var owner = c.Sim.Creatures.Get(s.OwnerId);
                if (owner != null)
                {
                    owner.HomeId = s.Id;
                    var partner = c.Sim.Creatures.Get(owner.PartnerId);
                    if (partner != null) partner.HomeId = s.Id;
                }
            }
            c.Sim.Events.Publish(new StructureBuiltEvent(c.Now, s, self));
            c.Sim.Settlements.OnStructureBuilt(s, self);
        }
    }

    /// <summary>Carry surplus food home to the larder.</summary>
    public sealed class StoreFoodBehaviour : CreatureBehaviour
    {
        public override string Name => "StoreFood";

        public StoreFoodBehaviour()
        {
            Consider("load", c => MathUtil.Clamp01(c.Self.Inventory.Food / 4f), ResponseCurve.Linear);
            Consider("industry", c => 0.4f + c.Self.Personality.Industry * 0.6f, ResponseCurve.Linear);
            Weight = 0.6f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var home = c.Home;
            return home != null && home.IsComplete && home.Spec.FoodCapacity > home.StoredFood + 0.5f
                   && c.Self.Inventory.Food >= 2.5f && c.Satisfaction(StandardNeeds.Hunger) > 0.5f;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var home = c.Home;
            if (home == null) return ActionStatus.Failed;
            c.SetActivity("storing food");
            var r = c.MoveTowards(home.Position);
            if (r != MoveResult.Arrived) return Moving(r);
            float keep = 1f;
            float give = Math.Max(0f, c.Self.Inventory.Food - keep);
            float stored = home.DepositFood(c.Self.Inventory.TakeFood(give));
            c.Self.Inventory.AddFood(give - stored);
            return ActionStatus.Succeeded;
        }
    }

    /// <summary>Hungry, selfish (or roguish) sapients raid other households' larders. Witnesses remember.</summary>
    public sealed class StealBehaviour : CreatureBehaviour
    {
        private Structure? _target;
        public override string Name => "Steal";

        public StealBehaviour()
        {
            Consider("hunger", c => c.Urgency(StandardNeeds.Hunger), ResponseCurve.Quadratic);
            Consider("greed", c => (1f - c.Self.Personality.Altruism) * (c.Self.Calling == Calling.Rogue ? 1f : 0.6f), ResponseCurve.Linear);
            Weight = 0.9f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!self.Species.IsSapient || !c.IsAdult || self.Inventory.Food >= 0.5f) return false;
            if (c.Home != null && c.Home.StoredFood > 0.5f) return false;
            if (self.Personality.Altruism > 0.6f) return false;
            _target = c.World.Structures.Nearest(self.Position, 15, s => s.StoredFood >= 1f && s.OwnerId != self.Id && s.OwnerId != self.PartnerId
                && !IsFamily(c, s.OwnerId));
            return _target != null;
        }

        private static bool IsFamily(CreatureContext c, EntityId owner)
        {
            var o = c.Sim.Creatures.Get(owner);
            return o != null && Disposition.IsKin(c.Self, o);
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_target == null || _target.StoredFood < 0.5f) return ActionStatus.Failed;
            c.SetActivity("sneaking toward a larder");
            var r = c.MoveTowards(_target.Position);
            if (r != MoveResult.Arrived) return Moving(r);

            float taken = _target.WithdrawFood(3f);
            self.Inventory.AddFood(taken);
            self.Skills.Practice(Skill.Stealth, 2f, self.Abilities);

            var witnesses = new List<Creature>();
            // Anyone nearby may notice: a stealth check against their perception.
            foreach (var w in c.Senses.Nearby)
            {
                if (!w.Species.IsSapient || w.IsSleeping || w.Position.StepsTo(self.Position) > 4) continue;
                bool spotted = !Checks.Opposed(c.Rng, self.Skills.Bonus(Skill.Stealth, self.Abilities),
                    w.Abilities.Modifier(Ability.Wisdom) + w.ProficiencyBonus);
                if (!spotted) continue;
                w.Relationships.Adjust(self.Id, w.Id == _target.OwnerId ? -45f : -20f, c.Now, hurt: Hurt.Theft);
                if (w.IsInfant(c.Sim.Clock)) continue; // too young to tell anyone
                if (w.Id == _target.OwnerId) witnesses.Insert(0, w); else witnesses.Add(w);
            }
            if (witnesses.Count == 0) return ActionStatus.Succeeded;
            string others = witnesses.Count == 1 ? "" : witnesses.Count == 2 ? $" and {witnesses[1].Label}" : $" and {NumberWords.Of(witnesses.Count - 1)} others";
            c.Sim.Events.Publish(new LarderTheftEvent(c.Now, self, $"{witnesses[0].Label}{others} caught {self.Label} stealing from a larder.", c.Sim.Settlements.Get(_target.SettlementId)));
            c.Sim.Diplomacy.OnTheft(_target.SettlementId, self);
            return ActionStatus.Succeeded;
        }
    }
}
