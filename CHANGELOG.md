# Changelog

## 0.28.0 (2026-12-26)

Dragons matter. A dragon sleeps on its hoard for years, and in most worlds nobody ever sees it. When it wakes up, every village around it has a problem.

- **It sleeps in a cave,** on a hoard with one or two old treasures. It wakes up by itself one day, or because somebody stole from it or tried to.
- **It comes at night,** every few weeks: it burns houses down, eats part of the food and sometimes takes a treasure. Its fire never harms children.
- **Thieves are blamed.** The dragon comes to the village of the thief first, and people there know whose fault it is.
- **Villages can pay it to go elsewhere,** with a treasure or most of their food. The village that is raided instead blames them for it.
- **It can be killed.** Someone who wants to do it first asks around for its weak spot, and then for people who come along, also from other villages that
  have lost houses. They take food with them, wait near the cave until everyone is there, go in
  together in the morning, and don't run at the first wound. Going alone hardly ever works.
- **The gold.** Whoever killed it shares the gold with every village that it had burned, which brings them closer, or keeps it, which starts a new quarrel.
  They are called the Dragonslayer, whatever they were known for before.
- **If nobody kills it,** it has had enough after a few raids, and goes back to sleep for many years.
- **A page of its own:** `--life Vyrmathrax` tells the story of a dragon like that of a person, once somebody has seen it.
- **Beasts in general:** whoever has given up on hunting a beast leaves it to others for four years. Beasts are no longer said to have reached a level.
- **Fixed:** new worlds no longer make family names like Hillley and Brookbrook.
- **Settings:** the `Dragons` part has nine, such as how often dragons wake up and how many raids it takes. `--without dragons` brings back the old kind,
  which flies around and hardly does anything.
- **For developers:** `sim.Dragons.All` and `Of(creature)` give a `Terror` with its `DragonRaid`s, and there is a `DragonEvent`. New: `Creature.IsDormant`,
  `RumourKind.Dragon` and `PlanStepKind.LearnWeakness`. Older saves load, and the dragon in them lies down to sleep.

## 0.27.0 (2026-12-26)

Some people want something for others: food for a starving village, an end to a war, or a home for someone who has none. News from
elsewhere often makes them set out. And every story is told in plainer words.

- **Feed a village.** They ask leaders for food, starting at home, hunt and gather, or steal it from a village that refused, and carry it to
  the hungry. Winter woods are empty, thieves are caught, and some never arrive.
- **Make peace.** They ask both leaders. If one refuses, they look for someone in that village who speaks up for peace, or give away
  their treasure. A promise is lost when the village gets a new leader. Bad quarrels can be settled before they become a war, but only rarely.
- **Bring someone home.** They look for a relative, a friend or a stranger who has nowhere to live, ask a leader to forgive them,
  or talk them into leaving the robbers.
- **New kinds of news:** a famine, a war, someone without a home, and who made peace.
- **Leading is no longer the wish of nearly every second person with an ambition.** Without a reason of their own, people only try it where nobody has tried it lately.
- **Plainer stories.** A line says what happened, not a sign of it, and gives the detail it depends on: "Pip, who is six, opened the door."
  Well over a hundred lines are new. This is a rule for all stories from now on (`AGENTS.md`, "How stories are told").
- **Fixed:** someone who looked for a treasure could be told twice that nobody knew anything about it.
- **For developers:** three `AmbitionKind`s and ten `PlanStepKind`s, `Ambition.OtherVillageId`, `WarId`, `PersonId`, `Load` and `Given`, and
  `Rumour.IsDeed`, which is false for news that is nobody's doing. `Ambitions.Answer` sets how often somebody acts on news at once. Older saves load.

## 0.26.0 (2026-12-26)

News travels from village to village, but only with somebody who makes the trip. Villages act on what they hear, so a villain can no longer
start again next door as if nothing had happened.

- **What people talk about:** who led the dead against a village, killed someone, stole a treasure, robbed a caravan or broke an oath, and who
  killed a dragon or a troll or brought food to a starving village. Only what really happened, and what somebody saw.
- **Who brings it:** traders, settlers, and people who move house. News is lost with a caravan that never comes home.
- **What comes of it.** Neighbours trust someone less. A village sends a villain away, or refuses to let them live there, and someone
  who is known everywhere may have nowhere to go. A leader can protect their own family, and pays for it in trust. A leader's deeds make other
  villages wary of the whole village. Heroes are welcome where they have never been. It counts when a village chooses its leader, too.
- **Grudges travel.** The family of someone who was killed far away only learns who did it when somebody tells them, and hates the killer from then on.
- **Friends keep quiet,** and the neighbours trust them less if it comes out.
- **News is nearly always right.** Very rarely, someone mixes up two similar names. The reader is told, and people say sorry when they find out.
- **The village page** has a new part, "What they have heard", and says from whom.
- **Settings:** `Rumours.Talk`, `Rumours.Mistakes` and `Rumours.Memory`. `--without rumours` gives the same worlds as 0.25.0, word for word.
- **For developers:** `sim.Rumours.KnownIn(village)`, `ReputationOf(who, village)` and `All`, and the `RumourEvent`. Saves from before this
  version load, and people there start to hear news from then on.

