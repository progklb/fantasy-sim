using System.Collections.Generic;
using System.Linq;
using FantasySim.Simulation.History;
using FantasySim.Simulation.Social;

namespace FantasySim.Cli
{
    /// <summary>Writes who resents whom in a village as lines of text.</summary>
    internal static class VillageText
    {
        public static List<string> Wrapped(VillageGrudges page, NameFinder names, int width)
        {
            var village = page.Village;
            var lines = new List<string> { village.Name };
            void Say(string text, string indent = "  ") => lines.AddRange(LifeText.Wrap(NameColours.Mark(text, names.In(text, about: page.Leader == null ? null : new[] { page.Leader.Id })), width, indent));

            Say($"{village.Population} people, {page.Standings.Count} of them grown up.");
            if (page.Leader == null) Say("Nobody leads the village.");
            else
            {
                var standing = page.Standings.First(s => s.Who == page.Leader);
                var others = page.Standings.Where(s => s.Who != page.Leader).ToList();
                Say($"Led by {page.Leader.FullName}{For(standing.ReasonOver(null), "mostly for their ")}.");
                if (others.Count > 0)
                {
                    float ahead = standing.Total - others[0].Total;
                    Say(ahead >= 0f
                        ? $"Next in line is {others[0].Who.FullName}, {ahead:0.0} points behind{For(others[0].ReasonOver(standing), "but ahead in ")}."
                        : $"If they chose today, it would be {others[0].Who.FullName}, who is {-ahead:0.0} points ahead{For(others[0].ReasonOver(standing), "mostly in ")}.");
                    Say($"Of the other {others.Count}, {page.ForTheLeader} {(page.ForTheLeader == 1 ? "likes" : "like")} {page.Leader.Name}, and {page.AgainstTheLeader} {(page.AgainstTheLeader == 1 ? "has" : "have")} something against them.");
                }
            }

            Section(lines, "Who resents whom", page.Inside, page, names, width);
            if (page.Inside.Count == 0) Say("Nobody. They get on with each other.");
            Section(lines, "Against people elsewhere", page.Outward, page, names, width);
            Section(lines, "People elsewhere, against them", page.Inward, page, names, width);
            if (page.Heard.Count > 0)
            {
                lines.Add("");
                lines.Add("What they have heard");
                foreach (var h in page.Heard) Say(h);
            }
            if (page.Secrets.Count > 0)
            {
                lines.Add("");
                lines.Add("Secrets");
                foreach (var s in page.Secrets) Say(s);
            }
            return lines;
        }

        private static void Section(List<string> lines, string title, IReadOnlyList<Grudge> grudges, VillageGrudges page, NameFinder names, int width)
        {
            if (grudges.Count == 0 && grudges != page.Inside) return;
            lines.Add("");
            lines.Add(title);
            foreach (var g in grudges)
            {
                string Mark(string text) => NameColours.Mark(text, names.In(text, about: new[] { g.Who.Id, g.Whom.Id }));
                lines.AddRange(LifeText.Wrap(Mark($"{g.Who.FullName} {g.Feeling} {g.Whom.FullName}{(g.Whom == page.Leader ? ", the leader" : "")} ({g.Opinion:0})"), width, "  "));
                foreach (var r in g.Reasons) lines.AddRange(LifeText.Wrap(Mark(r), width, "    "));
            }
        }

        private static string For(StandingReason reason, string before) => reason switch
        {
            StandingReason.Renown => $", {before}renown",
            StandingReason.Experience => $", {before}experience",
            StandingReason.Charm => $", {before}charm",
            StandingReason.Age => $", {before}age",
            StandingReason.Custom => $", {before}calling",
            StandingReason.Treasure => $", {before}treasure",
            StandingReason.Reputation => $", {before}what people have heard about them",
            StandingReason.Support => $", {before}supporters",
            _ => "",
        };
    }
}
