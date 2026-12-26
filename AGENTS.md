# Agent instructions: Fantasy Sim

Rules for anyone, human or agent, who changes this repo. This file is the source of truth. Tool-specific files such as
`CLAUDE.md` only import it, so put new rules here. The [README](README.md) says what the project is, how it is built up and how to
extend it: read it first.

## The rules that matter most

1. **The same seed gives the same world.** Take random numbers from the simulation's `Rng`, never from `System.Random`, and time
   from `SimClock`, never from the computer. One extra roll changes every world, so only do that when the version is about it.
2. **Old saves keep loading.** Follow the three rules under Saving in the README. A type that moves or gets a new name needs an entry
   in `WorldSave`.
3. **Each library knows nothing about the ones above it,** and none of them knows a front end. Front ends read the snapshots and send
   divine commands.
4. **Systems are separate, and each can be switched off.** The world has to run without any one of them. See [Systems](#systems).
5. **Libraries stay on .NET Standard 2.1 and C# 9,** so that they work in Unity and Godot.
6. **Everything the player reads follows [How stories are told](#how-stories-are-told).** It has a true cause, names people, and changes
   something.
7. **`dotnet test` passes before every commit.** Never weaken a test to get there.

## Where code goes

- Code that another game could use goes in [Groundwork](https://github.com/progklb/groundwork), the submodule in
  `shared/groundwork`. It has its own `AGENTS.md`. Commit there first, then commit the new pin here.
- Rules about creatures, villages and gods go in the library they belong to. The README lists them.

## How stories are told

Players should come away with stories that nobody else has. These rules hold for the chronicle, the lives, the village pages and every
front end.

**What makes a story**

1. **Start from something true.** A moment needs a cause that is really there: this rival, that dead child, the killer who still lives
   next door. **Anything a player could act on must be so in the simulation:** if a line says that someone resents the leader, stayed away
   from the feast or was fed by a neighbour, then their opinion, the list of guests and the larder say so too. Only harmless colour may
   be made up.
2. **Say why.** Readers ask why someone was killed, stole, left or married. Give the real reason. If the game doesn't know it, say nothing,
   and never guess.
3. **Name people and say what they are to each other.** "Took it from Disin, their partner" is a story. "An artifact was stolen" is a log.
4. **Leave something changed.** Someone moves out, forgives, takes revenge or loses the village's trust, so that the next story can
   grow from this one.
5. **Pay things off later.** Remember who was blamed, taught or robbed (`LooseEnds`), and come back to them, even if it takes years.
6. **Let character decide.** The kind and the selfish should not do the same thing with the same ring.

**How it sounds**

7. **Say it plainly.** Tell what people saw and did, so that someone who reads only this line understands it. No riddles, no winks
   at the reader, and no moral at the end.
   - Good: "Samwen ran before the first blow fell at Ironbarrow, and was home by supper. The village has not forgiven them."
   - Bad: "It is still attached to the wool, and the wool is at home."
   - Say the thing itself, and not a sign of it. "Oakreach refused to let Mirka live there, because ..." and not "Nobody opened their door."
     A joke or a small detail may follow, but it never takes the place of what happened.
   - Put in the detail that the line depends on, even if it has been told before. Readers skim, and don't know everyone: "Pip, who is six,
     opened the door" is needed to understand why Mirka said that they had the wrong house.
8. **Not every line needs a flourish.** Put an extra detail [in brackets], with its punctuation in front: `was home by supper[. The
   village has not forgiven them]`. About one telling in three includes it.
9. **Keep it rare.** The same thing should not happen to the same person twice, and a wonder that comes every season is not one. Give a
   line that comes often several tellings (`Fresh`). A world goes through all of them before it repeats one, and picking one takes no
   random number, so a new telling never changes a world. Every telling has to be true whenever it can come up.
10. **One event, one line.** When several systems have something to say about the same event, the chronicle adds it to the line that is
    already there. See "One event, one line" in `Chronicle.cs`.
11. **Nobody under 18 marries, has children or is attacked by other people,** whatever their people. Call everyone "they".

**How it is built**

12. **Stories listen.** The core publishes events and knows nothing about stories. The only thing it may ask them is in `IStoryInfluence`,
    and `NoStories` has the plain answers. `StoryBoundaryTests` checks this. A new kind of harm that someone would march on a village for goes in
    `HarmsDoneTo`.
13. **What only explains must not change the world.** `FightRecorder`, `MotiveFinder`, `Biographer` and `GrudgeReader` take no random numbers
    and touch nothing, so the same seed gives the same world with or without them.
14. **Say what a hurt was.** Core code that lowers an opinion passes a `Hurt` to `Relationships.Adjust`. A story that does so tells about it in
    the same hour, naming both people, and the village page finds that line.

`EnchantmentMoments.cs` and the `Family*.cs`, `War*.cs` and `Village*.cs` files next to it are the examples to copy. A new kind of story
starts from `StoryTeller`, which picks the moments and keeps them rare.

**Before you call it done,** let the tests print every story (`EveryStory_ReadsWell`), and then read a whole world in order, and a few whole
lives (`--chronicle FILE --lives FILE`). Look for claims that are not true, lines that say the same thing twice, and lines you would have to
explain. Tests don't find those.

## Systems

A system is a part of the world that takes turns, such as war, trade or tales. It derives from `WorldSystem` and has its own switch in
`WorldSystems`. Only the basics, such as villages and population, are always on. Spells, plagues and migration are small enough to be just a switch, inside
the code they belong to. The README has the steps for a new system, under "Extending".

- **One system, one job.** Something new that a game mode might want to leave out is a system of its own, not an addition to another one.
- **Systems hear about each other through events.** Publish what happened, and let whoever cares listen. Call another system directly only
  when you need an answer at once.
- **A system that is off leaves no trace.** It publishes nothing and changes nothing, and whatever others call on it gives a harmless
  answer. Where you can, put the check inside that system and not with everyone who calls it.
- **Say what it needs.** If it can't work without another system, add that to `ThatCanWork`.
- **Test it.** `WorldSystemsTests` runs a world without each system, and fails if a new one is missing there.
- **Knobs:** a number belongs in `WorldTuning` only if someone would want to turn it while designing the game. The others stay next to the
  code that uses them.

## Game design

`docs/design/game-design.md` says what the game is meant to be, and `docs/design/game-design-lists.xlsx` lists what people, villages and
the player can do.

- A change that adds, changes or removes an action, a story moment, a player power or a mode also updates its row in the spreadsheet, in the same
  commit. Move an idea that is now built from Ideas to the sheet where it belongs.
- What is marked **proposed** is not decided. Don't build it unless you were asked to.

## Commits

- Commit as you go: one logical change per commit, once it builds and its tests pass. The message says what changed and why.
- Use the git identity that is set up in the repo.
- Never credit an AI tool in a commit: no "Made with", "Generated by" or `Co-Authored-By` lines, and no session links.
- Don't push, or rewrite history that has been pushed, unless you were asked to. Push Groundwork before this repo, or the pin points
  at a commit nobody else can fetch.

## Finishing a version

Features raise the middle number and fixes the last. Changes to docs, tests or the devlog alone need no new version.

1. Pick a number that nobody has used, on any branch:

   ```sh
   git fetch origin --tags
   git tag --sort=-v:refname | head -3
   git grep '<Version>' $(git for-each-ref --format='%(refname)' refs/heads refs/remotes) -- Directory.Build.props
   ```

2. Set it in `Directory.Build.props`.
3. Add a `## x.y.z (date)` section to the top of `CHANGELOG.md`. Say what changed for the player, and whether the same seeds still give
   the same worlds.
4. Run `dotnet test`. When the simulation itself changed, also run eight seeds without the display, because that has found crashes
   the tests missed:

   ```sh
   dotnet build -c Release
   for s in 1 2 3 4 5 6 7 8; do echo $s; done | xargs -P4 -I{} dotnet run --no-build --project src/FantasySim.Cli -c Release -- --headless --years 8 --seed {} --chronicle /tmp/seed-{}.txt
   ```

   If nothing should have changed, compare the chronicles with those of the version before.
5. Commit, and tag that commit once it is on `main`: `git tag -a vx.y.z -m "x.y.z: what it brings"`. Never move a tag that has been
   pushed.
6. **For a feature, add a devlog entry.** [`devlog/README.md`](devlog/README.md) has the steps. Every entry needs at least one real
   screenshot of the game. Fixes don't need an entry.
