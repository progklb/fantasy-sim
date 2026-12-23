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
            bus.Subscribe<CreatureBornEvent>(e => { if (IsRare(e.Child.Species)) Tell(e, $"A {e.Child.Species.Name.ToLowerInvariant()} named {e.Child.Name} was born to {e.Mother.Name}.", 3, e.Child.Position); });
            bus.Subscribe<FamilyMomentEvent>(e => Tell(e, Capitalise(e.Story) + ".", e.Importance, e.Location, e.Person));
            bus.Subscribe<CreatureDiedEvent>(OnDied);
            bus.Subscribe<PartnershipEvent>(e => Tell(e, $"{e.A.Label} and {e.B.Label} became partners.", 1, e.A.Position, e.A, e.B));
            bus.Subscribe<CallingEvent>(OnCalling);
            bus.Subscribe<LevelUpEvent>(OnLevel);
            bus.Subscribe<EpithetEvent>(e => Tell(e, $"{(e.Creature.Name + " " + e.Creature.FamilyName).TrimEnd()} {e.Reason} and is now known as {e.Creature.FullName}.", 3, e.Creature.Position, e.Creature));
            bus.Subscribe<SettlementFoundedEvent>(e => Tell(e,
                $"The {SpeciesAdj(e.Settlement.SpeciesId)} village of {e.Settlement.Name} was founded" + (e.Founder != null ? $" by {e.Founder.Label}" : "")
                + (sim.Settlements?.Find(e.Settlement.ParentId) is Settlement parent ? $", who led settlers out of {parent.Name}." : "."), 3, e.Settlement.Center, e.Founder));
            bus.Subscribe<SettlementAbandonedEvent>(e => Tell(e, $"{e.Settlement.Name} was abandoned. At its height it was home to {e.Settlement.PeakPopulation}.", 3, e.Settlement.Center));
            bus.Subscribe<LeaderChangedEvent>(e => Tell(e, $"{e.Leader.Label} became the leader of {e.Settlement.Name}.", 2, e.Settlement.Center, e.Leader));
            bus.Subscribe<ExtinctionEvent>(OnExtinct);
            bus.Subscribe<KindAroseEvent>(OnKindArose);
            bus.Subscribe<CreatureArrivedEvent>(e => Tell(e, Capitalise(e.How) + ".", 2, e.Creature.Position, e.Creature));
            bus.Subscribe<OutbreakEvent>(e => Tell(e, $"Plague broke out! {e.PatientZero.Label} of {SettlementName(e.PatientZero)} fell ill first.", 3, e.PatientZero.Position, e.PatientZero));
            bus.Subscribe<DivineActEvent>(e => Tell(e, e.Description, 3, e.Location));
            bus.Subscribe<StructureBuiltEvent>(OnBuilt);
            bus.Subscribe<StructureCollapsedEvent>(e => { if (e.Structure.Kind != StructureKind.Farm) Note(e.Tick, $"A {e.Structure.Spec.Name} collapsed ({e.Cause}).", 1, e.Structure.Position); });
            bus.Subscribe<FireStartedEvent>(e => Note(e.Tick, $"A wildfire started near {Describe(e.Position)} ({e.Cause}).", 2, e.Position));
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
                $"{e.People} people, followers of {e.Cult.Name} and their families, left {e.From.Name} to {(e.Cult.Stance == Stance.Worship ? "worship in peace" : "live without gods")}, and founded {e.To.Name}.", 3, e.From.Center));
            bus.Subscribe<ArtifactEvent>(e => Tell(e, Capitalise(e.Story) + ".", e.Change == ArtifactChange.Given || e.Change == ArtifactChange.Enshrined ? 2 : 3, e.Location, e.Bearer));
            bus.Subscribe<MagicRevealedEvent>(e => Tell(e, Capitalise(e.Story) + ".", 3, e.Location, e.Bearer));
            bus.Subscribe<MagicMomentEvent>(e => Tell(e, Capitalise(e.Story) + ".", e.Importance, e.Location, e.Bearer));
            bus.Subscribe<MadnessEvent>(e => Tell(e, Capitalise(e.Story) + ".", e.Stage == 1 ? 2 : 3, e.Creature.Position, e.Creature));
            bus.Subscribe<QuestBegunEvent>(e => Tell(e, $"{e.Hero.Label} of {SettlementName(e.Hero)} set out to find {e.Artifact.Name}{(e.Guardian == null ? "" : $", in the keeping of {e.Guardian.Name} the {e.Guardian.Species.Name.ToLowerInvariant()}")}.", 2, e.Hero.Position, e.Hero, e.Guardian));
            bus.Subscribe<HeistPlannedEvent>(e => Tell(e, $"{e.Thief.Label} of {SettlementName(e.Thief)} set out for {e.Target.Name} to {(e.IsReclaiming ? "bring back" : "steal")} {e.Artifact.Name}.", 2, e.Thief.Position, e.Thief));
            bus.Subscribe<LegendBornEvent>(e => Tell(e, $"The tale of how {e.Tale.Told} is now told in {e.Tale.KnownBy.Count} villages.", 3, null, Hero(e.Tale)));
            bus.Subscribe<TaleGrewEvent>(e => Tell(e, $"In {e.Settlement.Name} they now say that {e.Tale.Told}. In truth, {e.Tale.Hero} {e.Tale.TruePhrase}.", 2, e.Settlement.Center, Hero(e.Tale)));
            bus.Subscribe<TaleTwistedEvent>(OnTaleTwisted);
            bus.Subscribe<PactEvent>(OnPact);
            bus.Subscribe<WarDeclaredEvent>(e => Tell(e, e.War.WasBetrayal
                ? $"{e.Leader.Label} of {e.Attacker.Name} betrayed {e.Defender.Name}, a sworn ally, over {e.War.Cause}. It is war."
                : $"{e.Leader.Label} led {e.Attacker.Name} to war against {e.Defender.Name} over {e.War.Cause}.", 3, e.Attacker.Center, e.Leader));
            bus.Subscribe<WarJoinedEvent>(e => Tell(e, $"{e.Helper.Name} joined the war against {e.Enemy.Name} out of friendship with {e.Friend.Name}.", 3, e.Helper.Center));
            bus.Subscribe<WarbandMarchedEvent>(e => Tell(e, $"{e.Captain.Label} marched from {e.From.Name} on {e.To.Name} at the head of {e.Band.StartingSize - 1} fighters.", 2, e.From.Center, e.Captain));
            bus.Subscribe<WarMomentEvent>(OnWarMoment); // battles and peace included
            bus.Subscribe<QuarrelEvent>(e => Tell(e, e.Cause == "withheld grain" ? e.Detail + "." : $"{e.A.Name} and {e.B.Name} quarrelled over {e.Cause}: {e.Detail}.", 2, e.Place));
            bus.Subscribe<SpecialityEvent>(e => Tell(e, $"{e.Settlement.Name} has become known for its {Ware(e.Good)}.", 2, e.Settlement.Center));
            bus.Subscribe<ShortageEvent>(e => Tell(e, $"{Capitalise(e.Good.Name)} {(IsPlural(e.Good) ? "are" : "is")} scarce in {e.Settlement.Name}, and worth {Times(e.Dearness)} the usual price.", 2, e.Settlement.Center));
            bus.Subscribe<VeinExhaustedEvent>(e => Tell(e, $"The miners of {e.Settlement.Name} have dug the last ore out of a vein that fed their forges.", 2, e.Place));
            bus.Subscribe<CaravanDepartedEvent>(e => Tell(e, e.Caravan.IsRelief
                ? $"{e.Home.Name} sent food to its hungry neighbours in {e.Host.Name}, with {e.Master.Label} leading the way."
                : $"{e.Master.Label} left {e.Home.Name} for {e.Host.Name} with a load of {List(e.Caravan.Plan.Exports)}.", e.Caravan.IsRelief ? 2 : 1, e.Home.Center, Led(e.Master), null, e.Host.Name));
            bus.Subscribe<CaravanTradedEvent>(OnTraded);
            bus.Subscribe<CaravanLostEvent>(e => Tell(e, $"The caravan that left {e.Home.Name}{(e.Host == null ? "" : " for " + e.Host.Name)} never came home.", 3, e.Home.Center, Were(e.Caravan.Members, "was with it")));
            bus.Subscribe<RoadEvent>(OnRoad);
            bus.Subscribe<GangFormedEvent>(e => Tell(e, $"{e.Leader.Label} and {e.Gang.Members.Count - 1} others{(e.Origin == null ? "" : " turned their backs on " + e.Origin.Name + " and")} took to robbery {OnRoute(e.Route)}. They call themselves {e.Gang.Name}.", 3, e.Gang.Hideout, Were(e.Gang.Members, "was one of them")));
            bus.Subscribe<RobberyEvent>(OnRobbery);
            bus.Subscribe<GangBrokenEvent>(e => Tell(e, e.Beaten ? $"{Capitalise(e.Gang.Name)} {OnRoute(e.Gang.Route)} were broken for good."
                : $"{Capitalise(e.Gang.Name)} went their separate ways{(e.Gang.Robberies == 0 ? " without robbing a single caravan" : "")}.", e.Beaten || e.Gang.Robberies > 1 ? 3 : e.Gang.Robberies == 1 ? 2 : 1, e.Gang.Hideout, Were(e.Gang.Members, "was one of them")));
            bus.Subscribe<NewYearEvent>(e => Tell(e, $"Year {e.Year} begins. {_sim.Census.Summary()}", 2, null));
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
            Tell(e, Capitalise(e.Story) + ".", e.Importance, e.Location, who, e.Battle == null ? null : "Battle", e.Battle?.DefenderName);
        }

        private void OnTaleTwisted(TaleTwistedEvent e)
        {
            if (e.Upset == null) return;
            var t = e.Tale;
            string claim = $"As {e.Teller.Label} tells it in {e.Settlement.Name}, {t.Told}.", truth = $"In truth, {t.Hero} {t.TruePhrase}.";
            string mood = (t.TrueMotive.Honour() - t.ToldMotive.Honour()) switch { >= 3 => "is furious", 2 => "is angry", _ => "is not amused" };
            string reaction = !e.Shamed ? $"{e.Upset.Label} is sick of hearing it." : $"{e.Upset.Label}{(e.Upset.Id == t.HeroId ? "" : ", who is family,")} {mood}.";
            Tell(e, $"{claim} {truth} {reaction}", 2, e.Settlement.Center, Hero(t), e.Teller, e.Upset);
        }

        /// <summary>Adds a free-form entry (systems and divine commands use this).</summary>
        public void Note(long tick, string text, int importance, GridPoint? location) => Add(new ChronicleEntry(tick, DateOf(tick), text, importance, location), Array.Empty<ChronicleRole>());

        private void Tell(SimEvent e, string text, int importance, GridPoint? location, params Creature?[] who)
            => Tell(e, text, importance, location, who.Where(c => c != null).Select(c => new ChronicleRole(c!.Id)));

        private void Tell(SimEvent e, string text, int importance, GridPoint? location, IEnumerable<ChronicleRole> who, string? topic = null, string? place = null)
            => Add(new ChronicleEntry(e.Tick, DateOf(e.Tick), text, importance, location, topic ?? e.GetType().Name.Replace("Event", ""), place), who);

        private void Add(ChronicleEntry entry, IEnumerable<ChronicleRole> who)
        {
            entry.Cast(Casting.Read(_sim, entry.Tick, entry.Text, who));
            _entries.AddLast(entry);
            while (_entries.Count > _capacity) _entries.RemoveFirst();
            EntryAdded?.Invoke(entry);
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
            // Beasts die every day. Only the rare, the famous and those that were a danger to people are worth a line; the census counts the rest.
            if (!isPerson && !IsRare(c.Species) && c.Epithet == null && c.Renown <= 8f && !(c.Species.IsPredator && c.IsNamed && e.Killer?.Species.IsSapient == true)) return;
            string age = isPerson || IsRare(c.Species) ? $" aged {(int)c.AgeYears(_sim.Clock)}," : "";
            var home = isPerson ? _sim.Settlements.Get(c.SettlementId) : null; // where they lived, which need not be where they died
            string who = isPerson
                ? $"{c.FullName}{(home == null ? "" : " of " + home.Name)}, {(c.Calling > Calling.Commoner ? "level " + c.Level + " " + c.Calling.ToString().ToLowerInvariant() : c.Species.Name.ToLowerInvariant())},{age}"
                : $"{c.Name} the {c.Species.Name.ToLowerInvariant()}{(age == "" ? "" : "," + age)}";
            int importance = IsRare(c.Species) || c.Renown > 8f || c.Epithet != null ? 3 : (c.Level >= 5 ? 2 : 1);
            Tell(e, $"{who} {Fate(e.Cause)}{LeftBehind(c)}.", importance, c.Position,
                new[] { new ChronicleRole(c.Id), new ChronicleRole(e.Killer?.Id ?? EntityId.None) }.Concat(isPerson ? Mourners(c) : Enumerable.Empty<ChronicleRole>()));
        }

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
            Tell(e, $"{e.Creature.Label} came of age and became {Article(e.Calling.ToString())} {e.Calling.ToString().ToLowerInvariant()}.", imp, e.Creature.Position, e.Creature);
        }

        private void OnLevel(LevelUpEvent e)
        {
            if (!e.Creature.IsNamed || e.Level % 5 != 0) return;
            string title = CallingInfo.Title(e.Creature.Calling, e.Level);
            Tell(e, $"{e.Creature.Label} reached level {e.Level}" + (title != e.Creature.Calling.ToString() ? $" and is hailed as {title}." : "."), 2, e.Creature.Position, e.Creature);
        }

        private void OnBuilt(StructureBuiltEvent e)
        {
            var k = e.Structure.Kind;
            if (k == StructureKind.Hut || k == StructureKind.Farm || k == StructureKind.Campfire) return;
            Tell(e, $"{e.Builder.Label} completed a {e.Structure.Spec.Name}{InPlace(e.Builder)}.", 2, e.Structure.Position, e.Builder);
        }

        private void OnTradition(TraditionEvent e)
        {
            var t = e.Tradition;
            string story = t.Origin == null ? "" : ", " + t.Origin;
            if (e.Adopted) Tell(e, $"The people of {e.Settlement.Name} now {t.Custom.Describe()}{story}.", 2, e.Settlement.Center);
            else Tell(e, $"In {e.Settlement.Name} the old ways are fading: people no longer {t.Custom.Describe().Replace("will not eat", "refuse to eat")}.", 2, e.Settlement.Center);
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
            Tell(e, text, e.Change == PactChange.TributeRefused ? 2 : 3, e.Actor.Center, Were(new[] { e.Leader.Id }, $"gave their word for {a}"));
        }

        private void OnTraded(CaravanTradedEvent e)
        {
            string home = e.Home.Name, host = e.Host.Name, given = List(e.Given), got = List(e.Received);
            if (e.Caravan.IsRelief) Tell(e, $"Food from {home} reached {host} in its hour of need. It will not be forgotten there.", 3, e.Host.Center, Were(e.Caravan.Members, "helped to bring it"));
            else if (e.ShortChanged) Tell(e, $"Traders from {home} brought {given} to {host} and were sent away with {(e.Received.Count == 0 ? "nothing" : "far less than it was worth")}.", 2, e.Host.Center, Were(e.Caravan.Members, "was one of them"));
            else if (e.IsFirst) Tell(e, $"The first caravan from {home} came to {host}, led by {e.Master.Label}. It swapped {given} for {got}.", 3, e.Host.Center, Led(e.Master), null, host);
            else Tell(e, $"{e.Master.Label} of {home} swapped {given} for {got} in {host}.", 1, e.Host.Center, Led(e.Master), null, host);
        }

        private void OnRoad(RoadEvent e)
        {
            string between = $"between {e.A?.Name ?? "a ruined village"} and {e.B?.Name ?? "a ruined village"}";
            Tell(e, e.Opened ? $"So many caravans have passed {between} that they have worn a road. People call it {e.Route.Name}."
                : $"Nobody travels {e.Route.Name} {between} any more, and grass has grown over it.", 3, e.A?.Center);
        }

        private void OnRobbery(RobberyEvent e)
        {
            string gang = Capitalise(e.Gang.Name), where = OnRoute(e.Gang.Route), who = $"a caravan from {e.Home.Name}";
            int dead = e.CaravanDead + e.BanditDead;
            string cost = dead == 0 ? "" : $" {(dead == 1 ? "One person" : dead + " people")} died.";
            var there = Were(e.Gang.Members, "was one of the robbers").Concat(Were(e.Caravan.Members, "was with the caravan"));
            if (!e.Fought) Tell(e, $"{gang} stopped {who} {where} and took everything it carried. Nobody dared to resist.", 2, e.Place, there);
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

        private void OnRite(RiteHeldEvent e)
            => Tell(e, $"{e.Gathering.Attendance} people of {e.Settlement.Name} gathered for the {e.Gathering.Rite.Subject}.", 1, e.Settlement.Center);

        private void OnPrayer(PrayerEvent e)
        {
            string wish = Prayer.Describe(e.Prayer.Kind), place = e.Settlement.Name;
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
            if (!_firstSpells.TryGetValue(e.Caster.Id, out var set)) { set = new HashSet<string>(); _firstSpells[e.Caster.Id] = set; }
            if (!set.Add(e.Spell.Id)) return;
            Tell(e, $"{e.Caster.Label} cast {e.Spell.Name} for the first time.", 1, e.Location, e.Caster);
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
