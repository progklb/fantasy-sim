using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;

namespace FantasySim.Simulation.Social
{
    /// <summary>Who belongs to whom, among the living and the dead.</summary>
    internal static class Kinship
    {
        private static IEnumerable<EntityId> Closest(Creature c)
            => c.Children.Concat(c.Relationships.All.Where(r => r.Bond == Bond.Partner).Select(r => r.Other)).Append(c.MotherId).Append(c.FatherId).Where(id => !id.IsNone).Distinct();

        /// <summary>Partners, parents and children who have died, the latest first.</summary>
        public static List<Creature> LostKin(this Simulation sim, Creature c)
            => Closest(c).Select(id => sim.FindCreature(id)).Where(k => k != null && !k.IsAlive && k.Species.IsSapient).Select(k => k!).OrderByDescending(k => k.DeathTick).ThenBy(k => k.Id).ToList();

        /// <summary>Partners, parents and children who are still there.</summary>
        public static List<Creature> LivingKin(this Simulation sim, Creature c)
            => Closest(c).Select(id => sim.Creatures.Get(id)).Where(k => k != null && k.IsAlive && k.Species.IsSapient).Select(k => k!).ToList();

        /// <summary>Living brothers and sisters, those with only one parent in common included.</summary>
        public static List<Creature> Siblings(this Simulation sim, Creature c)
            => new[] { c.MotherId, c.FatherId }.Where(id => !id.IsNone).Select(id => sim.FindCreature(id)).Where(p => p != null).SelectMany(p => p!.Children)
                .Where(id => id != c.Id).Distinct().Select(id => sim.Creatures.Get(id)).Where(s => s != null && s.IsAlive).Select(s => s!).ToList();

        /// <summary>The parents of its parents, alive or dead.</summary>
        public static List<Creature> Grandparents(this Simulation sim, Creature c)
            => new[] { c.MotherId, c.FatherId }.Where(id => !id.IsNone).Select(id => sim.FindCreature(id)).Where(p => p != null).SelectMany(p => new[] { p!.MotherId, p.FatherId })
                .Where(id => !id.IsNone).Distinct().Select(id => sim.FindCreature(id)).Where(g => g != null).Select(g => g!).ToList();

        /// <summary>What <paramref name="kin"/> is to <paramref name="of"/>.</summary>
        public static string WordFor(Creature kin, Creature of)
        {
            bool she = kin.Sex == Sex.Female;
            if (kin.Id == of.MotherId) return "mother";
            if (kin.Id == of.FatherId || kin.Children.Contains(of.Id)) return she ? "mother" : "father";
            if (of.Children.Contains(kin.Id)) return she ? "daughter" : "son";
            if (!kin.MotherId.IsNone && kin.MotherId == of.MotherId || !kin.FatherId.IsNone && kin.FatherId == of.FatherId) return she ? "sister" : "brother";
            if (kin.Relationships.Get(of.Id)?.Bond == Bond.Kin) return kin.BirthTick > of.BirthTick ? "foster child" : she ? "foster mother" : "foster father";
            return "partner";
        }

        /// <summary>Two people stop being partners.</summary>
        public static void Part(Creature a, Creature? b)
        {
            if (b == null || a.PartnerId != b.Id) return;
            a.PartnerId = b.PartnerId = EntityId.None;
            foreach (var bond in new[] { a.Relationships.Get(b.Id), b.Relationships.Get(a.Id) }) if (bond != null) bond.Bond = Bond.Acquaintance;
        }

        /// <summary>From now on these two are family, whatever their blood says.</summary>
        public static void Adopt(Creature a, Creature b, float opinion)
        {
            foreach (var (x, y) in new[] { (a, b), (b, a) })
            {
                var bond = x.Relationships.GetOrCreate(y.Id);
                bond.Bond = Bond.Kin;
                if (bond.Opinion < opinion) bond.Opinion = opinion;
            }
        }
    }
}
