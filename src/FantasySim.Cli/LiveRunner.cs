using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation.Api;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.History;
using FantasySim.Simulation.Saving;
using Groundwork.Foundation;
using Groundwork.Saves;

namespace FantasySim.Cli
{
    /// <summary>
    /// Interactive terminal view. Steps the simulation at an adjustable speed, draws the map with a side panel,
    /// and lets you play god through the <see cref="Simulation.Divine.DivineInterventions"/> API.
    /// </summary>
    internal sealed class LiveRunner
    {
        private static readonly int[] HoursPerFrame = { 1, 2, 4, 8, 24, 72, 168 };
        private readonly SaveStore _store;
        private readonly string _saveName;
        private Simulation.Simulation _sim;
        private readonly MapRenderer _renderer = new MapRenderer();
        private readonly Queue<ChronicleEntry> _log = new Queue<ChronicleEntry>();
        private readonly Random _random = new Random();
        private int _speed = 1;
        private bool _paused;
        private int _followed;
        private string _status = "Press f to follow someone. Press ? for help.";
        private bool _help, _lore, _trade, _kinds, _life, _village, _treasure, _inShort;
        private int _treasureId;
        /// <summary>The best stories of this world so far, or null while nobody reads them.</summary>
        private List<LifeStory>? _best;
        /// <summary>The village whose page is open.</summary>
        private int _villageId;
        /// <summary>The first line of a life story or a village page on screen.</summary>
        private int _scroll;
        /// <summary>The name being typed, or null.</summary>
        private string? _search;

        public LiveRunner(Simulation.Simulation sim, SaveStore store, string saveName)
        {
            _store = store;
            _saveName = saveName;
            _sim = sim;
            Watch(sim);
        }

        /// <summary>Shows this world from now on, starting with its latest news.</summary>
        private void Watch(Simulation.Simulation sim)
        {
            _sim = sim;
            _log.Clear();
            foreach (var e in sim.Chronicle.Entries) Log(e);
            sim.Chronicle.EntryAdded += Log;
        }

        private void Log(ChronicleEntry e)
        {
            if (e.Importance < 2) return;
            _log.Enqueue(e);
            while (_log.Count > 200) _log.Dequeue();
        }

        private void Save()
        {
            try { _store.Save(_saveName, _sim); _status = $"Saved as \"{_saveName}\"."; }
            catch (Exception e) when (e is SaveException || e is IOException || e is UnauthorizedAccessException) { _status = "Could not save: " + e.Message; }
        }

        private void Load()
        {
            try
            {
                Watch(_store.Load(_saveName, out bool fromBackup));
                _status = fromBackup ? "The last save is damaged. Back to the one before it." : $"Back to {_sim.Clock}.";
            }
            catch (Exception e) when (e is SaveException || e is IOException || e is UnauthorizedAccessException) { _status = "Could not load: " + e.Message; }
        }

        /// <summary>Runs until the player quits, and returns the world as they left it.</summary>
        public Simulation.Simulation Run()
        {
            Console.Write("\u001b[?1049h\u001b[?25l"); // alternate screen, hide cursor
            Console.OutputEncoding = Encoding.UTF8;
            try
            {
                var frame = Stopwatch.StartNew();
                while (true)
                {
                    if (!HandleInput()) break;
                    if (!_paused && _search == null) _sim.Run(HoursPerFrame[_speed]);
                    Draw();
                    int wait = 80 - (int)frame.ElapsedMilliseconds;
                    if (wait > 0) Thread.Sleep(wait);
                    frame.Restart();
                }
            }
            finally
            {
                Console.Write("\u001b[0m\u001b[?25h\u001b[?1049l");
            }
            Console.WriteLine($"Left the world in {_sim.Clock}. {_sim.Census.Summary()}");
            return _sim;
        }