## 0.25.0 (2026-12-26)

Every artefact has a page of its own: what it is, who had it and for how long, what happened around it, and where it is today.

- **In the live view,** `j` opens the artefact of whoever you follow, or else the most famous one, in short. Press it again for the whole story.
  Left and right go to the next artefact, and `n` finds artefacts by name, just like people.
- **On the command line,** `--artefact "Hollow Crown"` prints one story at the end, and `--artefact all` prints them all. Both work with `--load`.
- **What a page says.** The powers it has, and whether anyone has noticed. Every owner with their years, and how they died if they still had it.
  Every line of history with the artefact in it. Today: who has it or where it lies, who claims it back, and who is looking for it.
- **In short,** the making, the end and the changes of hands count the most, together with what the artefact did to its owners.
- **Fixed:** someone who had thrown an artefact into deep water, or had it buried, could set out to find it a season later. This is the only
  change to what happens: most worlds are the same as in 0.24.0, word for word.
- **Fixed:** an artefact carried off after a battle was said to have been taken from the body of its owner, even if they were alive and well.
- **For developers:** `sim.Treasures.Find(name)` and `Of(id)` give an `ArtifactStory`. They only read. `ProvenanceEntry` now also
  keeps who had the artefact after each change. In saves from before this version, the older changes give the names of the owners without the years.

## 0.24.0 (2026-12-26)

Every life can be read in short: up to eight moments that tell it from its first turn to its end. A world can tell its best stories, too.

- **Highlights.** The moments that matter most in a life are marked. A moment counts for more if it is rare in this world, if it turns a
  life around, if it was theirs and not a neighbour's, and if it shares an enemy, a partner or a treasure with the other highlights.
- **The best stories of a world.** `--highlights 5` tells the five best at the end, and `k` shows them in the live view. Two lives that would tell
  the same story do not both get in.
- **In the live view,** `h` now shows a life in short first, and the whole of it when pressed again. The highlights have a star there, and in
  the files that `--lives` writes.
- **Fixed:** someone who had slain the dead that a wizard raised was treated as dead from then on, so the rest of their life stood under
  "Afterwards" and without their age.
- **Fixed:** someone who had killed their own partner could send themselves home from the day of the dead, or be told at their next wedding that
  they had killed that partner. This is the only change to what happens: most worlds are the same as in 0.23.0, word for word.
- **Fixed:** in a person's life their first name could be taken for that of a beast called the same, and get its colour.
- **For developers:** `LifeEvent.IsHighlight`, `LifeStory.Highlights` and `Greatness`, and `sim.Lives.Best(count)`. They only read.

## 0.23.0 (2026-12-26)

Every line of history says exactly whom and what its names mean, so that a front end can highlight them and show a popup. The same seeds
give the same worlds as in 0.22.0, word for word.

- **Names with an id.** Each name in the chronicle, in a life and in a "why" is known as a person, beast, village, artifact, road, gang
  or cult, with its place in the text.
- **Colours in the terminal.** In the chronicle, the lives and the village pages, people are blue, villages green, treasures gold and beasts
  orange. Files and other programs still get plain text, and `NO_COLOR` turns the colours off for `--life`
  and `--village`.
- **Namesakes are told apart.** When a child is named after its dead father, the line knows which of the two is which.
- **Lives start earlier.** What is told about the night someone was born is now a part of their own life, too.
- **For developers:** `ChronicleEntry.Mentions`, `LifeEvent.Mentions`, `WhyMentions` on both, and `sim.Names.In(text)` for any other text.
- **Older saves** still load, and find the names in their old lines again.

## 0.22.0 (2026-12-26)

Villains have a reason for the village they march on, every ambition says why, and the same event is told in more ways. The same seeds
give other worlds than in 0.21.1.

- **Real targets.** Whoever wants to lead the dead looks for the worst that was done to them: a relative killed by someone from there, a
  banishment, a stolen treasure, a scar, a refused meal, a war, a lost war, or an old wrong between the villages. That picks the village.
  Grief counts even when the killer is dead. Someone without any grudge takes the nearest village, and the chronicle says so.
- **Why.** Under each ambition in a person's life stands what had happened before it, and what in their character made them want it. It is
  written down on that day, and only from what is true.
- **More ways to say it.** About a hundred more lines, from a stolen treasure to the first caravan between two villages, have several
  tellings. Each world goes through all of them, in its own order, before one comes back.
- **A stolen treasure is remembered as one.** The village page and the grudges of its owner now say what was stolen.
- **Small fixes:** nobody is a better ranger than "Roba is a commoner" any more, and children make "an axe" out of wood.
- **For developers:** `Ambition.Matter`, `ChronicleEntry.Why`, `LifeEvent.Why` and `CreatureSnapshot.Why`. `sim.Phrases` picks the wording and
  takes no random numbers, so adding a telling no longer changes a world. The core asks for old wrongs through
  `IStoryInfluence.HarmsDoneTo`.
