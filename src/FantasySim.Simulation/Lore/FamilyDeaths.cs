using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Lore
{
    public sealed partial class FamilyStories
    {
        private const float DeathStoryChance = 0.7f, VowChance = 0.5f, BrokenHeartChance = 0.4f, CallingStoryChance = 0.3f;
        private const int MostTakenIn = 6;

        private void OnDied(CreatureDiedEvent e)
        {
            var c = e.Creature;
            var partner = _sim.Creatures.Get(c.PartnerId);
            if (partner != null && !partner.IsAlive) partner = null;

            VowsAbout(c, e.Killer);
            var m = new Moments();
            Funeral(m, c, partner);
            Deathbed(m, c, e.Cause);
            if (e.Killer != null && e.Killer.IsAlive && e.Killer.Species.IsSapient) Vengeance(m, c, e.Killer);
            if (e.Cause == "childbirth" && partner != null) InChildbirth(m, c, partner);
            if (partner != null && !c.IsAdult(_sim.Clock)) partner = null;
            if (!c.IsAdult(_sim.Clock)) LostChild(m, c);
            if (partner != null && c.IsAdult(_sim.Clock)) BrokenHeart(m, c, partner);
            if (_rng.Chance(DeathStoryChance)) Tell(c, m);

            if (partner != null) _ends.Add(LooseEndKind.Widowed, partner, c, null, Now);
            Orphans(c, partner);
            Forget(c);
        }

        /// <summary>What the dead leave unfinished, and nobody can finish any more.</summary>
        private void Forget(Creature c)
        {
            _ends.RemoveAll(l => l.Who == c.Id
                || l.Other == c.Id && (l.Kind == LooseEndKind.Affair || l.Kind == LooseEndKind.Vow || l.Kind == LooseEndKind.Flame || l.Kind == LooseEndKind.Estranged || l.Kind == LooseEndKind.Stepchild
                    || l.Kind == LooseEndKind.UntilGrown || l.Kind == LooseEndKind.Parted || l.Kind == LooseEndKind.Jealous || l.Kind == LooseEndKind.Claimed || l.Kind == LooseEndKind.Parentage)
                || l.About == c.Id && (l.Kind == LooseEndKind.Affair || l.Kind == LooseEndKind.UntilGrown));
        }

        /// <summary>Someone had sworn that this person would answer for a death. Now they have, one way or another.</summary>
        private void VowsAbout(Creature c, Creature? killer)
        {
            foreach (var vow in _ends.All.Where(l => l.Kind == LooseEndKind.Vow && l.Other == c.Id && l.IsKnown).ToList())
            {
                var avenger = _sim.Creatures.Get(vow.Who); var dead = _sim.FindCreature(vow.About);
                if (avenger == null || !avenger.IsAlive || dead == null || !avenger.IsAdult(_sim.Clock)) continue;
                string what = $"killed {dead.Label}, their {Kinship.WordFor(dead, avenger)}";
                if (killer == avenger)
                {
                    avenger.Renown += 6f;
                    Say("avenged", avenger, $"{avenger.Label} had carried the name of {c.Label} with them for {Span(Now - vow.Since)}, ever since {c.Name} {what}. " + Fresh("avenged",
                        "They were glad at first, but have slept badly ever since", "They had thought about nothing else for so long that they do not know what to do now", $"On the way home they stopped at the grave of {dead.Name}, and told them that it was done"), 3);
                    _sim.Deeds.Avenged(avenger, c, dead);
                }
                else if (!_told.Contains(Once("cheated", avenger)))
                {
                    _told.Add(Once("cheated", avenger));
                    avenger.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-0.3f);
                    Say("cheated", avenger, $"{avenger.Label} had sworn to kill {c.Label}, who {what}. When they heard that {c.Name} {(killer == null ? "had died without any help from them" : "had been killed by someone else")}, they were angry that they had not done it themselves");
                }
            }
        }

        // ---------------- At the grave ----------------

        private void Funeral(Moments m, Creature c, Creature? partner)
        {
            var affair = _ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Affair && l.Who == c.Id && !l.IsKnown);
            var lover = affair == null ? null : _sim.Creatures.Get(affair.Other);
            if (affair != null && lover != null && lover.IsAlive && partner != null && affair.About == partner.Id) m.Add("stranger at the grave", 9f, () =>
            {
                partner.Relationships.Adjust(lover.Id, -80f, Now);
                foreach (var birth in _ends.All.Where(l => l.Kind == LooseEndKind.Parentage && l.About == partner.Id && l.Other == lover.Id)) birth.IsKnown = true;
                Say("stranger at the grave", c, Fresh("stranger", $"{lover.Label} wept louder at the grave of {c.Label} than {partner.Label}, who was married to them. That is how {partner.Name} found out about the two",
                    $"{partner.Label} found fresh flowers on the grave of {c.Label}, their partner, every morning for a week. On the eighth morning they got up earlier, and found {lover.Label}, who had been {c.Name}'s lover",
                    $"{partner.Label} was asked to say a few words at the grave of {c.Label}, their partner, and could not think of any. {lover.Label} spoke for so long that {partner.Name} understood that the two had been lovers"), 3);
            });

            var secret = _ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Affair && l.Other == c.Id && !l.IsKnown);
            var mourner = secret == null ? null : _sim.Creatures.Get(secret.Who);
            var deceived = secret == null ? null : _sim.Creatures.Get(secret.About);
            if (mourner != null && mourner.IsAlive && deceived != null && deceived.IsAlive) m.Add("secret mourner", 6f, () =>
            {
                mourner.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-0.6f);
                mourner.Relationships.Adjust(deceived.Id, 20f, Now);
                Say("secret mourner", c, Fresh("secret mourner", $"{mourner.Label} is crying for {c.Label}, who was their lover, and cannot tell anyone why. {deceived.Label}, who is married to them, thinks that they are ill, and has made them soup",
                    $"{mourner.Label} is grieving in secret for {c.Label}, who was their lover, and says that it is only a cold. {deceived.Label}, who is married to them, has noticed that it began on the day {c.Name} died"));
            });

            var flame = _ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Flame && l.Other == c.Id);
            var admirer = flame == null ? null : _sim.Creatures.Get(flame.Who);
            if (flame != null && admirer != null && admirer.IsAlive && Now - flame.Since > Year / 4) m.Add("never said", 7f, () =>
            {
                admirer.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-0.5f);
                if (partner != null) foreach (var (x, y) in new[] { (partner, admirer), (admirer, partner) }) x.Relationships.Adjust(y.Id, 40f, Now);
                Say("never said", c, $"{admirer.Label} helped to carry {c.Label} to the grave. {(partner == null ? "Someone" : partner.Label)} thanked them, and asked if they had known {c.Name} well. Not very well, said {admirer.Name}, who had loved them for {Span(Now - flame.Since)}");
            });

            var broken = _ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Estranged && l.Other == c.Id);
            var child = broken == null ? null : _sim.Creatures.Get(broken.Who);
            if (broken != null && child != null && child.IsAlive && child.AgeYears(_sim.Clock) >= 8f) m.Add("too late", 7f, () =>
            {
                child.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-0.6f);
                var spouse = _sim.Creatures.Get(broken.About);
                if (spouse != null) child.Relationships.Adjust(spouse.Id, -20f, Now);
                Say("too late", c, Fresh("too late", $"{child.Label} had been meaning to make peace with {c.Label}, their {Kinship.WordFor(c, child)}, for {Span(Now - broken.Since)}. Now it is too late. They came to the grave when everyone else had gone, and said there that they were sorry",
                    $"{child.Label} and {c.Label}, their {Kinship.WordFor(c, child)}, had not spoken for {Span(Now - broken.Since)}. {child.Name} stood at the grave and said that they had been wrong, too"));
            });
        }

        // ---------------- Last words ----------------

        private void Deathbed(Moments m, Creature c, string cause)
        {
            if (cause != "old age" && cause != "plague" && cause != "a wasting sickness") return;
            var family = _sim.LivingKin(c).Where(k => k.IsAlive && k.Position.StepsTo(c.Position) <= 20).ToList();
            var children = family.Where(k => c.Children.Contains(k.Id)).ToList();

            var birth = _ends.All.FirstOrDefault(l => l.Kind == LooseEndKind.Parentage && children.Any(k => k.Id == l.Who && !k.IsInfant(_sim.Clock)));
            var heir = birth == null ? null : children.First(k => k.Id == birth.Who);
            var father = birth == null ? null : _sim.FindCreature(birth.Other);
            var raiser = birth == null ? null : _sim.FindCreature(birth.About);
            if (birth != null && heir != null && father != null && raiser != null) m.Add("confession", 12f, () =>
            {
                _ends.Remove(birth);
                if (father != c) heir.Relationships.Adjust(father.Id, 40f, Now);
                if (father != c && raiser.IsAlive && !birth.IsKnown) raiser.Relationships.Adjust(father.Id, -80f, Now);
                if (father == c) Say("confession", c, $"With their last breath, {c.Label} told {heir.Label} that they were their father. " + (birth.IsKnown ? $"{raiser.Label}, who had raised them, had known all along" : $"{raiser.Label}, who had raised them, {(raiser.IsAlive ? "is not to hear of it" : "had died without knowing")}"), 3);
                else Say("confession", c, $"With their last breath, {c.Label} told {heir.Label}, their {Kinship.WordFor(heir, c)}, that {raiser.Label} was not their father, and that {father.Label} was. " + (raiser.IsAlive
                    ? birth.IsKnown ? $"{raiser.Name}, who had raised them, had known all along" : $"{raiser.Name}, who had raised them, was standing in the doorway, and heard it for the first time" : father.IsAlive ? $"{heir.Name} sees {father.Name} every day, and had never noticed how alike they are" : "There is nobody left to ask"), 3);
            });

            for (int i = 0; i < children.Count; i++)
                for (int j = i + 1; j < children.Count; j++)
                {
                    var (x, y) = (children[i], children[j]);
                    if (x.IsInfant(_sim.Clock) || y.IsInfant(_sim.Clock) || Math.Min(x.Relationships.Opinion(y.Id), y.Relationships.Opinion(x.Id)) > -20f) continue;
                    m.Add("last wish", 8f, () =>
                    {
                        Set(x, y, 45f);
                        Set(y, x, 45f);
                        Say("last wish", c, $"{c.Label} would not die until {x.Label} and {y.Label}, who had not spoken to each other in a long time, had each taken one of their hands. Then they put the two hands together, to make them promise to be friends again, and died");
                    });
                }

            var before = _sim.LostKin(c).FirstOrDefault(d => d.Relationships.Get(c.Id)?.Bond == Bond.Partner);
            var nearest = children.Where(k => k.IsAdult(_sim.Clock)).OrderByDescending(k => k.Relationships.Opinion(c.Id)).FirstOrDefault();
            if (cause != "old age" || nearest == null) return;
            if (before != null) m.Add("last words", 4f, () =>
            {
                nearest.Needs.TryGet(StandardNeeds.Social)?.Satisfy(-0.3f);
                nearest.Relationships.Adjust(before.Id, 10f, Now);
                Say("last words", c, $"{nearest.Label} sat with {c.Label}, their {Kinship.WordFor(c, nearest)}, at the end. {c.Name} asked whether {before.Name} had come home yet. {before.Label} has been dead for {Span(Now - before.DeathTick!.Value)}, but {nearest.Name} said yes, to comfort them");
            });
            if (children.Count >= 3) m.Add("full house", 3f, () =>
            {
                foreach (var a in children) foreach (var b in children) if (a != b) a.Relationships.Adjust(b.Id, 20f, Now);
                Say("full house", c, $"{c.Label} had {NumberWords.Of(children.Count)} of their children in the room at the end, " + Fresh("full house",
                    "and asked them all to stop breathing so loudly", "and told each of them, in secret, that they had been the favourite", "and was telling them a story. None of them knows how it ends"));
            });
        }

        // ---------------- Those who are left ----------------

        private void Vengeance(Moments m, Creature c, Creature killer)
        {
            if (!_rng.Chance(VowChance) || Disposition.IsKin(c, killer)) return;
            var sworn = _sim.LivingKin(c).Concat(_sim.Siblings(c)).Where(k => k.IsAlive && k.AgeYears(_sim.Clock) >= 4f && !Disposition.IsKin(k, killer) && _ends.Find(LooseEndKind.Vow, k) == null
                    && (!k.IsAdult(_sim.Clock) || k.Personality.Aggression + k.Personality.Bravery > 0.85f))
                .OrderByDescending(k => k.Personality.Aggression + k.Personality.Bravery + (k.IsAdult(_sim.Clock) ? 0f : 0.2f)).FirstOrDefault();
            if (sworn != null) m.Add("vow", 6f, () =>
            {
                _ends.Add(LooseEndKind.Vow, sworn, killer, c, Now);
                sworn.Relationships.Adjust(killer.Id, -120f, Now);
                string who = $"{sworn.Label}, the {Kinship.WordFor(sworn, c)} of {c.Label}";
                Say("vow", c, sworn.IsAdult(_sim.Clock) || sworn.AgeYears(_sim.Clock) > 12f
                    ? who + Fresh("vow", $", did not cry at the grave. They asked where {killer.Label}, who killed {c.Name}, lives, and mean to kill them", $", has sworn to kill {killer.Label}, who killed {c.Name}. {c.Name}'s belt hangs by the door until it is done", $", told everyone that they are going to kill {killer.Label}, who killed {c.Name}")
                    : who + $", is {Age(sworn)}. " + Fresh("young vow", $"They have written the name of {killer.Label}, who killed {c.Name}, above their bed, and mean to kill them one day", $"They asked how old one has to be to kill {killer.Label}, who killed {c.Name}, and mean to do it", $"They say that they will kill {killer.Label}, who killed {c.Name}, when they are grown"), 3);
            });
        }

        private void InChildbirth(Moments m, Creature c, Creature partner)
        {
            var child = c.Children.Select(id => _sim.FindCreature(id)).LastOrDefault(k => k != null && k.IsAlive && Now - k.BirthTick < Day);
            if (child != null) m.Add("childbirth", 9f, () =>
            {
                bool cold = partner.Personality.Altruism < 0.45f;
                if (cold) _ends.Add(LooseEndKind.Estranged, child, partner, c, Now); else Kinship.Adopt(partner, child, 100f);
                partner.Relationships.Adjust(child.Id, cold ? -100f : 20f, Now);
                Say("childbirth", c, $"{child.Name} has no mother now. " + (cold
                    ? Fresh("no mother, cold", $"{partner.Label} has not been able to look at the child since {c.Label} died", $"{partner.Label} thinks of the death of {c.Label} whenever the child cries, and leaves the room")
                    : Fresh("no mother", $"{partner.Label} walks up and down with the child all night, and tells them what {c.Label} was like", $"{partner.Label} carries the child in a sling all day, and has not put them down since {c.Label} died",
                        $"{partner.Label} says that the child has the eyes of {c.Label}, and has promised {c.Name} to look after them")), 3);
            });
        }

        private void LostChild(Moments m, Creature c)
        {
            var mother = _sim.Creatures.Get(c.MotherId);
            var other = mother == null ? null : _sim.Creatures.Get(mother.PartnerId);
            if (mother == null || other == null || !mother.IsAlive || !other.IsAlive || !other.Children.Contains(c.Id)) return;
            bool closer = mother.Personality.Compatibility(other.Personality) > 0.6f;
            m.Add(closer ? "grief shared" : "grief alone", 1.2f, () =>
            {
                foreach (var (x, y) in new[] { (mother, other), (other, mother) }) x.Relationships.Adjust(y.Id, closer ? 30f : -80f, Now);
                string lost = $"Since {c.Name}, their {Kinship.WordFor(c, mother)}, {Fate(c)}, {mother.Label} and {other.Label} ";
                Say(closer ? "grief shared" : "grief alone", c, closer ? lost + Fresh("grief shared", "have slept holding hands", "have not let each other out of sight", "have gone to the grave together every morning", "have been kinder to each other than they ever were before", "have eaten every evening with the neighbours, so as not to sit at home",
                        "have planted a tree next to the grave, and take turns to water it", "have moved the beds, so that the empty one is not the first thing they see")
                    : lost + Fresh("grief alone", "have not been able to look at each other", "have hardly spoken to each other", $"talk about everything except the death of {c.Name}", "each think that it was the other one's fault, and neither will say so", "eat at different times", "are so sad at home that both of them stay away from it as long as they can"));
            });
        }

        /// <summary>Some do not stay behind for long.</summary>
        private void BrokenHeart(Moments m, Creature c, Creature partner)
        {
            var end = _ends.Find(LooseEndKind.Widowed, c);
            if (!partner.IsElder(_sim.Clock) || partner.Relationships.Opinion(c.Id) < 50f || !_rng.Chance(BrokenHeartChance) || end != null) return;
            m.Add("broken heart", 6f, () =>
            {
                partner.LifespanTicks = Math.Min(partner.LifespanTicks, Now - partner.BirthTick + _rng.Range(4, 20) * Day);
                Say("broken heart", c, Fresh("broken heart", $"{partner.Label}, who is {Age(partner)}, came home from the grave of {c.Label}, their partner, and put everything in order: the tools, the blankets, and who should get what. They do not expect to live much longer",
                    $"Since {c.Label}, their partner, died, {partner.Label}, who is {Age(partner)}, hardly eats, and sleeps on the other side of the bed. They do not think that it will be long now",
                    $"{partner.Label}, who is {Age(partner)}, has asked for the place next to {c.Label}, their partner, and says that they will need it soon"));
            });
        }

        /// <summary>Children who have nobody left are taken in by someone, for a reason.</summary>
        private void Orphans(Creature c, Creature? partner)
        {
            var children = c.Children.Select(id => _sim.Creatures.Get(id)).Where(k => k != null && k.IsAlive && !k.IsAdult(_sim.Clock) && k.Species.IsSapient)
                .Concat(_ends.All.Where(l => l.Kind == LooseEndKind.Adopted && l.Other == c.Id).Select(l => _sim.Creatures.Get(l.Who)).Where(k => k != null && k.IsAlive && !k.IsAdult(_sim.Clock)))
                .Select(k => k!).Distinct().Where(k => !HasSomeone(k, c)).ToList();
            // Whoever raised them all along simply carries on.
            foreach (var k in children.Where(k => partner?.Relationships.Get(k.Id)?.Bond == Bond.Kin).ToList())
            {
                TakeIn(partner!, k, c);
                children.Remove(k);
            }
            if (children.Count == 0) return;
            if (children.Count > MostTakenIn)
            {
                Scatter(children, c);
                return;
            }
            var eldest = children[0];
            string names = children.Count == 1 ? $"{eldest.Label}, who is {Age(eldest)}," : children.Count > 4 ? $"{eldest.Label} and {NumberWords.Of(children.Count - 1)} other children" : string.Join(", ", children.Take(children.Count - 1).Select(k => k.Name)) + " and " + children[children.Count - 1].Label;
            string alone = names + $" {(children.Count == 1 ? "has" : "have")} nobody left since {c.Label} {Fate(c)}. ", them = children.Count == 1 ? eldest.Name : "them";

            var near = Near(eldest, 20).Where(o => o.IsAlive && o != c && o.IsAdult(_sim.Clock) && o.WarbandId == 0 && o.CaravanId == 0 && o.GangId == 0).ToList();
            var options = new List<(Creature Who, float Weight, string Why)>();
            void Offer(Creature? who, float weight, string why) { if (who != null) options.Add((who, weight, why)); }

            Offer(partner, 20f, partner == null ? "" : Fresh("stepparent", $"{partner.Label}, who had married into the family, stayed for them", $"{partner.Label}, who had been married to {c.Name}, said that they would bring them up", $"{partner.Label}, who had been married to {c.Name}, asked {them} if they could stay"));
            var brother = _sim.Siblings(eldest).FirstOrDefault(near.Contains);
            Offer(brother, 5f, brother == null ? "" : Fresh("elder sibling", $"{brother.Label}, their {Kinship.WordFor(brother, eldest)}, is {Age(brother)}, and is learning to cook", $"{brother.Label}, their {Kinship.WordFor(brother, eldest)}, who is {Age(brother)}, said that nobody was going to split up the family", $"{brother.Label}, their {Kinship.WordFor(brother, eldest)}, who is {Age(brother)}, moved back in to look after {them}"));
            var old = _sim.Grandparents(eldest).FirstOrDefault(near.Contains);
            Offer(old, 5f, old == null ? "" : $"{old.Label}, their {(old.Sex == Sex.Female ? "grandmother" : "grandfather")}, said that they were much too old for this, and took {(children.Count == 1 ? eldest.Name : "them")} in all the same");
            var killer = near.FirstOrDefault(o => o.Id == c.KilledBy && o.Personality.Altruism > 0.4f && !_told.Contains(Once("atonement", o)) && IsStillNews("atonement"));
            Offer(killer, 6f, killer == null ? "" : Fresh("atonement", $"It was {killer.Label}, who had killed {c.Name}, who took them in[. Nobody knew what to say, so nobody stopped them]",
                $"{killer.Label}, who had killed {c.Name}, left bread at the door every morning. One morning they stayed, and they are bringing {them} up now", $"{killer.Label}, who had killed {c.Name}, asked who would look after {them} now. When nobody answered, they took {them} in themselves"));
            var father = _ends.Find(LooseEndKind.Parentage, eldest) is LooseEnd birth ? near.FirstOrDefault(o => o.Id == birth.Other) : null;
            Offer(father, 6f, father == null ? "" : $"{father.Label} took {them} in[, and some people wondered why]");
            var bereaved = near.FirstOrDefault(o => o.Personality.Altruism > 0.35f && o.Children.Select(id => _sim.FindCreature(id)).Any(k => k != null && !k.IsAlive && k.DeathTick - k.BirthTick < _sim.Clock.YearsToTicks(k.Species.MaturityYears)));
            var gone = bereaved?.Children.Select(id => _sim.FindCreature(id)).First(k => k != null && !k.IsAlive);
            Offer(bereaved, 4f, bereaved == null ? "" : Fresh("bereaved", $"{bereaved.Label} came with a blanket that had belonged to {gone!.Name}, their {Kinship.WordFor(gone, bereaved)}, and took {them} home",
                $"{bereaved.Label} took {them} in, and gave {them} the room that nobody had gone into since {gone.Name}, their {Kinship.WordFor(gone, bereaved)}, died", $"{bereaved.Label}, who has not laughed since {gone.Name}, their {Kinship.WordFor(gone, bereaved)}, {Fate(gone)}, took {them} in, and was heard laughing within a week"));
            var kind = near.OrderByDescending(o => o.Personality.Altruism + Disposition.Regard(_sim, o, eldest)).FirstOrDefault();
            Offer(kind, 1f, kind == null ? "" : Fresh("taken in", $"{kind.Label} took {them} in, and gave {them} a place at the table", $"{kind.Label} found {them} asleep in the hay, carried {them} in, and is bringing {them} up now", $"{kind.Label} took {them} in for one night, and then for good",
                $"{kind.Label} came to fetch {them} before it got dark, and gave {them} a home", $"{kind.Label} had no room, and took {them} in all the same", $"{kind.Label} stood at the door for a while, and then asked if {them} would like to come and live with them".Replace("if them", "if they")));
            if (options.Count == 0) return;

            var (who, _, why) = _rng.PickWeighted(options, o => o.Weight);
            if (who == killer)
            {
                _told.Add(Once("atonement", who));
                _timesTold["atonement"] = TimesTold("atonement") + 2;
            }
            foreach (var k in children) TakeIn(who, k, c);
            if (IsStillNews("taken in")) Say("taken in", eldest, alone + why);
            else Say("taken in", eldest, $"{who.Label} took in {(children.Count == 1 ? eldest.Label : names)} after the death of {c.Label}", 1);
            _timesTold["taken in"] = TimesTold("taken in") + 1;
        }

        /// <summary>Nobody has room for so many, so they end up all over the village.</summary>
        private void Scatter(List<Creature> children, Creature dead)
        {
            var homes = Near(children[0], 20).Where(o => o != dead && o.IsAdult(_sim.Clock) && o.WarbandId == 0 && o.CaravanId == 0 && o.GangId == 0).OrderByDescending(o => o.Personality.Altruism).ThenBy(o => o.Id)
                .Take((children.Count + 2) / 3).ToList();
            if (homes.Count == 0) return;
            for (int i = 0; i < children.Count; i++) TakeIn(homes[i % homes.Count], children[i], dead);
            string many = $"The {NumberWords.Of(children.Count)} children {(children.All(k => dead.Children.Contains(k.Id)) ? "of " + dead.Label : $"whom {dead.Label} was bringing up")} had nobody left. ";
            Say("scattered", children[0], many + (homes.Count == 1 ? $"{homes[0].Label} took them all, because there was nobody else"
                : Fresh("scattered", $"{homes[0].Label} went from house to house with them, and found room for them all in {NumberWords.Of(homes.Count)} houses",
                    $"They live in {NumberWords.Of(homes.Count)} different houses now[, and every evening they all sit on the roof of {homes[0].Label}, until they are called in]",
                    $"{homes[0].Label} asked who had room for one more, and then asked again. {Capital(NumberWords.Of(homes.Count))} families said yes",
                    $"{homes[0].Label} took the youngest home, and did not rest until the others had a bed, too. It took {NumberWords.Of(homes.Count)} houses",
                    $"The whole village talked about it until late, and in the end {NumberWords.Of(homes.Count)} families shared them out, with {homes[0].Label} going first")));
        }

        private void TakeIn(Creature who, Creature child, Creature dead)
        {
            _ends.RemoveAll(l => l.Kind == LooseEndKind.Adopted && l.Who == child.Id || l.Kind == LooseEndKind.Stepchild && l.Who == child.Id && l.Other == who.Id);
            _ends.Add(LooseEndKind.Adopted, child, who, dead, Now);
            Kinship.Adopt(who, child, 60f);
            foreach (var own in _sim.LivingKin(who)) if (own != child) Kinship.Adopt(own, child, 25f);
            child.HomeId = who.HomeId;
            child.SettlementId = who.SettlementId;
            child.LeaderId = who.Id;
        }

        /// <summary>True if a child still has a parent, or someone who has taken their place.</summary>
        private bool HasSomeone(Creature child, Creature dead)
            => new[] { _sim.Creatures.Get(child.MotherId), _ends.Find(LooseEndKind.Parentage, child) == null ? _sim.Creatures.Get(child.FatherId) : null, Guardian(child) }.Any(p => p != null && p.IsAlive && p != dead);

        // ---------------- Coming of age ----------------

        private void OnCalling(CallingEvent e)
        {
            var c = e.Creature;
            string trade = e.Calling.ToString().ToLowerInvariant();
            var m = new Moments();
            var dead = _sim.LostKin(c).FirstOrDefault(p => p.Calling == e.Calling && p.Children.Contains(c.Id));
            string? tool = e.Calling switch { Calling.Warrior => "sword", Calling.Ranger => "bow", Calling.Rogue => "lockpicks", Calling.Wizard => "books", Calling.Cleric => "robe", Calling.Druid => "staff", Calling.Bard => "lute", _ => null };
            if (dead != null && tool != null) m.Add("footsteps", 5f, () =>
            {
                c.GainExperience(30f);
                Say("footsteps", c, $"{c.Label} came of age and took down the {tool} of {dead.Label}, their {Kinship.WordFor(dead, c)}, who {Fate(dead)} {Ago(dead)}. {(e.Calling == Calling.Cleric ? "It fitted" : e.Calling == Calling.Rogue || e.Calling == Calling.Wizard ? "Nobody had touched them since" : "Nobody had touched it since")}. They are a {trade} now, too");
            });
            var living = _sim.LivingKin(c).FirstOrDefault(p => p.Children.Contains(c.Id) && p.Calling > Calling.Commoner && p.Calling != e.Calling && p.Personality.Compatibility(c.Personality) < 0.8f);
            if (living != null) m.Add("disappointment", 2f, () =>
            {
                living.Relationships.Adjust(c.Id, -30f, Now);
                c.Relationships.Adjust(living.Id, -20f, Now);
                Say("disappointment", c, Fresh("disappointment", $"{living.Label} had looked forward to teaching {c.Label}, their {Kinship.WordFor(c, living)}, everything a {living.Calling.ToString().ToLowerInvariant()} knows. {c.Name} has become a {trade}, and {living.Name} tries not to show that they are disappointed",
                    $"{c.Label} has become a {trade}. {living.Label}, their {Kinship.WordFor(living, c)}, is a {living.Calling.ToString().ToLowerInvariant()}, had hoped that they would become one, too, and had already chosen the tools for them",
                    $"{living.Label} asked {c.Label}, their {Kinship.WordFor(c, living)}, three times whether they were sure. {c.Name} has become a {trade} all the same, and not a {living.Calling.ToString().ToLowerInvariant()}"));
            });
            if (_rng.Chance(CallingStoryChance)) Tell(c, m);
        }
    }
}