        private bool HandleInput()
        {
            while (Console.KeyAvailable)
            {
                var key = Console.ReadKey(true);
                if (_search != null) { Type(key); continue; }
                if (_village && NextVillage(key.Key)) continue;
                if (_treasure && NextTreasure(key.Key)) continue;
                if ((_life || _village || _treasure || _best != null) && Scroll(key.Key)) continue;
                var divine = _sim.Divine;
                var target = _sim.FindCreature(new EntityId(_followed));
                switch (char.ToLowerInvariant(key.KeyChar))
                {
                    case 'q': return false;
                    case ' ': _paused = !_paused; break;
                    case '+': case '=': _speed = Math.Min(HoursPerFrame.Length - 1, _speed + 1); break;
                    case '-': _speed = Math.Max(0, _speed - 1); break;
                    case '?': _help = !_help; _lore = _trade = _kinds = _life = _village = _treasure = false; _best = null; break;
                    case 'l': _lore = !_lore; _help = _trade = _kinds = _life = _village = _treasure = false; _best = null; break;
                    case 't': _trade = !_trade; _help = _lore = _kinds = _life = _village = _treasure = false; _best = null; break;
                    case 'e': _kinds = !_kinds; _help = _lore = _trade = _life = _village = _treasure = false; _best = null; break;
                    case 'h':
                        if (_life && _inShort) _inShort = false;
                        else _life = _inShort = !_life && HasLife();
                        _help = _lore = _trade = _kinds = _village = _treasure = false;
                        _best = null;
                        _scroll = 0;
                        break;
                    case 'k':
                        _best = _best == null ? _sim.Lives.Best(8).ToList() : null;
                        _help = _lore = _trade = _kinds = _life = _village = _treasure = false;
                        _scroll = 0;
                        break;
                    case 'i':
                        _village = !_village && HasVillage();
                        _help = _lore = _trade = _kinds = _life = _treasure = false;
                        _best = null;
                        _scroll = 0;
                        break;
                    case 'j':
                        if (_treasure && _inShort) { _inShort = false; _scroll = 0; }
                        else if (_treasure) _treasure = false;
                        else OpenTreasure(_sim.FindCreature(new EntityId(_followed))?.Treasure ?? Treasures().FirstOrDefault());
                        break;
                    case 'n': _search = ""; break;
                    case 'v': Save(); break;
                    case 'z': Load(); return true;
                    case 'f': FollowNext(c => c.Species.IsSapient); break;
                    case 'g': FollowNext(c => !c.Species.IsSapient && !c.Species.Is("rabbit")); break;
                    case 'b': if (target != null) { divine.Bless(target.Id); _status = $"You bless {target.FullName}."; } break;
                    case 's': if (target != null) { divine.Smite(target.Id); _status = $"Lightning strikes {target.FullName}!"; } break;
                    case 'c': if (target != null) { divine.Curse(target.Id); _status = $"You curse {target.FullName}."; } break;
                    case 'p': if (target != null) { divine.Plague(target.Id); _status = $"A sickness takes root in {target.FullName}."; } break;
                    case 'a': AnswerPrayer(); break;
                    case 'r': divine.SendRain(48); _status = "The heavens open."; break;
                    case 'o': divine.Bounty(7); _status = "The land blooms with plenty."; break;
                    case 'm': divine.Famine(14); _status = "Blight withers the fields."; break;
                    case 'w': divine.Wildfire(RandomLand()); _status = "Fire falls from the sky."; break;
                    case 'x':
                        var village = _sim.Settlements.All.OrderByDescending(s => s.Population).FirstOrDefault();
                        if (village != null) { divine.Meteor(village.Center); _status = $"A meteor streaks toward {village.Name}!"; }
                        break;
                    case 'u': divine.Spawn("unicorn", RandomLand(), 2); _status = "Unicorns step out of the mist."; break;
                    case 'd': divine.Spawn("skeleton", RandomLand(), 4); _status = "The dead claw their way up."; break;
                }
            }
            return true;
        }

        private void FollowNext(Func<Simulation.Creatures.Creature, bool> filter)
        {
            var candidates = _sim.Creatures.All.Where(filter).OrderBy(c => c.Id.Value).ToList();
            if (candidates.Count == 0) { _status = "No one to follow."; return; }
            var next = candidates.FirstOrDefault(c => c.Id.Value > _followed) ?? candidates[0];
            Follow(next);
        }