- **Older saves** still load. Ambitions from before have no "why".

## 0.21.1 (2026-12-25)

- **No two newcomers share a full name.** Founders and migrants could be called the same as somebody else who was alive, and once two of
  them even married. Now the later one gets another first name. Nothing else in a world changes.
- **Whoever took in an orphan stays their parent.** The magic of a treasure could make the two of them fall in love once the child had
  grown up. It can't any more, and nothing else can.
- **Less noise from necromancers.** Raising the skeleton of an animal is a minor line now. Raising the bones of a person is still news.

## 0.21.0 (2026-12-25)

A few people in every village now want something from life, and make a plan to get it. This is a new system, so worlds go another way
than in 0.20.0. With `--without ambitions` they are exactly the same.

- **Five ambitions:** to lead the village, to be the greatest wizard alive, to raise an army of the dead, to kill the beast that kills
  people, and to find a lost treasure. Each has a cause, such as a parent who once led the village, a brother killed in a raid, or a
  better wizard whom somebody can't stand.
- **Plans take seasons or years.** After every step people look at what is still in the way, and choose the next one: train, find a
  teacher, order a treasure, win people over, ask friends to come along, fight a duel, or learn what nobody should know. A plan can fail,
  and what somebody wants next often grows from that.
- **People can improve themselves.** Training can add up to four points to each of the six abilities. It is slow, and it gets slower.
- **Treasures made to order.** A good maker can make a staff, crown or weapon that lends its bearer up to three points of an ability.
  Whoever wants it works for them until it is paid for. Some makers can't part with a masterpiece.
- **Forgotten treasures.** Four treasures from before the first year lie hidden in every new world. Only those who ask the right people
  find them.
- **The dead can march.** A necromancer who has bound enough graves leads the dead against a village at night. They rise as who they
  were, with some of the strength they had.
- **Hunting parties.** Whoever goes after a troll can take up to three friends along, and they fight together.
- **Told in the chronicle and in people's lives:** what somebody wants and why, the steps that matter, and what came of it.
- **For developers:** `sim.Ambitions` and the namespace `Ambitions`. Its events are `AmbitionFormedEvent`, `PlanStepEvent` and
  `AmbitionEndedEvent`, and the telling is separate, in `AmbitionTeller`. The settings file has a part for it, with seven knobs.
- **Older saves** still load. People there start to want things from then on, but no forgotten treasures are added.

## 0.20.0 (2026-12-25)

Every system can be switched off, and the numbers most worth changing are in one settings file. With the default settings, the same seeds
give exactly the same worlds as 0.19.0.

- **Switches:** culture, religion, diplomacy, war, trade, bandits, artifacts, enchantments, spells, tales, evolution, plagues, migration,
  and the stories about families, wars and villages. `--without war,plagues` leaves them out of a new world. A system that needs another
  one is left out with it: without trade there are no robbers, and without diplomacy there is no war.
- **Knobs:** about 60 numbers, such as how often people have children, how easily leaders go to war, and how fast a treasure drives its
  owner mad. `--write-settings FILE` writes them all to a file with an explanation and a range for each. `--settings FILE` plays with it.
  A mistake in the file is pointed out with its line number.
- **Loaded worlds** keep the systems they were made with, but take the knobs from `--settings`.
- **For developers:** every system derives from `WorldSystem`, and `Simulation` gives them their turns from one list. In
  `SimulationConfig`, `Systems` replaces `Stories` and `EnableMigration`, and `Tuning` replaces `PopulationScale`, `PlagueChancePerDay` and
  `EvolutionSpeed`. `sim.Land` keeps track of who uses which land, which `sim.Trade` did before.
- **Older saves** still load. They forget which village used which land in the days before, so they carry on a little differently.
  If a world was made with stories or migration switched off, these are on again.
- **Changed names:** `--without families, wars, villages` is now `--without familystories, warstories, villagestories`, or `stories` for
  all three.

## 0.19.0 (2026-12-25)

A page for every village that says who resents whom, and why. The same seeds give exactly the same worlds as 0.18.0. Older saves still
load, but grudges from before have a reason only if it is still on somebody's mind.

- **Press `i`** for the village of whoever you follow, or else the largest. Left and right go to the next village. Without the live view,
  `--village NAME` prints the page at the end, and `--village all` prints all of them.
- **Who leads, and for how long:** what the leader is followed for, who is next in line, how many points they are behind, and how many
  people are for or against the leader.
- **Who resents whom,** with the reason: inside the village, against people elsewhere, and people elsewhere against them. Whoever has
  something against the leader comes first.
- **Secrets:** what somebody there does not know yet, and would not like.
- **For developers:** `sim.Grudges.Of(villageId)` has all of it. Everyone now remembers the worst that somebody has done to them
  (`Relationship.Worst`), which explains an opinion and never changes it.
- **For writers:** the rules for telling stories are now in `AGENTS.md`, with what has been learned since they were written.

## 0.18.0 (2026-12-24)

