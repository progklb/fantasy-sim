using System;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Arcana;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Engine;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using FantasySim.World.Flora;
using FantasySim.World.Map;
using FantasySim.World.Structures;
using Groundwork.Foundation;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Eat carried food, or food stored at home.</summary>
    public sealed class EatBehaviour : CreatureBehaviour
    {
        public override string Name => "Eat";

        public EatBehaviour()
        {
            Consider("hunger", c => c.Urgency(StandardNeeds.Hunger), ResponseCurve.Linear);
            Weight = 1.15f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            if (!c.Self.Species.NeedsFood || c.Satisfaction(StandardNeeds.Hunger) > 0.75f) return false;
            if (c.Self.Inventory.Food >= 0.25f) return true;
            return FindLarder(c) != null;
        }

        /// <summary>One's own larder, or in hard times that of a neighbour with food to spare.</summary>
        private static Structure? FindLarder(CreatureContext c)
        {
            var self = c.Self;
            var home = c.Home;
            if (home != null && home.StoredFood >= 0.5f && home.Position.StepsTo(self.Position) <= 20) return home;
            if (self.SettlementId == 0 || c.Satisfaction(StandardNeeds.Hunger) > (c.IsAdult ? 0.3f : 0.5f)) return null;
            return c.World.Structures.Nearest(self.Position, 16, s => s.SettlementId == self.SettlementId && s.StoredFood >= 1f);
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (self.Inventory.Food >= 0.25f)
            {
                c.SetActivity("eating");
                float meals = self.Inventory.TakeFood(1f);
                c.Sim.Life.Feed(self, meals);
                return c.Satisfaction(StandardNeeds.Hunger) > 0.95f || self.Inventory.Food < 0.25f ? ActionStatus.Succeeded : ActionStatus.Running;
            }
            var larder = FindLarder(c);
            if (larder == null) return ActionStatus.Failed;
            bool own = larder.Id == self.HomeId;
            c.SetActivity(own ? "going home to eat" : "asking a neighbour for food");
            var r = c.MoveTowards(larder.Position);
            if (r != MoveResult.Arrived) return Moving(r);
            c.SetActivity(own ? "eating from the larder" : "eating at a neighbour's table");
            c.Sim.Life.Feed(self, larder.WithdrawFood(1f));
            if (!own) self.Relationships.Adjust(larder.OwnerId, 3f, c.Now);
            return c.Satisfaction(StandardNeeds.Hunger) > 0.95f ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }

    /// <summary>Find edible plants and eat them; sapients also gather extra to carry.</summary>
    public sealed class ForageBehaviour : CreatureBehaviour
    {
        private GridPoint? _target;
        public override string Name => "Forage";

        public ForageBehaviour()
        {
            Consider("hunger", c => c.Urgency(StandardNeeds.Hunger), ResponseCurve.Linear);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            if (!c.Self.Species.CanEatPlants || c.Satisfaction(StandardNeeds.Hunger) >= 0.8f) return false;
            if (c.IsInfant && !c.Self.Species.IsSapient && c.Sim.Creatures.Get(c.Self.MotherId) != null) return false;
            var self = c.Self;
            if (_target == null || !Edible(self, c.Map[_target.Value]))
                _target = c.Locate(MemoryKind.Food, t => Edible(self, t), c.Senses.Radius + 2);
            return _target != null;
        }

        private static bool Edible(Creature self, Tile t)
        {
            var p = t.Plant;
            if (p == null || !p.HasFood) return false;
            if (p.Spec.GrazersOnly && !self.Species.CanEatGrass) return false;
            return !t.IsBurning;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_target == null || !Edible(self, c.Map[_target.Value]))
            {
                _target = c.Locate(MemoryKind.Food, t => Edible(self, t), c.Senses.Radius + 2);
                if (_target == null) return ActionStatus.Failed;
            }
            c.SetActivity(self.Species.CanEatGrass ? "grazing" : "foraging");
            var r = c.MoveTowards(_target.Value);
            if (r == MoveResult.Blocked) { self.Memory.Forget(MemoryKind.Food, _target.Value); _target = null; return ActionStatus.Failed; }
            if (r != MoveResult.Arrived) return Moving(r);
            // Remembered food is trusted unseen, so it may be gone by the time we get there.
            if (!Edible(self, c.Map[_target.Value]))
            {
                self.Memory.Forget(MemoryKind.Food, _target.Value);
                _target = null;
                return ActionStatus.Running;
            }

            var plant = c.Map[_target.Value].Plant!;
            float skill = 1f + self.Skills.Rank(Skill.Foraging) * 0.06f;
            c.Sim.Land.Use(self, Trade.LandUse.Forage, _target.Value);
            float bite = Math.Min(2f * self.Species.SizeFactor, plant.Biomass);
            float eaten = plant.Harvest(bite);
            self.Needs[StandardNeeds.Hunger].Satisfy(eaten * plant.Spec.Nutrition * skill / self.Species.SizeFactor);
            // Grazers get most of their water from fresh greens.
            if (plant.Spec.GrazersOnly && c.World.Ecology != null) self.Needs.TryGet(StandardNeeds.Thirst)?.Satisfy(0.06f);

            if (plant.Spec.IsMagical)
            {
                self.Mana.Restore(eaten * 4f);
                self.Heal(eaten * 2f);
                if (self.Species.IsSapient) self.Inventory.AddHerbs(plant.Harvest(1f));
            }

            if (self.Species.IsSapient)
            {
                self.Skills.Practice(Skill.Foraging, 1f, self.Abilities);
                // Gather extra to carry home once hunger is handled.
                if (c.Satisfaction(StandardNeeds.Hunger) > 0.85f && self.Inventory.FreeSpace > 0.5f && plant.HasFood)
                {
                    float extra = plant.Harvest(Math.Min(2f, plant.Biomass));
                    self.Inventory.AddFood(extra * plant.Spec.Nutrition * skill / 0.5f);
                }
            }

            if (!plant.HasFood) { self.Memory.Forget(MemoryKind.Food, _target.Value); _target = null; }
            else self.Memory.Remember(MemoryKind.Food, _target.Value, c.Now);

            bool full = c.Satisfaction(StandardNeeds.Hunger) > 0.95f;
            if (full && (!self.Species.IsSapient || self.Inventory.FreeSpace < 0.5f || _target == null)) return ActionStatus.Succeeded;
            return TicksRunning > 30 ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }

    /// <summary>Sapients stockpile food for winter when they are industrious and the larder is low. Older children help.</summary>
    public sealed class GatherFoodBehaviour : CreatureBehaviour
    {
        private GridPoint? _target;
        public override string Name => "GatherFood";

        public GatherFoodBehaviour()
        {
            Consider("industry", c => c.Self.Personality.Industry, ResponseCurve.Linear);
            Consider("larder", c => LarderNeed(c), ResponseCurve.Linear);
            Weight = 0.6f;
        }

        private static float LarderNeed(CreatureContext c)
        {
            var home = c.Home;
            float stored = home == null ? 0f : home.StoredFood / Math.Max(1f, home.Spec.FoodCapacity);
            float seasonal = c.Clock.Season == Season.Autumn ? 1f : c.Clock.Season == Season.Winter ? 0.6f : 0.5f;
            float thrift = 1f + 0.5f * c.Self.Customs.Strength(Custom.Virtue(Virtues.Thrift));
            return Math.Min(1f, (1f - stored) * seasonal * thrift);
        }

        protected override bool IsAvailable(CreatureContext c)
            => c.Self.Species.IsSapient && c.Self.IsOldEnoughToHelp(c.Clock) && c.Self.Inventory.FreeSpace > 1f && c.Satisfaction(StandardNeeds.Hunger) > 0.45f;

        protected override void Begin(CreatureContext c) => _target = null;

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            Func<Tile, bool> edible = t => t.Plant != null && t.Plant.HasFood && !t.Plant.Spec.GrazersOnly && !t.IsBurning;
            if (_target == null || !edible(c.Map[_target.Value]))
            {
                _target = c.Locate(MemoryKind.Food, edible, c.Senses.Radius + 3);
                if (_target == null) return ActionStatus.Failed;
            }
            c.SetActivity("gathering food");
            var r = c.MoveTowards(_target.Value);
            if (r != MoveResult.Arrived) return Moving(r);
            if (!edible(c.Map[_target.Value]))
            {
                self.Memory.Forget(MemoryKind.Food, _target.Value);
                _target = null;
                return ActionStatus.Running;
            }
            var plant = c.Map[_target.Value].Plant!;
            float skill = (1f + self.Skills.Rank(Skill.Foraging) * 0.06f) * c.Sim.Trade.ToolBonus(self);
            c.Sim.Land.Use(self, Trade.LandUse.Forage, _target.Value);
            float taken = plant.Harvest(Math.Min(2f, plant.Biomass));
            if (plant.Spec.IsMagical) self.Inventory.AddHerbs(taken);
            else self.Inventory.AddFood(taken * plant.Spec.Nutrition * skill / 0.5f);
            self.Skills.Practice(Skill.Foraging, 1f, self.Abilities);
            if (!plant.HasFood) _target = null;
            return self.Inventory.FreeSpace < 0.5f || TicksRunning > 24 ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }

    /// <summary>Eat from a carcass.</summary>
    public sealed class ScavengeBehaviour : CreatureBehaviour
    {
        private Carcass? _target;
        public override string Name => "Scavenge";

        public ScavengeBehaviour()
        {
            Consider("hunger", c => c.Urgency(StandardNeeds.Hunger), ResponseCurve.Linear);
            Weight = 1.3f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            if (!c.Self.Species.CanEatMeat || c.Satisfaction(StandardNeeds.Hunger) > 0.8f) return false;
            _target = c.Sim.NearestCarcass(c.Self.Position, c.Senses.Radius);
            // Sapients don't eat their own kind's remains.
            if (_target != null && c.Self.Species.IsSapient && (_target.WasSapient || c.Sim.Culture.Shuns(c.Self, _target.SpeciesId))) return false;
            return _target != null;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_target == null || _target.IsGone) return ActionStatus.Failed;
            c.SetActivity("feeding on " + _target.Description);
            var r = c.MoveTowards(_target.Position);
            if (r != MoveResult.Arrived) return Moving(r);
            float meals = _target.Eat(1f * c.Self.Species.SizeFactor);
            c.Sim.Life.Feed(c.Self, meals);
            if (c.Self.Species.IsSapient) c.Sim.Culture.OnMeatEaten(c.Self, _target.SpeciesId);
            if (c.Self.Species.IsSapient && c.Satisfaction(StandardNeeds.Hunger) > 0.9f && !_target.IsGone)
                c.Self.Inventory.AddFood(_target.Eat(Math.Min(2f, c.Self.Inventory.FreeSpace)));
            return c.Satisfaction(StandardNeeds.Hunger) > 0.95f || _target.IsGone ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }

    /// <summary>Stalk and kill prey.</summary>
    public sealed class HuntBehaviour : CreatureBehaviour
    {
        private Creature? _prey;
        public override string Name => "Hunt";

        public HuntBehaviour()
        {
            Consider("hunger", c => c.Urgency(StandardNeeds.Hunger), ResponseCurve.Linear);
            Consider("odds", c => Odds(c), ResponseCurve.Linear);
            // People would rather gather than hunt unless they are skilled hunters.
            Consider("inclination", c => c.Self.Species.IsSapient ? (c.Self.Calling == Calling.Ranger ? 0.9f : 0.5f)
                                         : c.Self.Species.Diet == Diet.Omnivore ? 0.5f : 1f, ResponseCurve.Linear);
        }

        private float Odds(CreatureContext c)
        {
            if (_prey == null) return 0f;
            float ratio = c.Self.CombatPower / Math.Max(1f, _prey.CombatPower);
            return Math.Min(1f, 0.25f + ratio * 0.35f);
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!self.Species.CanEatMeat || c.IsInfant || self.IsUndead) return false;
            float hunger = c.Satisfaction(StandardNeeds.Hunger);
            float threshold = self.Species.IsSapient ? (self.Calling == Calling.Ranger ? 0.6f : 0.45f)
                            : self.Species.Size >= CreatureSize.Huge ? 0.35f : 0.55f;
            if (hunger > threshold) return false;
            if (self.HealthFraction < 0.4f) return false;
            // Eat what is already dead before killing again.
            var carcass = c.Sim.NearestCarcass(self.Position, c.Senses.Radius);
            if (carcass != null && !(self.Species.IsSapient && carcass.WasSapient)) return false;
            _prey = ChoosePrey(c);
            return _prey != null;
        }

        private Creature? ChoosePrey(CreatureContext c)
        {
            var self = c.Self;
            // Pack members join the leader's hunt.
            if (self.Species.Social == SocialStyle.Pack && !self.LeaderId.IsNone)
            {
                var leader = c.Sim.Creatures.Get(self.LeaderId);
                if (leader != null && leader.CurrentBehaviour == "Hunt" && !leader.TargetId.IsNone)
                {
                    var shared = c.Sim.Creatures.Get(leader.TargetId);
                    if (shared != null && shared.IsAlive) return shared;
                }
            }
            Creature? best = null;
            float bestScore = 0f;
            foreach (var o in c.Senses.Nearby)
            {
                if (!Disposition.IsPrey(self, o) || Disposition.AreAllied(self, o) || c.Sim.Culture.Shuns(self, o.Species.Id)) continue;
                // Only true monsters (or the starving) hunt people.
                if (o.Species.IsSapient)
                {
                    bool desperate = c.Satisfaction(StandardNeeds.Hunger) < 0.08f && self.Personality.Aggression > 0.6f;
                    if (!self.Species.Maneater && !desperate) continue;
                    if (self.Species.Has(Trait.Hoarder)) continue; // when it wants people, it comes for the whole village
                    // Even monsters prefer a lone victim to a crowd.
                    int guards = 0;
                    foreach (var g in c.Senses.Nearby) if (g != o && g.Species.IsSapient && g.Position.StepsTo(o.Position) <= 3) guards++;
                    if (guards >= 2 && self.Species.Size < CreatureSize.Huge) continue;
                }
                float ratio = self.CombatPower / Math.Max(1f, o.CombatPower);
                if (ratio < 0.35f && self.Species.Social != SocialStyle.Pack) continue;
                float d = self.Position.StepsTo(o.Position);
                float s = o.Species.MeatYield * Math.Min(2f, ratio) / (d + 2f);
                if (o.IsInfant(c.Clock) || o.HealthFraction < 0.5f) s *= 1.5f; // the weak are easier
                if (s > bestScore) { bestScore = s; best = o; }
            }
            return best;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_prey == null || !_prey.IsAlive) return ActionStatus.Succeeded;
            if (TicksRunning > 18 || _prey.Position.StepsTo(self.Position) > c.Senses.Radius + 4) return ActionStatus.Failed;
            self.TargetId = _prey.Id;
            c.SetActivity("hunting " + _prey.Label);
            // Burrowers can dive into a hole and vanish.
            if (_prey.Species.Has(Trait.Burrower) && _prey.CurrentBehaviour == "Flee" && c.Rng.Chance(0.2f)) return ActionStatus.Failed;
            var r = c.MoveTowards(_prey.Position, 1);
            if (r == MoveResult.Blocked) return ActionStatus.Failed;
            if (r == MoveResult.Arrived || self.Position.StepsTo(_prey.Position) <= 1)
            {
                c.Sim.Combat.Attack(self, _prey);
                if (self.Species.IsSapient)
                {
                    self.Skills.Practice(Skill.Hunting, 2f, self.Abilities);
                    c.Sim.Land.Use(self, Trade.LandUse.Hunting, _prey.Position, 2f);
                }
            }
            return _prey.IsAlive ? ActionStatus.Running : ActionStatus.Succeeded;
        }
    }

    /// <summary>Go to water and drink.</summary>
    public sealed class DrinkBehaviour : CreatureBehaviour
    {
        private GridPoint? _water;
        public override string Name => "Drink";

        public DrinkBehaviour()
        {
            Consider("thirst", c => c.Urgency(StandardNeeds.Thirst), ResponseCurve.Linear);
            Weight = 1.1f;
        }

        protected override bool IsAvailable(CreatureContext c)
            => c.Self.Needs.Has(StandardNeeds.Thirst) && c.Satisfaction(StandardNeeds.Thirst) < 0.75f;

        protected override void Begin(CreatureContext c) => _water = null;

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_water == null)
            {
                var well = c.Self.Species.IsSapient
                    ? c.World.Structures.Nearest(c.Self.Position, 20, s => s.Kind == StructureKind.Well && s.IsComplete) : null;
                _water = c.Locate(MemoryKind.Water, t => TerrainInfo.IsDrinkable(t.Terrain), Math.Max(c.Senses.Radius * 2, 14));
                if (well != null && (_water == null || well.Position.StepsTo(c.Self.Position) < _water.Value.StepsTo(c.Self.Position)))
                    _water = well.Position;
                if (_water == null)
                {
                    // Rain can be drunk anywhere.
                    if (c.World.Weather.IsPrecipitating) { c.Self.Needs[StandardNeeds.Thirst].Satisfy(0.3f); return ActionStatus.Succeeded; }
                    return ActionStatus.Failed;
                }
            }
            c.SetActivity("going to drink");
            var r = c.MoveTowards(_water.Value, 1);
            if (r != MoveResult.Arrived) return Moving(r);
            c.SetActivity("drinking");
            c.Sim.Land.Use(c.Self, Trade.LandUse.Water, _water.Value, 0.5f);
            c.Self.Needs[StandardNeeds.Thirst].Satisfy(0.5f);
            c.Self.Memory.Remember(MemoryKind.Water, _water.Value, c.Now);
            return c.Satisfaction(StandardNeeds.Thirst) > 0.97f ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }

    /// <summary>Sleep, preferably at home or in shelter. Bears hibernate through winter.</summary>
    public sealed class SleepBehaviour : CreatureBehaviour
    {
        private GridPoint? _bed;
        public override string Name => "Sleep";

        public SleepBehaviour()
        {
            Consider("tired", c => c.Urgency(StandardNeeds.Rest) + TimeBonus(c) + (c.Satisfaction(StandardNeeds.Rest) < 0.1f ? 0.5f : 0f), ResponseCurve.Linear);
            Weight = 1.25f;
        }

        private static float TimeBonus(CreatureContext c)
        {
            bool nocturnal = c.Self.Species.Has(Trait.Nocturnal);
            bool sleepTime = nocturnal ? c.Clock.Daylight > 0.5f : c.Clock.IsNight;
            float bonus = sleepTime ? 0.3f : -0.1f;
            if (c.Self.Species.Has(Trait.Hibernates) && c.Clock.Season == Season.Winter && c.Satisfaction(StandardNeeds.Hunger) > 0.4f) bonus += 0.6f;
            if (c.Self.Species.Has(Trait.SunlightWeakness) && c.Clock.Daylight > 0.3f) bonus += 0.5f;
            return bonus;
        }

        /// <summary>Nobody goes back to sleep this soon after being attacked.</summary>
        private const int WideAwake = 6;

        protected override bool IsAvailable(CreatureContext c)
            => (c.Now - c.Self.LastAttackedTick >= WideAwake || c.Self.SleepsThroughUntil >= c.Now) && !c.Sim.Ambitions.IsFighting(c.Self) && c.Self.Needs.Has(StandardNeeds.Rest) && (c.Satisfaction(StandardNeeds.Rest) < 0.7f || TimeBonus(c) > 0.25f);

        protected override void Begin(CreatureContext c)
        {
            _bed = null;
            var self = c.Self;
            var home = c.Home;
            if (home != null && home.IsComplete && home.Position.StepsTo(self.Position) < 25) _bed = home.Position;
            else
            {
                var shelter = c.World.Structures.Nearest(self.Position, 10, s => s.IsComplete && s.Spec.IsShelter &&
                    (s.OwnerId == self.Id || s.SettlementId != 0 && s.SettlementId == self.SettlementId));
                if (shelter != null) _bed = shelter.Position;
                else if (self.Species.Has(Trait.SunlightWeakness) || self.Species.Has(Trait.Hibernates) || self.Species.Size >= CreatureSize.Large)
                    _bed = c.Locate(MemoryKind.Shelter, t => t.IsCave, 12);
            }
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_bed != null && !self.IsSleeping && c.Satisfaction(StandardNeeds.Rest) > 0.1f)
            {
                c.SetActivity("heading to bed");
                var r = c.MoveTowards(_bed.Value);
                if (r == MoveResult.Moving && TicksRunning < 20) return ActionStatus.Running;
            }
            self.IsSleeping = true;
            bool hibernating = self.Species.Has(Trait.Hibernates) && c.Clock.Season == Season.Winter;
            c.SetActivity(hibernating ? "hibernating" : "sleeping");
            if (c.World.IsSheltered(self.Position)) self.Memory.Remember(MemoryKind.Shelter, self.Position, c.Now);
            if (hibernating && c.Satisfaction(StandardNeeds.Hunger) > 0.25f) return ActionStatus.Running;
            bool rested = c.Satisfaction(StandardNeeds.Rest) > 0.97f;
            if (self.Species.Has(Trait.SunlightWeakness) && c.Clock.Daylight > 0.3f && !rested) return ActionStatus.Running;
            return rested ? ActionStatus.Succeeded : ActionStatus.Running;
        }

        protected override void End(CreatureContext c) => c.Self.IsSleeping = false;
    }

    /// <summary>Get warm: go home, sit by a fire, light one, find a cave, or huddle under trees.</summary>
    public sealed class SeekWarmthBehaviour : CreatureBehaviour
    {
        private GridPoint? _spot;
        private bool _buildFire;
        public override string Name => "SeekWarmth";

        public SeekWarmthBehaviour()
        {
            Consider("cold", c => c.Urgency(StandardNeeds.Warmth), ResponseCurve.Linear);
            Weight = 1.1f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            if (!c.Self.Needs.Has(StandardNeeds.Warmth) || c.Satisfaction(StandardNeeds.Warmth) >= 0.7f) return false;
            Plan(c);
            return _spot != null || _buildFire;
        }

        private void Plan(CreatureContext c)
        {
            _spot = null; _buildFire = false;
            var self = c.Self;
            var home = c.Home;
            if (home != null && home.IsComplete && home.Position.StepsTo(self.Position) <= 25) { _spot = home.Position; return; }
            var fire = c.World.Structures.Nearest(self.Position, c.Senses.Radius + 4, s => s.IsLit || (s.IsComplete && s.Spec.IsShelter && s.SettlementId != 0 && s.SettlementId == self.SettlementId));
            if (fire != null) { _spot = fire.Position; return; }
            if (self.Species.IsSapient && (self.Inventory.Wood >= 2f || self.Spells.Knows(SpellCatalog.Kindle.Id)) && c.World.Structures.CanBuildAt(self.Position))
            {
                _buildFire = true; return;
            }
            _spot = c.Locate(MemoryKind.Shelter, t => t.IsCave || TerrainInfo.Shelter(t.Terrain) > 0.3f, c.Senses.Radius + 2);
            if (_spot == null)
            {
                // Huddle with a friend or kin for body warmth.
                foreach (var o in c.Senses.Nearby)
                    if (o.Species.IsRelatedTo(self.Species) && Social.Disposition.AreAllied(self, o)) { _spot = o.Position; break; }
            }
            if (_spot == self.Position && c.World.FeltTemperature(self.Position, c.Clock) < self.Species.ComfortMin - 2f && !self.Species.IsSapient) _spot = null;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_buildFire)
            {
                c.SetActivity("lighting a fire");
                if (self.Spells.Knows(SpellCatalog.Kindle.Id) && c.Sim.Spells.TryCast(self, SpellCatalog.Kindle, null, self.Position)) { _buildFire = false; return ActionStatus.Running; }
                if (self.Inventory.Wood >= 2f && c.World.Structures.CanBuildAt(self.Position))
                {
                    self.Inventory.TakeWood(2f);
                    var fire = new Structure(c.Sim.Ids.Next(), StructureKind.Campfire, self.Position, self.Id, c.Now);
                    fire.CompleteInstantly();
                    c.World.Structures.Add(fire);
                }
                _buildFire = false;
                return ActionStatus.Running;
            }
            if (_spot != null && self.Position != _spot.Value)
            {
                c.SetActivity("seeking warmth");
                var r = c.MoveTowards(_spot.Value);
                if (r == MoveResult.Blocked) _spot = null;
                return ActionStatus.Running;
            }
            // Feed a dying campfire if we can.
            var here = c.World.Structures.At(self.Position);
            if (here != null && here.Kind == StructureKind.Campfire && here.Fuel < 6f && self.Inventory.Wood >= 1f)
                here.Fuel += self.Inventory.TakeWood(1f) * 6f;
            c.SetActivity("warming up");
            if (c.Satisfaction(StandardNeeds.Warmth) > 0.9f) return ActionStatus.Succeeded;
            return TicksRunning > 16 ? ActionStatus.Failed : ActionStatus.Running;
        }
    }
}