        private void Follow(Creature c)
        {
            _followed = c.Id.Value;
            _scroll = 0;
            _status = c.IsAlive ? $"Following {c.FullName}." : $"{c.FullName} is dead. Press h to read their life.";
        }

        private bool HasPerson() => _sim.FindCreature(new EntityId(_followed))?.Species.IsSapient == true;

        private bool HasLife()
        {
            if (HasPerson()) return true;
            _status = "Follow a person first (f), or find one by name (n).";
            return false;
        }

        /// <summary>Opens the village of the one who is followed, or else the largest.</summary>
        private bool HasVillage()
        {
            var home = _sim.Settlements.Get(_sim.FindCreature(new EntityId(_followed))?.SettlementId ?? 0) ?? _sim.Settlements.All.OrderByDescending(s => s.Population).FirstOrDefault();
            _villageId = home?.Id ?? 0;
            if (home == null) _status = "There are no villages.";
            return home != null;
        }

        private bool NextVillage(ConsoleKey key)
        {
            int by = key switch { ConsoleKey.LeftArrow => -1, ConsoleKey.RightArrow => 1, _ => 0 };
            var all = _sim.Settlements.All.ToList();
            if (by == 0 || all.Count == 0) return false;
            _villageId = all[(all.FindIndex(s => s.Id == _villageId) + by + all.Count) % all.Count].Id;
            _scroll = 0;
            return true;
        }

        /// <summary>The most famous first, as on the lore page.</summary>
        private IEnumerable<Artifact> Treasures() => _sim.Artifacts.Registry.All.OrderByDescending(a => a.Fame);

        private void OpenTreasure(Artifact? a)
        {
            _help = _lore = _trade = _kinds = _life = _village = false;
            _best = null;
            _treasure = _inShort = a != null;
            _treasureId = a?.Id ?? 0;
            _scroll = 0;
            if (a == null) _status = "There are no treasures yet.";
        }

        private bool NextTreasure(ConsoleKey key)
        {
            int by = key switch { ConsoleKey.LeftArrow => -1, ConsoleKey.RightArrow => 1, _ => 0 };
            var all = Treasures().ToList();
            if (by == 0 || all.Count == 0) return false;
            _treasureId = all[(all.FindIndex(a => a.Id == _treasureId) + by + all.Count) % all.Count].Id;
            _scroll = 0;
            return true;
        }

        /// <summary>Takes a key while a name is being typed. The world waits.</summary>
        private void Type(ConsoleKeyInfo key)
        {
            if (key.Key == ConsoleKey.Escape) _search = null;
            else if (key.Key == ConsoleKey.Backspace) _search = _search!.Length == 0 ? null : _search.Substring(0, _search.Length - 1);
            else if (key.Key == ConsoleKey.Enter)
            {
                var found = _sim.Lives.Find(_search!).FirstOrDefault();
                if (found != null) Follow(found);
                else if (_sim.Treasures.Find(_search!).FirstOrDefault() is Artifact a) OpenTreasure(a);
                else _status = "Nobody and nothing by that name.";
                _search = null;
            }
            else if (!char.IsControl(key.KeyChar)) _search += key.KeyChar;
        }

        private bool Scroll(ConsoleKey key)
        {
            int by = key switch { ConsoleKey.UpArrow => -1, ConsoleKey.DownArrow => 1, ConsoleKey.PageUp => -20, ConsoleKey.PageDown => 20, _ => 0 };
            _scroll = Math.Max(0, _scroll + by);
            return by != 0;
        }

        private GridPoint RandomLand()
        {
            var map = _sim.World.Map;
            for (int i = 0; i < 500; i++)
            {
                var p = new GridPoint(_random.Next(map.Width), _random.Next(map.Height));
                if (map.IsWalkable(p) && !map[p].IsWater) return p;
            }
            return new GridPoint(map.Width / 2, map.Height / 2);
        }

