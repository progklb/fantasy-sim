using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Legends;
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
    /// <summary>One line of history.</summary>
    public sealed class ChronicleEntry
    {
        public long Tick { get; }
        public string Date { get; }
        public string Text { get; }
        /// <summary>1 = minor, 2 = notable, 3 = legendary.</summary>
        public int Importance { get; }
        public GridPoint? Location { get; }

        public ChronicleEntry(long tick, string date, string text, int importance, GridPoint? location)
        {
            Tick = tick; Date = date; Text = text; Importance = importance; Location = location;
        }

        public override string ToString() => $"[{Date}] {Text}";
    }

    /// <summary>
    /// Turns raw simulation events into a readable history of the world: births of heroes, deaths, feuds,
    /// the founding of villages, dragons, plagues and the acts of gods.
    /// </summary>
    public sealed class Chronicle
    {
        private readonly Simulation _sim;
        private readonly LinkedList<ChronicleEntry> _entries = new LinkedList<ChronicleEntry>();
        private readonly int _capacity;

        public event Action<ChronicleEntry>? EntryAdded;

        public IEnumerable<ChronicleEntry> Entries => _entries;
        public int Count => _entries.Count;

        internal Chronicle(Simulation sim, int capacity)
        {
            _sim = sim;
            _capacity = capacity;
            var bus = sim.Events;
            bus.Subscribe<BirthEvent>(OnBirth);
            bus.Subscribe<CreatureBornEvent>(e => { if (IsRare(e.Child.Species)) Note(e.Tick, $"A {e.Child.Species.Name.ToLowerInvariant()} named {e.Child.Name} was born to {e.Mother.Name}.", 3, e.Child.Position); });
            bus.Subscribe<FamilyMomentEvent>(e => Note(e.Tick, Capitalise(e.Story) + ".", e.Importance, e.Location));
            bus.Subscribe<CreatureDiedEvent>(OnDied);
            bus.Subscribe<PartnershipEvent>(e => Note(e.Tick, $"{e.A.Label} and {e.B.Label} became partners.", 1, e.A.Position));
            bus.Subscribe<CallingEvent>(OnCalling);
            bus.Subscribe<LevelUpEvent>(OnLevel);
            bus.Subscribe<EpithetEvent>(e => Note(e.Tick, $"{e.Creature.Name} {e.Creature.FamilyName} {e.Reason} and is now known as {e.Creature.FullName}.", 3, e.Creature.Position));
            bus.Subscribe<SettlementFoundedEvent>(e => Note(e.Tick,
                $"The {SpeciesAdj(e.Settlement.SpeciesId)} village of {e.Settlement.Name} was founded" + (e.Founder != null ? $" by {e.Founder.Label}" : "")
                + (sim.Settlements?.Find(e.Settlement.ParentId) is Settlement parent ? $", who led settlers out of {parent.Name}." : "."), 3, e.Settlement.Center));
            bus.Subscribe<SettlementAbandonedEvent>(e => Note(e.Tick, $"{e.Settlement.Name} was abandoned. At its height it was home to {e.Settlement.PeakPopulation}.", 3, e.Settlement.Center));
            bus.Subscribe<LeaderChangedEvent>(e => Note(e.Tick, $"{e.Leader.Label} became the leader of {e.Settlement.Name}.", 2, e.Settlement.Center));
            bus.Subscribe<ExtinctionEvent>(OnExtinct);
            bus.Subscribe<KindAroseEvent>(OnKindArose);
            bus.Subscribe<CreatureArrivedEvent>(e => Note(e.Tick, Capitalise(e.How) + ".", 2, e.Creature.Position));
            bus.Subscribe<OutbreakEvent>(e => Note(e.Tick, $"Plague broke out! {e.PatientZero.Label} of {SettlementName(e.PatientZero)} fell ill first.", 3, e.PatientZero.Position));
            bus.Subscribe<DivineActEvent>(e => Note(e.Tick, e.Description, 3, e.Location));
            bus.Subscribe<StructureBuiltEvent>(OnBuilt);
            bus.Subscribe<StructureCollapsedEvent>(e => { if (e.Structure.Kind != StructureKind.Farm) Note(e.Tick, $"A {e.Structure.Spec.Name} collapsed ({e.Cause}).", 1, e.Structure.Position); });
            bus.Subscribe<FireStartedEvent>(e => Note(e.Tick, $"A wildfire started near {Describe(e.Position)} ({e.Cause}).", 2, e.Position));
            bus.Subscribe<FireBurnedOutEvent>(e => { if (e.TilesBurned > 10) Note(e.Tick, $"The wildfire burned out after consuming {e.TilesBurned} acres.", 2, null); });
            bus.Subscribe<SpellCastEvent>(OnSpell);
            bus.Subscribe<TraditionEvent>(OnTradition);
            bus.Subscribe<RiteHeldEvent>(OnRite);
            bus.Subscribe<CultFoundedEvent>(e => Note(e.Tick,
                $"{e.Prophet.Label}{InPlace(e.Prophet)} began to preach {(e.Cult.Stance == Stance.Worship ? "the glory of the gods" : "against the gods")} and founded {e.Cult.Name}. Its followers {e.Cult.Tenet.Describe()}.", 3, e.Prophet.Position));
            bus.Subscribe<ProphetSucceededEvent>(e => Note(e.Tick, $"{e.Successor.Label} took up the leadership of {e.Cult.Name}.", 2, e.Successor.Position));
            bus.Subscribe<CultForgottenEvent>(e => Note(e.Tick, $"{Capitalise(e.Cult.Name)} {(e.Cult.PeakMembers > 1 ? $"faded away. At its height it had {e.Cult.PeakMembers} followers" : "ended without winning a single follower")}.", 2, null));
            bus.Subscribe<PrayerEvent>(OnPrayer);
            bus.Subscribe<SchismEvent>(e => Note(e.Tick,
                $"{e.People} people, followers of {e.Cult.Name} and their families, left {e.From.Name} to {(e.Cult.Stance == Stance.Worship ? "worship in peace" : "live without gods")}, and founded {e.To.Name}.", 3, e.From.Center));
            bus.Subscribe<ArtifactEvent>(e => Note(e.Tick, Capitalise(e.Story) + ".", e.Change == ArtifactChange.Given || e.Change == ArtifactChange.Enshrined ? 2 : 3, e.Location));
            bus.Subscribe<MagicRevealedEvent>(e => Note(e.Tick, Capitalise(e.Story) + ".", 3, e.Location));
            bus.Subscribe<MagicMomentEvent>(e => Note(e.Tick, Capitalise(e.Story) + ".", e.Importance, e.Location));
            bus.Subscribe<MadnessEvent>(e => Note(e.Tick, Capitalise(e.Story) + ".", e.Stage == 1 ? 2 : 3, e.Creature.Position));
            bus.Subscribe<QuestBegunEvent>(e => Note(e.Tick, $"{e.Hero.Label} of {SettlementName(e.Hero)} set out to find {e.Artifact.Name}{(e.Guardian == null ? "" : $", in the keeping of {e.Guardian.Name} the {e.Guardian.Species.Name.ToLowerInvariant()}")}.", 2, e.Hero.Position));
            bus.Subscribe<HeistPlannedEvent>(e => Note(e.Tick, $"{e.Thief.Label} of {SettlementName(e.Thief)} set out for {e.Target.Name} to {(e.IsReclaiming ? "bring back" : "steal")} {e.Artifact.Name}.", 2, e.Thief.Position));
            bus.Subscribe<LegendBornEvent>(e => Note(e.Tick, $"The tale of how {e.Tale.Told} is now told in {e.Tale.KnownBy.Count} villages.", 3, null));
            bus.Subscribe<TaleGrewEvent>(e => Note(e.Tick, $"In {e.Settlement.Name} they now say that {e.Tale.Told}. In truth, {e.Tale.Hero} {e.Tale.TruePhrase}.", 2, e.Settlement.Center));
            bus.Subscribe<TaleTwistedEvent>(OnTaleTwisted);
            bus.Subscribe<PactEvent>(OnPact);
            bus.Subscribe<WarDeclaredEvent>(e => Note(e.Tick, e.War.WasBetrayal
                ? $"{e.Leader.Label} of {e.Attacker.Name} betrayed {e.Defender.Name}, a sworn ally, over {e.War.Cause}. It is war."
                : $"{e.Leader.Label} led {e.Attacker.Name} to war against {e.Defender.Name} over {e.War.Cause}.", 3, e.Attacker.Center));
            bus.Subscribe<WarJoinedEvent>(e => Note(e.Tick, $"{e.Helper.Name} joined the war against {e.Enemy.Name} out of friendship with {e.Friend.Name}.", 3, e.Helper.Center));
            bus.Subscribe<WarbandMarchedEvent>(e => Note(e.Tick, $"{e.Captain.Label} marched from {e.From.Name} on {e.To.Name} at the head of {e.Band.StartingSize - 1} fighters.", 2, e.From.Center));
            bus.Subscribe<BattleEvent>(OnBattle);
            bus.Subscribe<PeaceEvent>(OnPeace);
            bus.Subscribe<QuarrelEvent>(e => Note(e.Tick, e.Cause == "withheld grain" ? e.Detail + "." : $"{e.A.Name} and {e.B.Name} quarrelled over {e.Cause}: {e.Detail}.", 2, e.Place));
            bus.Subscribe<SpecialityEvent>(e => Note(e.Tick, $"{e.Settlement.Name} has become known for its {Ware(e.Good)}.", 2, e.Settlement.Center));
            bus.Subscribe<ShortageEvent>(e => Note(e.Tick, $"{Capitalise(e.Good.Name)} {(IsPlural(e.Good) ? "are" : "is")} scarce in {e.Settlement.Name}, and worth {Times(e.Dearness)} the usual price.", 2, e.Settlement.Center));
            bus.Subscribe<VeinExhaustedEvent>(e => Note(e.Tick, $"The miners of {e.Settlement.Name} have dug the last ore out of a vein that fed their forges.", 2, e.Place));
            bus.Subscribe<CaravanDepartedEvent>(e => Note(e.Tick, e.Caravan.IsRelief
                ? $"{e.Home.Name} sent food to its hungry neighbours in {e.Host.Name}, with {e.Master.Label} leading the way."
                : $"{e.Master.Label} left {e.Home.Name} for {e.Host.Name} with a load of {List(e.Caravan.Plan.Exports)}.", e.Caravan.IsRelief ? 2 : 1, e.Home.Center));
            bus.Subscribe<CaravanTradedEvent>(OnTraded);
            bus.Subscribe<CaravanLostEvent>(e => Note(e.Tick, $"The caravan that left {e.Home.Name}{(e.Host == null ? "" : " for " + e.Host.Name)} never came home.", 3, e.Home.Center));
            bus.Subscribe<RoadEvent>(OnRoad);
            bus.Subscribe<GangFormedEvent>(e => Note(e.Tick, $"{e.Leader.Label} and {e.Gang.Members.Count - 1} others{(e.Origin == null ? "" : " turned their backs on " + e.Origin.Name + " and")} took to robbery {OnRoute(e.Route)}. They call themselves {e.Gang.Name}.", 3, e.Gang.Hideout));
            bus.Subscribe<RobberyEvent>(OnRobbery);
            bus.Subscribe<GangBrokenEvent>(e => Note(e.Tick, e.Beaten ? $"{Capitalise(e.Gang.Name)} {OnRoute(e.Gang.Route)} were broken for good."
                : $"{Capitalise(e.Gang.Name)} went their separate ways{(e.Gang.Robberies == 0 ? " without robbing a single caravan" : "")}.", e.Beaten || e.Gang.Robberies > 1 ? 3 : e.Gang.Robberies == 1 ? 2 : 1, e.Gang.Hideout));
            bus.Subscribe<NewYearEvent>(e => Note(e.Tick, $"Year {e.Year} begins. {_sim.Census.Summary()}", 2, null));
        }

        private void OnTaleTwisted(TaleTwistedEvent e)
        {
            if (e.Upset == null) return;
            var t = e.Tale;
            string claim = $"As {e.Teller.Label} tells it in {e.Settlement.Name}, {t.Told}.", truth = $"In truth, {t.Hero} {t.TruePhrase}.";
            string mood = (t.TrueMotive.Honour() - t.ToldMotive.Honour()) switch { >= 3 => "is furious", 2 => "is angry", _ => "is not amused" };
            string reaction = !e.Shamed ? $"{e.Upset.Label} is sick of hearing it." : $"{e.Upset.Label}{(e.Upset.Id == t.HeroId ? "" : ", who is family,")} {mood}.";
            Note(e.Tick, $"{claim} {truth} {reaction}", 2, e.Settlement.Center);
        }

        /// <summary>Adds a free-form entry (systems and divine commands use this).</summary>
        public void Note(long tick, string text, int importance, GridPoint? location)
        {
            var entry = new ChronicleEntry(tick, DateOf(tick), text, importance, location);
            _entries.AddLast(entry);
            while (_entries.Count > _capacity) _entries.RemoveFirst();
            EntryAdded?.Invoke(entry);
        }

        public IEnumerable<ChronicleEntry> Recent(int count, int minImportance = 1)
            => _entries.Where(e => e.Importance >= minImportance).Reverse().Take(count).Reverse();

        private string DateOf(long tick)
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
            Note(e.Tick, $"{names}{kind} {(e.Children.Count == 1 ? "was" : "were")} born to {parents}{InPlace(e.Mother)}.{more}", more != "" ? 2 : 1, e.Mother.Position);
        }

        private void OnExtinct(ExtinctionEvent e)
        {
            string plural = e.Species.Plural.ToLowerInvariant();
            if (!e.HasKin) Note(e.Tick, $"The last of the {plural} has perished. They are gone from the land.", 3, null);
            else if (e.Species.Parent == null) Note(e.Tick, $"The last {e.Species.Name.ToLowerInvariant()} of the old kind has died. Only their changed descendants remain.", 3, null);
            else Note(e.Tick, $"The last of the {plural} has perished. Only their cousins remain.", e.Species.IsSapient ? 3 : 2, null);
        }

        private void OnKindArose(KindAroseEvent e)
        {
            string plural = e.Kind.Plural.ToLowerInvariant(), parents = e.Kind.Parent!.Plural.ToLowerInvariant();
            Note(e.Tick, e.Homeland != null
                ? $"The {parents} of {e.Homeland.Name} have lived so long {e.Shape.Life} that their children are no longer like other {parents}. They are {e.Shape.Look}, and people call them the {plural}."
                : $"Hunters speak of a new kind of {e.Kind.Root.Name.ToLowerInvariant()} {e.Shape.Haunt}. They call them {plural}.",
                e.Homeland != null ? 3 : 2, e.Homeland?.Center);
        }

        private static bool IsRare(SpeciesDefinition s) => !s.IsSapient && s.PopulationCap > 0 && s.PopulationCap <= 12;

        private void OnDied(CreatureDiedEvent e)
        {
            var c = e.Creature;
            bool isPerson = c.Species.IsSapient;
            // Beasts die every day. Only the rare, the famous and those that were a danger to people are worth a line; the census counts the rest.
            if (!isPerson && !IsRare(c.Species) && c.Epithet == null && c.Renown <= 8f && !(c.Species.IsPredator && c.IsNamed && e.Killer?.Species.IsSapient == true)) return;
            string age = $" aged {c.AgeYears(_sim.Clock):0}";
            string who = isPerson
                ? $"{c.FullName}, {(c.Calling > Calling.Commoner ? "level " + c.Level + " " + c.Calling.ToString().ToLowerInvariant() : c.Species.Name.ToLowerInvariant())},"
                : $"{c.Name} the {c.Species.Name.ToLowerInvariant()}";
            int importance = IsRare(c.Species) || c.Renown > 8f || c.Epithet != null ? 3 : (c.Level >= 5 ? 2 : 1);
            Note(e.Tick, $"{who} {Fate(e.Cause)}{(isPerson || IsRare(c.Species) ? age : "")}{InPlace(c)}{LeftBehind(c)}.", importance, c.Position);
        }

        /// <summary>For example "was slain by Gorra Redmaw" or "died of plague".</summary>
        internal static string Fate(string cause)
        {
            if (cause == "childbirth") return "died in childbirth";
            if (cause == "crumbled to dust" || cause.StartsWith("unbound")) return cause;
            return cause.StartsWith("slain") || cause.StartsWith("burned") || cause.StartsWith("drained") || cause.StartsWith("turned") ? "was " + cause : "died of " + cause;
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
            Note(e.Tick, $"{e.Creature.Label} came of age and became {Article(e.Calling.ToString())} {e.Calling.ToString().ToLowerInvariant()}.", imp, e.Creature.Position);
        }

        private void OnLevel(LevelUpEvent e)
        {
            if (!e.Creature.IsNamed || e.Level % 5 != 0) return;
            string title = CallingInfo.Title(e.Creature.Calling, e.Level);
            Note(e.Tick, $"{e.Creature.Label} reached level {e.Level}" + (title != e.Creature.Calling.ToString() ? $" and is hailed as {title}." : "."), 2, e.Creature.Position);
        }

        private void OnBuilt(StructureBuiltEvent e)
        {
            var k = e.Structure.Kind;
            if (k == StructureKind.Hut || k == StructureKind.Farm || k == StructureKind.Campfire) return;
            Note(e.Tick, $"{e.Builder.Label} completed a {e.Structure.Spec.Name}{InPlace(e.Builder)}.", 2, e.Structure.Position);
        }

        private void OnTradition(TraditionEvent e)
        {
            var t = e.Tradition;
            string story = t.Origin == null ? "" : ", " + t.Origin;
            if (e.Adopted) Note(e.Tick, $"The people of {e.Settlement.Name} now {t.Custom.Describe()}{story}.", 2, e.Settlement.Center);
            else Note(e.Tick, $"In {e.Settlement.Name} the old ways are fading: people no longer {t.Custom.Describe().Replace("will not eat", "refuse to eat")}.", 2, e.Settlement.Center);
        }

        private void OnPact(PactEvent e)
        {
            string a = e.Actor.Name, b = e.Other.Name;
            string text = e.Change switch
            {
                PactChange.Allied => $"{a} and {b} swore an alliance.",
                PactChange.AllyForsaken => $"{e.Leader.Label} of {a} ignored a call for help. The alliance with {b} is over.",
                PactChange.TributeAccepted => $"{e.Leader.Label} of {a} demanded tribute from {b}, and {b} agreed to pay.",
                PactChange.TributeRefused => $"{e.Leader.Label} of {a} demanded tribute from {b}, and was refused.",
                _ => $"Under {e.Leader.Label}, {a} stopped paying tribute to {b}.",
            };
            Note(e.Tick, text, e.Change == PactChange.TributeRefused ? 2 : 3, e.Actor.Center);
        }

        private void OnBattle(BattleEvent e)
        {
            string result = e.AttackersWon
                ? e.Band.Resisted ? $"The warband of {e.Attacker.Name} fought its way into {e.Defender.Name} and sacked it"
                    : $"The people of {e.Defender.Name} fled before the warband of {e.Attacker.Name}, which plundered their stores"
                : $"{e.Defender.Name} drove off the warband of {e.Attacker.Name}";
            int dead = e.Band.Losses + e.Band.EnemyLosses;
            string cost = dead == 0 ? " without a death on either side" : $". {(dead == 1 ? "One" : dead.ToString())} died, {e.Band.Losses} of the attackers and {e.Band.EnemyLosses} of the defenders";
            Note(e.Tick, result + cost + ".", 3, e.Defender.Center);
        }

        private void OnPeace(PeaceEvent e)
        {
            int dead = e.War.AttackerLosses + e.War.DefenderLosses;
            string toll = dead == 0 ? "No one had died" : dead == 1 ? "One person had died" : $"{dead} people had died";
            string terms = e.Winner == null ? "with nothing settled"
                : $"with {e.Winner.Name} victorious{(e.WithTribute ? $" and {(e.Winner == e.Attacker ? e.Defender : e.Attacker).Name} paying tribute" : "")}";
            Note(e.Tick, $"{e.Attacker.Name} and {e.Defender.Name} made peace, {terms}. {toll}.", 3, e.Defender.Center);
        }

        private void OnTraded(CaravanTradedEvent e)
        {
            string home = e.Home.Name, host = e.Host.Name, given = List(e.Given), got = List(e.Received);
            if (e.Caravan.IsRelief) Note(e.Tick, $"Food from {home} reached {host} in its hour of need. It will not be forgotten there.", 3, e.Host.Center);
            else if (e.ShortChanged) Note(e.Tick, $"Traders from {home} brought {given} to {host} and were sent away with {(e.Received.Count == 0 ? "nothing" : "far less than it was worth")}.", 2, e.Host.Center);
            else if (e.IsFirst) Note(e.Tick, $"The first caravan from {home} came to {host}, led by {e.Master.Label}. It swapped {given} for {got}.", 3, e.Host.Center);
            else Note(e.Tick, $"{e.Master.Label} of {home} swapped {given} for {got} in {host}.", 1, e.Host.Center);
        }

        private void OnRoad(RoadEvent e)
        {
            string between = $"between {e.A?.Name ?? "a ruined village"} and {e.B?.Name ?? "a ruined village"}";
            Note(e.Tick, e.Opened ? $"So many caravans have passed {between} that they have worn a road. People call it {e.Route.Name}."
                : $"Nobody travels {e.Route.Name} {between} any more, and grass has grown over it.", 3, e.A?.Center);
        }

        private void OnRobbery(RobberyEvent e)
        {
            string gang = Capitalise(e.Gang.Name), where = OnRoute(e.Gang.Route), who = $"a caravan from {e.Home.Name}";
            int dead = e.CaravanDead + e.BanditDead;
            string cost = dead == 0 ? "" : $" {(dead == 1 ? "One person" : dead + " people")} died.";
            if (!e.Fought) Note(e.Tick, $"{gang} stopped {who} {where} and took everything it carried. Nobody dared to resist.", 2, e.Place);
            else if (e.Succeeded) Note(e.Tick, $"{gang} overpowered {who} {where} and made off with its goods.{cost}", 3, e.Place);
            else Note(e.Tick, $"{Capitalise(who)} fought off {e.Gang.Name} {where}.{cost}", 3, e.Place);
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

        private void OnRite(RiteHeldEvent e)
            => Note(e.Tick, $"{e.Gathering.Attendance} people of {e.Settlement.Name} gathered for the {e.Gathering.Rite.Subject}.", 1, e.Settlement.Center);

        private void OnPrayer(PrayerEvent e)
        {
            string wish = Prayer.Describe(e.Prayer.Kind), place = e.Settlement.Name;
            switch (e.Outcome)
            {
                case PrayerOutcome.Asked: Note(e.Tick, $"The people of {place} are praying for {wish}.", 2, e.Settlement.Center); break;
                case PrayerOutcome.AnsweredByGods: Note(e.Tick, $"The gods answered the prayers of {place} for {wish}.", 3, e.Settlement.Center); break;
                case PrayerOutcome.AnsweredByChance: Note(e.Tick, $"The troubles of {place} passed, and many thanked the gods for {wish}.", 1, e.Settlement.Center); break;
                default: Note(e.Tick, $"{place} prayed for {wish}, and no answer came.", 2, e.Settlement.Center); break;
            }
        }

        private readonly Dictionary<EntityId, HashSet<string>> _firstSpells = new Dictionary<EntityId, HashSet<string>>();

        private void OnSpell(SpellCastEvent e)
        {
            if (e.Outcome != Magic.CastOutcome.Success) return;
            if (!_firstSpells.TryGetValue(e.Caster.Id, out var set)) { set = new HashSet<string>(); _firstSpells[e.Caster.Id] = set; }
            if (!set.Add(e.Spell.Id)) return;
            Note(e.Tick, $"{e.Caster.Label} cast {e.Spell.Name} for the first time.", 1, e.Location);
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
