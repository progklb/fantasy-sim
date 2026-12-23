using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// The historian. It writes down only what people will still talk about in a hundred years, and can tell the whole
    /// history of the world as a handful of named ages.
    /// </summary>
    public sealed class SagaKeeper
    {
        private readonly Simulation _sim;
        private readonly List<SagaEvent> _events = new List<SagaEvent>();
        private int _lastPlagueYear = -10;

        public IReadOnlyList<SagaEvent> Events => _events;

        internal SagaKeeper(Simulation sim)
        {
            _sim = sim;
            var bus = sim.Events;
            bus.Subscribe<WarDeclaredEvent>(OnWar);
            bus.Subscribe<PeaceEvent>(OnPeace);
            bus.Subscribe<BattleEvent>(e =>
            {
                int dead = e.Band.Losses + e.Band.EnemyLosses;
                if (dead >= 2) Add(2f + dead, e.AttackersWon ? $"{e.Attacker.Name} sacked {e.Defender.Name}, and {dead} people died." : $"{e.Defender.Name} threw back the warband of {e.Attacker.Name}, and {dead} people died.");
            });
            bus.Subscribe<PactEvent>(e =>
            {
                if (e.Change == PactChange.Allied) Add(2.5f, $"{e.Actor.Name} and {e.Other.Name} swore an alliance.");
                else if (e.Change == PactChange.AllyForsaken) Add(4f, $"{e.Actor.Name} left its ally {e.Other.Name} to fight alone.");
                else if (e.Change == PactChange.TributeEnded) Add(3f, $"{e.Actor.Name} threw off the tribute of {e.Other.Name}.");
            });
            bus.Subscribe<CaravanTradedEvent>(e =>
            {
                if (e.Caravan.IsRelief) Add(3f, $"{e.Home.Name} fed the starving people of {e.Host.Name}.");
                else if (e.IsFirst) Add(1.5f, $"{e.Home.Name} and {e.Host.Name} began to trade.");
            });
            bus.Subscribe<RoadEvent>(e =>
            {
                if (e.Opened) Add(3f, $"caravans between {e.A?.Name} and {e.B?.Name} wore a road that people called {e.Route.Name}.", "the Age of " + e.Route.Name);
                else Add(2f, $"{e.Route.Name} fell out of use.");
            });
            bus.Subscribe<GangFormedEvent>(e => Add(2.2f, $"{e.Leader.FullName} gathered a gang of robbers called {e.Gang.Name}."));
            bus.Subscribe<GangBrokenEvent>(e =>
            {
                if (e.Beaten && e.Gang.Robberies > 0) Add(2.5f + e.Gang.Robberies * 0.5f, $"{e.Gang.Name} were beaten after {(e.Gang.Robberies == 1 ? "a single robbery" : e.Gang.Robberies + " robberies")}.", "the Days of " + e.Gang.Name);
            });
            bus.Subscribe<CaravanLostEvent>(e => Add(2f, $"a caravan from {e.Home.Name} vanished on the road."));
            bus.Subscribe<SettlementFoundedEvent>(e => Add(1f, $"{e.Settlement.Name} was founded."));
            bus.Subscribe<SettlementAbandonedEvent>(e =>
            {
                if (e.Settlement.PeakPopulation >= 12) Add(5f, $"{e.Settlement.Name}, once home to {e.Settlement.PeakPopulation}, was abandoned.", "the Fall of " + e.Settlement.Name, true);
            });
            bus.Subscribe<CultFoundedEvent>(e => Add(3f, $"{e.Prophet.FullName} began to preach and founded {e.Cult.Name}.", "the Time of " + Capital(e.Cult.Name)));
            bus.Subscribe<SchismEvent>(e => Add(5.5f, $"the people of {e.From.Name} were divided by faith, and {e.People} of them left to found {e.To.Name}.", "the Parting of " + e.From.Name, true));
            bus.Subscribe<OutbreakEvent>(e =>
            {
                if (_sim.Clock.Year - _lastPlagueYear < 3) return;
                _lastPlagueYear = _sim.Clock.Year;
                Add(4f, "plague came to " + (_sim.Settlements.Get(e.PatientZero.SettlementId)?.Name ?? "the land") + ".", "the Plague Years");
            });
            bus.Subscribe<KindAroseEvent>(e =>
            {
                string plural = e.Kind.Plural.ToLowerInvariant();
                if (e.Homeland != null) Add(6f, $"the {e.Kind.Parent!.Plural.ToLowerInvariant()} of {e.Homeland.Name} had become a people of their own, the {plural}.", "the Coming of the " + e.Kind.Plural, true);
                else Add(1.5f, $"{plural} were first seen.");
            });
            bus.Subscribe<ExtinctionEvent>(e => { if (e.Species.IsSapient) Add(e.HasKin ? 6f : 9f, $"the last of the {e.Species.Plural.ToLowerInvariant()} died.", "the End of the " + e.Species.Plural, true); });
            bus.Subscribe<EpithetEvent>(e =>
            {
                if (!e.Creature.Species.IsSapient || e.Epithet == "the Oathbreaker") return;
                bool great = e.Epithet == "the Dragonslayer";
                Add(great ? 9f : 2f, $"{e.Creature.Name} {e.Creature.FamilyName} {e.Reason} and was called {e.Epithet}.", great ? "the Age of " + e.Creature.FullName : null, great);
            });
            bus.Subscribe<ArtifactEvent>(OnArtifact);
            bus.Subscribe<MagicMomentEvent>(e => { if (e.Importance >= 3) Add(2f + e.Artifact.Fame * 0.02f, e.Story + ".", null); });
            bus.Subscribe<MagicRevealedEvent>(e => Add(3f + e.Artifact.Fame * 0.02f, e.Story + ".", (e.Artifact.Magic.IsCurse() ? "the Curse of " : "the Wonder of ") + e.Artifact.Name));
            bus.Subscribe<MadnessEvent>(e => { if (e.Stage > 1) Add(e.Stage == 2 ? 3.5f : 5f, e.Story + ".", "the Madness of " + e.Creature.Name + " " + e.Creature.FamilyName); });
            bus.Subscribe<LegendBornEvent>(e => Add(3f, $"people far and wide were telling how {e.Tale.Told}.", "the Age of " + e.Tale.Hero));
            bus.Subscribe<DivineActEvent>(e => Add(3f, "the gods were seen to act. " + e.Description));
            bus.Subscribe<NewYearEvent>(_ => OnNewYear());
        }

        /// <summary>The history of the world so far, divided into ages.</summary>
        public List<Era> Tell() => SagaBuilder.Build(_events, _sim.Clock.Year);

        private void Add(float weight, string text, string? title = null, bool turningPoint = false)
            => _events.Add(new SagaEvent(_sim.Clock.Year, weight, text, title, turningPoint));

        private void OnWar(WarDeclaredEvent e)
        {
            string who = $"{e.Leader.FullName} of {e.Attacker.Name}";
            if (e.War.WasBetrayal) Add(8f, $"{who} betrayed {e.Defender.Name}, a sworn ally.", "the Broken Oath", true);
            else Add(4.5f, $"{who} went to war with {e.Defender.Name} over {e.War.Cause}.", WarName(e.War.Cause), true);
        }

        /// <summary>"a poisoned well" becomes "the War of the Poisoned Well".</summary>
        internal static string WarName(string cause)
        {
            if (cause.StartsWith("the killing of ")) return "the War for " + cause.Substring(15);
            if (cause.StartsWith("the loss of ")) return "the War for " + cause.Substring(12);
            if (cause.StartsWith("the sack of ")) return cause.Substring(12) + "'s Revenge";
            if (cause.Contains("tribute")) return "the Tribute War";
            if (cause == DiplomacySystem.ImaginedInsult) return "the Mad War";
            if (cause == "insults to the gods") return "the War for the Gods";
            int near = cause.IndexOf(" near "); // "the fishing waters near Oakreach"
            if (near > 0) cause = cause.Substring(0, near);
            foreach (var article in new[] { "a ", "an ", "the " })
                if (cause.StartsWith(article)) { cause = cause.Substring(article.Length); break; }
            return "the War of the " + string.Join(" ", cause.Split(' ').Select(w => w == "at" || w == "of" || w == "a" || w == "the" ? w : Capital(w)));
        }

        private void OnPeace(PeaceEvent e)
        {
            int dead = e.War.AttackerLosses + e.War.DefenderLosses;
            if (e.Winner == null) { if (dead >= 3) Add(3f, $"{e.Attacker.Name} and {e.Defender.Name} made peace with nothing gained, after {dead} deaths."); return; }
            var loser = e.Winner == e.Attacker ? e.Defender : e.Attacker;
            Add(3f + dead * 0.4f, e.WithTribute ? $"{loser.Name} gave in to {e.Winner.Name} and agreed to pay tribute." : $"{e.Winner.Name} won its war against {loser.Name}.");
        }

        private void OnArtifact(ArtifactEvent e)
        {
            float weight; string? title = null;
            switch (e.Change)
            {
                case ArtifactChange.Made: weight = e.Artifact.Quality; break;
                case ArtifactChange.Looted: weight = 3f; title = "the Loss of " + e.Artifact.Name; break;
                case ArtifactChange.Stolen: weight = 2.2f; title = "the Theft of " + e.Artifact.Name; break;
                case ArtifactChange.Returned: weight = 3.8f; title = "the Return of " + e.Artifact.Name; break;
                case ArtifactChange.Broken: weight = 3.8f; title = "the Breaking of " + e.Artifact.Name; break;
                case ArtifactChange.Found: weight = 2.5f; break;
                case ArtifactChange.Buried: case ArtifactChange.Lost: weight = 1.5f; break;
                default: return;
            }
            Add(weight + e.Artifact.Fame * 0.02f, e.Story + ".", title);
        }

        private void OnNewYear()
        {
            var last = _sim.Census.Years.LastOrDefault();
            if (last != null && last.CausesOfDeath.TryGetValue("starvation", out int starved) && starved >= 25)
                _events.Add(new SagaEvent(_sim.Clock.Year - 1, 4.2f, "hunger stalked the land.", "the Hungry Years"));
        }

        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
