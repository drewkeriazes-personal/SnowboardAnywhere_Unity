// U-54 vectors from the TS game: road ribbons (a subset of Vail's roads, both settings) and bridge decks and railing
// walls (every Vail bridge, dips tested on the real fine tiles), for unity/Assets/Game/Roads/Editor/Tests.
// node tools/roads_vectors.mjs <TS game dir> <packs dir> fixtures/roads/vail-roads-bridges.json <ts commit>
// (reads the TS checkout and packs/vail, writes only the out file; for example C:/Users/Drew/git/SnowboardAnywhere/game ../packs)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const [GAME, PACKS, OUT, commit] = process.argv.slice(2);
const { build } = createRequire(path.join(GAME, 'package.json'))('esbuild');
const { installPackLoaders } = await import(pathToFileURL(path.join(GAME, 'tools', 'png.mjs')).href);
installPackLoaders();
globalThis.window = globalThis;
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'roads-')), 'roads.mjs');
await build({
  stdin: { contents: "export { Pack } from './src/pack/Pack.ts'; export { Roads } from './src/world/Roads.ts'; export { Bridges } from './src/world/Bridges.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const { Pack, Roads, Bridges } = await import(pathToFileURL(bundle).href);

const base = path.join(PACKS, 'vail').replaceAll('\\', '/');
const pack = await Pack.load(base, { treeLines: false });
const loadAll = async (sets) => {
  for (const s of sets) s.request(-1e9, -1e9, 1e9, 1e9);
  while (sets.some((s) => s.inFlight > 0)) await new Promise((r) => setTimeout(r, 5));
};
await loadAll([pack.coarse, pack.mid, pack.far]);

// bridges first: the tagged ones need no terrain; the dips say which fine tiles to load
const walls = [];
const collider = { addWall: (...a) => walls.push(a) };
const bridges = new Bridges(pack, collider, false);
const fm = pack.fine.meta, size = fm.res * fm.tileSize;
const tiles = new Set();
const addRect = (x0, y0, x1, y1) => {
  for (let ty = Math.floor((y0 - fm.minY) / size); ty <= Math.floor((y1 - fm.minY) / size); ty++)
    for (let tx = Math.floor((x0 - fm.minX) / size); tx <= Math.floor((x1 - fm.minX) / size); tx++)
      if (tx >= 0 && ty >= 0 && tx < fm.tilesX && ty < fm.tilesY) tiles.add(`${tx},${ty}`);
};
for (const c of bridges.pending) addRect(Math.min(c.a[0], c.b[0]) - 1, Math.min(c.a[1], c.b[1]) - 1, Math.max(c.a[0], c.b[0]) + 1, Math.max(c.a[1], c.b[1]) + 1);
addRect(-586 - 700, 453 - 700, -586 + 700, 453 + 700); // sleepy-time-road
const fineTiles = [...tiles].map((k) => k.split(',').map(Number)).sort((a, b) => a[1] - b[1] || a[0] - b[0]);
for (const [tx, ty] of fineTiles) {
  const x = fm.minX + (tx + 0.5) * size, y = fm.minY + (ty + 0.5) * size;
  pack.fine.request(x, y, x, y);
}
while (pack.fine.inFlight > 0) await new Promise((r) => setTimeout(r, 5));
const pendingBefore = bridges.pending.length;
// the rider sweeps the pack on an 800 m grid, south to north, west to east
const sweep = [];
for (let y = -5800; y <= 5800; y += 800) for (let x = -5800; x <= 5800; x += 800) sweep.push([x, y]);
for (const [x, y] of sweep) bridges.maintain(1, x, y);

// roads: every 40th way and the ways at the spot, through Roads.ribbon on the loaded heights
const all = pack.features.roads;
const roadIdx = all.map((r, i) => i).filter((i) => i % 40 === 0 || all[i].points.some((p) => Math.hypot(p[0] + 586, p[1] - 453) < 300));
const r5 = (v) => Math.round(v * 1e5) / 1e5;
const ribbons = {};
for (const onSnow of [false, true]) {
  const roads = new Roads(pack, onSnow);
  pack.features.roads = roadIdx.map((i) => all[i]);
  roads.rebuild();
  pack.features.roads = all;
  for (const [name, mesh] of [['major', roads.major], ['minor', roads.minor]]) {
    const g = mesh.geometry, p = g.attributes.position.array, n = g.attributes.normal.array, c = g.attributes.color.array;
    const key = name;
    if (!ribbons[key]) {
      const v = { x: [], y: [], z: [], nx: [], ny: [], nz: [], r: [], g: [], b: [] };
      for (let i = 0; i < p.length; i += 3) {
        v.x.push(r5(p[i])); v.y.push(r5(-p[i + 2])); v.z.push(r5(p[i + 1]));
        v.nx.push(r5(n[i])); v.ny.push(r5(-n[i + 2])); v.nz.push(r5(n[i + 1]));
        v.r.push(r5(c[i])); v.g.push(r5(c[i + 1])); v.b.push(r5(c[i + 2]));
      }
      ribbons[key] = v;
    }
    ribbons[key][onSnow ? 'indexOnSnow' : 'index'] = [...(g.index?.array ?? [])];
  }
}

const decks = pack.decks.map((d) => [d.ax, d.ay, d.az, d.bx, d.by, d.bz, d.hw]);
fs.writeFileSync(OUT, JSON.stringify({
  source: `TS game/src/world/Roads.ts and Bridges.ts at ${commit} on packs/vail (tools/roads_vectors.mjs)`,
  build: pack.meta.build, fineTiles, sweep: [-5800, 5800, 800], roadIdx, ribbons, pendingBefore, pendingAfter: bridges.pending.length, decks, walls,
}));
console.log(`fine tiles ${fineTiles.length}, roads ${roadIdx.length}, major verts ${ribbons.major.x.length}, minor verts ${ribbons.minor.x.length}, decks ${decks.length}, walls ${walls.length}, pending ${pendingBefore} -> ${bridges.pending.length}`);
