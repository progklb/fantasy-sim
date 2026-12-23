using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Legends;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.World.Climate;
using FantasySim.World.Map;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Lore
{
    /// <summary>
    /// The honest witness. It notices what people will want to tell stories about, and remembers how and why it really
    /// happened. What becomes of the story afterwards is up to the <see cref="TaleSystem"/>.
    /// </summary>
    public sealed class DeedKeeper
    {
        private readonly Simulation _sim;
        private readonly Rng _rng;
        private readonly Dictionary<EntityId, int> _wolves = new Dictionary<EntityId, int>();
        private readonly Dictionary<int, int> _oldest = new Dictionary<int, int>();
        private EntityId _lastFoe;

        internal DeedKeeper(Simulation sim, Rng rng)
        {
            _sim = sim;
            _rng = rng;
            var bus = sim.Events;
            bus.Subscribe<CreatureDiedEvent>(OnDied);
            bus.Subscribe<EpithetEvent>(OnEpithet);
            bus.Subscribe<BattleEvent>(OnBattle);
            bus.Subscribe<ArtifactEvent>(OnArtifact);
            bus.Subscribe<MadnessEvent>(e => { if (e.Stage == 2) Quiet(e.Creature.Id, $"lost their mind to {e.Artifact.Name}", "", "", 0, 20f, Motive.Unknown); });
            bus.Subscribe<RobberyEvent>(OnRobbery);
            bus.Subscribe<CaravanTradedEvent>(OnTraded);
            bus.Subscribe<SettlementFoundedEvent>(OnFounded);
            bus.Subscribe<SchismEvent>(e => Quiet(e.Cult.ProphetId, $"led {{0}} out of {e.From.Name} to found {e.To.Name}", "one follower", "followers", e.People, 18f, Motive.Duty, "to live as they believed"));
            bus.Subscribe<CultFoundedEvent>(e => Quiet(e.Prophet.Id, $"heard a voice and founded {e.Cult.Name}", "", "", 0, 12f, Motive.Unknown));
            bus.Subscribe<CreatureBornEvent>(OnBorn);
            bus.Subscribe<PartnershipEvent>(OnPartners);
        }

        // ---------------- Deeds worth telling ----------------

        private void OnDied(CreatureDiedEvent e)
        {
            var dead = e.Creature;
            if (e.Killer != null && e.Killer.Species.IsSapient)
            {
                _lastFoe = dead.Id;
                if (dead.Species.Is("wolf")) _wolves[e.Killer.Id] = Count(e.Killer) + 1;
            }
            if (!dead.Species.IsSapient || e.Cause != "old age" || dead.SettlementId == 0) return;
            // Whoever outlives everyone the village can remember becomes a story.
            int age = (int)dead.AgeYears(_sim.Clock);
            if (age < 60 || _oldest.TryGetValue(dead.SettlementId, out int record) && age <= record) return;
            _oldest[dead.SettlementId] = age;
            Quiet(dead.Id, "lived to see {0}", "one winter", "winters", age, 9f, Motive.Unknown);
        }

        private int Count(Creature hunter) => _wolves.TryGetValue(hunter.Id, out var n) ? n : 0;

        private void OnEpithet(EpithetEvent e)
        {
            var c = e.Creature;
            if (!c.Species.IsSapient) return;
            switch (e.Epithet)
            {
                case "the Dragonslayer": Fight(c, "slew {0}", "a dragon", "dragons", 1, 60f); break;
                case "the Trollbane": Fight(c, "slew {0}", "a troll", "trolls", 1, 25f); break;
                case "Bearsbane": Fight(c, "slew {0}", "a great bear", "great bears", 1, 12f); break;
                case "the Wolfslayer": Fight(c, "slew {0}", "a wolf", "wolves", Math.Max(2, Count(c)), 14f); break;
                case "the Valiant": case "the Butcher": Fight(c, "killed {0}", "one foe", "foes", c.Kills, 18f); break;
                case "the Accursed": Fight(c, "slew {0}", "a unicorn", "unicorns", 1, 28f); break;
                case "the Oathbreaker": Quiet(c.Id, "broke a sworn oath and turned on their friends", "", "", 0, 30f, Oathbreaking(c)); break;
                case "the Far-Travelled": Quiet(c.Id, "brought {0} safely home", "one caravan", "caravans", c.CaravansLed, 14f, Trading(c), Trading(c) == Motive.Duty ? "because their village needed it" : null); break;
            }
        }

        private void OnBattle(BattleEvent e)
        {
            var hero = _sim.Creatures.Get(e.AttackersWon ? e.Band.CaptainId : e.Defender.LeaderId);
            if (hero == null || e.Band.StartingSize < 2) return;
            float fame = 14f + 4f * (e.Band.Losses + e.Band.EnemyLosses);
            if (!e.AttackersWon) Fight(hero, "held " + e.Defender.Name + " against {0}", "one raider", "raiders", e.Band.StartingSize, fame, (Motive.Duty, "to save their home"));
            else if (e.Band.Resisted) Fight(hero, "led {0} into " + e.Defender.Name + " and sacked it", "one fighter", "fighters", e.Band.StartingSize, fame, WhyRaid(hero, e.Band.War.Cause));
        }

        private static (Motive, string?) WhyRaid(Creature captain, string cause)
        {
            bool wronged = cause.StartsWith("the killing of ", StringComparison.Ordinal) || cause.StartsWith("the loss of ", StringComparison.Ordinal) || cause.StartsWith("the sack of ", StringComparison.Ordinal);
            if (cause == DiplomacySystem.ImaginedInsult) return (Motive.Glory, "over an insult nobody else had heard");
            var motive = wronged ? Motive.Revenge : captain.Personality.Altruism < 0.4f ? Motive.Reward : captain.Personality.Aggression > 0.5f ? Motive.Glory : Motive.Duty;
            return (motive, (wronged ? "to avenge " : "in the quarrel over ") + cause);
        }

        private void OnArtifact(ArtifactEvent e)
        {
            var c = e.Bearer; string name = e.Artifact.Name;
            if (c == null || !c.Species.IsSapient) return;
            switch (e.Change)
            {
                case ArtifactChange.Returned: Quiet(c.Id, $"brought {name} home", "", "", 0, 22f, c.Personality.Altruism > 0.5f ? Motive.Duty : Motive.Glory, c.Personality.Altruism > 0.5f ? "for the good of the village" : null); break;
                case ArtifactChange.Stolen when e.Artifact.Fame > 25f && c.SettlementId != e.Artifact.ClaimantId:
                    Quiet(c.Id, $"stole {name} from under its owner's nose", "", "", 0, 12f, c.Personality.Altruism < 0.25f ? Motive.Reward : c.Personality.Curiosity > 0.6f ? Motive.Curiosity : Motive.Glory); break;
                case ArtifactChange.Found when e.Artifact.Bearers > 1:
                    Quiet(c.Id, $"found {name} when it was thought lost", "", "", 0, 14f, c.Personality.Curiosity > 0.6f ? Motive.Curiosity : Motive.Glory); break;
            }
        }

        private void OnRobbery(RobberyEvent e)
        {
            var master = _sim.Creatures.Get(e.Caravan.MasterId);
            if (!e.Succeeded && e.Fought && master != null)
                Fight(master, $"fought off {{0}} of {e.Gang.Name}", "one robber", "robbers", Math.Max(1, e.Gang.FightersAtStart), 13f + 3f * e.BanditDead);
            // A robber's name grows with every caravan.
            if (e.Succeeded && e.Gang.Robberies >= 4 && e.Gang.Robberies % 4 == 0)
                Quiet(e.Gang.LeaderId, "robbed {0} with " + e.Gang.Name, "one caravan", "caravans", e.Gang.Robberies, 10f + e.Gang.Robberies, _sim.Creatures.Get(e.Gang.LeaderId)?.Personality.Altruism < 0.3f ? Motive.Reward : Motive.Hunger);
        }

        private void OnTraded(CaravanTradedEvent e)
        {
            if (e.Caravan.IsRelief) Quiet(e.Master.Id, $"brought food to the starving people of {e.Host.Name}", "", "", 0, 15f, e.Master.Personality.Altruism > 0.55f ? Motive.Kindness : Motive.Duty, e.Master.Personality.Altruism > 0.55f ? null : $"because {e.Home.Name} asked it of them");
        }

        private void OnFounded(SettlementFoundedEvent e)
        {
            // The first villages were there before anyone thought of telling stories about it.
            if (e.Founder == null || e.Settlement.ParentId == 0 && !_rng.Chance(0.25f)) return;
            Quiet(e.Founder.Id, $"walked into the wilds and founded {e.Settlement.Name}", "", "", 0, 8f, e.Founder.Personality.Curiosity > 0.6f ? Motive.Curiosity : Motive.Hunger,
                e.Founder.Personality.Curiosity > 0.6f ? "to see what lay beyond the hills" : "to find better land");
        }

        private void OnBorn(CreatureBornEvent e)
        {
            int children = e.Mother.Children.Count;
            // Eight is a great many for a human, and two litters for a goblin.
            if (e.Child.Species.IsSapient && children % (8 * e.Mother.Species.LitterMax) == 0) Quiet(e.Mother.Id, "gave birth to {0}", "one child", "children", children, 9f, Motive.Unknown);
        }

        private void OnPartners(PartnershipEvent e)
        {
            var a = _sim.Settlements.Get(e.A.BirthVillageId); var b = _sim.Settlements.Get(e.B.BirthVillageId);
            if (a == null || b == null || a == b || !_sim.Diplomacy.Ledger.AtWar(a.Id, b.Id)) return;
            Quiet(e.A.Id, $"of {a.Name} married {e.B.FullName} of {b.Name} while their villages were at war", "", "", 0, 16f, Motive.Love);
        }

        internal void Avenged(Creature avenger, Creature enemy, Creature dead)
            => Quiet(avenger.Id, $"found and killed {enemy.FullName}", "", "", 0, 18f, Motive.Revenge, "to avenge " + dead.FullName);

        internal void Forgave(Creature c, Creature enemy, Creature dead)
            => Quiet(c.Id, $"went to kill {enemy.FullName}, and turned back at the door", "", "", 0, 14f, Motive.Kindness, $"even though it was {enemy.Name} who had killed {dead.FullName}");

        internal void HeldTheDoor(Creature dead, Creature child, Settlement village)
            => _sim.Tales.Add(dead, new Deed($"held their own doorstep in {village.Name} against {{0}}", "one raider", "raiders", 1) { Kind = TaleKind.Fight, Motive = Motive.Love, Because = $"so that nobody would find {child.Name}" }, 26f);

        // ---------------- How and why ----------------

        private void Fight(Creature hero, string pattern, string one, string many, int count, float fame, (Motive, string?)? reason = null)
        {
            var (motive, because) = reason ?? WhyFight(hero);
            _sim.Tales.Add(hero, new Deed(pattern, one, many, count) { Kind = TaleKind.Fight, Scene = SceneOf(hero, fighting: true, inBattle: reason != null), Motive = motive, Because = because }, fame);
        }

        private void Quiet(EntityId heroId, string pattern, string one, string many, int count, float fame, Motive motive, string? because = null)
        {
            var hero = _sim.FindCreature(heroId);
            if (hero == null) return;
            _sim.Tales.Add(hero, new Deed(pattern, one, many, count) { Kind = TaleKind.Deed, Scene = hero.IsAlive && _rng.Chance(0.5f) ? SceneOf(hero, fighting: false) : null, Motive = motive, Because = because }, fame);
        }

        /// <summary>One true thing about the moment, the more unusual the better.</summary>
        private string? SceneOf(Creature hero, bool fighting, bool inBattle = false)
        {
            var clock = _sim.Clock;
            var options = new List<(string Text, float Weight)>();
            void Maybe(bool isTrue, string text, float weight) { if (isTrue) options.Add((text, weight)); }

            var weather = _sim.World.Weather.Current;
            Maybe(weather == WeatherKind.Storm, "in a storm", 3f);
            Maybe(weather == WeatherKind.Snow, "in a snowstorm", 3f);
            Maybe(weather == WeatherKind.Fog, "in thick fog", 3f);
            Maybe(weather == WeatherKind.Heatwave, "in blistering heat", 3f);
            Maybe(weather == WeatherKind.Rain, "in the pouring rain", 1f);
            Maybe(clock.Season == Season.Winter, "in the middle of winter", 1f);
            Maybe(hero.IsElder(clock), $"at the age of {(int)hero.AgeYears(clock)}", 4f);
            Maybe(hero.AgeYears(clock) < hero.Species.MaturityYears * 1.15f, "when barely grown", 4f);
            if (fighting)
            {
                var terrain = _sim.World.Map[hero.Position].Terrain;
                Maybe(clock.IsNight, "at dead of night", 2f);
                Maybe(hero.HealthFraction < 0.4f, "while badly wounded", 5f);
                Maybe(hero.Treasure != null && hero.Treasure.IsWeapon, $"with {hero.Treasure?.Name} in hand", 4f);
                Maybe(terrain == Terrain.Forest, "deep in the forest", 1.5f);
                Maybe(terrain == Terrain.Swamp, "in the marshes", 2.5f);
                Maybe(terrain == Terrain.Hills || terrain == Terrain.Mountain, "high in the hills", 2f);
                if (inBattle) return Choose(options);
                bool alone = !_sim.Creatures.Near(hero.Position, 6, hero).Any(o => o.IsAlive && o.Species.IsSapient && o.IsAdult(clock) && Disposition.AreAllied(hero, o));
                Maybe(alone, "all alone", 2.5f);
                Maybe(!alone, "with friends at their side", 1f);
            }
            return Choose(options);
        }

        private string? Choose(List<(string Text, float Weight)> options) => options.Count == 0 ? null : _rng.PickWeighted(options, o => o.Weight).Text;

        /// <summary>The reason that fits the fighter and the moment. Several can, so the likeliest does not always win.</summary>
        private (Motive, string?) WhyFight(Creature hero)
        {
            var foe = _sim.FindCreature(_lastFoe);
            if (foe != null && foe.KilledBy != hero.Id) foe = null;
            var options = new List<(Motive Motive, string? Because, float Weight)>();
            var p = hero.Personality;

            var lost = foe == null ? null : LostTo(hero, foe);
            if (lost != null) options.Add((Motive.Revenge, "to avenge " + lost.FullName, 6f));
            var village = _sim.Settlements.Get(hero.SettlementId);
            if (village != null && village.Center.StepsTo(hero.Position) <= 14) options.Add((Motive.Duty, "to protect " + village.Name, 1f + 2f * p.Altruism));
            var partner = _sim.Creatures.Get(hero.PartnerId);
            if (partner != null && partner.Position.StepsTo(hero.Position) <= 4) options.Add((Motive.Love, $"to keep {partner.Name} safe", 1.5f + p.Altruism));
            if (hero.Needs.Satisfaction(StandardNeeds.Hunger) < 0.35f) options.Add((Motive.Hunger, null, 2f));
            if (foe != null && hero.LastAttackerId == foe.Id) options.Add((Motive.Survival, null, 1.5f * (1.2f - p.Bravery)));
            options.Add((Motive.Kindness, null, p.Altruism > 0.55f ? 2f * p.Altruism : 0.1f));
            options.Add((Motive.Glory, null, p.Bravery + p.Aggression));
            options.Add((Motive.Wager, null, 0.7f * (p.Curiosity + p.Sociability)));
            options.Add((Motive.Reward, null, p.Altruism < 0.45f ? 3f * (1f - p.Altruism) : 0.2f));
            var chosen = _rng.PickWeighted(options, o => o.Weight);
            return (chosen.Motive, chosen.Because);
        }

        /// <summary>Someone dear to the hero who died at the hands of this foe, or of its kind.</summary>
        private Creature? LostTo(Creature hero, Creature foe)
        {
            foreach (var id in new[] { hero.MotherId, hero.FatherId }.Concat(hero.Children))
            {
                var kin = id.IsNone ? null : _sim.FindCreature(id);
                if (kin == null || kin.IsAlive || kin.KilledBy.IsNone) continue;
                if (kin.KilledBy == foe.Id || !foe.Species.IsSapient && _sim.FindCreature(kin.KilledBy)?.Species.IsRelatedTo(foe.Species) == true) return kin;
            }
            return null;
        }

        private static Motive Trading(Creature c) => c.Personality.Altruism < 0.4f ? Motive.Reward : c.Personality.Curiosity > 0.6f ? Motive.Curiosity : Motive.Duty;

        private static Motive Oathbreaking(Creature c) => c.Personality.Altruism < 0.35f ? Motive.Reward : c.Personality.Aggression > 0.55f ? Motive.Glory : Motive.Survival;
    }
}
