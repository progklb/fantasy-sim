# Fantasy Sim: game design

What the game is, how it is played, and what comes next. The lists of actions, ambitions, story moments, artefacts, player powers, modes and ideas are in [game-design-lists.xlsx](game-design-lists.xlsx).

Checked against version 0.27.0. Anything marked **proposed** is not decided yet.

## The game in short

A small fantasy world lives by itself. People are born, fall in love, fight, build, pray and hold grudges, and the game writes down what happens. The player is an unseen power who can step in.

**Proposed:** the player gets a task, such as "Dethrone the king of Amberhaven", and has to find the people who can bring it about.

## What it should feel like

- **Every story is your own.** Players come away with interesting stories that are unique to how they played.
- **It is a fantasy adventure.** These people should seem to live in a fantasy role-playing game, with treasures, beasts, quests and villains.
- **Extraordinary people stand out from ordinary ones.** Most villagers farm, marry and quarrel, which makes the world believable. The stories follow the few who want more: villains, leaders and adventurers.
- **Anything can happen.** Every world should bring together events that nobody else has seen.
- **It is told in plain words.** Stories are clear, a little dry and sometimes funny. The rules are in `AGENTS.md`, under "How stories are told".

## Rules of the design

1. **Whatever a player could act on is true.** A grudge, a debt or a secret in a story is real in the simulation. Only harmless colour may be made up.
2. **Stories come from causes.** Nothing is scripted. If the game doesn't know why something happened, it doesn't invent a reason.
3. **Systems are separate.** Each can be switched off, and the world has to run without it.
4. **The simulation knows nothing about the engine.** The terminal version and a Godot version use the same world.
5. **Nobody is an adult before 18,** and nobody attacks children.

## How people work

A person has needs, a character, skills, beliefs, and an opinion of everyone they know. Things happen to them in four ways:

| | How it works | Example | List |
| --- | --- | --- | --- |
| **Actions** | A person weighs what they could do now, and does the best of it | A hungry, selfish person steals food | Actions |
| **Ambitions** | A few people want something from life, and work on it for years | A wizard whose brother was killed in a raid learns to raise the dead | Ambitions, Plan steps |
| **Moments** | A small scene plays out when there is a true cause | A former leader turns people against the new one | Moments |
| **Group decisions** | A village, leader or band decides together | A village declares war | Groups |

An action can be nudged, by changing what someone needs or feels. A moment can only be made more likely. What people remember, such as debts, vows and secrets, connects them over the years.

### Ambitions and plans

An **ambition** is what someone wants from life. It triggers a **plan**, which is a row of steps. What comes of it is the person's story.

```mermaid
flowchart LR
  A[Nature or past] --> B[Ambition]
  B --> C[Look at what is in the way]
  C --> D[Work on one step]
  D --> C
  C --> E[Got it, gave up, too late, or died]
  E --> A
```

- **There is always a reason:** a parent who once led the village, a daughter killed by a troll, a better wizard they can't stand. A person's life shows it under each ambition, as "Why".
- **Villains pick their target for a reason, too:** a dead partner, a lost war, a theft or a banishment. Grief counts even when the killer is dead. If someone has no grudge, the chronicle says so.
- **There is more than one way.** A future leader can win people over, practise speeches, order a crown, or draw a knife. Character decides which.
- **People see what they lack.** A wizard who isn't clever enough studies, looks for a teacher, or pays for a staff that lends them intelligence.
- **Plans can fail,** and take from a season to eight years. A failure can be the reason for the next ambition.
- **Heroes help others.** News of a famine, a war or someone without a home can make a kind person set out the same day. Leaders can refuse them, promises are lost when a village gets a new leader, and winter woods are empty.
- **It stays rare.** At most about one adult in seven has an ambition at the same time.

There are eight so far: lead the village, be the greatest wizard alive, raise an army of the dead, kill a beast that kills people, find a lost treasure, feed a starving village, make peace, and bring someone home.

### News

A village only knows what somebody has told it. Traders, settlers and people who move house carry news of killings, thefts, robberies and armies of the dead, and of good deeds. If a caravan is lost, so is its news.

