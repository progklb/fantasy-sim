using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.World.Climate;

namespace FantasySim.Simulation.Lore
{
    public sealed partial class FamilyStories
    {
        private const float BirthStoryChance = 0.5f, NamedAfterKinChance = 0.35f;

        /// <summary>Whoever will raise a child with its mother, as far as people know. Secrets are kept, and promises too.</summary>
        internal Creature? WhoRaises(Creature mother, Creature? father, Creature child)
        {
            var partner = _sim.Creatures.Get(mother.PartnerId);
            if (partner == null || father == null || partner == father) return father;
            bool promised = _ends.Find(LooseEndKind.Claimed, mother, partner) != null;
            bool secret = _ends.Find(LooseEndKind.Affair, mother, father) != null && CouldBeTheirs(child, mother, partner);
            if (!promised && !secret) return father;
            _ends.Add(LooseEndKind.Parentage, child, father, partner, Now, isKnown: promised);
            Kinship.Adopt(partner, child, 55f);
            return partner;
        }

        private bool CouldBeTheirs(Creature child, Creature mother, Creature partner)
            => mother.Species.IsRelatedTo(partner.Species) ? child.Species.IsRelatedTo(mother.Species) : _sim.Species.CanInterbreed(mother.Species, partner.Species);

        /// <summary>Whoever a child without a mother belongs to: the one who took it in, or the one it believes to be its father.</summary>
        internal Creature? Guardian(Creature child)
            => _sim.Creatures.Get(_ends.Find(LooseEndKind.Adopted, child)?.Other ?? EntityId.None) ?? _sim.Creatures.Get(_ends.Find(LooseEndKind.Parentage, child)?.About ?? EntityId.None);

        /// <summary>Names a newborn after someone the family has lost, if they wish to. Returns whom.</summary>
        internal Creature? NameAfterKin(Creature child, Creature mother, Creature? raiser)
        {
            if (!_rng.Chance(NamedAfterKinChance)) return null;
            var lost = new List<Creature>();
            if (raiser != null && !raiser.IsAlive) lost.Add(raiser);
            foreach (var parent in new[] { mother, raiser })
                if (parent != null) lost.AddRange(_sim.LostKin(parent));
            var kin = lost.FirstOrDefault(k => k.Sex == child.Sex && k.Species.IsRelatedTo(child.Species) && k.Name != child.Name && !_told.Contains(Once("namesake", k)));
            if (kin == null) return null;
            _told.Add(Once("namesake", kin));
            child.Name = kin.Name;
            child.Namesake = kin.FullName;
            return kin;
        }

