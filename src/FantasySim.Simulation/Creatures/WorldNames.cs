using System;
using System.Collections.Generic;
using Groundwork.Foundation;
using Groundwork.Names;

namespace FantasySim.Simulation.Creatures
{
    /// <summary>Names for people, families and places, with a distinct flavour per race.</summary>
    public static class WorldNames
    {
        private static readonly Dictionary<string, Grammar> Races = new Dictionary<string, Grammar>
        {
            ["human"] = Race("{middle?0.3}")
                .Add("start", "Al", "Bran", "Cal", "Ed", "Gar", "Hal", "Jor", "Mar", "Os", "Rob", "Tom", "Wil", "Ann", "Bet", "El", "Gwen", "Mar", "Ros", "Syl", "Ed")
                .Add("middle", "a", "e", "i", "o", "ri", "ra", "le")
                .Add("she", "a", "ia", "wyn", "eth", "ine", "elle", "ra")
                .Add("he", "ric", "an", "win", "ard", "ton", "mund", "ias")
                .Add("clan", "Ash", "Black", "Brook", "Hill", "Mill", "Stone", "Thorn", "White", "Wood", "Fair")
                .Add("kin", "ford", "wood", "well", "smith", "field", "hart", "ley", "wright", "brook", "more"),
            ["elf"] = Race("{middle?0.6}")
                .Add("start", "Ae", "Cel", "Ela", "Fae", "Gal", "Ith", "Lae", "Mir", "Nai", "Syl", "Tha", "Ery", "Ili")
                .Add("middle", "la", "ri", "the", "lan", "ae", "va", "nor")
                .Add("she", "wen", "riel", "lith", "iel", "wyn", "ara")
                .Add("he", "dor", "las", "rion", "thil", "ndil", "ion")
                .Add("clan", "Moon", "Star", "Silver", "Dawn", "Leaf", "Wind", "Mist", "Sun")
                .Add("kin", "whisper", "song", "bough", "shade", "glade", "petal", "brook", "weaver"),
            ["dwarf"] = Race("{middle?0.15}")
                .Add("start", "Bal", "Bor", "Dur", "Gim", "Kil", "Thor", "Thra", "Dwal", "Har", "Bru", "Dis", "Hel", "Vist")
                .Add("middle", "in", "ar", "un", "o")
                .Add("she", "dis", "hild", "ra", "a", "wyn")
                .Add("he", "in", "ur", "ak", "rim", "grim", "dain")
                .Add("clan", "Iron", "Stone", "Gold", "Deep", "Copper", "Fire", "Anvil", "Granite", "Oak")
                .Add("kin", "foot", "beard", "hammer", "delver", "forge", "helm", "shield", "fist"),
            ["orc"] = Race("{middle?0.3}")
                .Add("start", "Gr", "Ur", "Mog", "Kr", "Thr", "Gor", "Az", "Sha", "Rag", "Bol", "Ug", "Zug")
                .Add("middle", "u", "a", "o", "ag")
                .Add("she", "ga", "sha", "ka", "ra", "gul")
                .Add("he", "ash", "uk", "ak", "og", "ug", "rok", "nak")
                .Add("clan", "Skull", "Blood", "Bone", "Iron", "Black", "Broken", "Red", "Rot")
                .Add("kin", "crusher", "fang", "tusk", "maw", "hand", "axe", "eye", "jaw"),
            ["halfling"] = Race("{middle?0.3}")
                .Add("start", "Bil", "Fro", "Mer", "Pip", "Sam", "Ros", "Lob", "Dai", "Prim", "Pen", "Tob", "Wil")
                .Add("middle", "a", "i", "o", "ry")
                .Add("she", "ie", "y", "rose", "belle", "lily", "a")
                .Add("he", "bo", "do", "ry", "wen", "ac", "lo")
                .Add("clan", "Under", "Good", "Tea", "Green", "Bram", "Thistle", "Brandy", "Honey", "Bur")
                .Add("kin", "hill", "barrel", "leaf", "foot", "bottle", "brook", "wick", "row"),
            ["goblin"] = Race("{middle?0.3}")
                .Add("start", "Snik", "Grib", "Zit", "Nob", "Skab", "Rik", "Bog", "Gnar", "Pik", "Squee", "Mug")
                .Add("middle", "", "i", "le")
                .Add("she", "a", "it", "na", "le")
                .Add("he", "s", "ik", "ug", "nit", "")
                .Add("clan", "Mud", "Rat", "Snot", "Toad", "Grub", "Muck", "Fang")
                .Add("kin", "nose", "ear", "tooth", "biter", "licker", "foot", "kin"),
            ["dragon"] = Race("{middle?0.8}")
                .Add("start", "Vyr", "Ath", "Sma", "Kal", "Ixa", "Tiam", "Mor", "Zar", "Vor", "Ancal")
                .Add("middle", "ma", "tha", "ga", "ra", "ix")
                .Add("she", "thrax", "ystra", "atha", "anth")
                .Add("he", "thax", "gon", "rax", "ug", "or"),
            ["troll"] = Race("{middle?0.5}")
                .Add("start", "Grum", "Hruk", "Ogg", "Brug", "Thog", "Murk", "Drog", "Skor", "Ulg", "Gnash", "Krag", "Blor", "Vod", "Yorg", "Dun", "Rhog")
                .Add("middle", "a", "o", "u", "ba", "da")
                .Add("she", "ga", "ra", "sha", "dra", "mog", "lunk")
                .Add("he", "nar", "gul", "gash", "dun", "mok", "rog", "bur"),
            // Wolves and bears are called after how they look, by the people who have to watch out for them.
            ["wolf"] = Beast()
                .Add("start", "Ash", "Grey", "Frost", "Night", "Moon", "Storm", "Thorn", "Bramble", "Smoke", "Winter", "Dusk", "Snow", "Rust", "Shadow", "Flint", "Mist", "Cinder", "Hollow", "Quick", "Pale", "Long", "Rime", "Briar", "Gore", "Silent", "Ember")
                .Add("end", "fang", "claw", "pelt", "howl", "tooth", "jaw", "paw", "mane", "eye", "tail", "ear", "stride", "snarl", "runner", "hide", "back", "step", "flank", "muzzle", "whisker"),
            ["bear"] = Beast()
                .Add("start", "Moss", "Stone", "Oak", "Honey", "Boulder", "Bark", "Mud", "Root", "Thunder", "Amber", "Bracken", "Elder", "River", "Berry", "Fern", "Burr", "Clay", "Cave", "Pine", "Nettle", "Slate", "Timber", "Loam", "Heather")
                .Add("end", "hide", "paw", "back", "shoulder", "maw", "belly", "claw", "snout", "foot", "rump", "coat", "growl", "breaker", "brow", "grip", "heart"),
            ["unicorn"] = Race("{middle?0.5}")
                .Add("start", "Sil", "Ama", "Lu", "Cela", "Ivo", "Sere", "Ela")
                .Add("middle", "ri", "na", "ve", "li")
                .Add("she", "ndra", "lia", "nia", "wen")
                .Add("he", "ndor", "lion", "mir", "an"),
        };

