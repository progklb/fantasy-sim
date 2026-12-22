namespace FantasySim.Diplomacy
{
    public enum WarOutcome { Ongoing, Stalemate, AttackerVictory, DefenderVictory, Ended }

    /// <summary>A war between two communities, from declaration to peace.</summary>
    public sealed class War
    {
        public int Id { get; }
        public int AttackerId { get; }
        public int DefenderId { get; }
        /// <summary>Completes "over ...".</summary>
        public string Cause { get; }
        public bool WasBetrayal { get; }
        public long StartedTick { get; }
        public long EndedTick { get; internal set; }
        public long LastBattleTick { get; set; }
        public WarOutcome Outcome { get; internal set; }
        public int AttackerLosses { get; private set; }
        public int DefenderLosses { get; private set; }
        public int AttackerVictories { get; private set; }
        public int DefenderVictories { get; private set; }

        public War(int id, int attacker, int defender, string cause, bool betrayal, long tick)
        {
            Id = id; AttackerId = attacker; DefenderId = defender; Cause = cause; WasBetrayal = betrayal;
            StartedTick = tick; LastBattleTick = tick;
        }

        public bool IsOver => Outcome != WarOutcome.Ongoing;
        public int Battles => AttackerVictories + DefenderVictories;
        public bool Involves(int id) => id == AttackerId || id == DefenderId;
        public int EnemyOf(int id) => id == AttackerId ? DefenderId : AttackerId;
        public int LossesOf(int id) => id == AttackerId ? AttackerLosses : DefenderLosses;

        public void RecordDeath(int id)
        {
            if (id == AttackerId) AttackerLosses++;
            else if (id == DefenderId) DefenderLosses++;
        }

        public void RecordVictory(int id)
        {
            if (id == AttackerId) AttackerVictories++;
            else if (id == DefenderId) DefenderVictories++;
        }

        /// <summary>Positive when <paramref name="id"/> is winning: battles won count for more than bodies.</summary>
        public int ScoreFor(int id)
        {
            int score = (AttackerVictories - DefenderVictories) * 3 + DefenderLosses - AttackerLosses;
            return id == AttackerId ? score : -score;
        }
    }
}
