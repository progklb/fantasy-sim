using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Rumours
{
    /// <summary>
    /// What villages know about people elsewhere. News does not travel by itself: a trader, a settler or someone who moves house has to
    /// make the trip and tell it. They leave out what a friend has done, and very rarely a story that has been passed on ends up with the
    /// wrong name in it. A village turns away those of whom it has heard enough bad things, and looks up to those it has heard good things about.
    /// </summary>
    public sealed partial class RumourSystem : WorldSystem
    {
        /// <summary>What people have heard about someone has to weigh this much before the village acts.</summary>
        private const float Enough = 0.3f;
        /// <summary>What it takes for people to be glad that someone has come to live with them.</summary>
        private const float Admired = 0.3f;
        /// <summary>Nobody tells tales about someone they like this much.</summary>
        private const float Friend = 40f;
        /// <summary>How close by someone has to be to see what happens.</summary>
        private const int Sight = 10;

        private readonly Rng _rng;
        private readonly List<Rumour> _all = new List<Rumour>();
        private readonly OrderedMap<int, List<Hearsay>> _known = new OrderedMap<int, List<Hearsay>>();
        /// <summary>What caravans that are on their way home have heard.</summary>
        private readonly OrderedMap<int, List<Hearsay>> _onTheRoad = new OrderedMap<int, List<Hearsay>>();
        private readonly List<Silence> _silences = new List<Silence>();
        /// <summary>The village where everyone last arrived.</summary>
        private readonly OrderedMap<EntityId, int> _lives = new OrderedMap<EntityId, int>();
        /// <summary>Everyone whose old village has noticed that they are gone.</summary>
        private readonly HashSet<EntityId> _gone = new HashSet<EntityId>();
        /// <summary>Who struck first, by the two who are fighting.</summary>
        private readonly OrderedMap<(int, int), (EntityId By, long Last)> _fights = new OrderedMap<(int, int), (EntityId, long)>();
        private readonly HashSet<(int Village, EntityId Who)> _turnedAway = new HashSet<(int, EntityId)>();

        private RumourTuning Tuning => _sim.Config.Tuning.Rumours;
        private long Now => _sim.Clock.Tick;
        private int Day => _sim.Clock.TicksPerDay;
        private int Year => _sim.Clock.TicksPerYear;

        internal RumourSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Rumours)
        {
            _rng = rng;
            Listen<AttackEvent>(OnAttack);
            Listen<CreatureDiedEvent>(OnDied);
            Listen<PlanStepEvent>(OnPlanStep);
            Listen<AmbitionEndedEvent>(OnAmbitionEnded);
            Listen<ArtifactEvent>(OnArtifact);
            Listen<RobberyEvent>(OnRobbery);
            Listen<DragonEvent>(OnDragon);
            Listen<WarDeclaredEvent>(e =>
            {
                var both = new[] { e.Defender.Id, e.Attacker.Id };
                if (e.War.WasBetrayal) Begin(RumourKind.Betrayal, e.Leader, e.Defender.Id, both);
                if (Begin(RumourKind.War, e.Leader, e.Defender.Id, both) is Rumour war) war.OtherVillageId = e.Attacker.Id;
            });
            Listen<CaravanTradedEvent>(OnTraded);
            Listen<CaravanReturnedEvent>(e => ComeHome(e.Caravan, e.Home));
            Listen<CaravanLostEvent>(e => _onTheRoad.Remove(e.Caravan.Id));
            Listen<SettlementFoundedEvent>(OnFounded);
            Listen<SettlementAbandonedEvent>(e => _known.Remove(e.Settlement.Id));
        }

        // ---------------- What others may ask ----------------

        /// <summary>Everything that people have ever talked about, the oldest first.</summary>
        public IReadOnlyList<Rumour> All => _all;

        /// <summary>What the people of a village have heard, the oldest first.</summary>
        public IReadOnlyList<Hearsay> KnownIn(int village) => _known.TryGetValue(village, out var list) ? list : (IReadOnlyList<Hearsay>)Array.Empty<Hearsay>();

        /// <summary>How many villages somebody has brought this news to.</summary>
        internal int HaveHeard(Rumour r) => _known.Values.Sum(list => list.Count(h => h.Rumour == r && h.CameFromElsewhere));

        /// <summary>What a village thinks of someone because of what it has heard: below 0 is bad, and above 0 is good. Things weigh less as the years go by.</summary>
        public float ReputationOf(EntityId who, int village) => KnownIn(village).Where(h => h.Believed == who).Sum(Weight);

        /// <summary>True if a village would not have someone live there, because of what it has heard about them. Whoever lives there already is not turned away.</summary>
        internal bool Refuses(Creature c, Settlement s)
            => IsOn && c.SettlementId != s.Id && KnownIn(s.Id).Count > 0 && -ReputationOf(c.Id, s.Id) >= Patience(s);

        /// <summary>What people from elsewhere have told counts when a village chooses its leader. What it has seen for itself is in their renown.</summary>
        internal float StandingOf(Creature c, Settlement s)
            => !IsOn ? 0f : Math.Max(-15f, Math.Min(6f, 12f * KnownIn(s.Id).Where(h => h.Believed == c.Id && h.CameFromElsewhere).Sum(Weight)));

        /// <summary>A village with a kind leader puts up with more.</summary>
        private float Patience(Settlement s) => Enough + 0.35f * (_sim.Creatures.Get(s.LeaderId)?.Personality.Altruism ?? 0.5f);

        internal float Weight(Hearsay h)
        {
            float years = (float)(Now - h.Rumour.Tick) / Year;
            return h.IsForgiven ? 0f : Weight(h.Rumour) * Math.Max(0f, 1f - years / Tuning.Memory);
        }

        private float Weight(Rumour r) => !r.IsDeed ? 0f : r.Kind switch
        {
            RumourKind.Peace => 0.5f,
            RumourKind.ArmyOfTheDead => -1.4f,
            RumourKind.Killing => -0.6f,
            RumourKind.Theft => -0.35f,
            RumourKind.Robbery => -0.5f,
            RumourKind.Betrayal => -0.7f,
            RumourKind.Relief => 0.3f,
            _ => _sim.FindCreature(r.Victim)?.Species.Is("dragon") == true ? 1f : 0.4f,
        };

        /// <summary>True for as long as there is any point in passing it on.</summary>
        internal bool IsNews(Hearsay h)
        {
            var r = h.Rumour;
            switch (r.Kind)
            {
                case RumourKind.Famine: return Now - r.Tick < Year && _sim.Settlements.Get(r.VillageId) != null;
                case RumourKind.War: return _sim.Diplomacy.Ledger.AtWar(r.VillageId, r.OtherVillageId);
                case RumourKind.Dragon: return _sim.Creatures.Get(r.DoneBy) is Creature d && d.IsAlive && _sim.Dragons.Of(d)?.IsAwake == true && Now - r.Tick < 2 * Year;
                case RumourKind.Homeless: return _sim.Creatures.Get(r.DoneBy) is Creature c && c.IsAlive && c.SettlementId == 0 && !_sim.Ambitions.LivesAlone(c);
                default: return Weight(h) != 0f && _sim.Creatures.Get(h.Believed)?.IsAlive == true;
            }
        }

        /// <summary>What a village knows of this kind that is still so, the latest first.</summary>
        internal IEnumerable<Hearsay> NewsIn(int village, RumourKind kind) => KnownIn(village).Where(h => h.Rumour.Kind == kind && IsNews(h)).OrderByDescending(h => h.HeardTick).ThenByDescending(h => h.Rumour.Id);

        /// <summary>From now on a village does not mind any more what it has heard about someone.</summary>
        internal void Forgive(Creature c, Settlement village)
        {
            foreach (var h in KnownIn(village.Id).Where(h => h.Believed == c.Id && h.Rumour.IsBad).ToList()) h.IsForgiven = true;
            _turnedAway.Remove((village.Id, c.Id));
        }

        // ---------------- Something happens ----------------

        private void OnAttack(AttackEvent e)
        {
            if (!e.Attacker.Species.IsSapient || !e.Defender.Species.IsSapient) return;
            int a = e.Attacker.Id.Value, b = e.Defender.Id.Value;
            var pair = a < b ? (a, b) : (b, a);
            var by = _fights.TryGetValue(pair, out var fight) && Now - fight.Last < Day ? fight.By : e.Attacker.Id;
            _fights[pair] = (by, Now);
        }

        /// <summary>True if someone was attacking people that same day, so that nobody blames whoever stopped them.</summary>
        private bool HadStartedIt(Creature c) => _fights.Values.Any(f => f.By == c.Id && Now - f.Last < Day / 2);

        private void OnDied(CreatureDiedEvent e)
        {
            var dead = e.Creature; var killer = e.Killer;
            if (killer == null || killer == dead || !killer.IsAlive || !killer.Species.IsSapient || killer.IsUndead || dead.IsUndead) return;
            if (!dead.Species.IsSapient)
            {
                if (dead.Species.Root.Id is "dragon" or "troll" && killer.SettlementId != 0) Begin(RumourKind.Beast, killer, killer.SettlementId, new[] { killer.SettlementId }, dead);
                return;
            }
            bool isWar = killer.WarbandId != 0 || dead.WarbandId != 0 || _sim.Diplomacy.Ledger.AtWar(killer.SettlementId, dead.SettlementId);
            if (isWar || dead.GangId != 0 || HadStartedIt(dead) || _sim.Ambitions.HasThralls(dead)) return;
            // Somebody has to have seen it.
            var witnesses = _sim.Creatures.Near(dead.Position, Sight, dead).Where(o => o != killer && o.IsAlive && o.Species.IsSapient && !o.IsUndead && !o.IsSleeping && !o.IsInfant(_sim.Clock)
                && o.PartnerId != killer.Id && o.GangId == 0).Select(o => o.SettlementId).Where(id => _sim.Settlements.Get(id) != null).Distinct().OrderBy(id => id).ToList();
            if (witnesses.Count == 0) return;
            bool hadHome = _sim.Settlements.Get(dead.SettlementId) != null;
            var known = Begin(RumourKind.Killing, killer, hadHome ? dead.SettlementId : witnesses[0], witnesses, dead);
            if (known == null) return;
            known.WasFromThere = hadHome;
            foreach (int id in witnesses) TellKin(KnownIn(id).First(h => h.Rumour == known), killer, _sim.Settlements.Get(id)!);
        }

        private void OnDragon(DragonEvent e)
        {
            if (e.Change == DragonChange.Raided && !_all.Any(r => r.Kind == RumourKind.Dragon && r.DoneBy == e.Dragon.Id && r.VillageId == e.Village!.Id && Now - r.Tick < Year)) Begin(RumourKind.Dragon, e.Dragon, e.Village!.Id, new[] { e.Village.Id });
        }

        private void OnPlanStep(PlanStepEvent e)
        {
            if (e.Step.Kind == Ambitions.PlanStepKind.March && e.Step.State == Ambitions.PlanStepState.Doing && e.Step.HasBegun) Begin(RumourKind.ArmyOfTheDead, e.Person, e.Ambition.VillageId, new[] { e.Ambition.VillageId });
            // People remember who came with food, and not how often they had to go.
            if (e.Step.Kind == Ambitions.PlanStepKind.CarryFood && e.Step.State == Ambitions.PlanStepState.Done && !_all.Any(r => r.Kind == RumourKind.Relief && r.DoneBy == e.Person.Id && r.VillageId == e.Ambition.VillageId && r.Tick >= e.Ambition.Since))
                Begin(RumourKind.Relief, e.Person, e.Ambition.VillageId, new[] { e.Ambition.VillageId, e.Person.SettlementId }.Distinct());
        }

        private void OnAmbitionEnded(AmbitionEndedEvent e)
        {
            var a = e.Ambition;
            if (a.Kind == Ambitions.AmbitionKind.MakePeace && a.State == Ambitions.AmbitionState.Achieved && Begin(RumourKind.Peace, e.Person, a.VillageId, new[] { a.VillageId, a.OtherVillageId, e.Person.SettlementId }.Distinct()) is Rumour peace) peace.OtherVillageId = a.OtherVillageId;
        }

        private void OnArtifact(ArtifactEvent e)
        {
            // Whoever takes back what belongs to their village is no thief.
            if (e.Change != ArtifactChange.Stolen || e.Bearer == null || e.Former == null || e.Former.SettlementId == 0 || e.Artifact.ClaimantId != 0 && e.Artifact.ClaimantId == e.Bearer.SettlementId) return;
            Begin(RumourKind.Theft, e.Bearer, e.Former.SettlementId, new[] { e.Former.SettlementId }, e.Former, e.Artifact.Id);
        }

        private void OnRobbery(RobberyEvent e)
        {
            var leader = _sim.Creatures.Get(e.Gang.LeaderId);
            if (leader == null || !e.Succeeded || _all.Any(r => r.Kind == RumourKind.Robbery && r.DoneBy == leader.Id && r.VillageId == e.Home.Id && Now - r.Tick < Year)) return;
            if (e.Caravan.Members.Any(id => _sim.Creatures.Get(id)?.IsAlive == true)) Begin(RumourKind.Robbery, leader, e.Home.Id, new[] { e.Home.Id });
        }

        internal Rumour? Begin(RumourKind kind, Creature? by, int village, IEnumerable<int> knownIn, Creature? victim = null, int artifact = 0)
        {
            if (_sim.Settlements.Get(village) == null) return null;
            var r = new Rumour(_all.Count + 1, kind, by?.Id ?? EntityId.None, village, Now, victim?.Id ?? EntityId.None, artifact);
            _all.Add(r);
            foreach (int id in knownIn) if (_sim.Settlements.Get(id) != null) Book(id).Add(new Hearsay(r, id, r.DoneBy, Now));
            return r;
        }

        private List<Hearsay> Book(int village)
        {
            if (!_known.TryGetValue(village, out var list)) _known[village] = list = new List<Hearsay>();
            return list;
        }

        // ---------------- News travels ----------------

        private void OnFounded(SettlementFoundedEvent e)
        {
            // Settlers know what everyone knew at home.
            foreach (var h in KnownIn(e.Settlement.ParentId).ToList())
                Book(e.Settlement.Id).Add(new Hearsay(h.Rumour, e.Settlement.Id, h.Believed, Now) { Mistake = h.Mistake, TimesTold = h.TimesTold });
        }

        private void OnTraded(CaravanTradedEvent e)
        {
            if (e.Caravan.IsRelief) Begin(RumourKind.Relief, e.Master, e.Host.Id, new[] { e.Host.Id });
            _onTheRoad[e.Caravan.Id] = KnownIn(e.Host.Id).Where(h => _rng.Chance(Tuning.Talk)).ToList();
            Tell(Crew(e.Caravan), KnownIn(e.Home.Id), e.Host);
        }

        private void ComeHome(Trade.Caravan caravan, Settlement home)
        {
            if (!_onTheRoad.TryGetValue(caravan.Id, out var news)) return;
            _onTheRoad.Remove(caravan.Id);
            Tell(Crew(caravan), news, home);
        }

        private List<Creature> Crew(Trade.Caravan caravan)
            => caravan.Members.Select(id => _sim.Creatures.Get(id)).OfType<Creature>().Where(c => c.IsAlive).OrderByDescending(c => c.Id == caravan.MasterId).ThenBy(c => c.Id).ToList();

        internal override void DailyUpdate()
        {
            foreach (var pair in _fights.Where(f => Now - f.Value.Last > Day).Select(f => f.Key).ToList()) _fights.Remove(pair);
            foreach (var c in _sim.Creatures.All.ToList())
            {
                if (!c.IsAlive || !c.Species.IsSapient || c.IsUndead || !c.IsAdult(_sim.Clock)) continue;
                var here = _sim.Settlements.Get(c.SettlementId);
                if (here == null) MissSomeone(c);
                if (here == null || c.Position.StepsTo(here.Center) > SettlementSystem.Radius) continue; // not there yet
                _gone.Remove(c.Id);
                bool isKnown = _lives.TryGetValue(c.Id, out int before);
                if (isKnown && before == here.Id) continue;
                _lives[c.Id] = here.Id;
                if (isKnown) Arrive(c, before, here);
            }
            foreach (var s in _sim.Settlements.All)
                if (s.HungryDays >= 2 && !_all.Any(r => r.Kind == RumourKind.Famine && r.VillageId == s.Id && Now - r.Tick < Year / 2)) Begin(RumourKind.Famine, null, s.Id, new[] { s.Id });
        }

        /// <summary>Someone has gone, and the village they lived in knows that they have no other home.</summary>
        private void MissSomeone(Creature c)
        {
            if (!_lives.TryGetValue(c.Id, out int before) || _sim.Ambitions.LivesAlone(c) || !_gone.Add(c.Id)) return;
            Begin(RumourKind.Homeless, c, before, new[] { before });
        }

        private void Arrive(Creature c, int before, Settlement here)
        {
            if (here.ParentId != before || Now - here.FoundedTick > Year)
                Tell(new List<Creature> { c }, KnownIn(before).Where(h => c.MovedTick <= 0 || h.HeardTick <= c.MovedTick), here);
            if (c.SettlementId != here.Id) return;
            var best = KnownIn(here.Id).Where(h => h.Believed == c.Id && h.CameFromElsewhere).OrderByDescending(Weight).FirstOrDefault();
            if (best == null || ReputationOf(c.Id, here.Id) < Admired) return;
            foreach (var o in Neighbours(here, c)) o.Relationships.Adjust(c.Id, 12f, Now);
            _sim.Events.Publish(new RumourEvent(Now, RumourOutcome.Welcomed, here, c, best));
        }

        /// <summary>One of a group tells a village what they know. Each of them leaves out what they would rather not say.</summary>
        private void Tell(List<Creature> group, IEnumerable<Hearsay> news, Settlement to)
        {
            var heardNow = new List<(Hearsay Heard, Creature Teller)>();
            foreach (var h in news.ToList())
            {
                if (to.IsAbandoned || !IsNews(h) || !_rng.Chance(Tuning.Talk)) continue;
                if (!h.Rumour.IsDeed)
                {
                    // Nobody has any reason to keep this to themselves.
                    if (KnownIn(to.Id).All(k => k.Rumour != h.Rumour) && group.FirstOrDefault(c => c.Id != h.Believed) is Creature messenger) Hear(h, messenger, to);
                    continue;
                }
                var about = _sim.Creatures.Get(h.Believed);
                if (about == null || !about.IsAlive) continue;
                var known = KnownIn(to.Id).FirstOrDefault(k => k.Rumour == h.Rumour);
                if (known != null && (!known.IsWrong || h.IsWrong || !known.CameFromElsewhere)) continue;
                var teller = group.FirstOrDefault(c => h.Rumour.IsBad ? WouldTell(c, about) : c != about);
                if (teller == null && !h.Rumour.IsBad) continue; // nobody believes those who praise themselves
                if (teller == null)
                {
                    // They looked the other way, and it may come out.
                    var friend = group.FirstOrDefault(c => c != about);
                    if (friend != null && !_silences.Any(s => s.Who == friend.Id && s.RumourId == h.Rumour.Id && s.VillageId == to.Id)) _silences.Add(new Silence(friend.Id, h.Rumour.Id, to.Id, Now));
                    continue;
                }
                if (known != null) PutRight(known, h, teller, to);
                else heardNow.Add((Hear(h, teller, to), teller));
            }
            foreach (var about in heardNow.GroupBy(x => x.Heard.Believed).ToList())
                if (_sim.Creatures.Get(about.Key) is Creature person) React(about.Select(x => x.Heard).OrderBy(Weight).ThenBy(h => h.Rumour.Id).ToList(), person, about.First().Teller, to);
        }

        private static bool WouldTell(Creature c, Creature about)
            => c != about && c.PartnerId != about.Id && !Disposition.IsKin(c, about) && c.Relationships.Opinion(about.Id) < Friend;

        private Hearsay Hear(Hearsay from, Creature teller, Settlement to)
        {
            var heard = new Hearsay(from.Rumour, to.Id, from.Believed, Now) { Mistake = from.Mistake, TellerId = teller.Id, FromVillage = from.VillageId, TimesTold = from.TimesTold + 1 };
            if (from.TimesTold > 0 && !from.IsWrong && from.Rumour.IsBad && _rng.Chance(Tuning.Mistakes)) MixUp(heard, teller);
            Book(to.Id).Add(heard);
            return heard;
        }

        /// <summary>The teller has the story from someone who had it from someone, and gets the name wrong. Only names that are easy to mix up.</summary>
        private void MixUp(Hearsay h, Creature teller)
        {
            var real = _sim.FindCreature(h.Rumour.DoneBy);
            if (real == null) return;
            Creature? best = null; int bestScore = 0; var why = Mistake.None;
            foreach (var o in _sim.Creatures.All)
            {
                if (o == real || o.Id == teller.Id || !o.IsAlive || o.IsUndead || o.Id == h.Rumour.Victim || !o.IsAdult(_sim.Clock) || !o.Species.IsRelatedTo(real.Species) || o.SettlementId == 0 || !WouldTell(teller, o)) continue;
                int alike = SharedStart(o.Name, real.Name), score = alike >= 3 ? alike : 0;
                bool isFamily = o.FamilyName != "" && o.FamilyName == real.FamilyName;
                if (isFamily) score += 2;
                if (score <= bestScore) continue;
                (best, bestScore, why) = (o, score, alike >= 3 ? Mistake.SoundsAlike : Mistake.SameFamily);
            }
            if (best != null) (h.Believed, h.Mistake) = (best.Id, why);
        }

        private static int SharedStart(string a, string b)
        {
            int n = 0;
            while (n < a.Length && n < b.Length && a[n] == b[n]) n++;
            return n;
        }

        private IEnumerable<Creature> Neighbours(Settlement s, Creature c)
            => _sim.Creatures.All.Where(o => o != c && o.SettlementId == s.Id && o.IsAlive && o.Species.IsSapient && !o.IsUndead && o.IsAdult(_sim.Clock) && o.PartnerId != c.Id && !Disposition.IsKin(o, c)).ToList();
    }
}
