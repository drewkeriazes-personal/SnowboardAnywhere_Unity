// U-47: golden vectors for the C# snow off the trees (unity/Assets/Game/Trees/Kit/TreeBrush.cs, TrimLean's puff inverse),
// printed from the TS game in Node.
// node tools/trees/snow_vectors.mjs <TS game dir> fixtures/trees/snow.json <ts commit>
//   e.g. node tools/trees/snow_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game fixtures/trees/snow.json 5c6113d
// Bundles TS world/TreeBrush.ts, trees/snow.ts, trees/trim.ts and trees/lineCanopy.ts with the TS checkout's esbuild.
// Math.random is seeded as TS tools/treepuffcheck.mjs seeds it (BUG-144), so the C# test draws the same particles.
// Writes: crownOverlap, trimReach, drawnRadius and treeSnowLoadAt on random inputs, and one scripted ride on flat ground
// (treepuffcheck's forest): brush a spruce, a second pass, a replay, a slam into a fir's trunk, a graze, a lift ride and
// five minutes of regrowth, with per frame the thump, the particles (count and per-field sums, pack frame), the unload sent
// to the shader and each tree's share of near-side snow left.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, OUT, COMMIT] = process.argv.slice(2);
const SEED = 1;
{
  let a = SEED >>> 0;
  Math.random = () => { a = (a + 0x6d2b79f5) >>> 0; let t = Math.imul(a ^ (a >>> 15), a | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
}
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'snowvec-')), 'snow.mjs');
await build({
  stdin: {
    contents: [
      `export { TreeBrush, crownOverlap } from './src/world/TreeBrush.ts';`,
      `export { treeSnowUniforms, treeSnowLoadAt, TREE_SHED_MAX } from './src/world/trees/snow.ts';`,
      `export { trimReach } from './src/world/trees/trim.ts';`,
      `export { drawnRadius, crownGrow } from './src/world/trees/lineCanopy.ts';`,
    ].join('\n'),
    resolveDir: GAME, loader: 'ts',
  },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const T = await import(pathToFileURL(bundle).href);
const U = T.treeSnowUniforms;

// the input draws: their own generator, so the ride's Math.random sequence starts at the seed
let s = 0x1f2e3d4c;
const rnd = () => { s = (Math.imul(s ^ (s >>> 15), 0x2c1b3c6d) + 0x6d2b79f5) | 0; s ^= s + Math.imul(s ^ (s >>> 7), 61); return ((s ^ (s >>> 14)) >>> 0) / 4294967296; };
const Ur = (a, b) => a + (b - a) * rnd();
const f32 = Math.fround;

const overlap = [];
for (let i = 0; i < 400; i++) {
  const sp = i % 10, h = f32(Ur(3, 30)), cr = f32(h * Ur(0.08, 0.2)), tx = f32(Ur(-5, 5)), ty = f32(Ur(-5, 5)), tz = f32(Ur(-2, 2));
  const a = Ur(0, 2 * Math.PI), d = Ur(0, cr + 1.5), x = tx + d * Math.cos(a), y = ty + d * Math.sin(a), z = tz + Ur(-1, h);
  const out = { at: 0, r: 0 }, k = T.crownOverlap(sp, tx, ty, tz, h, cr, x, y, z, out);
  overlap.push({ in: [sp, tx, ty, tz, h, cr, x, y, z], k, at: k > 0 ? out.at : 0, r: k > 0 ? out.r : 0 });
}

const tmp = [0, 0];
const trim = [];
for (let i = 0; i < 300; i++) {
  const t = i % 7 === 0 ? 0 : f32(Ur(0, 1)), bare = i % 3 === 0 ? 1 : 0, hs = f32(Ur(0.7, 2)), h = Ur(3, 30), y = Ur(0, h);
  trim.push({ in: [t, bare, hs, h, y], out: T.trimReach(t, bare, hs, h, y, tmp) });
}

const drawn = [];
for (let i = 0; i < 300; i++) {
  const tr = new Float32Array([i % 5 === 0 ? 0 : Ur(0, 1), i % 4 === 0 ? 1 : 0, Ur(0.7, 2)]);
  const ln = i % 3 === 0 ? null : new Float32Array([Ur(-Math.PI, Math.PI), Ur(0, 2.5)]);
  const h = Ur(5, 30), cr = Ur(0.8, 5), y = Ur(0, h), r = Ur(0, cr), dx = Ur(-6, 6), dy = Ur(-6, 6);
  drawn.push({ trim: Array.from(tr), lean: ln && Array.from(ln), h, cr, y, r, dx, dy, grow: T.crownGrow(tr, ln, 0, cr), out: T.drawnRadius(tr, ln, 0, h, cr, y, r, dx, dy, tmp) });
}

const load = [];
for (let i = 0; i < 200; i++) {
  U.uTreeSnow.value.set(Ur(0, 1), Ur(0, 1), i % 2 ? Ur(0, 1) : 0);
  U.uGhostZ.value.set(3450, 3560);
  const x = Ur(-20000, 20000), y = Ur(-20000, 20000), z = Ur(3300, 3700);
  load.push({ snow: U.uTreeSnow.value.toArray(), band: U.uGhostZ.value.toArray(), in: [x, y, z], out: T.treeSnowLoadAt(x, y, z) });
}

// ---- the ride: treepuffcheck's flat-ground forest
const trees = [
  { species: 0, x: 0, y: 0, z: 0, h: 15, cr: 0.13 * 15 }, // Engelmann spruce
  { species: 3, x: 30, y: 0, z: 0, h: 14, cr: 0.1 * 14 }, // subalpine fir
  { species: 1, x: -30, y: 0, z: 0, h: 12, cr: 0.17 * 12 }, // aspen
];
const forest = {
  trunkAt(x, y, z, reach, o) {
    let best = Infinity;
    for (const t of trees) {
      if (z < t.z - 1 || z > t.z + t.h) continue;
      const gap = Math.hypot(x - t.x, y - t.y) - Math.max(0.15, t.h * 0.02);
      if (gap < reach && gap < best) { best = gap; Object.assign(o, { x: t.x, y: t.y, z: t.z, h: t.h, cr: t.cr, species: t.species, overlap: 1, at: z + 0.9, r: t.cr }); }
    }
    return best < Infinity;
  },
  crownContact(x, y, z, o) {
    let best = 0;
    const c = {};
    for (const t of trees) {
      const k = T.crownOverlap(t.species, t.x, t.y, t.z, t.h, t.cr, x, y, z, c);
      if (k > best) { best = k; Object.assign(o, { x: t.x, y: t.y, z: t.z, h: t.h, cr: t.cr, species: t.species, overlap: k, at: c.at, r: c.r }); }
    }
    return best > 0;
  },
};
let emits = [];
const sink = {
  // three.js (x east, y up, z = -north) back to pack (x east, y north, z up)
  emit(x, y, z, vx, vy, vz, life, size, kind) { emits.push([x, -z, y, vx, -vz, vy, life, size, kind]); },
  commit() {},
};
U.uTreeSnow.value.set(1, 0.2, 1); // after a storm (treeSnowState(1, 'fresh', 2, ...)), a little melt to check it is read
U.uGhostZ.value.set(3450, 3560);
const brush = new T.TreeBrush(forest, sink);
const frames = [];
function frame(r, dt, active = true, live = true) {
  emits = [];
  const k = brush.update(r, dt, active, live);
  const sums = Array(9).fill(0);
  for (const e of emits) for (let j = 0; j < 9; j++) sums[j] += e[j];
  const shed = [];
  for (let i = 0; i < U.uTreeShedN.value; i++) {
    const a = U.uTreeShed.value[2 * i], b = U.uTreeShed.value[2 * i + 1];
    shed.push([a.x, -a.y, a.z, a.w, b.x, -b.y, b.z]);
  }
  frames.push({
    dt, active, live, r: [r.x, r.y, r.z, r.vx, r.vy, r.vz, r.lastHit ?? '', r.hitSpeed ?? 0],
    k, released: brush.released, n: emits.length, sums, first: frames.filter((f) => f.n > 0).length < 3 && emits.length ? emits : undefined,
    shed, left: trees.map((t) => brush.left(t.x, t.y)),
  });
}
const DT = 1 / 60;
const pass = (x, y0, y1, speed, live = true) => {
  const dir = Math.sign(y1 - y0), r = { x, y: y0, z: 0, vx: 0, vy: dir * speed, vz: 0 };
  while ((y1 - r.y) * dir > 0) { frame(r, DT, true, live); r.y += dir * speed * DT; }
};
pass(1.8, -12, 12, 10); // brush the spruce's edge going north
pass(1.2, 12, -12, 6); // a second pass, deeper, going south
pass(1.8, -12, 12, 10, false); // a replay of the first
{
  // a slam into the fir's trunk at 8 m/s, then 1 s moving away after the bounce
  const r = { x: 30.7, y: 0, z: 0, vx: 2, vy: 0, vz: 0, lastHit: 'wall', hitSpeed: 8 };
  for (let f = 0; f < 60; f++) { frame(r, DT); r.lastHit = ''; r.hitSpeed = 0; r.x += 2 * DT; }
}
{
  // a graze along the spruce's trunk at 5 m/s: part of the whole tree
  const r = { x: -0.6, y: 0, z: 0, vx: -1, vy: 0, vz: 0, lastHit: 'graze', hitSpeed: 5 };
  for (let f = 0; f < 30; f++) { frame(r, DT); r.lastHit = ''; r.hitSpeed = 0; r.x -= DT; }
}
for (let f = 0; f < 30; f++) frame({ x: 1.5, y: 0, z: 0, vx: 0, vy: 0, vz: 0 }, DT, false); // on a lift through the crown: only the clock
for (let t = 0; t < 300; t++) frame({ x: 60, y: 60, z: 0, vx: 0, vy: 0, vz: 0 }, 1); // five minutes away
pass(1.8, -12, 12, 10); // built back: a full puff again
fs.writeFileSync(OUT, JSON.stringify({
  ts: COMMIT, seed: SEED, made: 'tools/trees/snow_vectors.mjs (U-47)', shedMax: T.TREE_SHED_MAX,
  overlap, trim, drawn, load, ride: { snow: [1, 0.2, 1], band: [3450, 3560], trees, frames },
}) + '\n');
const puffs = frames.filter((f) => f.n > 0).length, total = frames.reduce((a, f) => a + f.n, 0);
console.log(`${overlap.length} overlaps (${overlap.filter((o) => o.k > 0).length} in), ${trim.length} trims, ${drawn.length} drawn radii, ${load.length} loads; ride ${frames.length} frames, ${puffs} with particles, ${total} particles; to ${OUT}`);
