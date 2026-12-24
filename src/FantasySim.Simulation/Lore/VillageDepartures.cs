using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using Groundwork.Events;

namespace FantasySim.Simulation.Lore
{
    public enum OffenceKind { Killing, Theft, Taboo }

    /// <summary>Something that a village could send one of its people away for.</summary>
    public sealed class Offence
    {
        public EntityId Who { get; }
        public int VillageId { get; }
        public OffenceKind Kind { get; }
        /// <summary>Whoever was killed, if anyone was.</summary>
        public EntityId Victim { get; }
        /// <summary>The animal that was eaten, if that is what it was about.</summary>
        public string? Animal { get; }
        public long Tick { get; }

        public Offence(EntityId who, int village, OffenceKind kind, EntityId victim, string? animal, long tick)
        { Who = who; VillageId = village; Kind = kind; Victim = victim; Animal = animal; Tick = tick; }
    }

    /// <summary>Who leaves a village because of someone else, whom a village sends away, and what comes of it years later.</summary>
    public sealed partial class VillageStories
    {
        /// <summary>This many grown-ups can found a village of their own. Fewer have to join another one.</summary>
        private const int EnoughToSettle = 4;
        private const int LargestParty = 10;
        /// <summary>Being caught with a hand in somebody's larder this often in a year is too often.</summary>
        private const int TooManyThefts = 3;
        /// <summary>One neighbour with a grudge can't have somebody sent away.</summary>
        private const int FewestAgainst = 3;
        private const float Friend = 15f, Disliked = -10f;

        private readonly List<Offence> _offences = new List<Offence>();

        /// <summary>What people have done to their own village this past year that has not been dealt with.</summary>
        public IReadOnlyList<Offence> Offences => _offences;

        // ---------------- Listening ----------------

        private void HearAboutDepartures(EventBus bus)
        {
            bus.Subscribe<LeaderChangedEvent>(e => BringOldGrudge(e.Leader, e.Settlement));
            bus.Subscribe<CreatureDiedEvent>(OnDeath);
            bus.Subscribe<LarderTheftEvent>(e => Remember(e.Thief, e.Village, OffenceKind.Theft));
            bus.Subscribe<TabooBrokenEvent>(e => Remember(e.Eater, e.Village, OffenceKind.Taboo, null, e.Animal));
            bus.Subscribe<GangFormedEvent>(OnGang);
        }

        private void Remember(Creature who, Settlement? village, OffenceKind kind, Creature? victim = null, string? animal = null)
        {
            _offences.RemoveAll(o => Now - o.Tick > Year);
            if (village != null && who.SettlementId == village.Id && who.IsAdult(_sim.Clock)) _offences.Add(new Offence(who.Id, village.Id, kind, victim?.Id ?? EntityId.None, animal, Now));
        }

        private void OnDeath(CreatureDiedEvent e)
        {
            var dead = e.Creature;
            _offences.RemoveAll(o => o.Who == dead.Id);
            Ends.RemoveAll(l => l.Who == dead.Id && l.Kind is (LooseEndKind.Left or LooseEndKind.Banished));
            if (!dead.Species.IsSapient || dead.IsUndead || dead.SettlementId == 0) return;
            if (_sim.Creatures.Get(dead.KilledBy) is Creature killer && killer.IsAlive && killer.Species.IsSapient && !killer.IsUndead && killer.SettlementId == dead.SettlementId)
                Remember(killer, _sim.Settlements.Get(dead.SettlementId), OffenceKind.Killing, dead);
        }

        /// <summary>Someone whom their village sent away has taken to robbery.</summary>
        private void OnGang(GangFormedEvent e)
        {
            if (Ends.Find(LooseEndKind.Banished, e.Leader) is LooseEnd end && VillageNamed(end.Thing) is Settlement village)
                Publish("outlaw", village, e.Leader, $"{village.Name} had sent {e.Leader.Name} away {Span(Now - end.Since)} before, because {end.Reason}", 3, "GangFormed", isAddition: true);
        }

