using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// What magical artifacts do to people. The magic is hidden at first, and shows only through what happens to the bearer.
    /// Gifts last as long as the artifact is held, and are paid for when it is lost. Some artifacts take hold of the mind
    /// instead, and do not let go of it easily.
    /// </summary>
    public sealed partial class EnchantmentSystem : WorldSystem
    {
        /// <summary>Chances and amounts are per day. A year has 28 days unless the settings say otherwise.</summary>
        private const float BorrowedDays = 0.75f, Splendour = 0.3f, LettingGo = 0.006f;
        private const float Uneasy = 0.35f, Troubled = 0.7f;

        private EnchantmentTuning Tuning => _sim.Config.Tuning.Enchantments;
        private readonly Rng _rng;

        internal EnchantmentSystem(Simulation sim, Rng rng) : base(sim, WorldSystems.Enchantments)
        {
            _rng = rng;
            Listen<CreatureDiedEvent>(OnDied);
        }

        private long Now => _sim.Clock.Tick;

        /// <summary>About half of all named things are magical, the finest most often. No two are alike until every kind has been seen.</summary>
        internal Enchantment Choose(int quality)
        {
            if (!IsOn || !_rng.Chance(Tuning.Chance + Tuning.ChancePerQuality * quality)) return Enchantment.None;
            var kinds = Enum.GetValues(typeof(Enchantment)).Cast<Enchantment>().Where(e => e != Enchantment.None).ToList();
            int Known(Enchantment e) => _sim.Artifacts.Registry.All.Count(a => a.Magic == e);
            int fewest = kinds.Min(Known);
            return _rng.Pick(kinds.Where(e => Known(e) == fewest).ToList());
        }

        internal override void DailyUpdate()
        {
            foreach (var a in _sim.Artifacts.Registry.All.ToList())
            {
                if (a.Magic == Enchantment.None || a.State != ArtifactState.Held) continue;
                var c = _sim.Creatures.Get(a.HolderId);
                if (c == null || !c.IsAlive || !c.Species.IsSapient || !c.IsAdult(_sim.Clock)) continue;
                Work(a, c);
                if (a.HolderId == c.Id && c.IsAlive) MaybeMoment(a, c);
                if (a.IsMagicKnown && a.Magic.IsCurse() && a.HolderId == c.Id) MaybeCastOut(a, c);
            }
            foreach (var c in _sim.Creatures.All.Where(c => c.ObsessionId != 0 && c.IsAlive).ToList()) Pine(c);
        }

        private void Work(Artifact a, Creature c)
        {
            switch (a.Magic)
            {
                case Enchantment.LongLife: Prolong(a, c); break;
                case Enchantment.Love: Enamour(a, c); break;
                case Enchantment.Glory: Exalt(a, c); break;
                case Enchantment.Inspiration: Inspire(a, c); break;
                case Enchantment.Shifting: if (_rng.Chance(0.016f)) Shift(a, c); break;
                case Enchantment.Blight: Sicken(a, c); break;
                case Enchantment.Power: case Enchantment.Confusion: case Enchantment.Greed: Madden(a, c); break;
            }
        }

        /// <summary>From now on people know what it does, because of something that everyone saw.</summary>
        private static void Discover(Artifact a)
        {
            if (!a.IsMagicKnown) a.AddFame(12f);
            a.IsMagicKnown = true;
        }

        private void Reveal(Artifact a, Creature? bearer, string story)
        {
            if (a.IsMagicKnown) return;
            Discover(a);
            a.Record(Now, story);
            _sim.Events.Publish(new MagicRevealedEvent(Now, a, bearer, story, _sim.Artifacts.PositionOf(a)));
        }

        // ---------------- Gifts ----------------

        private void Prolong(Artifact a, Creature c)
        {
            long gift = (long)(BorrowedDays * _sim.Clock.TicksPerDay);
            c.LifespanTicks += gift;
            a.Lent += gift;
            // People notice once someone should have been dead for a while.
            long natural = c.LifespanTicks - (long)a.Lent;
            if (Now - c.BirthTick > natural + _sim.Clock.TicksPerYear)
                Reveal(a, c, $"people noticed that {c.Label} was {(int)c.AgeYears(_sim.Clock)} and did not grow any older, and that {c.Name} never let go of {a.Name}");
        }

        private void Enamour(Artifact a, Creature c)
        {
            if (!a.BelovedId.IsNone || !_rng.Chance(0.12f)) return;
            var partner = _sim.Creatures.Get(c.PartnerId);
            if (partner != null)
            {
                // A marriage that has gone cold is as good a place to start as any.
                float warmth = partner.Relationships.Opinion(c.Id);
                if (!partner.IsAlive || warmth > 55f) return;
                partner.Relationships.Adjust(c.Id, 200f, Now, 0.5f);
                a.BelovedId = partner.Id;
                Tell(a, c, $"{partner.Label} looked up and saw {c.Label}, their partner, with {a.Name}, and fell in love with them all over again", 2);
                return;
            }
            if (!c.PartnerId.IsNone) return;
            var beloved = _sim.Creatures.Near(c.Position, 14, c).Where(o => o.IsAlive && o.Species.IsSapient && o.IsAdult(_sim.Clock) && o.PartnerId.IsNone && o.Sex != c.Sex
                    && o.Sex != Sex.None && c.Sex != Sex.None && !Disposition.IsCloseBlood(o, c) && _sim.Species.CanInterbreed(o.Species, c.Species))
                .OrderByDescending(o => o.Personality.Compatibility(c.Personality)).ThenBy(o => o.Id).FirstOrDefault();
            if (beloved == null) return;
            c.Relationships.Adjust(beloved.Id, 80f, Now, 0.5f);
            beloved.Relationships.Adjust(c.Id, 200f, Now, 0.5f);
            _sim.Reproduction.BondIfFree(c, beloved);
            if (c.PartnerId != beloved.Id) return;
            a.BelovedId = beloved.Id;
            a.Record(Now, $"{beloved.Label} fell in love with its bearer, {c.Label}, at first sight");
            _sim.Chronicle.Note(Now, $"{beloved.Label} saw {c.Label} holding {a.Name}, and fell in love at first sight.", 2, c.Position);
        }

        private void Exalt(Artifact a, Creature c)
        {
            c.Renown += Splendour;
            a.Lent += Splendour;
            a.AddFame(0.05f);
            var village = _sim.Settlements.Get(c.SettlementId);
            if (a.Lent > 6f && village != null && village.LeaderId == c.Id)
                Reveal(a, c, $"people noticed that nobody in {village.Name} could look away from {c.Label} while they held {a.Name}, or say no to them");
        }

        private void Inspire(Artifact a, Creature c)
        {
            foreach (var skill in new[] { Skill.Building, Skill.Persuasion, Skill.Arcana }) c.Skills.Practice(skill, 2f, c.Abilities);
            var village = _sim.Settlements.Get(c.SettlementId);
            if (village == null || !_rng.Chance(0.018f)) return;
            if (_rng.Chance(0.3f)) _sim.Artifacts.Forge(c, village);
            else
            {
                var tale = _sim.Tales.Sing(village, c);
                if (tale == null) return;
                c.Renown += 3f;
                _sim.Chronicle.Note(Now, $"{c.Label} of {village.Name} dreamed beside {a.Name}, and woke with a song about how {tale.Told}. It is sung in {tale.KnownBy.Count} {(tale.KnownBy.Count == 1 ? "village" : "villages")}.", 3, c.Position);
            }
            a.Lent += 1f;
            Reveal(a, c, $"{c.Label} swore that every idea they ever had came from {a.Name}");
        }

        /// <summary>True if the killer took it from the body, so that it had no part in the death.</summary>
        private bool WasJustTakenFrom(Creature dead, Artifact a)
            => a.BearerIds.Count > 1 && a.BearerIds[a.BearerIds.Count - 2] == dead.Id && a.History[a.History.Count - 1].Tick == Now;

        private void OnDied(CreatureDiedEvent e)
        {
            if (e.Cause == "a wasting sickness") AfterWasting(e.Creature);
            var a = e.Killer?.Treasure;
            if (a == null || a.Magic != Enchantment.Battle || e.Killer!.IsAlive == false) return;
            if (WasJustTakenFrom(e.Creature, a)) return;
            AfterKill(a, e.Killer, e.Creature);
            if (++a.Toll == 3) Reveal(a, e.Killer, $"{e.Killer.Label} told everyone that {a.Name} moved before they did, and never missed");
        }

        // ---------------- Tricks and curses ----------------

        private void Shift(Artifact a, Creature c)
        {
            var before = a.Kind;
            var kinds = Enum.GetValues(typeof(ArtifactKind)).Cast<ArtifactKind>().Where(k => k != before).ToList();
            var now = _rng.Pick(kinds);
            // It has a mind of its own, and sometimes a kind one.
            bool atWar = _sim.Diplomacy.Ledger.WarsOf(c.SettlementId).Any(), needed = atWar && !a.IsWeapon && _rng.Chance(0.6f);
            if (needed) now = _rng.Pick(kinds.Where(k => k <= ArtifactKind.Staff).ToList());
            else if (a.HasChanged && _rng.Chance(0.25f)) now = a.FirstKind;
            string story = $"{c.Label} woke to find that {a.Name} was no longer {Noun(before)} but {Noun(now)}";
            if (needed) story += ", as if it knew that there was a war";
            else if (now == a.FirstKind) story += ", as it had been when it was made";
            // Whoever lost it no longer knows it when they see it.
            var claimant = a.ClaimantId == 0 || a.ClaimantId == c.SettlementId ? null : _sim.Settlements.Get(a.ClaimantId);
            if (claimant != null && _rng.Chance(0.4f))
            {
                a.ClaimantId = 0;
                story += $", and nobody in {claimant.Name} believed that it had ever been theirs";
            }
            else if (_rng.Chance(0.5f))
            {
                var blamed = Neighbours(c, 8).Where(o => !Disposition.IsKin(o, c)).OrderBy(o => c.Relationships.Opinion(o.Id)).ThenBy(o => o.Id).FirstOrDefault();
                if (blamed != null)
                {
                    c.Relationships.Adjust(blamed.Id, -45f, Now);
                    blamed.Relationships.Adjust(c.Id, -25f, Now);
                    story += $", and accused {blamed.Label} of swapping it";
                }
            }
            a.Reshape(now, Now, story);
            Discover(a);
            _sim.Chronicle.Note(Now, story + ".", 3, c.Position);
        }

        private static string Noun(ArtifactKind k) { string s = k.ToString().ToLowerInvariant(); return ("aeiou".IndexOf(s[0]) >= 0 ? "an " : "a ") + s; }

        private void Sicken(Artifact a, Creature c)
        {
            Afflict(a, c, 0.06f);
            foreach (var o in Neighbours(c, 2)) Afflict(a, o, 0.015f);
            if (a.Toll >= 4) Reveal(a, c, $"people noticed that whoever came near {a.Name} fell ill, {c.Label} first of all");
        }

        private void Afflict(Artifact a, Creature c, float chance)
        {
            if (c.IsUndead || c.Status.Has(StatusKind.Wasting) || !_rng.Chance(chance)) return;
            c.Status.Apply(StatusKind.Wasting, Now + 3 * _sim.Clock.TicksPerDay);
            a.Toll++;
        }

        /// <summary>Someone with sense tries to be rid of a cursed thing. Not all of them are kind about how.</summary>
        private void MaybeCastOut(Artifact a, Creature c)
        {
            var village = _sim.Settlements.Get(c.SettlementId);
            var leader = village == null ? null : _sim.Creatures.Get(village.LeaderId);
            if (village == null || leader == null || !leader.IsAlive || leader == c && c.IsObsessedWith(a)) return;
            if (!_rng.Chance(0.012f * (1f + 0.3f * Math.Max(0, leader.Abilities.Modifier(Ability.Wisdom))))) return;

            var at = c.Position;
            string harm = "for what it had done to " + (leader == c ? "them" : c.Label);
            var enemy = _sim.Diplomacy.Ledger.Relations.Where(r => (r.A == village.Id || r.B == village.Id) && r.Grudge(village.Id) > 10f)
                .OrderByDescending(r => r.Grudge(village.Id)).Select(r => _sim.Settlements.Get(r.Other(village.Id))).FirstOrDefault(v => v != null);
            var victim = enemy == null ? null : _sim.Creatures.Get(enemy.LeaderId);
            if (victim != null && victim.IsAlive && victim.Treasure == null && leader.Personality.Altruism < 0.5f)
                _sim.Artifacts.Give(a, victim, ArtifactChange.Given, $"{leader.Label} of {village.Name} sent {a.Name} to {victim.Label} of {enemy!.Name} as a gift, and did not say what it did");
            else if (_rng.Chance(0.5f)) _sim.Artifacts.Break(a, at, $"{leader.Label} had {a.Name} thrown into the fire before all of {village.Name}, {harm}");
            else _sim.Artifacts.Leave(a, at, true, $"{leader.Label} had {a.Name} buried where nobody would look, {harm}", leader);
            if (leader != c && c.Obsession > Uneasy) c.Relationships.Adjust(leader.Id, -100f, Now);
        }

        // ---------------- Madness ----------------

        private void Madden(Artifact a, Creature c)
        {
            if (c.ObsessionId != a.Id) { c.ObsessionId = a.Id; c.Obsession = 0f; }
            float before = c.Obsession;
            c.Obsession = Math.Min(1f, before + Tuning.Madness * MathUtil.Clamp(1f - 0.15f * c.Abilities.Modifier(Ability.Wisdom), 0.4f, 1.6f));
            bool lapsed = c.MaddenedById == a.Id; // they have been through all this before
            if (!lapsed && before < Uneasy && c.Obsession >= Uneasy) Rave(a, c, 1, a.Magic switch
            {
                Enchantment.Power => Fresh("uneasy",
                    $"{c.Label} has begun to give orders to people who never asked for any, with {a.Name} always close at hand",
                    $"{c.Label} has begun to think that they are better than everyone else, and always sits a little higher than the others, with {a.Name} across their knees",
                    $"{c.Label} thinks that {a.Name} has made them too important to be called {c.Name}, and wants a title"),
                Enchantment.Greed => Fresh("uneasy",
                    $"{c.Label} no longer lets anyone see {a.Name}, and sleeps with it under them",
                    $"{c.Label} gets up three times a night to make sure that {a.Name} is still there",
                    $"{c.Label} tells everyone that {a.Name} is worth nothing, and that there is no reason to ask about it again"),
                _ => Fresh("uneasy",
                    $"{c.Label} was heard talking to {a.Name}, and waiting for it to answer",
                    $"{c.Label} said good morning to {a.Name} before anyone else, and held the door open for it",
                    $"{c.Label} asked the neighbours to keep their voices down, because {a.Name} was trying to sleep"),
            });
            if (!lapsed && before < Troubled && c.Obsession >= Troubled) Rave(a, c, 1, a.Magic switch
            {
                Enchantment.Power => Fresh("troubled",
                    $"{c.Label} says that {a.Name} has promised them a throne",
                    $"{c.Label} practises being bowed to, with only {a.Name} for company",
                    $"{c.Label} has drawn a map of the world as {a.Name} described it, on which every village is named after {c.Name}"),
                Enchantment.Greed => Fresh("troubled",
                    $"{c.Label} counts the neighbours every night, sure that one of them is after {a.Name}",
                    $"{c.Label} has nailed the shutters closed, because they are afraid that someone will steal {a.Name}",
                    $"{c.Label} buries {a.Name} every evening, and digs it up again every morning"),
                _ => Fresh("troubled",
                    $"{c.Label} no longer knows their own family by name, but knows every mark on {a.Name}",
                    $"{c.Label} was found at the edge of the fields, explaining the harvest to {a.Name}",
                    $"{c.Label} remembers things that happened before they were born, and says that {a.Name} was there"),
            });
            if (a.Magic == Enchantment.Greed && c.Obsession >= Troubled)
                foreach (var o in Neighbours(c, 4)) c.Relationships.Adjust(o.Id, -2.5f, Now);
            if (c.Obsession < 1f) return;
            if (!lapsed)
            {
                c.MaddenedById = a.Id;
                string story = $"{c.Name} {c.FamilyName} lost their mind to {a.Name}";
                if (c.Epithet == null) { c.Epithet = "the Mad"; story += $", and is now known as {c.Epithet}"; }
                Discover(a);
                Rave(a, c, 2, story);
            }
            if (Now < c.NextMadActTick || !_rng.Chance(Tuning.MadActChance) || c.WarbandId != 0 || c.CaravanId != 0) return;
            c.NextMadActTick = Now + _sim.Clock.TicksPerYear / 2;
            switch (a.Magic)
            {
                case Enchantment.Power: SeizePower(a, c); break;
                case Enchantment.Greed: if (_rng.Chance(0.5f)) KillForIt(a, c); else Vanish(a, c); break;
                default: LoseTheWay(a, c); break;
            }
        }

        private void Rave(Artifact a, Creature c, int stage, string story, Creature? victim = null, string? offence = null)
        {
            a.Record(Now, story);
            _sim.Events.Publish(new MadnessEvent(Now, c, a, story, stage, victim, offence));
        }

        /// <summary>Whoever does not rule yet takes the village by force. Whoever does wants the next village too.</summary>
        private void SeizePower(Artifact a, Creature c)
        {
            var village = _sim.Settlements.Get(c.SettlementId);
            if (village == null) return;
            var leader = _sim.Creatures.Get(village.LeaderId);
            if (leader == c || leader == null || !leader.IsAlive)
            {
                var victim = leader == c ? _sim.Diplomacy.WageMadWar(village, c) : null;
                if (victim != null) Rave(a, c, 3, $"{c.Label} heard {a.Name} whisper, and sent {village.Name} to war against {victim.Name}");
                return;
            }
            if (leader.Position.StepsTo(c.Position) > 12 || Disposition.IsKin(c, leader)) return;
            string name = leader.Label;
            if (!Strike(c, leader)) { Rave(a, c, 3, $"{c.Label} tried to kill {name} and take {village.Name}, and failed{(c.IsAlive ? "" : " and died of it")}"); return; }
            village.LeaderId = c.Id;
            c.Renown += 20f;
            foreach (var o in _sim.Artifacts.Residents(village).Where(o => o != c)) o.Relationships.Adjust(c.Id, -25f, Now);
            Rave(a, c, 3, $"{c.Label} killed {name} at the bidding of {a.Name}, and took {village.Name} for themselves");
            _sim.Events.Publish(new LeaderChangedEvent(Now, village, c));
        }

        private void KillForIt(Artifact a, Creature c)
        {
            var suspect = Neighbours(c, 8).Where(o => o.IsAdult(_sim.Clock) && o.Id != c.PartnerId && !Disposition.IsCloseBlood(o, c)).OrderBy(o => c.Relationships.Opinion(o.Id)).ThenBy(o => o.Id).FirstOrDefault();
            if (suspect == null) { Vanish(a, c); return; }
            string name = suspect.Label;
            bool killed = Strike(c, suspect);
            string offence = _rng.Pick(new[] { "looked at", "asked about", "admired", "walked too close to", "smiled at" });
            Rave(a, c, 3, killed ? $"{c.Label} killed {name}, who had only {offence} {a.Name}"
                : $"{c.Label} attacked {name}, who had only {offence} {a.Name}{(c.IsAlive ? ", and was driven off" : ", and died of it")}", killed ? suspect : null, killed ? $"had only {offence} {a.Name}" : null);
        }

        /// <summary>One blow in the dark. Whoever fails is badly hurt, and may not live.</summary>
        private bool Strike(Creature mad, Creature victim)
        {
            bool killed = Checks.Opposed(_rng, mad.AttackBonus + mad.Level / 2, victim.AttackBonus + victim.Level / 2);
            if (killed) _sim.Combat.DealDamage(mad, victim, victim.HitPoints + 1f, "slain by " + mad.Label);
            else _sim.Combat.DealDamage(victim, mad, mad.MaxHitPoints * _rng.Range(0.4f, 0.9f), "slain by " + victim.Label);
            return killed;
        }

        private void Vanish(Artifact a, Creature c)
        {
            var village = _sim.Settlements.Get(c.SettlementId);
            if (village == null) return;
            Leave(c);
            Rave(a, c, 3, $"{c.Label} left {village.Name} in the night to be alone with {a.Name}");
        }

        private void LoseTheWay(Artifact a, Creature c)
        {
            var village = _sim.Settlements.Get(c.SettlementId);
            var friend = Neighbours(c, 8).Where(o => o.IsAdult(_sim.Clock)).OrderByDescending(o => c.Relationships.Opinion(o.Id)).ThenBy(o => o.Id).FirstOrDefault();
            float pick = _rng.NextFloat();
            if (pick < 0.35f && friend != null)
            {
                Rave(a, c, 3, $"{c.Label} took {friend.Label} for an old enemy, and would not be told otherwise");
                c.Relationships.Adjust(friend.Id, -140f, Now);
                friend.Relationships.Adjust(c.Id, -40f, Now);
            }
            else if (pick < 0.7f && village != null)
            {
                Leave(c);
                Rave(a, c, 3, $"{c.Label} walked out of {village.Name} to look for a house that had never been built");
            }
            else if (friend != null && friend.Treasure == null)
                _sim.Artifacts.Give(a, friend, ArtifactChange.Given, $"{c.Label} took {a.Name} for a loaf of bread, and gave it to {friend.Label}");
        }

        private void Leave(Creature c)
        {
            Kinship.Part(c, _sim.Creatures.Get(c.PartnerId));
            _sim.Settlements.LeaveHome(c);
            c.SettlementId = 0;
        }

        // ---------------- Parting ----------------

        /// <summary>An artifact has left someone's hands, and what it gave them goes with it.</summary>
        internal void OnParted(Artifact a, Creature? former)
        {
            float lent = a.Lent;
            var belovedId = a.BelovedId;
            a.Lent = 0f;
            a.BelovedId = EntityId.None;
            if (former == null || a.State == ArtifactState.Held && a.HolderId == former.Id) return;

            if (a.Magic == Enchantment.LongLife && lent > 0f && former.IsAlive)
            {
                former.LifespanTicks -= (long)lent;
                if (Now - former.BirthTick > former.LifespanTicks)
                    Reveal(a, former, $"all the years that {a.Name} had held back caught up with {former.Label} at once");
            }
            if (a.Magic == Enchantment.Glory)
            {
                former.Renown = Math.Max(0f, former.Renown - lent * 0.8f);
                var village = _sim.Settlements.Get(former.SettlementId);
                if (lent > 5f && former.IsAlive && village != null && village.LeaderId == former.Id && _sim.Settlements.BestLeader(village) is Creature better && better != former)
                {
                    Tell(a, former, $"Without {a.Name}, the people of {village.Name} looked at {former.Label} and could not say why they had ever followed them");
                    _sim.Settlements.ElectLeader(village);
                }
            }
            if (a.Magic == Enchantment.Inspiration) FallSilent(a, former, lent);
            if (!belovedId.IsNone) BreakSpell(a, former, _sim.Creatures.Get(belovedId));
        }

        private void BreakSpell(Artifact a, Creature former, Creature? beloved)
        {
            if (beloved == null || !beloved.IsAlive || beloved.PartnerId != former.Id) return;
            // Children, and years together, can turn a spell into something real.
            if (former.IsAlive && beloved.Children.Any(id => former.Children.Contains(id)) && _rng.Chance(0.3f))
            {
                Reveal(a, former, $"the spell on {beloved.Label} ended when {former.Label} lost {a.Name}, and {beloved.Name} stayed all the same");
                return;
            }
            bool alive = former.IsAlive;
            Kinship.Part(former, beloved);
            beloved.Relationships.Adjust(former.Id, -110f, Now);
            if (!alive) { Reveal(a, former, $"{beloved.Label} did not weep for {former.Label}, and could not say why they had ever married, once {a.Name} was gone"); return; }
            string story = $"{beloved.Label} looked at {former.Label} the day {a.Name} was gone, and felt nothing at all";
            if (!a.IsMagicKnown) Reveal(a, former, story);
            else { a.Record(Now, story); _sim.Chronicle.Note(Now, story + ".", 3, beloved.Position); }
            // The one who was loved still loves, and knows what it would take.
            former.ObsessionId = a.Id;
            former.Obsession = Math.Max(former.Obsession, 0.5f);
        }

        /// <summary>Those who have lost what they were obsessed with fight to get it back, until time heals them.</summary>
        private void Pine(Creature c)
        {
            var a = _sim.Artifacts.Registry.Get(c.ObsessionId);
            if (a != null && a.State == ArtifactState.Held && a.HolderId == c.Id) return;
            c.Obsession -= a == null || a.State == ArtifactState.Broken ? LettingGo * 4f : LettingGo;
            if (c.Obsession <= 0f) { c.Obsession = 0f; c.ObsessionId = 0; return; }
            if (a == null || a.State == ArtifactState.Broken || c.Obsession < Uneasy || c.QuestArtifactId != 0 || c.WarbandId != 0 || c.CaravanId != 0 || c.Pregnancy != null
                || c.HealthFraction < 0.6f || !_rng.Chance(0.06f)) return;

            int village = _sim.Artifacts.VillageOf(a);
            var holder = _sim.Creatures.Get(a.HolderId);
            if (village != 0 && village == c.SettlementId)
            {
                if (holder != null && holder.Species.IsSapient && holder.Position.StepsTo(c.Position) <= 12) _sim.Artifacts.TrySteal(a, c, holder);
                return;
            }
            var at = _sim.Artifacts.PositionOf(a);
            if (holder != null && !holder.Species.IsSapient || _sim.World.Map.RegionOf(at) != _sim.World.Map.RegionOf(c.Position) || at.StepsTo(c.Position) > 60) return;
            c.QuestArtifactId = a.Id;
            c.QuestIsHeist = village != 0;
            c.QuestUntil = Now + 12 * _sim.Clock.TicksPerDay;
            _sim.Chronicle.Note(Now, $"{c.Label} cannot rest without {a.Name}, and went to get it back.", 3, c.Position);
        }

        private List<Creature> Neighbours(Creature c, int radius) => _sim.Creatures.Near(c.Position, radius, c).Where(o => o.IsAlive && o.Species.IsSapient && o != c).ToList();
    }
}
