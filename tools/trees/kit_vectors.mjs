// U-45: golden vectors for the C# tree kit geometry (unity/Assets/Game/Trees/Kit/TreeShapes.cs), printed from the TS game in Node.
// node tools/trees/kit_vectors.mjs <TS game dir> fixtures/trees/kit.json <ts commit>
//   e.g. node tools/trees/kit_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game fixtures/trees/kit.json a696dcf
// Bundles TS world/trees/generate.ts with the TS checkout's esbuild and builds every species x variant x LOD for fixed
// stand-in atlas means (the atlas itself needs a canvas). Per mesh: the counts, per attribute the sum, and every 25th vertex.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, OUT, COMMIT] = process.argv.slice(2);
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'kitvec-')), 'kit.mjs');
await build({
  stdin: { contents: `export { buildTreeGeometries } from './src/world/trees/generate.ts';`, resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const T = await import(pathToFileURL(bundle).href);

const cellMean = Array.from({ length: 12 }, (_, i) => 0.3 + 0.03 * i), barkMean = Array.from({ length: 8 }, (_, i) => 0.4 + 0.05 * i);
const set = T.buildTreeGeometries(cellMean, barkMean);
const ATTRS = ['position', 'normal', 'uv', 'color', 'snowHold', 'kCore', 'kRoot'];
const meshes = [];
for (const [lod, list] of [[0, set.lod0], [1, set.lod1]])
  list.forEach((vs, s) => vs.forEach((g, v) => {
    const n = g.getAttribute('position').count, idx = Array.from(g.index.array);
    const m = { species: s, variant: v, lod, vertices: n, indices: idx.length, castCount: g.userData.castCount, indexSum: idx.reduce((a, b) => a + b, 0), sums: {}, rows: [] };
    for (const a of ATTRS) m.sums[a] = Array.from(g.getAttribute(a).array).reduce((p, q) => p + q, 0);
    for (let i = 0; i < n; i += 25) m.rows.push([i, ...ATTRS.flatMap((a) => { const at = g.getAttribute(a); return Array.from(at.array.subarray(i * at.itemSize, (i + 1) * at.itemSize)); })]);
    meshes.push(m);
  }));
fs.writeFileSync(OUT, JSON.stringify({ ts: COMMIT, cellMean, barkMean, attrs: ATTRS, meshes }) + '\n');
console.log(`${meshes.length} meshes to ${OUT}`);
