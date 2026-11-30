// U-46: golden vectors for the far forest's plain C# (Game/Trees/Generation/Clumps.cs, CoverShare.cs), printed from the TS game in Node.
// node tools/trees/clump_vectors.mjs <TS game dir> <packs dir> fixtures/trees/clumps.json <ts commit>
//   e.g. node tools/trees/clump_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game C:/Users/Drew/Projects/SA_Unity/packs fixtures/trees/clumps.json 5c6113d
// (packs/vail at the build the fixture names; the bundle goes to the OS temp folder, nothing is written in the TS checkout)
// Bundles TS world/trees/clumps.ts with the TS checkout's esbuild (its private genPatch and constants exported for the run),
// loads vail the way the game does, and writes the stand mix, the 8 baked stand patches, the bake frames, the crown cover
// reads (ClumpCanopy.shareAt, coverShare.ts shareOf / shareOfB) and the placed clumps of a few 1 km blocks round
// blue-sky-the-divide (ClumpCanopy.computeBlock, on fully loaded mid and far height sets).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, PACKS, OUT, COMMIT] = process.argv.slice(2);
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const { installPackLoaders } = await import(pathToFileURL(path.join(GAME, 'tools', 'png.mjs')).href);
installPackLoaders();

const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'clumpvec-')), 'clumps.mjs');
const clumpsTs = path.join(GAME, 'src', 'world', 'trees', 'clumps.ts').replaceAll('\\', '/');
await build({
  stdin: {
    contents: `export { Pack } from './src/pack/Pack.ts';
export * from './src/world/trees/clumps.ts';
export { shareOf, shareOfB } from './src/world/trees/coverShare.ts';
export { crownWidthsOf } from './src/world/trees/widths.ts';`,
    resolveDir: GAME, loader: 'ts',
  },
  plugins: [{
    name: 'expose',
    setup(b) {
      b.onLoad({ filter: /clumps\.ts$/ }, (a) => a.path.replaceAll('\\', '/') !== clumpsTs ? undefined : ({
        contents: fs.readFileSync(a.path, 'utf8') + '\nexport { genPatch, frame, SHARES, SEEDS, ELS, CELL, BLOCK, BLOCK_CELLS };\n', loader: 'ts',
      }));
    },
  }],
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const T = await import(pathToFileURL(bundle).href);

function fnv(a) {
  const b = new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
  let h = 0x811c9dc5;
  for (let i = 0; i < b.length; i++) h = Math.imul(h ^ b[i], 0x01000193);
  return (h >>> 0).toString(16).padStart(8, '0');
}

const base = path.join(PACKS, 'vail').replaceAll('\\', '/');
const pack = await T.Pack.load(base);
await pack.cover.ready;
for (const s of [pack.mid, pack.far]) {
  const m = s.meta;
  s.request(m.minX, m.minY, m.minX + m.tilesX * m.tileSize * m.res - 1, m.minY + m.tilesY * m.tileSize * m.res - 1);
}
for (let i = 0; i < 600 && [pack.mid, pack.far].some((s) => s.pending.size); i++) await new Promise((r) => setTimeout(r, 50));

const mix = T.standMix(pack.meta), widths = T.crownWidthsOf(pack.meta);
const patches = [];
for (let k = 0; k < T.SHARES.length; k++) for (let sd = 0; sd < T.SEEDS; sd++) {
  const list = T.genPatch(T.SHARES[k], 1000 + k * 17 + sd * 101, mix, widths);
  const a = new Float64Array(list.length * 7);
  list.forEach((t, i) => a.set([t.s, t.v, t.x, t.y, t.h, t.cr, t.yaw], i * 7));
  patches.push({ share: T.SHARES[k], seed: sd, count: list.length, digest: fnv(a), rows: list.filter((_, i) => i % 7 === 0).map((t) => [t.s, t.v, t.x, t.y, t.h, t.cr, t.yaw]) });
}
// ClumpCanopy without its renderer: computeBlock and shareAt read only the pack
const cc = Object.create(T.ClumpCanopy.prototype);
cc.pack = pack;
const rnd = ((seed) => () => { seed = (seed + 0x6d2b79f5) | 0; let t = Math.imul(seed ^ (seed >>> 15), 1 | seed); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; })(46);
const shares = [];
for (let i = 0; i < 2000; i++) {
  const r = i < 1000 ? 6000 : 15000, x = 1097 + (rnd() - 0.5) * 2 * r, y = -2725 + (rnd() - 0.5) * 2 * r;
  shares.push([x, y, cc.shareAt(x, y)]);
}
const fns = [];
for (let i = 0; i <= 100; i++) fns.push([i / 100, T.shareOf(i / 100), T.shareOfB(i / 100)]);
// blue-sky-the-divide is at (1097, -2725): its block, and blocks 3 to 9 km out on every side (the clump band on Medium)
const blocks = [];
for (const [bx, by] of [[1, -3], [1, 4], [8, -3], [1, -10], [-7, -3], [6, 2], [-5, -8], [9, -9], [-6, 3]]) {
  const b = { key: 0, bx, by, data: new Float32Array(0), count: 0, ready: false };
  if (!cc.computeBlock(b)) throw new Error(`block ${bx} ${by}: heights not loaded`);
  blocks.push({ bx, by, count: b.count, digest: fnv(b.data), rows: Array.from({ length: Math.ceil(b.count / 5) }, (_, j) => Array.from(b.data.subarray(j * 40, j * 40 + 8))) });
}
const frames = T.ELS.map((_, i) => T.frame(i));
const out = { ts: COMMIT, build: pack.meta.build, mix, frames, patches, shareFns: fns, shares, blocks };
fs.writeFileSync(OUT, JSON.stringify(out) + '\n');
console.log(`${OUT}: ${(fs.statSync(OUT).size / 1024).toFixed(0)} KB; mix ${JSON.stringify(mix)}`);
for (const p of patches) console.log(`patch ${p.share} seed ${p.seed}: ${p.count} trees`);
for (const b of blocks) console.log(`block ${b.bx} ${b.by}: ${b.count} clumps`);
