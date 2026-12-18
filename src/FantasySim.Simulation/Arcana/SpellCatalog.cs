using System.Collections.Generic;
using FantasySim.Magic;
using FantasySim.Simulation.Creatures;
using FantasySim.Stats;

namespace FantasySim.Simulation.Arcana
{
    /// <summary>All spells in the fantasy setting and which callings learn them.</summary>
    public static class SpellCatalog
    {
        public static readonly SpellDefinition Firebolt = new SpellDefinition("firebolt", "Firebolt", SpellSchool.Evocation,
            SpellTarget.Enemy, 6, 2, 6, 10, Ability.Intelligence, "Hurls a mote of fire (2d10) that can set the ground alight.");
        public static readonly SpellDefinition Kindle = new SpellDefinition("kindle", "Kindle", SpellSchool.Evocation,
            SpellTarget.Location, 4, 12, 1, 8, Ability.Intelligence, "Conjures a magical campfire without wood.");
        public static readonly SpellDefinition ArcaneWard = new SpellDefinition("ward", "Arcane Ward", SpellSchool.Evocation,
            SpellTarget.Self, 5, 24, 0, 10, Ability.Intelligence, "A shimmering barrier: +3 armour for a day.");
        public static readonly SpellDefinition CureWounds = new SpellDefinition("cure", "Cure Wounds", SpellSchool.Restoration,
            SpellTarget.Ally, 5, 3, 1, 10, Ability.Wisdom, "Heals 2d8 + casting modifier.");
        public static readonly SpellDefinition Bless = new SpellDefinition("bless", "Bless", SpellSchool.Restoration,
            SpellTarget.Ally, 4, 24, 3, 10, Ability.Wisdom, "Divine favour: +2 to rolls for two days.");
        public static readonly SpellDefinition Purify = new SpellDefinition("purify", "Purify", SpellSchool.Restoration,
            SpellTarget.Ally, 8, 12, 1, 13, Ability.Wisdom, "Cures disease.");
        public static readonly SpellDefinition BlessGrowth = new SpellDefinition("growth", "Bless Growth", SpellSchool.Druidic,
            SpellTarget.Location, 8, 24, 4, 11, Ability.Wisdom, "Plants in a radius burst into fruit.");
        public static readonly SpellDefinition CallRain = new SpellDefinition("rain", "Call Rain", SpellSchool.Druidic,
            SpellTarget.Self, 15, 96, 0, 14, Ability.Wisdom, "Summons rain to quench drought and fire.");
        public static readonly SpellDefinition Charm = new SpellDefinition("charm", "Charm", SpellSchool.Enchantment,
            SpellTarget.Ally, 3, 12, 3, 10, Ability.Charisma, "Fills another with warm regard for the caster.");
        public static readonly SpellDefinition Inspire = new SpellDefinition("inspire", "Song of Courage", SpellSchool.Enchantment,
            SpellTarget.Self, 6, 24, 5, 10, Ability.Charisma, "Inspires nearby allies: braver, happier, luckier.");
        public static readonly SpellDefinition RaiseDead = new SpellDefinition("raise", "Raise Dead", SpellSchool.Necromancy,
            SpellTarget.Location, 12, 48, 2, 13, Ability.Intelligence, "Animates a corpse as a skeletal thrall.");
        public static readonly SpellDefinition DrainLife = new SpellDefinition("drain", "Drain Life", SpellSchool.Necromancy,
            SpellTarget.Enemy, 7, 3, 4, 11, Ability.Intelligence, "Steals 2d6 life from a foe.");

        public static readonly SpellDefinition[] All =
            { Firebolt, Kindle, ArcaneWard, CureWounds, Bless, Purify, BlessGrowth, CallRain, Charm, Inspire, RaiseDead, DrainLife };

        /// <summary>Spells learned at the given level for a calling.</summary>
        public static IEnumerable<SpellDefinition> SpellsFor(Calling calling, int level)
        {
            switch (calling)
            {
                case Calling.Wizard:
                    yield return Firebolt; yield return Kindle;
                    if (level >= 3) yield return ArcaneWard;
                    break;
                case Calling.Cleric:
                    yield return CureWounds; yield return Bless;
                    if (level >= 3) yield return Purify;
                    break;
                case Calling.Druid:
                    yield return BlessGrowth; yield return CureWounds;
                    if (level >= 4) yield return CallRain;
                    break;
                case Calling.Bard:
                    yield return Charm; yield return Inspire;
                    if (level >= 4) yield return CureWounds;
                    break;
                case Calling.Necromancer:
                    yield return DrainLife; yield return RaiseDead;
                    if (level >= 3) yield return Kindle;
                    break;
            }
        }
    }
}