People leave their village over each other, not only because it is full, and villages send people away. The same seeds give different
worlds than in 0.17.0. Older saves still load.

- **Leaving over someone.** Two people who can no longer stand each other, someone who was refused food, or a leader who was voted out and
  will not live under the new one. Friends go along. With four adults or more they found a village of their own, otherwise they move to
  another one.
- **Banishment.** A village can send someone away for a killing, for stealing from the larder again and again, or for breaking a taboo, if
  more people are against them than for them. Whoever comes for the leader with a knife always has to go. A few find no village that will
  take them in.
- **It comes back years later.** Some return at night and empty the larder of whoever decided it, some are pardoned, some refuse the pardon,
  and some come home once the person they left because of is dead or gone. If someone who was sent away comes to lead another village, the
  old village has an enemy.
- **Nobody moves in with the person they left.** The one who left stays away from that village for as long as the quarrel lasts.
- **Fixed: most new villages vanished the next day.** The settlers went back to the empty houses they had just left. Now 14 of 15 villages
  founded by settlers in the eight test worlds were still there after seven years. Settlers also bring enough wood for a house, and a
  village is not given up while someone is building the first one.
- **Balance**, seeds 1 to 8 over seven years: 147 people on average (before 155). Settlers founded 15 villages, 7 of them over a quarrel, a
  refusal or a lost leadership, and 6 people were sent away.
- **For developers:** the stories are in `VillageDepartures.cs`. The core asks one new question, `IStoryInfluence.WontLiveIn`.

## 0.17.0 (2026-12-24)

The chronicle gives a reason for five more things. Only the telling has changed: the same seeds give exactly the same worlds as 0.16.1,
and older saves still load.

- **Alliances:** a war against the same enemy, food sent in a famine, a wedding, years of trade, a neighbour that neither can stand.
- **Couples:** one came to help the other in a fight or shared their food, they fought or travelled side by side, they grew up together, or
  they are alike.
- **Thefts:** whom a treasure is to be stolen from, and why. Whoever wants something back says how it was lost.
- **New villages:** why the settlers left, and whether their leader had been voted out.
- **Coming of age:** a parent's example, whom the village looks up to, or a talent.
- If the game doesn't know the reason, the chronicle doesn't give one. About three couples in four are like that.
- Fixed: someone who took up the tools of a dead parent came of age in two lines instead of one.
- **For developers:** all of it is in one new class, `MotiveFinder`, which only listens and answers. `SimulationConfig.ExplainMotives = false`
  turns it off.

## 0.16.1 (2026-12-24)

Whoever is asleep wakes up when they are hit. The same seeds give different worlds than in 0.16.0. Older saves still load.

- **Trolls fight back.** More than half of the trolls that people killed used to die in their sleep, because in daylight a troll that had
  just been attacked went straight back to bed. Now it stays awake for at least six hours.
- **Two in a hundred trolls sleep through it** (`SpeciesDefinition.SleepsThroughChance`), and the chronicle says so.
- The chronicle also says when a beast that was found asleep woke up and fought.
- **Balance**, seeds 1 to 8 over seven years: people kill about 31 trolls (before 53) and trolls kill about 96 people (before 82).
  Villages stay about the same size, with 155 people on average (before 150).

## 0.16.0 (2026-12-24)

The chronicle says why beasts were killed, and why they kill. Only the telling has changed: the same seeds give exactly the same worlds
as 0.15.2, and older saves still load.

- **Every fight between people and beasts has a reason.** The beast was hunting them, it had come too close to the village, it was asleep
  nearby, the neighbours went after it together, someone was being helped, or it had a treasure that somebody was looking for.
- **Beasts have reasons, too.** They are hungry or starving, someone came too close, or the dead one had attacked first, and why.
- **A beast's past is held against it:** "The bear had already killed Halmund Hillbrook, the partner of Calawyn."
- The reason also joins the line about a new title or a named weapon.
- Fixed: "Edric and Halria both was slain by the bear", and a life that listed the new partner of somebody's widow as their own partner.
- **For developers:** it is the same `FightRecorder`, in `FightRecorder.Beasts.cs`. It still only listens.

## 0.15.2 (2026-12-24)

The core of the simulation no longer knows about the stories. The same seeds give exactly the same worlds as 0.15.1, and older saves
still load.

- **One interface.** The nine questions that the core asked story classes directly now go through `IStoryInfluence`, for example whether
  two people will fight each other. `NoStories` has the plain answers.
- **Events instead of calls.** The core used to write into the chronicle itself in eight places. It publishes a `NewsEvent`,
  `LarderTheftEvent` or `TabooBrokenEvent` now.
- **Families, wars and villages can each be switched off** with `SimulationConfig.Stories`, or with `--without wars` on the command line.
  The world and its chronicle go on without them, in plainer words.
- A test fails when the core gets to know a story class again. The README has a diagram.

## 0.15.1 (2026-12-24)

- **Nobody attacks children any more.** People who hated goblins or dwarves used to go for their children too, and 0.15.0 made that easy
  to read. Whatever people have against each other, anyone under 18 is left out of it. Beasts, hunger and sickness make no exceptions.

