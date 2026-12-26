# The devlog

The site at https://progklb.github.io/fantasy-sim/. Every push to `main` that touches this folder publishes it
(`.github/workflows/devlog.yml`). It is a plain [Jekyll](https://jekyllrb.com) site: entries are Markdown files in `_entries/`.

Nearly every entry is about one version, and shows the same world in it: seed 42, at midsummer of year 12. That way readers can
compare versions, and every picture and quote is real.

## Entries that are not about a version

A look at a tool or a sketch of the front end is an entry too, without a `version` and without a world. Give it these instead:

- `label`: one short word for the front page, where the others have their version, and `kind`, the line under the title.
- `cover` and `cover_alt`: the wide picture at the top, 2000 by 960, in `assets/screens/`.
- `assets/share/<slug>.jpg`, 1200 by 630, for social media, and `assets/emblems/<slug>.svg`, the thumbnail.

`2026-12-26-one-village-ten-looks.md` is an example. Steps 4 to 6 below apply to it as well.

## Adding an entry

Do this once the version is finished, tagged or about to be.

1. **Run the world.** This writes the world that gets drawn, and the full chronicle to find stories in. Takes a minute or two.

   ```
   dotnet run --project devlog/_tools/WorldExport -c Release -- devlog/_worlds/0.8.0.json chronicle.txt
   ```

2. **Write the entry**, `_entries/0.8.0-short-title.md`. Copy an older one for the layout.
   - `slug` becomes the address, so never change it after publishing.
   - `view` is where the close-up looks: the map position of a village, then optionally the zoom (34 if left out).
   - `summary` is what people see next to the link on social media.
   - Say what changed in plain words, then show it with one story from the chronicle. Quote the chronicle word for word.
   - `{:.chronicle}` above a list makes a timeline. `{:.tale}` puts the truth beside what people say.

3. **Draw the pictures**: the island, the close-up and the card for social media. Needs Node.

   ```
   npm install --prefix devlog/_tools && npx --prefix devlog/_tools playwright install chromium
   node devlog/_tools/pictures.mjs 0.8.0
   ```

4. **Add screenshots of the game itself**, at least one per entry, so the [looks page](https://progklb.github.io/fantasy-sim/looks/)
   shows how the game changes over time. Any picture works: a screenshot of the terminal, or of the Godot front end once there is one.
   - Put it in `assets/screens/`, for example `0.8.0-village.webp`.
   - List it under `screens` in the entry, with `alt` (what is in it) and `caption`. That puts it on the looks page.
     `close: true` keeps a close-up off that page.
   - Show it in the text with `{% include screen.html n=0 %}`, where 0 is the first in the list.

   To capture the terminal game at the same moment as the island picture, use a terminal window of about 186 by 57 characters:

   ```
   dotnet run --project devlog/_tools/TerminalShot -c Release -- screen.ansi lore Calwyn
   node devlog/_tools/screens.mjs screen.ansi 0.8.0-terminal
   ```

5. **Draw the thumbnail** for the version history on the front page: `assets/emblems/0.8.0.svg`, a 96 by 96 picture of one
   object from the entry's story (0.8.0 has the dagger). Flat shapes on a coloured background, no text, and clear at 64 pixels.
   Pick an object and background that the entries next to it don't have. Without a file, the row shows the close-up of the island.

6. **Look at it**: `gem install jekyll -v 4.4.1`, then `jekyll serve -s devlog -d _site` and open http://localhost:4000/fantasy-sim/.

Fixes don't need an entry of their own. Mention them in the next one if they changed the world.
