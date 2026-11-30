// U-26: 30 s TS reference paths for the C# envelope test. The FEAT-398 recorder's cases, grounds and starts (copied
// from game/tools/trace_record.mjs), ridden 30 s instead of 4 to 6, sampled every 12th step (10 Hz). Checks every
// step it shares with the golden trace against that trace, so it is the same ride.
// node tools/trace_envelope.mjs <TS game dir> <packs dir> fixtures/traces fixtures/envelope <ts commit>
// (reads the TS checkout and packs/synth, writes only <out dir>; for example C:/Users/Drew/git/SnowboardAnywhere/game ../packs)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const [GAME, PACKS, TRACES, OUT, commit] = process.argv.slice(2);
const { build } = createRequire(path.join(GAME, 'package.json'))('esbuild');
const { installPackLoaders } = await import(pathToFileURL(path.join(GAME, 'tools', 'png.mjs')).href);
installPackLoaders();
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'env-'));
const bundle = path.join(dir, 'sim.mjs');
await build({
  stdin: { contents: "export { Rider } from './src/sim/Rider.ts'; export { Collider } from './src/sim/Collider.ts'; export { Pack } from './src/pack/Pack.ts'; export { mogulHeight } from './src/terrain/Moguls.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const { Rider, Collider, Pack, mogulHeight } = await import(pathToFileURL(bundle).href);

const D = Math.PI / 180;
function plane(deg) {
  const t = Math.tan(deg * D), k = 1 / Math.hypot(t, 1);
  return { mask: null, coarseFallbacks: 0, mogulAmp: () => 0, groundHeight: (x, y) => -t * y,
    groundNormal: (x, y, o = [0, 0, 1]) => { o[0] = 0; o[1] = t * k; o[2] = k; return o; } };
}
function mogulPlane(deg, amp) {
  const SL = Math.tan(deg * D);
  const runIn = (y) => { const t = Math.min(1, Math.max(0, (-10 - y) / 5)); return t * t * (3 - 2 * t); };
  const h = (x, y) => SL * y + mogulHeight(x, y, amp * runIn(y), 0, -SL, 0);
  return { coarseFallbacks: 0, mask: { sample: (_x, _y, o = [0, 0, 0, 0]) => { o[0] = o[1] = o[2] = o[3] = 0; return o; } },
    mogulAmp: () => amp, groundHeight: h,
    groundNormal: (x, y, o = [0, 0, 0]) => {
      const e = 0.25, dx = (h(x + e, y) - h(x - e, y)) / (2 * e), dy = (h(x, y + e) - h(x, y - e)) / (2 * e), l = Math.hypot(dx, dy, 1);
      o[0] = -dx / l; o[1] = -dy / l; o[2] = 1 / l; return o;
    } };
}
async function synth() {
  const base = path.join(PACKS, 'synth').replaceAll('\\', '/');
  const pack = await Pack.load(base);
  const sets = [...pack.sets, pack.mask, pack.ao, pack.dir, pack.moguls, pack.traffic].filter(Boolean);
  for (const s of sets) s.request(-1e9, -1e9, 1e9, 1e9);
  while (sets.some((s) => s.inFlight > 0)) await new Promise((r) => setTimeout(r, 5));
  for (const s of sets) if (!s.request(-1e9, -1e9, 1e9, 1e9)) throw new Error(`a tile of ${s.baseUrl} did not load`);
  const collider = new Collider();
  for (const key of pack.meta.instances.treeCells) {
    const d = new Float32Array(fs.readFileSync(`${base}/trees/${key}.bin`).buffer.slice(0));
    for (let i = 0; i < d.length; i += 6) collider.add(d[i], d[i + 1], Math.max(0.15, d[i + 3] * 0.02), d[i + 2] - 1, d[i + 2] + d[i + 3], 0, NaN);
  }
  return { pack, collider };
}
const input = (o = {}) => ({ steer: 0, tuck: false, brake: false, jumpHeld: false, jumpReleased: false, grab: false, squat: false, skate: false, lean: 0, balance: 0, ...o });
const CASES = {
  carve: { v: 10, input: (t) => input({ steer: t < 0.5 ? 0 : Math.sin(Math.PI * (t - 0.5) / 1.2) > 0 ? 0.8 : -0.8 }) },
  brake: { v: 14, input: (t) => input({ brake: t >= 1 }) },
  jump: { v: 10, input: (t, prev) => input({ jumpHeld: t >= 0.5 && t < 1, jumpReleased: t >= 1 && prev.jumpHeld, steer: t >= 1 && t < 1.6 ? 1 : 0 }) },
  moguls: { v: 8, input: (t) => input({ steer: 0.3 * Math.sin(2 * Math.PI * t / 1.5) }) },
  crash: { v: 12, input: () => input() },
};
const DTS = [1 / 60, 1 / 72, 1 / 50, 1 / 60];
const SECS = 30, EVERY = 12;
function synthStart(name, world) {
  if (name === 'moguls') return { x: 305, y: -400, heading: 0 };
  if (name !== 'crash') return { x: 781, y: -400, heading: 0 };
  let hits = [];
  for (let y = -600; !hits.length; y += 10) hits = world.collider.near(781, y, 40);
  hits.sort((a, b) => Math.abs(a[0] - 781) - Math.abs(b[0] - 781) || a[1] - b[1]);
  const [tx, ty] = hits[0];
  return { x: tx, y: ty - 12, heading: 0 };
}
const FIELDS = ['x', 'y', 'z', 'speed', 'heading', 'onGround', 'crashed'];
const json = (v) => JSON.stringify(v, (_k, x) => (typeof x === 'number' && !Number.isFinite(x) ? String(x) : x));

function record(name, groundKind, world) {
  const c = CASES[name];
  let pack, collider = null, start;
  if (groundKind === 'plane') {
    const deg = name === 'brake' ? 25 : 20;
    if (name === 'moguls') { pack = mogulPlane(25, 1); start = { x: 0, y: 0, heading: Math.PI }; }
    else { pack = plane(deg); start = { x: 0, y: 0, heading: 0 }; }
    if (name === 'crash') { collider = new Collider(); collider.add(0, 15, 0.3, pack.groundHeight(0, 15) - 1, pack.groundHeight(0, 15) + 12, 0, NaN); }
  } else { pack = world.pack; collider = world.collider; start = synthStart(name, world); }
  const r = new Rider(pack, collider);
  r.reset(start.x, start.y, start.heading, 1);
  if (groundKind === 'plane' && name !== 'moguls') r.surface.groomed = 1;
  r.surface.worn ??= 0;
  const n = pack.groundNormal(r.x, r.y, [0, 0, 1]);
  r.vx = Math.sin(start.heading) * c.v; r.vy = Math.cos(start.heading) * c.v;
  r.vz = -(n[0] * r.vx + n[1] * r.vy) / n[2];
  const golden = JSON.parse(fs.readFileSync(path.join(TRACES, `${name}-${groundKind}.json`), 'utf8'));
  const gs = golden.frames.flatMap((f) => f.steps), ix = FIELDS.map((f) => golden.fields.indexOf(f));
  const samples = [];
  let k = 0;
  r.onStep = () => {
    k++;
    const row = FIELDS.map((f) => r[f]);
    if (k <= gs.length && ix.some((j, i) => json(gs[k - 1][j]) !== json(row[i]))) throw new Error(`${name}-${groundKind}: step ${k} is not the golden trace's`);
    if (k % EVERY === 0) samples.push([k / 120, ...row]);
  };
  let t = 0, prev = input();
  for (let f = 0; t < SECS; f++) {
    const dt = DTS[f % DTS.length], inp = c.input(t, prev), given = { ...inp };
    r.lastHit = ''; r.hitSpeed = 0;
    r.update(dt, inp);
    prev = given; t += dt;
  }
  const out = { format: 1, name: `${name}-${groundKind}`, source: `TS game ${commit}: trace_record.mjs's case ridden ${SECS} s (U-26 tools/trace_envelope.mjs)`, secs: SECS, every: EVERY, fields: ['t', ...FIELDS], samples };
  fs.writeFileSync(path.join(OUT, `${name}-${groundKind}.json`), json(out).replace(/\],\[/g, '],\n[') + '\n');
  console.log(`${name}-${groundKind}: ${k} steps (first ${gs.length} equal to the golden trace), ${samples.length} samples, ends at (${r.x.toFixed(1)}, ${r.y.toFixed(1)}, ${r.z.toFixed(1)}) ${r.speed.toFixed(1)} m/s${r.crashed > 0 ? ' crashed' : ''}${r.onFoot ? ' on foot' : ''}`);
}
fs.mkdirSync(OUT, { recursive: true });
const world = await synth();
for (const n of Object.keys(CASES)) for (const g of ['plane', 'synth']) record(n, g, world);
fs.rmSync(dir, { recursive: true, force: true });