The same seeds give different worlds. Older saves still load.

## 0.15.0 (2026-12-24)

The chronicle says why people were killed. Only the telling has changed: the same seeds give exactly the same worlds as 0.14.0, and older
saves still load.

- **Every fight has a reason.** The chronicle says who attacked first, who had come to help whom, who was robbing a caravan, which death
  was avenged, and when someone was killed for nothing but being a goblin or a dwarf. It also says when they were running away.
- **Deaths in a war** name the war.
- **A leader chosen for a fight** is said to be: "because they had killed three people from Brightmere to protect their neighbours".
- When the reason isn't known, nothing is made up.
- **For developers:** all this comes from one new class, `FightRecorder` (`sim.Fights`), which only listens to events.
  `SimulationConfig.ExplainFights` turns it off, and a test checks that the world is the same without it.

## 0.14.0 (2026-12-23)

Village life is told as stories now, and what they say about people is true in the simulation. The same seeds give different worlds.
Older saves still load.

- **Leaders are chosen for a reason,** and the chronicle says which: a troll they slew, a crown they carry, the calling people honour.
  `Settlements.Standings` has the whole list with the reasons.
- **Those who had to make way remember it.** Someone proud resents the new leader, talks people out of trusting them, stays away from
  their feasts, moves out, wins the place back, or comes at night with a knife. Someone kind is the first to congratulate them.
- **Villages remember who fed them and who refused.** They send food more readily to those who once helped, and turn down those who
  did not. Attacking a village that fed yours costs a leader respect.
- **Hungry neighbours** are fed or turned away, the food really changes hands, and both are paid back later. A leader with a full larder
  in a starving village is found out.
- **Feasts bring people together.** Enemies make peace or come to blows, a killer is forgiven or sent home on the day of the dead, the
  lonely are asked to join in, and the trial of youth has a winner.
- **Buildings:** the first of its kind in a village is news, and some are named after the dead.
- **What is between people** shows up under "Unfinished" when you follow someone, with these new grudges and debts.
- Food for a starving village is told once, when it arrives. Ordinary feasts are only news the first time, and prayers less often.
- For writers: anything a player could act on must be so in the simulation. See README, "How stories are told".

## 0.13.0 (2026-12-23)

The chronicle is clearer: less repetition, plainer endings, and names that belong to one monster only. The same seeds give different
worlds. Older saves still load.

- **Every monster has a name of its own.** No two wolves, bears, trolls, dragons or unicorns in a world share one, dead or alive. Wolves
  and bears used to have names made for people. Now they are called Ashfang or Mossback. Children no longer get the full name of
  someone who is still alive.
- **One event, one line.** Killing a troll used to be three lines: the death, the new title and the name of the weapon. Now it reads
  "Dwalrim Anvilforge slew the troll Oggra, named their hammer Trollbite, and is now known as the Trollbane." Weddings, murders over an
  artifact, new villages and lost customs work the same way.
- **News is only news once.** A hungry thief is reported once a week at most, someone who breaks a taboo once per village, and a tale that
  is told wrong only when it is told in a new way. Quarrels that come back say "again".
- **Say it plainly.** About 150 lines about families and wars were rewritten because they were vague or too clever. Extra details are now
  told about a third of the time, so that not every line ends on one.
- **A year of robberies** is one line in the life of a robber, as hunting already was.
- **Fewer false claims:** babies no longer catch thieves, an empty village no longer counts bruises, and a weapon taken from a body is no
  longer said to have killed its owner.
- Numbers in the chronicle are written as words, and babies are "less than a year old" and not "aged 0".
- For writers: README, "How stories are told", has the new rules. Text `[in brackets]` is a detail that is only told sometimes.

## 0.12.1 (2026-12-23)

The same seeds give different worlds.

- **Founders are old enough to be parents.** The first people of a world could be only a few years older than their own children. Now
  they were grown when those were born, and have as many years left to live as before.

## 0.12.0 (2026-12-23)

You can read one person's whole life now. The same seeds give the same worlds as in 0.11.0. Older saves still load, and have lives in
them too.

- **A life from beginning to end:** childhood, grown up, old age, and what people still said and did about them after they died. It
  also has their parents, partners and children, the places they lived in, and how things stand with them today.
- **More than their name in the chronicle.** Fighters have the battles they were in, even if the chronicle doesn't name them. So do
  robbers, and those who travelled with a caravan. A death in the family says who it was: "Their mother, ...".
- **In the live view,** `h` opens the life of the one you follow, and `n` finds anyone by name, alive or dead.
- **On the command line,** `--life NAME` tells one life at the end, and `--lives FILE` writes everyone's, the most eventful first.
- **A shorter chronicle:** when a whole village catches a thief, that is one line and not sixteen.
- Ages in death notices are no longer rounded up, so they match the rest of the story.
- For front ends: `Simulation.Lives`, `ChronicleEntry.People` and `ChronicleEntry.Topic`. The chronicle keeps 20,000 lines instead of 5,000.

## 0.11.0 (2026-12-23)

