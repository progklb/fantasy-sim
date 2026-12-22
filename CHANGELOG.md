# Changelog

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
