using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;

namespace FantasySim.Simulation.Lore
{
    /// <summary>Who was there on the day, and what became of them. People come back to it for years.</summary>
    internal sealed class BattleRecord
    {
        public War War { get; }
        public int BandId { get; }
        public int AttackerId { get; }
        public int DefenderId { get; }
        public string AttackerName { get; }
        /// <summary>The village where it was fought, which is also what the battle is called after.</summary>
        public string DefenderName { get; }
        public long StartedTick { get; }
        public long EndedTick { get; internal set; }
        /// <summary>Who led the raiders when it began.</summary>
        public EntityId CaptainId { get; }
        /// <summary>Who stood in their way.</summary>
        public EntityId ChampionId { get; internal set; }
        public List<EntityId> Raiders { get; } = new List<EntityId>();
        public List<EntityId> Defenders { get; } = new List<EntityId>();
        public List<EntityId> Fallen { get; } = new List<EntityId>();
        /// <summary>Those who ran although nobody had hurt them.</summary>
        public List<EntityId> Fled { get; } = new List<EntityId>();

        public BattleRecord(War war, int band, int attacker, int defender, string attackerName, string defenderName, EntityId captain, long tick)
        { War = war; BandId = band; AttackerId = attacker; DefenderId = defender; AttackerName = attackerName; DefenderName = defenderName; CaptainId = captain; StartedTick = tick; }

        public bool IsOver => EndedTick != 0;
        public bool WasThere(EntityId id) => Raiders.Contains(id) || Defenders.Contains(id);
        public bool WereOpposed(EntityId a, EntityId b) => Raiders.Contains(a) && Defenders.Contains(b) || Defenders.Contains(a) && Raiders.Contains(b);
        public bool WereTogether(EntityId a, EntityId b) => Raiders.Contains(a) && Raiders.Contains(b) || Defenders.Contains(a) && Defenders.Contains(b);
        public IEnumerable<EntityId> FallenOf(int village) => Fallen.Where(village == AttackerId ? Raiders.Contains : Defenders.Contains);
    }

    /// <summary>Someone sold something to someone in another village. If there is a war one day, they will meet again.</summary>
    internal sealed class Bargain
    {
        public EntityId SellerId { get; }
        public EntityId BuyerId { get; }
        public int BuyerVillageId { get; }
        public string Good { get; }
        public long Tick { get; }
        public Bargain(EntityId seller, EntityId buyer, int buyerVillage, string good, long tick) { SellerId = seller; BuyerId = buyer; BuyerVillageId = buyerVillage; Good = good; Tick = tick; }
    }
}