Wars are stories about people now. The same seeds give different worlds. Older saves still load.

- **About 60 war moments,** from the morning of the march to years after the peace. Each has a true cause, and changes something between
  the people involved.
- **Battles are told by name:** who came, who stood in their way, how it turned, and who was buried. Before, the chronicle only counted
  the dead.
- **What a war leaves behind** comes back later:
  - Whoever runs is not forgiven for it, until they stand in the front row one day.
  - People who are spared owe a life, even to someone on the other side.
  - Traders who meet across the fence look for someone else to fight, and haggle again once there is peace.
  - A traitor opens the gate, and may be found out years later.
  - The partners of the dead wait, take revenge, find a friend among the enemy, or walk over and end the war.
  - Children ask how many people somebody killed. Not everybody tells them the truth, but the chronicle does.
- **Deaths say where people lived,** not that they died there, and give their own age: "Celndil Dawnshade of Silverwatch, level 5
  warrior, aged 58, was slain by Thrarim Stonefoot".
- **Families:** nobody takes in more than six orphans at once, long lists of children are shortened, and the wedding and birth lines that
  turned up in almost every world are rarer and have more variants.
- In the live view, following someone shows what a war left them with.
- For front ends: `Simulation.Wars`, `BattleBeganEvent`, `WarbandHomeEvent` and `WarMomentEvent`.

## 0.10.1 (2026-12-23)

Nobody counts as an adult before 18. The same seeds give different worlds.

- **Goblins, orcs, half-orcs and humans now grow up at 18.** Before, goblins were adults at 8, orcs at 12, half-orcs at 14 and humans
  at 16. Until then nobody works, fights, marries or has children. The other peoples already grew up later, and beasts are unchanged.
- **Older children help.** From two thirds of the way to adulthood, which is 12 for most peoples, they gather food for the family.
- **Rebalanced,** so that villages keep going: goblins, orcs and half-orcs live longer, and they and humans have children more often.
- **Older saves still load.** Whoever was already grown is made older to match, with as many years left to live as before.
- A people added by a game grows up at 18 too, even if it asks for less (`SpeciesDefinition.AdultAge`).

## 0.10.0 (2026-12-23)

Families have stories now. The same seeds give different worlds. Older saves still load.

- **More than 50 family moments.** Births, marriages, affairs and deaths each have a true cause, and change something between the
  people involved.
- **Loose ends.** Secrets, vows, quarrels and promises are remembered, and come back years later:
  - A child of an affair is raised by the wrong father, until they see their own face across the fire or someone confesses.
  - Those who lose family to a killer may swear revenge. When the day comes, some kill, some are spared, and some find a child
    at the door and go home.
  - A parent who stays away from a wedding may come to see the baby, or leave it too late.
  - Whoever loved in silence can still marry the one they waited for.
- **Orphans are taken in by someone,** and the chronicle says why. Sometimes it is the one who killed their parents.
- **Affairs come out once,** and what happens then depends on who was deceived. Before, the same discovery was reported again and again.
- **Names are handed down.** Children can be named after someone the family has lost.
- **A quieter chronicle.** Rabbits, deer and other common beasts die without a line, which makes it about 70% shorter. A death says
  who is left behind, and children born together share a line.
- Children who were already there when a world begins now know who their parents are, so they cannot marry them.
- In the live view, following someone shows their loose ends, including those they don't know about themselves.
- For front ends: `Simulation.Families`, `CreatureSnapshot.Unfinished`, `BirthEvent` and `FamilyMomentEvent`.

## 0.9.0 (2026-12-23)

Magic now changes people's lives in many more ways. The same seeds give different worlds. Older saves still load.

- **More than 50 new moments for magical artifacts,** each growing out of something that really happened. They come at most once to the
  same person, and leave something changed.
  - **Long life:** its bearer can shake off the plague, outlive a child, share their years with a neighbour, or give them all to someone
    who is dying.
  - **Love:** it can warm a marriage that has gone cold or take someone who is married. Rivals pine, and the honest confess.
  - **Glory:** strangers move house to be near its bearer, villages change leaders, and one brave talk can end a war.
  - **Inspiration:** laments, unkind songs about the leader, painted halls, enemies who laugh together, and pupils who inherit.
  - **Battle:** it saves its bearer, starts fights by itself, warns of raids, and is fought over in duels.
  - **Shape-changers** fool thieves, and sometimes become a weapon when war comes.
  - **Illness:** the wrong person is blamed and driven out, and years later the truth comes too late.
  - **Madness:** the wise can resist it, family can step in, and the greedy make copies to fool thieves.
- **Magical things remember.** A new bearer can dream of a murdered one, and see the killer's face.
- About half of new artifacts are magical now, a little more than before.
- There is a new event, `MagicMomentEvent`.
- Things hidden by their owner are no longer described as taken from a grave.
- The README has a new section, "How stories are told", with the rules that everything in the game should follow.

## 0.8.0 (2026-12-23)

Tales go further astray, and some treasures are magical. The same seeds now give different worlds. Older saves still load.

