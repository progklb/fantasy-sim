# Fantasy Sim: game design

What the game is, how it is played, and what comes next. The lists of actions, story moments, player powers, modes and ideas are in [game-design-lists.xlsx](game-design-lists.xlsx).

Checked against version 0.20.0. Anything marked **proposed** is not decided yet.

## The game in short

A small fantasy world lives by itself. People are born, fall in love, fight, build, pray and hold grudges, and the game writes down what happens. The player is an unseen power who can step in.

**Proposed:** the player gets a task, such as "Dethrone the king of Amberhaven", and has to find the people who can bring it about.

## What it should feel like

- **Every story is your own.** Players come away with interesting stories that are unique to how they played.
- **It is a fantasy adventure.** These people should seem to live in a fantasy role-playing game, with treasures, beasts, quests and villains.
- **It is told in plain words.** Stories are clear, a little dry and sometimes funny. The rules are in `AGENTS.md`, under "How stories are told".

## Rules of the design

1. **Whatever a player could act on is true.** A grudge, a debt or a secret in a story is real in the simulation. Only harmless colour may be made up.
2. **Stories come from causes.** Nothing is scripted. If the game doesn't know why something happened, it doesn't invent a reason.
3. **Systems are separate.** Each can be switched off, and the world has to run without it.
4. **The simulation knows nothing about the engine.** The terminal version and a Godot version use the same world.
5. **Nobody is an adult before 18,** and nobody attacks children.

## How people work

A person has needs, a character, skills, beliefs, and an opinion of everyone they know. Things happen to them in three ways:

| | How it works | Example | List |
| --- | --- | --- | --- |
| **Actions** | A person weighs what they could do now, and does the best of it | A hungry, selfish person steals food | Actions |
| **Moments** | A small scene plays out when there is a true cause | A former leader turns people against the new one | Moments |
| **Group decisions** | A village, leader or band decides together | A village declares war | Groups |

An action can be nudged, by changing what someone needs or feels. A moment can only be made more likely. What people remember, such as debts, vows and secrets, connects the three over the years.

## What the player does

**Today** the player can watch, read lives and villages, save, load, and act as a god with blessings, curses and disasters. No power changes what one person wants, or how they feel about another.

**Proposed** core loop:

1. Get a task, or choose one.
2. Watch and read, to find out who wants what and who resents whom.
3. Nudge one person: a dream, a stirred temper, bad luck, a treasure in the right hands.
4. See what the world makes of it.
5. Go back to a moment and try again with what you learned, or live with the result.

What should make that interesting:

- **Knowledge is the treasure.** You start without knowing who matters.
- **People can refuse.** A nudge changes what someone wants, not what they do.
- **Loud acts cost you later.** Lightning works, but people talk.
- **Your winner is the next problem.** Whoever you crown remembers how they got there.
- **You keep the story.** Each task ends as a chapter of the chronicle.

## Ways to play

None of these is chosen yet. They could be modes of one game, or several games on the same simulation.

| Mode | What you do |
| --- | --- |
| Kingmaker | Replace a leader without anyone suspecting a god |
| The Dagger | Be a cursed object that whispers to whoever carries it |
| Prophecy | Make a line about the future come true |
| One Small Change | Save someone who dies tonight, with one small nudge |
| Bloodline | Keep a family's name alive for 100 years |
| The Other God | Find out whom a rival god is using |
| World of the day | Everyone gets the same world and task |

Mock-ups of the first two are in `docs/demos`. What each mode still needs is in the spreadsheet, under Modes.

## Look and interface

- The game will be built in **Godot**, in the style of old isometric city builders, where you can inspect the world, its villages and its people.
- **Proposed:** three zoom levels (world, village, person), map overlays for faith, food, peoples and diplomacy, and the chronicle as a book that you can open at any time.
- Players can hover over an unusual word to see what it means.

## What to build next

**Proposed** order:

1. **Plans.** A person wants something, picks a way to get it, and works on it for days. Aspirations are the wishes, and plans are how people act on them.
2. **Actions that plans can use,** such as spreading a rumour, calling in a debt, blackmail, or winning someone over to a plot.
3. **Nudges,** so that a player can start, help or spoil a plan.
4. **Kingmaker,** played from start to finish in the terminal version.

## Open questions

- Which mode comes first, and is it one game or several?
- Does going back in time cost something, or is it free?
- Which settings may players change, if any?
- A village has few adults, and most of them get along. Is that enough for a plot?
