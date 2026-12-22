using System;
using System.Collections.Generic;
using FantasySim.Stats;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Magic
{
    public enum SpellSchool
    {
        /// <summary>Fire, force and raw power.</summary>
        Evocation,
        /// <summary>Healing and protection.</summary>
        Restoration,
        /// <summary>Nature, growth and beasts.</summary>
        Druidic,
        /// <summary>Charm, glamour and illusion.</summary>
        Enchantment,
        /// <summary>Shadows and movement.</summary>
        Shadow,
        /// <summary>Death and decay. Rare and feared.</summary>
        Necromancy
    }

    public enum SpellTarget { Self, Ally, Enemy, Location }

    /// <summary>Static data describing a spell. Effects are applied by the host game.</summary>
    public sealed class SpellDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public SpellSchool School { get; }
        public SpellTarget Target { get; }
        public float ManaCost { get; }
        public int CooldownHours { get; }
        public int Range { get; }
        /// <summary>Difficulty class for the casting check.</summary>
        public int Difficulty { get; }
        /// <summary>Ability used for casting (INT for wizards, WIS for druids/clerics, CHA for bards).</summary>
        public Ability CastingAbility { get; }
        public string Description { get; }

        public SpellDefinition(string id, string name, SpellSchool school, SpellTarget target, float manaCost,
            int cooldownHours, int range, int difficulty, Ability castingAbility, string description)
        {
            Id = id; Name = name; School = school; Target = target; ManaCost = manaCost; CooldownHours = cooldownHours;
            Range = range; Difficulty = difficulty; CastingAbility = castingAbility; Description = description;
        }

        public override string ToString() => Name;
    }

    /// <summary>The spells a creature knows, with per-spell cooldowns.</summary>
    public sealed class Spellbook
    {
        private readonly List<SpellDefinition> _known = new List<SpellDefinition>();
        private readonly Dictionary<string, long> _readyAt = new Dictionary<string, long>();

        public IReadOnlyList<SpellDefinition> Known => _known;
        public bool IsEmpty => _known.Count == 0;

        public bool Knows(string spellId)
        {
            foreach (var s in _known) if (s.Id == spellId) return true;
            return false;
        }

        public bool Learn(SpellDefinition spell)
        {
            if (Knows(spell.Id)) return false;
            _known.Add(spell);
            return true;
        }

        public SpellDefinition? Get(string spellId)
        {
            foreach (var s in _known) if (s.Id == spellId) return s;
            return null;
        }

        public bool IsReady(SpellDefinition spell, long tick)
            => !_readyAt.TryGetValue(spell.Id, out var t) || tick >= t;

        public void StartCooldown(SpellDefinition spell, long tick) => _readyAt[spell.Id] = tick + spell.CooldownHours;
    }

    public enum CastOutcome { Success, Fizzled, NotEnoughMana, OnCooldown, Unknown }

    /// <summary>Resolves casting attempts: mana, cooldown and a d20 check.</summary>
    public static class Casting
    {
        public static CastOutcome TryCast(SpellDefinition spell, Spellbook book, ManaPool mana, int castingBonus,
            long tick, Rng rng)
        {
            if (!book.Knows(spell.Id)) return CastOutcome.Unknown;
            if (!book.IsReady(spell, tick)) return CastOutcome.OnCooldown;
            if (!mana.CanSpend(spell.ManaCost)) return CastOutcome.NotEnoughMana;

            book.StartCooldown(spell, tick);
            var check = Checks.Roll(rng, castingBonus, spell.Difficulty);
            if (!check.Success)
            {
                mana.TrySpend(spell.ManaCost * 0.5f); // a fizzle still costs something
                return CastOutcome.Fizzled;
            }
            mana.TrySpend(spell.ManaCost);
            return CastOutcome.Success;
        }
    }
}