- **No more fifty.** Every tale has a limit of its own, up to 50 above the truth, and numbers are told exactly: "forty-one trolls".
- **More to tell.** The simulation now remembers the scene and the reason of each deed, for example "slew a troll while badly
  wounded, to avenge Anna". There are tales about founders, robbers, thieves, relief caravans, great ages and mad people too.
- **The wrong reason.** Tellers can get the reason wrong. A hero whose kindness is told as greed is angry with the teller, and
  loses renown. When a greedy deed is told as a kind one, those who dislike the hero are sick of hearing it.
- **Magical artifacts.** Fewer than half of new artifacts are magical, and nobody knows until it shows. They can lengthen life, win
  a love that ends when they are lost, make someone admired, inspire songs and wonders, or strike harder. Some make people ill, and
  some do not keep their shape.
- **Madness.** Three kinds take hold of their bearer's mind: with power, confusion or greed. The mad start wars, kill, or vanish
  into the wilds, and go after their treasure when they lose it. Sensible leaders burn it, bury it, or send it to an enemy.
- Artifacts can break.
- `ArtifactSnapshot` has `Magic`, `MagicEffect` and `IsMagicKnown`, and `CreatureSnapshot` has `Obsession` and `ObsessionId`.
  In the live view, `l` marks known magic with a star.

## 0.7.3 (2026-12-23)

Nothing changes in the game. The same seeds give the same worlds, and older saves still load.