        /// <summary>Someone comes to lead a village who once had to leave another. Their new village learns what they think of the old one.</summary>
        private void BringOldGrudge(Creature leader, Settlement village)
        {
            foreach (var end in Ends.All.Where(l => l.Who == leader.Id && l.Kind is (LooseEndKind.Left or LooseEndKind.Banished)).ToList())
            {
                if (!(VillageNamed(end.Thing) is Settlement old) || old == village || !_told.Add($"grudge:{leader.Id.Value}:{village.Id}:{old.Id}")) continue;
                bool sent = end.Kind == LooseEndKind.Banished;
                _sim.Diplomacy.Ledger.Between(village.Id, old.Id).Wrong(village.Id, $"the way {old.Name} had treated {leader.FullName}", sent ? 22f : 12f, Now);
                if (sent) Publish("banished leads", village, leader, $"{old.Name} had sent {leader.Name} away {Span(Now - end.Since)} before, and {leader.Name} has not forgotten it", 3, "LeaderChanged", isAddition: true);
            }
        }

        /// <summary>Nobody goes back to where they are not wanted, or to whoever they left because of. Neither does their partner.</summary>
        internal bool WontLiveIn(Creature c, Settlement village)
            => Ends.All.Any(l => (l.Who == c.Id || l.Who == c.PartnerId) && l.Thing == village.Name && (l.Kind == LooseEndKind.Banished
                || l.Kind == LooseEndKind.Left && _sim.Creatures.Get(l.Other) is Creature other && other.IsAlive && other.SettlementId == village.Id));

        // ---------------- Leaving ----------------

        /// <summary>
        /// Those who would rather go with <paramref name="c"/> than stay with <paramref name="rival"/>, with their partners. Children follow their parents.
        /// </summary>
        private List<Creature> PartyOf(Creature c, Creature rival, Settlement village)
        {
            var party = new List<Creature>();
            bool Stays(Creature o) => o == rival || o.Id == village.LeaderId || !IsAround(o) || !o.IsAdult(_sim.Clock) || o.SettlementId != village.Id;
            void Join(Creature o)
            {
                var partner = _sim.Creatures.Get(o.PartnerId);
                bool isTogether = partner != null && partner.SettlementId == village.Id;
                if (party.Contains(o) || Stays(o) || isTogether && Stays(partner!)) return;
                party.Add(o);
                if (isTogether) party.Add(partner!);
            }
            Join(c);
            if (party.Count == 0) return party;
            foreach (var o in Residents(village).Where(o => o.Relationships.Opinion(c.Id) >= Friend && o.Relationships.Opinion(c.Id) > o.Relationships.Opinion(rival.Id) + 10f && !o.IsElder(_sim.Clock))
                .OrderByDescending(o => o.Relationships.Opinion(c.Id)).ThenBy(o => o.Id.Value).ToList())
                if (party.Count < LargestParty) Join(o);
            return party;
        }

        /// <summary>
        /// Someone leaves because of someone else. With enough friends they found a village of their own, and otherwise they join another one.
        /// <paramref name="reason"/> is told after the word "because", and <paramref name="alone"/> is how it is told if nobody goes along.
        /// </summary>
        private void Leaving(Moments m, string key, float weight, Creature c, Creature rival, Settlement village, string reason, string? alone = null)
        {
            var party = PartyOf(c, rival, village);
            if (party.Count == 0) return;
            bool canSettle = party.Count >= EnoughToSettle && _sim.Clock.Season != Season.Winter;
            var refuge = _sim.Settlements.RefugeFor(c, village);
            if (!canSettle && refuge == null) return;

            m.Add(key, canSettle ? weight * 2f : weight, () =>
            {
                Ends.RemoveAll(l => l.Kind == LooseEndKind.Ousted && l.Who == c.Id && l.Thing == village.Name);
                var end = Ends.Add(LooseEndKind.Left, c, rival, null, Now);
                (end.Thing, end.Reason) = (village.Name, reason);
                var others = party.Skip(1).ToList();
                var friends = others.Where(o => o.Id != c.PartnerId).ToList();
                if (canSettle && _sim.Settlements.SendSettlers(village, party, leader: c) is Settlement colony)
                {
                    _sim.Diplomacy.Ledger.Between(colony.Id, village.Id).AdjustTrust(-30f);
                    _told.Add($"leader:{colony.Id}:{c.Id.Value}:");
                    if (friends.Count > 0) Publish("own village", colony, c, $"{Names(friends)} went along, because they would rather live with {c.Name} than with {rival.Name}", 3, "SettlementFounded", isAddition: true);
                    return;
                }
                if (refuge == null) { Ends.Remove(end); return; }
                foreach (var o in party) if (o.SettlementId == village.Id) _sim.Settlements.Resettle(o, refuge);
                Say(key, c, others.Count == 0 && alone != null ? $"{alone}, and left to live in {refuge.Name}"
                    : $"{c.Label} left {village.Name} to live in {refuge.Name}, because {reason}" + (others.Count == 0 ? "" : $". {Names(others)} went with them"), 3);
            });
        }

