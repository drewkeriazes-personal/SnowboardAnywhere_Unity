// Golden vectors for the C# rocks and shrubs, printed from the TS game in Node.
// node tools/trees/rock_shrub_vectors.mjs <TS game dir> <ts commit>
//   e.g. node tools/trees/rock_shrub_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game a0c2cd9
// Bundles TS world/Rocks.ts, world/Shrubs.ts and world/trees with the TS checkout's esbuild and writes:
//   fixtures/rocks/rocks.json   the four variant meshes, and placements with their collider fits on flat and sloped ground
//   fixtures/trees/shrubs.json  the shrub meshes for fixed stand-in atlas means (counts, sums, every 5th vertex), buryShrub
//                               over every kind, and each sample record's mesh, crown, yaw, tint and drift jitter
// The per-record values repeat Shrubs.prepare's formulas here (the method is private and needs a kit); its hash and
// tables are the TS ones.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, COMMIT] = process.argv.slice(2);
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'rockvec-')), 'rocks.mjs');
await build({
  stdin: {
    contents: `export { makeRock, rockPoints, placeRock, rockCollider, rockSeed, VARIANTS } from './src/world/Rocks.ts';
      export { buryShrub } from './src/world/Shrubs.ts';
      export { buildShrubGeometries, SHRUBS, SHRUB_KINDS, WILLOW, YOUNG_CONIFER, SPECIES, hash01, VARIANTS as TREE_VARIANTS } from './src/world/trees';
      export { Matrix4 } from 'three';`,
    resolveDir: GAME, loader: 'ts',
  },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error', define: { 'import.meta.hot': 'undefined' },
});
const T = await import(pathToFileURL(bundle).href);
const arr = (a) => Array.from(a);

// ---- rocks
const geos = Array.from({ length: T.VARIANTS }, (_, v) => T.makeRock(T.rockSeed(v)));
const points = geos.map((g) => T.rockPoints(g));
const variants = geos.map((g, v) => {
  const col = g.getAttribute('color').array;
  return { positions: arr(g.getAttribute('position').array), shade: arr(col).filter((_, i) => i % 3 === 0), points: arr(points[v]) };
});
const normals = [0, 15, 30, 40].map((deg) => { const a = deg * Math.PI / 180; return [0, Math.sin(a), Math.cos(a)]; });
{ const n = [0.3, -0.4, 0.8], l = Math.hypot(...n); normals.push(n.map((c) => c / l)); }
normals.push([0.7, 0.7, 0.14]); // steeper than the fit's 0.2 floor on the normal's z
const M = new T.Matrix4(), FIT = { x: 0, y: 0, radius: 0, top: 0, base: 0, ground: 0, wall: false };
const placed = [];
let k = 0;
for (const nn of normals) for (const type of [0, 1, 2, 3]) for (const size of [0.6, 1.5, 2.5, 6]) {
  const v = k % T.VARIANTS, yaw = (k * 0.7) % (2 * Math.PI), x = 120.5 + 3 * k, y = -310.25 - 2 * k, z = 2950 + k;
  k++;
  T.placeRock(M, x, y, z, size, yaw, type, nn);
  const fit = T.rockCollider(points[v], M, x, y, z, nn, FIT);
  placed.push({ v, x, y, z, size, yaw, type, nn, m: arr(M.elements), fit: fit ? { ...fit } : null });
}
fs.writeFileSync('fixtures/rocks/rocks.json', JSON.stringify({ ts: COMMIT, variants, placed }) + '\n');
console.log(`${variants.length} rock variants (${variants.map((r) => r.points.length / 3).join(', ')} points), ${placed.length} placements, ${placed.filter((p) => p.fit).length} with a collider`);

// ---- shrubs
const cellMean = Array.from({ length: 12 }, (_, i) => 0.3 + 0.03 * i), barkMean = Array.from({ length: 8 }, (_, i) => 0.4 + 0.05 * i);
const set = T.buildShrubGeometries(cellMean, barkMean);
const ATTRS = ['position', 'normal', 'uv', 'color', 'snowHold'];
const meshes = [];
set.geo.forEach((list, kind) => list.forEach((g, v) => {
  const n = g.getAttribute('position').count, idx = arr(g.index.array);
  const m = { kind, variant: v, vertices: n, indices: idx.length, indexSum: idx.reduce((a, b) => a + b, 0), sums: {}, rows: [] };
  for (const a of ATTRS) m.sums[a] = arr(g.getAttribute(a).array).reduce((p, q) => p + q, 0);
  for (let i = 0; i < n; i += 5) m.rows.push([i, ...ATTRS.flatMap((a) => { const at = g.getAttribute(a); return arr(at.array.subarray(i * at.itemSize, (i + 1) * at.itemSize)); })]);
  meshes.push(m);
}));
const bury = [];
for (let kind = 0; kind < T.SHRUB_KINDS; kind++) for (const h of [0.4, 1.2, 3]) for (const depth of [0, 0.3, 0.7, 1.19, 1.3, 2.5, 6]) {
  const b = T.buryShrub(kind, h, depth);
  bury.push([kind, h, depth, b.vis, b.line, b.mound]);
}
const YOUNG_SPECIES = [0, 3];
const records = [];
for (let i = 0; i < 60; i++) {
  const x = Math.fround(-812.3 + 37.7 * i), y = Math.fround(455.1 - 21.3 * i), h = Math.fround(0.3 + (i % 7) * 0.5), r = Math.fround(0.1 + (i % 5) * 0.4), rawKind = (i % 7) - 1 + (i % 3) * 0.3;
  const kind = Math.max(0, Math.min(T.SHRUB_KINDS - 1, Math.round(rawKind)));
  let mesh, crown;
  if (kind === T.YOUNG_CONIFER) {
    const sp = T.hash01(x, y, 7) < 0.6 ? 0 : 1, v = Math.floor(T.hash01(x, y, 3) * T.TREE_VARIANTS) % T.TREE_VARIANTS;
    mesh = sp * T.TREE_VARIANTS + v;
    crown = Math.max(T.SPECIES[YOUNG_SPECIES[sp]].radius * h * 1.35, Math.min(r, 0.32 * h));
  } else {
    mesh = Math.floor(T.hash01(x, y, 3) * T.SHRUBS[kind].variants) % T.SHRUBS[kind].variants;
    crown = Math.max(0.15, kind === T.WILLOW ? Math.min(r, 0.35 * h) : r);
  }
  records.push([x, y, h, r, rawKind, kind, mesh, crown, T.hash01(x, y, 5) * Math.PI * 2, 0.92 + 0.16 * T.hash01(x, y, 13), 0.9 + 0.2 * T.hash01(x, y, 23)]);
}
const kinds = T.SHRUBS.map((s) => ({ name: s.name, variants: s.variants, radius: s.radius, hump: s.hump, mound: s.mound, drift: s.drift, brush: s.brush }));
fs.writeFileSync('fixtures/trees/shrubs.json', JSON.stringify({ ts: COMMIT, cellMean, barkMean, attrs: ATTRS, meshes, kinds, bury, records }) + '\n');
console.log(`${meshes.length} shrub meshes, ${bury.length} burials, ${records.length} records`);
