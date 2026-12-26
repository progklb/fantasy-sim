using System.Collections.Generic;
using System.Linq;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Lore
{
    /// <summary>Passes each question on to the story system that knows the answer, or gives the plain one if that system is switched off.</summary>
    internal sealed class StoryInfluence : NoStories
    {
        private readonly Simulation _sim;
        internal StoryInfluence(Simulation sim) { _sim = sim; }

        public override bool WillNotFight(Creature a, Creature b) => _sim.Wars.IsOn && _sim.Wars.WillNotFight(a, b);

        public override bool StaysAway(Creature guest, Settlement village) => _sim.Villages.IsOn && _sim.Villages.StaysAway(guest, village);
        public override bool WontLiveIn(Creature c, Settlement village) => _sim.Villages.IsOn && _sim.Villages.WontLiveIn(c, village);
        public override IEnumerable<Harm> HarmsDoneTo(Creature c)
        {
            foreach (var end in _sim.Families.LooseEnds.All.Where(e => e.Who == c.Id && e.IsKnown))
            {
                int from = end.Kind == LooseEndKind.Banished ? _sim.Settlements.All.FirstOrDefault(v => v.Name == end.Thing)?.Id ?? 0 : 0;
                string? what = end.Kind switch
                {
                    LooseEndKind.Banished => from == 0 ? null : end.Reason,
                    LooseEndKind.Taken => $"took their {end.Thing} when they were lying on the ground",
                    LooseEndKind.Scar => "gave them a scar in battle",
                    LooseEndKind.TurnedAway => "refused them food when they had nothing to eat",
                    LooseEndKind.Ousted => $"took their place as the leader of {end.Thing}",
                    _ => null,
                };
                if (what != null) yield return new Harm(end.Other, what, end.Since, from);
            }
        }
        public override bool Banish(Creature c, Creature leader, Settlement village, string reason, out Settlement? refuge)
        {
            refuge = null;
            if (!_sim.Villages.IsOn) return false;
            refuge = _sim.Villages.Banish(c, leader, village, reason);
            return true;
        }
        public override void Pardon(Creature c, Settlement village) { if (_sim.Villages.IsOn) _sim.Families.LooseEnds.RemoveAll(e => e.Kind == LooseEndKind.Banished && e.Who == c.Id && e.Thing == village.Name); }
        public override float Goodwill(Settlement giver, Settlement hungry) => _sim.Villages.IsOn ? _sim.Villages.Owes(giver, hungry) : base.Goodwill(giver, hungry);
        public override string RefuseFood(Settlement hungry, Settlement hoarder) => _sim.Villages.IsOn ? _sim.Villages.Refuse(hungry, hoarder) : base.RefuseFood(hungry, hoarder);

        public override void Betray(Creature cheat, Creature lover, Creature jilted) { if (_sim.Families.IsOn) _sim.Families.Betray(cheat, lover, jilted); }
        public override Creature? WhoRaises(Creature mother, Creature? father, Creature child) => _sim.Families.IsOn ? _sim.Families.WhoRaises(mother, father, child) : base.WhoRaises(mother, father, child);
        public override Creature? Guardian(Creature child) => _sim.Families.IsOn ? _sim.Families.Guardian(child) : base.Guardian(child);
        public override Creature? NameAfterKin(Creature child, Creature mother, Creature? raiser) => _sim.Families.IsOn ? _sim.Families.NameAfterKin(child, mother, raiser) : base.NameAfterKin(child, mother, raiser);
        public override Creature? HeroToNameAfter(Creature child) => _sim.Tales.NamesakeFor(child);
    }
}
