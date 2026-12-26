# FantasySim

A self-contained C# simulation of a living fantasy world. Autonomous creatures with needs, D&D-style stats,
genes, personalities and magic try to survive, raise families, build villages, hunt, feud and pray, while
the world around them grows, burns, rains and freezes. Nothing is scripted: history comes out of the rules.

The engine is a plain library with no UI dependency, in the same spirit as Dwarf Fortress. A terminal runner
ships with it; a Unity (or any other) front end reads the same public snapshot API and sends god commands.

```
dotnet run --project src/FantasySim.Cli -c Release              # live map
dotnet run --project src/FantasySim.Cli -c Release -- --headless --years 50 --seed 7 --save old-world
dotnet run --project src/FantasySim.Cli -c Release -- --load old-world
dotnet run --project src/FantasySim.Cli -c Release -- --headless --years 12 --seed 42 --life Merac
dotnet run --project src/FantasySim.Cli -c Release -- --headless --years 12 --seed 42 --highlights 5
dotnet run --project src/FantasySim.Cli -c Release -- --headless --years 12 --seed 42 --artefact "Hollow Crown"
dotnet test
```

Live mode wants a terminal about 140×56. Keys: `space` pause, `+`/`-` speed, `f` follow the next person,
`n` find someone by name, `h` read the life of whoever you follow in short, and `h` again for the whole of it, `k` the best stories of this world so far, `j` the story of an artefact in short, and `j` again for the whole of it (left and right for the next one, and `n` finds them by name too), `i` see who leads their village and who resents whom, `g` follow a beast, `b`/`s`/`c`/`p` bless, smite, curse or plague whoever you follow, `r` rain, `o` bounty,
`m` famine, `w` wildfire, `x` meteor on the biggest village, `u` unicorns, `d` raise skeletons, `a` answer the
loudest prayer, `l` lore (ages, treasures and tales), `t` trade (prices, caravans, roads and robbers), `e` evolution (the family tree of peoples and beasts),
`v` save, `z` go back to the last save, `?` help, `q` quit.

