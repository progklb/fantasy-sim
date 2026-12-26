using System.Linq;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;

namespace FantasySim.Simulation.History
{
    /// <summary>Fights between people and beasts. The reasons are the ones in <see cref="Disposition.Hostility"/> and the hunt.</summary>
    public sealed partial class FightRecorder
    {
        /// <summary>How near its village a beast must be before guardians, or a crowd of neighbours, go after it.</summary>
        private const int GuardedSteps = 10, MobSteps = 12;
        private const float Hungry = 0.45f, Starving = 0.9f;

        private void ExplainBeast(Clash clash, Creature beast, Creature person)
        {
            if (Find(person.Id, beast.Id) != null) clash.Reason = FightReason.StruckBack;
            else if (beast.CurrentBehaviour == "Hunt") clash.Reason = FightReason.Food;
            else if (beast.Species.Social == SocialStyle.Solitary && beast.Species.Diet == Diet.Omnivore) clash.Reason = FightReason.Territory;
        }

        private void ExplainAgainstBeast(Clash clash, Creature person, Creature beast)
        {
            var treasure = person.QuestArtifactId == 0 ? null : _sim.Artifacts.Registry.Get(person.QuestArtifactId);
            if (treasure != null && treasure.HolderId == beast.Id)
            {
                clash.Reason = FightReason.Quest;
                clash.Thing = treasure.Name;
            }
            else if (Find(beast.Id, person.Id) != null) clash.Reason = FightReason.StruckBack;
            else if (IsAfter(beast) == person)
            {
                clash.Reason = FightReason.StruckBack;
                _clashes.Remove(clash); // the beast began it, even if it has not landed a blow yet
                Open(beast, person);
                _clashes.Add(clash);
            }
            else if (person.CurrentBehaviour == "Hunt") clash.Reason = FightReason.Food;
            else if (OpponentOf(beast) is Creature friend && friend != person && Disposition.AreAllied(person, friend))
            {
                Open(beast, friend);
                clash.Reason = FightReason.Helping;
                clash.AboutId = friend.Id;
            }
            else if (_sim.Settlements.Get(person.SettlementId) is Settlement home)
            {
                int steps = home.Center.StepsTo(beast.Position);
                if (beast.Species.IsPredator && steps <= GuardedSteps && (person.Calling == Calling.Warrior || person.Calling == Calling.Ranger)) clash.Reason = FightReason.Guarding;
                else if (beast.Species.Maneater && steps <= MobSteps) clash.Reason = FightReason.Mob;
            }
        }

        // ---------------- Telling it ----------------

        private static string The(Creature beast) => "the " + beast.Species.Name.ToLowerInvariant();
        private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text.Substring(1);
        private string HomeOf(Creature c) => _sim.Settlements.Find(c.SettlementId)?.Name ?? "their village";

        private string? DescribeKillOfBeast(Clash clash, Creature beast, Creature killer)
        {
            string? why = WhyKilled(clash, beast, killer), past = PastOf(clash, beast, killer);
            string it = Capital(The(beast));
            if (past == null) return why;
            return why == null ? $"{it} {past}" : $"{why}. {(why.StartsWith(it, System.StringComparison.Ordinal) ? "It" : it)} {past}";
        }

        /// <summary>Whom the beast had killed before: the killer's own family, or else how many.</summary>
        private string? PastOf(Clash clash, Creature beast, Creature killer)
        {
            var victims = _killings.Where(k => k.KillerId == beast.Id && k.VictimId != clash.AboutId).Select(k => _sim.FindCreature(k.VictimId)).OfType<Creature>().ToList();
            if (victims.Count == 0) return null;
            if (victims.LastOrDefault(v => IsFamily(killer, v)) is Creature lost) return $"had already killed {lost.Label}, {WhoIs(lost, killer)}";
            return $"had already killed {(victims.Count == 1 ? victims[0].Label : NumberWords.Of(victims.Count) + " people")}";
        }

