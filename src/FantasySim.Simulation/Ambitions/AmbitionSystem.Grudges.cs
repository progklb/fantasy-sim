using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Ambitions
{
    /// <summary>Why someone would want to see a village fall. Everything here has happened, and is remembered somewhere else in the world.</summary>
    public sealed partial class AmbitionSystem
    {
        /// <summary>How bad an opinion has to be before a wound or a theft is worth an army.</summary>
        private const float Unforgiven = -10f;
        /// <summary>What a village's own grievance has to weigh before one of its people makes it theirs.</summary>
        private const float Rankling = 20f;
        private const int YearsOfDefeat = 8;

        /// <summary>Something that someone holds against a whole village.</summary>
        private readonly struct Grudge
        {
            public readonly Settlement Village;
            public readonly AmbitionCause Cause;
            public readonly float Weight;
            public readonly EntityId About;
            /// <summary>See <see cref="Ambition.Matter"/>.</summary>
            public readonly string? Matter;
            public Grudge(Settlement village, AmbitionCause cause, float weight, EntityId about = default, string? matter = null)
            { Village = village; Cause = cause; Weight = weight; About = about; Matter = matter; }
        }

        /// <summary>What someone holds against a village within reach, the worst first. Empty if nobody anywhere has done them any harm.</summary>
        private List<Grudge> GrudgesOf(Creature c, Settlement home, Creature? leader)
        {
            var all = new List<Grudge>();
            void Add(int village, AmbitionCause cause, float weight, EntityId about = default, string? matter = null)
            {
                if (_sim.Settlements.Get(village) is Settlement v && (v == home || IsWithinReach(v.Center, home.Center, Reach))) all.Add(new Grudge(v, cause, weight, about, matter));
            }
            float Fresh(long since, float perYear) => Math.Max(0.6f, 1f - perYear * (Now - since) / Year);
            int Lives(EntityId id) => _sim.Creatures.Get(id) is Creature other && other.IsAlive ? other.SettlementId : 0;

            // Their own village.
            if (_all.Any(a => a.HolderId == c.Id && a.Kind == AmbitionKind.Lead && a.State == AmbitionState.GivenUp && a.VillageId == home.Id)) Add(home.Id, AmbitionCause.Rejected, 2f, home.LeaderId);
            else if (leader != null && c.Relationships.Opinion(leader.Id) < -40f) Add(home.Id, AmbitionCause.Dislike, 1.5f, leader.Id);

            // Grief does not end with the war, nor with the death of whoever is to blame.
            foreach (var dead in _sim.LostKin(c))
                if (_sim.FindCreature(dead.KilledBy) is Creature killer && killer.Species.IsSapient && !killer.IsUndead && killer != c && killer.SettlementId != home.Id)
                    Add(killer.SettlementId, AmbitionCause.Bereaved, // the dead still belong to the village they died in
                         (killer.IsAlive ? 2.1f : 1.9f) * Fresh(dead.DeathTick!.Value, 0.03f), dead.Id);

            foreach (var harm in _sim.Influence.HarmsDoneTo(c))
            {
                if (harm.BanishedFrom != 0) { if (harm.BanishedFrom != home.Id) Add(harm.BanishedFrom, AmbitionCause.Banished, 1.9f * Fresh(harm.Tick, 0.04f), harm.By, harm.What); }
                else if (Lives(harm.By) is int there && there != home.Id) Add(there, AmbitionCause.Wronged, 1.5f * Fresh(harm.Tick, 0.08f), harm.By, harm.What);
            }
            foreach (var bond in c.Relationships.All)
                if (bond.Opinion <= Unforgiven && Lives(bond.Other) is int there && there != home.Id && DeedOf(c, bond) is string deed) Add(there, AmbitionCause.Wronged, (1.1f - bond.Opinion / 200f) * Fresh(bond.HurtTick, 0.08f), bond.Other, deed);

            // What the whole village has suffered.
            var ledger = _sim.Diplomacy.Ledger;
            foreach (var war in ledger.History.Where(w => w.Involves(home.Id)))
            {
                int enemy = war.EnemyOf(home.Id);
                if (!war.IsOver) Add(enemy, AmbitionCause.War, 1.6f, matter: war.Cause);
                else if (war.Outcome == (war.AttackerId == home.Id ? WarOutcome.DefenderVictory : WarOutcome.AttackerVictory) && Now - war.EndedTick < YearsOfDefeat * Year) Add(enemy, AmbitionCause.Defeat, 1.4f * Fresh(war.EndedTick, 0.05f), matter: war.Cause);
            }
            foreach (var relation in ledger.Relations.Where(r => r.A == home.Id || r.B == home.Id))
                if (relation.WorstOf(home.Id) is Grievance worst && worst.Weight >= Rankling) Add(relation.Other(home.Id), AmbitionCause.Grievance, Math.Min(1.35f, 0.9f + worst.Weight / 100f), matter: worst.Reason);

            return all.OrderByDescending(g => g.Weight).ThenBy(g => g.Village.Center.StepsTo(home.Center)).ThenBy(g => g.Village.Id).ToList();
        }

        /// <summary>What someone did to them, to follow the name of whoever did it. Null for what is not worth an army.</summary>
        private string? DeedOf(Creature c, Relationship bond) => bond.Worst switch
        {
            Hurt.Blow => "attacked them",
            Hurt.Theft => "stole food from them",
            Hurt.Treasure when _sim.Artifacts.Registry.Get(bond.HurtAbout.Value) is Artifact a => $"stole {a.Name} from them",
            Hurt.Killing when _sim.FindCreature(bond.HurtAbout) is Creature dead && dead != c => $"killed {dead.FullName}",
            _ => null,
        };
    }
}
