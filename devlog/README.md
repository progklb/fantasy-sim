# The devlog

The site at https://progklb.github.io/fantasy-sim/. Every push to `main` that touches this folder publishes it
(`.github/workflows/devlog.yml`). It is a plain [Jekyll](https://jekyllrb.com) site: entries are Markdown files in `_entries/`.

Every entry is about one version, and shows the same world in it: seed 42, at midsummer of year 12. That way readers can
compare versions, and every picture and quote is real.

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

4. **Look at it**: `gem install jekyll -v 4.4.1`, then `jekyll serve -s devlog -d _site` and open http://localhost:4000/fantasy-sim/.

Fixes don't need an entry of their own. Mention them in the next one if they changed the world.
