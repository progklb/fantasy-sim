using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    // Food for the hungry, peace between villages, and a home for someone who has none. These are told plainly: what happened, and why.
    internal sealed partial class AmbitionTeller
    {
        private string Other(Ambition a) => Village(a.OtherVillageId);
        private Creature? Sought(Ambition a) => _sim.FindCreature(a.PersonId);

        /// <summary>Whoever brought the news to their village. Null if they knew it without being told, or brought it themselves.</summary>
        private string? Source(Ambition a) => _sim.FindCreature(a.HeardFrom) is Creature t && t.Id != a.HolderId ? RumourSystem.Plain(t) : null;

        // ---------------- How it begins ----------------

        private string WantsToHelp(Creature c, Ambition a, Creature? about, string who)
        {
            string name = c.Name, place = Village(a.VillageId), kin = about == null ? "" : $"their {Kinship.WordFor(about, c)} {about.Name}";
            string? source = Source(a);
            string heard = source == null ? $"{who} heard" : $"{who} heard from {source}";
            switch (a.Kind)
            {
                case AmbitionKind.FeedVillage:
                    switch (a.Cause)
                    {
                        case AmbitionCause.Home: return Pick("feed-home", $"People in {place} have next to nothing left to eat. {c.Label} has promised to find food for everyone.", $"{c.Label} does not want to watch the people of {place} starve, and has made up their mind to find food for them.",
                            $"The larders of {place} are almost empty. {c.Label} wants to fill them again.");
                        case AmbitionCause.Family: return Pick("feed-kin", $"{heard} that people in {place} were starving. {Upper(kin)} lives there, and {name} wants to bring them food.", $"{Upper(kin)} lives in {place}, where people have had next to nothing to eat. {c.Label} wants to bring food to the whole village.");
                        case AmbitionCause.Calling: return Pick("feed-again", $"{heard} that people in {place} were starving. {name} has fed the hungry before, and wants to do it again.");
                        default: return Pick("feed", $"{heard} that people in {place} were starving, and wants to bring them food.", $"{heard} that there was next to nothing left to eat in {place}. It is not their village, but {name} has made up their mind to help.",
                            $"{heard} about the hunger in {place}, and could not stop thinking about it. {name} wants to bring them food.");
                    }
                case AmbitionKind.MakePeace:
                    string other = Other(a), over = a.Matter == null ? "" : $" over {a.Matter}";
                    if (a.WarId == 0) return a.Cause == AmbitionCause.Family
                        ? $"{place} and {other} have fallen out{over}. {who} has family in both, and wants to make peace between them before it comes to a war."
                        : Pick("peace-quarrel", $"{place} and {other} have fallen out{over}. {who} wants to settle it before it comes to a war.", $"{who} thinks that the quarrel between {place} and {other}{over} has gone on for long enough, and wants to end it.");
                    switch (a.Cause)
                    {
                        case AmbitionCause.Bereaved: return Pick("peace-kin", $"{Upper(kin)} was killed in the war between {place} and {other}. {who} does not want revenge. They want the war to end.", $"{who} lost {kin} in the war with {other}, and has made up their mind that nobody else will die in it. They want to make peace.");
                        case AmbitionCause.Family: return $"{place} and {other} are at war{over}, and {kin} lives in {_sim.Settlements.Find(about?.SettlementId ?? 0)?.Name ?? "one of them"}. {who} wants to make peace.";
                        case AmbitionCause.War: return Pick("peace", $"{who} is against the war with {other}{over}, and wants to make peace.", $"{who} wants to end the war between {place} and {other} by talking to both leaders.", $"{place} and {other} are at war{over}. {who} thinks that it is not worth anyone's life, and wants to make peace.");
                        case AmbitionCause.Calling: return $"{heard} about the war between {place} and {other}. {name} has made peace before, and wants to do it again.";
                        default: return Pick("peace-far", $"{heard} that {place} and {other} were at war{over}. It is not their war, but {name} wants to end it.", $"{heard} about the war between {place} and {other}, and wants to make peace between them.");
                    }
                default:
                    var gone = Sought(a);
                    string whom = gone?.Label ?? "someone", from = LeftFrom(a) is string old ? " " + old : "", live = gone != null && gone.GangId != 0 ? $"lives with robbers now" : "has nowhere to go";
                    string because = a.Matter == null ? "" : $", because {a.Matter}";
                    string left = a.Matter == null ? from == "" ? "" : $"has left{from}, and " : from == "" ? "" : $"was sent away from{from}{because}, and ";
                    string news = source == null ? "" : $" {name} heard about it from {source}.";
                    string bond = gone == null ? "" : Kinship.WordFor(gone, c);
                    if (a.Cause == AmbitionCause.Family) return Pick("home-kin", $"{whom} {left}{live}.{news} {who} is their {(gone == null ? "" : Kinship.WordFor(c, gone))}, and wants to find them and bring them home.",
                        $"{who} wants to find their {bond} {gone?.Name}, who {left}{live}, and bring them home to {place}.{news}");
                    if (a.Cause == AmbitionCause.Friend) return Pick("home-friend", $"{whom} {left}{live}.{news} {who} is a friend of theirs, and wants to bring them to {place}.", $"{who} misses {whom}, who {left}{live}. They want to find {gone?.Name}, and bring them to {place}.{news}");
                    return Pick("home", $"{whom} {left}{live}.{news} {who} wants to find them and give them a home in {place}.", $"{who} does not think that anyone should have to live alone in the wild. They want to find {whom}, who {left}{live}, and bring them to {place}.{news}");
            }
        }

        /// <summary>The village that someone who is sought used to live in.</summary>
        private string? LeftFrom(Ambition a) => _sim.Rumours.All.LastOrDefault(r => r.Kind == RumourKind.Homeless && r.DoneBy == a.PersonId) is Rumour r ? Village(r.VillageId) : null;

        // ---------------- On the way ----------------

        private string PlanToHelp(Creature c, Ambition a, PlanStep step, string other)
        {
            string there = Village(step.VillageId);
            return step.Kind switch
            {
                PlanStepKind.AskForFood => $"{c.Name} wants to ask {other} for some of the food in {there}.",
                PlanStepKind.GatherFood => $"{c.Name} is hunting and gathering, to have something to bring.",
                PlanStepKind.StealFood => $"{c.Name} means to take food from {there} at night.",
                PlanStepKind.CarryFood => $"{c.Name} is on the way to {there} with food.",
                PlanStepKind.AskForPeace => $"{c.Name} is going to ask {other}, who leads {there}, to make peace.",
                PlanStepKind.FindVoice => $"{c.Name} hopes that {other} will speak up for peace in {there}.",
                PlanStepKind.OfferTreasure => $"{c.Name} is going to offer {other} their greatest treasure for peace.",
                PlanStepKind.AskForHome => $"{c.Name} is going to ask {other} to let {Sought(a)?.Name ?? "them"} live in {there}.",
                PlanStepKind.Seek => $"{c.Name} is looking for {other}.",
                _ => $"{c.Name} is on the way to {there} with {other}.",
            };
        }

        private (string, int)? StepToHelp(Creature c, Ambition a, PlanStep step, Creature? with)
        {
            bool isDone = step.State == PlanStepState.Done, wasRefused = step.State == PlanStepState.Failed && step.Result == -1;
            if (step.State == PlanStepState.Doing) return null;
            string who = c.Label, name = c.Name, other = with?.Label ?? "someone", place = Village(a.VillageId), there = Village(step.VillageId);
            string leads = with != null && with.SettlementId == step.VillageId ? $"{other}, who leads {there}," : other;
            switch (step.Kind)
            {
                case PlanStepKind.AskForFood:
                    if (isDone) return (Pick("food-yes", $"{who} asked {leads} for food for {place}, and got it.", $"{leads} gave {who} food from the larders of {there}, to bring to {place}.", $"{who} told {leads} about the hunger in {place}. {with?.Name} agreed to share the food of {there}."), 1);
                    return wasRefused ? (Pick("food-no", $"{who} asked {leads} for food for the people of {place}. {with?.Name} refused.", $"{leads} refused to give {who} any food for {place}."), 1) : ((string, int)?)null;
                case PlanStepKind.GatherFood:
                    if (wasRefused) return a.Count(PlanStepKind.GatherFood, PlanStepState.Failed) > 1 ? ((string, int)?)null : (Pick("food-none", $"{who} went hunting and gathering for the people of {place}, and found next to nothing.", $"{who} came home from the woods with an empty sack. There will be no food for {place} yet."), 1);
                    if (!isDone) return null;
                    return (a.Steps.Any(p => p.Kind == PlanStepKind.AskForFood && p.State == PlanStepState.Failed) ? $"Nobody would give {who} any more food for {place}, so {name} went hunting and gathering instead."
                        : Pick("food-gather", $"{who} went hunting and gathering, to have food to bring to {place}.", $"No village nearby had food to spare, so {who} went to hunt and gather some for {place}."), 1);
                case PlanStepKind.StealFood:
                    if (isDone) return (Pick("food-steal", $"{there} would not give {who} any food for {place}. {name} came back at night and took it.", $"At night {who} emptied a larder in {there}, which had refused to share its food, to bring it to {place}."), 2);
                    return wasRefused ? (Pick("food-caught", $"{who} tried to steal food from {there} for the people of {place}, and was caught. {other} is furious.", $"{other} caught {who} in a larder in {there}, with a sack of food for {place}, and took it back."), 2) : ((string, int)?)null;
                case PlanStepKind.CarryFood:
                    if (!isDone) return null;
                    return a.Given >= a.Promised ? null : ((string, int)?)(Pick("food-first", $"{who} brought food to {place}. It is not enough yet, and {name} is going back for more.", $"{who} came to {place} with food, and promised to bring more."), 2);
                case PlanStepKind.AskForPeace:
                    string enemy = step.VillageId == a.VillageId ? Other(a) : place;
                    if (isDone) return a.Supporters.Count > 1 ? ((string, int)?)null : (Pick("peace-yes", $"{who} asked {leads} to make peace with {enemy}. {with?.Name} agreed, if {enemy} wants it, too.", $"{leads} promised {who} to make peace with {enemy}, if {enemy} does the same."), 2);
                    return wasRefused ? (a.Steps.Count(p => p.Kind == PlanStepKind.AskForPeace && p.With == step.With && p.State == PlanStepState.Failed) > 1
                        ? !a.Steps.Any(p => p.Kind == PlanStepKind.FindVoice && p.VillageId == step.VillageId && p.State == PlanStepState.Done) ? $"{who} asked {leads} for peace with {enemy} once more. {with?.Name} refused again."
                        : $"{who} asked {leads} for peace with {enemy} once more. {with?.Name} refused again, although people in {there} had spoken up for it."
                        : Pick("peace-no", $"{who} asked {leads} to make peace with {enemy}. {with?.Name} refused.", $"{leads} does not want peace with {enemy}, and told {who} so."), 2) : ((string, int)?)null;
                case PlanStepKind.FindVoice:
                    return isDone ? (Pick("peace-voice", $"{other} of {there} told {who} that they want peace, too, and has told everyone in the village so.", $"{who} has talked to {other} of {there}, who will ask their leader to make peace."), 1) : ((string, int)?)null;
                case PlanStepKind.OfferTreasure: return null; // told with the treasure itself
                case PlanStepKind.AskForHome:
                    string whom = Sought(a)?.Label ?? "someone";
                    if (isDone) return (Pick("home-yes", $"{who} asked {leads} to let {whom} live there. {with?.Name} agreed.", $"{leads} told {who} that {whom} may come and live there."), 2);
                    return wasRefused ? (Pick("home-no", $"{who} asked {leads} to let {whom} live there. {with?.Name} refused.", $"{leads} does not want {whom} in the village, whatever {who} says."), 2) : ((string, int)?)null;
                case PlanStepKind.Seek:
                    if (isDone) return (step.Result != 0
                        ? Pick("seek-gang", $"{who} went to the robbers' camp and asked {other} to leave with them. {with?.Name} came along.", $"{who} found {other} among the robbers, and talked them into leaving. {with?.Name} will live in {there}.")
                        : Pick("seek", $"{who} found {other}, and asked them to come and live in {there}. {with?.Name} said yes.", $"{who} looked for {other} until they found them. {with?.Name} will live in {there} from now on."), 2);
                    return wasRefused ? (with?.GangId != 0 ? $"{who} went to the robbers' camp and asked {other} to come home. {with?.Name} refused, and stays with the robbers."
                        : Pick("seek-no", $"{who} found {other}, and asked them to come and live in {there}. {with?.Name} did not want to.", $"{who} found {other}, who would rather be alone, and did not come along."), 2) : ((string, int)?)null;
                default: return null;
            }
        }

        // ---------------- How it ends ----------------

        private (string, int)? Helped(Creature c, Ambition a)
        {
            string who = c.Label, name = c.Name, place = Village(a.VillageId);
            switch (a.Kind)
            {
                case AmbitionKind.FeedVillage:
                    var last = a.Steps.LastOrDefault(s => s.Kind == PlanStepKind.CarryFood);
                    int trips = a.Count(PlanStepKind.CarryFood, PlanStepState.Done);
                    string stolen = a.Count(PlanStepKind.StealFood, PlanStepState.Done) > 0 ? " Some of it was stolen." : "";
                    string times = trips > 1 ? $" It was the {(trips == 2 ? "second" : trips == 3 ? "third" : trips == 4 ? "fourth" : "fifth")} time that they had come." : "";
                    return ((last?.Result == 2 ? Pick("feed-end", $"{who} brought food to {place}, where people were starving, and shared it out.", $"{place} was starving when {who} came with food for everyone.", $"People in {place} had nothing left to eat, until {who} came with food.")
                        : Pick("feed-end-late", $"{who} brought food to {place}, where the larders had been almost empty.", $"{who} came to {place} with food for everyone. The worst of the hunger was over, but everyone was glad of it.")) + times + stolen, 3);
                case AmbitionKind.MakePeace:
                    string price = a.Steps.LastOrDefault(s => s.Kind == PlanStepKind.OfferTreasure && s.State == PlanStepState.Done && a.Supporters.Contains(s.With)) is PlanStep gift && _sim.Artifacts.Registry.Get(gift.Result) is Artifact t ? $" {name} had given away {t.Name} for it." : "";
                    return ((a.WarId == 0 ? Pick("peace-end-quarrel", $"{place} and {Other(a)} have settled their quarrel{(a.Matter == null ? "" : " over " + a.Matter)}, because {who} had talked to both leaders.", $"{who} has made peace between {place} and {Other(a)}, which had fallen out{(a.Matter == null ? "" : " over " + a.Matter)}.")
                        : Pick("peace-end", $"It was {who} who had talked to both leaders until they agreed.", $"{who} had gone from one leader to the other, and had asked both of them to end the war.", $"That was the work of {who}, who had asked both leaders for peace.")) + price, 3);
                default:
                    var gone = Sought(a);
                    string kin = gone != null && a.Cause == AmbitionCause.Family ? $", their {Kinship.WordFor(gone, c)}," : "";
                    string where = gone != null && c.SettlementId != a.VillageId && _sim.Settlements.Get(c.SettlementId) is Settlement home ? $" {home.Name} would not have them, but {place} did." : "";
                    return (Pick("home-end", $"{who} brought {gone?.Label}{kin} to {place}, where they live now.", $"{gone?.Label} has a home in {place} again, because {who} went to look for them.").Replace(" again,", LeftFrom(a) == place ? " again," : ",") + where, 3);
            }
        }

        private (string, int)? CouldNotHelp(Creature c, Ambition a)
        {
            string who = c.Label, name = c.Name, place = Village(a.VillageId);
            switch (a.Kind)
            {
                case AmbitionKind.FeedVillage:
                    return _sim.Settlements.Get(a.VillageId) == null ? ($"{who} had wanted to bring food to {place}. Nobody lives there any more.", 2)
                        : a.Given > 0f ? (Pick("feed-up-some", $"{who} has brought {place} all the food that they could find."), 1)
                        : (Pick("feed-up", $"{who} could not find any food for {place}, and has given up.", $"{who} had promised to bring food to {place}, and has not found any."), 2);
                case AmbitionKind.MakePeace:
                    if (a.State == AmbitionState.Overtaken) return a.WarId == 0 || !a.Tried(PlanStepKind.AskForPeace) ? ((string, int)?)null : ($"The war between {place} and {Other(a)} was over before {who} could end it.", 1);
                    return (a.WarId != 0 ? Pick("peace-up", $"{who} could not talk {place} and {Other(a)} into making peace, and has given up. The war goes on.", $"{who} has given up on peace between {place} and {Other(a)}. The leaders will not listen.")
                        : $"{who} could not settle the quarrel between {place} and {Other(a)}, and has given up.", 2);
                default:
                    var gone = Sought(a);
                    if (gone == null) return null;
                    if (a.State == AmbitionState.Overtaken) return !gone.IsAlive ? ((string, int)?)null : ($"{gone.Label} found a home in {Village(gone.SettlementId)}, before {who} could find them.", 1);
                    return a.Steps.Any(s => s.Kind == PlanStepKind.Seek && s.Result == -1) ? (Pick("home-up", $"{who} has given up on bringing {gone.Label} home. {gone.Name} does not want to come.", $"{who} does not look for {gone.Label} any more, because {gone.Name} does not want to be found."), 1)
                        : (Pick("home-up-none", $"{who} could not find a village that would have {gone.Label}, and has given up."), 2);
            }
        }

        // ---------------- What had happened ----------------

        private IEnumerable<string> BeforeHelping(Creature c, Ambition a, Creature? about)
        {
            if (_sim.FindCreature(a.HeardFrom) is Creature teller && teller != c && _sim.Settlements.Find(teller.SettlementId) is Settlement from && from.Id != c.SettlementId)
                yield return $"{RumourSystem.Plain(teller)} had come from {from.Name} with the news.";
            if (a.Kind == AmbitionKind.MakePeace && WarOf(a) is War war)
            {
                int dead = war.AttackerLosses + war.DefenderLosses;
                yield return $"The war {Began(war)}, had been going on for {Length(Now - war.StartedTick)}, and had cost {(dead == 0 ? "nobody their life" : dead == 1 ? "one life" : NumberWords.Of(dead) + " lives")}.".Replace(", had been", " had been");
                if (about != null && a.Cause == AmbitionCause.Bereaved) yield return Together(c, about);
            }
            if (a.Cause == AmbitionCause.Calling && _sim.Ambitions.All.LastOrDefault(x => x != a && x.HolderId == c.Id && x.Kind == a.Kind && x.State == AmbitionState.Achieved) is Ambition earlier)
                yield return a.Kind switch
                {
                    AmbitionKind.FeedVillage => $"They had brought food to {Village(earlier.VillageId)}{Ago(earlier.EndedTick)}.",
                    AmbitionKind.MakePeace => $"They had made peace between {Village(earlier.VillageId)} and {Village(earlier.OtherVillageId)}{Ago(earlier.EndedTick)}.",
                    _ => $"They had found a home for {Sought(earlier)?.Label ?? "someone else"}{Ago(earlier.EndedTick)}.",
                };
            if (a.Kind == AmbitionKind.BringHome && about != null && a.Cause != AmbitionCause.Nature) yield return Together(c, about);
        }

        private War? WarOf(Ambition a) => a.WarId == 0 ? null : _sim.Diplomacy.Ledger.History.FirstOrDefault(w => w.Id == a.WarId);
    }
}
