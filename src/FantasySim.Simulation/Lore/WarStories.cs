using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// What wars do to people. Every battle is remembered with everyone who was there, so that what happens before, during and long
    /// after it is about those people: who hid whose boots, who ran, who was spared, and who has to be told.
    /// </summary>
    public sealed partial class WarStories : StoryTeller
    {
        private const float QuietDayChance = 0.12f, RoadChance = 0.25f, WeightOfNews = 5f;
        private const int MaxBattles = 60, MaxBargains = 80;

        private readonly List<BattleRecord> _battles = new List<BattleRecord>();
        private readonly List<Bargain> _bargains = new List<Bargain>();
        private readonly Dictionary<int, EntityId> _declaredBy = new Dictionary<int, EntityId>();

        internal IReadOnlyList<BattleRecord> Battles => _battles;

        internal WarStories(Simulation sim, Rng rng) : base(sim, rng)
        {
            var bus = sim.Events;
            bus.Subscribe<CaravanTradedEvent>(OnTraded);
            bus.Subscribe<WarDeclaredEvent>(OnDeclared);
            bus.Subscribe<WarbandMarchedEvent>(OnMarched);
            bus.Subscribe<BattleBeganEvent>(OnBegan);
            bus.Subscribe<CreatureDiedEvent>(OnDied);
            bus.Subscribe<BattleEvent>(OnBattle);
            bus.Subscribe<WarbandHomeEvent>(OnHome);
            bus.Subscribe<PeaceEvent>(OnPeace);
            bus.Subscribe<PartnershipEvent>(OnPartners);
        }

        private protected override void Publish(string key, Creature about, string story, int importance)
            => _sim.Events.Publish(new WarMomentEvent(Now, key, about, story, importance, about.Position));

        // ---------------- What the rest of the simulation asks ----------------

        /// <summary>True if these two have a reason of their own not to fight, whatever their villages want.</summary>
        internal bool WillNotFight(Creature a, Creature b)
        {
            foreach (var e in Ends.All)
                if (e.Kind is LooseEndKind.Truce or LooseEndKind.LifeDebt && (e.Who == a.Id && e.Other == b.Id || e.Who == b.Id && e.Other == a.Id)) return true;
            return false;
        }

        /// <summary>Called every hour: sees who runs while nobody has touched them.</summary>
        internal void Update()
        {
            foreach (var battle in _battles)
            {
                if (battle.IsOver) continue;
                foreach (var id in battle.Raiders.Concat(battle.Defenders))
                {
                    var c = _sim.Creatures.Get(id);
                    if (c != null && c.IsAlive && c.CurrentBehaviour == "Flee" && c.HealthFraction > 0.85f && !battle.Fled.Contains(id)) battle.Fled.Add(id);
                }
            }
        }

        internal void DailyUpdate()
        {
            foreach (var village in _sim.Settlements.All.ToList())
            {
                if (!_rng.Chance(QuietDayChance)) continue;
                var possible = _sim.Artifacts.Residents(village).Where(c => c.WarbandId == 0 && c.CaravanId == 0).SelectMany(c => MomentsFor(c, village).Select(m => (Who: c, What: m))).ToList();
                // On a day when there is only something small to tell, it usually goes untold.
                if (possible.Count > 0 && _rng.Chance(possible.Max(p => p.What.Weight) / WeightOfNews)) Tell(possible);
            }
            foreach (var band in _sim.War.Warbands.ToList())
                if (band.Phase == WarbandPhase.Marching && _rng.Chance(RoadChance)) Tell(OnTheRoad(band));
        }

        // ---------------- Keeping track ----------------

        private void OnTraded(CaravanTradedEvent e)
        {
            if (e.Caravan.IsRelief || e.Given.Count == 0) return;
            var buyer = _sim.Creatures.Near(e.Master.Position, 8, e.Master).Where(c => c.IsAlive && c.SettlementId == e.Host.Id && c.IsAdult(_sim.Clock))
                .OrderByDescending(c => c.Relationships.Opinion(e.Master.Id)).ThenBy(c => c.Id).FirstOrDefault();
            if (buyer == null) return;
            _bargains.RemoveAll(b => b.SellerId == e.Master.Id && b.BuyerId == buyer.Id);
            _bargains.Add(new Bargain(e.Master.Id, buyer.Id, e.Host.Id, e.Given[0].Good.Name, Now));
            if (_bargains.Count > MaxBargains) _bargains.RemoveAt(0);
        }

        private void OnDied(CreatureDiedEvent e)
        {
            var c = e.Creature;
            if (!c.Species.IsSapient) return;
            // Two warbands can be at the same gate on the same day.
            var battle = (e.Killer == null ? null : _battles.LastOrDefault(b => !b.IsOver && b.WereOpposed(c.Id, e.Killer.Id))) ?? _battles.LastOrDefault(b => !b.IsOver && b.WasThere(c.Id));
            if (battle != null) battle.Fallen.Add(c.Id);
            else CloseTheirAccounts(c);
            // Those who fell are still waited for at home. Everything else that nobody can finish any more ends here.
            bool isExpected = battle != null || c.WarbandId != 0;
            Ends.RemoveAll(l => l.Other == c.Id && (l.Kind is LooseEndKind.Boasted or LooseEndKind.Truce or LooseEndKind.Traitor or LooseEndKind.Lie || !isExpected && IsAboutComingHome(l.Kind)));
        }

        private static bool IsAboutComingHome(LooseEndKind kind) => kind is LooseEndKind.Begged or LooseEndKind.Unsaid or LooseEndKind.BringHome or LooseEndKind.Betrothed or LooseEndKind.Wager;

        // ---------------- Finding things out ----------------

        /// <summary>For example "Helrim Copperbeard of Oakhollow".</summary>
        private string From(Creature c) => _sim.Settlements.Get(c.SettlementId) is Settlement s ? $"{c.Label} of {s.Name}" : c.Label;

        private Creature? Living(EntityId id) { var c = id.IsNone ? null : _sim.Creatures.Get(id); return c != null && c.IsAlive ? c : null; }
        private List<Creature> Living(IEnumerable<EntityId> ids) => ids.Select(Living).OfType<Creature>().ToList();
        private List<Creature> Known(IEnumerable<EntityId> ids) => ids.Select(id => _sim.FindCreature(id)).OfType<Creature>().ToList();

        private List<Creature> AtHome(Settlement village) => _sim.Artifacts.Residents(village).Where(c => c.WarbandId == 0 && c.CaravanId == 0 && c.Position.StepsTo(village.Center) <= 25).ToList();

        /// <summary>Living partners, parents, children, brothers and sisters.</summary>
        private List<Creature> Family(Creature c) => _sim.LivingKin(c).Concat(_sim.Siblings(c)).Where(k => k != c && k.IsAlive).Distinct().ToList();

        /// <summary>Whoever has to be told if something happens to <paramref name="c"/>: their partner, a parent or a grown child.</summary>
        private Creature? NextOfKin(Creature c, Settlement village)
            => _sim.LivingKin(c).Where(k => k.SettlementId == village.Id && k.IsAdult(_sim.Clock) && k.WarbandId == 0).OrderByDescending(k => k.Relationships.Get(c.Id)?.Bond == Bond.Partner).FirstOrDefault();

        private Creature? LeaderOf(Settlement village) => Living(village.LeaderId);

        private string Word(Creature kin, Creature of) => "their " + Kinship.WordFor(kin, of);

        private void Both(Creature a, Creature b, float warmth)
        {
            a.Relationships.Adjust(b.Id, warmth, Now);
            b.Relationships.Adjust(a.Id, warmth, Now);
        }

        private void Sadden(Creature c, float amount) => c.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-amount);

        /// <summary>The whole village thinks less, or better, of someone.</summary>
        private void VillageThinks(Settlement village, Creature of, float change)
        {
            foreach (var c in _sim.Artifacts.Residents(village)) if (c != of && !Disposition.IsKin(c, of)) c.Relationships.Adjust(of.Id, change, Now);
        }

        private float Mutual(Creature a, Creature b) => Math.Min(a.Relationships.Opinion(b.Id), b.Relationships.Opinion(a.Id));

        private Bargain? BargainBetween(Creature a, Creature b) => _bargains.LastOrDefault(x => x.SellerId == a.Id && x.BuyerId == b.Id || x.SellerId == b.Id && x.BuyerId == a.Id);

        private static string List(IReadOnlyList<string> names)
            => names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];

        /// <summary>Tells up to as many things as there are chances, each about something else.</summary>
        private void TellSome(Func<IEnumerable<(Creature, Moment)>> possible, params float[] chances)
        {
            var before = new HashSet<string>();
            foreach (float chance in chances)
                if (_rng.Chance(chance) && Tell(possible().Where(p => !before.Contains(p.Item2.Key)).ToList()) is string told) before.Add(told);
        }

        private static IEnumerable<(Creature, Moment)> With(Creature who, Moments moments) => moments.Select(m => (who, m));

        // ---------------- War is declared ----------------

        private void OnDeclared(WarDeclaredEvent e)
        {
            _declaredBy[e.War.Id] = e.Leader.Id;
            TellSome(() => AtTheMeeting(e), 0.75f, 0.25f);
        }

        private IEnumerable<(Creature, Moment)> AtTheMeeting(WarDeclaredEvent e)
        {
            var (leader, ours, theirs) = (e.Leader, e.Attacker, e.Defender);
            foreach (var c in AtHome(ours).Where(c => c != leader && c.IsAdult(_sim.Clock)))
            {
                var m = new Moments();
                var kin = Family(c).FirstOrDefault(k => k.SettlementId == theirs.Id && k.IsAdult(_sim.Clock));
                if (kin != null) m.Add("spoke against", 5f, () =>
                {
                    c.Relationships.Adjust(leader.Id, -35f, Now);
                    Ends.Add(LooseEndKind.Truce, c, kin, null, Now);
                    Say("spoke against", c, Fresh("spoke against",
                        $"When {leader.Label} called for war, {c.Label} asked who was going to tell {kin.Label}, {Word(kin, c)}, who lives in {theirs.Name}. Nobody looked up",
                        $"{leader.Label} asked if anyone was against the war with {theirs.Name}. {c.Label}, whose {Kinship.WordFor(kin, c)} {kin.Name} lives there, put up a hand, and kept it up until the meeting was over",
                        $"Everyone in {ours.Name} shouted for war with {theirs.Name}. {c.Label} went home before the end, to write down where {kin.Label}, {Word(kin, c)}, lives there, and gave the note to everyone who owns a sword"));
                });

                var bargain = _bargains.LastOrDefault(b => b.SellerId == c.Id && b.BuyerVillageId == theirs.Id && Living(b.BuyerId) != null);
                if (bargain != null) m.Add("bad for trade", 4f, () =>
                {
                    var buyer = Living(bargain.BuyerId)!;
                    c.Relationships.Adjust(leader.Id, -20f, Now);
                    Say("bad for trade", c, Fresh("bad for trade",
                        $"{c.Label}, who had sold {buyer.Label} of {theirs.Name} {bargain.Good} {Span(Now - bargain.Tick)} before, asked {leader.Label} whether the war could wait until they had been paid",
                        $"{leader.Label} called the people of {theirs.Name} thieves and liars. {c.Label} said that they had always found them very fair about {bargain.Good}, and was asked to sit down"));
                });

                var old = _battles.LastOrDefault(b => b.IsOver && b.WasThere(c.Id) && (b.AttackerId == theirs.Id || b.DefenderId == theirs.Id));
                var lost = old == null ? null : Known(old.Fallen).FirstOrDefault(d => old.WereTogether(d.Id, c.Id));
                if (old != null && lost != null) m.Add("not again", 5f, () =>
                {
                    Sadden(c, 0.3f);
                    c.Relationships.Adjust(leader.Id, -15f, Now);
                    Say("not again", c, Fresh("not again",
                        $"{c.Label}, who had seen {lost.Label} fall in the battle for {old.DefenderName}, listened to {leader.Label} call for another war with {theirs.Name}. Then they fetched a spade, and began to dig while the ground was still soft",
                        $"While the others cheered for a new war with {theirs.Name}, {c.Label} counted the people in the square. They had done the same before the battle for {old.DefenderName}, and still remember both numbers"));
                });

                if (c.AgeYears(_sim.Clock) < c.Species.MaturityYears * 1.7f && c.Personality.Aggression > 0.5f && c.Calling != Calling.Cleric && Ends.Find(LooseEndKind.Boasted, c) == null) m.Add("cheered", 2.5f, () =>
                {
                    Ends.Add(LooseEndKind.Boasted, c, leader, null, Now);
                    leader.Relationships.Adjust(c.Id, 20f, Now);
                    Say("cheered", c, Fresh("cheered",
                        $"Nobody cheered louder than {c.Label} when {leader.Label} declared war on {theirs.Name}. They are {Age(c)}, and have already promised three people the same helmet",
                        $"{c.Label}, who is {Age(c)}, has told everyone in {ours.Name} what they will do to the people of {theirs.Name}. They have shown it on a pumpkin",
                        $"{c.Label} wants to be the first over the fence of {theirs.Name}, and has been practising on the one behind their house"));
                });
                foreach (var x in With(c, m)) yield return x;
            }
        }

        // ---------------- Setting out ----------------

        private void OnMarched(WarbandMarchedEvent e) => TellSome(() => SettingOut(e), 0.9f, 0.45f);

        private IEnumerable<(Creature, Moment)> SettingOut(WarbandMarchedEvent e)
        {
            var (band, from, to, captain) = (e.Band, e.From, e.To, e.Captain);
            var members = Living(band.Members);
            var home = AtHome(from);
            foreach (var c in members)
            {
                var m = new Moments();
                var partner = home.FirstOrDefault(p => p.Id == c.PartnerId);
                if (partner != null) Goodbyes(m, c, partner, to);

                var parent = home.FirstOrDefault(p => p.Children.Contains(c.Id));
                if (parent != null && c != captain && c.AgeYears(_sim.Clock) < c.Species.MaturityYears * 1.4f && !Disposition.IsKin(captain, c)) m.Add("bring them home", 4f, () =>
                {
                    Ends.Add(LooseEndKind.BringHome, captain, c, parent, Now);
                    Say("bring them home", c, Fresh("bring them home",
                        $"{parent.Label} took {captain.Label} aside before the march on {to.Name}, and made them promise to bring {c.Name} home, {Word(c, parent)}, who is {Age(c)}. {(captain.Personality.Altruism > 0.45f ? $"{captain.Name} promised, and has not looked at {c.Name} since" : $"{captain.Name} promised, and asked which one that was")}",
                        $"{c.Label} is {Age(c)}, and marched on {to.Name} in a coat that {parent.Label}, {Word(parent, c)}, had made two sizes too big. \"They will grow into it,\" {parent.Name} told {captain.Label}, and waited until {captain.Name} said yes"));
                });

                var sweetheart = !c.PartnerId.IsNone ? null : home.Where(o => Suits(o, c) && Mutual(o, c) >= 22f).OrderByDescending(o => Mutual(o, c)).FirstOrDefault();
                if (sweetheart != null) m.Add("an answer", 5f, () =>
                {
                    Ends.Add(LooseEndKind.Betrothed, sweetheart, c, null, Now);
                    Say("an answer", c, Fresh("an answer",
                        $"{c.Label} asked {sweetheart.Label} to marry them on the morning of the march on {to.Name}. {sweetheart.Name} said that they could come and hear the answer when they were back",
                        $"{sweetheart.Label} gave {c.Label} half a loaf before the march on {to.Name}, and said that the other half would be on the table, and so would {sweetheart.Name}'s answer"));
                });

                var kin = Family(c).FirstOrDefault(k => k.SettlementId == to.Id && c.Relationships.Opinion(k.Id) >= 0f);
                if (kin != null && c != captain && c.Personality.Altruism > c.Personality.Aggression && band.Members.Count > 2) m.Add("would not go", 7f, () =>
                {
                    _sim.War.Dismiss(band, c);
                    captain.Relationships.Adjust(c.Id, -40f, Now);
                    kin.Relationships.Adjust(c.Id, 40f, Now);
                    Ends.Add(LooseEndKind.Truce, c, kin, null, Now);
                    Say("would not go", c, Fresh("would not go",
                        $"{c.Label} was called up to march on {to.Name}, where {kin.Label}, {Word(kin, c)}, lives. They put down their spear in front of everyone, went home, and spent the day chopping wood",
                        $"{captain.Label} counted the warband at the gate, and was one short. {c.Label} was at home, writing to {kin.Label} of {to.Name}, {Word(kin, c)}, to say that they should lock the door"), 3);
                });
                else if (kin != null) m.Add("the third house", 5f, () =>
                {
                    Ends.Add(LooseEndKind.Truce, c, kin, null, Now);
                    Say("the third house", c, $"{c.Label} marched on {to.Name}, where {kin.Label}, {Word(kin, c)}, lives. " + Fresh("the third house",
                        "They have asked the others to leave the third house from the well to them", $"They brought a present, in case there was time", $"They walked at the back, and went slower and slower"));
                });

                if (c.BirthVillageId == to.Id && kin == null) m.Add("born there", 4f, () =>
                {
                    bool tells = c.Personality.Altruism < 0.5f;
                    if (tells) _sim.Diplomacy.Ledger.Between(from.Id, to.Id).Wrong(to.Id, "the treachery of " + c.FullName, 8f, Now);
                    else captain.Relationships.Adjust(c.Id, -25f, Now);
                    c.Status.Apply(StatusKind.Inspired, Now + 3 * Day);
                    Say("born there", c, $"{c.Label} was born in {to.Name}, and is marching on it with {from.Name}. " + (tells
                        ? Fresh("born there", "They have told the others which plank in the fence is loose. They had loosened it themselves, as a child", "They have told everyone where the good cheese is kept")
                        : $"{captain.Label} asked them about the gate, and they said that they had forgotten. They have forgotten nothing"));
                });

                var dead = _sim.LostKin(c).FirstOrDefault(d => band.War.Cause == "the killing of " + d.FullName);
                if (dead != null) m.Add("for the dead", 7f, () =>
                {
                    c.Status.Apply(StatusKind.Inspired, Now + 6 * Day);
                    Say("for the dead", c, Fresh("for the dead",
                        $"The war with {to.Name} is about {dead.Label}, and {c.Label}, {(c == captain ? "who leads the warband" : "who marches with the others")}, is {dead.Name}'s {Kinship.WordFor(c, dead)}. They are wearing {dead.Name}'s coat. It still has the hole in it",
                        $"Before the march on {to.Name}, {c.Label} stopped at the grave of {dead.Label}, {Word(dead, c)}, for whom it is all being done. The others waited at the gate. It took a while, and nobody said anything about it"), 3);
                });

                foreach (var other in members)
                {
                    if (other.Id.Value <= c.Id.Value || Mutual(c, other) > -12f || Disposition.IsKin(c, other)) continue;
                    m.Add("the axe", 4f, () =>
                    {
                        Ends.Add(LooseEndKind.Wager, c, other, null, Now);
                        Both(c, other, 10f);
                        Say("the axe", c, Fresh("the axe",
                            $"{c.Label} and {other.Label}, who cannot stand each other, agreed on the road to {to.Name} that if only one of them came back, that one could have the other's axe. They shook hands on it, and then wiped them",
                            $"{c.Label} told {other.Label} on the road to {to.Name} that they had always hated their singing, and {other.Name} sang all the way. By the time they could see the fence they had agreed that whoever came back alone could have the other's axe, and some peace and quiet",
                            $"{(captain == c || captain == other ? "Somebody" : captain.Label)} put {c.Label} and {other.Label}, who have never had a good word for each other, side by side for the march on {to.Name}. By evening each had picked out what they would like from the other's house"));
                    });
                    break;
                }
                foreach (var x in With(c, m)) yield return x;
            }

            var village = new Moments();
            var leader = LeaderOf(from);
            if (leader != null && captain != leader && !band.Members.Contains(leader.Id) && band.War.AttackerId == from.Id && _declaredBy.TryGetValue(band.War.Id, out var by) && by == leader.Id) village.Add("stayed at home", 4f, () =>
            {
                foreach (var c in members) c.Relationships.Adjust(leader.Id, -12f, Now);
                Say("stayed at home", leader, leader.IsElder(_sim.Clock)
                    ? $"{leader.Label}, who had declared the war and is {Age(leader)}, stood at the gate and counted the warband going out, twice, so as to know how many to expect"
                    : Fresh("stayed at home", $"{leader.Label}, who had declared the war on {to.Name}, waved the warband off. They would have gone themselves, they said, but somebody had to think of the harvest",
                        $"{leader.Label}, who had declared the war on {to.Name}, gave a speech at the gate about courage. {captain.Label} asked if they were coming, too, and there was a silence"));
            });

            var veteran = home.Where(o => o.IsElder(_sim.Clock) && (o.BattlesWon > 0 || o.Kills > 1) && o != leader).OrderByDescending(o => o.Kills).FirstOrDefault();
            var youngest = members.OrderBy(c => c.AgeYears(_sim.Clock)).First();
            if (veteran != null) village.Add("too old", 3f, () =>
            {
                veteran.Status.Apply(StatusKind.Inspired, Now + 5 * Day);
                youngest.Relationships.Adjust(veteran.Id, 25f, Now);
                Say("too old", veteran, Fresh("too old",
                    $"{veteran.Label}, who is {Age(veteran)}, turned up for the march on {to.Name} with their old spear. {captain.Label} told them that somebody had to guard the village, and they have been standing at the gate ever since",
                    $"{veteran.Label}, who is {Age(veteran)}, is too old for the march on {to.Name}, and gave {youngest.Label} their helmet. It is too big. {veteran.Name} says that this is best, because you cannot see anything"));
            });

            foreach (var parent in home)
            {
                var gone = members.Where(c => parent.Children.Contains(c.Id)).ToList();
                if (gone.Count < 2) continue;
                village.Add("both of them", 4f, () =>
                {
                    Both(gone[0], gone[1], 20f);
                    Say("both of them", parent, Fresh("both of them",
                        $"{parent.Label} has {NumberWords.Of(gone.Count)} children in the warband that marched on {to.Name}. They told {gone[0].Name} to look after {gone[1].Name}, and then told {gone[1].Name} to look after {gone[0].Name}",
                        $"{parent.Label} packed the same bread for {gone[0].Name} and for {gone[1].Name}, their children, before the march on {to.Name}, and weighed it, so that nobody could ever say anything"));
                });
                break;
            }
            foreach (var x in With(leader ?? captain, village)) yield return x;
        }

        private void Goodbyes(Moments m, Creature c, Creature partner, Settlement to)
        {
            float love = partner.Relationships.Opinion(c.Id);
            if (love >= 30f) m.Add("begged", 5f, () =>
            {
                var plea = Ends.Add(LooseEndKind.Begged, partner, c, null, Now);
                plea.Thing = Fresh("begged", "boots", "coin", "soup", "scarf", "key", "letter");
                string story = plea.Thing switch
                {
                    "boots" => $"{partner.Label} hid {c.Label}'s boots on the morning of the march on {to.Name}. {c.Name} went to war in {partner.Name}'s",
                    "coin" => $"{partner.Label} sewed a coin into the coat of {c.Label}, their partner, before the march on {to.Name}. It is for the way back, they said",
                    "key" => $"{partner.Label} gave {c.Label}, their partner, the key to the house before the march on {to.Name}. There is only one, they said, so somebody would have to bring it back",
                    "letter" => $"{partner.Label} put a letter in the pack of {c.Label}, their partner, before the march on {to.Name}, and told them not to read it yet. {c.Name} had read it before they were through the gate",
                    "soup" => $"{partner.Label} told {c.Label}, their partner, that they had a bad feeling about {to.Name}. {c.Name} said that it was probably the soup, and marched",
                    _ => $"{c.Label} marched on {to.Name} in a scarf that {partner.Label}, their partner, had been knitting for two years. It is still attached to the wool, and the wool is at home",
                };
                Say("begged", c, story);
            });
            if (love < 12f) m.Add("no goodbye", 5f, () =>
            {
                Ends.Add(LooseEndKind.Unsaid, partner, c, null, Now);
                Say("no goodbye", c, Fresh("no goodbye",
                    $"{c.Label} and {partner.Label}, who are married, were not speaking on the morning of the march on {to.Name}. {c.Name} looked back at the gate. {partner.Name} was busy with the washing",
                    $"The last thing {partner.Label} said to {c.Label}, their partner, before the march on {to.Name} was that they had left the door open again"));
            });
        }

        // ---------------- On the road, and those who wait ----------------

        private IEnumerable<(Creature, Moment)> OnTheRoad(Warband band)
        {
            var from = _sim.Settlements.Get(band.VillageId); var to = _sim.Settlements.Get(band.TargetId);
            var captain = Living(band.CaptainId);
            if (from == null || to == null || captain == null) yield break;
            foreach (var c in Living(band.Members).Where(c => c != captain && band.Members.Count > 3))
            {
                var partner = _sim.Creatures.Get(c.PartnerId);
                if (partner == null || partner.SettlementId != from.Id || partner.WarbandId != 0 || c.Personality.Bravery > 0.45f || c.Relationships.Opinion(partner.Id) < 30f) continue;
                var m = new Moments();
                m.Add("turned back", 4f, () =>
                {
                    _sim.War.Dismiss(band, c);
                    Ends.Add(LooseEndKind.Coward, c, captain, null, Now);
                    VillageThinks(from, c, -10f);
                    Say("turned back", c, Fresh("turned back",
                        $"{c.Label} went behind a tree on the road to {to.Name}, and did not come out on the same side. {partner.Label}, their partner, has told everyone that they are ill",
                        $"On the road to {to.Name}, {c.Label} stopped to tie a boot, and was still tying it when the others were out of sight. {partner.Label} heard the door that night, and moved over"));
                });
                foreach (var x in With(c, m)) yield return x;
            }
        }

        private void Waiting(Moments m, Creature c, Settlement village)
        {
            var band = _sim.War.Warbands.FirstOrDefault(b => b.VillageId == village.Id && b.Phase != WarbandPhase.Mustering);
            var gone = band == null ? null : Living(band.Members).FirstOrDefault(x => x.PartnerId == c.Id || c.Children.Contains(x.Id));
            if (band != null && gone != null && Now - band.PhaseSince > Day / 2) m.Add("waiting", 6f, () =>
            {
                c.Needs.TryGet(StandardNeeds.Rest)?.Satisfy(-0.2f);
                gone.Relationships.Adjust(c.Id, 15f, Now);
                string to = _sim.Settlements.Get(band.TargetId)?.Name ?? "the war";
                Say("waiting", c, Fresh("waiting",
                    $"{c.Label} has swept the path to the gate three times today. {gone.Label}, {Word(gone, c)}, is with the warband that went to {to}, and the path is clean",
                    $"{c.Label} cooks for one more every evening while {gone.Label}, {Word(gone, c)}, is away at {to}. Every morning they give it to the birds, who are getting fat",
                    $"Somebody saw smoke in the direction of {to}. {c.Label}, whose {Kinship.WordFor(gone, c)} {gone.Name} is there, said that it was a cloud, and has said so four times"));
            });
        }
    }
}
