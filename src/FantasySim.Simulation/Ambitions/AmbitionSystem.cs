using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Ambitions
{
    /// <summary>
    /// A few people in every village want more from life than the next meal. An ambition has a cause in someone's nature or past, and
    /// it triggers a plan. The plan is not written down beforehand: whenever a step is over, they look at what still stands between
    /// them and what they want, and choose the next one. How it goes is told by whoever listens to the events.
    /// </summary>
    public sealed partial class AmbitionSystem : WorldSystem
    {
        /// <summary>What one supporter is worth when a village chooses its leader.</summary>
        private const float PerSupporter = 3f;
        /// <summary>What it is worth to be feared, for as long as people remember.</summary>
        private const float Fear = 15f;
        private const int YearsOfFear = 4;
        /// <summary>How far people travel for a plan.</summary>
        private const int Reach = 60;
        private const int SmallestVillage = 8;
        /// <summary>Nobody starts over more often than this.</summary>
        private const int MostInALife = 4;

        private readonly Rng _rng;
        private readonly List<Ambition> _all = new List<Ambition>();
        /// <summary>The latest ambition of everyone who ever had one.</summary>
        private readonly OrderedMap<EntityId, Ambition> _latest = new OrderedMap<EntityId, Ambition>();
        /// <summary>Everyone who has ever led a village.</summary>
        private readonly Dictionary<int, List<EntityId>> _leaders = new Dictionary<int, List<EntityId>>();
        /// <summary>How many people each beast has killed.</summary>
        private readonly OrderedMap<EntityId, int> _killers = new OrderedMap<EntityId, int>();
        /// <summary>Who has taken a village by force, and when.</summary>
        private readonly Dictionary<EntityId, long> _seized = new Dictionary<EntityId, long>();
        /// <summary>When a maker last made something to order.</summary>
        private readonly Dictionary<EntityId, long> _lastWork = new Dictionary<EntityId, long>();
        /// <summary>The dead whose graves have been opened.</summary>
        private readonly HashSet<EntityId> _raised = new HashSet<EntityId>();

        private AmbitionTuning Tuning => _sim.Config.Tuning.Ambitions;
        private long Now => _sim.Clock.Tick;
        private int Day => _sim.Clock.TicksPerDay;
        private int Year => _sim.Clock.TicksPerYear;

        internal AmbitionSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Ambitions)
        {
            _rng = rng;
            Listen<CreatureDiedEvent>(OnDied);
            Listen<DragonEvent>(OnDragon);
            Listen<LeaderChangedEvent>(e =>
            {
                if (!_leaders.TryGetValue(e.Settlement.Id, out var led)) _leaders[e.Settlement.Id] = led = new List<EntityId>();
                if (e.Previous != null && !led.Contains(e.Previous.Id)) led.Add(e.Previous.Id);
            });
        }

        // ---------------- What others may ask ----------------

        /// <summary>Every ambition there ever was, the oldest first.</summary>
        public IReadOnlyList<Ambition> All => _all;

        /// <summary>What someone wants now, or null.</summary>
        public Ambition? Of(Creature c) => _latest.TryGetValue(c.Id, out var a) && a.State == AmbitionState.Pursued ? a : null;

        /// <summary>The last thing someone wanted, whatever came of it, or null.</summary>
        public Ambition? LastOf(Creature c) => _latest.TryGetValue(c.Id, out var a) ? a : null;

        /// <summary>The neighbours who follow someone who wants to lead, or who led the village with their help.</summary>
        public IReadOnlyList<EntityId> SupportersOf(Creature c)
            => _latest.TryGetValue(c.Id, out var a) && a.Kind == AmbitionKind.Lead && (a.State == AmbitionState.Pursued || a.State == AmbitionState.Achieved) && a.VillageId == c.SettlementId
                ? a.Supporters : Array.Empty<EntityId>();

        internal float SupportFor(Creature c, Settlement s)
        {
            if (!IsOn) return 0f;
            float fear = _seized.TryGetValue(c.Id, out long since) && s.LeaderId == c.Id && Now - since < YearsOfFear * Year ? Fear : 0f;
            return fear + PerSupporter * SupportersOf(c).Count;
        }

        /// <summary>True if someone has left everyone behind for what they are doing, and will not join another village.</summary>
        internal bool LivesAlone(Creature c) => Of(c) is Ambition a && a.Kind == AmbitionKind.ArmyOfTheDead && a.Tried(PlanStepKind.Withdraw);

        /// <summary>True if a village would never have someone live there again, because they led the dead against it. Whoever lives alone belongs nowhere.</summary>
        internal bool IsShunnedBy(Creature c, Settlement s)
            => IsOn && (LivesAlone(c) || _all.Any(a => a.HolderId == c.Id && a.VillageId == s.Id && a.Steps.Any(step => step.Kind == PlanStepKind.March && step.HasBegun)));

        /// <summary>True if someone is out to kill the other one, for themselves or for a friend.</summary>
        internal bool IsPreyOf(Creature hunter, Creature other) => IsOn && HuntOf(hunter) is Ambition a && a.PreyId == other.Id;

        /// <summary>The hunt that someone is on now, their own or one they have promised to come along on. Null if none.</summary>
        internal Ambition? HuntOf(Creature c) => _all.FirstOrDefault(a => a.State == AmbitionState.Pursued && a.Step?.Kind == PlanStepKind.Hunt && (a.HolderId == c.Id || a.Supporters.Contains(c.Id)));

        // ---------------- Finding out what they want ----------------

        /// <summary>Something someone could come to want, and how likely they are to.</summary>
        private readonly struct Wish
        {
            public readonly Creature Who;
            public readonly AmbitionKind Kind;
            public readonly AmbitionCause Cause;
            public readonly float Weight;
            public readonly EntityId About, Prey;
            public readonly int Village, Artifact;
            public readonly string? Matter;
            /// <summary>For those who want to help somebody: the other village, the war, the person, and the news that they acted on.</summary>
            public readonly int Other, War;
            public readonly EntityId Person;
            public readonly Hearsay? News;
            public Wish(Creature who, AmbitionKind kind, AmbitionCause cause, float weight, EntityId about = default, int village = 0, EntityId prey = default, int artifact = 0, string? matter = null,
                int other = 0, int war = 0, EntityId person = default, Hearsay? news = null)
            { Who = who; Kind = kind; Cause = cause; Weight = weight; About = about; Village = village; Prey = prey; Artifact = artifact; Matter = matter; Other = other; War = war; Person = person; News = news; }
        }

        internal override void DailyUpdate()
        {
            foreach (var a in _all.Where(a => a.State == AmbitionState.Pursued).ToList()) Review(a);
            foreach (var s in _sim.Settlements.All.ToList())
            {
                AnswerTheCall(s);
                if (s.Population < SmallestVillage || !_rng.Chance(Tuning.Chance)) continue;
                var people = GrownUps(s);
                if (people.Count(c => Of(c) != null) >= Math.Max(1, people.Count * Tuning.Share)) continue;
                var wishes = people.Where(IsFree).SelectMany(c => WishesOf(c, s)).Where(w => w.Weight > 0f).ToList();
                if (wishes.Count == 0) continue;
                // There are always more people who want to lead than there are wizards, so the kind of wish is chosen first. What few
                // people want at the moment has the better chance.
                var kind = _rng.PickWeighted(wishes.GroupBy(w => w.Kind).ToList(), g => g.Max(w => w.Weight) / (1f + _all.Count(a => a.Kind == g.Key && a.State == AmbitionState.Pursued)));
                Adopt(_rng.PickWeighted(kind.ToList(), w => w.Weight * w.Weight));
            }
        }

        private List<Creature> GrownUps(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock)).ToList();

        /// <summary>True if someone is able to want something new.</summary>
        private bool IsFree(Creature c)
            => c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock) && c.GangId == 0 && c.Pregnancy == null && c.Obsession < 1f && Of(c) == null
               && _all.Count(a => a.HolderId == c.Id) < MostInALife;

        internal Ambition Adopt(Creature who, AmbitionKind kind, AmbitionCause cause, EntityId about = default, int village = 0, EntityId prey = default, int artifact = 0, string? matter = null)
            => Adopt(new Wish(who, kind, cause, 1f, about, village, prey, artifact, matter));

        private Ambition Adopt(Wish w)
        {
            var a = new Ambition(w.Kind, w.Who.Id, Now, w.Cause, w.About) { VillageId = w.Village, PreyId = w.Prey, ArtifactId = w.Artifact, Matter = w.Matter, OtherVillageId = w.Other, WarId = w.War, PersonId = w.Person, HeardFrom = w.News?.TellerId ?? EntityId.None };
            if (w.Kind == AmbitionKind.FeedVillage && _sim.Settlements.Get(w.Village) is Settlement hungry) a.Promised = Math.Max(8f, Math.Min(20f, hungry.Population * 0.5f));
            _all.Add(a);
            _latest[w.Who.Id] = a;
            _sim.Events.Publish(new AmbitionFormedEvent(Now, w.Who, a));
            return a;
        }

        private IEnumerable<Wish> WishesOf(Creature c, Settlement s)
        {
            var p = c.Personality;
            bool isMighty = Has(c, AmbitionKind.GreatWizard, AmbitionState.Achieved);
            var leader = _sim.Creatures.Get(s.LeaderId);

            foreach (var w in KindWishes(c, s)) yield return w;

            // Two people who both want to lead are enough for one village, and the second has to have a score to settle.
            int rivals = _all.Count(a => a.Kind == AmbitionKind.Lead && a.VillageId == s.Id && a.State == AmbitionState.Pursued);
            if (leader != null && leader != c && !Disposition.IsKin(c, leader) && !Has(c, AmbitionKind.Lead, AmbitionState.GivenUp) && rivals < 2)
            {
                float drive = p.Aggression * 0.35f + p.Bravery * 0.25f + p.Sociability * 0.1f; // there is somebody like that in every village
                var led = _leaders.TryGetValue(s.Id, out var l) ? l : new List<EntityId>();
                var parent = led.Contains(c.MotherId) ? c.MotherId : led.Contains(c.FatherId) ? c.FatherId : EntityId.None;
                if (led.Contains(c.Id)) yield return new Wish(c, AmbitionKind.Lead, AmbitionCause.Lost, drive * 2f, leader.Id, s.Id);
                else if (isMighty && p.Altruism < 0.45f) yield return new Wish(c, AmbitionKind.Lead, AmbitionCause.Power, 2f, leader.Id, s.Id);
                else if (!parent.IsNone && rivals == 0) yield return new Wish(c, AmbitionKind.Lead, AmbitionCause.Inheritance, drive * 1.7f, parent, s.Id);
                else if (c.Relationships.Opinion(leader.Id) < -25f) yield return new Wish(c, AmbitionKind.Lead, AmbitionCause.Dislike, drive * 1.7f, leader.Id, s.Id);
                // Without a reason of their own, people only try it in a village where nobody has tried it lately.
                else if (p.Aggression > 0.6f && p.Altruism < 0.5f && !_all.Any(a => a.Kind == AmbitionKind.Lead && a.VillageId == s.Id && (a.State == AmbitionState.Pursued || Now - a.EndedTick < Year * 3))) yield return new Wish(c, AmbitionKind.Lead, AmbitionCause.Nature, drive, leader.Id, s.Id);
            }

            if (c.Calling == Calling.Wizard && !isMighty && !Has(c, AmbitionKind.GreatWizard, AmbitionState.GivenUp) && _sim.Systems.Includes(WorldSystems.Spells))
            {
                float drive = 0.8f + p.Curiosity + p.Industry * 0.5f;
                var better = Wizards(c).Where(w => w.CastingBonus > c.CastingBonus).OrderByDescending(w => w.CastingBonus).ThenBy(w => w.Id).FirstOrDefault();
                if (better != null && c.Relationships.Opinion(better.Id) < 30f && p.Aggression > 0.45f) yield return new Wish(c, AmbitionKind.GreatWizard, AmbitionCause.Envy, drive, better.Id);
                else yield return new Wish(c, AmbitionKind.GreatWizard, AmbitionCause.Nature, drive);
            }

            foreach (var w in DarkWishes(c, s, leader, isMighty)) yield return w;

            bool isSlayer = Has(c, AmbitionKind.Slay, AmbitionState.Achieved);
            if (p.Altruism > 0.55f && p.Bravery > 0.55f && (c.Calling == Calling.Warrior || c.Calling == Calling.Ranger || c.Calling == Calling.Cleric) || isSlayer)
            {
                var beast = _killers.Select(k => _sim.Creatures.Get(k.Key)).OfType<Creature>().Where(b => b.IsAlive && !IsHunted(b) && !HasHadEnoughOf(b, c) && IsWithinReach(b.Position, s.Center, 40)).OrderBy(b => b.Position.StepsTo(s.Center)).ThenBy(b => b.Id).FirstOrDefault();
                if (beast != null) yield return new Wish(c, AmbitionKind.Slay, isSlayer ? AmbitionCause.Calling : AmbitionCause.Nature, isSlayer ? 1.6f : 1f, prey: beast.Id);
            }

            if (_sim.Artifacts.IsOn && c.Treasure == null)
            {
                float drive = p.Curiosity * 0.8f + p.Bravery * 0.6f;
                foreach (var t in _sim.Artifacts.Registry.All)
                {
                    if (t.State != ArtifactState.Lost && t.State != ArtifactState.Buried || t.LiesInGrave && p.Altruism > 0.4f || _sim.Artifacts.HasHidden(c, t) || !IsWithinReach(t.RestingPlace, s.Center, Reach + 20)) continue;
                    var kin = t.BearerIds.Where(id => id != c.Id).Select(id => _sim.FindCreature(id)).OfType<Creature>().FirstOrDefault(b => Disposition.IsKin(b, c));
                    if (kin != null) yield return new Wish(c, AmbitionKind.FindTreasure, AmbitionCause.Inheritance, drive * 1.3f, kin.Id, artifact: t.Id);
                    else if (drive > 0.85f) yield return new Wish(c, AmbitionKind.FindTreasure, Has(c, AmbitionKind.FindTreasure, AmbitionState.Achieved) ? AmbitionCause.Calling : AmbitionCause.Nature, drive * 0.6f, artifact: t.Id);
                }
            }
        }

        /// <summary>What it takes to turn to the dead: magic, a cold heart, and a village to lead them against. Most have a reason to hate that village.</summary>
        private IEnumerable<Wish> DarkWishes(Creature c, Settlement s, Creature? leader, bool isMighty)
        {
            float cold = c.Calling == Calling.Necromancer ? 0.6f : 0.5f;
            if (!CallingInfo.IsCaster(c.Calling) || c.Personality.Altruism > cold || !_sim.Systems.Includes(WorldSystems.Spells)) yield break;
            var grudges = GrudgesOf(c, s, leader);
            if (grudges.Count > 0)
            {
                var worst = grudges[0];
                yield return new Wish(c, AmbitionKind.ArmyOfTheDead, worst.Cause, worst.Weight, worst.About, worst.Village.Id, matter: worst.Matter);
            }
            else if (isMighty || c.Calling == Calling.Necromancer)
            {
                // They want the dead for their own sake, and any village will do.
                var target = _sim.Settlements.All.Where(v => v != s && v.Population >= SmallestVillage && IsWithinReach(v.Center, s.Center, Reach))
                    .OrderBy(v => v.Center.StepsTo(s.Center)).ThenBy(v => v.Id).FirstOrDefault();
                if (target != null) yield return new Wish(c, AmbitionKind.ArmyOfTheDead, isMighty ? AmbitionCause.Power : AmbitionCause.Nature, 1.2f, village: target.Id);
            }
        }

        /// <summary>Makes someone turn to the dead today, for tests. Returns null if they are not the kind of person who would.</summary>
        internal Ambition? TurnToTheDead(Creature c)
        {
            var wishes = _sim.Settlements.Get(c.SettlementId) is Settlement s ? DarkWishes(c, s, _sim.Creatures.Get(s.LeaderId), isMighty: false).ToList() : new List<Wish>();
            return wishes.Count == 0 ? null : Adopt(wishes[0]);
        }

        /// <summary>True if it ever ended like this for them.</summary>
        private bool Has(Creature c, AmbitionKind kind, AmbitionState how) => _all.Any(a => a.HolderId == c.Id && a.Kind == kind && a.State == how);

        private bool IsHunted(Creature prey) => _all.Any(a => a.PreyId == prey.Id && a.State == AmbitionState.Pursued);

        /// <summary>Everyone alive who works the magic of the mind, except this one.</summary>
        private IEnumerable<Creature> Wizards(Creature but)
            => _sim.Creatures.All.Where(w => w != but && w.IsAlive && w.Species.IsSapient && w.IsAdult(_sim.Clock) && (w.Calling == Calling.Wizard || w.Calling == Calling.Necromancer));

        private bool IsWithinReach(GridPoint a, GridPoint b, int steps) => a.StepsTo(b) <= steps && _sim.World.Map.RegionOf(a) == _sim.World.Map.RegionOf(b);

        // ---------------- Death ----------------

        private void OnDied(CreatureDiedEvent e)
        {
            var dead = e.Creature;
            _seized.Remove(dead.Id);
            _killers.Remove(dead.Id);
            foreach (var a in _all.Where(a => a.State == AmbitionState.Pursued && a.PersonId == dead.Id).ToList())
                if (_sim.Creatures.Get(a.HolderId) is Creature seeker && seeker.IsAlive) End(a, seeker, AmbitionState.Overtaken);
            if (Of(dead) is Ambition own) End(own, dead, AmbitionState.Died);

            foreach (var a in _all.Where(a => a.State == AmbitionState.Pursued && a.PreyId == dead.Id).ToList())
                if (_sim.Creatures.Get(a.HolderId) is Creature hunter && hunter.IsAlive)
                {
                    // Whoever strikes the last blow, a prey that they were fighting is theirs.
                    if (e.Killer != null && HuntOf(e.Killer) == a || a.Step is PlanStep hunt && Now - hunt.LastBlow < Day) Achieve(a, hunter);
                    else End(a, hunter, AmbitionState.Overtaken);
                }

            var killer = e.Killer;
            if (killer == null || !dead.Species.IsSapient || killer.Species.IsSapient) return;
            var master = killer.IsUndead ? _sim.Creatures.Get(killer.LeaderId) : null;
            if (master != null && Of(master) is Ambition war && war.Kind == AmbitionKind.ArmyOfTheDead) war.Toll++;
            var prey = killer.IsUndead ? master : killer;
            if (prey == null || !prey.IsAlive || !prey.IsNamed) return;
            if (!killer.IsUndead) _killers[killer.Id] = (_killers.TryGetValue(killer.Id, out int n) ? n : 0) + 1;

            if (IsHunted(prey)) return;

            // Grief makes hunters of people who never were.
            var kin = _sim.LivingKin(dead).Where(k => IsFree(k) && k != prey && k.Personality.Bravery > 0.35f && IsWithinReach(k.Position, prey.Position, Reach)).OrderByDescending(k => k.CombatPower).ThenBy(k => k.Id).FirstOrDefault();
            if (kin != null && _rng.Chance(0.5f)) { Adopt(kin, AmbitionKind.Slay, AmbitionCause.Bereaved, dead.Id, prey: prey.Id); return; }
            if (dead.SettlementId == 0 || !_rng.Chance(0.25f)) return;
            var hero = _sim.Creatures.All.Where(k => k.SettlementId == dead.SettlementId && k != prey && IsFree(k) && k.Personality.Altruism > 0.45f && k.Personality.Bravery > 0.5f
                    && (k.Calling == Calling.Warrior || k.Calling == Calling.Ranger || k.Calling == Calling.Cleric) && IsWithinReach(k.Position, prey.Position, Reach))
                .OrderByDescending(k => k.CombatPower).ThenBy(k => k.Id).FirstOrDefault();
            if (hero != null) Adopt(hero, AmbitionKind.Slay, AmbitionCause.Neighbour, dead.Id, prey: prey.Id);
        }

        // ---------------- The end ----------------

        private void Achieve(Ambition a, Creature c)
        {
            if (a.Kind == AmbitionKind.GreatWizard)
            {
                c.Renown += 15f;
                c.Epithet ??= "the Archmage";
            }
            else if (a.Kind == AmbitionKind.ArmyOfTheDead) c.Epithet ??= "the Gravecaller";
            else if (a.Kind == AmbitionKind.Slay && _all.Count(o => o.HolderId == c.Id && o.Kind == AmbitionKind.Slay && o.State == AmbitionState.Achieved) >= 2) c.Epithet ??= "the Protector";
            else if (a.Kind == AmbitionKind.MakePeace) { c.Renown += a.WarId == 0 ? 6f : 12f; c.Epithet ??= a.WarId == 0 ? null : "the Peacemaker"; }
            else if (a.Kind == AmbitionKind.FeedVillage) { c.Renown += 5f; if (HowOften(AmbitionKind.FeedVillage) >= 1) c.Epithet ??= "the Provider"; }
            else if (a.Kind == AmbitionKind.BringHome) c.Renown += 4f;
            End(a, c, AmbitionState.Achieved);

            int HowOften(AmbitionKind kind) => _all.Count(o => o.HolderId == c.Id && o.Kind == kind && o.State == AmbitionState.Achieved);
        }

        private void End(Ambition a, Creature c, AmbitionState how)
        {
            if (a.State != AmbitionState.Pursued) return;
            if (a.Step is PlanStep step) step.State = how == AmbitionState.Achieved ? PlanStepState.Done : PlanStepState.Failed;
            a.State = how;
            a.EndedTick = Now;
            if (c.QuestArtifactId == a.ArtifactId) c.QuestArtifactId = 0;
            _sim.Events.Publish(new AmbitionEndedEvent(Now, c, a));
        }
    }
}