        private void Draw()
        {
            var snap = _sim.TakeSnapshot(includeTiles: true);
            var map = _renderer.Render(snap, _followed);
            int panelWidth = Math.Max(20, Console.WindowWidth - snap.Width - 2);
            int rows = Math.Min(Console.WindowHeight - 1, Math.Max(snap.Height, 1) + 8);
            var panel = _search != null ? SearchPanel() : _life ? LifePanel(panelWidth, rows) : _village ? VillagePanel(panelWidth, rows) : _treasure ? TreasurePanel(panelWidth, rows) : _best != null ? BestPanel(_best, panelWidth, rows) : BuildPanel(snap);

            var sb = new StringBuilder();
            sb.Append("\u001b[H");
            for (int y = 0; y < rows; y++)
            {
                if (y < map.Length) sb.Append(map[y]); else sb.Append(' ', snap.Width);
                sb.Append(' ');
                string text = y < panel.Count ? panel[y] : "";
                sb.Append(NameColours.Show(text, true, panelWidth)).Append(' ', Math.Max(0, panelWidth - NameColours.Length(text)));
                sb.Append("\u001b[K\n");
            }
            Console.Write(sb.ToString());
        }

        private List<string> SearchPanel()
        {
            var p = new List<string> { "Find: " + _search + "_", new string('─', 36) };
            var found = _sim.Lives.Find(_search!);
            p.AddRange(found.Take(20).Select(c => $"  {c.FullName}{(c.IsAlive ? $", {(int)c.AgeYears(_sim.Clock)}" : ", dead")}"));
            if (found.Count > 20) p.Add($"  and {found.Count - 20} more");
            var treasures = _sim.Treasures.Find(_search!);
            p.AddRange(treasures.Take(10).Select(a => $"  {a.Name}, {(a.State == ArtifactState.Broken ? "a broken " : "a treasure: ")}{a.Kind.ToString().ToLowerInvariant()}"));
            p.Add(_search == "" ? "Type a part of a name. The dead can be found, and treasures, too." : found.Count + treasures.Count == 0 ? "Nobody and nothing by that name." : "Enter picks the first one. Esc goes back.");
            return p;
        }

        /// <summary>The life of the one who is followed, in short or as a whole.</summary>
        private List<string> LifePanel(int width, int rows)
        {
            var life = _sim.Lives.Of(new EntityId(_followed));
            if (life == null) { _life = false; return new List<string>(); }
            return _inShort ? Page(LifeText.InShort(life, _sim.Names, width), rows, "h: the whole life.") : Page(LifeText.Wrapped(life, _sim.Names, width), rows, "h closes the book.");
        }

        private List<string> TreasurePanel(int width, int rows)
        {
            var story = _sim.Treasures.Of(_treasureId);
            if (story == null) { _treasure = false; return new List<string>(); }
            return Page(ArtifactText.Wrapped(story, _sim.Names, width, _inShort), rows, "Left, right: next treasure. " + (_inShort ? "j: all of it." : "j: close."));
        }

        private List<string> BestPanel(List<LifeStory> best, int width, int rows)
            => Page(best.Count == 0 ? new List<string> { "Nobody has a story to tell yet." } : best.SelectMany(life => LifeText.InShort(life, _sim.Names, width).Append("")).ToList(), rows, "k: close.");

        /// <summary>Who leads a village, and who resents whom there.</summary>
        private List<string> VillagePanel(int width, int rows)
        {
            var page = _sim.Grudges.Of(_villageId);
            if (page == null) { _village = false; _status = "That village is gone."; return new List<string>(); }
            return Page(VillageText.Wrapped(page, _sim.Names, width), rows, "Left, right: next village. i: close.");
        }

        private List<string> Page(List<string> lines, int rows, string keys)
        {
            int room = Math.Max(1, rows - 2);
            _scroll = Math.Min(_scroll, Math.Max(0, lines.Count - room));
            var p = lines.Skip(_scroll).Take(room).ToList();
            p.Add(new string('─', 36));
            p.Add($"{_sim.Clock}. {(lines.Count <= room ? "" : "Up, down: scroll. ")}{keys}");
            return p;
        }

