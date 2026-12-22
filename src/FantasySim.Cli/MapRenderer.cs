using System.Collections.Generic;
using System.Text;
using FantasySim.Simulation.Api;

namespace FantasySim.Cli
{
    /// <summary>
    /// Turns a <see cref="SimulationSnapshot"/> into ANSI-coloured text. It reads only the public snapshot API,
    /// which is the same surface a Unity or web front end would use.
    /// </summary>
    internal sealed class MapRenderer
    {
        private const string Reset = "\u001b[0m";

        public string[] Render(SimulationSnapshot snap, int followedId)
        {
            int w = snap.Width, h = snap.Height;
            var glyph = new char[w * h];
            var fg = new int[w * h];
            var bg = new int[w * h];
            var tiles = snap.Tiles!;
            bool night = snap.Daylight < 0.25f;

            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                (glyph[i], fg[i], bg[i]) = TerrainLook(t);
                if (t.Plant != null && t.Plant != "Grass" && t.PlantFullness > 0.3f)
                {
                    glyph[i] = PlantGlyph(t.Plant);
                    fg[i] = t.Plant == "Moonpetal" ? 159 : t.Plant == "Crops" ? 220 : 113;
                }
                if (t.IsRoad) { glyph[i] = '░'; fg[i] = 180; bg[i] = 137; }
                if (t.Fire > 0.05f) { glyph[i] = '^'; fg[i] = 202; bg[i] = 52; }
                if (night) bg[i] = Dim(bg[i]);
            }

            foreach (var s in snap.Structures)
            {
                int i = s.Y * w + s.X;
                glyph[i] = StructureGlyph(s.Kind, s.IsComplete);
                fg[i] = s.Kind == "Campfire" ? (s.IsLit ? 214 : 244) : s.IsComplete ? 223 : 245;
            }

            foreach (var c in snap.Creatures)
            {
                int i = c.Y * w + c.X;
                glyph[i] = c.Symbol;
                fg[i] = CreatureColour(c);
                if (c.WarbandId != 0) bg[i] = 88; // marching to war
                else if (c.CaravanId != 0) bg[i] = 136; // on the road with goods
                else if (c.GangId != 0) bg[i] = 53; // an outlaw
                if (c.Id == followedId) bg[i] = 201;
            }

            var lines = new string[h];
            var sb = new StringBuilder(w * 12);
            for (int y = 0; y < h; y++)
            {
                sb.Clear();
                int lastFg = -1, lastBg = -1;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (fg[i] != lastFg || bg[i] != lastBg)
                    {
                        sb.Append("\u001b[38;5;").Append(fg[i]).Append(";48;5;").Append(bg[i]).Append('m');
                        lastFg = fg[i]; lastBg = bg[i];
                    }
                    sb.Append(glyph[i]);
                }
                sb.Append(Reset);
                lines[y] = sb.ToString();
            }
            return lines;
        }

        private static (char, int, int) TerrainLook(TileSnapshot t)
        {
            if (t.IsCave) return ('o', 250, 238);
            switch (t.Terrain)
            {
                case "DeepWater": return ('~', 25, 17);
                case "ShallowWater": return ('~', 39, 24);
                case "Beach": return ('.', 230, 180);
                case "Grassland": return (t.Temperature < 0 ? ',' : '.', 108, 64);
                case "Forest": return (t.Timber > 2 ? '♣' : '"', 22, 28);
                case "Swamp": return ('%', 64, 58);
                case "Desert": return ('.', 222, 179);
                case "Hills": return ('n', 137, 94);
                case "Mountain": return ('▲', 252, 240);
                case "Tundra": return ('.', 153, 252);
                default: return ('?', 15, 0);
            }
        }

        private static char PlantGlyph(string plant)
        {
            switch (plant)
            {
                case "Berries": return '*';
                case "FruitTree": return '¥';
                case "Mushrooms": return '¶';
                case "WildGrain": return ';';
                case "Crops": return '≈';
                case "Moonpetal": return '✿';
                default: return '\'';
            }
        }

        private static char StructureGlyph(string kind, bool complete)
        {
            if (!complete) return '░';
            switch (kind)
            {
                case "Campfire": return '∆';
                case "Hut": return '⌂';
                case "Longhouse": return '■';
                case "WizardTower": return '♜';
                case "Shrine": return '†';
                case "Farm": return '#';
                case "Well": return 'ʘ';
                case "Smithy": return '¤';
                case "Market": return '$';
                default: return '□';
            }
        }

        private static readonly Dictionary<string, int> SpeciesColours = new Dictionary<string, int>
        {
            ["human"] = 231, ["elf"] = 121, ["dwarf"] = 208, ["orc"] = 106, ["halfling"] = 223, ["goblin"] = 148,
            ["rabbit"] = 255, ["deer"] = 180, ["boar"] = 137, ["wolf"] = 250, ["bear"] = 130, ["troll"] = 65,
            ["unicorn"] = 225, ["dragon"] = 196, ["skeleton"] = 254,
        };

        private static int CreatureColour(CreatureSnapshot c)
        {
            if (c.IsSleeping) return 240;
            return SpeciesColours.TryGetValue(c.RootSpecies, out var col) ? col : c.IsSapient ? 231 : 201;
        }

        private static int Dim(int colour)
        {
            switch (colour)
            {
                case 64: case 28: return 22;
                case 180: case 179: return 94;
                case 252: return 245;
                case 94: return 58;
                case 24: return 17;
                default: return colour;
            }
        }
    }
}
