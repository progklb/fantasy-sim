using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Groundwork.Foundation;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Puts ambitions and plans into words, for the chronicle, for people's lives and for whoever watches them. It only looks: it takes
    /// no random numbers and changes nothing, so the world is the same without it.
    /// </summary>
    internal sealed partial class AmbitionTeller
    {
        private readonly Simulation _sim;

        internal AmbitionTeller(Simulation sim)
        {
            _sim = sim;
            sim.Events.Subscribe<LeaderChangedEvent>(OnLeader);
        }

        // ---------------- What they want ----------------

        /// <summary>"to lead Oakreach", for after "wants" or "had wanted".</summary>
        internal string Goal(Ambition a)
        {
            switch (a.Kind)
            {
                case AmbitionKind.Lead: return "to lead " + Village(a.VillageId);
                case AmbitionKind.GreatWizard: return "to be the greatest wizard alive";
                case AmbitionKind.ArmyOfTheDead: return $"to lead an army of the dead against {Village(a.VillageId)}";
                case AmbitionKind.Slay: return $"to kill {_sim.FindCreature(a.PreyId)?.Label ?? "a beast"}";
                case AmbitionKind.FeedVillage: return $"to bring food to {Village(a.VillageId)}";
                case AmbitionKind.MakePeace: return $"to make peace between {Village(a.VillageId)} and {Village(a.OtherVillageId)}";
                case AmbitionKind.BringHome: return $"to find {_sim.FindCreature(a.PersonId)?.Label ?? "someone"} a home in {Village(a.VillageId)}";
                default: return $"to find {_sim.Artifacts.Registry.Get(a.ArtifactId)?.Name ?? "a lost treasure"}";
            }
        }

        /// <summary>What someone is doing about it now, as a sentence. Null if they are between two steps.</summary>
        internal string? Plan(Creature c, Ambition a)
        {
            if (!(a.Step is PlanStep step)) return null;
            string other = _sim.FindCreature(step.With) is Creature o ? o.Label : "someone";
            string place = Village(a.VillageId);
            switch (step.Kind)
            {
                case PlanStepKind.Study: return $"{c.Name} {Practice(step.Ability)} to become {Better(step.Ability)}.";
                case PlanStepKind.Learn: return step.HasBegun ? $"{other} is teaching {c.Name} to be {Better(step.Ability)}." : $"{c.Name} hopes that {other} will teach them to be {Better(step.Ability)}.";
                case PlanStepKind.Order: return step.HasBegun ? $"{c.Name} works for {other}, who is making something for them that will make them {Better(step.Ability)}." : $"{c.Name} wants {other} to make something for them that will make them {Better(step.Ability)}.";
                case PlanStepKind.WinOver: return $"{c.Name} is trying to win over {other}.";
                case PlanStepKind.Challenge: return $"{c.Name} is about to ask {place} to choose.";
                case PlanStepKind.Duel: return $"{c.Name} is going to settle it with {other}.";
                case PlanStepKind.ForbiddenArts: return $"{c.Name} is learning how to speak to the dead.";
                case PlanStepKind.Withdraw: return $"{c.Name} is looking for a place where nobody comes.";
                case PlanStepKind.BindDead: return $"{c.Name} is on the way to the grave of {other}.";
                case PlanStepKind.March: return step.HasBegun ? $"{c.Name} is leading the dead against {place}." : $"{c.Name} is on the way to {place}, to call the dead.";
                case PlanStepKind.Rally: return $"{c.Name} is asking {other} to come along.";
                case PlanStepKind.Hunt: return $"{c.Name} is hunting {other}.";
                case PlanStepKind.AskAround: return $"{c.Name} wants to ask {other} what they know.";
                case PlanStepKind.AskForFood: case PlanStepKind.GatherFood: case PlanStepKind.StealFood: case PlanStepKind.CarryFood: case PlanStepKind.AskForPeace: case PlanStepKind.FindVoice:
                case PlanStepKind.OfferTreasure: case PlanStepKind.AskForHome: case PlanStepKind.Seek: case PlanStepKind.LeadHome:
                    return PlanToHelp(c, a, step, other);
                default: return $"{c.Name} has gone to look where it should be.";
            }
        }

        private static string Practice(Ability? ability) => ability switch
        {
            Ability.Intelligence => "is studying",
            Ability.Charisma => "is practising speeches",
            Ability.Wisdom => "is meditating",
            _ => "is training",
        };

        private static string Better(Ability? ability) => ability switch
        {
            Ability.Strength => "stronger",
            Ability.Dexterity => "quicker",
            Ability.Constitution => "tougher",
            Ability.Intelligence => "cleverer",
            Ability.Wisdom => "wiser",
            _ => "a better speaker",
        };

        // ---------------- How it begins ----------------

        /// <summary>The line for someone who finds out what they want.</summary>
        internal string Formed(Creature c, Ambition a)
        {
            var about = _sim.FindCreature(a.AboutId);
            string who = c.Label + Of(c), other = about?.Label ?? "", name = c.Name, place = Village(a.VillageId), goal = Goal(a);
            string kin = about == null ? "" : $"their {Kinship.WordFor(about, c)} {about.Name}";
            switch (a.Kind)
            {
                case AmbitionKind.Lead:
                    switch (a.Cause)
                    {
                        case AmbitionCause.Lost: return Pick("lead-lost", $"{c.Label} once led {place}, and has made up their mind to do so again. {other} is in the way.",
                            $"{c.Label} has not got used to {other} leading {place}, which was theirs to lead before. They want it back.",
                            $"{place} was led by {c.Label} once. Now it is led by {other}, and {name} means to change that.", $"{c.Label} thinks that {place} was better off when they led it themselves, and wants to take it back from {other}.");
                        case AmbitionCause.Inheritance: return Pick("lead-inheritance", $"{other} once led {place}. {c.Label}, their child, thinks that it should stay in the family.",
                            $"{c.Label} wants to lead {place}, as their {Kinship.WordFor(about!, c)} {about!.Name} did.");
                        case AmbitionCause.Dislike: return Pick("lead-dislike", $"{c.Label} has had enough of {other}, and wants to lead {place} in their place.",
                            $"{c.Label} can't stand {other}[, and says so to anyone who will listen]. They have made up their mind to lead {place} themselves.",
                            $"{place} deserves better than {other}, says {c.Label}, and wants to lead it instead.");
                        case AmbitionCause.Power: return Pick("lead-power", $"There is nobody in {place} who could stop {c.Label} any more. They want to lead it.",
                            $"{c.Label} is too powerful to be told what to do by {other}, and means to lead {place} themselves.");
                        default: return Pick("lead", $"{c.Label} wants to lead {place}. {other} does not know it yet.", $"{c.Label} has made up their mind: one day they will lead {place}.",
                            $"{c.Label} believes that they would lead {place} better than {other} does.",
                            $"{c.Label} has told a few friends that they want to lead {place}. {other} has not heard about it.", $"{c.Label} looks at the way {other} leads {place}, and thinks: that should be me.");
                    }
                case AmbitionKind.GreatWizard:
                    if (a.Cause == AmbitionCause.Envy) return Pick("wizard-envy", $"{who} can't bear that {other} is the better wizard. They want to be the greatest one alive.",
                        $"Wherever {who} goes, people talk about the magic of {other}. {name} has made up their mind to become the greater of the two.");
                    return Pick("wizard", $"{who} wants to be the greatest wizard alive.", $"{who} has made up their mind to become the greatest wizard alive[, however long it takes].",
                        $"{who} is a wizard, but that is not enough for them. They want to be the best there is.", $"One day, {who} wants every wizard alive to know their name, and to be afraid of a duel with them.");
                case AmbitionKind.ArmyOfTheDead: return Turned(c, a, about, who, place);
                case AmbitionKind.FeedVillage: case AmbitionKind.MakePeace: case AmbitionKind.BringHome: return WantsToHelp(c, a, about, who);
                case AmbitionKind.Slay:
                    var prey = _sim.FindCreature(a.PreyId);
                    string beast = prey?.Label ?? "the beast", deed = prey != null && prey.Species.IsSapient ? $"The dead of {beast}" : Upper(beast), whose = prey != null && prey.Species.IsSapient ? "whose dead" : "which";
                    if (prey != null && _sim.Dragons.Of(prey) is Dragons.Terror terror && a.Cause != AmbitionCause.Bereaved) return WantsTheDragon(c, a, prey, terror, who, place);
                    switch (a.Cause)
                    {
                        case AmbitionCause.Bereaved: return Pick("slay-kin", $"{deed} killed {kin}. {who} has sworn to kill {(prey?.Species.IsSapient == true ? "them" : "it")}.", $"{who} will not rest until {beast}, {whose} killed {kin}, is dead.",
                            $"At the grave of {kin}, {c.Label} swore to kill {beast}.",
                            $"{who} buried {kin}, and then began to sharpen their weapon. {Upper(beast)}, {whose} killed {about!.Name}, is still out there.", $"{who} has only one thing on their mind since {beast}, {whose} killed {kin}, got away: to kill {(prey?.Species.IsSapient == true ? "them" : "it")}.");
                        case AmbitionCause.Neighbour: return Pick("slay-neighbour", $"After the death of {other}, {who} promised the village that {beast} would not kill anyone else.",
                            $"Somebody has to do something about {beast}, {whose} killed {other}. {who} says that it will be them.");
                        case AmbitionCause.Calling: return Pick("slay-again", $"{who} has done this before. {deed} is next.", $"{who} has heard about {beast}, and has taken up their weapon again.");
                        default: return Pick("slay", $"{deed} has killed people from around here. {who} wants to put an end to it.", $"{who} has made up their mind to kill {beast}, so that people can sleep again.",
                            $"{who} does not want to wait until {deed.Substring(0, 1).ToLowerInvariant() + deed.Substring(1)} {(prey?.Species.IsSapient == true ? "come" : "comes")} back, and wants to go and kill {(prey?.Species.IsSapient == true ? "them" : "it")} first.");
                    }
                default:
                    var t = _sim.Artifacts.Registry.Get(a.ArtifactId);
                    string what = t?.Name ?? "a lost treasure", kind = t == null ? "" : $", {Article(t.Kind.ToString().ToLowerInvariant())}";
                    if (a.Cause == AmbitionCause.Inheritance) return Pick("treasure-kin", $"{what} once belonged to {kin}. {who} wants to find it.", $"{who} has made up their mind to find {what}, which {kin} used to carry.");
                    if (t != null && t.IsForgotten) return Pick("treasure-old", $"{who} has heard an old song about {what}{kind} that nobody has seen since before the first year. They want to find it.",
                        $"Most people say that {what} is only a story. {who} wants to know how much of it is true, and to find it.", $"{who} has made up their mind to find {what}{kind} from before the first year.",
                        $"{who} does not believe that {what}{kind} from the old songs, is gone for good. They want to be the one who finds it.", $"Nobody has seen {what} since before the first year. {who} wants to be the one who finds it.");
                    return Pick("treasure", $"{who} wants to find {what}, which has been missing for years.", $"{who} can't stop thinking about {what}, and wants to find out where it went.");
            }
        }

        /// <summary>The line for a wizard who turns to the dead. It always says what the village has done to them, or that it has done nothing.</summary>
        private string Turned(Creature c, Ambition a, Creature? about, string who, string place)
        {
            string name = c.Name, other = about?.Label ?? "", kin = about == null ? "" : $"their {Kinship.WordFor(about, c)} {about.Name}", home = _sim.Settlements.Get(c.SettlementId)?.Name ?? "Their village";
            string matter = a.Matter == null ? "" : $" over {a.Matter}";
            switch (a.Cause)
            {
                case AmbitionCause.Bereaved:
                    var killer = _sim.FindCreature(about?.KilledBy ?? EntityId.None);
                    if (killer == null) return $"Someone from {place} killed {kin}. {who} has sworn to answer that with an army of the dead.";
                    if (!killer.IsAlive) return Pick("army-kin-late", $"{killer.Label} of {place} killed {kin}, and is dead now, too. That is not enough for {who}, who wants to lead an army of the dead against the whole village.",
                        $"{who} blames all of {place} for the death of {kin}, although {killer.Label}, who killed them, is dead. They want to go there with an army of the dead.",
                        $"{killer.Label}, who killed {kin}, is dead. {who} wants {place} to pay for it all the same, and to lead an army of the dead there.");
                    return Pick("army-kin", $"{killer.Label} of {place} killed {kin}. {who} has sworn to answer that with an army of the dead.",
                        $"{who} wants an army of the dead, to lead it against {place}. {killer.Label}, who killed {kin}, lives there.",
                        $"{who} has sworn that {place} will pay for the death of {kin}, whom {killer.Label} killed. They want to raise the dead to see to it.");
                case AmbitionCause.War: return Pick("army-war", $"{who} thinks that there is a quicker way to end the war with {place}: an army of the dead.",
                    $"{who} has seen enough of the war with {place}. They want to end it with an army that can't be killed twice.",
                    $"{home} is at war with {place}{matter}. {who} thinks that the dead should do the fighting, and wants to lead them.");
                case AmbitionCause.Defeat: return Pick("army-defeat", $"{home} lost its war against {place}. {who} wants to fight it again, with an army of the dead.",
                    $"{who} can't forget that {place} won the war{matter}. They want to go back with an army of the dead.");
                case AmbitionCause.Grievance: return Pick("army-grievance", $"There is bad blood between {home} and {place}{matter}. {who} wants to settle it with an army of the dead.",
                    $"{c.Label} thinks that {home} has waited long enough to settle its quarrel with {place}{matter}. They want an army of the dead for it.");
                case AmbitionCause.Banished: return Pick("army-banished", $"{place} sent {c.Label} away, because {a.Matter}. {name} wants to go back there with an army of the dead.",
                    $"{who} has not forgotten that {place} sent them away. They want to come back at the head of an army of the dead.");
                case AmbitionCause.Wronged: return Pick("army-wronged", $"{who} has not forgotten that {other} of {place} {a.Matter}, and wants to lead an army of the dead there.",
                    $"{who} wants to raise the dead, and to lead them against {place}, where {other} lives, who {a.Matter}.");
                case AmbitionCause.Rejected: return Pick("army-rejected", $"{place} did not want {c.Label} to lead it. Now {name} wants to lead the dead against {place}.",
                    $"{c.Label} asked for {place}, and did not get it. Now they want to take it with an army of the dead.");
                case AmbitionCause.Dislike: return Pick("army-dislike", $"{who} hates {other} so much that they want to raise the dead against their own village.",
                    $"{who} would rather see {place} fall to an army of the dead than see {other} lead it any longer. They want to raise that army themselves.");
                default:
                    string near = IsNearest(c, a) ? "It is only the nearest village" : "It is only close by";
                    return a.Cause == AmbitionCause.Power
                        ? Pick("army-power", $"{who} has nothing left to learn from the living, and wants an army of the dead. They have nothing against {place}. {near}, and will do to try it on.",
                            $"{who} wants to see what an army of the dead can do, and has chosen {place} for it. Nobody there has ever done them any harm. {near}.")
                        : Pick("army", $"{who} wants to raise the dead, and to lead them against {place}. Nobody there has ever done them any harm. {near}.",
                            $"{who} dreams of an army of the dead, and wants to see it march on {place}. They have nothing against anyone there. {near}.");
            }
        }

        private bool IsNearest(Creature c, Ambition a)
            => _sim.Settlements.Get(c.SettlementId) is Settlement home && _sim.Settlements.Get(a.VillageId) is Settlement target
               && _sim.Settlements.All.All(v => v == home || v == target || v.Center.StepsTo(home.Center) >= target.Center.StepsTo(home.Center));

        // ---------------- On the way ----------------

        /// <summary>The line for a step that has begun, worked or failed. Null for what nobody would talk about.</summary>
        internal (string Text, int Importance)? Step(Creature c, Ambition a, PlanStep step, Creature? with)
        {
            bool isDone = step.State == PlanStepState.Done, isDoing = step.State == PlanStepState.Doing;
            string who = c.Label, name = c.Name, other = with?.Label ?? "", place = Village(a.VillageId);
            bool wasRefused = step.State == PlanStepState.Failed && !step.HasBegun && _sim.Clock.Tick <= step.Until;
            switch (step.Kind)
            {
                case PlanStepKind.Study:
                    if (step.Result == -1) return (Pick("study-wrong", $"A spell went wrong while {who} was practising alone, and burned them badly.", $"{who} tried a spell that was too much for them, and barely lived."), 2);
                    if (!isDone || step.Result == 0 || step.Result != 1 && step.Result != _sim.Config.Tuning.Ambitions.MostLearned) return null;
                    return (step.Result > 1 ? $"It took a lot of work, but {who} is as {Good(step.Ability)} as they will ever be." : Studied(who, step), 1);
                case PlanStepKind.Learn:
                    if (wasRefused && a.Count(step.Kind, PlanStepState.Failed) > 1) return null;
                    if (wasRefused) return (Pick("learn-no", $"{who} asked {other} to teach them. {with?.Name} said no.", $"{other} would not teach {who}[, and did not say why]."), 1);
                    return isDone && (step.Result == 1 || step.Result == 3) ? (Pick("learn", $"{other} taught {who}, who is {Better(step.Ability)} for it.", $"{who} went to {other} to learn, and came home {Better(step.Ability)}."), 1) : ((string, int)?)null;
                case PlanStepKind.Order:
                    return wasRefused ? (Pick("order-no", $"{who} wanted {other} to make something for them. {with?.Name} would not.", $"{other} did not want to work for {who}."), 1) : ((string, int)?)null; // a finished work is told as a treasure
                case PlanStepKind.WinOver:
                    string leader = _sim.Creatures.Get(_sim.Settlements.Get(a.VillageId)?.LeaderId ?? EntityId.None)?.Name ?? "the leader";
                    if (step.Result == -1) return (Pick("betrayed", $"{who} asked {other} to help them against {leader}. {with?.Name} went straight to {leader} and told them.",
                        $"{other} told {leader} what {who} had asked of them, and {leader} has not forgotten it."), 2);
                    if (!isDone || step.Result != 1 && step.Result != 4) return null;
                    return (step.Result > 1 ? $"{other} is the fourth in {place} who would rather follow {who} than {leader}." : Pick("won-over", $"{other} promised {who} to stand by them against {leader}.",
                        $"{who} has found someone who would follow them: {other} thinks, too, that {leader} should not lead {place} any longer."), 1);
                case PlanStepKind.Challenge:
                    if (isDone) return (Pick("challenge", $"{who} asked the people of {place} to choose who should lead them.", $"{who} stood up in front of everyone in {place} and said that it was time to choose a leader.", $"{who} called the people of {place} together, and asked them to choose who should lead the village."), 2);
                    if (isDoing || !step.HasBegun) return null;
                    string chosen = _sim.Creatures.Get(_sim.Settlements.Get(a.VillageId)?.LeaderId ?? EntityId.None)?.Label ?? "someone else";
                    return (Pick("challenge-lost", $"{who} asked the people of {place} to choose their leader, and they chose {chosen}.", $"{who} asked {place} to follow them instead of {chosen}. {(a.Supporters.Count == 0 ? "Nobody did." : $"{Upper(NumberWords.Of(a.Supporters.Count))} {(a.Supporters.Count == 1 ? "person" : "people")} did, and that was not enough.")}"), 2);
                case PlanStepKind.Duel: return isDoing || step.Result == 0 ? null : ((string, int)?)Duel(c, a, step, with!);
                case PlanStepKind.ForbiddenArts: return isDone ? (Pick("forbidden", $"{who} has learned what no wizard should know. The dead listen to them now.", $"{who} has turned to the magic of the dead, and there is no way back from it."), 3) : ((string, int)?)null;
                case PlanStepKind.Withdraw:
                    return isDone ? (Pick("withdraw", $"{who} left {Village(step.Result)}{(with == null ? "" : " and " + with.Name + ", their partner,")} and went to live where nobody comes[, with nothing but their books]."), 2) : ((string, int)?)null;
                case PlanStepKind.BindDead:
                    if (!isDone || with == null || step.Result != 1 && with.Epithet == null && with.Renown < 8f && !Disposition.IsKin(with, c)) return null;
                    string was = Disposition.IsKin(with, c) ? $", their own {Kinship.WordFor(with, c)}," : "";
                    return (Pick("bind", $"{who} sat at the grave of {other}{was} until morning. Whoever lies there will come when {name} calls.", $"{who} whispered to the grave of {other}{was} all night, and got an answer."), 2);
                case PlanStepKind.March:
                    if (isDoing) return ($"In the middle of the night, {who} stood outside {place} and called. {Upper(NumberWords.Of(step.Result))} of the dead got up and came.", 3);
                    if (!step.HasBegun) return null;
                    string toll = a.Toll == 0 ? $"Nobody in {place} was killed" : $"{Upper(NumberWords.Of(a.Toll))} {(a.Toll == 1 ? "person" : "people")} died when {who} led the dead against {place}";
                    return isDone ? ($"{toll}. That was what {name} had wanted.", 3) : a.Toll == 0 ? ($"{who} led the dead against {place}, and the people there cut them down. Nobody else was killed.", 3) : ($"{toll}. Then the last of the dead fell, and {name} fled.", 3);
                case PlanStepKind.Rally: return null; // whoever comes along is named when they leave
                case PlanStepKind.Hunt:
                    if (isDoing)
                    {
                        var along = a.Supporters.Select(_sim.Creatures.Get).OfType<Creature>().Select(s => s.Label).ToList();
                        if (along.Count > 0) return (Pick("hunt-party", $"{who} set out to kill {Prey(a)}, and {List(along)} went with them.", $"{List(along.Prepend(who).ToList())} have gone to look for {Prey(a)}, and mean to kill it.",
                            $"{who} did not have to go alone. {List(along)} came along to hunt {Prey(a)}.").Replace("kill it", _sim.FindCreature(a.PreyId)?.Species.IsSapient == true ? "kill them" : "kill it"), 2);
                        return a.Count(PlanStepKind.Rally, PlanStepState.Failed) > 0 ? (Pick("hunt-alone", $"{who} set out to kill {Prey(a)}, alone.", $"Nobody would come along, so {who} went after {Prey(a)} alone."), 2)
                            : (Pick("hunt-start", $"{who} set out to kill {Prey(a)}.", $"{who} has gone to look for {Prey(a)}, with a weapon and food for a week."), 2);
                    }
                    if (isDone || step.Progress <= 0f) return null;
                    return (Pick("hunt", $"{who} found {Prey(a)}, but could not kill it.", $"{who} came home hurt. {Upper(Prey(a))} is still alive.", $"{who} fought {Prey(a)} and had to run."), 1);
                case PlanStepKind.LearnWeakness:
                    if (!isDone) return null;
                    string spot = DragonTeller.WeakSpot(_sim.FindCreature(a.PreyId) is Creature d ? _sim.Dragons.Of(d) : null);
                    return (Pick("weakness", $"{who} asked {other} how to kill {Prey(a)}. {with?.Name} knew an old story about it: a blade can get through {spot}.", $"{other} told {who} that {Prey(a)} can be wounded in one place only: {spot}."), 2);
                case PlanStepKind.AskAround:
                    if (isDone) return (Pick("asked", $"{other} told {who} where {Treasure(a)} is said to be.", $"{who} asked {other} about {Treasure(a)}, and {with?.Name} remembered an old story."), 1);
                    return step.State == PlanStepState.Failed && a.Count(PlanStepKind.AskAround, PlanStepState.Failed) == 3 && step.HasBegun ? ($"{who} has asked three people about {Treasure(a)}, and none of them knew anything.", 1) : ((string, int)?)null;
                case PlanStepKind.Search:
                    var guide = a.Steps.LastOrDefault(s => s.Kind == PlanStepKind.AskAround && s.State == PlanStepState.Done);
                    string told = guide != null && _sim.FindCreature(guide.With) is Creature g ? $" where {g.Name} had told them to" : "";
                    return !isDone && step.HasBegun ? (Pick("search", $"{who} dug for {Treasure(a)}{told}, and found nothing.", $"{who} looked for {Treasure(a)}{told}. There was nothing there."), 1) : ((string, int)?)null;
                default: return StepToHelp(c, a, step, with);
            }
        }

        private (string, int) Duel(Creature c, Ambition a, PlanStep step, Creature other)
        {
            bool isDone = step.State == PlanStepState.Done;
            string who = c.Label, place = Village(a.VillageId);
            if (a.Kind == AmbitionKind.GreatWizard)
                return (step.Result == 3 ? $"{c.Name} and {other.Name} had met to find out which of them was the greater wizard."
                    : isDone ? $"{who} and {other.Label} met to find out which of them was the greater wizard. {c.Name} won, and {other.Name} had to be carried home."
                    : $"{who} challenged {other.Label} to find out which of them was the greater wizard. {c.Name} had to be carried home.", 3);
            if (step.Result == 1) return (Pick("duel-yield", $"{who} told {other.Label} to step down, with a weapon in their hand. {other.Name} did, and {c.Name} leads {place} now.",
                $"{who} came to {other.Label} by night and said that one of them would not lead {place} in the morning. {other.Name} gave way."), 3);
            if (step.Result == 3) return ($"That is how {c.Name} became the leader of {place}.", 3);
            return (isDone ? Pick("duel-won", $"{who} fought {other.Label} for {place} and won. {other.Name} is alive, but does not lead the village any more.", $"{who} took {place} by force. {other.Label} fought back, and lost.")
                : Pick("duel-lost", $"{who} tried to take {place} by force. {other.Label} was the better fighter, and let them live.", $"{who} went for {other.Label} with a weapon, and lost. {other.Name} still leads {place}."), 3);
        }

        private string Studied(string who, PlanStep step) => step.Ability switch
        {
            Ability.Intelligence => Pick("study-mind", $"{who} has read everything they could find, and it shows.", $"{who} hardly leaves their books any more, and understands more than they used to."),
            Ability.Charisma => Pick("study-voice", $"{who} has been practising speeches[ on the goats], and people have begun to listen.", $"{who} used to mumble. They have worked on it, and now people listen."),
            Ability.Constitution => $"{who} runs up the hill every morning, and is tougher for it.",
            Ability.Dexterity => Pick("study-quick", $"{who} has been practising, and hardly ever misses now.", $"{who} trains every day, and has become quicker."),
            _ => Pick("study-strong", $"{who} trains every day, and has become stronger.", $"{who} has been carrying stones uphill, and has become stronger."),
        };

        private static string Good(Ability? ability) => ability switch
        {
            Ability.Strength => "strong",
            Ability.Dexterity => "quick",
            Ability.Constitution => "tough",
            Ability.Intelligence => "learned",
            Ability.Wisdom => "wise",
            _ => "good with words",
        };

        // ---------------- How it ends ----------------

        /// <summary>The line for an ambition that is over. Null if it has been told already.</summary>
        internal (string Text, int Importance)? Ended(Creature c, Ambition a)
        {
            string who = c.Label, place = Village(a.VillageId);
            switch (a.State)
            {
                case AmbitionState.Achieved when a.Kind == AmbitionKind.Lead:
                    return _sim.Clock.Tick - a.Since < _sim.Clock.TicksPerDay * 5 || a.Count(PlanStepKind.Challenge, PlanStepState.Done) + a.Count(PlanStepKind.Duel, PlanStepState.Done) > 0 ? ((string, int)?)null
                        : (Pick("lead-end", $"{who} had wanted to lead {place} for {Long(a)}, and now does.", $"After {Long(a)}, {who} has what they wanted: {place} follows them."), 2);
                case AmbitionState.Achieved when a.Kind == AmbitionKind.GreatWizard:
                    string rival = a.Cause == AmbitionCause.Envy && _sim.FindCreature(a.AboutId) is Creature r ? $" Nobody talks about {r.Name} any more." : "";
                    return (Pick("wizard-end", $"After {Long(a)}, there is no greater wizard alive than {who}.{rival}", $"{who} has become what they wanted to be, the greatest wizard alive. It took {Long(a)}.{rival}"), 3);
                case AmbitionState.GivenUp when c.Obsession >= 1f: return null; // there is something worse to tell
                case AmbitionState.Achieved when a.Kind >= AmbitionKind.FeedVillage: return Helped(c, a);
                case AmbitionState.GivenUp when a.Kind >= AmbitionKind.FeedVillage: case AmbitionState.Overtaken when a.Kind >= AmbitionKind.FeedVillage: return CouldNotHelp(c, a);
                case AmbitionState.GivenUp:
                    switch (a.Kind)
                    {
                        case AmbitionKind.Lead: return c.SettlementId != a.VillageId ? ((string, int)?)null : (Pick("lead-up", $"{who} has given up on leading {place}.", $"{who} does not talk about leading {place} any more."), 1);
                        case AmbitionKind.GreatWizard when c.Calling == Calling.Necromancer: return ($"{who} no longer cares who is the greatest wizard alive. The dead have more to say to them.", 2);
                        case AmbitionKind.GreatWizard: return (Pick("wizard-up", $"{who} will never be the greatest wizard alive, and has stopped trying.", $"{who} has put their books away. Others are better, and will stay better."), 2);
                        case AmbitionKind.ArmyOfTheDead: return ($"{who} has given up on the dead, and wants to live among people again.", 2);
                        case AmbitionKind.Slay when a.Count(PlanStepKind.Hunt, PlanStepState.Failed) == 0 && a.Count(PlanStepKind.Rally, PlanStepState.Failed) > 0 && _sim.FindCreature(a.PreyId) is Creature quarry && _sim.Dragons.Of(quarry) != null:
                            int few = a.Supporters.Count;
                            return ($"{who} has given up on killing {Prey(a)}, because {(few == 0 ? "nobody" : few == 1 ? "only one person" : $"only {NumberWords.Of(few)} people")} would come along.", 2);
                        case AmbitionKind.Slay: return (Pick("slay-up", $"{who} has given up on killing {Prey(a)}.", $"{who} does not go after {Prey(a)} any more."), 1);
                        default: return (Pick("treasure-up", $"{who} has stopped looking for {Treasure(a)}.", $"{who} says now that {Treasure(a)} is only a story."), 1);
                    }
                case AmbitionState.Overtaken when a.Kind == AmbitionKind.FindTreasure:
                    return _sim.Artifacts.Registry.Get(a.ArtifactId) is Artifact t && _sim.FindCreature(t.HolderId) is Creature finder && finder != c
                        ? (Pick("treasure-late", $"{who} had been looking for {t.Name} for {Long(a)}. {finder.Label} was faster.", $"{who} looked for {t.Name} for {Long(a)}, and then heard that {finder.Label} had it."), 1) : ((string, int)?)null;
                default: return null; // told with the death that ended it
            }
        }

        /// <summary>What a death meant for someone's ambition, as a sentence to follow the line about the death.</summary>
        internal string? AtDeath(Creature c, Ambition a, string death)
        {
            var prey = _sim.FindCreature(a.PreyId);
            if (a.State == AmbitionState.Achieved && prey != null)
            {
                bool isHunter = prey.KilledBy == c.Id;
                bool isFriend = a.Supporters.Contains(prey.KilledBy);
                string by = isHunter ? "" : !isFriend ? $"{c.Name} had been fighting it for hours. " : $"{_sim.FindCreature(prey.KilledBy)?.Name} had come along because {c.Name} had asked them to. ";
                return a.Cause == AmbitionCause.Bereaved && _sim.FindCreature(a.AboutId) is Creature kin && !Casting.IsNamedIn(death, kin.Name) ? $"{by}{c.Name} had sworn to do it for their {Kinship.WordFor(kin, c)} {kin.Name}, {Long(a)} before."
                    : by != "" ? by.TrimEnd() : $"{c.Name} had promised to do it {Long(a)} before.";
            }
            if (a.State == AmbitionState.Overtaken) return a.Kind == AmbitionKind.BringHome ? $"{c.Label} had wanted to bring them home, and came too late." : $"{c.Name}, who had wanted to do it, came too late.";
            if (a.State != AmbitionState.Died) return null;
            switch (a.Kind)
            {
                case AmbitionKind.Lead: return a.Supporters.Count == 0 ? $"They had wanted to lead {Village(a.VillageId)}." : $"They had wanted to lead {Village(a.VillageId)}, and {NumberWords.Of(a.Supporters.Count)} {(a.Supporters.Count == 1 ? "person" : "people")} there would have followed them.";
                case AmbitionKind.GreatWizard: return "They had wanted to become the greatest wizard alive.";
                case AmbitionKind.ArmyOfTheDead: return a.Supporters.Count == 0 ? $"They had wanted to lead the dead against {Village(a.VillageId)}." : $"{Upper(NumberWords.Of(a.Supporters.Count))} of the dead had been waiting for them to call, and nobody will call them now.";
                case AmbitionKind.Slay when prey != null: return c.KilledBy == prey.Id ? $"They had sworn to kill {(prey.Species.IsSapient ? "them" : "it")}." : $"They never got to kill {prey.Label}.";
                case AmbitionKind.FindTreasure: return $"They had been looking for {Treasure(a)}.";
                case AmbitionKind.FeedVillage: return a.Load > 0f ? $"They had been on the way to {Village(a.VillageId)} with food for the people there. It never arrived." : $"They had wanted to bring food to {Village(a.VillageId)}.";
                case AmbitionKind.MakePeace: return $"They had wanted to make peace between {Village(a.VillageId)} and {Village(a.OtherVillageId)}.";
                case AmbitionKind.BringHome: return $"They had been trying to find a home for {_sim.FindCreature(a.PersonId)?.Label ?? "someone"}.";
                default: return null;
            }
        }

        // ---------------- Words ----------------

        /// <summary>One of several ways to say it, now and then with the detail in brackets.</summary>
        private string Pick(string key, params string[] ways) => _sim.Phrases.Detail(_sim.Phrases.Pick("ambition:" + key, ways), _sim.Config.Tuning.Telling.ExtraDetail);

        private string Village(int id) => _sim.Settlements.Find(id)?.Name ?? "the village";
        private string Of(Creature c) => _sim.Settlements.Get(c.SettlementId) is Settlement s ? " of " + s.Name : "";
        private string Prey(Ambition a) => _sim.FindCreature(a.PreyId)?.Label ?? "the beast";
        private string Treasure(Ambition a) => _sim.Artifacts.Registry.Get(a.ArtifactId)?.Name ?? "it";
        private static string Article(string noun) => ("aeiou".IndexOf(noun[0]) >= 0 ? "an " : "a ") + noun;
        private static string Upper(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        private static string List(IReadOnlyList<string> names) => names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];

        /// <summary>For example "three years", "a year" or "a few days".</summary>
        private string Long(Ambition a)
        {
            long ticks = _sim.Clock.Tick - a.Since;
            int years = (int)Math.Round(ticks / (float)_sim.Clock.TicksPerYear), days = (int)(ticks / _sim.Clock.TicksPerDay);
            return years > 1 ? NumberWords.Of(years) + " years" : days >= _sim.Clock.TicksPerYear / _sim.Clock.TicksPerDay * 3 / 4 ? "a year" : days > 13 ? "half a year" : days > 5 ? "a season" : days > 1 ? "a few days" : "a day";
        }
    }
}