        private List<string> BuildPanel(SimulationSnapshot snap)
        {
            var p = new List<string>();
            p.Add($"{snap.Date}  {snap.Weather}");
            p.Add($"Speed {HoursPerFrame[_speed]}h/frame{(_paused ? "  [PAUSED]" : "")}");
            p.Add(new string('─', 36));
            var people = snap.Population.Where(k => snap.Creatures.Any(c => c.Species == k.Key && c.IsSapient)).OrderByDescending(k => k.Value);
            var beasts = snap.Population.Where(k => !people.Any(pp => pp.Key == k.Key)).OrderByDescending(k => k.Value);
            p.Add("Peoples: " + string.Join(" ", people.Select(k => $"{k.Key} {k.Value}")));
            p.Add("Beasts:  " + string.Join(" ", beasts.Select(k => $"{k.Key} {k.Value}")));
            p.Add($"Villages ({snap.Settlements.Count}):");
            foreach (var s in snap.Settlements.OrderByDescending(s => s.Population).Take(6))
                p.Add($"  {s.Name} ({s.Species}) pop {s.Population}, food {s.StoredFood:0}, {Mood(s)}{(s.Rite != null ? $" [{s.Rite}]" : "")}");
            if (snap.Cults.Count > 0)
            {
                p.Add($"Cults ({snap.Cults.Count}):");
                foreach (var k in snap.Cults.Take(4)) p.Add($"  {(k.Stance == "Worship" ? '+' : '-')} {k.Name}, {k.Members} strong");
            }
            foreach (var w in snap.Wars.Where(w => w.Outcome == "Ongoing").Take(3))
            {
                var band = snap.Warbands.FirstOrDefault(b => b.WarId == w.Id);
                p.Add($"War: {w.AttackerName} against {w.DefenderName}, {w.AttackerVictories}:{w.DefenderVictories}{(band == null ? "" : $" ({band.MemberIds.Count} {band.Phase.ToLowerInvariant()})")}");
            }
            if (snap.Prayers.Count > 0)
                p.Add("Prayers (a answers): " + string.Join(", ", snap.Prayers.Take(3).Select(x => $"{x.SettlementName} for {x.Kind.ToLowerInvariant()}")));
            p.Add(new string('─', 36));

            if (_help)
            {
                p.AddRange(Options.Usage.Split('\n').SkipWhile(l => !l.StartsWith("Live")).Select(l => l.TrimEnd()));
            }
            else if (_lore) AddLore(p, snap);
            else if (_trade) AddTrade(p, snap);
            else if (_kinds) AddKinds(p, snap);
            else
            {
                var c = snap.Creatures.FirstOrDefault(x => x.Id == _followed);
                if (c != null) AddCreature(p, c, snap);
                else p.Add(_followed == 0 ? "No one followed." : HasPerson() ? "The one you followed is gone. Press h to read their life." : "The one you followed is gone.");
            }

            p.Add(new string('─', 36));
            p.Add(_status);
            p.Add("Chronicle:");
            foreach (var line in _log.Select(e => $"[{e.Date}] {NameColours.Mark(e.Text, e.Mentions)}").Reverse().Take(Math.Max(3, snap.Height - p.Count)))
                p.Add(" " + line);
            return p;
        }