        private static string Names(List<Creature> people) => people.Count switch
        {
            1 => people[0].Label,
            2 => $"{people[0].Label} and {people[1].Label}",
            _ => $"{people[0].Label} and {Legends.NumberWords.Of(people.Count - 1)} others",
        };

        /// <summary>Two people who can't live in the same village. The one who can bear it less goes.</summary>
        private void AboutQuarrels(Moments m, Creature c, Settlement village)
        {
            if (c.Id == village.LeaderId || c.MovedTick > 0 && Now - c.MovedTick < Year) return;
            var rival = Residents(village).Where(o => o != c && o.IsAdult(_sim.Clock) && !Disposition.IsKin(o, c) && o.Id != c.PartnerId && c.Relationships.Opinion(o.Id) <= -50f && o.Relationships.Opinion(c.Id) < 0f)
                .OrderBy(o => c.Relationships.Opinion(o.Id)).ThenBy(o => o.Id.Value).FirstOrDefault();
            if (rival == null || Ends.Find(LooseEndKind.Ousted, c, rival) != null) return;
            string? about = About(c, rival);
            if (about == null && rival.Relationships.Opinion(c.Id) > -50f) return;
            string reason = about ?? $"they and {rival.Label} could no longer stand each other";
            Leaving(m, "left over a quarrel", (about == null ? 1f : 2.5f) * (0.3f + c.Personality.Bravery), c, rival, village, reason);
        }

        /// <summary>What lies between two people, as the reason why one of them leaves, or null if it is only that they do not get on.</summary>
        private string? About(Creature c, Creature rival)
        {
            string Dead(LooseEnd l) => _sim.FindCreature(l.About) is Creature dead ? $"{dead.Label}{(Disposition.IsKin(dead, c) ? $", their {Kinship.WordFor(dead, c)}" : "")}" : "someone";
            if (Ends.Find(LooseEndKind.Vow, c, rival) is LooseEnd vow && vow.IsKnown) return $"{rival.Label} had killed {Dead(vow)}";
            if (Ends.Find(LooseEndKind.Blames, c, rival) is LooseEnd blame) return $"they blamed {rival.Label} for the death of {Dead(blame)}";
            if (Ends.Find(LooseEndKind.TurnedAway, c, rival) != null) return $"{rival.Label} had turned them away when they had nothing to eat";
            return null;
        }

        // ---------------- Being sent away ----------------

        private void AboutOffences(Moments m, Creature c, Settlement village)
        {
            var leader = LeaderOf(village);
            if (leader == null || leader == c || c.PartnerId == leader.Id) return;
            var done = _offences.Where(o => o.Who == c.Id && o.VillageId == village.Id && Now - o.Tick <= Year).ToList();
            string? reason = ReasonToBanish(done);
            if (reason == null) return;
            var others = Residents(village).Where(o => o != c && o != leader && !Disposition.IsKin(o, c) && o.IsAdult(_sim.Clock)).ToList();
            // Those who hardly know them have no say in it.
            int against = others.Count(o => o.Relationships.Opinion(c.Id) < Disliked), inFavour = others.Count(o => o.Relationships.Opinion(c.Id) > -Disliked);
            // Only someone whom hardly anybody likes has to go over what they ate.
            bool isGrave = done.Any(o => o.Kind == OffenceKind.Killing) || done.Count(o => o.Kind == OffenceKind.Theft) >= TooManyThefts;
            if (against < FewestAgainst || against <= inFavour * (isGrave ? 1 : 3) || !isGrave && leader.Relationships.Opinion(c.Id) >= 0f) return;

            if (Disposition.IsKin(leader, c)) m.Add("spared", 6f, () =>
            {
                _offences.RemoveAll(done.Contains);
                VillageThinks(village, leader, -10f);
                leader.Renown = Math.Max(0f, leader.Renown - 5f);
                Say("spared", leader, $"Many people in {village.Name} wanted {c.Label} to be sent away, because {reason}. {leader.Label}, who leads the village and is the {Kinship.WordFor(leader, c)} of {c.Name}, let them stay. People think less of {leader.Name} now", 3);
            });
            else if (leader.Relationships.Opinion(c.Id) < Friend) m.Add("banished", 8f, () =>
            {
                _offences.RemoveAll(done.Contains);
                var partner = _sim.Creatures.Get(c.PartnerId);
                if (partner?.SettlementId != village.Id) partner = null;
                var refuge = Banish(c, leader, village, reason);
                Publish("banished", village, c, $"The people of {village.Name} sent {c.Label} away, because {reason}. "
                    + (refuge == null ? "No other village would take them in" : $"{c.Name} lives in {refuge.Name} now") + (partner == null ? "" : $". {partner.Label}, their partner, went with them"), 3);
            });
        }

