using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    /// <summary>
    /// Finds the names in a text, and says whom or what each of them means, so that a front end can highlight them and explain them.
    /// Villages, artifacts, roads and gangs never share a name. People do: a child is named after a dead sister, and half of a village
    /// has a cousin with the same first name. Whoever the text is known to be about comes first, then whoever it has just named in full.
    /// It only reads, and takes no random numbers.
    /// </summary>
    public sealed class NameFinder
    {
        private static readonly Regex Epithet = new Regex(@"\G( the [A-Z][\w-]*| Bearsbane)(?!\w)");
        private static readonly Regex DeadBefore = new Regex(@"\b(after|grave of|death of|bones of|memory of|loss of|mourns?|mourned|buried|burying|losing|killed|slew|avenge) (their \w+,? )?$", RegexOptions.IgnoreCase);
        private static readonly Regex DeadAfter = new Regex(@"\G( the [A-Z][\w-]*| Bearsbane)?,( their \w+,)? who (was (slain|killed|burned)|died|had died|starved|froze)");

        private static readonly Regex BornTo = new Regex(@"\bborn to [^.]*$");
        private static readonly Regex Relative = new Regex(@",? (the|a) [a-z ]+ of $");

        private readonly Simulation _sim;

        internal NameFinder(Simulation sim) { _sim = sim; }

        /// <summary>One thing that a name could stand for.</summary>
        private readonly struct Bearer
        {
            public readonly MentionKind Kind;
            public readonly int Id;
            public readonly Creature? Creature;
            public Bearer(MentionKind kind, int id, Creature? creature = null) { Kind = kind; Id = id; Creature = creature; }
        }

        /// <summary>The names in a line of the chronicle.</summary>
        internal IReadOnlyList<Mention> In(ChronicleEntry entry, string text) => In(text, entry.Tick, entry.People.Select(p => p.Who));

        /// <summary>The names in any text, in the order in which they stand there.</summary>
        /// <param name="tick">When it was written. People who were not born yet are not meant. Today if left out.</param>
        /// <param name="about">Those it is known to be about, the most important first. They are the ones meant if others have the same name.</param>
        public IReadOnlyList<Mention> In(string text, long? tick = null, IEnumerable<EntityId>? about = null)
        {
            long when = tick ?? _sim.Clock.Tick;
            var known = (about ?? Enumerable.Empty<EntityId>()).Select(_sim.FindCreature).OfType<Creature>().Distinct().ToList();
            var found = new List<Mention>();

            var names = new Dictionary<string, List<Bearer>>();
            void Add(string? name, Bearer bearer)
            {
                if (string.IsNullOrEmpty(name) || text.IndexOf(name!.Substring(1), StringComparison.Ordinal) < 0) return;
                if (!names.TryGetValue(name!, out var bearers)) names[name!] = bearers = new List<Bearer>();
                if (!bearers.Any(b => b.Kind == bearer.Kind && b.Id == bearer.Id)) bearers.Add(bearer);
            }
            foreach (var v in _sim.Settlements.Everywhere) Add(v.Name, new Bearer(MentionKind.Village, v.Id));
            foreach (var a in _sim.Artifacts.Registry.All) Add(a.Name, new Bearer(MentionKind.Artifact, a.Id));
            foreach (var r in _sim.Caravans.Routes) Add(r.Name, new Bearer(MentionKind.Road, Math.Min(r.A, r.B) * 100000 + Math.Max(r.A, r.B)));
            foreach (var g in _sim.Bandits.Gangs.Concat(_sim.Bandits.Broken)) Add(g.Name, new Bearer(MentionKind.Gang, g.Id));
            foreach (var c in _sim.Religion.CultHistory) Add(c.Name, new Bearer(MentionKind.Cult, c.Id));
            foreach (var c in known.Concat(_sim.Everyone))
                if (c.IsNamed && c.RaisedFrom.IsNone && c.BirthTick <= when && text.IndexOf(c.Name, StringComparison.Ordinal) >= 0) Add(NameOf(c), Of(c));
            foreach (var c in known) if (c.Species.IsSapient && names.ContainsKey(c.Name)) Add(c.Name, Of(c)); // some beasts have the first name of a person
            Look();

            // Then those who are only called by their first name: whoever the text is about, their families, and last their neighbours.
            var people = known.Concat(found.Where(m => m.Kind == MentionKind.Person).Select(m => _sim.FindCreature(new EntityId(m.Id))).OfType<Creature>()).Where(c => c.IsNamed && c.RaisedFrom.IsNone).Distinct().ToList();
            var family = people.Where(c => c.Species.IsSapient).SelectMany(Family).Where(k => k.BirthTick <= when).Distinct().ToList();
            names.Clear();
            foreach (var c in people.Concat(family)) Add(c.Name, Of(c));
            Look();
            names.Clear();
            var villages = new HashSet<int>(people.Select(c => c.SettlementId).Concat(found.Where(m => m.Kind == MentionKind.Village).Select(m => m.Id)).Where(v => v != 0));
            foreach (var c in _sim.Creatures.All) if (c.Species.IsSapient && c.RaisedFrom.IsNone && villages.Contains(c.SettlementId) && c.BirthTick <= when) Add(c.Name, Of(c));
            foreach (var name in names.Where(n => n.Value.Count > 1).Select(n => n.Key).ToList()) names.Remove(name); // could be either of them
            Look();
            return found.OrderBy(m => m.Start).ToList();

            void Look()
            {
                foreach (var pair in names.OrderByDescending(n => n.Key.Length).ThenBy(n => n.Key, StringComparer.Ordinal))
                    foreach (int start in Places(text, pair.Key))
                    {
                        int length = pair.Key.Length;
                        if (found.Any(m => start < m.Start + m.Length && m.Start < start + length)) continue;
                        bool isOne = pair.Value[0].Creature != null && pair.Value[0].Creature == pair.Value[pair.Value.Count - 1].Creature;
                        var who = pair.Value.Count == 1 || isOne ? pair.Value[0] : pair.Value.OrderByDescending(b => Likely(b, start, length)).First();
                        if (who.Creature != null) length += Epithet.Match(text, start + length).Length;
                        found.Add(new Mention(who.Kind, who.Id, start, length));
                    }
            }

            float Likely(Bearer b, int start, int length)
            {
                string before = text.Substring(0, start);
                if (!(b.Creature is Creature c)) return 1f;
                if (b.Kind == MentionKind.Beast)
                {
                    // A sword can have the name of a wolf.
                    string kind = c.Species.Name.ToLowerInvariant();
                    return before.EndsWith($" {kind} ", StringComparison.OrdinalIgnoreCase) || string.CompareOrdinal(text, start + length, $" the {kind}", 0, kind.Length + 5) == 0 ? 200f : known.Contains(c) ? 2f : 0f;
                }
                bool isDead = c.DeathTick is long died && died <= when;
                float likely = known.Contains(c) ? 40f - Math.Min(known.IndexOf(c), 9) * 0.1f : 0f;
                if (before.EndsWith("named the child ", StringComparison.Ordinal)) return c.BirthTick;
                if (BornTo.IsMatch(before)) return -c.BirthTick;
                if (Relative.Match(before) is var r && r.Success && found.Any(m => m.Start + m.Length == r.Index && m.Id == b.Id && m.Kind == b.Kind)) return -1f; // nobody is their own father
                likely += (DeadBefore.IsMatch(before) || DeadAfter.IsMatch(text, start + length)) == isDead ? 30f : 0f;
                if (found.Any(m => m.Kind == MentionKind.Person && m.Id == b.Id && m.Start < start)) likely += 5f;
                return likely + (isDead ? 1f - (when - c.DeathTick!.Value) / (when + 1f) : 1f);
            }
        }

        /// <summary>Parents, partners, children, brothers and sisters, alive or dead.</summary>
        private IEnumerable<Creature> Family(Creature c)
        {
            var parents = new[] { c.MotherId, c.FatherId }.Select(_sim.FindCreature).OfType<Creature>().ToList();
            return parents.Concat(c.Children.Append(c.PartnerId).Select(_sim.FindCreature).OfType<Creature>()).Concat(_sim.LostKin(c))
                .Concat(parents.SelectMany(p => p.Children).Where(id => id != c.Id).Select(_sim.FindCreature).OfType<Creature>());
        }

        private static Bearer Of(Creature c) => new Bearer(c.Species.IsSapient ? MentionKind.Person : MentionKind.Beast, c.Id.Value, c);

        private static string NameOf(Creature c) => string.IsNullOrEmpty(c.FamilyName) ? c.Name : c.Name + " " + c.FamilyName;

        /// <summary>Where a name stands in a text as a whole, and not as the first half of somebody else's. "The" may have a capital.</summary>
        private static IEnumerable<int> Places(string text, string name)
        {
            bool isOneWord = name.IndexOf(' ') < 0;
            for (int i = text.IndexOf(name.Substring(1), 1, StringComparison.Ordinal) - 1; i >= 0; i = i + 2 < text.Length ? text.IndexOf(name.Substring(1), i + 2, StringComparison.Ordinal) - 1 : -1)
            {
                int end = i + name.Length;
                if (char.ToUpperInvariant(text[i]) != char.ToUpperInvariant(name[0]) || char.IsUpper(name[0]) && !char.IsUpper(text[i])) continue;
                if (i > 0 && char.IsLetter(text[i - 1]) || end < text.Length && char.IsLetter(text[end])) continue;
                if (isOneWord && end + 1 < text.Length && text[end] == ' ' && char.IsUpper(text[end + 1])) continue;
                yield return i;
            }
        }
    }
}