        private static void AddCreature(List<string> p, CreatureSnapshot c, SimulationSnapshot snap)
        {
            p.Add($"{c.Name}");
            p.Add($"  {c.Sex} {c.Species}, age {c.Age:0.0}, {c.Calling} lvl {c.Level}, gen {c.Generation}");
            p.Add($"  {c.Temperament}");
            p.Add($"  HP {c.HitPoints:0}/{c.MaxHitPoints}  mana {c.Mana:0}");
            string[] abil = { "STR", "DEX", "CON", "INT", "WIS", "CHA" };
            p.Add("  " + string.Join(" ", c.Abilities.Select((v, i) => $"{abil[i]} {v}")));
            var treasure = snap.Artifacts.FirstOrDefault(a => a.Id == c.ArtifactId && c.ArtifactId != 0);
            if (treasure != null) p.Add($"  Carries {treasure.Name} ({treasure.Kind.ToLowerInvariant()}): {treasure.History[treasure.History.Count - 1].Text}");
            if (treasure?.Lends != null) p.Add($"    It lends them {treasure.Lending} {treasure.Lends.ToLowerInvariant()}");
            if (treasure?.Magic != null) p.Add($"    It {treasure.MagicEffect}{(treasure.IsMagicKnown ? "" : " (nobody knows)")}");
            var obsession = snap.Artifacts.FirstOrDefault(a => a.Id == c.ObsessionId && c.Obsession >= 0.35f);
            if (obsession != null) p.Add($"  {(c.Obsession >= 1f ? "Mad with longing for" : "Cannot stop thinking about")} {obsession.Name}");
            if (c.Wants != null) p.Add($"  Wants {c.Wants}");
            if (c.Plan != null) p.Add($"    {c.Plan}");
            p.Add($"  Doing: {c.Activity}{(c.Behaviour != null ? $" ({c.Behaviour})" : "")}");
            var needs = c.Needs.Select(n => $"{n.Key,-7}{Bar(n.Value)}").ToList();
            for (int i = 0; i < needs.Count; i += 3)
                p.Add((i == 0 ? "  Needs: " : "         ") + string.Join("  ", needs.Skip(i).Take(3)));
            if (c.Status.Count > 0) p.Add("  Status: " + string.Join(", ", c.Status));
            var village = snap.Settlements.FirstOrDefault(s => s.Id == c.SettlementId);
            if (village != null)
            {
                p.Add($"  Lives in {village.Name}{(c.WarbandId != 0 ? ", away at war" : c.CaravanId != 0 ? ", away with a caravan" : "")}");
                if (village.Economy?.Speciality != null) p.Add($"    known for its {(village.Economy.Speciality == "food" ? "fishing" : village.Economy.Speciality)}");
                foreach (var line in Dealings(village, snap).Take(4)) p.Add("    " + line);
            }
            var gang = snap.Gangs.FirstOrDefault(g => g.Id == c.GangId);
            if (gang != null) p.Add($"  Robs caravans with {gang.Name}");
            if (c.IsSapient)
            {
                var cult = snap.Cults.FirstOrDefault(k => k.Id == c.CultId);
                p.Add($"  Faith {Bar(c.Faith)}  {Feeling(c)}{(cult == null ? "" : $", {(cult.ProphetId == c.Id ? "prophet" : "follower")} of {cult.Name}")}");
                if (village != null && village.Traditions.Count > 0)
                {
                    p.Add($"  In {village.Name} they:");
                    foreach (var t in village.Traditions.Take(5)) p.Add("    " + t.Description);
                }
            }
            var partner = snap.Creatures.FirstOrDefault(x => x.Id == c.PartnerId && c.PartnerId != 0);
            if (partner != null) p.Add($"  Partner: {partner.Name}");
            foreach (var line in c.Unfinished.Take(4)) p.Add("  " + line);
        }

        /// <summary>The current age, the famous things and the tales people tell.</summary>
        private void AddLore(List<string> p, SimulationSnapshot snap)
        {
            var ages = _sim.Saga.Tell();
            p.Add("Ages: " + string.Join(", ", ages.Skip(Math.Max(0, ages.Count - 3)).Select(e => e.ToString())));
            p.Add("Treasures:");
            foreach (var a in snap.Artifacts.Take(8))
            {
                string? village = snap.Settlements.FirstOrDefault(s => s.Id == a.SettlementId)?.Name;
                string where = a.State switch
                {
                    "Held" => $"{a.HolderName}{(village == null ? "" : " of " + village)}",
                    "Enshrined" => $"kept in {village}",
                    "Buried" => "in a grave",
                    "Broken" => "broken",
                    _ => "lost",
                };
                string? claimant = snap.Settlements.FirstOrDefault(s => s.Id == a.ClaimantId)?.Name;
                p.Add($"  {a.Name}: {where}{(claimant == null || a.ClaimantId == a.SettlementId ? "" : $", claimed by {claimant}")}{(a.IsMagicKnown ? " *" : "")}");
            }
            if (snap.Artifacts.Take(8).Any(a => a.IsMagicKnown)) p.Add("  (* known to be magical)");
            if (snap.Artifacts.Count > 0) p.Add("  (j tells the story of each)");
            p.Add("Tales:");
            foreach (var t in snap.Tales.Take(6)) p.Add($"  {t.Told}{(t.Told == t.Truth ? "" : " (not quite true)")}");
        }

