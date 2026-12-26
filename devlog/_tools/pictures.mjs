// Draws every picture the devlog uses from the worlds in _worlds, and counts what is in them.
// Usage: npm install --prefix devlog/_tools && node devlog/_tools/pictures.mjs [version ...]
// Set CHROME to use a Chrome that is already installed instead of Playwright's own.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const tools = path.dirname(fileURLToPath(import.meta.url)), site = path.dirname(tools);
const file = (...p) => path.join(site, ...p);
const only = process.argv.slice(2);
const font = n => fs.readFileSync(file('assets/fonts', n)).toString('base64');

const browser = await chromium.launch({ executablePath: process.env.CHROME }), page = await browser.newPage();
await page.setContent(`<style>
@font-face{font-family:Grenze;font-weight:600;src:url(data:font/woff2;base64,${font('grenze-gotisch-latin-600-normal.woff2')})}
@font-face{font-family:Alegreya;font-weight:400;src:url(data:font/woff2;base64,${font('alegreya-sans-latin-400-normal.woff2')})}
</style><canvas></canvas>`);
await page.addScriptTag({ path: path.join(tools, 'world.js') });
await page.evaluate(() => Promise.all([document.fonts.load('600 40px Grenze'), document.fonts.load('400 30px Alegreya')]));

const save = (name, url) => fs.writeFileSync(file(name), Buffer.from(url.split(',')[1], 'base64'));
const counts = fs.existsSync(file('_data/worlds.json')) ? JSON.parse(fs.readFileSync(file('_data/worlds.json'))) : {};

for (const name of fs.readdirSync(file('_entries')).sort()) {
  const front = fs.readFileSync(file('_entries', name), 'utf8').split('---')[1];
  const field = k => front.match(new RegExp(`^${k}: *"?(.*?)"?$`, 'm'))?.[1];
  const version = field('version'), title = field('title');
  if (!version) continue; // an entry about something else than a version brings its own pictures
  if (only.length && !only.includes(version)) continue;
  const [cx, cy, z = 34] = field('view').replace(/[[\]]/g, '').split(',').map(Number);
  const world = JSON.parse(fs.readFileSync(file('_worlds', version + '.json')));
  const draw = (w, h, view, type, q, card) => page.evaluate(([world, w, h, view, type, q, card]) => {
    const c = document.querySelector('canvas'); c.width = w; c.height = h;
    drawWorld(c, world, { font: 'Grenze', ...view });
    if (card) {
      const g = c.getContext('2d'), top = h - 178;
      g.fillStyle = '#14566e'; g.fillRect(0, top, w, 178); g.fillStyle = '#f0ca55'; g.fillRect(0, top, w, 6);
      g.textAlign = 'left'; g.textBaseline = 'alphabetic'; g.fillStyle = '#fff';
      let size = 82; do g.font = `600 ${--size}px Grenze`; while (g.measureText(card.title).width > w - 112);
      g.fillText(card.title, 56, top + 92);
      g.fillStyle = '#d5e9ef'; g.font = '400 32px Alegreya'; g.fillText(`Fantasy Sim devlog, version ${card.version}`, 56, top + 143);
    }
    return c.toDataURL(type, q);
  }, [world, w, h, view, type, q, card]);
  save(`assets/worlds/${version}.webp`, await draw(2400, 1180, { cx: 47.5, cy: 25, z: 16.4, labelScale: 1.35 }, 'image/webp', .8));
  save(`assets/worlds/${version}-close.webp`, await draw(2000, 960, { cx, cy, z: z * 1.25, labelScale: 1.7 }, 'image/webp', .8));
  // The card's lower part is covered by the title, so the view is centred on what is left above it.
  save(`assets/share/${version}.jpg`, await draw(1200, 630, { cx: cx + 89 / z, cy: cy + 89 / z, z, labelScale: 1.35 }, 'image/jpeg', .88, { title, version }));
  counts[version] = { people: world.c.filter(c => c[3]).length, villages: world.v.length,
    buildings: world.s.filter(s => s[0] !== 'Farm' && s[0] !== 'Campfire').length, farms: world.s.filter(s => s[0] === 'Farm').length,
    roads: [...world.r].filter(r => r === '1').length };
  console.log(version, JSON.stringify(counts[version]));
}
fs.writeFileSync(file('_data/worlds.json'), JSON.stringify(counts, null, 2) + '\n');
await browser.close();
