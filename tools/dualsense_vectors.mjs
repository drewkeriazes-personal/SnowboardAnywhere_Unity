// U-79: TS reference vectors for the C# DualSense port (dotnet/SnowboardAnywhere.DualSense.Tests). Bundles the TS game's
// sim/DualSense.ts and sim/PadFeedback.ts with its esbuild, then prints: CRCs, trigger effects, the output reports
// (USB and Bluetooth) for a set of feedback states, parsed input reports, and a scripted ride through PadFeedback
// with the DualSense extras faked as connected (what it asks of the motors, lightbar and triggers each frame).
// node tools/dualsense_vectors.mjs <TS game dir> fixtures/dualsense/ts-vectors.json <ts commit>
// (reads the TS checkout, writes only the output file; for example C:/Users/Drew/git/SnowboardAnywhere/game)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const [GAME, OUT, commit] = process.argv.slice(2);
const { build } = createRequire(path.join(GAME, 'package.json'))('esbuild');
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'ds-'));
const bundle = path.join(dir, 'ds.mjs');
await build({
  stdin: { contents: "export * from './src/sim/DualSense.ts'; export { PadFeedback } from './src/sim/PadFeedback.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const ds = await import(pathToFileURL(bundle).href);
const arr = (u) => Array.from(u);

// a fixed byte stream (the C# test does not need it: every input is written out)
let seed = 12345;
const rnd = () => { seed = (Math.imul(seed, 1103515245) + 12345) >>> 0; return seed >>> 16; };
const bytes = (n) => Uint8Array.from({ length: n }, () => rnd() & 0xff);

const crc = [new TextEncoder().encode('123456789'), new Uint8Array(0), bytes(1), bytes(75), bytes(300)].map((b) => ({ bytes: arr(b), crc: ds.crc32Of(b) }));

const triggers = [];
for (let p = -1; p <= 10; p++) for (const s of [-1, 0, 1, 3.4, 8, 9]) triggers.push({ kind: 'feedback', a: p, b: s, c: 0, bytes: arr(ds.triggerFeedback(p, s)) });
for (let a = 1; a <= 8; a++) for (let b = a; b <= 9; b++) for (const s of [0, 1, 5, 8, 10]) triggers.push({ kind: 'weapon', a, b, c: s, bytes: arr(ds.triggerWeapon(a, b, s)) });

const fx = [ds.triggerOff(), ds.triggerFeedback(1, 4), ds.triggerFeedback(5, 8), ds.triggerWeapon(2, 4, 3), ds.triggerWeapon(4, 8, 8)];
const outputs = [];
const states = [
  { strong: 0, weak: 0, light: null, left: 0, right: 0, vibrationV2: true },
  { strong: 1, weak: 0.5, light: [255, 0, 40], left: 1, right: 3, vibrationV2: true },
  { strong: 0.25, weak: 1, light: [10, 200, 30], left: 2, right: 4, vibrationV2: false },
  { strong: -0.5, weak: 1.7, light: null, left: 0, right: 3, vibrationV2: true, setupLightbar: true },
  { strong: 0.333, weak: 0.666, light: [0, 0, 0], left: 4, right: 1, vibrationV2: false, setupLightbar: true },
];
for (const s of states) for (const bt of [false, true]) for (const seq of bt ? [0, 5, 15, 18] : [0]) {
  const r = ds.outputReport({ ...s, left: fx[s.left], right: fx[s.right] }, bt, seq);
  outputs.push({ ...s, left: arr(fx[s.left]), right: arr(fx[s.right]), setupLightbar: !!s.setupLightbar, bt, seq, id: r.id, data: arr(r.data) });
}

// input reports: random bodies plus a few hand-set ones (every hat position, triggers past the press threshold, a touch)
const inputs = [];
const blank = () => ({ buttons: Array.from({ length: 18 }, () => ({ pressed: false, value: 0 })), axes: [0, 0, 0, 0], gyro: [0, 0, 0], touch: { active: false, x: 0, y: 0 }, battery: 0 });
const parse = (data, o) => {
  const st = blank();
  const ok = ds.parseInput(new DataView(data.buffer), o, st);
  inputs.push({ o, data: arr(data), ok, buttons: st.buttons.map((b) => [b.pressed, b.value]), axes: st.axes, gyro: st.gyro, touch: [st.touch.active, st.touch.x, st.touch.y], battery: st.battery });
};
for (let i = 0; i < 24; i++) parse(bytes(63 + (i % 2)), i % 2);
for (let hat = 0; hat <= 9; hat++) { const d = new Uint8Array(63); d.fill(128, 0, 4); d[7] = hat | (hat << 4); d[8] = 1 << (hat % 8); d[9] = hat & 3; d[4] = 20 + hat * 3; d[5] = 255 - hat; d[32] = hat & 1 ? 0x80 : 0x05; d[33] = 0xff; d[34] = 0xa7; d[35] = 0x43; d[52] = hat + 2; parse(d, 0); }
parse(new Uint8Array(52), 0); parse(new Uint8Array(53), 1);

// PadFeedback through a fake connected DualSense; Math.random is a fixed sequence the C# test repeats
let k = 0;
Math.random = () => ((k++ * 7919) % 1000) / 1000;
const hid = ds.dualSense, log = { rumble: null, light: null, left: null, right: null };
Object.defineProperty(hid, 'connected', { get: () => true });
Object.defineProperty(hid, 'live', { get: () => true });
hid.setRumble = (s, w) => { log.rumble = [s, w]; };
hid.setLight = (rgb) => { log.light = rgb ? [...rgb] : null; };
hid.setTriggers = (l, r) => { log.left = arr(l); log.right = arr(r); };
hid.flush = () => undefined;
const pf = new ds.PadFeedback();
pf.triggers = true;
const r = { landingShock: 0, crashed: 0, onGround: true, onFoot: false, speed: 0, surface: { rock: 0, scree: 0, groomed: 0 }, vz: 0, chop: 0, pressing: false, pressBalance: 0, pressDir: 1, scrape: 0, brakeAmt: 0 };
const frames = [];
for (let i = 0; i < 600; i++) {
  const t = i / 60, dt = i % 7 === 3 ? 1 / 30 : 1 / 60;
  r.speed = Math.min(22, t * 2.5); r.onGround = !(i >= 200 && i < 240); r.onFoot = i >= 560;
  r.surface.rock = i >= 60 && i < 120 ? 0.6 : 0; r.surface.scree = i >= 90 && i < 150 ? 0.5 : 0;
  r.surface.groomed = i < 300 ? 0 : Math.min(1, (i - 300) / 100);
  r.vz = Math.sin(t * 9) * (i < 200 ? 1.5 : 0.4);
  if (i === 240) r.landingShock = 0.7; else if (i === 400) r.landingShock = 0.2; else r.landingShock *= 0.9;
  r.crashed = i >= 470 && i < 500 ? 1 : 0;
  if (i % 37 === 0) r.chop += 0.3;
  r.pressing = i >= 320 && i < 450; r.pressBalance = Math.sin(t * 1.3); r.pressDir = i < 380 ? 1 : -1;
  r.scrape = Math.max(0, Math.sin(t * 0.7)) * 0.6; r.brakeAmt = i >= 150 && i < 200 ? 0.9 : 0.2;
  pf.lightbar = i < 520 || i >= 540;
  if (i === 130) pf.trialEvent('start'); if (i === 260) pf.trialEvent('split'); if (i === 280) pf.trialEvent('finish', true);
  if (i === 140 || i === 170) pf.footfall(30 + i / 10);
  const riding = !(i >= 505 && i < 515), monsterDist = i >= 100 && i < 190 ? 200 - i : Infinity, lens = 0x3366cc + i;
  log.rumble = log.light = log.left = log.right = null;
  if (i >= 580) pf.idle(null);
  else pf.update(dt, null, { rider: r, riding, monsterDist, lens });
  frames.push({ dt, rider: JSON.parse(JSON.stringify(r)), riding, monsterDist: Number.isFinite(monsterDist) ? monsterDist : -1, lens, lightbar: pf.lightbar, idle: i >= 580,
    event: i === 130 ? 'start' : i === 260 ? 'split' : i === 280 ? 'finish' : i === 140 || i === 170 ? `footfall:${30 + i / 10}` : '', ...log });
}

fs.mkdirSync(path.dirname(OUT), { recursive: true });
fs.writeFileSync(OUT, JSON.stringify({ commit, crc, triggers, outputs, inputs, padFeedback: { strength: pf.strength, frames } }) + '\n');
console.log(`wrote ${OUT}: ${crc.length} crcs, ${triggers.length} trigger effects, ${outputs.length} output reports, ${inputs.length} input reports, ${frames.length} feedback frames`);