        /// <summary>What each village makes and lacks, who is on the road, and who is waiting for them there.</summary>
        private static void AddTrade(List<string> p, SimulationSnapshot snap)
        {
            string Village(int id) => snap.Settlements.FirstOrDefault(s => s.Id == id)?.Name ?? "a ruined village";
            p.Add("Prices (1.0 is normal):");
            var goods = snap.Settlements.Select(s => s.Economy).FirstOrDefault(e => e != null)?.Goods.Select(g => g.Good).ToList() ?? new List<string>();
            p.Add($"  {"",-14}" + string.Concat(goods.Select(g => $"{g,-8}")));
            foreach (var s in snap.Settlements.Where(s => s.Economy != null && s.Population >= 5).OrderByDescending(s => s.Population).Take(7))
                p.Add($"  {s.Name,-14}" + string.Concat(s.Economy!.Goods.Select(g => $"{g.Dearness:0.0}{(g.Good == s.Economy.Speciality ? "*" : ""),-5}")));
            p.Add("  (* what a village is known for)");
            p.Add($"On the road ({snap.Caravans.Count}):");
            foreach (var c in snap.Caravans.Take(5))
                p.Add($"  {Village(c.HomeId)} {(c.Phase == "Homebound" ? "back from" : "to")} {Village(c.HostId)}: {(c.Cargo.Count == 0 ? "empty-handed" : string.Join(", ", c.Cargo.Where(g => g.Value >= 0.5f).Select(g => $"{g.Value:0} {g.Key}")))}{(c.UnderAttack ? " [UNDER ATTACK]" : c.IsRelief ? " [gift]" : "")}");
            p.Add("Routes:");
            foreach (var r in snap.Routes.Take(6))
                p.Add($"  {(r.Name == null ? "" : r.Name + ": ")}{Village(r.SettlementA)} - {Village(r.SettlementB)}, {r.Trips} trips{(r.Danger > 0.5f ? ", dangerous" : "")}");
            foreach (var g in snap.Gangs) p.Add($"Robbers: {g.Name}, {g.MemberIds.Count} strong, led by {g.LeaderName}{(g.Robberies == 0 ? "" : $", robberies: {g.Robberies}")}");
        }

        /// <summary>The family tree of every kind that has changed, and what is changing the villages now.</summary>
        private static void AddKinds(List<string> p, SimulationSnapshot snap)
        {
            p.Add("Family tree:");
            var changed = snap.Kinds.Where(k => k.ParentId == null && snap.Kinds.Any(c => c.ParentId == k.Id)).OrderByDescending(k => k.IsSapient).ToList();
            if (changed.Count == 0) p.Add("  every kind is still as it was in the beginning");
            foreach (var k in changed) AddBranch(p, snap, k, 1);
            p.Add("The land is shaping the children of:");
            foreach (var s in snap.Settlements.Where(s => s.ShapedBy.Count > 0).OrderByDescending(s => s.Population).Take(8))
                p.Add($"  {s.Name} ({s.Species}): {string.Join(", ", s.ShapedBy)}");
        }

