using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// Chooses what is worth telling and tells it: from everything that could happen today it picks one, avoids what this world has
    /// heard before, and remembers it. What could happen is up to those who derive from it, such as <see cref="FamilyStories"/>.
    /// </summary>
    public abstract class StoryTeller
    {
        private const float DetailChance = 0.35f;

        private protected readonly Simulation _sim;
        private protected readonly Rng _rng;
        private protected readonly HashSet<string> _told = new HashSet<string>();
        private protected readonly Dictionary<string, int> _timesTold = new Dictionary<string, int>();

        /// <summary>False if <see cref="SimulationConfig.Stories"/> leaves this one out. Then it hears nothing and changes nothing.</summary>
        public bool IsOn { get; }

        private protected StoryTeller(Simulation sim, Rng rng, StorySystems kind)
        {
            IsOn = (sim.Config.Stories & kind) != 0;
            _sim = sim;
            _rng = rng;
        }

        private protected long Now => _sim.Clock.Tick;
        private protected int Day => _sim.Clock.TicksPerDay;
        private protected int Year => _sim.Clock.TicksPerYear;
        private protected LooseEnds Ends => _sim.Families.LooseEnds;

        // ---------------- Choosing what to tell ----------------

        /// <summary>
        /// Lets one of these happen, if any still can. What has been told often in this world is less likely to be told again.
        /// Returns what happened, or null.
        /// </summary>
        private protected string? Tell(IEnumerable<(Creature Who, Moment What)> possible)
        {
            var fresh = possible.Where(p => !_told.Contains(Once(p.What.Key, p.Who))).ToList();
            if (fresh.Count == 0) return null;
            var (who, what) = _rng.PickWeighted(fresh, p => p.What.Weight / (1f + TimesTold(p.What.Key)));
            if (!IsStillNews(what.Key)) return null;
            Happen(who, what);
            return what.Key;
        }

        private protected string? Tell(Creature who, Moments possible) => Tell(possible.Select(m => (who, m)));

        /// <summary>The first few times something happens in a world it is always a story. After that it slowly becomes ordinary.</summary>
        private protected bool IsStillNews(string key) => _rng.Chance(3f / (1f + TimesTold(key)));

        private protected void Happen(Creature who, Moment what)
        {
            _told.Add(Once(what.Key, who));
            _timesTold[what.Key] = TimesTold(what.Key) + 1;
            what.Happen();
        }

        private protected static string Once(string key, Creature who) => key + ":" + who.Id.Value;
        private protected int TimesTold(string key) => _timesTold.TryGetValue(key, out int n) ? n : 0;

        private protected void Say(string key, Creature about, string story, int importance = 2) => Publish(key, about, story, importance);

        private protected abstract void Publish(string key, Creature about, string story, int importance);
        private protected abstract Moments MomentsFor(Creature c, Settlement village);

        /// <summary>
        /// Some stories have an extra detail, written [in brackets] with the punctuation in front of it. It is only told some of the
        /// time, so that not every line ends on one.
        /// </summary>
        private protected string Detail(string story)
        {
            if (story.IndexOf('[') < 0) return story;
            return Regex.Replace(story, @"\[([^\[\]]*)\]", _rng.Chance(DetailChance) ? "$1" : "");
        }

        /// <summary>One of several ways to tell something, avoiding those this world has already heard.</summary>
        private protected string Fresh(string what, params string[] ways)
        {
            var unused = Enumerable.Range(0, ways.Length).Where(i => !_told.Contains(what + "#" + i)).ToList();
            int pick = unused.Count > 0 ? _rng.Pick(unused) : _rng.Next(ways.Length);
            _told.Add(what + "#" + pick);
            return ways[pick];
        }

        /// <summary>Makes one of the moments that are possible for someone today happen, for tests. Returns false if it is not possible.</summary>
        internal bool Force(Creature c, string key)
        {
            var village = _sim.Settlements.Get(c.SettlementId);
            var moment = village == null ? null : MomentsFor(c, village).FirstOrDefault(m => m.Key == key);
            if (moment != null) Happen(c, moment);
            return moment != null;
        }

        internal List<string> Possible(Creature c) => _sim.Settlements.Get(c.SettlementId) is Settlement village ? MomentsFor(c, village).Select(m => m.Key).ToList() : new List<string>();

        // ---------------- Between two people ----------------

        private protected void MakeUp(LooseEnd quarrel, Creature a, Creature b, float warmth)
        {
            Ends.Remove(quarrel);
            a.Relationships.Adjust(b.Id, warmth, Now);
            b.Relationships.Adjust(a.Id, warmth, Now);
        }

        private protected void Set(Creature a, Creature b, float opinion)
        {
            var bond = a.Relationships.GetOrCreate(b.Id);
            if (opinion < bond.Opinion) bond.Remember(Hurt.Story, opinion - bond.Opinion, Now, EntityId.None);
            bond.Opinion = opinion;
        }

        // ---------------- Finding things out ----------------

        private protected List<Creature> Near(Creature c, int radius) => _sim.Creatures.Near(c.Position, radius, c).Where(o => o.IsAlive && o.Species.IsSapient && !o.IsUndead).ToList();

        /// <summary>Free, grown up and not family.</summary>
        private protected bool Suits(Creature o, Creature c) => o != c && o.IsAlive && o.IsAdult(_sim.Clock) && o.PartnerId.IsNone && o.Sex != c.Sex && o.Sex != Sex.None && c.Sex != Sex.None
            && !Disposition.IsCloseBlood(o, c) && _sim.Species.CanInterbreed(o.Species, c.Species);

        private protected bool Within(Creature a, Creature b) => Reach(a.Position, b.Position);
        private protected bool Reach(GridPoint a, GridPoint b) => a.StepsTo(b) <= 50 && _sim.World.Map.RegionOf(a) == _sim.World.Map.RegionOf(b);

        private protected static string Capital(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        private protected string Age(Creature c) { int years = (int)c.AgeYears(_sim.Clock); return years < 1 ? "not yet one" : NumberWords.Of(years); }

        /// <summary>For example "four years", "two seasons" or "a few days".</summary>
        private protected string Span(long ticks)
        {
            int years = (int)(ticks / Year), seasons = (int)(ticks * 4 / Year);
            return years >= 2 ? NumberWords.Of(years) + " years" : years == 1 ? "a year" : seasons >= 2 ? NumberWords.Of(seasons) + " seasons" : seasons == 1 ? "a season" : "a few days";
        }

        private protected string Ago(Creature dead) => Span(Now - dead.DeathTick!.Value) + " ago";

        /// <summary>For example "was slain by Gorra Redmaw" or "died of plague".</summary>
        private protected static string Fate(Creature dead) => dead.CauseOfDeath == "old age" ? "died" : History.Chronicle.Fate(dead.CauseOfDeath ?? "old age");
    }
}