- **Villains are found out.** A village turns them away or sends them off, and sooner or later they may have nowhere to go.
- **Grudges travel.** A family learns who killed one of them when somebody brings the news.
- **Friends keep quiet,** and lose trust when it comes out.
- **News is almost always right.** Tales of heroes grow in the telling. News does not, because people act on it.

### Dragons

A dragon sleeps in a cave on a hoard of old treasures. In many worlds it never wakes up. When it does, a whole region has to deal with it.

- **Why it wakes up:** by itself, one day, or because somebody stole from its hoard. Then the thief's village is the first to pay for it.
- **What it does:** it comes at night every few weeks, burns houses, and takes food and treasure. Children are never burned.
- **What a village can do:** pay it to go elsewhere, and be blamed by the village that is raided instead. Or send someone to kill it.
- **How it dies:** someone finds out where its weak spot is, gathers people from every village that has lost houses, and goes with them. Most who try alone don't come back.
- **What is left:** the gold. Shared, it brings villages together. Kept, it starts a new quarrel. A dragon that nobody kills goes back to sleep after a few years.

### Abilities that grow

Everyone is born with six abilities. Training can add up to four points to each, and a treasure made for it can lend up to three more.

## What the player does

**Today** the player can watch, read lives and villages, save, load, and act as a god with blessings, curses and disasters. No power changes what one person wants, or how they feel about another.

**Proposed** core loop:

1. Get a task, or choose one.
2. Watch and read, to find out who wants what and who resents whom.
3. Nudge one person: a dream, a stirred temper, bad luck, a treasure in the right hands.
4. See what the world makes of it.
5. Go back to a moment and try again with what you learned, or live with the result. Going back costs something: probably a **limited number for each goal**, such as three to dethrone a king, or a number that suits the puzzle. Another option is that it costs faith.

**Proposed** way to nudge anyone, an idea to come back to:

- **About eight kinds of nudge,** such as stir a grudge, plant an ambition or wake a treasure. The player aims each one at a person.
- **Worded from real history.** "Make Snikug angry" becomes "Remind Snikug who killed their mother". That keeps a small number of kinds from feeling generic.
- **One opens the next.** A treasure takes hold of its owner, a leader starts to want it, and the owner comes to see that leader as a thief. Nobody scripted the ending.
- **First step:** stir a grudge, plant an ambition and wake a treasure, in the terminal version. Then run them on many random worlds, to see how often they change who leads. The risk is balance.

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
- The names of people, villages and artefacts stand out in every line, each kind in its own way. The terminal version does this with colours since 0.23.0. In Godot, players can hover over a name to see who or what it is, and over an unusual word to see what it means.
- Every life can be read in short: at most eight moments, from what they wanted to what became of it. The game marks these moments by itself, and picks the best stories of a whole world in the same way. Since 0.24.0.
- Every artefact has a page too: what it can do, who had it and for how long, what happened around it, and where it is now. Since 0.25.0.
- **Decided:** everything the terminal version lets you look into, the full game has to let you look into as well.

## What to build next

**Decided:** the core systems come first, so that several kinds of game can grow out of them. Ambitions and plans were the first step, in 0.21.0.

**Done since:** news between villages (0.26.0), heroes who feed the hungry, make peace and bring people home (0.27.0), and dragons that matter (0.28.0).

**To do,** from reading sixty test worlds:

- **Systems could use each other more.** A villain who has to cross the map could travel with a caravan. More examples are on the Ideas sheet.

**Proposed** order from here:

1. **More steps for plans,** such as spreading a rumour, calling in a debt, blackmail, or hiring someone.
2. **More ambitions,** such as adventure, revenge on one person, or a great work.
3. **Nudges,** so that a player can start, help or spoil a plan. Start with three kinds, as described under "What the player does".
4. **One mode,** played from start to finish in the terminal version.

## Open questions

- Which mode comes first, and is it one game or several?
- Does going back in time cost one of a limited number of tries, or faith?
- Which settings may players change, if any?
