using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    /// <summary>Why someone raised a hand against someone else.</summary>
    public enum FightReason
    {
        Unknown,
        /// <summary>Their villages were at war.</summary>
        War,
        /// <summary>One of them was robbing the other.</summary>
        Robbery,
        /// <summary>The other had attacked first.</summary>
        StruckBack,
        /// <summary>To help someone the other was fighting.</summary>
        Helping,
        /// <summary>The other had killed someone they loved.</summary>
        Revenge,
        /// <summary>The other had stolen from them.</summary>
        Theft,
        /// <summary>The other had taken their place as the leader of the village.</summary>
        Ousted,
        /// <summary>The other had once refused them food.</summary>
        TurnedAway,
        /// <summary>They could not stand each other.</summary>
        Grudge,
        /// <summary>Only because of the people the other belongs to.</summary>
        Hatred,
        /// <summary>To eat the other.</summary>
        Food,
        /// <summary>The other had come too close to a beast that wants to be left alone.</summary>
        Territory,
        /// <summary>A warrior or ranger was keeping a beast away from their village.</summary>
        Guarding,
        /// <summary>Neighbours went after a man-eater together.</summary>
        Mob,
        /// <summary>A beast had the treasure they were looking for.</summary>
        Quest,
    }

    /// <summary>One going for another, person or beast.</summary>
    public sealed class Clash
    {
        public EntityId AttackerId { get; }
        public EntityId DefenderId { get; }
        public FightReason Reason { get; internal set; }
        /// <summary>Who was helped or avenged, if that was the reason.</summary>
        public EntityId AboutId { get; internal set; }
        /// <summary>What had been stolen or was looked for, if that was the reason.</summary>
        public string? Thing { get; internal set; }
        public long LastTick { get; internal set; }
        public long FirstTick { get; }
        /// <summary>True if the defender was running away when the last blow fell.</summary>
        public bool WasChased { get; internal set; }
        /// <summary>True if the defender was asleep when the first blow fell.</summary>
        public bool WasAsleep { get; internal set; }

        internal Clash(EntityId attacker, EntityId defender, long tick) { AttackerId = attacker; DefenderId = defender; FirstTick = LastTick = tick; }
    }

    /// <summary>One person killed by another, or by a beast.</summary>
    public sealed class Killing
    {
        public EntityId KillerId { get; }
        public EntityId VictimId { get; }
        /// <summary>Where the victim lived.</summary>
        public int VillageId { get; }
        public FightReason Reason { get; }
        public long Tick { get; }

        internal Killing(EntityId killer, EntityId victim, int village, FightReason reason, long tick) { KillerId = killer; VictimId = victim; VillageId = village; Reason = reason; Tick = tick; }
    }

    /// <summary>Someone who came to help someone else in a fight.</summary>
    public sealed class Rescue
    {
        public EntityId HelperId { get; }
        public EntityId HelpedId { get; }
        public EntityId EnemyId { get; }
        public long Tick { get; }

        internal Rescue(EntityId helper, EntityId helped, EntityId enemy, long tick) { HelperId = helper; HelpedId = helped; EnemyId = enemy; Tick = tick; }
    }

    /// <summary>
    /// Watches fights between people, and between people and beasts, and works out what they were about. It only listens: nothing in the simulation depends on it,
    /// and it uses no random numbers, so a world goes the same way with or without it.
    /// </summary>
    public sealed partial class FightRecorder
    {
        /// <summary>A fight that has been quiet for this many hours is over.</summary>
        private const int FightLasts = 24;
        private const float Dislike = -20f, HatredOfPeople = -0.6f;
        private const int OldEnoughToRun = 5;

        private readonly Simulation _sim;
        private readonly List<Clash> _clashes = new List<Clash>();
        private readonly List<Killing> _killings = new List<Killing>();
        private readonly List<Rescue> _rescues = new List<Rescue>();
        private readonly List<(EntityId Thief, EntityId Owner, string Thing)> _thefts = new List<(EntityId, EntityId, string)>();

        /// <summary>Who has killed whom, the latest last.</summary>
        public IReadOnlyList<Killing> Killings => _killings;
        /// <summary>Who came to help whom this past year, the latest last.</summary>
        public IReadOnlyList<Rescue> Rescues => _rescues;

        internal FightRecorder(Simulation sim)
        {
            _sim = sim;
            if (!sim.Config.ExplainFights) return;
            sim.Events.Subscribe<AttackEvent>(e => OnBlow(e.Attacker, e.Defender));
            sim.Events.Subscribe<SpellCastEvent>(e => { if (e.Target != null && (e.Spell == Arcana.SpellCatalog.Firebolt || e.Spell == Arcana.SpellCatalog.DrainLife)) OnBlow(e.Caster, e.Target); });
            sim.Events.Subscribe<ArtifactEvent>(e => { if (e.Change == ArtifactChange.Stolen && e.Bearer != null && e.Former != null) _thefts.Add((e.Bearer.Id, e.Former.Id, e.Artifact.Name)); });
            sim.Events.Subscribe<CreatureDiedEvent>(OnDied);
        }

        private long Now => _sim.Clock.Tick;
        private static bool IsPerson(Creature c) => c.Species.IsSapient && !c.IsUndead;
        private static bool IsBeast(Creature c) => !c.Species.IsSapient && !c.IsUndead;
        /// <summary>What beasts do to each other is their own business.</summary>
        private static bool IsTold(Creature a, Creature b) => IsPerson(a) && (IsPerson(b) || IsBeast(b)) || IsBeast(a) && IsPerson(b);

        /// <summary>The latest time one went for the other, if that fight is still going on or has only just ended.</summary>
        public Clash? Find(EntityId attacker, EntityId defender) => _clashes.FirstOrDefault(c => c.AttackerId == attacker && c.DefenderId == defender && Now - c.LastTick <= FightLasts);

        private void OnBlow(Creature attacker, Creature defender)
        {
            if (!IsTold(attacker, defender)) return;
            var clash = Open(attacker, defender);
            clash.LastTick = Now;
            clash.WasChased = defender.CurrentBehaviour == "Flee";
        }

        private void OnDied(CreatureDiedEvent e)
        {
            if (e.Killer == null || !IsPerson(e.Creature) || !IsTold(e.Killer, e.Creature)) return;
            _killings.Add(new Killing(e.Killer.Id, e.Creature.Id, e.Creature.SettlementId, Find(e.Killer.Id, e.Creature.Id)?.Reason ?? FightReason.Unknown, Now));
        }

        /// <summary>Whether the bad blood is really there, and not long forgiven.</summary>
        private static bool Dislikes(Creature a, Creature b) => a.Relationships.Opinion(b.Id) <= Dislike;

        private Clash Open(Creature attacker, Creature defender)
        {
            var clash = Find(attacker.Id, defender.Id);
            if (clash != null) return clash;
            _clashes.RemoveAll(c => Now - c.LastTick > FightLasts);
            _clashes.Add(clash = new Clash(attacker.Id, defender.Id, Now) { WasAsleep = defender.Activity == "sleeping" });
            if (IsBeast(attacker)) ExplainBeast(clash, attacker, defender);
            else if (IsBeast(defender)) ExplainAgainstBeast(clash, attacker, defender);
            else Explain(clash, attacker, defender);
            if (clash.Reason == FightReason.Helping)
            {
                _rescues.RemoveAll(r => Now - r.Tick > _sim.Clock.TicksPerYear);
                _rescues.Add(new Rescue(attacker.Id, clash.AboutId, defender.Id, Now));
            }
            return clash;
        }

        private void Explain(Clash clash, Creature attacker, Creature defender)
        {
            void Because(FightReason reason, EntityId about = default, string? thing = null) { clash.Reason = reason; clash.AboutId = about; clash.Thing = thing; }

            if (_sim.Diplomacy.Ledger.AtWar(attacker.SettlementId, defender.SettlementId)) Because(FightReason.War);
            else if ((attacker.GangId == 0) != (defender.GangId == 0) && attacker.CaravanId + defender.CaravanId != 0) Because(FightReason.Robbery);
            else if (Find(defender.Id, attacker.Id) != null) Because(FightReason.StruckBack);
            else if (OpponentOf(defender) is Creature friend && friend != attacker && Disposition.AreAllied(attacker, friend))
            {
                Open(defender, friend); // they may not have landed a blow yet
                Because(FightReason.Helping, friend.Id);
            }
            else if (!Dislikes(attacker, defender))
            {
                if (_sim.Species.Relation(attacker.Species, defender.Species) <= HatredOfPeople) Because(FightReason.Hatred);
            }
            else if (LovedOneKilledBy(defender, attacker) is Creature dead) Because(FightReason.Revenge, dead.Id);
            else if (_thefts.LastOrDefault(t => t.Thief == defender.Id && t.Owner == attacker.Id).Thing is string thing) Because(FightReason.Theft, default, thing);
            else if (_sim.Families.LooseEnds.Find(LooseEndKind.Ousted, attacker, defender) != null) Because(FightReason.Ousted);
            else if (_sim.Families.LooseEnds.Find(LooseEndKind.TurnedAway, attacker, defender) != null) Because(FightReason.TurnedAway);
            else Because(FightReason.Grudge);
        }

        /// <summary>Which person someone is fighting or hunting at the moment, or was until just now.</summary>
        private Creature? OpponentOf(Creature c)
        {
            if (IsAfter(c) is Creature target) return IsPerson(target) ? target : null;
            return _clashes.Where(x => x.AttackerId == c.Id && Now - x.LastTick <= FightLasts / 2).OrderByDescending(x => x.LastTick)
                .Select(x => _sim.FindCreature(x.DefenderId)).FirstOrDefault(x => x != null && IsPerson(x));
        }

        /// <summary>Whom someone is going for right now. Only a beast hunts people.</summary>
        private Creature? IsAfter(Creature c) => c.CurrentBehaviour == "Attack" || c.CurrentBehaviour == "Hunt" && IsBeast(c) ? _sim.FindCreature(c.TargetId) : null;

        private Creature? LovedOneKilledBy(Creature killer, Creature mourner)
            => _killings.Where(k => k.KillerId == killer.Id).Select(k => _sim.FindCreature(k.VictimId)).OfType<Creature>()
                .LastOrDefault(d => IsFamily(mourner, d) || mourner.Relationships.Opinion(d.Id) > 30f);

        /// <summary>Someone who has died is no longer a partner by name, but the bond is still there.</summary>
        private static bool IsFamily(Creature mourner, Creature dead) => Disposition.IsKin(mourner, dead) || mourner.Relationships.Get(dead.Id)?.Bond == Bond.Partner;

        // ---------------- Telling it ----------------

        /// <summary>What a killing was about, in a sentence, or null if there is nothing to say.</summary>
        public string? Describe(Creature dead, Creature killer)
        {
            var clash = Find(killer.Id, dead.Id);
            if (clash == null || clash.Reason == FightReason.War) return null;
            if (IsBeast(killer)) return DescribeKillByBeast(clash, dead, killer);
            if (IsBeast(dead)) return DescribeKillOfBeast(clash, dead, killer);
            var about = _sim.FindCreature(clash.AboutId);
            var first = Find(dead.Id, killer.Id);
            string? itsDoing = clash.Reason switch
            {
                FightReason.Robbery when dead.GangId != 0 => $"{dead.Name} was robbing a caravan",
                FightReason.StruckBack when first != null => $"{dead.Name} had attacked {killer.Name} first{Purpose(first, dead, killer)}",
                FightReason.Revenge when about != null => $"{dead.Name} had killed {about.Label}, {WhoIs(about, killer)}",
                FightReason.Theft => $"{dead.Name} had stolen {clash.Thing} from {killer.Name}",
                FightReason.Ousted => $"{dead.Name} had taken {killer.Name}'s place as leader",
                FightReason.TurnedAway => $"{dead.Name} had once refused to give {killer.Name} food",
                _ => null,
            };
            string? killersDoing = clash.Reason switch
            {
                FightReason.Robbery when killer.GangId != 0 => $"{killer.Name} was robbing a caravan",
                FightReason.Helping when about != null => $"{killer.Name} had come to help {about.Label}{Cause(dead, about)}",
                FightReason.Grudge => $"{killer.Name} could not stand {dead.Name}",
                FightReason.Hatred => $"{killer.Name} attacked {dead.Name} only because they were {A(dead)}",
                _ => null,
            };
            bool chased = clash.WasChased && _sim.Clock.TicksToYears(Now - dead.BirthTick) >= OldEnoughToRun;
            if (itsDoing != null) return itsDoing + (!chased ? "" : clash.Reason == FightReason.StruckBack || clash.Reason == FightReason.Robbery ? ", but was running away by then" : ", and was running away");
            if (killersDoing != null) return killersDoing + (chased ? $", and killed {dead.Name} as they ran away" : "");
            return chased ? $"{dead.Name} was running away" : null;
        }

        /// <summary>Why the dead one had attacked the killer, as the end of a sentence.</summary>
        private string Purpose(Clash clash, Creature attacker, Creature defender)
        {
            var about = _sim.FindCreature(clash.AboutId);
            return clash.Reason switch
            {
                FightReason.Helping when about != null => $", to help {about.Label}",
                FightReason.Revenge when about != null => $", because {defender.Name} had killed {about.Label}, {WhoIs(about, attacker)}",
                FightReason.Theft => $", because {defender.Name} had stolen {clash.Thing}",
                FightReason.Hatred => $", only because {defender.Name} is {A(defender)}",
                _ => "",
            };
        }

        /// <summary>How the one who needed help had got into the fight.</summary>
        private string Cause(Creature enemy, Creature helped)
        {
            if (helped.KilledBy == enemy.Id) return $", whom {enemy.Name} had just killed";
            var attack = Find(enemy.Id, helped.Id);
            if (attack == null) return "";
            if (attack.Reason != FightReason.StruckBack) return $", whom {enemy.Name} had attacked";
            var start = Find(helped.Id, enemy.Id);
            return start?.Reason == FightReason.Helping && _sim.FindCreature(start.AboutId) is Creature other ? $" after {enemy.Name} had attacked {other.Label}" : ", who had started the fight";
        }

        private static string WhoIs(Creature dead, Creature mourner) => IsFamily(mourner, dead) ? $"the {Kinship.WordFor(dead, mourner)} of {mourner.Name}" : $"a friend of {mourner.Name}";

        private static string A(Creature c)
        {
            string people = c.Species.Name.ToLowerInvariant();
            return ("aeiou".IndexOf(people[0]) >= 0 ? "an " : "a ") + people;
        }

        private bool WasAdult(Creature dead) => _sim.Clock.TicksToYears((dead.DeathTick ?? Now) - dead.BirthTick) >= dead.Species.MaturityYears;

        /// <summary>How someone made their name in fights with another village this past year, for example "killed three people from Brightmere to protect their neighbours". Null if something else made it.</summary>
        public string? DeedsOf(Creature c)
        {
            var enemies = _killings.Where(k => k.KillerId == c.Id && k.VillageId != 0 && k.VillageId != c.SettlementId && Now - k.Tick < _sim.Clock.TicksPerYear)
                .Select(k => (Killing: k, Victim: _sim.FindCreature(k.VictimId))).Where(k => k.Victim != null && WasAdult(k.Victim))
                .GroupBy(k => k.Killing.VillageId).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault()?.ToList();
            if (enemies == null || !(_sim.Settlements.Find(enemies[0].Killing.VillageId) is Settlement home)) return null;
            if (enemies.Sum(k => Combat.CombatSystem.RenownFor(k.Victim!)) < c.Renown / 2f) return null;

            string people = enemies.Count == 1 ? enemies[0].Victim!.Label + " of" : Legends.NumberWords.Of(enemies.Count) + " people from";
            bool defending = enemies.Any(k => k.Killing.Reason == FightReason.Helping) && enemies.All(k => k.Killing.Reason == FightReason.Helping || k.Killing.Reason == FightReason.StruckBack);
            return $"killed {people} {home.Name}{(defending ? " to protect their neighbours" : "")}";
        }
    }
}
