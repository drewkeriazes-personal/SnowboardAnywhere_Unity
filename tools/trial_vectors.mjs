// Time trial visuals from the TS game (world/TrialWorld.ts), for unity/Assets/Game/Props/Tests/TrialRouteTests.cs and
// unity/Assets/Game/Riding/Tests/TrialWorldTests.cs: Born Free's route walls, drawn stretch, beacons and wall colour, and
// the ghost's position for a made-up best, on the props tests' analytic ground.
// node tools/trial_vectors.mjs <TS game dir> <packs dir> fixtures/trial/trial-vectors.json <ts commit>
// (reads the TS checkout and packs/vail/features.json, writes only the out file)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const [GAME, PACKS, OUT, commit] = process.argv.slice(2);
const { build } = createRequire(path.join(GAME, 'package.json'))('esbuild');
globalThis.window = globalThis;
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'trial-')), 'trial.mjs');
await build({
  stdin: {
    contents: "export { TrialWorld } from './src/world/TrialWorld.ts'; export { buildCourses, pointAt } from './src/sim/Courses.ts'; export { TimeTrial } from './src/sim/TimeTrial.ts';",
    resolveDir: GAME, loader: 'ts',
  },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const { TrialWorld, buildCourses, pointAt, TimeTrial } = await import(pathToFileURL(bundle).href);

// the props tests' ground (PropsVectorTests.Analytic) and its normal
const height = (x, y) => 3000 + 0.05 * x - 0.12 * y + 4 * Math.sin(x / 23) * Math.cos(y / 31);
const normal = (x, y) => {
  const hx = 0.05 + (4 / 23) * Math.cos(x / 23) * Math.cos(y / 31), hy = -0.12 - (4 / 31) * Math.sin(x / 23) * Math.sin(y / 31);
  const l = Math.hypot(hx, hy, 1);
  return [-hx / l, -hy / l, 1 / l];
};
const pack = { groundHeight: height, groundNormal: normal };
const features = JSON.parse(fs.readFileSync(path.join(PACKS, 'vail', 'features.json'), 'utf8'));
const courses = buildCourses({ features });
const course = courses.find((c) => c.id === 'born-free');
const r6 = (v) => Math.round(v * 1e6) / 1e6;

const tw = new TrialWorld(pack, courses);
tw.setEnabled(true);
// walls: every vertex of both sides and the foot alpha (the top is always 0)
tw.updateRoute(course, 0, course.checkpoints[0], 0, false);
const walls = tw.walls.map((w) => ({
  pos: Array.from(w.geometry.getAttribute('position').array, r6),
  footAlpha: Array.from(w.geometry.getAttribute('color').array).filter((_, i) => i % 8 === 3).map(r6),
  index: w.geometry.index.count,
}));
const cum = tw.wallCum.map(r6);
// the drawn stretch round the rider
const ranges = [-100, 0, 20, 86.6, 87, 500, 1503.3, 2800, 2927, 3100].map((along) => {
  tw.updateRoute(course, along, course.checkpoints[0], 0, false);
  return { along, start: tw.walls[0].geometry.drawRange.start, count: tw.walls[0].geometry.drawRange.count };
});
// beacons: the next target at each checkpoint, just short of the finish and at it
const nexts = [...course.checkpoints, course.length - 1.5, course.length - 0.5, course.length];
const beacons = nexts.map((next) => {
  tw.updateRoute(course, 100, next, 0, false);
  const p = (m) => [r6(m.position.x), r6(m.position.y), r6(m.position.z)];
  return { next, finish: p(tw.finishBeacon), check: tw.checkBeacon.visible ? p(tw.checkBeacon) : null };
});
// the wall colour (three's linear values), inside and outside
const colors = [[false, 0], [true, 0], [true, 0.37], [true, 1.9]].map(([outside, time]) => {
  tw.updateRoute(course, 100, course.checkpoints[0], time, outside);
  const c = tw.wallMat.color;
  return { outside, time, rgb: [r6(c.r), r6(c.g), r6(c.b)] };
});

// a made-up best down the course: 12 m/s from 20 m in, a stance flip (heading turned round) at 2 s, a crash at 3.5 s,
// air at 4.2 s; the ghost drawn at times between and past the samples
const samples = [];
for (let k = 0; k <= 60; k++) {
  const t = Math.round(k * 10) / 100, d = 20 + 12 * t, p = pointAt(course, d), q = pointAt(course, d + 1);
  let h = Math.atan2(q[0] - p[0], q[1] - p[1]);
  const sw = t >= 2 && t < 3;
  if (sw) h = h + Math.PI > Math.PI ? h - Math.PI : h + Math.PI;
  const air = t >= 4.2 && t < 4.6;
  const f = (air ? 0 : 1) | (k % 9 === 0 ? 2 : 0) | (t >= 3.5 && t < 3.9 ? 4 : 0) | (sw ? 8 : 0) | (t >= 5 ? 16 : 0);
  samples.push({ t, x: r6(p[0]), y: r6(p[1]), z: r6(height(p[0], p[1]) + (air ? 1.5 : 0)), h: r6(h), lg: r6(0.4 * Math.sin(t)), e: r6(0.3 * Math.sin(t * 1.3)), f });
}
const trial = new TimeTrial('vail', courses);
trial.state = 'running';
trial.best = { time: 6, splits: [], samples, date: '2026-12-01T00:00:00.000Z', jumpMode: 'real' };
const ghost = [0, 0.05, 0.37, 1.234, 2.0, 2.04, 3.6, 4.4, 5.95, 6, 6.5].map((t) => {
  const s = trial.ghostAt(t);
  tw.updateGhost(s, 1 / 60);
  const g = tw.ghost.group;
  return { t, visible: g.visible, pos: [r6(g.position.x), r6(g.position.y), r6(g.position.z)], f: s.f };
});

fs.mkdirSync(path.dirname(OUT), { recursive: true });
fs.writeFileSync(OUT, JSON.stringify({
  note: `printed from TS game/src (world/TrialWorld.ts, sim/Courses.ts, sim/TimeTrial.ts) at ${commit} by tools/trial_vectors.mjs in Node, on vail's features and the analytic ground 3000 + 0.05x - 0.12y + 4 sin(x/23) cos(y/31); three.js frame (x, y up, z = -north)`,
  course: course.id, length: course.length, checkpoints: course.checkpoints, cum, walls, ranges, beacons, colors, best: trial.best, ghost,
}) + '\n');
console.log(`wrote ${OUT}: ${cum.length} wall sections, ${ranges.length} ranges, ${beacons.length} beacon steps, ${ghost.length} ghost poses`);
