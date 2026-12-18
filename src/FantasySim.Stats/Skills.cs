using System;
using System.Collections.Generic;

namespace FantasySim.Stats
{
    /// <summary>Learnable skills. Each is governed by an ability.</summary>
    public enum Skill
    {
        Foraging,
        Hunting,
        Melee,
        Building,
        Arcana,
        Healing,
        Persuasion,
        Stealth,
        Survival
    }

    public static class SkillInfo
    {
        public static Ability GoverningAbility(Skill skill)
        {
            switch (skill)
            {
                case Skill.Foraging: return Ability.Wisdom;
                case Skill.Hunting: return Ability.Dexterity;
                case Skill.Melee: return Ability.Strength;
                case Skill.Building: return Ability.Intelligence;
                case Skill.Arcana: return Ability.Intelligence;
                case Skill.Healing: return Ability.Wisdom;
                case Skill.Persuasion: return Ability.Charisma;
                case Skill.Stealth: return Ability.Dexterity;
                case Skill.Survival: return Ability.Constitution;
                default: return Ability.Wisdom;
            }
        }
    }

    /// <summary>
    /// Skill proficiency that improves with practice. Ranks go 0..10 and add directly to checks.
    /// Learning slows down as the rank grows and is faster for those with a high governing ability.
    /// </summary>
    public sealed class SkillSet
    {
        public const int MaxRank = 10;
        private readonly Dictionary<Skill, float> _xp = new Dictionary<Skill, float>();

        public event Action<Skill, int>? RankIncreased;

        public float Experience(Skill skill) => _xp.TryGetValue(skill, out var v) ? v : 0f;

        public int Rank(Skill skill) => Math.Min(MaxRank, (int)Math.Sqrt(Experience(skill) / 10f));

        /// <summary>Total check bonus = ability modifier + skill rank.</summary>
        public int Bonus(Skill skill, AbilityScores abilities)
            => abilities.Modifier(SkillInfo.GoverningAbility(skill)) + Rank(skill);

        public void Practice(Skill skill, float amount, AbilityScores abilities)
        {
            int before = Rank(skill);
            float aptitude = 1f + abilities.Modifier(SkillInfo.GoverningAbility(skill)) * 0.15f;
            _xp[skill] = Experience(skill) + Math.Max(0.1f, amount * aptitude);
            int after = Rank(skill);
            if (after > before) RankIncreased?.Invoke(skill, after);
        }

        public void SetExperience(Skill skill, float xp) => _xp[skill] = Math.Max(0f, xp);

        public Skill Best()
        {
            Skill best = Skill.Foraging;
            float bestXp = -1;
            foreach (var kv in _xp) if (kv.Value > bestXp) { best = kv.Key; bestXp = kv.Value; }
            return best;
        }

        public IEnumerable<KeyValuePair<Skill, float>> All => _xp;
    }
}