        private static void AddBranch(List<string> p, SimulationSnapshot snap, KindSnapshot k, int depth)
        {
            string indent = new string(' ', depth * 2);
            p.Add($"{indent}{k.Plural} {(k.Population == 0 ? "(gone)" : k.Population.ToString())}{(k.SinceYear == 0 ? "" : $", year {k.SinceYear}{(k.Homeland == null ? "" : ", from " + k.Homeland)}")}");
            if (k.IsSapient)
            {
                string[] names = { "STR", "DEX", "CON", "INT", "WIS", "CHA" };
                p.Add($"{indent}  " + string.Join(" ", k.Abilities.Select((v, i) => $"{names[i]} {v}")));
            }
            foreach (var c in snap.Kinds.Where(c => c.ParentId == k.Id)) AddBranch(p, snap, c, depth + 1);
        }

        /// <summary>How a village stands with its neighbours, in words. Uneventful relations are left out.</summary>
        private static IEnumerable<string> Dealings(SettlementSnapshot s, SimulationSnapshot snap)
        {
            foreach (var r in snap.Relations.Where(r => r.SettlementA == s.Id || r.SettlementB == s.Id))
            {
                bool isA = r.SettlementA == s.Id;
                string? other = snap.Settlements.FirstOrDefault(x => x.Id == (isA ? r.SettlementB : r.SettlementA))?.Name;
                if (other == null) continue;
                float grudge = isA ? r.GrudgeOfA : r.GrudgeOfB;
                string? stance = r.Pact switch
                {
                    "War" => "at war with ",
                    "Alliance" => "allied with ",
                    "Truce" => "at truce with ",
                    "Tribute" => r.TributaryId == s.Id ? "pays tribute to " : "takes tribute from ",
                    _ => grudge > 20f ? "resents " : null,
                };
                if (stance != null) yield return stance + other + (grudge <= 20f ? "" : $"{(r.Pact == "War" || r.Pact == "None" ? " over " : ", still bitter about ")}{(isA ? r.ReasonOfA : r.ReasonOfB)}");
            }
        }

        private static string Mood(SettlementSnapshot s)
            => s.Worship > 0.3f && s.Worship > s.Defiance ? "devout" : s.Defiance > 0.2f ? "rebellious" : s.Worship > 0.12f ? "pious" : "worldly";

        private static string Feeling(CreatureSnapshot c)
            => c.Devotion > 0.5f ? "adores the gods" : c.Devotion > 0.15f ? "trusts the gods" : c.Devotion > -0.15f ? "unsure of the gods"
             : c.Devotion > -0.5f ? "resents the gods" : "hates the gods";

        /// <summary>Answers the loudest prayer with whichever power fits it.</summary>
        private void AnswerPrayer()
        {
            var prayer = _sim.Religion.Prayers.OrderByDescending(p => p.Voices).FirstOrDefault();
            var village = prayer == null ? null : _sim.Settlements.Get(prayer.CommunityId);
            if (prayer == null || village == null) { _status = "No one is praying for anything."; return; }
            var divine = _sim.Divine;
            _status = $"You answer the prayers of {village.Name} for {Prayer.Describe(prayer.Kind)}.";
            switch (prayer.Kind)
            {
                case PrayerKind.Rain: divine.SendRain(48); break;
                case PrayerKind.Food: divine.Bounty(7); break;
                case PrayerKind.Healing:
                    var sick = _sim.Creatures.All.FirstOrDefault(c => c.SettlementId == village.Id && c.Status.Has(StatusKind.Diseased));
                    if (sick != null) divine.Bless(sick.Id); else _status = $"The sick of {village.Name} are already well.";
                    break;
                case PrayerKind.Protection:
                    var beast = _sim.Creatures.All.Where(c => (c.Species.IsPredator || c.IsUndead) && !c.Species.IsSapient && c.Position.StepsTo(village.Center) <= 20)
                        .OrderBy(c => c.Position.StepsTo(village.Center)).FirstOrDefault();
                    if (beast != null) divine.Smite(beast.Id); else _status = $"You find nothing near {village.Name} to strike.";
                    break;
            }
        }

        private static string Bar(float v)
        {
            int n = (int)Math.Round(Math.Clamp(v, 0f, 1f) * 5);
            return new string('█', n) + new string('·', 5 - n);
        }
    }
}