        /// <summary>Told after the word "because". Null if it was not bad enough.</summary>
        private string? ReasonToBanish(List<Offence> done)
        {
            var killed = done.Where(o => o.Kind == OffenceKind.Killing).Select(o => _sim.FindCreature(o.Victim)).Where(x => x != null).Select(x => x!).ToList();
            int thefts = done.Count(o => o.Kind == OffenceKind.Theft);
            if (killed.Count > 0) return killed.Count <= 2 ? $"they had killed {Names(killed)}" : $"they had killed {Legends.NumberWords.Of(killed.Count)} people there";
            if (thefts >= TooManyThefts) return $"they had been caught stealing food {Legends.NumberWords.Of(thefts)} times in a year";
            return done.FirstOrDefault(o => o.Kind == OffenceKind.Taboo) is Offence taboo ? $"they had eaten {taboo.Animal}, which is forbidden there" : null;
        }

        /// <summary>Sends someone away for good, with their partner. Returns the village that takes them in, or null if none will.</summary>
        private Settlement? Banish(Creature c, Creature leader, Settlement village, string reason)
        {
            var end = Ends.Add(LooseEndKind.Banished, c, leader, null, Now);
            (end.Thing, end.Reason) = (village.Name, reason);
            Set(c, leader, Math.Min(-60f, c.Relationships.Opinion(leader.Id)));
            var refuge = _sim.Settlements.RefugeFor(c, village);
            if (refuge != null) _sim.Settlements.Resettle(c, refuge);
            else _sim.Settlements.CastOut(c);
            return refuge;
        }

        // ---------------- Years later ----------------

        private void AboutTheVillageTheyLeft(Moments m, Creature c, Settlement village)
        {
            foreach (var end in Ends.All.Where(l => l.Who == c.Id && l.Kind is (LooseEndKind.Left or LooseEndKind.Banished)).ToList())
            {
                var old = VillageNamed(end.Thing);
                if (old == null || old == village || !Reach(village.Center, old.Center) || _sim.Diplomacy.Ledger.AtWar(village.Id, old.Id)) continue;
                var other = _sim.Creatures.Get(end.Other);
                if (other != null && !other.IsAlive) other = null;
                bool canMove = village.LeaderId != c.Id && (c.PartnerId.IsNone || c.PartnerId != village.LeaderId) && c.Pregnancy == null;
                string ago = Span(Now - end.Since);
                if (Now - end.Since < Year / 2) continue;
                if (end.Kind == LooseEndKind.Left) LeftBehind(m, c, end, old, other, canMove, ago);
                else if (Now - end.Since > Year) Pardoned(m, c, end, old, canMove, ago);
                if (end.Kind == LooseEndKind.Banished) NightVisit(m, c, end, village, old, other, ago);
            }
        }

