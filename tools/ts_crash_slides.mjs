// FEAT-451 (U-62): the TS crash slide and ragdoll on exact planes, written to fixtures/crash-slides.json for the C#
// tests (dotnet/SnowboardAnywhere.Rider.Tests). Each case is fallcheck's slide (a crash at 20 m/s straight down the
// fall line, game/tools/fallcheck.mjs) on a steep pitch, a blue, the flat, ice and powder (hardcarvecheck's snow: a
// spring refreeze at 7 am, a fresh day with new snow off the groomers), stepped in 60 Hz frames as the game and
// crashcheck.mjs do, with the ragdoll (world/Ragdoll.ts) started from the rig's bind pose at the crash and stepped
// beside it. Math.random is pinned to the case's `tumble` while the ragdoll starts, so the tumble is the same in C#.
// Read-only on the TS checkout: the bundle goes to the OS temp folder.
//   node tools/ts_crash_slides.mjs [<ts-checkout>]
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const ts = path.resolve(process.argv[2] ?? 'C:/Users/Drew/git/SnowboardAnywhere');
const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const src = path.join(ts, 'game', 'src').replaceAll('\\', '/');
const { build } = await import(pathToFileURL(path.join(ts, 'game', 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'crashslides-'));
const entry = path.join(tmp, 'entry.ts');
fs.writeFileSync(entry, [
  `export { Rider } from '${src}/sim/Rider';`,
  `export { Ragdoll } from '${src}/world/Ragdoll';`,
  `export { buildRig, BONES } from '${src}/world/RiderRig';`,
  `export * as THREE from 'three';`,
].join('\n'));
await build({ entryPoints: [entry], bundle: true, format: 'esm', platform: 'node', outfile: path.join(tmp, 'bundle.mjs'), logLevel: 'error', nodePaths: [path.join(ts, 'game', 'node_modules')] });
const { Rider, Ragdoll, buildRig, BONES, THREE } = await import(pathToFileURL(path.join(tmp, 'bundle.mjs')).href);

const D = Math.PI / 180;
/** fallcheck's plane, falling toward +y (north) at `deg` degrees */
const plane = (deg) => {
  const t = Math.tan(deg * D), k = 1 / Math.hypot(t, 1);
  return { mask: null, coarseFallbacks: 0, mogulAmp: () => 0, groundHeight: (x, y) => -t * y, groundNormal: (x, y, o = [0, 0, 1]) => { o[0] = 0; o[1] = t * k; o[2] = k; return o; } };
};
const input = { steer: 0, tuck: false, brake: false, jumpHeld: false, jumpReleased: false, grab: false };
const mat = new THREE.MeshStandardMaterial();
const mats = new Proxy({}, { get: () => mat });
const FRAME = 1 / 60;
const RADIUS = (i) => (i === 18 || i === 5 ? 0.12 : i === 0 ? 0.14 : 0.07);

const cases = [
  { name: 'steep', deg: 30, snow: 'groomed', tumble: 0.3 },
  { name: 'blue', deg: 20, snow: 'groomed', tumble: 0.7 },
  { name: 'flat', deg: 0, snow: 'groomed', tumble: 0.3 },
  { name: 'ice', deg: 20, snow: 'ice', tumble: 0.3 },
  { name: 'powder', deg: 20, snow: 'powder', tumble: 0.3 },
];
const out = [];
for (const c of cases) {
  const pack = plane(c.deg);
  const r = new Rider(pack, null);
  r.fallLine = 1;
  r.surface.groomed = c.snow === 'powder' ? 0 : 1;
  if (c.snow === 'ice') { r.snowWorld.day = 'spring'; r.snowWorld.hour = 7; }
  if (c.snow === 'powder') { r.snowWorld.day = 'fresh'; r.snowWorld.newSnow = 1; }
  r.reset(0, 0, 0);
  r.vx = 0; r.vy = 20;
  r.crash(1.3);
  // the rig in its bind pose where the sim puts the rider (three.js: x east, y up, z = -north), facing the heading
  const group = new THREE.Group(), rig = buildRig(mats, 'board');
  group.add(rig.body);
  const rd = new Ragdoll(pack, null);
  let t = 0, joints = null, gaps = 0, gapMax = 0, n = 0, low = Infinity, at1 = NaN, at3 = NaN, kind = '';
  const trace = [], p0 = { x: 0, y: 0, z: r.z };
  let first = null;
  while (r.crashed > 0 && t < 10) {
    r.update(FRAME, input); t += FRAME;
    kind ||= r.snow.kind;
    if (Number.isNaN(at1) && t >= 1) at1 = r.speed;
    if (Number.isNaN(at3) && t >= 3) at3 = r.speed;
    if (r.crashed <= 0) break;
    if (!rd.active) {
      group.position.set(r.x, r.z, -r.y); group.rotation.set(0, -r.heading, 0);
      group.updateMatrixWorld(true);
      joints = [];
      for (const b of BONES) { const v = rig.bones[b].getWorldPosition(new THREE.Vector3()); joints.push(v.x, v.y, v.z); }
      const top = rig.bones.Head.localToWorld(new THREE.Vector3(0, 0.2, 0)); joints.push(top.x, top.y, top.z);
      const rnd = Math.random; Math.random = () => c.tumble;
      try { rd.start(rig, new THREE.Vector3(r.vx, r.vz, -r.vy), null); } finally { Math.random = rnd; }
    }
    rd.step(FRAME, new THREE.Vector3(r.x, r.z, -r.y), r.crashMu);
    const pp = rd.p, pel = rd.pelvis;
    first ??= { x: pel.x, z: pel.z };
    for (let i = 0; i < pp.length; i++) low = Math.min(low, pp[i].y - pack.groundHeight(pp[i].x, -pp[i].z) - RADIUS(i));
    const g = Math.hypot(pel.x - r.x, -pel.z - r.y);
    gaps += g; gapMax = Math.max(gapMax, g); n++;
    if (n % 30 === 0) trace.push([n, r.x, r.y, r.z, pel.x, pel.y, pel.z]);
  }
  const pel = rd.pelvis;
  const res = {
    ...c, kind, frames: n,
    sim: { t, dist: Math.hypot(r.x - p0.x, r.y - p0.y), drop: p0.z - r.z, end: r.speed, at1, at3, x: r.x, y: r.y, z: r.z },
    ragdoll: { pelvis: [pel.x, pel.y, pel.z], dist: Math.hypot(pel.x - first.x, pel.z - first.z), gapMean: gaps / n, gapMax, lowest: low },
    joints, trace,
  };
  out.push(res);
  const f = (v, d = 2) => v.toFixed(d);
  console.log(`${c.name.padEnd(6)} ${String(c.deg).padStart(2)} deg ${kind.padEnd(7)}: slide ${f(res.sim.dist)} m in ${f(t)} s, ${f(at1, 1)} m/s at 1 s, up at ${f(r.speed, 1)} m/s, mu ${f(r.crashMu, 3)}; ragdoll ${f(res.ragdoll.dist)} m, off the sim ${f(res.ragdoll.gapMean)} m on average (${f(gapMax)} at most), lowest ${f(low, 3)} m`);
}
const file = path.join(repo, 'fixtures', 'crash-slides.json');
fs.writeFileSync(file, JSON.stringify({
  about: 'FEAT-451 (U-62): written by tools/ts_crash_slides.mjs from the TS sim and world/Ragdoll.ts. Per case: a crash at 20 m/s straight down a `deg` plane (heading 0, fall line 1), stepped in 1/60 s frames until the rider is up; the ragdoll started on the first crashed frame from `joints` (the bind pose, 18 bones and the head top, three.js frame) with Math.random pinned to `tumble`, then stepped each frame toward the sim. trace rows: [frame, sim x, y, z, pelvis x, y, z (three.js)].',
  ts: { commit: (await import('node:child_process')).execSync('git rev-parse --short HEAD', { cwd: ts }).toString().trim() },
  cases: out,
}, null, 1) + '\n');
fs.rmSync(tmp, { recursive: true, force: true });
console.log(`wrote ${path.relative(repo, file)}`);
