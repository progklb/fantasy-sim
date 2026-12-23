// Draws a packed world as an isometric picture. Used by render.mjs; needs nothing but a canvas.
const SEA = '#14566e';
const ROOF = { human: '#c4452f', elf: '#3f9c78', dwarf: '#61738f', orc: '#8b5528', halfling: '#e0ae3c', goblin: '#93a22f',
  'frost-goblin': '#c3e6f2', 'cave-goblin': '#7d7787', halfelf: '#c4452f', halforc: '#8b5528' };
const SKIN = { human: '#f0c39a', elf: '#f6dcc0', dwarf: '#dd9a68', orc: '#86a84e', halfling: '#f2cda2', goblin: '#b4cf3f' };
const COAT = ['#d8482f', '#2f6fae', '#e9b93a', '#7d4f9c', '#f4efe2', '#2f8f7a'];
const TOP = [null, '#2f8ea3', '#ecd9a0', '#8cbf52', '#6da646', '#7a9a58', '#e6c777', '#a5b25a', '#9a978f', '#e6eef0'];

const hex = c => [1, 3, 5].map(i => parseInt(c.slice(i, i + 2), 16));
const tone = (c, k) => { const a = hex(c); return `rgb(${a.map(v => Math.round(k < 0 ? v * (1 + k) : v + (255 - v) * k)).join()})`; };
const noise = (x, y, k = 0) => { let n = (x * 374761393 + y * 668265263 + k * 1274126177) | 0; n = Math.imul(n ^ (n >>> 13), 1274126177); return ((n ^ (n >>> 16)) >>> 0) / 4294967296; };

