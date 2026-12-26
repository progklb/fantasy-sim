using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Magic;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Arcana;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.World;
using FantasySim.World.Flora;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Turns raw simulation events into a readable history of the world: births of heroes, deaths, feuds,
    /// the founding of villages, dragons, plagues and the acts of gods.
    /// </summary>
    public sealed class Chronicle
    {
        private readonly Simulation _sim;
        private readonly LinkedList<ChronicleEntry> _entries = new LinkedList<ChronicleEntry>();
        private readonly HashSet<string> _twists = new HashSet<string>();
        private readonly Dictionary<int, long> _lastTwist = new Dictionary<int, long>();
        private readonly int _capacity;
        private readonly AmbitionTeller _ambitions;

        /// <summary>For the life stories and the snapshots, which describe ambitions in the same words.</summary>
        internal AmbitionTeller Ambitions => _ambitions;

        private readonly RumourTeller _rumours;
        private readonly DragonTeller _dragons;
        internal RumourTeller Rumours => _rumours;
        internal DragonTeller Dragons => _dragons;

        /// <summary>A new line. If more comes of it within the same hour, the same entry gets a new text.</summary>
        public event Action<ChronicleEntry>? EntryAdded;

        public IEnumerable<ChronicleEntry> Entries => _entries;
        public int Count => _entries.Count;

        internal Chronicle(Simulation sim, int capacity)
        {
            _sim = sim;
            _ambitions = new AmbitionTeller(sim);
            _rumours = new RumourTeller(sim);
            _dragons = new DragonTeller(sim);
            _capacity = capacity;
            var bus = sim.Events;
            bus.Subscribe<BirthEvent>(OnBirth);
            bus.Subscribe<CreatureBornEvent>(e => { if (IsRare(e.Child.Species)) Tell(e, $"A {e.Child.Species.Name.ToLowerInvariant()} named {e.Child.Name} was born to {e.Mother.Name}.", 3, e.Child.Position); });
            bus.Subscribe<FamilyMomentEvent>(OnFamilyMoment);
            bus.Subscribe<VillageMomentEvent>(OnVillageMoment);
            bus.Subscribe<CreatureDiedEvent>(OnDied);
            bus.Subscribe<PartnershipEvent>(OnPartnership);
            bus.Subscribe<CallingEvent>(OnCalling);
            bus.Subscribe<LevelUpEvent>(OnLevel);
            bus.Subscribe<EpithetEvent>(OnEpithet);
            bus.Subscribe<SettlementFoundedEvent>(OnFounded);
            bus.Subscribe<SettlementAbandonedEvent>(e => Tell(e, e.Settlement.PeakPopulation == 0 ? $"{e.Settlement.Name} was abandoned before anyone had moved in." : $"{e.Settlement.Name} was abandoned. At its height it was home to {(e.Settlement.PeakPopulation == 1 ? "one person" : NumberWords.Of(e.Settlement.PeakPopulation) + " people")}.", 3, e.Settlement.Center));
            bus.Subscribe<LeaderChangedEvent>(OnLeader);
            bus.Subscribe<ExtinctionEvent>(OnExtinct);
            bus.Subscribe<KindAroseEvent>(OnKindArose);
            bus.Subscribe<CreatureArrivedEvent>(e => Tell(e, Capitalise(e.How) + ".", 2, e.Creature.Position, e.Creature));
            bus.Subscribe<OutbreakEvent>(e => Tell(e, $"Plague broke out! {e.PatientZero.Label} of {SettlementName(e.PatientZero)} fell ill first.", 3, e.PatientZero.Position, e.PatientZero));
            bus.Subscribe<DivineActEvent>(e => Tell(e, e.Description, 3, e.Location));
            bus.Subscribe<StructureBuiltEvent>(OnBuilt);
            bus.Subscribe<StructureCollapsedEvent>(OnCollapsed);
            // What burns during a raid is told with the raid.
            bus.Subscribe<FireStartedEvent>(e => { if (!_sim.Dragons.IsRaiding(e.Position)) Note(e.Tick, $"{Capitalise(e.Cause)} started a wildfire near {Describe(e.Position)}.", 2, e.Position); });
            bus.Subscribe<FireBurnedOutEvent>(e => { if (e.TilesBurned > 10) Note(e.Tick, $"The wildfire burned out after consuming {e.TilesBurned} acres.", 2, null); });
            bus.Subscribe<SpellCastEvent>(OnSpell);
            bus.Subscribe<TraditionEvent>(OnTradition);
            bus.Subscribe<RiteHeldEvent>(OnRite);
            bus.Subscribe<CultFoundedEvent>(e => Tell(e,
                $"{e.Prophet.Label}{InPlace(e.Prophet)} began to preach {(e.Cult.Stance == Stance.Worship ? "the glory of the gods" : "against the gods")} and founded {e.Cult.Name}. Its followers {e.Cult.Tenet.Describe()}.", 3, e.Prophet.Position, e.Prophet));
            bus.Subscribe<ProphetSucceededEvent>(e => Tell(e, $"{e.Successor.Label} took up the leadership of {e.Cult.Name}.", 2, e.Successor.Position, e.Successor));
            bus.Subscribe<CultForgottenEvent>(e => Tell(e, $"{Capitalise(e.Cult.Name)} {(e.Cult.PeakMembers > 1 ? $"faded away. At its height it had {e.Cult.PeakMembers} followers" : "ended without winning a single follower")}.", 2, null));
            bus.Subscribe<PrayerEvent>(OnPrayer);
            bus.Subscribe<SchismEvent>(e => Tell(e,
                $"{Capitalise(NumberWords.Of(e.People))} people, followers of {e.Cult.Name} and their families, left {e.From.Name} to {(e.Cult.Stance == Stance.Worship ? "worship in peace" : "live without gods")}, and founded {e.To.Name}.", 3, e.From.Center));
            bus.Subscribe<ArtifactEvent>(OnArtifact);
            bus.Subscribe<MagicRevealedEvent>(e => Tell(e, Capitalise(e.Story) + ".", 3, e.Location, e.Bearer));
            bus.Subscribe<MagicMomentEvent>(e => Tell(e, Capitalise(e.Story) + ".", e.Importance, e.Location, e.Bearer));
            bus.Subscribe<MadnessEvent>(OnMadness);
            bus.Subscribe<DragonEvent>(OnDragon);
            bus.Subscribe<QuestBegunEvent>(e => Tell(e, e.Guardian?.IsDormant == true
                ? $"{e.Hero.Label} of {SettlementName(e.Hero)} set out to steal {e.Artifact.Name} from the hoard of the dragon {e.Guardian.Name}, which is asleep." : $"{e.Hero.Label} of {SettlementName(e.Hero)} set out to find {e.Artifact.Name}{(e.Guardian == null ? "" : $", in the keeping of {e.Guardian.Name} the {e.Guardian.Species.Name.ToLowerInvariant()}")}.", 2, e.Hero.Position, e.Hero, e.Guardian));
            bus.Subscribe<HeistPlannedEvent>(e => Tell(e, $"{e.Thief.Label} of {SettlementName(e.Thief)} set out for {e.Target.Name} to {(e.IsReclaiming ? "bring back" : "steal")} {e.Artifact.Name}{_sim.Motives.WhySteal(e)}.", 2, e.Thief.Position, e.Thief));
            bus.Subscribe<LegendBornEvent>(e => Tell(e, $"The tale of how {e.Tale.Told} is now told in {NumberWords.Of(e.Tale.KnownBy.Count)} villages.", 3, null, Hero(e.Tale)));
            bus.Subscribe<TaleGrewEvent>(e => Tell(e, $"In {e.Settlement.Name} they now say that {e.Tale.Told}. In truth, {e.Tale.Hero} {e.Tale.TruePhrase}.", 2, e.Settlement.Center, Hero(e.Tale)));
            bus.Subscribe<TaleTwistedEvent>(OnTaleTwisted);
            bus.Subscribe<PactEvent>(OnPact);
            bus.Subscribe<AmbitionFormedEvent>(e => Tell(e, _ambitions.Formed(e.Person, e.Ambition), 2, e.Person.Position, e.Person, _sim.FindCreature(e.Ambition.AboutId)).Explain(_sim, _ambitions.Why(e.Person, e.Ambition)));
            bus.Subscribe<PlanStepEvent>(OnPlanStep);
            bus.Subscribe<AmbitionEndedEvent>(OnAmbitionEnded);
            bus.Subscribe<WarDeclaredEvent>(e => Tell(e, e.War.WasBetrayal
                ? $"{e.Leader.Label} of {e.Attacker.Name} betrayed {e.Defender.Name}, a sworn ally, over {e.War.Cause}. It is war."
                : $"{e.Leader.Label} led {e.Attacker.Name} to war against {e.Defender.Name} over {e.War.Cause}.", 3, e.Attacker.Center, e.Leader));
            bus.Subscribe<WarJoinedEvent>(e => Tell(e, $"{e.Helper.Name} joined the war against {e.Enemy.Name} out of friendship with {e.Friend.Name}.", 3, e.Helper.Center));
            bus.Subscribe<WarbandMarchedEvent>(e => Tell(e, $"{e.Captain.Label} marched from {e.From.Name} on {e.To.Name} {(e.Band.StartingSize < 2 ? "alone" : e.Band.StartingSize == 2 ? "with one other" : $"at the head of {NumberWords.Of(e.Band.StartingSize - 1)} fighters")}.", 2, e.From.Center, e.Captain));
            bus.Subscribe<WarMomentEvent>(OnWarMoment); // battles and peace included
            bus.Subscribe<BattleEvent>(e => { if (!_sim.Wars.IsOn) OnBattle(e); });
            bus.Subscribe<PeaceEvent>(e => { if (!_sim.Wars.IsOn) OnPeace(e); });
            bus.Subscribe<QuarrelEvent>(OnQuarrel);
            bus.Subscribe<SpecialityEvent>(e => Tell(e, $"{e.Settlement.Name} has become known for its {Ware(e.Good)}.", 2, e.Settlement.Center));
            bus.Subscribe<ShortageEvent>(e => Tell(e, $"{Capitalise(e.Good.Name)} {(IsPlural(e.Good) ? "are" : "is")} scarce in {e.Settlement.Name}, and worth {Times(e.Dearness)} the usual price.", 2, e.Settlement.Center));
            bus.Subscribe<VeinExhaustedEvent>(e => Tell(e, $"The miners of {e.Settlement.Name} have dug the last ore out of a vein that fed their forges.", 2, e.Place));
            bus.Subscribe<CaravanDepartedEvent>(e => // food for the hungry is told when it arrives
            {
                if (!e.Caravan.IsRelief) Tell(e, $"{e.Master.Label} left {e.Home.Name} for {e.Host.Name} with a load of {List(e.Caravan.Plan.Exports)}.", 1, e.Home.Center, Led(e.Master), null, e.Host.Name);
            });
            bus.Subscribe<CaravanTradedEvent>(OnTraded);
            bus.Subscribe<CaravanLostEvent>(e => Tell(e, $"The caravan that left {e.Home.Name}{(e.Host == null ? "" : " for " + e.Host.Name)} never came home.", 3, e.Home.Center, Were(e.Caravan.Members, "was with it")));
            bus.Subscribe<RoadEvent>(OnRoad);
            bus.Subscribe<GangFormedEvent>(e => Tell(e, $"{e.Leader.Label} and {NumberWords.Of(e.Gang.Members.Count - 1)} {(e.Gang.Members.Count == 2 ? "other" : "others")}{(e.Origin == null ? "" : " turned their backs on " + e.Origin.Name + " and")} took to robbery {OnRoute(e.Route)}. They call themselves {e.Gang.Name}.", 3, e.Gang.Hideout, Were(e.Gang.Members, "was one of them")));
            bus.Subscribe<RobberyEvent>(OnRobbery);
            bus.Subscribe<GangBrokenEvent>(e => Tell(e, e.Beaten ? $"{Capitalise(e.Gang.Name)} {OnRoute(e.Gang.Route)} were broken for good."
                : $"{Capitalise(e.Gang.Name)} went their separate ways{(e.Gang.Robberies == 0 ? " without robbing a single caravan" : "")}.", e.Beaten || e.Gang.Robberies > 1 ? 3 : e.Gang.Robberies == 1 ? 2 : 1, e.Gang.Hideout, Were(e.Gang.Members, "was one of them")));
            bus.Subscribe<RumourEvent>(e => { if (_rumours.IsNews(e)) Tell(e, _rumours.Tell(e), RumourTeller.Importance(e), e.Village.Center, e.Person, e.Teller, e.Silent, e.Mourner); });
            bus.Subscribe<NewsEvent>(e => Note(e.Tick, e.Text, e.Importance, e.Place));
            bus.Subscribe<LarderTheftEvent>(e => CaughtStealing(e.Thief, e.Story));
            bus.Subscribe<TabooBrokenEvent>(e => BrokenTaboo(e.Eater, e.Village, e.Animal));
            bus.Subscribe<NewYearEvent>(e => Tell(e, $"Year {e.Year} begins. {_sim.Census.Summary()}", 2, null));
        }

        // ---------------- One event, one line ----------------
        // Several systems can have something to say about the same event. What came of it belongs in the same line.

        /// <summary>What someone has just done that is worth a name, for themselves or for their weapon.</summary>
        private sealed class Feat
        {
            public readonly ChronicleEntry Entry;
            public readonly Creature Hero;
            public string Deed;
            public string? Weapon, Title;
            /// <summary>What the fight was about, as a sentence of its own, or nothing.</summary>
            public string Why = "";
            public Feat(ChronicleEntry entry, Creature hero, string deed) { Entry = entry; Hero = hero; Deed = deed; }

            public string Told()
            {
                string who = (Hero.Species.IsSapient ? "" : $"The {Hero.Species.Name.ToLowerInvariant()} ") + $"{Hero.Name} {Hero.FamilyName}".TrimEnd() + (Title == null && Hero.Epithet != null ? " " + Hero.Epithet : "");
                string known = Title == null ? "" : "is now known as " + Title;
                if (Weapon != null) return Title == null ? $"{who} {Deed.TrimEnd(',')}, and {Weapon}.{Why}" : $"{who} {Deed.TrimEnd(',')}, {Weapon}, and {known}.{Why}";
                return $"{who} {Deed} and {known}.{Why}";
            }
        }

        [NonSerialized] private Feat? _feat;

        /// <summary>The feat this person did within the hour, if any.</summary>
        private Feat? FeatOf(Creature hero, long tick) => _feat != null && _feat.Hero == hero && _feat.Entry.Tick == tick ? _feat : null;

        /// <summary>The latest line from this same hour that fits.</summary>
        private ChronicleEntry? JustTold(long tick, Func<ChronicleEntry, bool> fits)
        {
            for (var node = _entries.Last; node != null && node.Value.Tick == tick; node = node.Previous) if (fits(node.Value)) return node.Value;
            return null;
        }

        private void Retell(ChronicleEntry entry, string text, int importance, string? topic = null)
        {
            entry.Retell(text, importance, topic ?? entry.Topic);
            entry.Cast(_sim, entry.People);
        }

        private void OnDragon(DragonEvent e)
        {
            // Those who died in it have a line of their own, and those who lost their home don't.
            var lost = e.Raid == null ? Enumerable.Empty<ChronicleRole>() : Were(e.Raid.Homeless, "lost their home that night");
            var who = new[] { e.Dragon, e.Person }.Where(c => c != null).Select(c => new ChronicleRole(c!.Id)).Concat(lost);
            Tell(e, _dragons.Tell(e) + ".", 3, e.Village?.Center ?? e.Terror.Lair, who, null, e.Village?.Name);
        }

        private void OnEpithet(EpithetEvent e)
        {
            var c = e.Creature;
            if (JustTold(e.Tick, x => x.Topic == "WarDeclared" && x.Involves(c.Id)) is ChronicleEntry war)
            {
                Retell(war, $"{war.Text} {c.Name} is now known as {c.Epithet}.", 3);
                return;
            }
            var feat = FeatOf(c, e.Tick);
            if (feat == null) _feat = feat = new Feat(Tell(e, $"{c.FullName} {e.Reason}.", 3, c.Position, c), c, e.Reason);
            else if (e.Reason.StartsWith("has slain", StringComparison.Ordinal)) feat.Deed += ", after many others,";
            feat.Title = c.Epithet;
            Retell(feat.Entry, feat.Told(), 3, "Epithet");
        }

        private void OnArtifact(ArtifactEvent e)
        {
            if (e.Change == ArtifactChange.Made && e.Bearer != null && FeatOf(e.Bearer, e.Tick) is Feat feat)
            {
                feat.Weapon = $"named their {e.Artifact.Kind.ToString().ToLowerInvariant()} {e.Artifact.Name}";
                Retell(feat.Entry, feat.Told(), 3, "Epithet");
            }
            else Tell(e, Capitalise(e.Story) + ".", e.Change == ArtifactChange.Given || e.Change == ArtifactChange.Enshrined ? 2 : 3, e.Location, e.Bearer);
        }

        private void OnMadness(MadnessEvent e)
        {
            var death = e.Victim == null || e.Offence == null ? null : JustTold(e.Tick, x => x.Topic == "CreatureDied" && x.People[0].Who == e.Victim.Id);
            if (death != null) Retell(death, $"{death.Text} {e.Victim!.Name} {e.Offence}.", 3);
            else Tell(e, Capitalise(e.Story) + ".", e.Stage == 1 ? 2 : 3, e.Creature.Position, e.Creature);
        }

        private void OnFamilyMoment(FamilyMomentEvent e)
        {
            string story = Capitalise(e.Story) + ".";
            // What there is to tell about a wedding also says who got married.
            var wedding = JustTold(e.Tick, x => x.Topic == "Partnership" && x.Involves(e.Person.Id) && x.People.Take(2).All(p => _sim.FindCreature(p.Who) is Creature c && Casting.IsMentioned(story, c)));
            // So does the story of a tool that somebody took up when they came of age.
            var known = wedding ?? (e.Key == "footsteps" ? JustTold(e.Tick, x => x.Topic == "Calling" && x.Involves(e.Person.Id)) : null);
            if (known != null) Retell(known, story, e.Importance);
            else Tell(e, story, e.Importance, e.Location, e.Person);
        }

        private void OnVillageMoment(VillageMomentEvent e)
        {
            string story = Capitalise(e.Story) + ".", village = e.Village.Name;
            var line = e.Topic == null ? null : JustTold(e.Tick, x => x.Topic == e.Topic && (x.Place == village || x.Place == null && (Casting.IsNamedIn(x.Text, village) || x.Involves(e.Person.Id))));
            if (line != null) Retell(line, e.IsAddition ? $"{line.Text} {story}" : story, e.Importance);
            else if (e.Topic != "LeaderChanged") Tell(e, story, e.Importance, e.Village.Center, e.Person); // else it has been told how that came about
        }

        private void OnPartnership(PartnershipEvent e)
        {
            bool again = _entries.Any(x => x.Topic == "Partnership" && x.People.Take(2).All(p => p.Who == e.A.Id || p.Who == e.B.Id));
            Tell(e, again ? $"{e.A.Label} and {e.B.Label} are back together." : $"{e.A.Label} and {e.B.Label} became partners.{_sim.Motives.HowTheyMet(e.A, e.B)}", 1, e.A.Position, e.A, e.B);
        }

        private void OnLeader(LeaderChangedEvent e)
        {
            string village = e.Settlement.Name;
            if (JustTold(e.Tick, x => (x.Topic == "Madness" || x.Topic == "MagicMoment" || x.Topic == "PlanStep") && x.Involves(e.Leader.Id) && Casting.IsNamedIn(x.Text, village)) != null) return; // that was how
            bool again = _entries.Any(x => x.Topic == "LeaderChanged" && x.Place == village && x.Involves(e.Leader.Id));
            Tell(e, $"{e.Leader.Label} became the leader of {village}{(again ? " again" : "")}.", 2, e.Settlement.Center, new[] { new ChronicleRole(e.Leader.Id) }, null, village);
        }

        private void OnFounded(SettlementFoundedEvent e)
        {
            string text = $"The {SpeciesAdj(e.Settlement.SpeciesId)} village of {e.Settlement.Name} was founded" + (e.Founder != null ? $" by {e.Founder.Label}" : "");
            var leads = e.Founder == null ? null : JustTold(e.Tick, x => x.Topic == "LeaderChanged" && x.Place == e.Settlement.Name && x.Involves(e.Founder.Id));
            if (_sim.Settlements?.Find(e.Settlement.ParentId) is Settlement parent && e.Founder != null)
                text += $", who led settlers out of {parent.Name}{(leads == null ? "" : " and became the leader of the new village")}{_sim.Motives.WhyLeave(parent, e.Founder)}";
            else if (leads != null) text += ", who became its first leader";
            if (leads != null) Retell(leads, text + ".", 3);
            else Tell(e, text + ".", 3, e.Settlement.Center, e.Founder);
        }

        /// <summary>Somebody hungry enough comes back several times a day. Once is enough to tell.</summary>
        private void CaughtStealing(Creature thief, string text)
        {
            const string topic = "Larder";
            long now = _sim.Clock.Tick;
            for (var node = _entries.Last; node != null && now - node.Value.Tick < _sim.Clock.TicksPerDay * 7; node = node.Previous)
                if (node.Value.Topic == topic && node.Value.Place == thief.Id.ToString()) return;
            Add(new ChronicleEntry(now, DateOf(now), text, 1, thief.Position, topic, thief.Id.ToString()), new[] { new ChronicleRole(thief.Id) });
        }

        private Creature? Hero(Tale t) => _sim.FindCreature(t.HeroId);

        private static IEnumerable<ChronicleRole> Led(Creature master) => new[] { new ChronicleRole(master.Id) };

        /// <summary>People who were there, although the line does not name them. In their own story it says what they did.</summary>
        private IEnumerable<ChronicleRole> Were(IEnumerable<EntityId> who, string did)
            => who.Select(id => new ChronicleRole(id, $"{{0}} {_sim.FindCreature(id)?.Name} {did}."));

        private void OnWarMoment(WarMomentEvent e)
        {
            var who = e.Person == null ? Enumerable.Empty<ChronicleRole>() : new[] { new ChronicleRole(e.Person.Id) };
            if (e.Battle != null)
                who = who.Concat(Were(e.Battle.Raiders, $"was one of those who came from {e.Battle.AttackerName}"))
                    .Concat(Were(e.Battle.Defenders, $"was there, on the side of {e.Battle.DefenderName}"));
            Tell(e, Capitalise(e.Story) + ".", e.Importance, e.Location, who, e.Battle != null ? "Battle" : e.Key == "peace" ? "Peace" : null, e.Battle?.DefenderName);
        }

        private void OnBattle(BattleEvent e)
        {
            string result = !e.AttackersWon ? $"{e.Defender.Name} drove off the warband of {e.Attacker.Name}"
                : e.Band.Resisted ? $"The warband of {e.Attacker.Name} fought its way into {e.Defender.Name} and sacked it"
                : $"The people of {e.Defender.Name} fled before the warband of {e.Attacker.Name}, which plundered their stores";
            Tell(e, $"{result}. {Toll(e.Band.Losses + e.Band.EnemyLosses)}.", 3, e.Defender.Center);
        }

        private void OnPeace(PeaceEvent e)
        {
            string terms = e.Winner == null ? "with nothing settled"
                : $"and {e.Winner.Name} had won{(e.WithTribute ? $". {(e.Winner == e.Attacker ? e.Defender : e.Attacker).Name} will pay for it every season" : "")}";
            Tell(e, $"{e.Attacker.Name} and {e.Defender.Name} made peace, {terms}. {Toll(e.War.AttackerLosses + e.War.DefenderLosses)}.", 3, e.Defender.Center);
        }

        private static string Toll(int dead) => dead == 0 ? "Nobody died" : dead == 1 ? "One person died" : $"{Capitalise(NumberWords.Of(dead))} people died";

        private void OnTaleTwisted(TaleTwistedEvent e)
        {
            var t = e.Tale;
            if (e.Upset == null || !IsNewTwist(t, e.Tick)) return;
            string claim = $"As {e.Teller.Label} tells it in {e.Settlement.Name}, {t.Told}.", truth = $"In truth, {t.Hero} {t.TruePhrase}.";
            string mood = (t.TrueMotive.Honour() - t.ToldMotive.Honour()) switch { >= 3 => "is furious", 2 => "is angry", _ => "is not amused" };
            string reaction = !e.Shamed ? $"{e.Upset.Label} is sick of hearing it." : $"{e.Upset.Label}{(e.Upset.Id == t.HeroId ? "" : ", who is family,")} {mood}.";
            Tell(e, $"{claim} {truth} {reaction}", 2, e.Settlement.Center, Hero(t), e.Teller, e.Upset);
        }

        /// <summary>A tale is twisted all the time. It is news if nobody has told it that way before, and once in three years at most.</summary>
        private bool IsNewTwist(Tale t, long tick)
        {
            if (_lastTwist.TryGetValue(t.Id, out long last) && tick - last < 3L * _sim.Clock.TicksPerYear) return false;
            if (!_twists.Add($"{t.Id}:{t.ToldMotive}")) return false;
            _lastTwist[t.Id] = tick;
            return true;
        }

        /// <summary>Works out whom and what each line is about in a world from before the chronicle wrote that down.</summary>
        internal void Recall()
        {
            foreach (var e in _entries.Where(e => !e.IsCast).ToList())
            {
                e.Cast(_sim, e.People);
                e.Explain(_sim, e.Why);
            }
        }

        /// <summary>Adds a free-form entry (stories and divine commands use this, the core publishes a <see cref="NewsEvent"/>).</summary>
        public void Note(long tick, string text, int importance, GridPoint? location) => Add(new ChronicleEntry(tick, DateOf(tick), text, importance, location), Array.Empty<ChronicleRole>());

        private ChronicleEntry Tell(SimEvent e, string text, int importance, GridPoint? location, params Creature?[] who)
            => Tell(e, text, importance, location, who.Where(c => c != null).Select(c => new ChronicleRole(c!.Id)));

        private ChronicleEntry Tell(SimEvent e, string text, int importance, GridPoint? location, IEnumerable<ChronicleRole> who, string? topic = null, string? place = null)
            => Add(new ChronicleEntry(e.Tick, DateOf(e.Tick), Capitalise(text), importance, location, topic ?? e.GetType().Name.Replace("Event", ""), place), who);

        private ChronicleEntry Add(ChronicleEntry entry, IEnumerable<ChronicleRole> who)
        {
            entry.Cast(_sim, who);
            _entries.AddLast(entry);
            while (_entries.Count > _capacity) _entries.RemoveFirst();
            EntryAdded?.Invoke(entry);
            return entry;
        }

        public IEnumerable<ChronicleEntry> Recent(int count, int minImportance = 1)
            => _entries.Where(e => e.Importance >= minImportance).Reverse().Take(count).Reverse();

        internal string DateOf(long tick)
        {
            var c = new SimClock(_sim.Clock.DaysPerSeason, tick);
            return $"Y{c.Year} {c.Season} {c.DayOfSeason}";
        }

        private void OnBirth(BirthEvent e)
        {
            string parents = e.Raiser != null ? $"{e.Mother.Label} and {e.Raiser.Label}" : e.Mother.Label;
            var hero = e.Children.FirstOrDefault(c => c.Namesake != null && e.NamedAfter == null);
            var gifted = e.Children.Where(c => c.IsGifted).ToList();
            string names = List(e.Children.Select((c, i) => i < e.Children.Count - 1 ? c.Name : c.FullName).ToList());
            string kind = e.Children[0].Species != e.Mother.Species ? $", {Article(e.Children[0].Species.Name)} {e.Children[0].Species.Name.ToLowerInvariant()}," : "";
            string more = (hero == null ? "" : $" {hero.Name} is named after {hero.Namesake}.") + (gifted.Count == 0 ? "" : $" {List(gifted.Select(c => c.Name).ToList())} {(gifted.Count == 1 ? "has" : "have")} the gift of magic.");
            Tell(e, $"{names}{kind} {(e.Children.Count == 1 ? "was" : "were")} born to {parents}{InPlace(e.Mother)}.{more}", more != "" ? 2 : 1, e.Mother.Position,
                e.Children.Concat(new[] { e.Mother, e.Raiser, e.NamedAfter }).Where(c => c != null).Select(c => new ChronicleRole(c!.Id)));
        }

        private void OnExtinct(ExtinctionEvent e)
        {
            string plural = e.Species.Plural.ToLowerInvariant();
            if (!e.HasKin) Tell(e, $"The last of the {plural} has perished. They are gone from the land.", 3, null);
            else if (e.Species.Parent == null) Tell(e, $"The last {e.Species.Name.ToLowerInvariant()} of the old kind has died. Only their changed descendants remain.", 3, null);
            else Tell(e, $"The last of the {plural} has perished. Only their cousins remain.", e.Species.IsSapient ? 3 : 2, null);
        }

        private void OnKindArose(KindAroseEvent e)
        {
            string plural = e.Kind.Plural.ToLowerInvariant(), parents = e.Kind.Parent!.Plural.ToLowerInvariant();
            Tell(e, e.Homeland != null
                ? $"The {parents} of {e.Homeland.Name} have lived so long {e.Shape.Life} that their children are no longer like other {parents}. They are {e.Shape.Look}, and people call them the {plural}."
                : $"Hunters speak of a new kind of {e.Kind.Root.Name.ToLowerInvariant()} {e.Shape.Haunt}. They call them {plural}.",
                e.Homeland != null ? 3 : 2, e.Homeland?.Center);
        }

        private static bool IsRare(SpeciesDefinition s) => !s.IsSapient && s.PopulationCap > 0 && s.PopulationCap <= 12;

        private void OnDied(CreatureDiedEvent e)
        {
            var c = e.Creature;
            bool isPerson = c.Species.IsSapient;
            if (!c.RaisedFrom.IsNone)
            {
                if (e.Killer != null) Tell(e, $"{c.Name} fell to {e.Killer.Label}{WhoWas(c, e.Killer)}.", 1, c.Position, e.Killer, _sim.FindCreature(c.RaisedFrom));
                return;
            }
            // Beasts die every day. Only the rare, the famous and those that were a danger to people are worth a line; the census counts the rest.
            if (!isPerson && !IsRare(c.Species) && c.Epithet == null && c.Renown <= 8f && !(c.Species.IsPredator && c.IsNamed && e.Killer?.Species.IsSapient == true)) return;
            string age = isPerson || IsRare(c.Species) ? (c.AgeYears(_sim.Clock) < 1f ? " less than a year old," : $" aged {(int)c.AgeYears(_sim.Clock)},") : "";
            var home = isPerson ? _sim.Settlements.Get(c.SettlementId) : null; // where they lived, which need not be where they died
            string who = isPerson
                ? $"{c.FullName}{(home == null ? "" : " of " + home.Name)}, {(c.Calling > Calling.Commoner ? "level " + c.Level + " " + c.Calling.ToString().ToLowerInvariant() : c.Species.Name.ToLowerInvariant())},{age}"
                : $"{c.Name} the {c.Species.Name.ToLowerInvariant()}{(age == "" ? "" : "," + age)}";
            int importance = IsRare(c.Species) || c.Renown > 8f || c.Epithet != null ? 3 : (c.Level >= 5 ? 2 : 1);
            string why = Why(c, e.Killer);
            var told = Tell(e, $"{who} {Fate(e.Cause)}{InWar(c, e.Killer)}{LeftBehind(c)}.{why}", importance, c.Position,
                new[] { new ChronicleRole(c.Id), new ChronicleRole(e.Killer?.Id ?? EntityId.None) }.Concat(isPerson ? Mourners(c) : Enumerable.Empty<ChronicleRole>()));
            if (!isPerson && e.Killer != null) _feat = new Feat(told, e.Killer, $"slew {c.Label}") { Why = why };
            if (_meaning.Dead == c && _meaning.Tick == e.Tick) Append(told, _meaning.Person!, _meaning.Ambition!);
        }

        // ---------------- Ambitions ----------------

        /// <summary>What a death meant for somebody's plans, if that was known before the death itself was told.</summary>
        [NonSerialized] private (Creature? Dead, long Tick, Creature? Person, Ambition? Ambition) _meaning;

        private void OnPlanStep(PlanStepEvent e)
        {
            // Whoever has bound the dead to come when they call has raised them before, as far as anyone is concerned.
            if (e.Step.Kind == PlanStepKind.BindDead && e.Step.State == PlanStepState.Done) IsFirstSpell(e.Person, SpellCatalog.RaiseDead);
            if (!(_ambitions.Step(e.Person, e.Ambition, e.Step, e.Other) is var (text, importance))) return;
            var a = e.Ambition;
            string? village = _sim.Settlements.Find(a.VillageId)?.Name;
            // A village that has made its choice has a new leader already.
            var choice = e.Step.Kind == PlanStepKind.Challenge ? JustTold(e.Tick, x => x.Topic == "LeaderChanged" && x.Place == village) : null;
            var death = e.Step.Kind == PlanStepKind.Duel && e.Other?.IsAlive == false ? JustTold(e.Tick, x => x.Topic == "CreatureDied" && x.Involves(e.Other.Id)) : null;
            if (choice != null) Retell(choice, $"{text} {choice.Text.Replace($"The people of {village} chose {e.Person.Label} as", $"They chose {e.Person.Name} as").Replace($"{e.Person.Label} leads {village} again", $"{e.Person.Name} leads them again")}", 3);
            else if (death != null) Retell(death, $"{death.Text} {text}", 3, "PlanStep");
            else Tell(e, text, importance, e.Person.Position, e.Person, e.Other).AlsoAbout(_sim, Behind(a));
        }

        /// <summary>Everybody who has something to do with an ambition: whom it is about, who leads the village, and who has helped, the last one first.</summary>
        private IEnumerable<EntityId> Behind(Ambition a)
            => a.Steps.Reverse().Select(s => s.With).Prepend(_sim.Settlements.Find(a.VillageId)?.LeaderId ?? EntityId.None).Concat(new[] { a.AboutId, a.PreyId, a.PersonId }).Where(id => !id.IsNone);

        private void OnAmbitionEnded(AmbitionEndedEvent e)
        {
            if (_ambitions.Ended(e.Person, e.Ambition) is var (text, importance))
            {
                // The peace itself has just been told, and this is how it came about.
                var peace = e.Ambition.Kind == AmbitionKind.MakePeace && e.Ambition.State == AmbitionState.Achieved ? JustTold(e.Tick, x => x.Topic == "Peace") : null;
                if (peace == null) { Tell(e, text, importance, e.Person.Position, e.Person).AlsoAbout(_sim, Behind(e.Ambition)); return; }
                Retell(peace, $"{peace.Text} {text}", 3);
                peace.Cast(_sim, peace.People.Prepend(new ChronicleRole(e.Person.Id))); // nobody has more to do with it
                return;
            }
            var dead = e.Ambition.State == AmbitionState.Died ? e.Person : _sim.FindCreature(e.Ambition.PersonId.IsNone ? e.Ambition.PreyId : e.Ambition.PersonId);
            if (dead == null) return;
            var death = JustTold(e.Tick, x => x.Topic == "CreatureDied" && x.People.Count > 0 && x.People[0].Who == dead.Id);
            if (death != null) Append(death, e.Person, e.Ambition);
            else _meaning = (dead, e.Tick, e.Person, e.Ambition);
        }

        /// <summary>One more sentence for the line about a death, also if it turns into the story of a feat.</summary>
        private void Append(ChronicleEntry death, Creature person, Ambition ambition)
        {
            if (!(_ambitions.AtDeath(person, ambition, death.Text) is string text)) return;
            if (_feat?.Entry == death) _feat.Why += " " + text;
            death.Retell($"{death.Text} {text}", 2, death.Topic);
            var people = death.People.ToList();
            if (!death.Involves(person.Id)) people.Add(new ChronicleRole(person.Id));
            death.Cast(_sim, people);
        }

        /// <summary>What the fight was about, as a sentence of its own.</summary>
        private string Why(Creature dead, Creature? killer) => killer != null && !killer.RaisedFrom.IsNone ? (WhoWas(killer, dead) is var was && was == "" ? "" : $" That had been{was.TrimStart(',')}.") : killer != null && _sim.Fights.Describe(dead, killer) is string why ? $" {why}." : "";

        /// <summary>For example ", their own father", if someone knew one of the dead that well.</summary>
        private string WhoWas(Creature bones, Creature toThem) => _sim.FindCreature(bones.RaisedFrom) is Creature was && Disposition.IsKin(was, toThem) ? $", their own {Kinship.WordFor(was, toThem)}" : "";

        private string InWar(Creature dead, Creature? killer)
            => killer != null && _sim.Fights.Find(killer.Id, dead.Id)?.Reason == FightReason.War ? $" in the war with {SettlementName(killer)}" : "";

        /// <summary>For example "was slain by Gorra Redmaw" or "died of plague".</summary>
        internal static string Fate(string cause)
        {
            if (cause == "childbirth") return "died in childbirth";
            if (cause == "crumbled to dust" || cause.StartsWith("unbound")) return cause;
            return cause.StartsWith("slain") || cause.StartsWith("burned") || cause.StartsWith("drained") || cause.StartsWith("turned") ? "was " + cause : "died of " + cause;
        }

        /// <summary>The closest family. In their story the death begins with what the dead one was to them.</summary>
        private IEnumerable<ChronicleRole> Mourners(Creature dead)
        {
            var adopted = dead.Relationships.All.Where(r => r.Bond == Bond.Kin).Select(r => _sim.Creatures.Get(r.Other)).OfType<Creature>()
                .Where(k => k.IsAlive && Kinship.WordFor(dead, k).StartsWith("foster"));
            return _sim.LivingKin(dead).Concat(adopted).Select(k => new ChronicleRole(k.Id, $"Their {Kinship.WordFor(dead, k)}, {{0}}"));
        }

        /// <summary>For example ", leaving Osia and two children".</summary>
        private string LeftBehind(Creature c)
        {
            if (!c.Species.IsSapient) return "";
            var partner = _sim.Creatures.Get(c.PartnerId);
            int children = c.Children.Count(id => _sim.Creatures.Get(id)?.IsAlive == true);
            var left = new List<string>();
            if (partner != null && partner.IsAlive) left.Add(partner.Name);
            if (children > 0) left.Add(children == 1 ? "one child" : NumberWords.Of(children) + " children");
            return left.Count == 0 ? "" : ", leaving " + List(left);
        }

        private void OnCalling(CallingEvent e)
        {
            int imp = CallingInfo.IsCaster(e.Calling) ? 2 : 1;
            Tell(e, $"{e.Creature.Label} came of age and became {Article(e.Calling.ToString())} {e.Calling.ToString().ToLowerInvariant()}{_sim.Motives.WhyCalled(e.Creature, e.Calling, e.WasGuided)}.", imp, e.Creature.Position, e.Creature);
        }

        private void OnLevel(LevelUpEvent e)
        {
            if (!e.Creature.IsNamed || !e.Creature.Species.IsSapient || e.Level % 5 != 0) return;
            string title = CallingInfo.Title(e.Creature.Calling, e.Level);
            Tell(e, $"{e.Creature.Label} reached level {e.Level}" + (title != e.Creature.Calling.ToString() ? $" and is hailed as {title}." : "."), 2, e.Creature.Position, e.Creature);
        }

        private void OnCollapsed(StructureCollapsedEvent e)
        {
            var s = e.Structure;
            var village = _sim.Settlements?.Get(s.SettlementId);
            if (e.Cause == "dragonfire") return; // that belongs to the story of the raid
            if (s.Kind == StructureKind.Farm || e.Cause == "decay" && village == null) return; // nobody was there to see it
            string where = village == null ? "" : " in " + village.Name;
            var namesake = _sim.Villages?.NamesakeOf(s.Id);
            if (namesake != null) Note(e.Tick, $"The {s.Spec.Name}{where} that was named after {namesake.Label} {(e.Cause == "decay" ? "had not been mended for years, and fell down" : $"was destroyed ({e.Cause})")}.", 2, s.Position);
            else Note(e.Tick, e.Cause == "decay" ? $"A {s.Spec.Name}{where} had not been mended for years, and fell down." : $"A {s.Spec.Name}{where} was destroyed ({e.Cause}).", 1, s.Position);
        }

        /// <summary>It is a scandal the first time. After that people know what to expect of someone.</summary>
        private void BrokenTaboo(Creature eater, Settlement village, string animal)
        {
            const string topic = "Taboo";
            if (_entries.Any(e => e.Topic == topic && e.Place == village.Name && e.Involves(eater.Id))) return;
            Add(new ChronicleEntry(_sim.Clock.Tick, DateOf(_sim.Clock.Tick), $"{eater.Label} scandalised {village.Name} by eating {animal}, which is forbidden there.", 2, eater.Position, topic, village.Name), new[] { new ChronicleRole(eater.Id) });
        }

        private void OnQuarrel(QuarrelEvent e)
        {
            string over = $"{e.A.Name} and {e.B.Name} quarrelled over {e.Cause}";
            bool again = _entries.Any(x => x.Topic == "Quarrel" && x.Text.StartsWith(over, StringComparison.Ordinal));
            Tell(e, e.Cause == "withheld grain" ? e.Detail + "." : again ? $"{e.A.Name} and {e.B.Name} quarrelled again over {e.Cause}." : $"{over}: {e.Detail}.", 2, e.Place);
        }

        private void OnBuilt(StructureBuiltEvent e)
        {
            var k = e.Structure.Kind;
            if (k == StructureKind.Hut || k == StructureKind.Farm || k == StructureKind.Campfire) return;
            Tell(e, $"{e.Builder.Label} built a {e.Structure.Spec.Name}{InPlace(e.Builder)}.", 1, e.Structure.Position, new[] { new ChronicleRole(e.Builder.Id) }, null, _sim.Settlements.Get(e.Builder.SettlementId)?.Name);
        }

        private void OnTradition(TraditionEvent e)
        {
            var t = e.Tradition;
            string story = t.Origin == null ? "" : ", " + t.Origin;
            if (e.Adopted) Tell(e, $"The people of {e.Settlement.Name} now {t.Custom.Describe()}{story}.", 2, e.Settlement.Center);
            else
            {
                string start = $"In {e.Settlement.Name} the old ways are fading: people no longer ", custom = t.Custom.Describe().Replace("will not eat", "refuse to eat");
                if (JustTold(e.Tick, x => x.Text.StartsWith(start, StringComparison.Ordinal)) is ChronicleEntry faded) Retell(faded, faded.Text.TrimEnd('.') + $", or {custom}.", 2);
                else Tell(e, start + custom + ".", 2, e.Settlement.Center);
            }
        }

        private void OnPact(PactEvent e)
        {
            string a = e.Actor.Name, b = e.Other.Name;
            string text = e.Change switch
            {
                PactChange.Allied => $"{a} and {b} swore an alliance{_sim.Motives.WhyAllied(e.Actor, e.Other)}.",
                PactChange.AllyForsaken => $"{e.Leader.Label} of {a} ignored a call for help. The alliance with {b} is over.",
                PactChange.TributeAccepted => $"{e.Leader.Label} of {a} demanded tribute from {b}, and {b} agreed to pay.",
                PactChange.TributeRefused => $"{e.Leader.Label} of {a} demanded tribute from {b}, and was refused.",
                _ => $"Under {e.Leader.Label}, {a} stopped paying tribute to {b}.",
            };
            Tell(e, text, e.Change == PactChange.TributeRefused ? 2 : 3, e.Actor.Center, Were(new[] { e.Leader.Id }, $"gave their word for {a}"));
        }

        private void OnTraded(CaravanTradedEvent e)
        {
            string home = e.Home.Name, host = e.Host.Name, given = List(e.Given), got = List(e.Received);
            if (e.Caravan.IsRelief) Tell(e, $"{e.Master.Label} brought food from {home} to {host}, where people were starving.", 2, e.Host.Center, Led(e.Master).Concat(Were(e.Caravan.Members.Where(id => id != e.Master.Id), "helped to bring it")), null, host);
            else if (e.ShortChanged) Tell(e, $"Traders from {home} brought {given} to {host} and were sent away with {(e.Received.Count == 0 ? "nothing" : "far less than it was worth")}.", 2, e.Host.Center, Were(e.Caravan.Members, "was one of them"));
            else if (e.IsFirst) Tell(e, _sim.Phrases.Pick("first caravan", $"The first caravan from {home} came to {host}, led by {e.Master.Label}. It swapped {given} for {got}.",
                $"{e.Master.Label} led the first caravan that ever went from {home} to {host}. It took {given} there and brought back {got}.",
                $"People in {host} came out of their houses to look at the first caravan from {home}. {e.Master.Label} swapped {given} for {got}.",
                $"{home} sent its first caravan to {host}, with {e.Master.Label} in front. They gave {given} and got {got} for it."), 3, e.Host.Center, Led(e.Master), null, host);
            else Tell(e, $"{e.Master.Label} of {home} swapped {given} for {got} in {host}.", 1, e.Host.Center, Led(e.Master), null, host);
        }

        private void OnRoad(RoadEvent e)
        {
            string between = $"between {e.A?.Name ?? "a ruined village"} and {e.B?.Name ?? "a ruined village"}";
            Tell(e, e.Opened ? _sim.Phrases.Pick("road", $"So many caravans have passed {between} that they have worn a road. People call it {e.Route.Name}.",
                    $"There is a road {between} now. Nobody built it, the caravans did, and people call it {e.Route.Name}.", $"The path {between} has become a road, from all the caravans that use it. It is called {e.Route.Name}.")
                : $"Nobody travels {e.Route.Name} {between} any more, and grass has grown over it.", 3, e.A?.Center);
        }

        private void OnRobbery(RobberyEvent e)
        {
            string gang = Capitalise(e.Gang.Name), where = OnRoute(e.Gang.Route), who = $"a caravan from {e.Home.Name}";
            int dead = e.CaravanDead + e.BanditDead;
            string cost = dead == 0 ? "" : $" {(dead == 1 ? "One person" : Capitalise(NumberWords.Of(dead)) + " people")} died.";
            var there = Were(e.Gang.Members, "was one of the robbers").Concat(Were(e.Caravan.Members, "was with the caravan"));
            if (!e.Fought) Tell(e, _sim.Phrases.Pick("robbery", $"{gang} stopped {who} {where} and took everything it carried. Nobody dared to resist.", $"{Capitalise(who)} met {e.Gang.Name} {where}, and handed over everything without a fight.",
                $"{gang} were waiting for {who} {where}. Nobody was hurt, but the goods are gone."), 2, e.Place, there, null, e.Gang.Name);
            else if (e.Succeeded) Tell(e, $"{gang} overpowered {who} {where} and made off with its goods.{cost}", 3, e.Place, there);
            else Tell(e, $"{Capitalise(who)} fought off {e.Gang.Name} {where}.{cost}", 3, e.Place, there);
        }

        private string OnRoute(Trade.TradeRoute r)
            => "on " + (r.Name ?? $"the way between {_sim.Settlements.Find(r.A)?.Name} and {_sim.Settlements.Find(r.B)?.Name}");

        private static string Ware(FantasySim.Economy.Good g) => g == FantasySim.Economy.StandardGoods.Food ? "fishing" : g.Name;
        private static bool IsPlural(FantasySim.Economy.Good g) => g.Name.EndsWith("s");
        private static string Times(float n) => n < 3.5f ? "three times" : n < 4.5f ? "four times" : "five times";

        private static string List(IReadOnlyList<FantasySim.Economy.Lot> lots)
        {
            var names = lots.Select(l => l.Good.Name).Take(3).ToList();
            return names.Count == 0 ? "nothing" : List(names);
        }

        private static string Article(string noun) => "aeiou".IndexOf(char.ToLowerInvariant(noun[0])) >= 0 ? "an" : "a";

        private static string List(IReadOnlyList<string> names)
        {
            return names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
        }

        /// <summary>An ordinary feast is only news the first time. What happened at one is told by <see cref="VillageStories"/>.</summary>
        private void OnRite(RiteHeldEvent e)
        {
            if (!e.Gathering.IsFirst) return;
            string village = e.Settlement.Name, first = $"{village} held its first {e.Gathering.Rite.Subject}";
            Tell(e, $"{first}. {Capitalise(NumberWords.Of(e.Gathering.Attendance))} people came.", 1, e.Settlement.Center, Enumerable.Empty<ChronicleRole>(), null, village);
        }

        private void OnPrayer(PrayerEvent e)
        {
            string wish = Prayer.Describe(e.Prayer.Kind), place = e.Settlement.Name;
            if (e.Outcome == PrayerOutcome.Asked && _entries.Any(x => e.Tick - x.Tick < 2 * _sim.Clock.TicksPerYear && x.Text == $"The people of {place} are praying for {wish}.")) return;
            switch (e.Outcome)
            {
                case PrayerOutcome.Asked: Tell(e, $"The people of {place} are praying for {wish}.", 2, e.Settlement.Center); break;
                case PrayerOutcome.AnsweredByGods: Tell(e, $"The gods answered the prayers of {place} for {wish}.", 3, e.Settlement.Center); break;
                case PrayerOutcome.AnsweredByChance: Tell(e, $"The troubles of {place} passed, and many thanked the gods for {wish}.", 1, e.Settlement.Center); break;
                default: Tell(e, $"{place} prayed for {wish}, and no answer came.", 2, e.Settlement.Center); break;
            }
        }

        private readonly Dictionary<EntityId, HashSet<string>> _firstSpells = new Dictionary<EntityId, HashSet<string>>();

        private void OnSpell(SpellCastEvent e)
        {
            if (e.Outcome != Magic.CastOutcome.Success) return;
            if (IsFirstSpell(e.Caster, e.Spell)) Tell(e, $"{e.Caster.Label} cast {e.Spell.Name} for the first time.", 1, e.Location, e.Caster);
        }

        /// <summary>True only once for every spell that someone knows.</summary>
        private bool IsFirstSpell(Creature caster, SpellDefinition spell)
        {
            if (!_firstSpells.TryGetValue(caster.Id, out var set)) _firstSpells[caster.Id] = set = new HashSet<string>();
            return set.Add(spell.Id);
        }

        private string InPlace(Creature c)
        {
            var s = _sim.Settlements.Get(c.SettlementId);
            return s != null ? " in " + s.Name : "";
        }

        private string SettlementName(Creature c) => _sim.Settlements.Get(c.SettlementId)?.Name ?? "the wilds";

        private string Describe(GridPoint p)
        {
            var s = _sim.Settlements.All.OrderBy(x => x.Center.StepsTo(p)).FirstOrDefault();
            if (s != null && s.Center.StepsTo(p) < 15) return s.Name;
            return $"the {_sim.World.Map[p].Terrain.ToString().ToLowerInvariant()} at {p}";
        }

        private string SpeciesAdj(string id) => _sim.Species.TryGet(id)?.Name.ToLowerInvariant() ?? id;

        private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