        private void OnBirth(BirthEvent e)
        {
            var (mother, father, raiser, child) = (e.Mother, e.Father, e.Raiser, e.Children[0]);
            var partner = _sim.Creatures.Get(mother.PartnerId);
            var affair = father == null ? null : _ends.Find(LooseEndKind.Affair, mother, father);
            _ends.Remove(partner == null ? null : _ends.Find(LooseEndKind.Claimed, mother, partner));

            // Some things cannot be explained away.
            if (affair != null && partner != null && father != null && partner != father && raiser == father && !CouldBeTheirs(child, mother, partner))
            {
                affair.IsKnown = true;
                partner.Relationships.Adjust(mother.Id, -100f, Now);
                partner.Relationships.Adjust(father.Id, -100f, Now);
                Say("exposed", mother, $"{mother.Label}, who is married to {partner.Label}, gave birth to {A(child)}, so everyone in the room could see that {partner.Name} is not the father. {partner.Name} walked out", 3);
                _told.Add(Once("exposed", mother));
                Separate(mother, partner);
                return;
            }

            var m = new Moments();
            var village = _sim.Settlements.Get(mother.SettlementId);
            string word = Kinship.WordFor(child, mother);
            if (father != null && !father.IsAlive && raiser == father) Posthumous(m, mother, father, child);
            if (e.NamedAfter != null) Named(m, e, child, e.NamedAfter);

            if (raiser != null && father != null && raiser != father && _ends.Find(LooseEndKind.Parentage, child)?.IsKnown == false && village != null) m.Add("resemblance", 5f, () =>
            {
                bool suspects = raiser.Abilities.Modifier(Stats.Ability.Wisdom) >= 1;
                if (suspects) raiser.Relationships.Adjust(father.Id, -45f, Now);
                Say("resemblance", mother, $"Everyone in {village.Name} agrees that {child.Label}, the {word} of {mother.Label}, looks just like {father.Label}. " + (suspects
                    ? $"{raiser.Label}, who is bringing the child up, is afraid that it is true, and does not want to hear it" : Fresh("resemblance", $"Nobody has dared to tell {raiser.Label}, who believes that the child is theirs", $"Everyone but {raiser.Label}, who thinks that the child looks like them", $"{raiser.Label} says that all babies look the same")));
            });

            var lost = mother.Children.Select(id => _sim.FindCreature(id)).Where(k => k != null && !k.IsAlive && k.DeathTick - k.BirthTick < _sim.Clock.YearsToTicks(k.Species.MaturityYears)).Select(k => k!).ToList();
            if (lost.Count > 0) m.Add("after a loss", 1.2f, () =>
            {
                Kinship.Adopt(mother, child, 100f);
                mother.Needs.TryGet(StandardNeeds.Rest)?.Satisfy(-0.2f);
                string buried = lost.Count == 1 ? $"{lost[0].Name}, their {Kinship.WordFor(lost[0], mother)}," : NumberWords.Of(lost.Count) + " children";
                Say("after a loss", mother, $"{mother.Label} had buried {buried} before {(lost.Count == 1 && lost[0].Name == child.Name ? "the new " : "")}{child.Name} was born, " + Fresh("after a loss",
                    "and is so afraid of losing this one that they get up five times a night to hear them breathe", "and is so afraid for them that nobody else may hold them", "and has not told the neighbours yet, in case it brings bad luck",
                    "and calls them by the wrong name when it is dark", "and got the old cradle down from the roof", $"and tells {child.Name} about it at night",
                    "and has asked the healer to come by every day", "and will not have the cradle anywhere near the window, in case they catch a cold"));
            });

            var old = _sim.Grandparents(child).FirstOrDefault(g => g.IsAlive && g.IsElder(_sim.Clock) && g.Children.Select(id => _sim.FindCreature(id)).Where(k => k != null).SelectMany(k => k!.Children).All(id => e.Children.Any(k => k.Id == id)));
            if (old != null) m.Add("first grandchild", 4f, () =>
            {
                old.LifespanTicks += Year / 3;
                Say("first grandchild", mother, Fresh("first grandchild", $"{old.Label}, who is {Age(old)}, held {child.Name}, their first grandchild, and said that they want to live long enough to see them grow up",
                    $"{old.Label}, who is {Age(old)}, has a first grandchild, {child.Name}, and has told everyone in the village at least twice",
                    $"{old.Label}, who is {Age(old)}, walked over in the middle of the night to see {child.Name}, their first grandchild, and could not be sent home"));
            });

            foreach (var parent in new[] { mother, raiser })
            {
                var quarrel = parent == null ? null : _ends.Find(LooseEndKind.Estranged, parent);
                var elder = quarrel == null ? null : _sim.Creatures.Get(quarrel.Other);
                if (quarrel == null || elder == null) continue;
                m.Add("cradle", 8f, () =>
                {
                    MakeUp(quarrel, parent!, elder, 90f);
                    elder.Relationships.Adjust(child.Id, 60f, Now);
                    Say("cradle", mother, Fresh("cradle", $"{elder.Label} had not spoken to {parent!.Label}, their {Kinship.WordFor(parent, elder)}, for {Span(Now - quarrel.Since)}. They came to see {child.Name}, stayed until late, and the two have made peace",
                    $"{elder.Label} and {parent!.Label}, their {Kinship.WordFor(parent, elder)}, had not spoken for {Span(Now - quarrel.Since)}. Then {child.Name} was born, and {elder.Name} was at the door the same day, with a blanket. They have made peace"));
                });
                break;
            }

            var (x, y) = (_sim.Settlements.Get(mother.BirthVillageId), _sim.Settlements.Get(raiser?.BirthVillageId ?? 0));
            if (x != null && y != null && x != y && Hostile(x, y)) m.Add("of both villages", 6f, () =>
            {
                var between = _sim.Diplomacy.Ledger.Between(x.Id, y.Id);
                between.AdjustTrust(12f);
                between.Forgive(0.25f);
                Say("of both villages", mother, $"{child.Label} belongs to {x.Name} and to {y.Name}, which have not had a good word for each other in a long time. People came from both to look[, and had to share one bench]", 3);
            });

            var only = mother.Children.Where(id => e.Children.All(k => k.Id != id)).Select(id => _sim.FindCreature(id)).ToList();
            var big = only.Count == 1 ? only[0] : null;
            if (big != null && big.IsAlive && !big.IsAdult(_sim.Clock) && big.AgeYears(_sim.Clock) >= 2f && big.AgeYears(_sim.Clock) < 11f && big.SettlementId == mother.SettlementId) m.Add("jealous", 3f, () =>
            {
                big.Relationships.Adjust(child.Id, -40f, Now);
                _ends.Add(LooseEndKind.Jealous, big, child, null, Now);
                Say("jealous", mother, Fresh("jealous",
                    $"{big.Label}, who is {Age(big)}, looked at {child.Name}, their new {SiblingWord(child)}, for a long time, and then asked when it would be going home",
                    $"{big.Label}, who is {Age(big)}, will not come out from under the table as long as {child.Name}, their new {SiblingWord(child)}, is in the house",
                    $"{big.Label}, who is {Age(big)}, tried to trade {child.Name}, their new {SiblingWord(child)}, for a neighbour's goat",
                    $"{mother.Label} has less time now that {child.Name} is here. {big.Name}, who is {Age(big)}, has started to break things",
                    $"{big.Label}, who is {Age(big)}, is not happy about {child.Name}, their new {SiblingWord(child)}. They were told to be gentle with them, and have not touched them since",
                    $"{big.Label}, who is {Age(big)}, asked {mother.Name} which of the two they would save from a fire, {child.Name} or them"));
            });

            var weather = _sim.World.Weather.Current;
            if (village != null && (weather == WeatherKind.Snow || weather == WeatherKind.Storm)) m.Add("storm", 1f, () =>
            {
                child.Renown += 2f;
                Say("storm", mother, weather == WeatherKind.Snow
                    ? Fresh("snow", $"The snow was so deep that night that the midwife who came for {child.Label} had to climb in through the window", $"Snow came in under the door while {mother.Label} was in labour, and {child.Name} spent their first night next to the fire",
                        $"The midwife could not get through the snow to {mother.Label}, so {child.Name} was born without one")
                    : Fresh("storm", $"There was a storm on the night when {child.Label} was born, but the neighbours say that the baby was louder", $"The storm took half the roof while {mother.Label} was in labour with {child.Name}",
                        $"Thunder struck close to the house just as {child.Label} was born[. Old people in {village.Name} say that this is a sign, but do not agree of what]"));
            });

            if (_rng.Chance(BirthStoryChance)) Tell(mother, m);
        }

