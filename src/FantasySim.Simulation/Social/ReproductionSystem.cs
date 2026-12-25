using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Species;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    /// <summary>Mating, pair bonds, conception, pregnancy and birth.</summary>
    public sealed class ReproductionSystem
    {
        private readonly Simulation _sim;
        internal ReproductionSystem(Simulation sim) { _sim = sim; }

        public void Mate(Creature a, Creature b)
        {
            long now = _sim.Clock.Tick;
            a.Needs.TryGet(StandardNeeds.Libido)?.Set(1f);
            b.Needs.TryGet(StandardNeeds.Libido)?.Set(1f);
            a.LastMatedTick = now;
            b.LastMatedTick = now;
            a.Activity = b.Activity = "mating";

            if (a.Species.IsSapient && b.Species.IsSapient)
            {
                a.Relationships.Adjust(b.Id, 10f, now, 0.1f);
                b.Relationships.Adjust(a.Id, 10f, now, 0.1f);
                a.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.3f);
                b.Needs.TryGet(StandardNeeds.Social)?.Satisfy(0.3f);
                BondIfFree(a, b);
                // What the jilted partner does about it, if they ever find out, is up to them.
                foreach (var (x, y) in new[] { (a, b), (b, a) })
                {
                    if (x.PartnerId.IsNone || x.PartnerId == y.Id) continue;
                    var jilted = _sim.Creatures.Get(x.PartnerId);
                    if (jilted != null && jilted.IsAlive) _sim.Influence.Betray(x, y, jilted);
                }
            }

            var mother = a.Sex == Sex.Female ? a : b;
            var father = a.Sex == Sex.Female ? b : a;
            if (mother.Pregnancy != null || !mother.IsAlive || !father.IsAlive) return;
            var childSpecies = _sim.Species.OffspringSpecies(mother.Species, father.Species, _sim.Rng);
            if (childSpecies == null) return;
            if (mother.IsElder(_sim.Clock) && mother.Species.IsSapient) return;
            if (CountSpecies(childSpecies) >= childSpecies.PopulationCap && childSpecies.PopulationCap > 0) return;

            float fertility = childSpecies.Fertility
                * (0.5f + (mother.Genome.Get(GeneKeys.Fertility) + father.Genome.Get(GeneKeys.Fertility)) * 0.5f)
                * (0.4f + mother.Needs.Wellbeing * 0.6f);
            if (!mother.Species.IsRelatedTo(father.Species)) fertility *= 0.5f;
            // Crowding suppresses breeding (stress, competition): a soft carrying capacity.
            int crowd = 0;
            foreach (var o in _sim.Creatures.Near(mother.Position, 6)) if (o.Species.IsRelatedTo(mother.Species)) crowd++;
            float tolerance = mother.Species.IsSapient ? 30f : mother.Species.Size <= CreatureSize.Small ? 5f : 10f;
            fertility /= 1f + crowd / tolerance;
            // Large villages feel the strain too, long before they split.
            var village = _sim.Settlements.Get(mother.SettlementId);
            if (village != null) fertility /= 1f + (float)Math.Pow(village.Population / 45f, 2);
            if (mother.Species.IsSapient) fertility *= _sim.Config.Tuning.People.Fertility;
            if (!_sim.Rng.Chance(fertility)) return;

            float gestationDays = childSpecies.GestationDays * _sim.Rng.Range(0.9f, 1.1f);
            mother.Pregnancy = new Pregnancy(father.Id, father.Genome, father.Species, now, now + (long)(gestationDays * _sim.Clock.TicksPerDay));
            _sim.Events.Publish(new ConceptionEvent(now, mother, father));
        }

        private int CountSpecies(SpeciesDefinition s)
        {
            int n = 0;
            foreach (var c in _sim.Creatures.All) if (c.Species.IsRelatedTo(s) && c.IsAlive) n++;
            return n;
        }

        /// <summary>Two single adults who have grown fond of each other may become partners without mating first.</summary>
        internal void ConsiderCourtship(Creature a, Creature b)
        {
            if (a.Sex == b.Sex || a.Sex == Sex.None || b.Sex == Sex.None) return;
            if (!a.PartnerId.IsNone || !b.PartnerId.IsNone) return;
            if (!a.IsAdult(_sim.Clock) || !b.IsAdult(_sim.Clock) || Disposition.IsCloseBlood(a, b)) return;
            if (!_sim.Species.CanInterbreed(a.Species, b.Species)) return;
            float need = a.Species.IsRelatedTo(b.Species) ? 25f : 45f;
            if (a.Relationships.Opinion(b.Id) < need || b.Relationships.Opinion(a.Id) < need) return;
            BondIfFree(a, b);
        }

        internal void BondIfFree(Creature a, Creature b)
        {
            if (!a.PartnerId.IsNone || !b.PartnerId.IsNone || _sim.Ambitions.LivesAlone(a) || _sim.Ambitions.LivesAlone(b)) return;
            if (Disposition.IsCloseBlood(a, b)) return;
            if (a.Relationships.Opinion(b.Id) < 20f || b.Relationships.Opinion(a.Id) < 20f) return;
            a.PartnerId = b.Id;
            b.PartnerId = a.Id;
            a.Relationships.GetOrCreate(b.Id).Bond = Bond.Partner;
            b.Relationships.GetOrCreate(a.Id).Bond = Bond.Partner;
            int fromA = a.SettlementId, fromB = b.SettlementId;
            _sim.Diplomacy.OnMarriage(fromA, fromB);
            // Move in together: into a home one of them owns, otherwise with either's family until they build their own.
            var homeA = _sim.World.Structures.Get(a.HomeId);
            var homeB = _sim.World.Structures.Get(b.HomeId);
            var shared = homeA != null && homeA.OwnerId == a.Id ? homeA : homeB != null && homeB.OwnerId == b.Id ? homeB : homeA ?? homeB;
            a.HomeId = shared?.Id ?? EntityId.None;
            b.HomeId = shared?.Id ?? EntityId.None;
            if (shared != null && shared.SettlementId != 0) a.SettlementId = b.SettlementId = shared.SettlementId;
            _sim.Events.Publish(new PartnershipEvent(_sim.Clock.Tick, a, b, fromA, fromB));
        }

        public void GiveBirth(Creature mother)
        {
            var p = mother.Pregnancy;
            if (p == null) return;
            mother.Pregnancy = null;
            long now = _sim.Clock.Tick;
            var species = _sim.Species.OffspringSpecies(mother.Species, p.FatherSpecies, _sim.Rng) ?? mother.Species;
            var father = _sim.FindCreature(p.FatherId);
            int litter = _sim.Rng.Range(species.LitterMin, species.LitterMax);
            var children = new List<Creature>();
            Creature? raiser = father, namedAfter = null;

            for (int i = 0; i < litter; i++)
            {
                var child = _sim.Factory.CreateOffspring(mother, p, species, mother.Position, genome => _sim.Evolution.ShapeNewborn(genome, species, mother));
                _sim.Evolution.RecordBirthplace(child, mother);
                if (species.IsSapient)
                {
                    raiser = _sim.Influence.WhoRaises(mother, father, child);
                    child.FamilyName = raiser?.FamilyName ?? mother.FamilyName ?? WorldNames.FamilyName(species.Root.Id, _sim.Rng);
                    // Two people who go by the same full name would be impossible to tell apart in a story.
                    for (int tries = 0; tries < 20 && _sim.Creatures.All.Any(c => c.IsAlive && c.Name == child.Name && c.FamilyName == child.FamilyName); tries++)
                        child.Name = WorldNames.FirstName(species.Root.Id, child.Sex, _sim.Rng);
                }
                child.HomeId = mother.HomeId;
                child.SettlementId = mother.SettlementId;
                child.LeaderId = species.Social == SocialStyle.Pack ? (mother.LeaderId.IsNone ? mother.Id : mother.LeaderId) : mother.Id;

                mother.Children.Add(child.Id);
                father?.Children.Add(child.Id);
                mother.Relationships.GetOrCreate(child.Id, 70f).Bond = Bond.Kin;
                child.Relationships.GetOrCreate(mother.Id, 70f).Bond = Bond.Kin;
                if (father != null)
                {
                    father.Relationships.GetOrCreate(child.Id, 55f).Bond = Bond.Kin;
                    child.Relationships.GetOrCreate(father.Id, 55f).Bond = Bond.Kin;
                }
                if (species.IsSapient && _sim.Influence.HeroToNameAfter(child) is Creature hero)
                {
                    child.Name = hero.Name;
                    child.Namesake = hero.FullName;
                }
                else if (species.IsSapient && i == 0) namedAfter = _sim.Influence.NameAfterKin(child, mother, raiser);
                children.Add(child);
                _sim.Spawn(child);
                _sim.Events.Publish(new CreatureBornEvent(now, child, mother, father));
            }

            if (species.IsSapient && children.Count > 0) _sim.Events.Publish(new BirthEvent(now, mother, raiser, father, children, namedAfter));

            mother.Needs.TryGet(StandardNeeds.Hunger)?.Satisfy(-0.15f);
            mother.Needs.TryGet(StandardNeeds.Rest)?.Satisfy(-0.2f);
            mother.Status.Apply(StatusKind.Recovering, now + (long)(species.BirthRecoveryDays * _sim.Clock.TicksPerDay));

            // Childbirth carries risk for sapients, less so when a healer is close.
            if (species.IsSapient && _sim.Rng.Chance(_sim.Config.Tuning.People.ChildbirthRisk)) _sim.Kill(mother, "childbirth");
        }
    }
}
