// U-44: golden tree vectors for the C# tree generator, printed from the TS game in Node.
// node tools/trees/tree_vectors.mjs <TS game dir> <packs dir> fixtures/trees <ts commit>
//   e.g. node tools/trees/tree_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game C:/Users/Drew/Projects/SA_Unity/packs fixtures/trees a696dcf
// (packs/synth and packs/vail at the builds the fixtures name; nothing is written in the TS checkout)
// Bundles the TS tree code (stands, stemGrow, species, widths, trim, lineCanopy) and Pack with the TS checkout's esbuild,
// loads each pack the way the game does (baked tree lines, cover levels as the forest gate), and per chosen cell writes
// the generated stems and the per-tree draws Vegetation.prepare / trimTile make. Vegetation itself needs a renderer, so
// its prepare and trimTile are copied below (same text, TS Vegetation.ts).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, PACKS, OUT, COMMIT] = process.argv.slice(2);
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const { installPackLoaders, decodePng } = await import(pathToFileURL(path.join(GAME, 'tools', 'png.mjs')).href);
installPackLoaders();

const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'treevec-')), 'trees.mjs');
await build({
  stdin: {
    contents: `export { Pack } from './src/pack/Pack.ts';
export { generateStems } from './src/world/trees/stands.ts';
export { stemArea, growRatio } from './src/world/trees/stemGrow.ts';
export { SPECIES, speciesFor, variantFor, crownRadius, hash01 } from './src/world/trees/species.ts';
export { crownWidthsOf } from './src/world/trees/widths.ts';
export { standGate, treeTrim } from './src/world/trees/trim.ts';
export { lineCanopy } from './src/world/trees/lineCanopy.ts';`,
    resolveDir: GAME, loader: 'ts',
  },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const T = await import(pathToFileURL(bundle).href);

/** FNV-1a 32 over a typed array's bytes */
function fnv(a) {
  const b = new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
  let h = 0x811c9dc5;
  for (let i = 0; i < b.length; i++) h = Math.imul(h ^ b[i], 0x01000193);
  return (h >>> 0).toString(16).padStart(8, '0');
}
const every = (n, k = 150) => { const s = Math.max(1, Math.floor(n / k)), out = []; for (let i = 0; i < n; i += s) out.push(i); if (n && out[out.length - 1] !== n - 1) out.push(n - 1); return out; };
const rows = (a, w, n) => every(n).map((i) => [i, ...Array.from(a.subarray(i * w, (i + 1) * w))]);

// Vegetation.ts constants
const TILES = 10, TRIM_BIN = 8, FLAG_YAW = 0;

async function packVectors(slug, cells) {
  const base = path.join(PACKS, slug).replaceAll('\\', '/');
  const pack = await T.Pack.load(base);
  if (pack.cover) await pack.cover.ready;
  if (!pack.treeLines) throw new Error(`${slug}: no tree lines`);
  const meta = pack.meta, inst = meta.instances, st = meta.stands, widths = T.crownWidthsOf(meta), legacy = meta.treeSpecies === undefined;
  const tl = pack.treeLines;
  const out = { slug, build: meta.build, ts: COMMIT, treeLineSegments: tl.count, cells: [] };
  for (const key of cells) {
    const [cx, cy] = key.split('_').map(Number);
    const minX = inst.minX + cx * inst.cellSize, minY = inst.minY + cy * inst.cellSize;
    const rd = (dir) => { const p = path.join(base, dir, `${key}.bin`); return fs.existsSync(p) ? new Float32Array(new Uint8Array(fs.readFileSync(p)).buffer) : null; };
    const own = rd('trees'), far = rd('farTrees');
    let crowns = own ?? far ?? new Float32Array(0);
    if (own && far) { crowns = new Float32Array(own.length + far.length); crowns.set(own); crowns.set(far, own.length); }
    const c = { key, crowns: { count: crowns.length / 6, digest: fnv(crowns) } };
    let stems = new Float32Array(0), area = null;
    const sp = path.join(base, 'stands', `${key}.png`);
    if (st && fs.existsSync(sp)) {
      const px = decodePng(fs.readFileSync(sp)).data;
      const g = { px, size: st.size, res: st.res, minX, minY, zBase: st.zBase, zScale: st.zScale, hStep: st.hStep };
      area = T.stemArea(g, widths);
      c.stemArea = { count: area.length, digest: fnv(area), sample: Array.from(area.subarray(0, 20)) };
      const place = (x, y, o) => tl.placeStem(x, y, o);
      c.stems = {};
      for (const [name, k, pl, clumps] of [['full', 1, place, true], ['half', 0.5, place, true], ['noLines', 1, null, true], ['even', 1, place, false]]) {
        const s = T.generateStems(g, k, widths, pl, clumps);
        c.stems[name] = { density: k, lines: !!pl, clumps, count: s.length / 6, digest: fnv(s), sample: rows(s, 6, s.length / 6) };
        if (name === 'full') stems = s;
      }
    }
    // Vegetation.prepare over the crowns then the full-density stems
    const d = new Float32Array(crowns.length + stems.length); d.set(crowns); d.set(stems, crowns.length);
    const n = d.length / 6;
    const spc = new Uint8Array(n), va = new Uint8Array(n), cr = new Float32Array(n), yaw = new Float32Array(n), tint = new Float32Array(n * 3), thin = new Float32Array(n), trim = new Float32Array(n * 3);
    for (let i = 0; i < n; i++) {
      const o = i * 6, x = d[o], y = d[o + 1], h = d[o + 3];
      const s = T.speciesFor(d[o + 5], x, y, legacy);
      spc[i] = s; va[i] = T.variantFor(s, x, y);
      cr[i] = T.crownRadius(s, h, d[o + 4], widths !== null);
      yaw[i] = s === 2 ? FLAG_YAW + (T.hash01(x, y, 11) - 0.5) * 0.7 : T.hash01(x, y, 5) * Math.PI * 2;
      const b = 0.94 + 0.12 * T.hash01(x, y, 13);
      tint[i * 3] = b * (0.97 + 0.06 * T.hash01(x, y, 17)); tint[i * 3 + 1] = b; tint[i * 3 + 2] = b * (0.97 + 0.06 * T.hash01(x, y, 19));
      thin[i] = T.hash01(x, y, 23);
    }
    // the trim's stand cover, then Vegetation.trimTile for every tree (trimTile is lazy per sub-tile; each tree's answer is its own)
    let lean = null;
    if (n) {
      const nb = Math.ceil(inst.cellSize / TRIM_BIN), B = TRIM_BIN, trimArea = new Float32Array(nb * nb);
      const bin = (v, m) => Math.max(0, Math.min(nb - 1, Math.floor((v - m) / TRIM_BIN)));
      for (let i = 0; i < n; i++) trimArea[bin(d[i * 6 + 1], minY) * nb + bin(d[i * 6], minX)] += Math.PI * cr[i] * cr[i];
      for (let i = 0; i < n; i++) {
        const x = d[i * 6], y = d[i * 6 + 1], level = tl.trimAt(x, y);
        if (level <= 0) continue;
        const bx = bin(x, minX), by = bin(y, minY);
        let a = 0, k = 0;
        for (let q = Math.max(0, by - 1); q <= Math.min(nb - 1, by + 1); q++) for (let j = Math.max(0, bx - 1); j <= Math.min(nb - 1, bx + 1); j++) { a += trimArea[q * nb + j]; k++; }
        T.treeTrim(level, T.standGate(a / (k * B * B)), x, y, trim, i * 3);
        lean = T.lineCanopy(tl, x, y, cr[i], trim, i, lean, n);
      }
    }
    lean ??= new Float32Array(n * 2);
    const grow = T.growRatio(d, cr, crowns.length / 6, minX, minY, st ? area ?? new Float32Array(0) : null, meta.bounds, widths?.crownArea ?? 1);
    const arrays = { species: spc, variant: va, crown: cr, yaw, tint, thin, grow, trim, lean };
    c.trees = { count: n, crowns: crowns.length / 6, digests: Object.fromEntries(Object.entries(arrays).map(([k, a]) => [k, fnv(a)])),
      sample: every(n).map((i) => ({ i, species: spc[i], variant: va[i], crown: cr[i], yaw: yaw[i], tint: Array.from(tint.subarray(i * 3, i * 3 + 3)), thin: thin[i], grow: grow[i], trim: Array.from(trim.subarray(i * 3, i * 3 + 3)), lean: Array.from(lean.subarray(i * 2, i * 2 + 2)) })) };
    let leaning = 0, trimmed = 0;
    for (let i = 0; i < n; i++) { if (lean[i * 2 + 1] > 0) leaning++; if (trim[i * 3] > 0) trimmed++; }
    c.trees.trimmed = trimmed; c.trees.leaning = leaning;
    out.cells.push(c);
    console.log(`${slug} ${key}: ${c.crowns.count} crowns, ${c.stems ? Object.entries(c.stems).map(([k, v]) => `${k} ${v.count}`).join(', ') : 'no stand'}; ${n} trees, ${trimmed} trimmed, ${leaning} leaning`);
  }
  // the tree lines' own reads at points round the cells (placeStem, nearestLine, trimAt)
  const rnd = ((seed) => () => { seed = (seed + 0x6d2b79f5) | 0; let t = Math.imul(seed ^ (seed >>> 15), 1 | seed); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; })(44);
  const reads = [], seg = tl.seg;
  for (let k = 0; k < 1500; k++) {
    // half next to a segment (so the reads hit trenches and rims), half anywhere in the cells
    let x, y;
    if (k % 2 && tl.count) { const o = Math.floor(rnd() * tl.count) * 6, f = rnd(); x = seg[o] + (seg[o + 2] - seg[o]) * f + (rnd() - 0.5) * 12; y = seg[o + 1] + (seg[o + 3] - seg[o + 1]) * f + (rnd() - 0.5) * 12; }
    else { const [cx, cy] = cells[k % cells.length].split('_').map(Number); x = inst.minX + (cx + rnd()) * inst.cellSize; y = inst.minY + (cy + rnd()) * inst.cellSize; }
    const p = [0, 0], ok = tl.placeStem(x, y, p), h = [0, 0, 0, 0, 0], near = tl.nearestLine(x, y, h);
    reads.push([x, y, ok ? 1 : 0, p[0], p[1], near ? 1 : 0, ...h, tl.trimAt(x, y)]);
  }
  out.lineReads = { fields: ['x', 'y', 'placed', 'px', 'py', 'near', 'd', 'hw', 'str', 'ux', 'uy', 'trim'], rows: reads };
  return out;
}

// the pure functions at random inputs (hash01 rounding edges, legacy species, variants, crown radii)
function functionVectors() {
  const rnd = ((seed) => () => { seed = (seed + 0x6d2b79f5) | 0; let t = Math.imul(seed ^ (seed >>> 15), 1 | seed); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; })(433);
  const rows = [];
  for (let i = 0; i < 1000; i++) {
    // a quarter on the 0.05 m rounding edges, some negative, some far out
    let x = (rnd() - 0.5) * 40000, y = (rnd() - 0.5) * 40000;
    if (i % 4 === 0) { x = Math.round(x * 10) / 10 + 0.05; y = Math.round(y * 10) / 10 - 0.05; }
    const salt = Math.floor(rnd() * 60), id = Math.floor(rnd() * 13), s = Math.floor(rnd() * 10), h = rnd() * 40, crown = rnd() < 0.2 ? 0 : rnd() * 8;
    rows.push([x, y, salt, T.hash01(x, y, salt), id, T.speciesFor(id, x, y, true), T.speciesFor(id + rnd() - 0.5, x, y, false), s, T.variantFor(s, x, y), h, crown, T.crownRadius(s, h, crown, false), T.crownRadius(s, h, crown, true)]);
  }
  return { ts: COMMIT, fields: ['x', 'y', 'salt', 'hash01', 'id', 'legacySpecies', 'idJitter', 'species', 'variant', 'h', 'crown', 'crownRadius', 'crownRadiusDrawn'], rows,
    species: T.SPECIES.map((s) => ({ id: s.id, name: s.name, radius: s.radius, trunk: s.trunk, crownBase: s.crownBase, weights: s.weights })) };
}

fs.mkdirSync(OUT, { recursive: true });
const write = (name, o) => { fs.writeFileSync(path.join(OUT, name), JSON.stringify(o) + '\n'); console.log(`${name}: ${(fs.statSync(path.join(OUT, name)).size / 1024).toFixed(0)} KB`); };
write('functions.json', functionVectors());
write('synth.json', await packVectors('synth', ['1_1', '2_2']));
write('vail.json', await packVectors('vail', ['4_7', '-1_5']));
