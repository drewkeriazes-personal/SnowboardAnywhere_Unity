// U-48: golden vectors for the tree wells (sim TreeWells.cs, Game/Terrain/TerrainWells.cs), from the TS game in Node.
// node tools/wells/well_vectors.mjs <TS game dir> fixtures/wells/vail-spruce.in.json fixtures/wells/vail-spruce.json <ts commit>
//   e.g. node tools/wells/well_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game fixtures/wells/vail-spruce.in.json fixtures/wells/vail-spruce.json 5c6113d
// The inputs are TerrainWellTests' (it writes them when the output is missing or SBA_WELLS_WRITE=1): the trees the wells
// read (U-44's, the same as TS's), each with the fall line and groomed share at its base, the window, the season, a
// 0.25 m grid of the ground without wells round a ride line, and the ride. Bundles TS sim/Rider.ts, sim/Snowpack.ts and
// world/TreeWells.ts with the TS checkout's esbuild, stamps the wells, samples them, and rides TS's Rider past the
// spruce on the grid plus the wells (and without), as tools/wellcheck.mjs does on its plane.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, IN, OUT, COMMIT] = process.argv.slice(2);
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'wellvec-')), 'wells.mjs');
await build({
  stdin: { contents: `export { Rider } from './src/sim/Rider.ts'; export { snowpackState } from './src/sim/Snowpack.ts'; export { TreeWells } from './src/world/TreeWells.ts';`, resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const { Rider, snowpackState, TreeWells } = await import(pathToFileURL(bundle).href);

const inputs = fs.readFileSync(IN, 'utf8').trim();
const I = JSON.parse(inputs);
const at = new Map(I.trees.map((t) => [`${t[0]},${t[1]}`, t]));
const pack = {
  fallAt: (x, y, o) => { const t = at.get(`${x},${y}`); o[0] = t[6]; o[1] = t[7]; return o; },
  mask: { sample: (x, y, o) => { o[0] = o[1] = o[3] = 0; o[2] = at.get(`${x},${y}`)[8]; return o; } },
};
const trees = { forEachTree: (x0, y0, x1, y1, fn) => { for (const t of I.trees) if (t[0] >= x0 && t[0] <= x1 && t[1] >= y0 && t[1] <= y1) fn(t[0], t[1], t[2], t[3], t[4], t[5]); } };
const w = new TreeWells(pack, trees);
w.setSnow(snowpackState(I.snow.month, I.snow.day, I.snow.newSnow), I.snow.day);
w.update(I.update[0], I.update[1]);
if (w.x0 !== I.window[0] || w.y0 !== I.window[1]) throw new Error(`window ${w.x0}, ${w.y0} against ${I.window}`);

const P = I.probe, probe = [];
for (let j = 0; j < P.n; j++) for (let i = 0; i < P.n; i++) probe.push(w.at(P.x0 + i * P.step, P.y0 + j * P.step));
const [tx, ty] = I.update;

const G = I.grid;
const baseAt = (x, y) => {
  const fx = (x - G.x0) / G.step, fy = (y - G.y0) / G.step;
  const i = Math.max(0, Math.min(G.nx - 2, Math.floor(fx))), j = Math.max(0, Math.min(G.ny - 2, Math.floor(fy)));
  const tx = fx - i, ty = fy - j, h = G.h, k = j * G.nx + i;
  const a = h[k] + (h[k + 1] - h[k]) * tx, b = h[k + G.nx] + (h[k + G.nx + 1] - h[k + G.nx]) * tx;
  return a + (b - a) * ty;
};
const input = () => ({ steer: 0, tuck: false, brake: false, jumpHeld: false, jumpReleased: false, grab: false });
function ride(wells) {
  const g = (x, y) => baseAt(x, y) + (wells ? wells.at(x, y) : 0);
  const ground = {
    mask: null, coarseFallbacks: 0, groundHeight: g,
    groundNormal: (x, y, o = [0, 0, 1]) => {
      const d = 0.25, nx = -(g(x + d, y) - g(x - d, y)) / (2 * d), ny = -(g(x, y + d) - g(x, y - d)) / (2 * d), l = Math.hypot(nx, ny, 1);
      o[0] = nx / l; o[1] = ny / l; o[2] = 1 / l; return o;
    },
  };
  const R = I.ride, r = new Rider(ground, null);
  r.reset(R.x, R.y, Math.atan2(R.ux, R.uy));
  r.vx = 8 * R.ux; r.vy = 8 * R.uy; r.vz = -R.slope * 8;
  let low = Infinity;
  for (let k = 0; k / 120 < R.seconds; k++) { r.update(1 / 120, input()); const d = r.z - baseAt(r.x, r.y); if (r.onGround && d < low) low = d; }
  return { low, end: [r.x, r.y, r.z] };
}
const past = ride(w), clear = ride(null);
fs.writeFileSync(OUT, JSON.stringify({ ts: COMMIT, count: w.count, trunk: w.at(tx + 0.3, ty), past: past.low, clear: clear.low, end: past.end, probe, inputs }) + '\n');
console.log(`${w.count} wells; ${w.at(tx + 0.3, ty).toFixed(3)} m by the trunk, ${w.at(tx + 3, ty).toFixed(3)} m at 3 m; the board's lowest ${past.low.toFixed(4)} m against ${clear.low.toFixed(4)} m with no well; to ${OUT}`);