        private void Posthumous(Moments m, Creature mother, Creature father, Creature child)
        {
            var killer = _sim.Creatures.Get(father.KilledBy);
            string born = $"{father.Label}, the father of {child.Name}, {Fate(father)} {Span(Now - father.DeathTick!.Value)} before the child was born. ";
            if (killer == null || !killer.Species.IsSapient) m.Add("posthumous", 5f, () =>
            {
                Kinship.Adopt(mother, child, 95f);
                Say("posthumous", mother, born + Fresh("posthumous", $"{mother.Label} says that the child frowns just as {father.Name} did",
                    $"{mother.Label} wrapped the child in {father.Name}'s coat, and is keeping it for them until they are grown",
                    $"{mother.Label} told the child all about {father.Name} on the first night"));
            });
            else m.Add("posthumous", 8f, () =>
            {
                bool kind = mother.Personality.Altruism > 0.5f;
                _ends.Add(LooseEndKind.Vow, child, killer, father, Now, isKnown: !kind);
                if (!kind) child.Relationships.Adjust(killer.Id, -100f, Now);
                Say("posthumous", mother, born + (kind ? $"{mother.Label} has made the whole village swear never to tell the child who did it" : $"{mother.Label} has already told the child who did it"), 3);
            });
        }

        private void Named(Moments m, BirthEvent e, Creature child, Creature kin)
        {
            var parent = new[] { e.Mother, e.Raiser }.FirstOrDefault(p => p != null && (Kinship.WordFor(kin, p) != "partner" || p.Relationships.Get(kin.Id)?.Bond == Bond.Partner));
            if (parent == null || kin == e.Raiser) return;
            m.Add("named", 4f, () =>
            {
                var mourner = _sim.LivingKin(kin).FirstOrDefault(k => k != e.Mother && k != e.Raiser && k.IsAdult(_sim.Clock) && k.Position.StepsTo(child.Position) <= 20);
                mourner?.Relationships.Adjust(child.Id, 60f, Now);
                e.Mother.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.3f);
                Say("named", e.Mother, $"{parent.Label} named the child {child.Name}, after {kin.Label}, their {Kinship.WordFor(kin, parent)}, who {Fate(kin)} {Ago(kin)}. " + (mourner != null
                    ? $"{mourner.Label}, the {Kinship.WordFor(mourner, kin)} of the first {kin.Name}, asked to hold them, and did not give them back until morning"
                    : Fresh("named", $"It was strange, they said, to shout that name again", $"They hope that this {child.Name} will be luckier", $"Some of the neighbours think that it is too soon after the death",
                        $"When somebody calls the child, they still turn round to look for the first {kin.Name}", $"They had agreed on another name before the birth, and changed their mind when they saw the child", $"The first {kin.Name} lies in a grave outside the village")));
            });
        }

        private bool Hostile(Settlement a, Settlement b)
        {
            var r = _sim.Diplomacy.Ledger.Find(a.Id, b.Id);
            return r != null && (_sim.Diplomacy.Ledger.AtWar(a.Id, b.Id) || r.Grudge(a.Id) + r.Grudge(b.Id) > 25f || r.Trust < -25f);
        }

        /// <summary>For example "a half-orc" or "an elf".</summary>
        private static string A(Creature c) { string name = c.Species.Name.ToLowerInvariant(); return ("aeiou".IndexOf(name[0]) >= 0 ? "an " : "a ") + name; }
    }
}