- The names of people, places, gangs, cults and artifacts now come from `Groundwork.Names`, in
  [Groundwork](https://github.com/progklb/groundwork) 0.17.0.
- A world loaded from an older save no longer knows which village and gang names it has used, so one can come up again.
- Run `git submodule update --init` after pulling.

## 0.7.2 (2026-12-22)

Nothing changes in the game. Saves from 0.7.0 and 0.7.1 still load, and the same seeds give the same worlds.

- The utility AI, genetics, needs, dice, event bus and pathfinding moved to
  [Groundwork](https://github.com/progklb/groundwork) 0.15.0, so other games can use them. `FantasySim.AI` and
  `FantasySim.Genetics` are gone.
- Run `git submodule update --init` after pulling.

## 0.7.1 (2026-12-22)

Nothing changes in the game. Saves from 0.7.0 still load, and the same seeds give the same worlds.

- `Keepsake` is now `Groundwork.Saves`, in the shared [Groundwork](https://github.com/progklb/groundwork) library. The random
  numbers, `GridPoint`, `OrderedMap`, `MathUtil` and `ValueNoise` moved there too, as `Groundwork.Foundation`.
- Groundwork is a git submodule. Run `git submodule update --init` after pulling.

## 0.7.0 (2026-12-22)

Worlds can be saved and loaded.

- **Save and load.** A loaded world carries on exactly as the original would have, down to the last dice roll. A world of
  twelve years takes about 3 MB and a second or so.
- **In the terminal.** `v` saves and `z` goes back to the last save. `--save NAME`, `--load NAME` and `--saves` do the same
  from the command line, and `--save-folder` keeps saves somewhere else.
- **Safe files.** A save only replaces the old one once it is complete, the one before it is kept as a backup, and a damaged
  file is noticed and the backup used instead.
- New standalone library `Keepsake`, which does the saving. It knows nothing about Fantasy Sim, so other games can use it.
- New `OrderedMap` in `FantasySim.Core`, a dictionary that always keeps the order things were added in.
- Fixed: people rebuilding their house were struck off their village until it was finished, so a village could seem to
  lose most of its people for a day.
- Fixed: the simulation could crash when a thief set out for a treasure in a village that had just been abandoned.
- Worlds from 0.6.0 seeds play out differently in this version.

## 0.6.0 (2026-12-22)

Peoples and beasts change with the land they live on.

- **Adaptation.** Every newborn is shaped a little by where and how its parents live: cold, hills, water, forest, marsh, open
  plains, ley lines, war or hunger. In villages that keep to themselves this adds up. Newcomers water it down.
- **New peoples.** When the children of a village are different enough, they become a people of their own, such as Frost
  Goblins or Cave Orcs, with their own ability scores, gifts and crafts. A new people can split again.
- **New beasts.** Rabbits, deer and other common animals split into kinds such as Rock Deer.
- **Kinship.** Kinds of one line can still marry and live together, but trust each other a little less than their own.
  They keep their ancestors' names, friendships and feuds.
- The chronicle and the saga tell how each new people came to be, and when one dies out.
- New standalone library `FantasySim.Evolution`.
- Snapshots include every kind with its ancestry and typical abilities, what is shaping each village, and `RootSpecies` for
  each creature. The live view has a family tree page (`e`), and the headless report lists the new kinds.
- `SimulationConfig.EvolutionSpeed` sets how fast it goes. 0 switches it off.
- Wolves, bears and other rare beasts no longer fill the chronicle by "dying out" several times a year.
- Worlds from 0.5.0 seeds play out differently in this version.

## 0.5.0 (2026-12-22)

Villages work for a living, and depend on each other.

- **Livelihoods.** People fish, fell timber, mine ore, forge tools, pick herbs and trap furs for a common store. They work at
  whatever is worth most, and each village gets better at what it does often, so it ends up known for something. Tools
  speed up work and arm fighters, herbs heal the sick, furs keep out the cold and timber mends roofs.
- **Prices and shortages.** Prices follow from what is in store against what is needed. Fishing grounds, woods and iron veins
  can run out.
- **Caravans.** Villages swap what they have for what they lack. Trade builds trust, and kind villages send food to starving
  neighbours. Mean ones are remembered for it.
- **Roads.** Paths that are walked often turn into roads, get a name, and are quicker to travel. Unused ones grow over.
- **Robbers.** Hungry, homeless and selfish people form gangs beside busy routes. Caravans hand over their goods or fight.
- **Real quarrels.** Villages no longer fall out over causes picked from a list. They quarrel over land and water they both
  use, over grain withheld in a famine, and over insults to the gods.
- New buildings: smithies and markets. Longhouses are now really built, with timber from the common store.
- Fixed: a village whose middle fell in a lake or on a mountain was cut off from diplomacy.
- New standalone library `FantasySim.Economy`.
- Snapshots include each village's economy, caravans, trade routes, gangs, ore, fish and roads. The live view has a trade
  page (`t`), draws roads, and marks caravans and robbers. The headless report lists the trade routes.
- Worlds from 0.4.0 seeds play out differently in this version, and hold about a quarter more people.

## 0.4.0 (2026-12-22)

Things get names, and deeds become stories.

- **Artifacts.** Weapons earn names in great deeds, and master smiths make swords, crowns, harps and more. Each one keeps
  its full history. They are inherited, looted, stolen, given to seal alliances, buried and lost. They help their bearer
  in a fight and in winning the leadership of a village.
- **Quests and thefts.** Bold people search for lost treasures and the unscrupulous open graves. Thieves plan raids on other
  villages, and the robbed try to take their treasure back, by stealth or by war.
- **Tales.** Great deeds are told in the evenings, spread between villages and grow with each telling. Newborns are
  named after heroes. The simulation always knows what really happened.
- **Sagas.** History is divided into named ages, each told in a paragraph. See `sim.Saga.Tell()`.
- New standalone library `FantasySim.Legends`.
- Snapshots include artifacts and tales. The live view has a lore page (`l`), and the headless report ends with the
  treasures, the tales and the saga of the world.
- Worlds from 0.3.0 seeds play out differently in this version.

## 0.3.0 (2026-12-22)

Villages have neighbours, and neighbours have grudges.

- **Diplomacy.** Villages remember killings, thefts, schisms and quarrels, and trust those they share blood, customs or
  enemies with. Leaders decide by temperament whether to ally, demand tribute, go to war or betray an ally.
- **War.** Warbands muster behind a captain, march, raid and carry food home. Defenders choose together to stand
  or run. Wars end in stalemate, victory or tribute, followed by a truce, and tributaries may rebel later.
- Captains and defenders can earn names such as "the Conqueror" and "the Shield", and traitors "the Oathbreaker".
- "Bearsbane" now takes a seasoned fighter, so fewer people carry it.
- New standalone library `FantasySim.Diplomacy`.
- Snapshots include relations, wars and warbands. The live view lists wars, marks marching fighters in dark red and
  shows how the village of the person you follow stands with its neighbours. The headless report lists every war.
- Worlds from 0.2.0 seeds play out differently in this version.

## 0.2.0 (2026-12-22)

Villages grow up, and get beliefs.

- **Healthier villages.** Guards only pick fights they can win, and beasts let fleeing people go. Children always
  belong to a household, orphans are taken in, homeless people and migrants travel to a village of their kind,
  dying hamlets move in with a neighbour, and crowded villages send settlers to found new ones. Hungry villagers
  eat at a neighbour's table. Plague can be survived and leaves survivors immune.
- **Culture.** Villages keep food taboos, one honoured calling, yearly rites and virtues. Children learn them from
  parents and neighbours. Heroes, plagues, famines and cold winters create new ones, and neglected ones die out.
- **Religion.** People have faith (how sure they are) and devotion (love or hatred of the gods). They judge every
  divine act by whom it helped or hurt. In hard times they pray, and answered prayers win worship. Prophets found
  cults that worship or defy the gods, rebels tear down shrines, and divided villages can split.
- New standalone library `FantasySim.Beliefs`.
- Snapshots now include traditions, worship, cults and open prayers. The live view shows them, and `a` answers the
  loudest prayer.
- Worlds from 0.1.0 seeds play out differently in this version.

## 0.1.0 (2026-12-22)

First version.

- Self-running fantasy world: needs, utility AI, D&D-style stats, genetics, magic, combat, villages, ecology,
  weather and a written chronicle.
- Public API: snapshots, events and divine commands.
- Terminal runner with a live map and a headless mode.
- Fixed a crash when a creature reached remembered food that was already gone.
- Presentation in `docs/how-fantasy-sim-works.pdf`.
