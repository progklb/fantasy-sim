using FantasySim.Stats;

namespace FantasySim.Simulation.Creatures
{
    /// <summary>
    /// The D&D-style class a sapient creature grows into when it comes of age. Determined by its abilities,
    /// its magical gift and its temperament, not assigned by a designer.
    /// </summary>
    public enum Calling
    {
        None,
        Commoner,
        Warrior,
        Ranger,
        Rogue,
        Wizard,
        Cleric,
        Druid,
        Bard,
        Necromancer
    }

    public static class CallingInfo
    {
        public static bool IsCaster(Calling c)
            => c == Calling.Wizard || c == Calling.Cleric || c == Calling.Druid || c == Calling.Bard || c == Calling.Necromancer;

        public static Ability PrimaryAbility(Calling c)
        {
            switch (c)
            {
                case Calling.Warrior: return Ability.Strength;
                case Calling.Ranger: return Ability.Dexterity;
                case Calling.Rogue: return Ability.Dexterity;
                case Calling.Wizard: return Ability.Intelligence;
                case Calling.Necromancer: return Ability.Intelligence;
                case Calling.Cleric: return Ability.Wisdom;
                case Calling.Druid: return Ability.Wisdom;
                case Calling.Bard: return Ability.Charisma;
                default: return Ability.Constitution;
            }
        }

        public static int HitDieBonus(Calling c)
        {
            switch (c)
            {
                case Calling.Warrior: return 3;
                case Calling.Ranger: return 2;
                case Calling.Cleric: case Calling.Druid: case Calling.Rogue: return 1;
                case Calling.Wizard: case Calling.Necromancer: case Calling.Bard: return -1;
                default: return 0;
            }
        }

        public static int ArmorBonus(Calling c)
        {
            switch (c)
            {
                case Calling.Warrior: return 4;
                case Calling.Cleric: return 3;
                case Calling.Ranger: return 2;
                case Calling.Rogue: return 1;
                default: return 0;
            }
        }

        public static string Title(Calling c, int level)
        {
            if (level >= 15)
            {
                switch (c)
                {
                    case Calling.Warrior: return "Warlord";
                    case Calling.Wizard: return "Archmage";
                    case Calling.Cleric: return "High Priest";
                    case Calling.Druid: return "Archdruid";
                    case Calling.Bard: return "Master Bard";
                    case Calling.Ranger: return "Warden";
                    case Calling.Rogue: return "Shadowmaster";
                    case Calling.Necromancer: return "Lich-Lord";
                }
            }
            return c.ToString();
        }
    }
}
