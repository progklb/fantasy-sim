using System;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    public sealed partial class FamilyStories
    {
        private const float WeddingStoryChance = 0.75f, CaughtChance = 0.2f;

        // ---------------- Weddings ----------------

        private void OnPartners(PartnershipEvent e)
        {
            var m = new Moments();
            foreach (var (a, b) in new[] { (e.A, e.B), (e.B, e.A) }) Wedding(m, a, b);

            var parted = _ends.Between(LooseEndKind.Parted, e.A, e.B);
            if (parted != null) m.Add("again", 10f, () => Say("again", e.A, Fresh("again", $"{e.A.Label} and {e.B.Label}, who left each other {Span(Now - parted.Since)} ago, are living in the same house again[. Each of them says that the other one asked]",
                    $"{e.A.Label} and {e.B.Label} are together again, {Span(Now - parted.Since)} after they had parted[. The neighbours had a bet on it]",
                    $"{Capital(Span(Now - parted.Since))} after they had left each other, {e.A.Label} carried their things back to the house of {e.B.Label}"), 3));

            var (x, y) = (_sim.Settlements.Get(e.A.BirthVillageId), _sim.Settlements.Get(e.B.BirthVillageId));
            if (x != null && y != null && x != y && Hostile(x, y)) m.Add("across the feud", 6f, () =>
            {
                _sim.Diplomacy.Ledger.Between(x.Id, y.Id).AdjustTrust(10f);
                Say("across the feud", e.A, $"{e.A.Label} of {x.Name} married {e.B.Label} of {y.Name}, though their villages {(_sim.Diplomacy.Ledger.AtWar(x.Id, y.Id) ? "are at war" : "cannot stand each other")}. Half the guests kept their knives on[. By midnight they were using them to cut the cake]", 3);
            });

            if (e.A.IsElder(_sim.Clock) && e.B.IsElder(_sim.Clock)) m.Add("late love", 6f, () =>
            {
                foreach (var c in new[] { e.A, e.B }) c.LifespanTicks += Year / 3;
                Say("late love", e.A, Fresh("late love", $"{e.A.Label}, who is {Age(e.A)}, married {e.B.Label}, who is {Age(e.B)}. They said that they did not want to waste any more time",
                    $"{e.A.Label}, who is {Age(e.A)}, and {e.B.Label}, who is {Age(e.B)}, had both thought that they were too old to marry. Today they did"));
            });

            if (_rng.Chance(WeddingStoryChance)) Tell(e.A, m);

            _ends.Remove(parted);
            foreach (var c in new[] { e.A, e.B })
            {
                _ends.Remove(_ends.Find(LooseEndKind.Widowed, c));
                _ends.RemoveAll(l => l.Kind == LooseEndKind.Flame && l.Who == c.Id || l.Kind == LooseEndKind.Affair && (l.Who == c.Id || l.About == c.Id) && l.About != e.A.Id && l.About != e.B.Id);
            }
        }

        /// <summary>What there is to tell about <paramref name="a"/> marrying <paramref name="b"/>, from the side of <paramref name="a"/>.</summary>
        private void Wedding(Moments m, Creature a, Creature b)
        {
            var flame = _ends.Find(LooseEndKind.Flame, b, a);
            var before = flame == null ? null : _sim.FindCreature(flame.About);
            if (flame != null && before != null && Now - flame.Since > Year / 4) m.Add("waited", 12f, () =>
            {
                a.Relationships.Adjust(b.Id, 40f, Now);
                Say("waited", a, $"{b.Label} loved {a.Label} long before {a.Name} married {before.Label}, and danced at the wedding. They said nothing about it for {Span(Now - flame.Since)}, until {(before.IsAlive ? "it was over" : before.Name + " was in the ground")}. They were married today", 3);
            });

            var rival = Near(a, 16).Where(o => o != b && Suits(o, b) && b.Relationships.Opinion(o.Id) < 60f && o.Relationships.Opinion(b.Id) >= 18f && !Disposition.IsKin(o, a)).OrderByDescending(o => o.Relationships.Opinion(b.Id)).FirstOrDefault();
            if (rival != null) m.Add("passed over", 1.5f, () =>
            {
                bool gracious = rival.Personality.Altruism > 0.45f;
                _ends.Add(LooseEndKind.Flame, rival, b, a, Now);
                rival.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-0.3f);
                if (!gracious) rival.Relationships.Adjust(a.Id, -80f, Now);
                Say("passed over", b, gracious
                    ? Fresh("passed over", $"{rival.Label} danced longer than anyone at the wedding of {a.Label} and {b.Label}, laughed at every joke, and walked home alone. They were in love with {b.Name}, too, and had wanted to marry them",
                        $"{rival.Label} lent {a.Label} a clean shirt for the wedding with {b.Label}. They had been keeping it for the day they would ask {b.Name} to marry them",
                        $"{b.Label} asked {rival.Label} what they thought of {a.Label}. {rival.Name}, who had come to ask {b.Name} to marry them, only said that {a.Name} was a good choice. {b.Name} and {a.Name} were married today",
                        $"{rival.Label} has given {a.Label} and {b.Label} a carved bed for their wedding. They had been making it for themselves and {b.Name}",
                        $"At the wedding of {a.Label} and {b.Label}, somebody asked {rival.Label} when it would be their turn. They said nothing, but they had hoped to marry {b.Name} themselves")
                    : Fresh("passed over badly", $"{rival.Label} was in love with {b.Label}, too, and had wanted to marry them. They were so unhappy at the wedding of {b.Name} and {a.Label} that they left before the food came",
                        $"{rival.Label}, who had wanted to ask {b.Label} to marry them for a year, gave a speech at the wedding of {b.Name} and {a.Label}. They began to cry, and had to stop halfway",
                        $"{rival.Label} was not at the wedding of {a.Label} and {b.Label}. They had wanted to marry {b.Name} themselves, and spent the day moving the stones that mark where {a.Name}'s land ends",
                        $"{rival.Label} is jealous of {a.Label}, who married {b.Label} today. They told {a.Name} that {b.Name} had looked at them all through the wedding"));
            });

            var parent = _sim.LivingKin(a).FirstOrDefault(p => p.Children.Contains(a.Id) && p != b && (Loathes(p, b) || p.Relationships.Opinion(b.Id) <= -12f));
            if (parent != null) Disapproval(m, a, b, parent);

            var widowed = _ends.Find(LooseEndKind.Widowed, a);
            var first = widowed == null ? null : _sim.FindCreature(widowed.Other);
            if (widowed != null && first != null && first != b)
            {
                m.Add("second marriage", 4f, () =>
                {
                    bool kind = b.Personality.Altruism > 0.45f;
                    a.Relationships.Adjust(b.Id, kind ? 30f : -30f, Now);
                    bool soon = Now - widowed.Since < Year / 4;
                    string story = $"{a.Label} married {b.Label}, {(soon ? Fresh("soon", $"before the flowers on the grave of {first.Label} had wilted", $"only days after burying {first.Label}", $"although {first.Label} had been dead for less than a season", $"so soon after the death of {first.Label} that some people stayed away") : $"{Span(Now - widowed.Since)} after burying {first.Label}")}. ";
                    Say("second marriage", a, story + (kind
                        ? Fresh("kind successor", $"{first.Name}'s coat still hung by the door, and {b.Name} let it hang there, next to their own", $"{b.Name} asked what {first.Name} had been like, and kept asking until it was light", $"On the first evening they took some of the wedding cake to {first.Name}'s grave together")
                        : Fresh("jealous successor", $"{b.Name} does not want to be reminded of {first.Name}. By evening they had thrown {first.Name}'s coat out", $"{b.Name} is jealous of the dead, and has asked people to stop telling them how well {first.Name} could cook", $"{b.Name} does not want to look at {first.Name}'s grave, and has turned the bed away from the window")));
                });
                var child = a.Children.Where(first.Children.Contains).Select(id => _sim.Creatures.Get(id)).FirstOrDefault(k => k != null && k.IsAlive && !k.IsAdult(_sim.Clock) && k.AgeYears(_sim.Clock) >= 3f);
                if (child != null && b.Id != child.FatherId && b.Id != child.MotherId) m.Add("stepchild", 5f, () =>
                {
                    _ends.Add(LooseEndKind.Stepchild, child, b, first, Now);
                    child.Relationships.Adjust(b.Id, -50f, Now);
                    Say("stepchild", a, $"{a.Label} married {b.Label}, {Span(Now - widowed.Since)} after burying {first.Label}. {child.Label}, who is {Age(child)}, " + Fresh("stepchild",
                        $"does not want a new parent, and lays a place for {first.Name} at the table every evening, always where {b.Name} sits", $"does not want a new parent. They call {b.Name} \"the visitor\", and ask every morning how long they are staying", $"misses {first.Name}, wore their hat to the wedding, and has not taken it off since"));
                });
            }

            var slain = _sim.LostKin(a).FirstOrDefault(d => !d.KilledBy.IsNone && d.KilledBy != a.Id && (d.KilledBy == b.Id || _sim.LivingKin(b).Concat(_sim.LostKin(b)).Any(k => k.Id == d.KilledBy)));
            if (slain != null) m.Add("blood between them", 12f, () =>
            {
                var killer = _sim.FindCreature(slain.KilledBy)!;
                var family = _sim.LivingKin(a).Append(a).Select(k => k.Id).ToList();
                _ends.RemoveAll(v => v.Kind == LooseEndKind.Vow && v.Other == killer.Id && family.Contains(v.Who));
                Say("blood between them", a, $"{a.Label} married {b.Label}, " + (killer == b ? $"who killed {slain.Label}, their {Kinship.WordFor(slain, a)}, {Ago(slain)}"
                    : $"whose {Kinship.WordFor(killer, b)}, {killer.Label}, killed {slain.Label}, {a.Name}'s {Kinship.WordFor(slain, a)}") + ". They said that the killing had to stop somewhere", 3);
            });

            var expected = a.Pregnancy;
            var real = expected == null || expected.FatherId == b.Id ? null : _sim.FindCreature(expected.FatherId);
            if (real != null && b.Personality.Altruism > 0.4f) m.Add("cradle maker", 9f, () =>
            {
                _ends.Add(LooseEndKind.Claimed, a, b, real, Now);
                a.Relationships.Adjust(b.Id, 40f, Now);
                Say("cradle maker", a, Fresh("cradle maker", $"{b.Label} married {a.Label} knowing whose child {a.Name} is carrying. They have already started on the cradle, and have asked {(real.IsAlive ? real.Label : "everyone")} not to say anything",
                    $"{a.Label} is expecting a child, and it is not the child of {b.Label}, who married them all the same, and knows it",
                    $"{b.Label} asked {a.Label} to marry them, although {a.Name} had told them that the child they are expecting is not {b.Name}'s"));
            });
        }

        private bool Loathes(Creature p, Creature other) => !p.Species.IsRelatedTo(other.Species) && _sim.Species.Relation(p.Species, other.Species) < -0.05f;

        private void Disapproval(Moments m, Creature a, Creature b, Creature parent)
        {
            bool people = Loathes(parent, b);
            string child = $"{a.Label}, their {Kinship.WordFor(a, parent)},";
            if (people && parent.Personality.Altruism > 0.55f) m.Add("changed their mind", 5f, () =>
            {
                parent.Relationships.Adjust(b.Id, 60f, Now);
                Say("changed their mind", a, $"{parent.Label} had always sworn never to sit at a table with {A(b)}. At the wedding of {child} and {b.Label} they sat next to one all evening, and lost at cards");
            });
            else m.Add("disapproved", 6f, () =>
            {
                _ends.Add(LooseEndKind.Estranged, a, parent, b, Now);
                parent.Relationships.Adjust(b.Id, -60f, Now);
                foreach (var (x, y) in new[] { (a, parent), (parent, a) }) x.Relationships.Adjust(y.Id, -90f, Now);
                Say("disapproved", a, $"{parent.Label} stayed at home on the day that {child} married {b.Label}. " + (people
                    ? $"No {b.Species.Name.ToLowerInvariant()} will ever sit at their table, they said, and set one place less for supper"
                    : $"They know what {b.Name} is like, they said, and they do not want to be there when {a.Name} finds out"));
            });
        }

        // ---------------- Affairs ----------------

        /// <summary><paramref name="cheat"/> has been with <paramref name="lover"/>. Nobody need know, but people do walk in on each other.</summary>
        internal void Betray(Creature cheat, Creature lover, Creature jilted)
        {
            var affair = _ends.Find(LooseEndKind.Affair, cheat, lover);
            if (affair != null && affair.About != jilted.Id) { _ends.Remove(affair); affair = null; }
            affair ??= _ends.Add(LooseEndKind.Affair, cheat, lover, jilted, Now, isKnown: false);
            if (affair.IsKnown) { jilted.Relationships.Adjust(cheat.Id, -15f, Now); return; }
            if (jilted.Position.StepsTo(cheat.Position) < 8 && _rng.Chance(CaughtChance))
                Discover(affair, jilted, cheat, lover, Fresh("walked in", $"{jilted.Label} came home early and found {cheat.Label}, their partner, with {lover.Label}",
                    $"{jilted.Label} went to borrow an axe from {lover.Label}, and found {cheat.Label}, their own partner, there", $"{jilted.Label} went to look for {cheat.Label}, their partner, and heard them laughing in the house of {lover.Label}", $"{jilted.Label} followed {cheat.Label}, their partner, one evening, and saw them go in at {lover.Label}'s door",
                    $"A neighbour asked {jilted.Label} why {cheat.Label}, their partner, was always at the house of {lover.Label}"));
        }

        /// <summary>The truth is out. What happens next depends on the one who was deceived.</summary>
        private void Discover(LooseEnd affair, Creature c, Creature cheat, Creature lover, string how)
        {
            affair.IsKnown = true;
            c.Relationships.Adjust(cheat.Id, -35f, Now);
            c.Relationships.Adjust(lover.Id, -60f, Now);
            foreach (var birth in _ends.All.Where(l => l.Kind == LooseEndKind.Parentage && l.About == c.Id && l.Other == lover.Id)) birth.IsKnown = true;

            // First names will do, unless two of the three share one.
            string Call(Creature who) => new[] { c, cheat, lover }.Any(o => o != who && o.Name == who.Name) ? who.Label : who.Name;
            string first = Call(c), second = Call(cheat), third = Call(lover);

            var p = c.Personality;
            var village = _sim.Settlements.Get(c.SettlementId);
            var refuge = village == null || c.WarbandId != 0 || c.CaravanId != 0 ? null : _sim.Settlements.RefugeFor(c, village);
            var own = _ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Affair && l.Who == c.Id && !l.IsKnown && l.About == cheat.Id);
            var m = new Moments();

            if (own != null && _sim.FindCreature(own.Other) is Creature other) m.Add("both of them", 20f, () =>
            {
                own.IsKnown = true;
                Set(c, cheat, 10f);
                Say("affair", c, how + Fresh("agreed", $". {first} was about to shout when {second} asked about {other.Label}, with whom {first} had been unfaithful, too. The two of them have agreed never to mention any of it again",
                    $". But {second} knew about {first} and {other.Label}, and said so. They had both been unfaithful, so neither of them could complain, and they have not talked about it since",
                    $". It turned out that {second} had known about {first} and {other.Label} all along. Neither of them could be angry for long"));
            });
            if (lover.Position.StepsTo(c.Position) <= 14) m.Add("fists", 3f * p.Aggression, () =>
            {
                bool murder = p.Aggression > 0.7f && p.Altruism < 0.35f && !_told.Contains(Once("axe", c)) && _rng.Chance(0.3f);
                Set(cheat, lover, -20f);
                Set(lover, cheat, -20f);
                if (!murder)
                {
                    lover.Damage(lover.HitPoints * 0.4f);
                    lover.Relationships.Adjust(c.Id, -60f, Now);
                    Say("affair", c, how + ". " + Fresh("fists", $"{first} knocked out most of {third}'s teeth", $"{first} attacked {third}, and it took three people to pull them apart", $"{first} beat {third} so badly that {third} walks with a stick now"));
                    return;
                }
                _told.Add(Once("axe", c));
                Say("affair", c, how + ". " + Fresh("axe", $"{first} did not say a word, and went to fetch an axe to kill {third} with", $"{first} asked {third} to step outside, and killed them there", $"{first} wished them both a good night, and came back later to kill {third}"), 3);
                _sim.Kill(lover, "slain by " + c.Label, c);
            });
            m.Add("forgiven", 4f * p.Altruism * p.Altruism, () =>
            {
                Set(cheat, lover, -20f);
                Set(lover, cheat, -20f);
                c.Relationships.Adjust(cheat.Id, 40f, Now);
                cheat.Relationships.Adjust(c.Id, 50f, Now);
                Say("affair", c, how + ". " + Fresh("forgiven", $"{first} put the kettle on and asked them both to sit down. They talked all night, {first} forgave {second}, and the two went home together",
                    $"{first} never said a word about it, but {second} saw that they knew, and has been faithful and home before dark ever since", $"{first} cried for a day, and forgave them {(Young(c, cheat).Count > 0 ? "for the sake of the children" : "because the house was too quiet")}[. It took a year before they meant it]"));
            });
            if (refuge != null) m.Add("left", 1.5f * p.Bravery, () =>
            {
                int children = c.Sex == Sex.Female ? Young(c, cheat).Count : 0;
                Separate(c, cheat);
                _sim.Settlements.Resettle(c, refuge);
                Say("affair", c, how + $". {first} packed{(children == 0 ? "" : children == 1 ? ", took their child by the hand" : $", counted their {NumberWords.Of(children)} children")} and went to live in {refuge.Name}", 3);
                Settle(cheat, lover);
            });
            m.Add("thrown out", 2f * (1f - p.Altruism), () =>
            {
                Separate(c, cheat);
                cheat.HomeId = EntityId.None;
                Say("affair", c, how + ". " + Fresh("thrown out", $"{first} threw {second} out, and in the morning everything {second} owned was in the street", $"{first} locked {second} out of the house, and threw their boots into the well", $"{first} threw {second} out, gave {third} the rest of their clothes, and wished the two of them luck"));
                Settle(cheat, lover);
            });
            if (village != null) m.Add("told everyone", 2f * p.Sociability, () =>
            {
                foreach (var o in _sim.Artifacts.Residents(village)) if (o != c && o != cheat && o != lover && !Disposition.IsKin(o, lover)) o.Relationships.Adjust(lover.Id, -15f, Now);
                lover.Renown = Math.Max(0f, lover.Renown - 4f);
                Say("affair", c, how + ". " + Fresh("told everyone", $"{first} made sure that all of {village.Name} knew about it before noon", $"{first} told everyone at the well, and {third} is so ashamed that they only fetch water at night now, when nobody is about", $"{first} threw {second}'s clothes into the street, where everyone could see them"));
            });
            var chosen = _rng.PickWeighted(m, x => x.Weight / (1f + TimesTold(x.Key)));
            Happen(c, chosen);
        }

        /// <summary>Those who are free now may as well stop hiding.</summary>
        private void Settle(Creature cheat, Creature lover)
        {
            if (cheat.IsAlive && lover.IsAlive) _sim.Reproduction.BondIfFree(cheat, lover);
        }
    }
}
