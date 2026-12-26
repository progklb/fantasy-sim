using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using FantasySim.World.Map;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// Follows every named thing through the world. Weapons earn names in great deeds and master smiths make new wonders.
    /// They pass to heirs, are looted from the dead, stolen, buried and lost, and people go looking for them.
    /// A village never forgets what was taken from it.
    /// </summary>
    public sealed partial class ArtifactSystem : WorldSystem
    {
        private const int SmallestWorkshop = 14;

        private ArtifactTuning Tuning => _sim.Config.Tuning.Artifacts;
        private readonly Rng _rng;

        public ArtifactRegistry Registry { get; } = new ArtifactRegistry();

        internal ArtifactSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Artifacts)
        {
            _rng = rng;
            Listen<CreatureDiedEvent>(OnDied);
            Listen<EpithetEvent>(OnEpithet);
            Listen<BattleEvent>(OnBattle);
            Listen<WarDeclaredEvent>(e => { ArmChampion(e.Attacker); ArmChampion(e.Defender); });
            Listen<PeaceEvent>(OnPeace);
            Listen<PactEvent>(OnPact);
            Listen<LeaderChangedEvent>(OnLeader);
            Listen<SettlementAbandonedEvent>(OnAbandoned);
            Listen<NewYearEvent>(_ => PressClaims());
        }

        // ---------------- Where things are ----------------

        /// <summary>The village an artifact belongs to today, through its bearer or its keepers, or 0.</summary>
        public int VillageOf(Artifact a)
            => a.State == ArtifactState.Enshrined ? a.KeeperId : a.State == ArtifactState.Held ? _sim.Creatures.Get(a.HolderId)?.SettlementId ?? 0 : 0;

        /// <summary>Where an artifact is right now.</summary>
        public GridPoint PositionOf(Artifact a)
        {
            if (a.State == ArtifactState.Held) return _sim.Creatures.Get(a.HolderId)?.Position ?? a.RestingPlace;
            if (a.State == ArtifactState.Enshrined) return _sim.Settlements.Find(a.KeeperId)?.Center ?? a.RestingPlace;
            return a.RestingPlace;
        }

        private static float Worth(Artifact a) => a.Fame + a.Quality * 10f;

        // ---------------- Changing hands ----------------

        internal void Give(Artifact a, Creature to, ArtifactChange change, string story)
        {
            var former = Release(a);
            a.GiveTo(to.Id, _sim.Clock.Tick, story);
            if (!to.Species.IsSapient)
            {
                Announce(a, change, to, story, to.Position, former); // a beast's hoard can hold any number of things
                _sim.Enchantments.OnParted(a, former);
                return;
            }
            var spare = to.Treasure;
            if (spare != null && !to.IsObsessedWith(a) && (Worth(spare) > Worth(a) || to.IsObsessedWith(spare))) { to.Treasure = spare; spare = a; }
            else to.Treasure = a;
            Announce(a, change, to, story, to.Position, former);
            _sim.Enchantments.OnParted(a, former);
            CheckReturned(a, to.SettlementId, to);
            if (spare != null) HandOn(spare, to);
        }

        /// <summary>Nobody needs two treasures: the lesser one goes to family, or to the village.</summary>
        private void HandOn(Artifact a, Creature from)
        {
            var kin = Family(from).FirstOrDefault(k => k.Treasure == null);
            var village = _sim.Settlements.Get(from.SettlementId);
            if (kin != null) Give(a, kin, ArtifactChange.Given, $"{from.Label} gave {a.Name} to {kin.Label}");
            else if (village != null) Enshrine(a, village, $"{from.Label} gave {a.Name} to the people of {village.Name}");
            else Leave(a, from.Position, false, $"{from.Label} left {a.Name} behind");
        }

        private void Enshrine(Artifact a, Settlement village, string story)
        {
            var former = Release(a);
            a.Enshrine(village.Id, _sim.Clock.Tick, story);
            Announce(a, ArtifactChange.Enshrined, null, story, village.Center);
            _sim.Enchantments.OnParted(a, former);
            CheckReturned(a, village.Id, null);
        }

        private static string HiddenBy(Creature c) => "hidden by " + c.Id.Value;

        /// <summary>True if they once got rid of it on purpose, and so have no wish to go looking for it.</summary>
        internal bool HasHidden(Creature c, Artifact a) => a.HasHappened(HiddenBy(c));

        internal void Leave(Artifact a, GridPoint at, bool buried, string story, Creature? hiddenBy = null)
        {
            if (hiddenBy != null) a.Happened(HiddenBy(hiddenBy));
            var former = Release(a);
            a.LeaveAt(at, buried, _sim.Clock.Tick, story);
            Announce(a, buried ? ArtifactChange.Buried : ArtifactChange.Lost, null, story, at);
            _sim.Enchantments.OnParted(a, former);
        }

        internal void Break(Artifact a, GridPoint at, string story)
        {
            var former = Release(a);
            a.Break(at, _sim.Clock.Tick, story);
            Announce(a, ArtifactChange.Broken, null, story, at);
            _sim.Enchantments.OnParted(a, former);
        }

        /// <summary>Takes it from its bearer, if it has one, and returns them.</summary>
        private Creature? Release(Artifact a)
        {
            var holder = a.State == ArtifactState.Held ? _sim.FindCreature(a.HolderId) : null;
            if (holder != null && holder.Treasure == a) holder.Treasure = null;
            return holder;
        }

        private void CheckReturned(Artifact a, int village, Creature? bearer)
        {
            if (a.ClaimantId == 0 || village != a.ClaimantId) return;
            a.ClaimantId = 0;
            a.AddFame(12f);
            var home = _sim.Settlements.Get(village);
            if (home == null) return;
            string story = _sim.Phrases.Pick("came home", $"{a.Name} came home to {home.Name}", $"{a.Name} is back in {home.Name}, where it belongs", $"{home.Name} has {a.Name} back", $"The people of {home.Name} have {a.Name} again, and do not mean to lose it a second time");
            a.Record(_sim.Clock.Tick, story);
            Announce(a, ArtifactChange.Returned, bearer, story, home.Center);
        }

        /// <summary>A village has lost this to another, and will want it back.</summary>
        private void Claim(Artifact a, int victimVillage, int takerVillage, float weight)
        {
            if (victimVillage == 0 || takerVillage == victimVillage) return;
            if (a.ClaimantId == 0) a.ClaimantId = victimVillage;
            if (takerVillage != 0) _sim.Diplomacy.Ledger.Between(victimVillage, takerVillage).Wrong(victimVillage, "the loss of " + a.Name, weight, _sim.Clock.Tick);
        }

        private void Announce(Artifact a, ArtifactChange change, Creature? bearer, string story, GridPoint at, Creature? former = null)
            => _sim.Events.Publish(new ArtifactEvent(_sim.Clock.Tick, change, a, bearer, story, at, former));

        private IEnumerable<Creature> Family(Creature c)
        {
            var children = c.Children.Select(id => _sim.Creatures.Get(id)).Where(k => k != null && k.IsAlive).Select(k => k!).OrderBy(k => k.BirthTick);
            var partner = _sim.Creatures.Get(c.PartnerId);
            foreach (var k in children) if (k.IsAdult(_sim.Clock)) yield return k;
            if (partner != null && partner.IsAlive) yield return partner;
            foreach (var k in children) if (!k.IsAdult(_sim.Clock)) yield return k;
        }

        // ---------------- Making ----------------

        private static ArtifactKind WeaponOf(Creature c)
        {
            switch (c.Calling)
            {
                case Calling.Ranger: return ArtifactKind.Bow;
                case Calling.Rogue: return ArtifactKind.Dagger;
                case Calling.Wizard: case Calling.Cleric: case Calling.Druid: case Calling.Necromancer: return ArtifactKind.Staff;
                case Calling.Bard: return ArtifactKind.Harp;
            }
            switch (c.Species.Root.Id)
            {
                case "dwarf": return ArtifactKind.Hammer;
                case "orc": case "halforc": return ArtifactKind.Axe;
                case "goblin": return ArtifactKind.Spear;
                default: return ArtifactKind.Sword;
            }
        }

        /// <summary>A weapon that did a great deed is given a name, and is an ordinary weapon no longer.</summary>
        private void OnEpithet(EpithetEvent e)
        {
            var c = e.Creature;
            if (!c.IsAlive || !c.Species.IsSapient || e.Epithet == "the Oathbreaker") return;
            if (c.Treasure != null) { c.Treasure.AddFame(8f); c.Treasure.Record(e.Tick, $"its bearer, {c.FullName}, {Past(e.Reason)}"); return; }
            if (Registry.Whole >= Tuning.Most && !_rng.Chance(0.3f)) return;
            string? foe = e.Epithet switch { "the Dragonslayer" => "dragon", "the Trollbane" => "troll", "the Wolfslayer" => "wolf", "Bearsbane" => "bear", _ => null };
            // The first weapon to fell a troll is a wonder. The fifth is a weapon.
            string? label = foe == null ? null : char.ToUpperInvariant(foe[0]) + foe.Substring(1);
            int alike = label == null ? 0 : Registry.All.Count(a => a.Name.StartsWith(label, StringComparison.Ordinal));
            if (!_rng.Chance((foe is "wolf" or "bear" ? 0.4f : 1f) / (1 + alike * 2))) return;
            var kind = WeaponOf(c);
            string noun = kind.ToString().ToLowerInvariant();
            string name = foe != null && kind != ArtifactKind.Harp ? ArtifactNames.ForSlayer(foe, _rng, Registry.IsNameTaken) : ArtifactNames.ForWork(kind, _rng, Registry.IsNameTaken);
            string story = $"{c.FullName} {Past(e.Reason)}, and named their {noun} {name}";
            Make(name, kind, story, foe == "dragon" ? 3 : foe == "troll" || foe == null ? 2 : 1, c);
        }

        private static string Past(string reason) => reason.Replace("has slain", "slew").Replace("has devoured", "devoured");

        private static string A(string noun) => ("aeiou".IndexOf(noun[0]) >= 0 ? "an " : "a ") + noun;

        /// <summary>
        /// Someone has worked for a maker until they had earned a treasure that lends its bearer an ability. The maker may be unable to
        /// part with it.
        /// </summary>
        internal Artifact MakeToOrder(Creature maker, Creature patron, Ability ability, int quality, bool keeps, long since)
        {
            var kind = ability switch
            {
                Ability.Charisma => patron.Calling == Calling.Bard ? ArtifactKind.Harp : ArtifactKind.Crown,
                Ability.Constitution => ArtifactKind.Shield,
                Ability.Intelligence => ArtifactKind.Staff,
                Ability.Wisdom => ArtifactKind.Chalice,
                _ => WeaponOf(patron) is var own && own <= ArtifactKind.Bow ? own : ArtifactKind.Sword,
            };
            string name = ArtifactNames.ForWork(kind, _rng, Registry.IsNameTaken);
            string noun = name.EndsWith(kind.ToString()) ? "" : $", {A(kind.ToString().ToLowerInvariant())}";
            string thing = kind.ToString().ToLowerInvariant(), made = $"{name}{noun}{(noun == "" ? "" : ",")}";
            string story = keeps
                ? _sim.Phrases.Pick("kept", $"{maker.FullName} made {name}{noun} for {patron.FullName}, who had worked for them to pay for it, and then would not give it away",
                    $"{patron.FullName} had worked for {maker.FullName} until {made} was paid for. When it was finished, {maker.Name} could not part with it, and kept it")
                : _sim.Phrases.Pick("made to order", $"{maker.FullName} made {name}{noun} for {patron.FullName}, who had worked for them to pay for it",
                    $"{patron.FullName} had asked {maker.FullName} for {A(thing)}, and had worked for it. It is finished now, and is called {name}",
                    $"{patron.FullName} worked for {maker.FullName} until they had earned {name}{noun} that {maker.Name} had made for them",
                    $"{maker.FullName} gave {made} to {patron.FullName}, who had paid for it with many days of work",
                    $"After many days in the workshop of {maker.FullName}, {patron.FullName} went home with {name}{noun}, made for them alone");
            return Make(name, kind, story, quality, keeps ? maker : patron, ability);
        }

        private Artifact Make(string name, ArtifactKind kind, string story, int quality, Creature owner, Ability? lends = null)
        {
            var a = Registry.Create(name, kind, story, quality, _sim.Clock.Tick, _sim.Enchantments.Choose(quality), lends);
            a.GiveTo(owner.Id, _sim.Clock.Tick, $"first borne by {owner.FullName}");
            var spare = owner.Treasure;
            if (spare != null && owner.IsObsessedWith(spare)) spare = a;
            else owner.Treasure = a;
            Announce(a, ArtifactChange.Made, owner, story, owner.Position);
            if (spare != null) HandOn(spare, owner);
            return a;
        }

        /// <summary>Once in a long while the best hands in a large village make something people will remember.</summary>
        private void MaybeForge(Settlement s)
        {
            if (s.Population < SmallestWorkshop || Registry.Whole >= Tuning.Most) return;
            if (!_rng.Chance(Tuning.MasterworkChance * (_sim.Species.RootId(s.SpeciesId) == "dwarf" ? 2f : 1f))) return;
            var smith = Residents(s).Where(c => c.IsAdult(_sim.Clock)).OrderByDescending(c => c.Skills.Bonus(Skill.Building, c.Abilities)).FirstOrDefault();
            if (smith != null) Forge(smith, s);
        }

        internal void Forge(Creature smith, Settlement s)
        {
            var leader = _sim.Creatures.Get(s.LeaderId);
            var kind = (ArtifactKind)_rng.Next(Enum.GetValues(typeof(ArtifactKind)).Length);
            string name = ArtifactNames.ForWork(kind, _rng, Registry.IsNameTaken);
            int quality = 1 + (_rng.Chance(0.5f) ? 1 : 0) + (_rng.Chance(0.15f) ? 1 : 0);
            // The proud keep their masterpiece. Others offer it to whoever leads them.
            var owner = leader != null && leader != smith && leader.Treasure == null && smith.Personality.Altruism > 0.4f ? leader : smith;
            string noun = name.EndsWith(kind.ToString()) ? "" : $", {A(kind.ToString().ToLowerInvariant())} of rare beauty";
            string story = owner != smith
                ? _sim.Phrases.Pick("made for", $"{smith.FullName} of {s.Name} made {name}{noun}, and gave it to {owner.FullName}", $"{owner.FullName}, who leads {s.Name}, was given {name}{noun}, by {smith.FullName}, who had made it")
                : _sim.Phrases.Pick("made", $"{smith.FullName} of {s.Name} made {name}{noun}", $"{smith.FullName} of {s.Name} has finished {name}{noun}, and will not sell it", $"{smith.FullName} of {s.Name} made {name}{noun}, and kept it");
            Make(name, kind, story, quality, owner);
        }

        // ---------------- Death ----------------

        private void OnDied(CreatureDiedEvent e)
        {
            foreach (var a in Registry.HeldBy(e.Creature.Id)) PassFromTheDead(a, e.Creature, e.Killer);
        }

        private void PassFromTheDead(Artifact a, Creature dead, Creature? killer)
        {
            if (killer != null && a.Quality < 3 && dead.Species.IsSapient && _rng.Chance(0.05f))
            {
                Break(a, dead.Position, $"{a.Name} broke in the fight that killed {dead.Label}");
                return;
            }
            if (killer != null && killer.IsAlive && killer.Species.IsSapient)
            {
                bool hoard = !dead.Species.IsSapient;
                Give(a, killer, hoard ? ArtifactChange.Found : ArtifactChange.Looted,
                    hoard ? $"{killer.Label} took {a.Name} from the hoard of {dead.Label}" : _sim.Phrases.Pick("looted", $"{killer.Label} took {a.Name} from the body of {dead.Label}", $"{a.Name} belongs to {killer.Label} now, who killed {dead.Label} and took it",
                        $"{killer.Label} did not leave {a.Name} with {dead.Label}, whom they had just killed", $"{dead.Label} was still lying there when {killer.Label} picked up {a.Name} and kept it"));
                if (!hoard) { a.AddFame(6f); Claim(a, dead.SettlementId, killer.SettlementId, 20f); }
                return;
            }
            if (killer != null && killer.IsAlive && killer.Species.Is("dragon"))
            {
                a.AddFame(10f);
                Give(a, killer, ArtifactChange.Looted, $"the dragon {killer.Name} carried off {a.Name}, which had been {dead.Label}'s");
                if (a.ClaimantId == 0) a.ClaimantId = dead.SettlementId;
                return;
            }

            var village = _sim.Settlements.Get(dead.SettlementId);
            if (!dead.Species.IsSapient || village == null || dead.Position.StepsTo(village.Center) > 14)
            {
                Leave(a, dead.Position, false, _sim.Phrases.Pick("lost", $"{a.Name} was lost in the wilds when {dead.Label} died", $"{dead.Label} died out in the wilds with {a.Name}, and nobody has found it", $"Nobody knows where {a.Name} is. It was with {dead.Label}, who died out in the wilds"));
                return;
            }

            var heirs = Family(dead).ToList();
            if (heirs.Count > 0 && !_rng.Chance(0.1f))
            {
                var heir = heirs.FirstOrDefault(h => h.Treasure == null) ?? heirs[0];
                Give(a, heir, ArtifactChange.Inherited, _sim.Phrases.Pick("inherited", $"{heir.Label} inherited {a.Name} from {dead.Label}", $"{dead.Label} left {a.Name} to {heir.Label}, their {Kinship.WordFor(heir, dead)}", $"{a.Name} belongs to {heir.Label} now, the {Kinship.WordFor(heir, dead)} of {dead.Label}",
                    $"{heir.Label} carries {a.Name} now, which had been {dead.Label}'s"));
                Begrudge(a, heir, heirs, dead);
            }
            else if (_rng.Chance(0.5f)) Enshrine(a, village, $"{dead.Label} left {a.Name} to the people of {village.Name}");
            else
            {
                Leave(a, dead.Position, true, _sim.Phrases.Pick("buried with", $"{dead.Label} was buried with {a.Name} near {village.Name}", $"The people of {village.Name} laid {a.Name} in the grave of {dead.Label}", $"{a.Name} lies in a grave near {village.Name} now, next to {dead.Label}"));
                a.LiesInGrave = true;
            }
        }

        /// <summary>Brothers and sisters who were passed over do not always take it well.</summary>
        private void Begrudge(Artifact a, Creature heir, List<Creature> heirs, Creature dead)
        {
            foreach (var rival in heirs)
            {
                if (rival == heir || rival.Id == dead.PartnerId || !rival.IsAdult(_sim.Clock) || rival.Personality.Altruism > 0.45f) continue;
                rival.Relationships.Adjust(heir.Id, -60f, _sim.Clock.Tick);
                _sim.Chronicle.Note(_sim.Clock.Tick, $"{rival.Label} believes {a.Name} should have been theirs, and will not forgive {heir.Label}.", 2, rival.Position);
                return;
            }
        }

        private void OnAbandoned(SettlementAbandonedEvent e)
        {
            foreach (var a in Registry.KeptBy(e.Settlement.Id)) Leave(a, e.Settlement.Center, false, $"{a.Name} was left behind in the ruins of {e.Settlement.Name}");
            foreach (var a in Registry.All) if (a.ClaimantId == e.Settlement.Id) a.ClaimantId = 0;
        }

        // ---------------- War and politics ----------------

        /// <summary>In time of war the village's treasure is put in the best hands.</summary>
        private void ArmChampion(Settlement s)
        {
            var weapon = Registry.KeptBy(s.Id).Where(a => a.IsWeapon || a.Guard > 0).OrderByDescending(Worth).FirstOrDefault();
            if (weapon == null) return;
            var champion = _sim.Diplomacy.FightersOf(s.Id).Where(c => c.IsAlive && c.Treasure == null).OrderByDescending(c => c.CombatPower).FirstOrDefault();
            if (champion != null) Give(weapon, champion, ArtifactChange.Given, $"{s.Name} put {weapon.Name} in the hands of {champion.Label} for the war");
        }

        private void OnBattle(BattleEvent e)
        {
            foreach (var id in e.Band.Members)
                _sim.Creatures.Get(id)?.Treasure?.AddFame(e.AttackersWon ? 4f : 1f);
            var captain = _sim.Creatures.Get(e.Band.CaptainId);
            if (!e.AttackersWon || captain == null) return;

            // Plunder: whatever the village kept, and now and then the treasure its leader failed to hide.
            foreach (var a in Registry.KeptBy(e.Defender.Id)) Plunder(a, captain, e.Attacker, e.Defender);
            var prize = _sim.Creatures.Get(e.Defender.LeaderId)?.Treasure;
            if (prize != null && _rng.Chance(prize.ClaimantId == e.Attacker.Id ? 0.7f : 0.25f)) Plunder(prize, captain, e.Attacker, e.Defender);
        }

        private void Plunder(Artifact a, Creature captain, Settlement attacker, Settlement defender)
        {
            Give(a, captain, ArtifactChange.Looted, $"{captain.Label} of {attacker.Name} carried {a.Name} out of {defender.Name}");
            a.AddFame(8f);
            Claim(a, a.ClaimantId == 0 && VillageOf(a) == attacker.Id ? defender.Id : 0, attacker.Id, 20f);
        }

        /// <summary>The defeated give back what they once took.</summary>
        private void OnPeace(PeaceEvent e)
        {
            if (e.Winner == null) return;
            var loser = e.Winner == e.Attacker ? e.Defender : e.Attacker;
            foreach (var a in Registry.All.Where(a => a.ClaimantId == e.Winner.Id && VillageOf(a) == loser.Id).ToList())
            {
                var leader = _sim.Creatures.Get(e.Winner.LeaderId);
                string story = $"{loser.Name} gave up {a.Name} to {e.Winner.Name} as the price of peace";
                if (leader != null && leader.Treasure == null) Give(a, leader, ArtifactChange.Given, story);
                else Enshrine(a, e.Winner, story);
            }
        }

        /// <summary>A treasure freely given is the best seal on an alliance.</summary>
        private void OnPact(PactEvent e)
        {
            if (e.Change != PactChange.Allied || !_rng.Chance(0.5f)) return;
            var gift = Registry.KeptBy(e.Actor.Id).FirstOrDefault();
            var friend = _sim.Creatures.Get(e.Other.LeaderId);
            if (gift == null || friend == null || friend.Treasure != null) return;
            Give(gift, friend, ArtifactChange.Given, $"{e.Actor.Name} gave {gift.Name} to {friend.Label} of {e.Other.Name} to seal their alliance");
            _sim.Diplomacy.Ledger.Between(e.Actor.Id, e.Other.Id).AdjustTrust(20f);
        }

        private void OnLeader(LeaderChangedEvent e)
        {
            var regalia = Registry.KeptBy(e.Settlement.Id).OrderByDescending(a => a.Kind == ArtifactKind.Crown).ThenByDescending(Worth).FirstOrDefault();
            if (regalia != null && e.Leader.Treasure == null)
                Give(regalia, e.Leader, ArtifactChange.Given, $"{e.Settlement.Name} gave {regalia.Name} to its new leader, {e.Leader.Label}");
        }

        /// <summary>Every year that a stolen treasure stays in foreign hands, the anger is renewed.</summary>
        private void PressClaims()
        {
            foreach (var a in Registry.All)
            {
                int holder = VillageOf(a);
                if (a.ClaimantId == 0 || holder == 0 || holder == a.ClaimantId) continue;
                if (_sim.Settlements.Get(a.ClaimantId) == null || _sim.Diplomacy.Ledger.Find(a.ClaimantId, holder) == null) continue;
                _sim.Diplomacy.Ledger.Between(a.ClaimantId, holder).Wrong(a.ClaimantId, "the loss of " + a.Name, 12f + a.Fame * 0.15f, _sim.Clock.Tick);
            }
        }

        // ---------------- Finding and stealing ----------------

        internal override void DailyUpdate()
        {
            foreach (var s in _sim.Settlements.All.ToList()) MaybeForge(s);
            foreach (var a in Registry.All.ToList())
            {
                if (a.State == ArtifactState.Lost || a.State == ArtifactState.Buried || IsHoarded(a)) MaybeInspireQuest(a);
                else
                {
                    if (a.State == ArtifactState.Held) MaybeSteal(a);
                    MaybePlanHeist(a);
                }
            }
        }

        private bool IsHoarded(Artifact a) => a.State == ArtifactState.Held && _sim.Creatures.Get(a.HolderId)?.Species.IsSapient == false;

        /// <summary>Called every hour: people who pass a lost thing may pick it up.</summary>
        internal override void HourlyUpdate()
        {
            foreach (var a in Registry.All)
            {
                if (a.State != ArtifactState.Lost && a.State != ArtifactState.Buried) continue;
                foreach (var c in _sim.Creatures.Near(a.RestingPlace, 1))
                {
                    if (!c.IsAlive || !c.Species.IsSapient || c.IsSleeping || !c.IsAdult(_sim.Clock)) continue;
                    bool seeking = c.QuestArtifactId == a.Id;
                    if (!seeking && c.Treasure != null) continue;
                    if (a.State == ArtifactState.Buried ? !seeking : !seeking && !_rng.Chance(0.3f)) continue;
                    PickUp(a, c, seeking);
                    break;
                }
            }
        }

        private void PickUp(Artifact a, Creature c, bool seeking)
        {
            bool hidden = a.State == ArtifactState.Buried;
            string story = a.IsForgotten ? _sim.Phrases.Pick("found forgotten", $"{c.Label} found {a.Name}, which nobody had seen since before the first year", $"{a.Name} is not just a story. {c.Label} has found it",
                    $"{c.Label} dug up {a.Name}, which had been lying there since before the first year", $"People had only ever sung about {a.Name}. {c.Label} came home with it")
                : hidden ? a.LiesInGrave ? _sim.Phrases.Pick("grave robbed", $"{c.Label} opened a grave and took {a.Name} from it", $"{c.Label} went to a grave at night with a spade, and came back with {a.Name}")
                    : _sim.Phrases.Pick("found hidden", $"{c.Label} brought {a.Name} back into the light from where it had been hidden", $"Somebody had hidden {a.Name} well, but not well enough. {c.Label} has it now", $"{c.Label} found the place where {a.Name} had been hidden, and took it")
                : seeking ? _sim.Phrases.Pick("found sought", $"{c.Label} found {a.Name} after a long search", $"{c.Label} had gone out to look for {a.Name}, and came back with it", $"{c.Label} did not give up until they had found {a.Name}")
                : _sim.Phrases.Pick("found by chance", $"{c.Label} stumbled upon {a.Name}, long thought lost", $"{c.Label} saw something shine in the grass. It was {a.Name}, which had been lost for a long time", $"{c.Label} was not looking for {a.Name}, and found it all the same");
            c.QuestArtifactId = 0;
            if (seeking) { a.AddFame(10f); c.Renown += 5f; }
            Give(a, c, ArtifactChange.Found, story);
        }

        /// <summary>Somebody has come to the right place, and digs.</summary>
        internal void Unearth(Artifact a, Creature c)
        {
            if (a.State == ArtifactState.Lost || a.State == ArtifactState.Buried) PickUp(a, c, seeking: true);
        }

        /// <summary>Treasures from before the first year lie where nobody has been for a long time. All that is left of them is a name.</summary>
        internal void HideForgotten(int count)
        {
            for (int i = 0; IsOn && i < count; i++)
            {
                var place = Enumerable.Range(0, 8).Select(_ => _sim.World.Map.RandomWalkable(_rng, t => t.IsCave || t.Terrain == Terrain.Swamp || t.Terrain == Terrain.Hills || t.Terrain == Terrain.Forest))
                    .OfType<Tile>().OrderByDescending(t => t.IsCave).FirstOrDefault();
                if (place == null) return;
                var kind = (ArtifactKind)_rng.Next(Enum.GetValues(typeof(ArtifactKind)).Length);
                int quality = _rng.Range(2, 3);
                string name = ArtifactNames.ForWork(kind, _rng, Registry.IsNameTaken);
                var a = Registry.Create(name, kind, $"made before the first year, by hands that nobody remembers", quality, _sim.Clock.Tick, _sim.Enchantments.Choose(quality), (Ability)_rng.Next(AbilityScores.Count));
                a.LeaveAt(place.Position, true, _sim.Clock.Tick, "lost before the first year");
                a.IsForgotten = true;
            }
        }

        /// <summary>A famous thing lies somewhere out there, and someone bold and curious cannot stop thinking about it.</summary>
        private void MaybeInspireQuest(Artifact a)
        {
            if (a.IsForgotten || !_rng.Chance((0.01f + a.Fame * 0.0004f) * Tuning.Questing) || _sim.Creatures.All.Any(c => c.QuestArtifactId == a.Id)) return;
            var at = PositionOf(a);
            var guardian = IsHoarded(a) ? _sim.Creatures.Get(a.HolderId) : null;
            if (guardian != null && _sim.Dragons.Of(guardian) != null) return; // that takes another kind of person
            int region = _sim.World.Map.RegionOf(at);
            var hero = _sim.Creatures.All.Where(c => c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock) && c.WarbandId == 0 && c.CaravanId == 0
                    && c.QuestArtifactId == 0 && c.Pregnancy == null && c.HealthFraction > 0.8f && c.SettlementId != 0
                    && c.Personality.Bravery + c.Personality.Curiosity > 1.1f && c.Position.StepsTo(at) <= 60
                    && (guardian == null ? _sim.World.Map.RegionOf(c.Position) == region : c.Level >= 4)
                    // Only the unscrupulous rob graves.
                    && (!a.LiesInGrave || c.Personality.Altruism < 0.4f))
                .OrderByDescending(c => c.Personality.Bravery + c.Personality.Curiosity + c.Level * 0.1f + (c.SettlementId == a.ClaimantId ? 0.5f : 0f)
                    - c.Position.StepsTo(at) * 0.01f - (c.Treasure != null ? 0.5f : 0f)).FirstOrDefault();
            if (hero == null) return;
            hero.QuestArtifactId = a.Id;
            hero.QuestUntil = _sim.Clock.Tick + 12 * _sim.Clock.TicksPerDay;
            _sim.Events.Publish(new QuestBegunEvent(_sim.Clock.Tick, hero, a, guardian));
        }

        private void MaybeSteal(Artifact a)
        {
            if (!_rng.Chance((0.006f + a.Fame * 0.0001f) * Tuning.Temptation)) return;
            var owner = _sim.Creatures.Get(a.HolderId);
            if (owner == null || !owner.Species.IsSapient) return;
            var thief = _sim.Creatures.Near(owner.Position, 10, owner).Where(c => c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock) && !c.IsSleeping
                    && c.Treasure == null && c.Personality.Altruism < (c.Calling == Calling.Rogue ? 0.45f : 0.3f) && !Disposition.IsKin(c, owner))
                .OrderBy(c => c.Personality.Altruism).FirstOrDefault();
            if (thief != null) TrySteal(a, thief, owner);
        }

        /// <summary>
        /// A thief in another village hears of a famous thing and sets out to take it. If it was stolen from their own
        /// people in the first place, they do not think of it as stealing.
        /// </summary>
        private void MaybePlanHeist(Artifact a)
        {
            int village = VillageOf(a);
            bool claimed = a.ClaimantId != 0 && a.ClaimantId != village;
            if (village == 0 || !_rng.Chance(((claimed ? 0.008f : 0.002f) + a.Fame * 0.0001f) * Tuning.Temptation)) return;
            if (_sim.Creatures.All.Any(c => c.QuestArtifactId == a.Id)) return;
            var at = PositionOf(a);
            int region = _sim.World.Map.RegionOf(at);
            var thief = _sim.Creatures.All.Where(c => c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock) && c.Pregnancy == null
                    && c.WarbandId == 0 && c.CaravanId == 0 && c.QuestArtifactId == 0 && c.HealthFraction > 0.8f && c.SettlementId != 0 && c.SettlementId != village && _sim.Clock.Tick >= c.NextHeistTick
                    && c.Position.StepsTo(at) <= 45 && _sim.World.Map.RegionOf(c.Position) == region
                    && (claimed && c.SettlementId == a.ClaimantId ? c.Personality.Bravery > 0.5f : c.Treasure == null && c.Personality.Altruism < 0.35f && c.Personality.Bravery > 0.4f)
                    && _sim.Diplomacy.Ledger.PactBetween(c.SettlementId, village) != Pact.Alliance)
                .OrderByDescending(c => (c.SettlementId == a.ClaimantId ? 5f : 0f) + c.Skills.Bonus(Skill.Stealth, c.Abilities) + (c.Calling == Calling.Rogue ? 3f : 0f)).FirstOrDefault();
            if (thief == null) return;
            thief.QuestArtifactId = a.Id;
            thief.QuestIsHeist = true;
            thief.QuestUntil = _sim.Clock.Tick + 10 * _sim.Clock.TicksPerDay;
            _sim.Events.Publish(new HeistPlannedEvent(_sim.Clock.Tick, thief, a, _sim.Settlements.Get(village)!, claimed && thief.SettlementId == a.ClaimantId));
        }

        /// <summary>The thief has reached what they came for. One try, one way or the other.</summary>
        internal void AttemptHeist(Creature thief, Artifact a)
        {
            thief.QuestArtifactId = 0;
            thief.QuestIsHeist = false;
            thief.NextHeistTick = _sim.Clock.Tick + 3 * _sim.Clock.TicksPerYear;
            var owner = _sim.Creatures.Get(a.HolderId);
            if (owner != null) { if (!_sim.Enchantments.Outwits(a, thief, owner)) TrySteal(a, thief, owner); return; }
            var village = _sim.Settlements.Get(a.KeeperId);
            if (village == null) return;
            if (Checks.Opposed(_rng, thief.Skills.Bonus(Skill.Stealth, thief.Abilities), _sim.Clock.Daylight > 0.3f ? 5 : 1))
            {
                bool returning = thief.SettlementId == a.ClaimantId;
                a.AddFame(5f);
                Give(a, thief, ArtifactChange.Stolen, $"{thief.Label} {(returning ? "took back" : "stole")} {a.Name} from the people of {village.Name}");
                if (!returning) Claim(a, village.Id, thief.SettlementId, 20f);
            }
            else
            {
                _sim.Chronicle.Note(_sim.Clock.Tick, $"{thief.Label} was caught trying to steal {a.Name} from {village.Name}.", 2, village.Center);
                _sim.Diplomacy.OnTheft(village.Id, thief);
            }
        }

        internal void TrySteal(Artifact a, Creature thief, Creature owner)
        {
            long now = _sim.Clock.Tick;
            bool sameVillage = thief.SettlementId == owner.SettlementId, returning = a.ClaimantId != 0 && a.ClaimantId == thief.SettlementId;
            int wits = owner.IsSleeping ? -4 : owner.Abilities.Modifier(Ability.Wisdom) + owner.ProficiencyBonus;
            if (owner.IsObsessedWith(a)) wits += 4; // they never take their eyes off it
            if (!Checks.Opposed(_rng, thief.Skills.Bonus(Skill.Stealth, thief.Abilities), wits))
            {
                owner.Relationships.Adjust(thief.Id, -60f, now);
                _sim.Chronicle.Note(now, _sim.Phrases.Pick("caught", $"{owner.Label} caught {thief.Label} trying to steal {a.Name}.", $"{thief.Label} had {a.Name} in their hands already when {owner.Label} came in. They had to run without it.",
                    $"{owner.Label} noticed in time that {thief.Label} had come for {a.Name}, and still has it.", $"{thief.Label} tried to steal {a.Name} from {owner.Label}, and was caught at the door."), 2, owner.Position);
                if (!sameVillage) _sim.Diplomacy.OnTheft(owner.SettlementId, thief);
                return;
            }
            if (returning) owner.Relationships.Adjust(thief.Id, -90f, now);
            else owner.Relationships.Adjust(thief.Id, -90f, now, hurt: Hurt.Treasure, about: new EntityId(a.Id));
            a.AddFame(5f);
            Give(a, thief, ArtifactChange.Stolen, returning
                ? _sim.Phrases.Pick("took back", $"{thief.Label} took back {a.Name} from {owner.Label}", $"{thief.Label} crept into the house of {owner.Label} and left with {a.Name}, which had belonged to their own village before")
                : _sim.Phrases.Pick("stole", $"{thief.Label} stole {a.Name} from {owner.Label}", $"{owner.Label} looked for {a.Name} in the morning, and it was gone. {thief.Label} has it now", $"{thief.Label} waited until nobody was looking, and took {a.Name} from {owner.Label}",
                    $"{a.Name} was in the house of {owner.Label} in the evening, and in the hands of {thief.Label} by morning"));
            if (!sameVillage && !returning) Claim(a, owner.SettlementId, thief.SettlementId, 18f);
        }

        internal IEnumerable<Creature> Residents(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.Species.IsSapient);
    }
}
