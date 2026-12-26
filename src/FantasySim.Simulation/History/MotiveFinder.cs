using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Works out why people did what they did when nobody was fighting: why villages became allies, how a couple came together, why
    /// someone steals, leaves or takes up a calling. Like the <see cref="FightRecorder"/> it only listens and uses no random numbers,
    /// so a world goes the same way with or without it. When it doesn't know the reason, it has nothing to say.
    /// </summary>
    public sealed class MotiveFinder
    {
        /// <summary>Goodwill between villages fades at this rate a day, so an old kindness counts for less than a recent one.</summary>
        private const float FadesPerDay = 0.012f;
        /// <summary>What counts for less than this can't have been the reason for an alliance.</summary>
        private const float Decisive = 5f;
        private const float Dislike = -20f, Famous = 30f;
        private const int Talented = 13;

        private enum TieKind { Trade, Food, Wedding }

        /// <summary>Something that brought two villages closer.</summary>
        private sealed class Tie
        {
            public readonly TieKind Kind;
            public readonly int From, To;
            public readonly EntityId Who, With;
            public readonly long Tick;
            public Tie(TieKind kind, int from, int to, EntityId who, EntityId with, long tick) { Kind = kind; From = from; To = to; Who = who; With = with; Tick = tick; }
        }

        /// <summary>Two people who went somewhere together.</summary>
        private sealed class Journey
        {
            public readonly EntityId A, B;
            public readonly int Village;
            public readonly bool InBattle;
            public readonly long Tick;
            public Journey(EntityId a, EntityId b, int village, bool inBattle, long tick) { A = a; B = b; Village = village; InBattle = inBattle; Tick = tick; }
        }

        /// <summary>How a treasure last went from one village to another.</summary>
        private sealed class Loss
        {
            public readonly EntityId Taker, Former;
            public readonly bool ByForce;
            public readonly long Tick;
            public Loss(EntityId taker, EntityId former, bool byForce, long tick) { Taker = taker; Former = former; ByForce = byForce; Tick = tick; }
        }

        private readonly Simulation _sim;
        private readonly List<Tie> _ties = new List<Tie>();
        private readonly List<Journey> _journeys = new List<Journey>();
        private readonly Dictionary<int, Loss> _losses = new Dictionary<int, Loss>();

        internal MotiveFinder(Simulation sim)
        {
            _sim = sim;
            if (!sim.Config.ExplainMotives) return;
            sim.Events.Subscribe<CaravanTradedEvent>(OnTraded);
            sim.Events.Subscribe<PartnershipEvent>(e => { if (e.VillageOfA != e.VillageOfB && e.VillageOfA != 0 && e.VillageOfB != 0) _ties.Add(new Tie(TieKind.Wedding, e.VillageOfA, e.VillageOfB, e.A.Id, e.B.Id, Now)); });
            sim.Events.Subscribe<BattleEvent>(e => Travelled(e.Band.Members, e.Defender.Id, inBattle: true));
            sim.Events.Subscribe<ArtifactEvent>(OnArtifact);
        }

        private long Now => _sim.Clock.Tick;
        private long Year => _sim.Clock.TicksPerYear;
        private bool IsOn => _sim.Config.ExplainMotives;

        // ---------------- Listening ----------------

        private void OnTraded(CaravanTradedEvent e)
        {
            if (e.Caravan.IsRelief || !e.ShortChanged) _ties.Add(new Tie(e.Caravan.IsRelief ? TieKind.Food : TieKind.Trade, e.Home.Id, e.Host.Id, e.Master.Id, default, Now));
            _ties.RemoveAll(t => Now - t.Tick > 3 * Year);
            Travelled(e.Caravan.Members, e.Host.Id, inBattle: false);
        }

        /// <summary>Everyone who went somewhere together, two by two.</summary>
        private void Travelled(IReadOnlyList<EntityId> members, int village, bool inBattle)
        {
            _journeys.RemoveAll(j => Now - j.Tick > Year);
            for (int i = 0; i < members.Count; i++)
                for (int k = i + 1; k < members.Count; k++) _journeys.Add(new Journey(members[i], members[k], village, inBattle, Now));
        }

        private void OnArtifact(ArtifactEvent e)
        {
            if (e.Bearer != null && e.Former != null && (e.Change == ArtifactChange.Stolen || e.Change == ArtifactChange.Looted) && e.Bearer.SettlementId != e.Former.SettlementId)
                _losses[e.Artifact.Id] = new Loss(e.Bearer.Id, e.Former.Id, e.Change == ArtifactChange.Looted, Now);
        }

        // ---------------- Alliances ----------------

        /// <summary>What weighed most when two villages swore an alliance, as the end of a sentence: ", because ...".</summary>
        internal string WhyAllied(Settlement a, Settlement b)
        {
            if (!IsOn) return "";
            var ledger = _sim.Diplomacy.Ledger;
            var enemy = ledger.WarsOf(a.Id).Select(w => w.EnemyOf(a.Id)).FirstOrDefault(x => ledger.AtWar(b.Id, x));
            if (enemy != 0 && _sim.Settlements.Find(enemy) is Settlement foe) return $" against {foe.Name}, with whom they are both at war";

            var reasons = new List<(float Weight, string Text)>();
            float Weight(float trust, IEnumerable<long> ticks) => ticks.Sum(t => trust * (float)Math.Exp(-FadesPerDay * (Now - t) / _sim.Clock.TicksPerDay));
            var ties = _ties.Where(t => t.From == a.Id && t.To == b.Id || t.From == b.Id && t.To == a.Id).ToList();

            var (child, parent) = a.ParentId == b.Id ? (a, b) : (b, a);
            if (child.ParentId == parent.Id) reasons.Add((25f, $"because {child.Name} had been founded by people from {parent.Name}"));

            var meals = ties.Where(t => t.Kind == TieKind.Food).ToList();
            if (meals.Count > 0)
            {
                var last = meals[meals.Count - 1];
                string giver = _sim.Settlements.Find(last.From)!.Name, fed = _sim.Settlements.Find(last.To)!.Name;
                reasons.Add((Weight(20f, meals.Select(t => t.Tick)), $"because {giver} had sent food when {fed} was starving"));
            }

            var weddings = ties.Where(t => t.Kind == TieKind.Wedding).ToList();
            if (weddings.Count > 1) reasons.Add((Weight(12f, weddings.Select(t => t.Tick)), $"because there had been {NumberWords.Of(weddings.Count)} weddings between them"));
            else if (weddings.Count == 1 && _sim.FindCreature(weddings[0].Who) is Creature one && _sim.FindCreature(weddings[0].With) is Creature other)
                reasons.Add((Weight(12f, weddings.Select(t => t.Tick)), $"because {one.Label} of {_sim.Settlements.Find(weddings[0].From)!.Name} had married {other.Label} of {_sim.Settlements.Find(weddings[0].To)!.Name}"));

            var trips = ties.Where(t => t.Kind == TieKind.Trade).ToList();
            if (trips.Count > 1) reasons.Add((Weight(5f, trips.Select(t => t.Tick)), $"after {NumberWords.Of(trips.Count)} caravans between them"));

            if (_sim.Settlements.All.FirstOrDefault(x => x != a && x != b && _sim.Diplomacy.Resents(a, x) && _sim.Diplomacy.Resents(b, x)) is Settlement third)
                reasons.Add((25f, $"because neither of them can stand {third.Name}"));

            // What has happened between them comes first. That their peoples get on is only worth telling if there is nothing else.
            if (Best(reasons) is string story) return story;
            reasons.Clear();
            var (sa, sb) = (_sim.Species.TryGet(a.SpeciesId), _sim.Species.TryGet(b.SpeciesId));
            if (sa != null && sb != null)
                reasons.Add((_sim.Species.Relation(sa, sb) * 45f, sa == sb ? $"because {sa.Plural.ToLowerInvariant()} stand by each other" : $"because {sa.Plural.ToLowerInvariant()} and {sb.Plural.ToLowerInvariant()} have always got on"));

            return Best(reasons) ?? "";
        }

        private static string? Best(List<(float Weight, string Text)> reasons)
        {
            string? text = reasons.Where(r => r.Weight >= Decisive).OrderByDescending(r => r.Weight).FirstOrDefault().Text;
            return text == null ? null : text.StartsWith("because", StringComparison.Ordinal) ? ", " + text : " " + text;
        }

        // ---------------- Couples ----------------

        /// <summary>How two people got to know each other, as a sentence of its own, or nothing.</summary>
        internal string HowTheyMet(Creature a, Creature b)
        {
            if (!IsOn) return "";
            var rescue = _sim.Fights.Rescues.LastOrDefault(r => Is(r.HelperId, r.HelpedId, a, b));
            if (rescue != null && _sim.FindCreature(rescue.EnemyId) is Creature enemy)
            {
                var (helper, helped) = rescue.HelperId == a.Id ? (a, b) : (b, a);
                return $" {helper.Name} had come to help {helped.Name} against {(enemy.Species.IsSapient ? enemy.Label : "the " + enemy.Species.Name.ToLowerInvariant() + " " + enemy.Name)}{Ago(rescue.Tick)}.";
            }
            var ends = _sim.Families.LooseEnds;
            foreach (var (poor, kind) in new[] { (a, b), (b, a) })
                if (ends.Find(LooseEndKind.FedBy, poor, kind) is LooseEnd meal) return $" {kind.Name} had shared their food with {poor.Name}{Ago(meal.Since)}.";
            if (ends.Find(LooseEndKind.Widowed, a) != null && ends.Find(LooseEndKind.Widowed, b) != null) return " Both of them had buried a partner.";

            var journey = _journeys.LastOrDefault(j => Is(j.A, j.B, a, b));
            if (journey != null && _sim.Settlements.Find(journey.Village) is Settlement place)
                return journey.InBattle ? $" They had fought side by side at {place.Name}{Ago(journey.Tick)}." : $" They had travelled to {place.Name} with the same caravan{Ago(journey.Tick)}.";

            if (a.BirthVillageId != 0 && a.BirthVillageId == b.BirthVillageId && Math.Abs(a.BirthTick - b.BirthTick) < 6 * Year && _sim.Settlements.Find(a.BirthVillageId) is Settlement home)
                return $" They had grown up together in {home.Name}.";
            return Alike(a.Personality, b.Personality);
        }

        /// <summary>People who are like each other make friends more easily. This says in what way they are.</summary>
        private static string Alike(Personality a, Personality b)
        {
            const float high = 0.7f, low = 0.3f, fearless = 0.85f; // many peoples are brave, so that alone says little
            if (a.Altruism > high && b.Altruism > high) return " Both of them would give away their last loaf of bread.";
            if (a.Aggression > high && b.Aggression > high) return " Both of them lose their temper easily.";
            if (a.Sociability < low && b.Sociability < low) return " Neither of them likes company much.";
            if (a.Curiosity > high && b.Curiosity > high) return " Both of them ask too many questions.";
            if (a.Sociability > high && b.Sociability > high) return " Both of them love company.";
            if (a.Bravery > fearless && b.Bravery > fearless) return " Neither of them is easily frightened.";
            if (a.Bravery < low && b.Bravery < low) return " Both of them like to stay out of trouble.";
            return "";
        }

        private static bool Is(EntityId x, EntityId y, Creature a, Creature b) => x == a.Id && y == b.Id || x == b.Id && y == a.Id;

        private string Ago(long tick)
        {
            int seasons = (int)((Now - tick) * 4 / Year), years = seasons / 4;
            return years >= 2 ? $" {NumberWords.Of(years)} years before" : years == 1 ? " a year before" : seasons >= 2 ? $" {NumberWords.Of(seasons)} seasons before" : seasons == 1 ? " a season before" : " a few days before";
        }

        // ---------------- Thefts ----------------

        /// <summary>What a thief is after, or how it was lost in the first place, as the end of a sentence.</summary>
        internal string WhySteal(HeistPlannedEvent e)
        {
            if (!IsOn) return "";
            var holder = _sim.FindCreature(e.Artifact.HolderId);
            if (e.IsReclaiming)
            {
                if (!_losses.TryGetValue(e.Artifact.Id, out var loss) || !(_sim.FindCreature(loss.Taker) is Creature taker) || !(_sim.FindCreature(loss.Former) is Creature former) || former.SettlementId != e.Thief.SettlementId) return "";
                if (loss.ByForce && (former.IsAlive || former.DeathTick > loss.Tick)) return $", which {taker.Label} had carried off after a battle{Ago(loss.Tick)}";
                return loss.ByForce ? $", which {taker.Label} had taken from the body of {former.Label}{Ago(loss.Tick)}" : $", which {taker.Label} had stolen from {(former == e.Thief ? "them" : former.Label)}{Ago(loss.Tick)}";
            }
            if (holder != null && e.Thief.Relationships.Opinion(holder.Id) <= Dislike) return $" from {holder.Label}, whom {e.Thief.Name} could not stand";
            string from = holder == null ? "" : $" from {holder.Label}";
            if (_sim.Diplomacy.Ledger.AtWar(e.Thief.SettlementId, e.Target.Id)) return $"{from}, because the two villages were at war";
            if (e.Artifact.IsMagicKnown) return $"{from}, because {e.Thief.Name} had heard that there was magic in it";
            if (e.Artifact.Fame >= Famous) return $"{from}, because {e.Thief.Name} had heard so much about it";
            return e.Thief.Calling == Calling.Rogue ? $"{from}, because {e.Thief.Name} is good at getting into other people's houses" : $"{from}, because {e.Thief.Name} had no treasure of their own";
        }

        // ---------------- Settlers ----------------

        /// <summary>Why people left to found a new village, as the end of a sentence.</summary>
        internal string WhyLeave(Settlement parent, Creature founder)
        {
            if (!IsOn) return "";
            if (_sim.Families.LooseEnds.All.LastOrDefault(l => l.Kind == LooseEndKind.Left && l.Who == founder.Id && l.Since == Now) is LooseEnd left) return $", because {left.Reason}";
            string crowded = $", because {parent.Name} had grown to {NumberWords.Of(parent.Population)} people";
            var ousted = _sim.Families.LooseEnds.All.LastOrDefault(l => l.Kind == LooseEndKind.Ousted && l.Who == founder.Id);
            return ousted != null && _sim.Creatures.Get(ousted.Other) is Creature rival && parent.LeaderId == rival.Id ? $"{crowded}, and because {founder.Name} would not live under {rival.Label}" : crowded;
        }

        // ---------------- Callings ----------------

        /// <summary>Why someone became what they are, as the end of a sentence. The reasons are the ones by which a calling is chosen.</summary>
        internal string WhyCalled(Creature c, Calling calling, bool wasGuided)
        {
            if (!IsOn) return "";
            string many = calling.ToString().ToLowerInvariant() + "s";
            if (wasGuided)
                return _sim.Settlements.Get(c.SettlementId) is Settlement home && home.Culture.Keeps(Custom.Honour(calling.ToString())) ? $", because people in {home.Name} look up to {many}" : $", because they had always looked up to {many}";
            foreach (var id in new[] { c.MotherId, c.FatherId })
                if (_sim.FindCreature(id) is Creature parent && parent.Calling == calling) return $", like {parent.Label}, their {Kinship.WordFor(parent, c)}";
            var p = c.Personality;
            switch (calling)
            {
                case Calling.Warrior when c.Abilities.Strength < Talented: return ", although nobody would call them strong";
                case Calling.Ranger when Math.Max(c.Abilities.Dexterity, c.Abilities.Wisdom) < Talented: case Calling.Rogue when c.Abilities.Dexterity < Talented: return "";
                case Calling.Warrior: return p.Bravery > 0.4f ? ", because they are strong and not easily frightened" : ", because they are strong and quick to lose their temper";
                case Calling.Rogue: return ", because they have quick hands and do not worry much about anyone else";
                case Calling.Ranger: return c.Abilities.Dexterity >= c.Abilities.Wisdom ? ", because they are quick on their feet" : ", because they notice everything";
                case Calling.Wizard: return ", because they were born with magic and have a sharp mind";
                case Calling.Necromancer: return ", because they were born with magic and do not care whom it hurts";
                case Calling.Druid: case Calling.Cleric: return ", because they were born with magic and have more sense than most";
                case Calling.Bard: return ", because they were born with magic and people like to listen to them";
                default: return "";
            }
        }
    }
}
