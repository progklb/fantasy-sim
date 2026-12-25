using System;
using System.Collections.Generic;
using System.Linq;
using Groundwork.Foundation;

namespace FantasySim.Diplomacy
{
    /// <summary>
    /// Every relation, pact and war between a set of communities, identified by plain numbers. It enforces the rules
    /// of treaties (a declaration of war ends an alliance, a truce runs out) and leaves the choices to the caller.
    /// </summary>
    public sealed class DiplomaticLedger
    {
        private readonly OrderedMap<(int, int), Relation> _relations = new OrderedMap<(int, int), Relation>();
        private readonly List<War> _wars = new List<War>();

        private readonly bool _isBlank;

        /// <param name="isBlank">Nothing is ever written down, so everyone is a stranger every time. For a world without diplomacy.</param>
        public DiplomaticLedger(bool isBlank = false) { _isBlank = isBlank; }

        public IEnumerable<Relation> Relations => _relations.Values;
        /// <summary>Every war ever fought, oldest first.</summary>
        public IReadOnlyList<War> History => _wars;
        public IEnumerable<War> Wars => _wars.Where(w => !w.IsOver);

        private static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);

        public Relation? Find(int a, int b) => _relations.TryGetValue(Key(a, b), out var r) ? r : null;

        public Relation Between(int a, int b)
        {
            if (_isBlank) return new Relation(a, b);
            if (!_relations.TryGetValue(Key(a, b), out var r)) _relations[Key(a, b)] = r = new Relation(a, b);
            return r;
        }

        public Pact PactBetween(int a, int b) => a == b ? Pact.None : Find(a, b)?.Pact ?? Pact.None;
        public bool AtWar(int a, int b) => PactBetween(a, b) == Pact.War;

        public War? WarBetween(int a, int b)
        {
            for (int i = _wars.Count - 1; i >= 0; i--)
                if (!_wars[i].IsOver && _wars[i].Involves(a) && _wars[i].Involves(b)) return _wars[i];
            return null;
        }

        public IEnumerable<War> WarsOf(int id) => Wars.Where(w => w.Involves(id));
        public IEnumerable<int> AlliesOf(int id) => With(id, Pact.Alliance).Select(r => r.Other(id));

        /// <summary>The community this one pays tribute to, or 0.</summary>
        public int OverlordOf(int id) => With(id, Pact.Tribute).FirstOrDefault(r => r.TributaryId == id)?.Other(id) ?? 0;

        private IEnumerable<Relation> With(int id, Pact pact) => _relations.Values.Where(r => r.Pact == pact && (r.A == id || r.B == id));

        // ---------------- Treaties ----------------

        public War DeclareWar(int attacker, int defender, string cause, long tick)
        {
            var existing = WarBetween(attacker, defender);
            if (existing != null) return existing;
            var r = Between(attacker, defender);
            bool betrayal = r.Pact == Pact.Alliance;
            var war = new War(_wars.Count + 1, attacker, defender, cause, betrayal, tick);
            _wars.Add(war);
            if (betrayal) r.Wrong(defender, "a broken alliance", 45f, tick);
            r.SetPact(Pact.War, tick);
            r.AdjustTrust(-30f);
            return war;
        }

        public void Ally(int a, int b, long tick)
        {
            if (AtWar(a, b)) throw new InvalidOperationException("Make peace before making an alliance.");
            Between(a, b).SetPact(Pact.Alliance, tick);
        }

        public void PayTribute(int tributary, int overlord, long tick)
        {
            if (AtWar(tributary, overlord)) throw new InvalidOperationException("Tribute during a war is agreed with MakePeace.");
            Between(tributary, overlord).SetPact(Pact.Tribute, tick, tributary: tributary);
        }

        /// <summary>Ends an alliance, truce or tribute without a war.</summary>
        public void Dissolve(int a, int b, long tick)
        {
            var r = Find(a, b);
            if (r != null && r.Pact != Pact.War) r.SetPact(Pact.None, tick);
        }

        /// <summary>Ends a war. The loser may be made to pay tribute; otherwise both sides are bound by a truce.</summary>
        public void MakePeace(War war, WarOutcome outcome, bool withTribute, long tick, long truceUntil)
        {
            if (war.IsOver) return;
            if (outcome == WarOutcome.Ongoing) throw new ArgumentException("A peace needs an outcome.");
            war.Outcome = outcome;
            war.EndedTick = tick;
            var r = Between(war.AttackerId, war.DefenderId);
            r.Forgive(0.5f);
            int loser = outcome == WarOutcome.AttackerVictory ? war.DefenderId : outcome == WarOutcome.DefenderVictory ? war.AttackerId : 0;
            if (withTribute && loser != 0) r.SetPact(Pact.Tribute, tick, tributary: loser);
            else r.SetPact(Pact.Truce, tick, truceUntil);
        }

        /// <summary>Lets time pass: truces expire and old wrongs fade a little.</summary>
        public void Age(long tick, float forgiveness)
        {
            foreach (var r in _relations.Values)
            {
                if (r.Pact != Pact.War) r.Forgive(forgiveness);
                if (r.Pact == Pact.Truce && tick >= r.PactUntil) r.SetPact(Pact.None, tick);
            }
        }

        /// <summary>Removes a community that no longer exists and ends its wars.</summary>
        public void Remove(int id, long tick)
        {
            foreach (var w in WarsOf(id).ToList()) { w.Outcome = WarOutcome.Ended; w.EndedTick = tick; }
            foreach (var key in _relations.Keys.Where(k => k.Item1 == id || k.Item2 == id).ToList()) _relations.Remove(key);
        }
    }
}
