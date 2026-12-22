# Changelog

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