        private void LeftBehind(Moments m, Creature c, LooseEnd end, Settlement old, Creature? other, bool canMove, string ago)
        {
            if (other == null || other.SettlementId != old.Id)
            {
                if (canMove) m.Add("came back", 4f, () =>
                {
                    Ends.Remove(end);
                    _sim.Settlements.Resettle(c, old);
                    var gone = _sim.FindCreature(end.Other);
                    Say("came back", c, $"{c.Label} came back to live in {old.Name}, {ago} after they had left because of {gone?.Label ?? "someone"}. {(other == null ? $"{gone?.Name ?? "Whoever it was"} is dead" : $"{gone!.Name} does not live there any more")}");
                });
                return;
            }
            if (c.Personality.Altruism + other.Personality.Altruism > 1f && IsAround(other)) m.Add("made peace", 3f, () =>
            {
                MakeUp(end, c, other, 60f);
                Say("made peace", c, $"{c.Label} went back to {old.Name}, {ago} after they had left it, only to talk to {other.Label}. The two of them have made peace[, and ate together before {c.Name} went home]");
            });
            // Someone who stayed behind, and would rather not have.
            var friend = Residents(old).Where(o => IsAround(o) && o.IsAdult(_sim.Clock) && !o.IsElder(_sim.Clock) && o.PartnerId.IsNone && o.Pregnancy == null && o.Id != old.LeaderId && o.Relationships.Opinion(c.Id) > 50f && !WontLiveIn(o, _sim.Settlements.Get(c.SettlementId)!))
                .OrderByDescending(o => o.Relationships.Opinion(c.Id)).ThenBy(o => o.Id.Value).FirstOrDefault();
            if (friend != null && _sim.Settlements.Get(c.SettlementId) is Settlement here) m.Add("followed", 2.5f, () =>
            {
                _sim.Settlements.Resettle(friend, here);
                Say("followed", friend, $"{friend.Label} followed {c.Label} to {here.Name}, {ago} after {c.Name} had left {old.Name}[. They had not wanted to be the first to go]");
            });
        }

        /// <summary>The village has changed its mind, because someone else leads it now or because the one who does is kind.</summary>
        private void Pardoned(Moments m, Creature c, LooseEnd end, Settlement old, bool canMove, string ago)
        {
            var leader = LeaderOf(old);
            if (leader == null || leader.Id == end.Other && leader.Personality.Altruism < 0.6f || leader.Relationships.Opinion(c.Id) < -40f) return;
            string who = leader.Id == end.Other ? $"{leader.Label}, who had decided it," : $"{leader.Label}, who leads {old.Name} now,";
            string story = $"{who} sent word to {c.Label} that they could come home, {ago} after {old.Name} had sent them away because {end.Reason}";
            if (canMove && c.Personality.Aggression < 0.65f) m.Add("pardoned", 4f, () =>
            {
                Ends.Remove(end);
                _sim.Settlements.Resettle(c, old);
                c.Relationships.Adjust(leader.Id, 60f, Now);
                Say("pardoned", c, $"{story}. {c.Name} was there the next day", 3);
            });
            else m.Add("would not come back", 3f, () =>
            {
                Ends.Remove(end);
                leader.Relationships.Adjust(c.Id, -15f, Now);
                Say("would not come back", c, $"{story}. {c.Name} said no, and stays in {_sim.Settlements.Get(c.SettlementId)!.Name}");
            });
        }

        /// <summary>The hot-headed get their own back on whoever sent them away.</summary>
        private void NightVisit(Moments m, Creature c, LooseEnd end, Settlement village, Settlement old, Creature? leader, string ago)
        {
            if (leader == null || leader.SettlementId != old.Id || c.Personality.Altruism > 0.45f || c.Personality.Aggression < 0.55f || LarderOf(leader) < FullLarder) return;
            m.Add("emptied the larder", 3f, () =>
            {
                float food = HomeOf(leader)!.WithdrawFood(LarderOf(leader));
                c.Inventory.AddFood(food);
                leader.Relationships.Adjust(c.Id, -60f, Now);
                _sim.Diplomacy.Ledger.Between(old.Id, village.Id).Wrong(old.Id, "stolen food", 8f, Now);
                Say("emptied the larder", c, $"{c.Label} came back to {old.Name} at night, {ago} after it had sent them away, and emptied the larder of {leader.Label}, who had decided it. {leader.Name} knows who it was", 3);
            });
        }

        private Settlement? VillageNamed(string? name) => _sim.Settlements.All.FirstOrDefault(s => s.Name == name);
    }
}