**[Read the devlog](https://progklb.github.io/fantasy-sim/)** to see how the simulation has grown, one version at a time. It lives in
[`devlog/`](devlog/README.md).

**[Read the game design](docs/design/game-design.md)** for what the game is meant to become. Next to it is a spreadsheet with everything that
people and the player can do today, and the ideas for what comes next.

## Architecture

Every library targets **netstandard2.1 / C# 9** so it drops straight into Unity. Each lower layer stands alone
and knows nothing about the layers above it, so you can lift any of them into another game.

```
FantasySim.Core       SimClock (hours/days/seasons), ids, what counts as an event
FantasySim.Stats      Six ability scores, skills with XP
FantasySim.Needs      The needs that creatures have, from hunger to company
FantasySim.Magic      Mana pools, spell definitions, spellbooks with cooldowns, casting rolls
FantasySim.Beliefs    Customs, folk culture, personal faith, cults and prayers
FantasySim.Diplomacy  Trust, grudges, pacts, wars and the judgement of rulers
FantasySim.Economy    Goods, markets with prices from supply and need, barter, craft mastery, shared land
FantasySim.Evolution  Adaptation to surroundings, family trees of kinds
FantasySim.Legends    Named artifacts, tales that grow in the telling, history divided into ages
FantasySim.World      Terrain generation, rivers, caves, ley lines, flora, weather, fire, structures
FantasySim.Simulation Creatures, species, behaviours, combat, society, settlements, history, divine API
FantasySim.Cli        Terminal front end (reads only the public snapshot API)
```

The rest comes from [Groundwork](https://github.com/progklb/groundwork), a library shared with other games. It is a submodule in
`shared/groundwork`, so run `git submodule update --init` after cloning.

```
Groundwork.Foundation Seeded random numbers (xoshiro128**, forkable), GridPoint, OrderedMap, value noise
Groundwork.Saves      Save files for any game: whole object graphs, named saves, backups, upgrades of old saves
Groundwork.UtilityAI  Generic utility AI: considerations, response curves, compensation, momentum
Groundwork.Genetics   Diploid genes with dominance modes, crossover, mutation, genetic distance, gene pools
Groundwork.Needs      Need definitions, decay, urgency curves, harm when critical
Groundwork.Dice       Dice notation, 4d6-drop-lowest, d20 checks
Groundwork.Events     The event bus
Groundwork.Pathfinding A* over the tile map
Groundwork.Names      Names from rules, and a book of the ones already taken
```

The utility AI is generic over a context type, so the same brain drives a goblin here or a shopkeeper in another game.

## How the world works

**Time.** One `Step()` is one hour. Seasons are 7 days by default (configurable) and drive temperature,
plant growth and weather odds.

**Creatures** are built from a species template plus individual variation:
- Ability scores (STR DEX CON INT WIS CHA) rolled 4d6-drop-lowest on top of racial bases.
- A genome (size, speed, vigour, fertility, longevity, magic gift…) inherited from both parents with mutation.
- A personality (aggression, bravery, sociability, curiosity, industry, altruism, libido), set by its genes.
- A calling chosen from their stats on coming of age: commoner, warrior, ranger, rogue, wizard, cleric, druid,
  bard or necromancer. Callings change behaviour weights, unlock spells and level up with experience.

**Needs**: hunger, thirst, rest, warmth, social, libido and safety. They decay at different speeds and hurt
when critical. Warmth depends on felt temperature (weather, season, shelter, campfires, huddling).

**Decisions** use utility AI. Each behaviour scores itself from considerations (how hungry, how dark, how
brave, is food known…) and the brain picks the best, with momentum to stop dithering and a cooldown after
failure so nobody tries the impossible forever. Behaviours include forage, hunt, scavenge, drink, sleep,
seek warmth, gather wood, build, store food, steal, socialise, court, share food, follow, flee, attack,
heal, explore, cast spells, join a village, celebrate, pray, preach, desecrate shrines, work for the village, travel with a caravan, lie in wait for one, march to war and go looking for lost treasures.

**Society.** Creatures remember each other. Opinions rise through talk, gifts and shared danger and fall
through theft and violence. Couples bond and set up home; homeless people build huts; huts cluster into
villages with leaders, longhouses, farms, wells, shrines, smithies, markets and wizard towers. Racial attitudes (elves and orcs,
dwarves and goblins…) colour every meeting, and mixed couples can have half-elf and half-orc children.

**Culture.** Customs live in people. A village's culture is whatever its residents hold in common: food taboos,
one calling honoured above the rest, yearly rites (harvest feast, midwinter vigil, spring dance, day of the dead,
trial of youth) and virtues (hospitality, thrift, valour). Children inherit them, newcomers absorb them, and events
plant new ones: after a plague a village may swear off whatever it ate last. Customs change behaviour, from what
people hunt to who leads them and which calling the young choose.

**Religion.** Everyone has *faith* (how sure they are that the gods exist) and *devotion* (from hatred to love).
People judge each divine act by whom it helped or hurt, so smiting a troll near a village wins friends and smiting
a neighbour makes enemies. Villages in trouble pray for food, rain, healing or protection. Answering counts for more than an
unasked gift, and silence is remembered. The passionate become prophets and found cults that worship or defy the
gods, rebels tear down shrines, killing a prophet makes a martyr, and a divided village may split in two.

**Trade.** Each village keeps a common store of food, timber, ore, tools, herbs and furs. A price is only the balance between what
is there and what is needed. People do the work that is worth most, at home or to a neighbour, and practice makes the village
better at it, so geography and talent slowly turn villages into specialists (dwarves mine and forge, elves gather herbs).
Caravans barter one village's plenty for another's. Their feet wear roads into the land, the roads draw robbers, and a
neighbour's hard winter shows who is a friend.

**Village life.** Every season a village follows whoever stands highest there: `Settlements.Standings` says who that is and why (renown,
experience, charm, age, custom, or the treasure they carry). `VillageStories` remembers what comes of it: who had to make way and
resents it, who fed whom in a hungry year and who refused, and who stays away from the feast because of someone else. Villages act on
it, too. Those who were refused food are less willing to send any, even years later. People leave over each other as well: a quarrel, a refusal
or a lost leadership can make someone move away with their friends, or found a village of their own. A village can also send someone away
for a killing, for stealing again and again, or for breaking a taboo. `VillageDepartures` tells both, and what comes of them years later.

**News.** A village only knows what somebody has told it. Traders, settlers and people who move house bring news of killings, thefts, robberies and
armies of the dead, and of those who killed a troll or fed a starving village. A village sends a villain away or refuses to take them in, welcomes a hero, and
is wary of a neighbour with a murderer for a leader. Friends keep quiet, and it costs them when it comes out. The `RumourSystem` keeps what each village has heard,
from whom and how often it was passed on: `sim.Rumours.KnownIn(village)`. News is nearly always right, unlike tales, which are meant to grow.

**Evolving species.** Newborns inherit their parents' genes, and the land pulls those genes a little: cold favours thick blood,
hills favour strong backs, years of war favour hot tempers. Where people stay and marry among themselves the changes add up,
and after a generation or so the village may be a people of its own, such as the Frost Goblins, with a name, stats and a place in
the family tree. Real evolution would take far longer. Here the pull is strong on purpose, so that it happens within a story.

**War and diplomacy.** Neighbouring villages build trust through kinship, shared customs, marriages and common enemies,
and hold grudges over killings, thefts, schisms and quarrels. The quarrels are real: the simulation records who uses which land, so a
fight over fishing waters starts because two villages fish the same shore. Each leader weighs these by temperament and may swear an
alliance, demand tribute, declare war or betray a friend. Allies are called to help, and not all of them come. At war,
the ablest villagers muster behind a captain, march and raid. The defenders decide together whether to stand or
run. Winners carry food home, wars end in truce or tribute, and tributaries nurse their anger until they dare refuse.
`WarStories` remembers who stood where in every battle, and tells what it did to them: who ran, who was spared, who was waited for at
the gate, and what became of all that years later.

**Legends and artifacts.** A weapon that does a great deed is given a name, and master smiths make things worth naming.
Each one remembers every hand it passed through. Artifacts are inherited, looted from the dead, stolen, buried and lost.
`sim.Treasures.Find("Hollow Crown")` and `Of(id)` tell the whole story of one (`ArtifactStory`): what it is, everyone who had it and from when to when,
what happened around it with the highlights marked, and where it is today.
Bold people set out to find them, thieves plot to take them, and a village never forgets what was taken from it, so a lost
sword can start a war. Some are magical: they lend years, love or fame that must be paid back when they are lost, change their
shape, or drive their bearer mad. The `EnchantmentSystem` holds all of that, and `EnchantmentMoments.cs` the moments when it changes
someone's life. Great deeds become tales. The `DeedKeeper` records what
really happened, how and why, and the `TaleSystem` spreads the story between villages, where the numbers grow and the reason gets
twisted. Heroes mind how they are spoken of. The `SagaKeeper` divides the whole history into named ages and tells each one in a paragraph.

**Families.** Births, marriages, affairs and deaths leave loose ends: a child who looks like the neighbour, a father who
stayed away from the wedding, a daughter who learned the name of a killer. `LooseEnds` keeps them, and `FamilyStories` comes
back to them, often years later, when the child is grown or the father is old. What people do about it depends on who they
are. Some take revenge, and some find that they have the wrong house. Nobody works, fights, marries or has children before
18, whatever their people.

**Ambitions.** A few people in every village want more from life than the next meal: to lead the village, to be the greatest wizard
alive, to raise an army of the dead, to kill the beast that took their sister, or to find a treasure from an old song. Kind people want something for others: food for a
starving village, peace between two leaders, or a home for someone who has none. News from elsewhere often makes them set out. Every ambition has
a cause that is really there, and starts a plan. The plan is not written beforehand. Whenever a step is over, they look at what still
stands in their way and choose the next one: study, find a teacher, pay for a staff that makes them cleverer, win over the neighbours,
gather companions, ask a leader for food or for peace, steal what they were refused, or take a village by force. Plans take years, and many fail. The six abilities grow with training, slowly and only so
far, and a treasure can lend more. The `AmbitionSystem` keeps the ambitions and does the steps, `PursueBehaviour` gives people the time
to work on them, and the `AmbitionTeller` puts them into words: `sim.Ambitions.Of(person)`.

**Ecology.** Plants grow by season and moisture and spread seeds. Grazers, predators and scavengers form food
chains that boom and bust. Lightning and campfires start wildfires. Plague breaks out in crowded villages.
Trolls turn to stone in sunlight, so they hunt at night; villagers band together to drive them off.

**Dragons.** A dragon sleeps in a cave on a hoard of old treasures, and many worlds never see it awake. It wakes up by itself one day, or because
someone stole from it, and then it comes at night, every few weeks: it burns houses, takes food and treasure, and starts with the village of the thief.
A leader can pay it to stay away, and the village that is raided instead will not forget who paid. Whoever wants to kill it needs to find out where its weak spot is
first, and enough people who come along, from every village that has lost houses. The gold can make peace between villages, or a new quarrel. If nobody
kills it, it goes back to sleep after a few years. The `DragonSystem` keeps what each dragon is up to (`sim.Dragons.Of(dragon)`), and `sim.Lives.Find` knows dragons too, once they have been seen.

**Lives.** Every line of the chronicle knows who had a part in it. The `Biographer` turns that into the story of one person, from
childhood to what was said about them after they died: `sim.Lives.Of(id)`, or `sim.Lives.Find("Celndil")` to look for someone.

**Highlights.** `life.Highlights` tells a life in at most eight moments, and `sim.Lives.Best(5)` picks the lives that make the best stories. The
`HighlightFinder` weighs every moment: how rare it is in this world, whether it turns a life around, whose moment it was, and whether it has to do
with those already picked (the same enemy, partner or treasure). A new kind of event needs no entry there, because rarity is counted. Add it to `Turns` if it
changes the course of a life. Highlights are worked out when somebody asks, so they can change while a person lives.

**Names.** Every line also knows what the names in it stand for: `entry.Mentions` has the place of each name in the text, its kind (person,
beast, village, artifact, road, gang or cult) and its id, so a front end can highlight it and explain it. `LifeEvent.Mentions` does the
same for a life, `WhyMentions` for the reasons, and `sim.Names.In(text)` for any other text. Two people can share a name, and then the one
that the line is about is meant.

**Grudges.** Everyone remembers the worst that somebody has done to them (`Relationship.Worst`). The `GrudgeReader` puts that together with
the loose ends and the chronicle, and says who resents whom in a village, why, who would lead it next, and what somebody there does not
know yet: `sim.Grudges.Of(villageId)`.

**History.** The `Chronicle` records notable events in plain English (births of gifted children, feats that
earn epithets like "the Wolfslayer", village foundings and abandonments, extinctions, divine acts). The
`Census` keeps yearly population, births and causes of death. The `FightRecorder` works out what fights between people, and with beasts, were about,
and the chronicle asks it when someone is killed. It only listens: `SimulationConfig.ExplainFights = false` turns it off, and the world
goes the same way. The `MotiveFinder` does the same for alliances, couples, thefts, new villages and callings (`ExplainMotives`).

**Self-balancing.** Density-dependent fertility, carrying capacity through food, predator pressure, disease,
migration when a species falls below a viable population, and caps on apex creatures keep the world running
for decades without hand-holding. Different seeds still play out very differently.

## How stories connect to the core

```mermaid
flowchart TD
    core["<b>Core</b><br/>people, fights, villages, war, trade, faith"]
    events(["Events"])
    influence{{"IStoryInfluence"}}
    stories["<b>Story systems</b><br/>families, wars, villages"]
    fights["Fight recorder<br/>and motive finder"]
    chronicle["Chronicle"]
    lives["Lives"]

    core -->|announces what happens| events
    events --> stories
    stories -->|add their moments| events
    events -->|every blow, gift and journey| fights
    events -->|what is worth telling| chronicle
    chronicle <-->|why did this happen?| fights
    chronicle --> lives
    core <-->|will they fight?| influence
    influence <--> stories
    stories -->|opinions, revenge| core
```

The core announces what happens and knows nothing about the stories. When the past should have a say in what it decides, it asks
`IStoryInfluence`, and `NoStories` has the plain answer to each question. They can be switched off like any other
system. To let stories influence something new, add a question to the interface: `StoryBoundaryTests` fails if the core calls a story class.
Treasures are things in the world, so the core does use `Artifacts`.

## Switching systems off, and tuning them

A world can leave out any of these: culture, religion, diplomacy, war, trade, bandits, artifacts, enchantments, spells, tales, evolution,
plagues, migration, ambitions, rumours, dragons, and the stories about families, wars and villages. The rest carries on without it. A system that needs another one is
left out with it: without trade there are no robbers. Each system also has a few knobs, the numbers that are most worth changing.

```
dotnet run --project src/FantasySim.Cli -c Release -- --seed 42 --without war,plagues
dotnet run --project src/FantasySim.Cli -c Release -- --write-settings my-world.txt
dotnet run --project src/FantasySim.Cli -c Release -- --seed 42 --settings my-world.txt
```

The file explains itself, and only needs the lines you want to change:

```
[war]
on = no

[enchantments]
# The chance that a new treasure is magical. (0 to 1)
chance = 1
```

In code, these are `SimulationConfig.Systems` and `SimulationConfig.Tuning`, and `SettingsFile` reads and writes the file. The systems are
chosen when a world is made, so changing them means starting a new one. The knobs also work in a world that is already running. A world
with other settings is a different world, also with the same seed.

## How stories are told

Players should come away with stories that nobody else has. Everything the player reads has a true cause in the simulation, names people
and says what they are to each other, and leaves something changed that can come back years later. The full rules, with examples, are in
[AGENTS.md](AGENTS.md#how-stories-are-told).

## Using it from code (and Unity)

```csharp
var sim = Simulation.Create(SimulationConfig.Default(seed: 42));

sim.Chronicle.EntryAdded += e => Debug.Log(e);       // stream history
sim.Events.Subscribe<CreatureDiedEvent>(e => ...);   // or react to raw events

void Update()                                          // e.g. a MonoBehaviour
{
    sim.Run(hoursThisFrame);
    var snap = sim.TakeSnapshot(includeTiles: first);  // plain data: creatures, structures, villages, tiles
    view.Render(snap);
}

// Play god: commands are queued and applied at the start of the next step, so they are safe from any thread.
sim.Divine.Bless(id);  sim.Divine.Smite(id);  sim.Divine.Meteor(point);  sim.Divine.SendRain(48);
sim.Divine.Bounty(7);  sim.Divine.Famine(14); sim.Divine.Spawn("unicorn", point, 2);
foreach (var w in sim.Diplomacy.Ledger.Wars) { /* who is fighting, and why */ }
foreach (var g in sim.Trade.Of(villageId).Market.Goods) { /* stock, price and mastery of each good */ }
foreach (var k in sim.Evolution.NewKinds) { /* kind, what shaped it, where and when */ }
foreach (var age in sim.Saga.Tell()) { /* age.Title, age.FromYear, age.Tell() */ }
foreach (var p in sim.Religion.Prayers) { /* what people are asking you for */ }
sim.Divine.Custom(s => /* anything */);
```

### Saving

```csharp
var saves = WorldSave.DefaultStore();                  // or new SaveStore(folder, WorldSave.Game)
saves.Save("before the war", sim);
foreach (var s in saves.List()) { /* s.Name, s.Info.SavedAt, s.Info.Details["Year"] */ }
var again = saves.Load("before the war", out bool fromBackup);
```

Loading gives you a new `Simulation`, so subscribe to its events again. Loading the same save twice gives two worlds that go
their own ways as soon as you treat them differently.

Saves hold every field of every object, so new state is saved without extra work. Three rules keep that true:
- Code cannot be saved. Subscribe to events and set up considerations in constructors, and do not keep delegates or
  half-finished LINQ queries in fields.
- Use an `OrderedMap` for anything you both remove from and walk through.
- When you rename a type or field, add it to the list in `WorldSave` so that older saves still load. New and removed fields
  take care of themselves.

Unity notes:
- Copy the DLLs (or the source folders) into `Assets/Plugins`; nothing references `System.Console` outside the CLI.
- Snapshots are immutable data, so you can capture on a worker thread and render on the main thread.
- The simulation is deterministic for a given seed and command sequence, which makes replays easy.
- Use `SimClock.Daylight`, `Snapshot.Weather` and tile temperatures to drive lighting and particles.

## Extending

Add a species by registering a `SpeciesDefinition` in a `SpeciesCatalog` and passing it in the config:

```csharp
var catalog = SpeciesCatalog.CreateDefault();
catalog.Add(new SpeciesDefinition {
    Id = "griffin", Name = "Griffin", Plural = "Griffins", Symbol = 'G',
    Diet = Diet.Carnivore, Size = CreatureSize.Large, Traits = Trait.Flying,
    AbilityBase = new AbilityScores(16, 15, 14, 3, 13, 8), Attack = new Dice(2, 6),
    InitialPopulation = 3, PopulationCap = 8, PreferredTerrain = new[] { Terrain.Mountain },
});
catalog.SetRelation("griffin", "human", -0.3f);
var sim = Simulation.Create(new SimulationConfig { Seed = 1, Species = catalog });
```

Add a behaviour by subclassing `CreatureBehaviour` (considerations in the constructor, `IsAvailable` and `Run`)
and registering it in `BrainFactory`. Add a spell in `SpellCatalog` with an effect in `SpellEffects`.

Add a system by deriving from `WorldSystem`:

1. Give it a flag in `WorldSystems`, with an `[About]` that says what it is, and add what it needs to `ThatCanWork`.
2. Hear events through `Listen` and do the rest in `HourlyUpdate` or `DailyUpdate`, so that it does nothing when it is off. Whatever other
   code calls directly has to check `IsOn`.
3. Create it in `Simulation`, and put it in the list of systems there.
4. Put the few numbers worth changing in `WorldTuning`, in a group with the name of the flag. The settings file picks them up by itself.
5. Add it to `WorldSystemsTests`, which runs a world without each system. A test fails if you forget.

## Tuning notes

The knobs are in `WorldTuning` (see "Switching systems off, and tuning them"). Beyond those, probe runs during development
showed the main levers: need decay rates in `StandardNeeds`, species
fertility, litter size, recovery and caps in `SpeciesCatalog`, behaviour weights, and the hostility thresholds
in `Disposition`. A 96×48 world runs about a year per 2–4 seconds headless on a laptop core.

## Versioning

The whole solution shares one version, set in `Directory.Build.props`. New features bump the middle number
(0.1.0 to 0.2.0) and fixes bump the last (0.1.0 to 0.1.1). Each version gets an entry in `CHANGELOG.md` and
a git tag such as `v0.1.0`. [`AGENTS.md`](AGENTS.md) has the steps.