/** Draws the world so that map tile (cx, cy) lands in the middle of the canvas. `z` is the width of half a tile. */
function drawWorld(canvas, world, { cx, cy, z = 16, labels = true, font = 'serif', sea = SEA, labelScale = 1, people = true }) {
  const g = canvas.getContext('2d'), { w, h } = world, u = z / 16;
  g.fillStyle = sea; g.fillRect(0, 0, canvas.width, canvas.height);
  const terrain = (x, y) => x < 0 || y < 0 || x >= w || y >= h ? 0 : +world.t[y * w + x];
  const lift = (x, y) => { const t = terrain(x, y); if (t === 0) return -5; if (t === 1) return -2; const e = world.e[y * w + x];
    return t === 2 ? 2 : 4 + Math.max(0, e - 38) * .42 + (t === 8 ? 10 : 0); };
  const ox = canvas.width / 2 - (cx - cy) * z, oy = canvas.height / 2 - (cx + cy) * z / 2 + 12 * u;
  const at = (x, y) => [ox + (x - y) * z, oy + (x + y) * z / 2 - lift(Math.round(x), Math.round(y)) * u];
  const poly = (c, ...p) => { g.fillStyle = c; g.beginPath(); p.forEach(([a, b], i) => i ? g.lineTo(a, b) : g.moveTo(a, b)); g.closePath(); g.fill(); };
  const oval = (c, a, b, rx, ry = rx) => { g.fillStyle = c; g.beginPath(); g.ellipse(a, b, rx, ry, 0, 0, 7); g.fill(); };

  const on = {}, folk = {};
  for (const s of world.s) on[s[1] + ',' + s[2]] = s;
  if (people) for (const c of world.c) (folk[c[1] + ',' + c[2]] ||= []).push(c);
  const species = Object.fromEntries(world.v.map(v => [v[0], v[2]]));

  const tree = (px, py, k, cold, dark) => {
    oval('rgba(20,40,30,.22)', px + 4 * u * k, py + 1 * u, 6 * u * k, 2.6 * u * k);
    if (cold) { const c = '#3f7a66';
      for (const [dy, r] of [[0, 6], [-6, 5], [-12, 3.6]]) { poly(tone(c, -.2), [px, py + (dy - 9) * u * k], [px + r * u * k, py + dy * u * k], [px, py + (dy + 1.5) * u * k]); poly(tone(c, .1), [px, py + (dy - 9) * u * k], [px - r * u * k, py + dy * u * k], [px, py + (dy + 1.5) * u * k]); }
      poly('#f3f8f8', [px, py - 21 * u * k], [px + 2 * u * k, py - 16.5 * u * k], [px - 2.4 * u * k, py - 16 * u * k]); return; }
    g.fillStyle = '#6b4a30'; g.fillRect(px - u * k, py - 6 * u * k, 2 * u * k, 6 * u * k);
    const c = ['#3f7d38', '#4c8d3d', '#357045'][dark];
    oval(tone(c, -.22), px + 1.2 * u * k, py - 10 * u * k, 6.4 * u * k, 6.4 * u * k); oval(c, px - .4 * u * k, py - 11 * u * k, 5.6 * u * k, 5.6 * u * k); oval(tone(c, .2), px - 2 * u * k, py - 13 * u * k, 2.8 * u * k, 2.5 * u * k);
  };
  // A gabled house: sizes in units, (px, py) is the middle of its floor.
  const house = (px, py, a, b, wall, roof, wallC, roofC) => {
    const e = [a, a / 2], f = [-b, b / 2], P = (i, j, up) => [px + (e[0] * i + f[0] * j) * u, py + (e[1] * i + f[1] * j - up) * u];
    poly('rgba(25,35,30,.25)', P(-1, 1, 0), P(1, 1, 0), P(1.5, .2, 0), P(1.3, -1, 0), P(0, -1, 0));
    poly(tone(wallC, .06), P(-1, 1, 0), P(1, 1, 0), P(1, 1, wall), P(-1, 1, wall));
    poly(tone(wallC, -.25), P(1, 1, 0), P(1, -1, 0), P(1, -1, wall), P(1, 0, wall + roof), P(1, 1, wall));
    poly(tone(roofC, -.18), P(-1, -1, wall), P(1, -1, wall), P(1, 0, wall + roof), P(-1, 0, wall + roof));
    poly(tone(roofC, .1), P(-1.12, 1.18, wall - 1), P(1.12, 1.18, wall - 1), P(1.12, 0, wall + roof), P(-1.12, 0, wall + roof));
    poly('#4a3226', P(-.2, 1, 0), P(.25, 1, 0), P(.25, 1, wall * .72), P(-.2, 1, wall * .72));
  };
  const build = (s, px, py) => {
    const c = ROOF[species[s[3]]] || '#b98a5a';
    switch (s[0]) {
      case 'Hut': house(px, py, 6.6, 5.6, 6, 7, '#efe0c2', c); break;
      case 'Longhouse': house(px, py - 1, 12, 7, 8, 11, '#e2c79c', c); break;
      case 'Smithy': house(px, py, 7, 6, 7, 5, '#9b948d', '#4d4a50'); g.fillStyle = '#6d655f'; g.fillRect(px + 2 * u, py - 20 * u, 4 * u, 11 * u); oval('#ff9a3c', px - 4 * u, py - 1 * u, 2 * u); oval('rgba(240,240,240,.5)', px + 6 * u, py - 25 * u, 4 * u, 3 * u); oval('rgba(240,240,240,.35)', px + 11 * u, py - 31 * u, 5 * u, 4 * u); break;
      case 'Market': for (const [dx, dy, k] of [[-6, -1, '#d8482f'], [6, 1, '#2f6fae']]) { const X = px + dx * u, Y = py + dy * u; poly('#8a6240', [X - 5 * u, Y - 4 * u], [X, Y - 1.5 * u], [X + 5 * u, Y - 4 * u], [X + 5 * u, Y], [X, Y + 2.5 * u], [X - 5 * u, Y]);
        poly('#fbf6ea', [X - 7 * u, Y - 9 * u], [X, Y - 13 * u], [X + 7 * u, Y - 9 * u], [X, Y - 5 * u]); poly(k, [X - 7 * u, Y - 9 * u], [X - 3.5 * u, Y - 11 * u], [X + 3.5 * u, Y - 7 * u], [X, Y - 5 * u]); } break;
      case 'Shrine': for (const [dx, dy] of [[-6, -1], [0, -5], [6, -1], [0, 4]]) { g.fillStyle = '#d9dde0'; g.fillRect(px + (dx - 1.5) * u, py + (dy - 11) * u, 3 * u, 11 * u); g.fillStyle = '#a7b0b8'; g.fillRect(px + dx * u, py + (dy - 11) * u, 1.5 * u, 11 * u); } oval('#fff2a8', px, py - 9 * u, 3 * u); break;
      case 'Well': oval('#8d8a86', px, py - 2 * u, 5 * u, 3 * u); oval('#2f8ea3', px, py - 3.4 * u, 3.4 * u, 1.8 * u); poly('#8b5528', [px - 6 * u, py - 9 * u], [px, py - 13 * u], [px + 6 * u, py - 9 * u], [px, py - 7 * u]); break;
      case 'WizardTower': g.fillStyle = '#b8b3c4'; g.fillRect(px - 5 * u, py - 26 * u, 5 * u, 27 * u); g.fillStyle = '#8b849c'; g.fillRect(px, py - 26 * u, 5 * u, 27 * u); poly('#5a3f92', [px - 7 * u, py - 25 * u], [px, py - 42 * u], [px + 7 * u, py - 25 * u], [px, py - 22 * u]); break;
      case 'Campfire': oval('#ff9a3c', px, py - 3 * u, 3 * u, 4 * u); break;
    }
  };

  for (let sum = 0; sum < w + h - 1; sum++) for (let x = Math.max(0, sum - h + 1); x <= Math.min(w - 1, sum); x++) {
    const y = sum - x, t = terrain(x, y); if (t === 0) continue;
    const [px, py] = at(x, y); if (px < -4 * z || px > canvas.width + 4 * z || py < -4 * z || py > canvas.height + 6 * z) continue;
    const L = lift(x, y), r = noise(x, y), i = y * w + x, q = z / 2, key = x + ',' + y;
    const N = [px, py - q], E = [px + z, py], S = [px, py + q], W = [px - z, py], o = .6;
    if (t === 1) {
      const rim = [[1, 0], [0, 1], [-1, 0], [0, -1]].filter(([a, b]) => terrain(x + a, y + b) === 0).length;
      poly(tone('#2f8ea3', rim ? -.12 : r * .1), [N[0], N[1] - o], [E[0] + o, E[1]], [S[0], S[1] + o], [W[0] - o, W[1]]);
      g.strokeStyle = 'rgba(255,255,255,.5)'; g.lineWidth = 1.6 * u;
      for (const [a, b, A, B] of [[-1, 0, W, N], [0, -1, N, E]]) if (terrain(x + a, y + b) > 1) { g.beginPath(); g.moveTo(...A); g.lineTo(...B); g.stroke(); }
      if (r > .86) { g.strokeStyle = 'rgba(255,255,255,.35)'; g.lineWidth = u; g.beginPath(); g.moveTo(px - 5 * u, py); g.quadraticCurveTo(px, py - 3 * u, px + 5 * u, py); g.stroke(); }
      continue;
    }
    let c = TOP[t]; if (t === 8 && world.e[i] > 86) c = '#eef3f5';
    const side = t === 2 ? '#c9a86a' : t === 9 ? '#b9c7cf' : t >= 7 ? '#8c8069' : '#9a7148';
    for (const [a, b, A, B, k] of [[0, 1, W, S, -.02], [1, 0, S, E, -.3]]) { const d = (L - lift(x + a, y + b)) * u; if (d > 0) poly(tone(side, k), A, B, [B[0], B[1] + d], [A[0], A[1] + d]); }
    poly(tone(c, (r - .5) * .1), [N[0], N[1] - o], [E[0] + o, E[1]], [S[0], S[1] + o], [W[0] - o, W[1]]);
    const s = on[key];
    if (world.r[i] === '1') { g.strokeStyle = '#c79a5e'; g.lineWidth = 6 * u; g.lineCap = 'round'; let any = 0;
      for (const [a, b] of [[1, 0], [0, 1], [-1, 0], [0, -1], [1, 1], [-1, -1], [1, -1], [-1, 1]]) { const X = x + a, Y = y + b; if (X < 0 || Y < 0 || X >= w || Y >= h || world.r[Y * w + X] !== '1') continue; if (a && b && (world.r[y * w + X] === '1' || world.r[Y * w + x] === '1')) continue; any = 1; g.beginPath(); g.moveTo(px, py); g.lineTo(px + (a - b) * z / 2, py + (a + b) * z / 4); g.stroke(); }
      if (!any) oval('#c79a5e', px, py, 6 * u, 3 * u); }
    if ((s && s[0] === 'Farm') || (!s && world.p[i] === 'c')) { poly('#b98c4a', [px, py - q * .86], [px + z * .86, py], [px, py + q * .86], [px - z * .86, py]); g.strokeStyle = '#f0ca55'; g.lineWidth = 2.6 * u; g.lineCap = 'round';
      for (const k of [-.5, -.17, .17, .5]) { g.beginPath(); g.moveTo(px + (k - .55) * z * .75, py + (k + .55) * q * .75 - 2 * u); g.lineTo(px + (k + .55) * z * .75, py + (k - .55) * q * .75 - 2 * u); g.stroke(); } }
    else if (s) build(s, px, py);
    else if (t === 8) { const H = (16 + r * 14) * u, m = '#8b8a8c'; poly(tone(m, .18), [px - z * .85, py + 2 * u], [px - 1 * u, py - H], [px + 1 * u, py + q]); poly(tone(m, -.25), [px + z * .85, py + 2 * u], [px - 1 * u, py - H], [px + 1 * u, py + q]); poly('#fff', [px - 1 * u, py - H], [px - z * .3, py - H * .58], [px, py - H * .5]); poly('#d5e0e8', [px - 1 * u, py - H], [px + z * .3, py - H * .58], [px, py - H * .5]); }
    else if (world.r[i] !== '1') {
      const n = +world.n[i];
      if (n > 0 && (t === 4 || r > .45)) { const count = t === 4 ? (n > 4 ? 3 : 2) : 1; for (let k = 0; k < count; k++) tree(px + (noise(x, y, k + 3) - .5) * z * .95, py + ((k + .5) / count - .5) * q * 1.1, .72 + noise(x, y, k + 9) * .4, t === 9 || (t === 7 && r > .6), Math.floor(noise(x, y, k + 5) * 3)); }
      else if (t === 9 && r > .72) tree(px, py, .8, true, 0);
      else if (world.p[i] === 'b') for (const [a, b] of [[-5, 1], [4, -1]]) { oval('#4f8a3c', px + a * u, py + (b - 2) * u, 4 * u, 3 * u); oval('#c93a4a', px + (a + 1) * u, py + (b - 3) * u, 1.1 * u); oval('#c93a4a', px + (a - 2) * u, py + (b - 1.6) * u, 1.1 * u); }
      else if (world.p[i] === 'g') { g.strokeStyle = '#e9cf6a'; g.lineWidth = 1.2 * u; for (let k = -3; k < 4; k++) { g.beginPath(); g.moveTo(px + k * 2.4 * u, py + 2 * u); g.lineTo(px + (k * 2.4 + 1) * u, py - 4 * u); g.stroke(); } }
      else if (world.p[i] === 'm') oval('#b99cf5', px, py - 2 * u, 2.4 * u);
      else if (t === 3 && r > .8) { g.fillStyle = r > .9 ? '#fff' : '#ffe26a'; for (const [a, b] of [[-4, 0], [2, 2], [5, -2]]) g.fillRect(px + a * u, py + b * u, 1.5 * u, 1.5 * u); }
    }
    (folk[key] || []).slice(0, 4).forEach((f, k) => {
      const X = px + (noise(f[4], 1) - .5) * z * 1.1, Y = py + (noise(f[4], 2) * .5 + .25) * q, sp = f[0];
      const B = (c2, a, b, W2, H2) => { g.fillStyle = c2; g.fillRect(X + a * u, Y + b * u, W2 * u, H2 * u); };
      if (f[3]) { oval('rgba(20,30,20,.3)', X + 1 * u, Y, 2.6 * u, 1.2 * u); B(COAT[f[4] % 6], -1.7, -5.5, 3.4, 5.5); oval(SKIN[sp] || '#f0c39a', X, Y - 7 * u, 1.9 * u); if (f[5]) { B('#5a4030', 2.2, -12, .7, 12); B('#d8482f', 2.9, -12, 4, 2.6); } }
      else if (sp === 'dragon') { poly('#8f2434', [X, Y - 10 * u], [X - 20 * u, Y - 26 * u], [X - 10 * u, Y - 6 * u]); poly('#b8323c', [X, Y - 10 * u], [X + 20 * u, Y - 28 * u], [X + 12 * u, Y - 6 * u]); oval('#d8482f', X, Y - 6 * u, 10 * u, 5 * u); oval('#d8482f', X - 11 * u, Y - 11 * u, 4 * u, 3 * u); }
      else if (sp === 'troll') { oval('#5f7f5a', X, Y - 6 * u, 5 * u, 6 * u); oval('#6f9068', X, Y - 13 * u, 3.2 * u); }
      else { const [c2, k2] = { rabbit: ['#fff', .55], deer: ['#b57a45', 1], boar: ['#5e4538', .95], wolf: ['#8b939c', 1], bear: ['#6b4a30', 1.4], unicorn: ['#fdf3fb', 1.2] }[sp] || ['#999', 1]; oval(c2, X, Y - 3 * u * k2, 3.6 * u * k2, 2 * u * k2); oval(c2, X - 3.4 * u * k2, Y - 5 * u * k2, 1.5 * u * k2); B(c2, -2.4 * k2, -2.4 * k2, 1 * k2, 2.6 * k2); B(c2, 1.6 * k2, -2.4 * k2, 1 * k2, 2.6 * k2); }
    });
  }

  if (labels) for (const [, name, sp, x, y] of world.v) {
    const [px, py0] = at(x, y), k = labelScale, py = py0 - 34 * u;
    g.font = `600 ${24 * k}px ${font}`; g.textBaseline = 'middle'; g.textAlign = 'center';
    const W = g.measureText(name).width / 2 + 13 * k, H = 17 * k;
    if (px - W < 0 || px + W > canvas.width || py - H < 0 || py > canvas.height) continue; // no cut-off names
    g.fillStyle = '#10313d'; g.fillRect(px - 1 * k, py, 2 * k, 30 * u);
    poly('#fffdf6', [px - W, py - H], [px + W, py - H], [px + W, py + H], [px + 7 * k, py + H], [px, py + H + 8 * k], [px - 7 * k, py + H], [px - W, py + H]);
    g.fillStyle = ROOF[sp] || '#999'; g.fillRect(px - W, py - H, 2 * W, 5 * k); g.fillStyle = '#10313d'; g.fillText(name, px, py + 3 * k);
  }
}