        private static readonly Grammar Places = new Grammar().Add("place", "{start}{end}")
            .Add("start", "Oak", "Stone", "Raven", "Elder", "Frost", "Amber", "Willow", "Iron", "Mist", "Thorn", "Wolf", "Silver", "Ash", "Dusk", "Bright")
            .Add("end", "ford", "hollow", "vale", "haven", "stead", "barrow", "mere", "watch", "fell", "holm", "reach", "crag", "glen", "moor");

        /// <summary>True for the beasts that people tell stories about. No two of them have the same name.</summary>
        internal static bool IsLegendary(string speciesId) => speciesId is "wolf" or "bear" or "troll" or "dragon" or "unicorn";

        public static string FirstName(string speciesId, Sex sex, Rng rng) => Of(speciesId).Invent(rng, sex == Sex.Female ? "female" : "male");

        /// <summary>A name for a new family, or null for a race that has none.</summary>
        public static string? FamilyName(string speciesId, Rng rng) => Of(speciesId) is var race && race.Has("clan") ? Smooth(race.Invent(rng, "family")) : null;

        /// <summary>"Hill" and "ley" make Hilley, and "Brook" and "brook" make Brook.</summary>
        internal static string Smooth(string name)
        {
            int half = name.Length / 2;
            if (name.Length % 2 == 0 && string.Equals(name.Substring(0, half), name.Substring(half), StringComparison.OrdinalIgnoreCase)) return name.Substring(0, half);
            for (int i = 2; i < name.Length; i++) if (name[i] == name[i - 1] && name[i] == name[i - 2]) return name.Remove(i, 1);
            return name;
        }

        public static string PlaceName(Rng rng) => Places.Invent(rng, "place");

        private static Grammar Beast() => new Grammar().Add("female", "{start}{end}").Add("male", "{start}{end}");

        private static Grammar Race(string middle) => new Grammar()
            .Add("female", "{start}" + middle + "{she}").Add("male", "{start}" + middle + "{he}").Add("family", "{clan}{kin}");

        private static Grammar Of(string speciesId)
        {
            string like = speciesId == "halfelf" ? "human" : speciesId == "halforc" ? "orc" : speciesId;
            return Races.TryGetValue(like, out var race) ? race : Races["human"];
        }
    }
}
