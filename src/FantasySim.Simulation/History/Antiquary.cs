using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Tells the story of one treasure. The chronicle and the treasure itself hold what happened, so this keeps nothing, and never changes
    /// anything in the world.
    /// </summary>
    public sealed class Antiquary
    {
        private readonly Simulation _sim;

        internal Antiquary(Simulation sim) { _sim = sim; }

        /// <summary>Treasures whose name contains this, those whose name starts with it first, then the most famous. "The" can be left out.</summary>
        public IReadOnlyList<Artifact> Find(string name)
        {
            name = Bare(name.Trim());
            if (name.Length == 0) return Array.Empty<Artifact>();
            return _sim.Artifacts.Registry.All.Where(a => a.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(a => Bare(a.Name).StartsWith(name, StringComparison.OrdinalIgnoreCase)).ThenByDescending(a => a.Fame).ThenBy(a => a.Id).ToList();
        }

        /// <summary>The story of one treasure, or null if there never was one with this number.</summary>
        public ArtifactStory? Of(int id)
        {
            var a = _sim.Artifacts.Registry.Get(id);
            if (a == null) return null;
            var events = Happened(a);
            double greatness = new HighlightFinder(_sim).Mark(a, events);
            return new ArtifactStory(a.Id, Capital(a.Name), Summary(a), Keepers(a), events, Now(a), greatness);
        }

        private static string Bare(string name) => name.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? name.Substring(4) : name;

        private int YearOf(long tick) => (int)(tick / _sim.Clock.TicksPerYear) + 1;

        // ---------------- What it is ----------------

        private static string Summary(Artifact a)
        {
            string kind = a.Kind.ToString().ToLowerInvariant(), what = a.Quality switch { 1 => $"A finely made {kind}", 2 => $"{Capital(A(kind))} of rare beauty", _ => $"{Capital(A(kind))} like no other" };
            string text = $"{what}{(a.HasChanged ? $", which was made as {A(a.FirstKind.ToString().ToLowerInvariant())}" : "")}.";
            if (a.Origin.StartsWith("made before the first year", StringComparison.Ordinal)) text += " It was made before the first year, and nobody remembers by whom.";
            if (a.Lends != null) text += $" It lends {a.Lending} {a.Lends.Value.ToString().ToLowerInvariant()} to whoever carries it.";
            if (a.Magic != Enchantment.None) text += $" There is magic in it: it {a.Magic.Describe()}{(a.IsMagicKnown ? "" : ". Nobody has noticed yet")}.";
            return text;
        }

        private static string A(string noun) => ("aeiou".IndexOf(noun[0]) >= 0 ? "an " : "a ") + noun;

        // ---------------- Who had it ----------------

        private List<ArtifactKeeper> Keepers(Artifact a)
        {
            var moves = a.History.Where(h => h.Became != null).ToList();
            if (moves.Count == 0) // from an old save, where only the names were kept
                return a.BearerIds.Count == 0 ? new List<ArtifactKeeper> { new ArtifactKeeper(EntityId.None, 0, null, null, "nobody") } : a.BearerIds.Select(id => _sim.FindCreature(id)).OfType<Creatures.Creature>().Select(c => new ArtifactKeeper(c.Id, 0, null, null, c.Label)).ToList();
            var keepers = new List<ArtifactKeeper>();
            for (int i = 0; i < moves.Count; i++)
            {
                var (move, next) = (moves[i], i + 1 < moves.Count ? moves[i + 1] : null);
                if (move.Became == ArtifactState.Broken || next != null && next.Tick == move.Tick) continue; // it was passed on within the hour
                string text = "nobody";
                if (move.KeeperId != 0) text = $"the people of {_sim.Settlements.Find(move.KeeperId)?.Name ?? "a village that is gone"}";
                else if (_sim.FindCreature(move.HolderId) is Creatures.Creature c)
                    text = c.Label + (c.DeathTick is long died && died >= move.Tick && (next == null || Math.Abs(died - next.Tick) <= 1) ? $", who {Chronicle.Fate(c.CauseOfDeath ?? "old age")}" : "");
                keepers.Add(new ArtifactKeeper(move.HolderId, move.KeeperId, YearOf(move.Tick), next == null ? (int?)null : YearOf(next.Tick), text));
            }
            return keepers;
        }

        // ---------------- What happened ----------------

        private List<LifeEvent> Happened(Artifact a)
        {
            var told = _sim.Chronicle.Entries.Where(e => e.Mentions.Any(m => m.Kind == MentionKind.Artifact && m.Id == a.Id)).ToList();
            var events = new List<LifeEvent>();
            // Some of what it remembers does not name it in the chronicle, and some was never told there.
            foreach (var h in a.History)
            {
                if (h.Text.StartsWith("first borne by ", StringComparison.Ordinal) || told.Any(e => e.Tick == h.Tick)) continue;
                var line = _sim.Chronicle.Entries.FirstOrDefault(e => e.Tick == h.Tick && IsSame(e.Text, h.Text));
                if (line != null) { told.Add(line); continue; }
                string text = Capital(h.Text) + (h.Text.EndsWith(".") ? "" : ".");
                events.Add(new LifeEvent(h.Tick, _sim.Chronicle.DateOf(h.Tick), null, text, 2, t => _sim.Names.In(t, h.Tick)));
            }
            events.AddRange(told.Select(e => new LifeEvent(e.Tick, e.Date, null, e.Text, e.Importance, t => t == e.Text ? e.Mentions : _sim.Names.In(e, t), e.Why, e)));
            return events.OrderBy(e => e.Tick).ToList();
        }

        private static bool IsSame(string line, string story) => line.TrimEnd('.').EndsWith(story.TrimEnd('.').Substring(1), StringComparison.Ordinal);

        // ---------------- Today ----------------

        private List<string> Now(Artifact a)
        {
            var now = new List<string>();
            string? village = _sim.Settlements.Get(_sim.Artifacts.VillageOf(a))?.Name;
            var holder = a.State == ArtifactState.Held ? _sim.FindCreature(a.HolderId) : null;
            switch (a.State)
            {
                case ArtifactState.Held when holder != null: now.Add($"{Capital(holder.Label)}{(village == null ? "" : " of " + village)} has it."); break;
                case ArtifactState.Enshrined when village != null: now.Add($"It belongs to the people of {village}."); break;
                case ArtifactState.Broken: now.Add("It is gone, and only its story is left."); return now;
                default:
                    var near = _sim.Settlements.All.OrderBy(s => s.Center.StepsTo(a.RestingPlace)).FirstOrDefault();
                    string where = near == null ? "" : near.Center.StepsTo(a.RestingPlace) <= 8 ? $" close to {near.Name}" : $" out in the wilds, and the nearest village is {near.Name}";
                    now.Add(a.LiesInGrave ? $"It lies in a grave{where}." : a.State == ArtifactState.Buried ? $"It is hidden{where}." : $"It is lost{where}.");
                    if (a.IsForgotten) now.Add("Nobody alive knows where.");
                    break;
            }
            if (_sim.Settlements.Get(a.ClaimantId) is Settlement claimant && claimant.Name != village) now.Add($"{claimant.Name} wants it back.");
            foreach (var c in _sim.Creatures.All.Where(c => c.IsAlive && c.Species.IsSapient))
            {
                if (c.IsObsessedWith(a)) now.Add(c.Obsession >= 1f ? $"{c.Label} has lost their mind to it." : $"{c.Label} can't stop thinking about it.");
                if (c != holder && _sim.Ambitions.Of(c) is Ambition wish && wish.Kind == AmbitionKind.FindTreasure && wish.ArtifactId == a.Id) now.Add($"{c.Label} wants to find it.");
                else if (c != holder && c.QuestArtifactId == a.Id) now.Add($"{c.Label} is on the way to {(c.QuestIsHeist ? "steal" : "get")} it.");
            }
            return now;
        }

        private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