        private string? WhyKilled(Clash clash, Creature beast, Creature killer)
        {
            string it = The(beast);
            var about = _sim.FindCreature(clash.AboutId);
            switch (clash.Reason)
            {
                case FightReason.Quest: return $"{killer.Name} had come for {clash.Thing}, which {it} was keeping";
                case FightReason.Food: return $"{killer.Name} was hunting for food";
                case FightReason.StruckBack:
                    string fled = clash.WasChased ? ", but was running away by then" : "";
                    return Find(beast.Id, killer.Id)?.Reason switch
                    {
                        FightReason.Food => $"{Capital(it)} had been hunting {killer.Name}{fled}",
                        FightReason.Territory => $"{killer.Name} had come too close to it, and it attacked",
                        _ => $"{Capital(it)} had attacked {killer.Name} first{fled}",
                    };
                case FightReason.Helping when about != null:
                    string cause = about.KilledBy == beast.Id ? $", whom {it} had just killed" : Find(beast.Id, about.Id)?.Reason switch
                    {
                        FightReason.Food => $", whom {it} was hunting",
                        FightReason.Territory => $", whom {it} had attacked",
                        _ => "",
                    };
                    return $"{killer.Name} had come to help {about.Label}{cause}";
                case FightReason.Guarding: return Guarded(clash, beast, killer);
                case FightReason.Mob: return $"The people of {HomeOf(killer)} had gone after it together{(clash.WasAsleep ? " while it was asleep" : "")}";
                default: return null;
            }
        }

        /// <summary>The most common reason of all, so it is told in several ways. Which one depends on what happened, and never on a random number.</summary>
        private string Guarded(Clash clash, Creature beast, Creature guardian)
        {
            string home = HomeOf(guardian);
            string Say(params string[] ways) => ways[beast.Id.Value % ways.Length];
            if (beast.SleepsThroughUntil >= Now)
            {
                int hours = (int)(Now - clash.FirstTick) + 1;
                return $"{guardian.Name} had found it asleep near {home}, and it never woke up{(hours > 2 ? $", though it took {NumberWords.Of(hours)} hours" : "")}";
            }
            if (clash.WasAsleep && Find(beast.Id, guardian.Id) != null) return $"{guardian.Name} had found it asleep near {home}, and it woke up at the first blow";
            if (clash.WasAsleep) return Say($"{guardian.Name} had found it asleep near {home}", $"It had been sleeping near {home}", $"{guardian.Name} came by when it was lying asleep near {home}");
            if (clash.WasChased) return Say($"{Capital(The(beast))} had come too close to {home}, but was already running away", $"{guardian.Name} was chasing it away from {home}",
                $"It was running away from {home} when {guardian.Name} caught up with it", $"{guardian.Name} had seen it near {home}, and did not let it get away", $"It had turned back from {home}, but {guardian.Name} went after it");
            if (beast.Needs.Urgency(StandardNeeds.Hunger) >= Hungry) return $"{Capital(The(beast))} was hungry, and had come close to {home}";
            return Say($"{Capital(The(beast))} had come too close to {home}", $"{guardian.Name} was guarding {home}", $"{guardian.Name} did not want it any closer to {home}", $"{home} was too near for {guardian.Name} to let it be");
        }

        private string? DescribeKillByBeast(Clash clash, Creature dead, Creature beast)
        {
            string it = The(beast);
            bool chased = clash.WasChased && _sim.Clock.TicksToYears(Now - dead.BirthTick) >= OldEnoughToRun;
            switch (clash.Reason)
            {
                case FightReason.Food:
                    return $"{Capital(it)} was {(beast.Needs.Urgency(StandardNeeds.Hunger) >= Starving ? "starving" : "hungry")}{(chased ? $", and caught {dead.Name} as they ran away" : "")}";
                case FightReason.Territory: return $"{dead.Name} had come too close to it{(chased ? ", and was running away" : "")}";
                case FightReason.StruckBack when Find(dead.Id, beast.Id) is Clash first:
                    var about = _sim.FindCreature(first.AboutId);
                    string? purpose = first.Reason switch
                    {
                        FightReason.Quest => $"to get {first.Thing}",
                        FightReason.Helping when about != null => $"to help {about.Label}",
                        FightReason.Guarding => $"to keep it away from {HomeOf(dead)}",
                        FightReason.Mob => $"together with their neighbours, to keep it away from {HomeOf(dead)}",
                        _ => null,
                    };
                    return purpose == null ? $"{dead.Name} had attacked it first" : $"{dead.Name} had attacked it {purpose}";
                default: return null;
            }
        }
    }
}
