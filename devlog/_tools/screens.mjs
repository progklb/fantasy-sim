// Turns captured terminal screens (.ansi, from TerminalShot) into pictures in assets/screens.
// Usage: node devlog/_tools/screens.mjs IN.ansi NAME [firstColumn firstRow columns rows]
// The last four cut out a part, for a close-up of the side panel for example (it starts at column 97).
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const site = path.dirname(path.dirname(fileURLToPath(import.meta.url)));
const [source, name, ...cut] = process.argv.slice(2);
const browser = await chromium.launch({ executablePath: process.env.CHROME }), page = await browser.newPage();
const picture = await page.evaluate(([text, cut]) => {
  const steps = [0, 95, 135, 175, 215, 255];
  const colour = n => n < 16 ? '#e6e6e6' : n < 232 ? `rgb(${[36, 6, 1].map(k => steps[Math.floor((n - 16) / k) % 6]).join()})` : `rgb(${Array(3).fill(8 + (n - 232) * 10).join()})`;
  const rows = [[]];
  let fg = '#e6e6e6', bg = null;
  for (const [, escape, kind, char] of text.matchAll(/\x1b\[([0-9;?]*)([A-Za-z])|([^\x1b])/gsu)) {
    if (char === '\n') rows.push([]);
    else if (char) rows.at(-1).push([char, fg, bg]);
    else if (kind === 'm') {
      const codes = escape.split(';').map(Number);
      for (let i = 0; i < codes.length; i++) {
        if (codes[i] === 0) { fg = '#e6e6e6'; bg = null; }
        else if (codes[i] === 38) { fg = colour(codes[i + 2]); i += 2; }
        else if (codes[i] === 48) { bg = colour(codes[i + 2]); i += 2; }
      }
    }
  }
  while (rows.length && rows.at(-1).every(c => c[0] === ' ')) rows.pop();
  const [x0, y0, w, h] = cut.length ? cut : [0, 0, Math.max(...rows.map(r => r.length)), rows.length];
  const size = cut.length ? 2 : 1, cw = 12 * size, ch = 24 * size, pad = 20 * size;
  const canvas = document.createElement('canvas'), g = canvas.getContext('2d');
  canvas.width = w * cw + 2 * pad; canvas.height = h * ch + 2 * pad;
  g.fillStyle = '#1c1f21'; g.fillRect(0, 0, canvas.width, canvas.height);
  g.font = `${19 * size}px "JetBrains Mono", Menlo, "DejaVu Sans Mono", monospace`; g.textAlign = 'center'; g.textBaseline = 'middle';
  rows.slice(y0, y0 + h).forEach((row, y) => row.slice(x0, x0 + w).forEach(([char, f, b], x) => {
    const X = pad + x * cw, Y = pad + y * ch;
    if (b) { g.fillStyle = b; g.fillRect(X, Y, cw, ch); }
    g.fillStyle = f;
    if (char === '─') g.fillRect(X, Y + ch / 2 - size, cw, 2 * size);
    else if (char === '█') g.fillRect(X, Y + 3 * size, cw, ch - 6 * size);
    else if (char === '░') { g.globalAlpha = .45; g.fillRect(X, Y, cw, ch); g.globalAlpha = 1; }
    else if (char !== ' ') g.fillText(char, X + cw / 2, Y + ch / 2 + size);
  }));
  return canvas.toDataURL('image/webp', .9);
}, [fs.readFileSync(source, 'utf8').replace(/\r/g, ''), cut.map(Number)]);
fs.mkdirSync(path.join(site, 'assets/screens'), { recursive: true });
fs.writeFileSync(path.join(site, 'assets/screens', name + '.webp'), Buffer.from(picture.split(',')[1], 'base64'));
await browser.close();
