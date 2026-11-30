// U-53: TS building vectors for the Unity parity test (Game/Buildings/Tests). Builds TS world/Buildings.ts with no
// tiles loaded (as when the TS world builds) and writes the shelters, the 1 km cells' vertex and triangle counts, the
// collider counts and, for each given building index, its extruded vertices (pack x, y, z), normals, colours,
// triangles and collider calls. three's Float32BufferAttribute is swapped for one that keeps the doubles.
// node tools/buildings_vectors.mjs <TS game dir> <pack dir> <slug> <out.json> <ts commit> <index>...
// (for example C:/Users/Drew/git/SnowboardAnywhere/game ../packs/vail vail fixtures/buildings/vail-ts.json 5c6113d 0 2 7)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const [GAME, PACK, slug, OUT, commit, ...picks] = process.argv.slice(2);
const { build } = createRequire(path.join(GAME, 'package.json'))('esbuild');
const three = path.join(GAME, 'node_modules', 'three', 'build', 'three.module.js').replaceAll('\\', '/');
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'bld-'));
const bundle = path.join(dir, 'b.mjs');
await build({
  stdin: { contents: "export { Buildings } from './src/world/Buildings.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
  plugins: [{
    name: 'three-doubles',
    setup(b) {
      b.onResolve({ filter: /^three$/ }, () => ({ path: 'three-doubles', namespace: 'shim' }));
      b.onLoad({ filter: /.*/, namespace: 'shim' }, () => ({
        contents: `export * from '${three}'; import * as T from '${three}';
          export class Float32BufferAttribute extends T.BufferAttribute { constructor(a, s) { super(new Float64Array(a), s); } }`,
        resolveDir: GAME,
      }));
    },
  }],
});
const { Buildings } = await import(pathToFileURL(bundle).href);

const features = JSON.parse(fs.readFileSync(path.join(PACK, 'features.json'), 'utf8'));
const pack = { features, sets: [] };
let calls = [];
const collider = {
  add: (x, y, r, b, t) => calls.push({ post: [x, y, r, b, t] }),
  addFootprint: (pts, b, t) => calls.push({ foot: pts, b, t }),
};
const bs = new Buildings(pack, collider);
const posts = calls.filter((c) => c.post).length, footprints = calls.length - posts;
const shelters = [...bs.shelters].map(([b, s]) => [features.buildings.indexOf(b), s.kind === 'leanto' ? 1 : 0]);
const cells = bs.group.children.map((m) => ({ name: m.name, verts: m.geometry.attributes.position.count, tris: m.geometry.index.count / 3 }));
const samples = picks.map(Number).map((i) => {
  const pos = [], nor = [], col = [], idx = [];
  calls = [];
  bs.extrude(pack, features.buildings[i], pos, nor, col, idx);
  // three (x, z, -y) back to pack (x, y, z)
  const P = [], N = [];
  for (let k = 0; k < pos.length; k += 3) { P.push(pos[k], -pos[k + 2], pos[k + 1]); N.push(nor[k], -nor[k + 2], nor[k + 1]); }
  return { index: i, name: features.buildings[i].name ?? '', pos: P, nor: N, col, idx, colliders: calls };
});
fs.writeFileSync(OUT, JSON.stringify({ pack: slug, ts: commit, buildings: features.buildings.length, posts, footprints, shelters, cells, samples }));
fs.rmSync(dir, { recursive: true, force: true });
console.log(slug, { posts, footprints, shelters: shelters.length, cells: cells.length }, 'sample vertices', samples.map((s) => s.pos.length / 3).join(' '));
