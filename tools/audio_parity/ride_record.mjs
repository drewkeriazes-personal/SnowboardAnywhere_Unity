// Records a scripted 20 s Born Free ride (vail) with the TS Rider in Node, then a 6 s chair ride, as the per-frame
// inputs GameAudio.update reads. Output: ride.json (one row per 1/60 s frame).
// node ride_record.mjs <TS game dir> <packs dir> <out.json>
import { createRequire } from 'node:module';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, PACKS, OUT] = process.argv.slice(2);
const req = createRequire(path.join(GAME, 'package.json'));
const { build } = req('esbuild');
const { installPackLoaders } = await import(pathToFileURL(path.join(GAME, 'tools', 'png.mjs')).href);
installPackLoaders();
const dir = path.dirname(OUT);
const bundle = path.join(dir, 'sim.bundle.mjs');
await build({
  stdin: { contents: "export { Rider } from './src/sim/Rider.ts'; export { Collider } from './src/sim/Collider.ts'; export { Pack } from './src/pack/Pack.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const { Rider, Collider, Pack } = await import(pathToFileURL(bundle).href);

const base = path.join(PACKS, 'vail').replaceAll('\\', '/');
const features = JSON.parse(fs.readFileSync(`${base}/features.json`, 'utf8'));
// RunStart.Find (Unity Game/Ride/RunStart.cs), for Born Free
const segs = features.runs.filter((r) => r.name === 'Born Free' && !r.area && r.points?.length >= 2).map((r) => { const p = [...r.points]; if (p[0][2] < p[p.length - 1][2]) p.reverse(); return p; });
let best = null, bestLen = 0;
for (let h = 0; h < segs.length; h++) {
  const used = new Set([h]); const chain = [...segs[h]];
  for (;;) {
    const end = chain[chain.length - 1]; let pick = -1, pd = 25;
    for (let i = 0; i < segs.length; i++) { if (used.has(i)) continue; const d = Math.hypot(segs[i][0][0] - end[0], segs[i][0][1] - end[1]); if (d < pd && segs[i][0][2] <= end[2] + 5) { pd = d; pick = i; } }
    if (pick < 0) break; used.add(pick); chain.push(...segs[pick].slice(1));
  }
  let len = 0; for (let i = 1; i < chain.length; i++) len += Math.hypot(chain[i][0] - chain[i - 1][0], chain[i][1] - chain[i - 1][1]);
  if (len > bestLen) { bestLen = len; best = chain; }
}
const p0 = best[0], p1 = best[1], dl = Math.hypot(p1[0] - p0[0], p1[1] - p0[1]);
const sx = p0[0] - (p1[0] - p0[0]) / dl * 6, sy = p0[1] - (p1[1] - p0[1]) / dl * 6, heading = Math.atan2((p1[0] - p0[0]) / dl, (p1[1] - p0[1]) / dl);

const pack = await Pack.load(base);
const sets = [...pack.sets, pack.mask, pack.ao, pack.dir, pack.moguls, pack.traffic].filter(Boolean);
const B = 1500, box = [sx - B, sy - B, sx + B, sy + B];
for (const s of sets) s.request(...box);
while (sets.some((s) => s.inFlight > 0)) await new Promise((r) => setTimeout(r, 5));
const collider = new Collider();
for (const key of pack.meta.instances.treeCells) {
  const f = `${base}/trees/${key}.bin`; if (!fs.existsSync(f)) continue;
  const d = new Float32Array(fs.readFileSync(f).buffer.slice(0));
  for (let i = 0; i < d.length; i += 6) if (Math.abs(d[i] - sx) < B && Math.abs(d[i + 1] - sy) < B) collider.add(d[i], d[i + 1], Math.max(0.15, d[i + 3] * 0.02), d[i + 2] - 1, d[i + 2] + d[i + 3], 0, NaN);
}

const r = new Rider(pack, collider);
r.rng.seed?.(1);
r.surface.groomed = 1;
r.reset(sx, sy, heading);

/** steer toward the run polyline 30 m ahead, with S-turns on top; a pop at 8.4 to 9 s, a tuck from 13 to 16 s */
function nearestAhead(x, y) {
  let bd = Infinity, bi = 1;
  for (let i = 1; i < best.length; i++) { const d = Math.hypot(best[i][0] - x, best[i][1] - y); if (d < bd) { bd = d; bi = i; } }
  for (let i = bi; i < best.length; i++) if (Math.hypot(best[i][0] - x, best[i][1] - y) > 30) return best[i];
  return best[best.length - 1];
}
const wrap = (a) => Math.atan2(Math.sin(a), Math.cos(a));
const FIELDS = ['speed', 'onGround', 'unstrapped', 'onFoot', 'slopeDeg', 'edgeAngle', 'toeSign', 'hardCarve', 'lateralG', 'skid', 'scrape', 'landingShock', 'exertion', 'airTime', 'vz', 'crashed', 'pressing', 'pressBalance', 'lastHit', 'strapState', 'skate', 'discipline'];
const rows = [];
const DT = 1 / 60;
let prevJump = false;
for (let f = 0; f < 20 * 60; f++) {
  const t = f * DT;
  const a = nearestAhead(r.x, r.y), want = Math.atan2(a[0] - r.x, a[1] - r.y);
  const follow = Math.max(-1, Math.min(1, wrap(want - r.heading) * 1.5));
  const s = t < 1.5 ? 0 : 0.75 * Math.sin(2 * Math.PI * (t - 1.5) / 2.6);
  const jumpHeld = t >= 8.4 && t < 9;
  const input = { steer: Math.max(-1, Math.min(1, follow + s)), tuck: t >= 13 && t < 16, brake: t >= 18.5, jumpHeld, jumpReleased: !jumpHeld && prevJump, grab: false, squat: false, skate: false, lean: 0, balance: 0 };
  prevJump = jumpHeld;
  r.lastHit = ''; r.hitSpeed = 0;
  r.update(DT, input);
  const row = { t, dt: DT, tuck: input.tuck, riding: false, passedTower: false };
  for (const k of FIELDS) row[k] = r[k];
  row.surface = { rock: r.surface.rock, scree: r.surface.scree, canopy: r.surface.canopy, shrub: r.surface.shrub };
  row.snow = { groomed: r.snow.groomed, powder: r.snow.powder, slush: r.snow.slush, chop: r.snow.chop, ice: r.snow.ice };
  rows.push(row);
}
// the chair: 6 s riding at chair speed, off the ground, towers passed at 2 and 4.5 s, unloaded at 6 s, then 1 s stood
const last = rows[rows.length - 1];
for (let f = 0; f < 7 * 60; f++) {
  const t = 20 + f * DT, riding = t < 26;
  rows.push({ ...last, t, speed: riding ? 5 : 0, onGround: true, edgeAngle: 0, hardCarve: 0, lateralG: 0, skid: 0, scrape: 0, landingShock: 0, airTime: 0, vz: 0, crashed: 0, lastHit: '', tuck: false, riding,
    passedTower: riding && (Math.abs(t - 22) < DT / 2 || Math.abs(t - 24.5) < DT / 2) });
}
const round = (v) => (typeof v === 'number' ? Math.round(v * 1e6) / 1e6 : v);
fs.writeFileSync(OUT, JSON.stringify({ run: 'Born Free', pack: 'vail', start: { x: sx, y: sy, heading }, frames: rows }, (_k, v) => round(v)));
const sp = rows.slice(0, 1200).map((x) => x.speed);
console.log(`start ${sx.toFixed(1)},${sy.toFixed(1)} frames ${rows.length}; speed max ${Math.max(...sp).toFixed(1)} end ${sp[1199].toFixed(1)}; air frames ${rows.filter((x) => !x.onGround).length}; crashed ${rows.filter((x) => x.crashed > 0).length}; maxEdge ${Math.max(...rows.map((x) => Math.abs(x.edgeAngle))).toFixed(2)}; groomed ${rows[600].snow.groomed}`);
