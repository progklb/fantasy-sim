using System;
using System.Collections.Generic;
using System.Text;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Creatures
{
    /// <summary>Syllable-based name generation with a distinct flavour per race.</summary>
    public sealed class NameGenerator
    {
        private sealed class Style
        {
            public string[] Start = Array.Empty<string>();
            public string[] Middle = Array.Empty<string>();
            public string[] FemaleEnd = Array.Empty<string>();
            public string[] MaleEnd = Array.Empty<string>();
            public string[] FamilyA = Array.Empty<string>();
            public string[] FamilyB = Array.Empty<string>();
            public float MiddleChance = 0.3f;
        }

        private readonly Dictionary<string, Style> _styles = new Dictionary<string, Style>();
        private readonly Style _fallback;

        public NameGenerator()
        {
            _styles["human"] = new Style
            {
                Start = new[] { "Al", "Bran", "Cal", "Ed", "Gar", "Hal", "Jor", "Mar", "Os", "Rob", "Tom", "Wil", "Ann", "Bet", "El", "Gwen", "Mar", "Ros", "Syl", "Ed" },
                Middle = new[] { "a", "e", "i", "o", "ri", "ra", "le" },
                FemaleEnd = new[] { "a", "ia", "wyn", "eth", "ine", "elle", "ra" },
                MaleEnd = new[] { "ric", "an", "win", "ard", "ton", "mund", "ias" },
                FamilyA = new[] { "Ash", "Black", "Brook", "Hill", "Mill", "Stone", "Thorn", "White", "Wood", "Fair" },
                FamilyB = new[] { "ford", "wood", "well", "smith", "field", "hart", "ley", "wright", "brook", "more" },
            };
            _styles["elf"] = new Style
            {
                Start = new[] { "Ae", "Cel", "Ela", "Fae", "Gal", "Ith", "Lae", "Mir", "Nai", "Syl", "Tha", "Ery", "Ili" },
                Middle = new[] { "la", "ri", "the", "lan", "ae", "va", "nor" },
                FemaleEnd = new[] { "wen", "riel", "lith", "iel", "wyn", "ara" },
                MaleEnd = new[] { "dor", "las", "rion", "thil", "ndil", "ion" },
                FamilyA = new[] { "Moon", "Star", "Silver", "Dawn", "Leaf", "Wind", "Mist", "Sun" },
                FamilyB = new[] { "whisper", "song", "bough", "shade", "glade", "petal", "brook", "weaver" },
                MiddleChance = 0.6f,
            };
            _styles["dwarf"] = new Style
            {
                Start = new[] { "Bal", "Bor", "Dur", "Gim", "Kil", "Thor", "Thra", "Dwal", "Har", "Bru", "Dis", "Hel", "Vist" },
                Middle = new[] { "in", "ar", "un", "o" },
                FemaleEnd = new[] { "dis", "hild", "ra", "a", "wyn" },
                MaleEnd = new[] { "in", "ur", "ak", "rim", "grim", "dain" },
                FamilyA = new[] { "Iron", "Stone", "Gold", "Deep", "Copper", "Fire", "Anvil", "Granite", "Oak" },
                FamilyB = new[] { "foot", "beard", "hammer", "delver", "forge", "helm", "shield", "fist" },
                MiddleChance = 0.15f,
            };
            _styles["orc"] = new Style
            {
                Start = new[] { "Gr", "Ur", "Mog", "Kr", "Thr", "Gor", "Az", "Sha", "Rag", "Bol", "Ug", "Zug" },
                Middle = new[] { "u", "a", "o", "ag" },
                FemaleEnd = new[] { "ga", "sha", "ka", "ra", "gul" },
                MaleEnd = new[] { "ash", "uk", "ak", "og", "ug", "rok", "nak" },
                FamilyA = new[] { "Skull", "Blood", "Bone", "Iron", "Black", "Broken", "Red", "Rot" },
                FamilyB = new[] { "crusher", "fang", "tusk", "maw", "hand", "axe", "eye", "jaw" },
            };
            _styles["halfling"] = new Style
            {
                Start = new[] { "Bil", "Fro", "Mer", "Pip", "Sam", "Ros", "Lob", "Dai", "Prim", "Pen", "Tob", "Wil" },
                Middle = new[] { "a", "i", "o", "ry" },
                FemaleEnd = new[] { "ie", "y", "rose", "belle", "lily", "a" },
                MaleEnd = new[] { "bo", "do", "ry", "wen", "ac", "lo" },
                FamilyA = new[] { "Under", "Good", "Tea", "Green", "Bram", "Thistle", "Brandy", "Honey", "Bur" },
                FamilyB = new[] { "hill", "barrel", "leaf", "foot", "bottle", "brook", "wick", "row" },
            };
            _styles["goblin"] = new Style
            {
                Start = new[] { "Snik", "Grib", "Zit", "Nob", "Skab", "Rik", "Bog", "Gnar", "Pik", "Squee", "Mug" },
                Middle = new[] { "", "i", "le" },
                FemaleEnd = new[] { "a", "it", "na", "le" },
                MaleEnd = new[] { "s", "ik", "ug", "nit", "" },
                FamilyA = new[] { "Mud", "Rat", "Snot", "Toad", "Grub", "Muck", "Fang" },
                FamilyB = new[] { "nose", "ear", "tooth", "biter", "licker", "foot", "kin" },
            };
            _styles["halfelf"] = _styles["human"];
            _styles["halforc"] = _styles["orc"];
            _styles["dragon"] = new Style
            {
                Start = new[] { "Vyr", "Ath", "Sma", "Kal", "Ixa", "Tiam", "Mor", "Zar", "Vor", "Ancal" },
                Middle = new[] { "ma", "tha", "ga", "ra", "ix" },
                FemaleEnd = new[] { "thrax", "ystra", "atha", "anth" },
                MaleEnd = new[] { "thax", "gon", "rax", "ug", "or" },
                MiddleChance = 0.8f,
            };
            _styles["troll"] = new Style
            {
                Start = new[] { "Grum", "Hruk", "Ogg", "Brug", "Thog", "Murk" },
                Middle = new[] { "" },
                FemaleEnd = new[] { "a", "ga" },
                MaleEnd = new[] { "", "nar", "ul" },
                MiddleChance = 0f,
            };
            _styles["unicorn"] = new Style
            {
                Start = new[] { "Sil", "Ama", "Lu", "Cela", "Ivo", "Sere", "Ela" },
                Middle = new[] { "ri", "na", "ve", "li" },
                FemaleEnd = new[] { "ndra", "lia", "nia", "wen" },
                MaleEnd = new[] { "ndor", "lion", "mir", "an" },
                MiddleChance = 0.5f,
            };
            _fallback = _styles["human"];
        }

        public string FirstName(string speciesId, Sex sex, Rng rng)
        {
            var s = _styles.TryGetValue(speciesId, out var st) ? st : _fallback;
            var sb = new StringBuilder(rng.Pick(s.Start));
            if (rng.Chance(s.MiddleChance)) sb.Append(rng.Pick(s.Middle));
            sb.Append(rng.Pick(sex == Sex.Female ? s.FemaleEnd : s.MaleEnd));
            return sb.ToString();
        }

        public string? FamilyName(string speciesId, Rng rng)
        {
            var s = _styles.TryGetValue(speciesId, out var st) ? st : _fallback;
            if (s.FamilyA.Length == 0) return null;
            return rng.Pick(s.FamilyA) + rng.Pick(s.FamilyB);
        }

        private static readonly string[] PlaceA =
            { "Oak", "Stone", "Raven", "Elder", "Frost", "Amber", "Willow", "Iron", "Mist", "Thorn", "Wolf", "Silver", "Ash", "Dusk", "Bright" };
        private static readonly string[] PlaceB =
            { "ford", "hollow", "vale", "haven", "stead", "barrow", "mere", "watch", "fell", "holm", "reach", "crag", "glen", "moor" };

        public string PlaceName(Rng rng) => rng.Pick(PlaceA) + rng.Pick(PlaceB);
    }
}
