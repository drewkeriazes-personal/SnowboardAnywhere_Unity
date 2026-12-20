// FEAT-677: records what the TS Outrun chase sounds do (game/src/audio/ChaseAudio.ts) in Node with a fake AudioContext,
// for the Unity port's tests (fixtures/audio/chase.json): a scripted 42 s chase frame by frame (the breath, drone and wind
// layers after each update, the music stages, the war drums, every one-shot with the random draws it made), and the
// AudioParam automation of each voice shape. Math.random is mulberry32, as the C# side's Sim.Rng. No edit to the TS
// checkout: the module is bundled here with esbuild.
// node chase_record.mjs <TS game dir> <out.json>
import { createRequire } from 'node:module';
import fs from 'node:fs';
import path from 'node:path';
import { execSync } from 'node:child_process';

const [GAME, OUT] = process.argv.slice(2);
const { build } = createRequire(path.join(GAME, 'package.json'))('esbuild');
const js = (await build({
  stdin: { contents: "export { ChaseAudio } from './src/audio/ChaseAudio.ts'; export { Jukebox } from './src/audio/Jukebox.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', write: false, logLevel: 'error',
  define: { 'import.meta.env.BASE_URL': '"/"', 'import.meta.hot': 'undefined' },
})).outputFiles[0].text;
const m = await import('data:text/javascript;base64,' + Buffer.from(js).toString('base64'));

const mulberry = (seed) => { let s = seed >>> 0; return () => { let t = (s = (s + 0x6d2b79f5) >>> 0); t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; };

// ---------------------------------------------------------------- fakes that keep every node and AudioParam call
let made = null;
const param = (value) => {
  const p = { value, calls: [] };
  for (const k of ['setValueAtTime', 'linearRampToValueAtTime', 'exponentialRampToValueAtTime', 'setTargetAtTime']) p[k] = (...a) => { p.calls.push([k, ...a]); return p; };
  return p;
};
const node = (kind) => () => {
  const n = {
    kind, connect: (x) => x, disconnect() {}, start(...a) { n.started = a; }, stop(...a) { n.stopped = a; },
    gain: param(1), frequency: param(kind === 'osc' ? 440 : 350), Q: param(1), detune: param(0),
    positionX: param(0), positionY: param(0), positionZ: param(0),
    threshold: param(-24), knee: param(30), ratio: param(12), attack: param(0.003), release: param(0.25),
  };
  made?.push(n);
  return n;
};
const listener = {};
for (const k of ['positionX', 'positionY', 'positionZ', 'forwardX', 'forwardY', 'forwardZ', 'upX', 'upY', 'upZ']) listener[k] = param(0);
const ctx = {
  currentTime: 0, sampleRate: 48000, listener,
  createGain: node('gain'), createBiquadFilter: node('filter'), createOscillator: node('osc'), createBufferSource: node('src'),
  createPanner: node('panner'), createWaveShaper: node('shaper'), createDynamicsCompressor: node('comp'),
  createBuffer: (c, n, sr) => ({ length: n, sampleRate: sr, getChannelData: () => new Float32Array(n) }),
};
globalThis.window = { setInterval: () => 1, clearInterval() {}, setTimeout: () => 2, clearTimeout() {} };
const timeouts = [];
globalThis.setTimeout = (fn, ms) => { timeouts.push({ fn, ms }); return 3; };

let draws = null;
const useSeed = (seed) => { const r = mulberry(seed); Math.random = () => { const v = r(); draws?.push(v); return v; }; };

const sfx = node('gain')(), noise = { duration: 2 };
let stages = [];
const P = m.ChaseAudio.prototype;
let log = null;
const dest = (c, d) => (d === c.bus ? 'bus' : d === c.sfx ? 'sfx' : 'other');
// every voice call with its arguments (TS's defaults filled in) and the random draws it made
const wrap = (name, row) => {
  const f0 = P[name];
  P[name] = function (...a) {
    const outer = draws; draws = [];
    const entry = row(this, ...a);
    log?.push(entry);
    const r = f0.apply(this, a);
    if (name === 'burst') entry.push(draws); // only a burst draws: its jitter, loop start and offset
    draws = outer?.concat(draws) ?? null;
    return r;
  };
};
wrap('burst', (c, d, type, freq, dur, gain, q = 0.7, sweep, at = 0) => ['burst', dest(c, d), type, freq, dur, gain, q, sweep ?? 0, at, ctx.currentTime]);
wrap('tone', (c, d, freq, dur, gain, type = 'sine', glide, at = 0) => ['tone', dest(c, d), freq, dur, gain, type, glide ?? 0, at, ctx.currentTime]);
wrap('roar', (c, kind) => ['roar', kind, ctx.currentTime]);
wrap('burp', () => ['burp', ctx.currentTime]);
const J = m.Jukebox.prototype, play0 = J.play, stop0 = J.stop;
let inPlay = false; // play stops the last track first: not a stop of the chase's
J.play = function (seed, style) { log?.push(['drums', seed, style]); inPlay = true; try { return play0.call(this, seed, style); } finally { inPlay = false; } };
J.stop = function () { if (log && !inPlay) log.push(['drumsStop']); return stop0.call(this); };

useSeed(1);
made = [];
const chase = new m.ChaseAudio(ctx, sfx, node('gain')(), noise, (g, lp) => log?.push(['stage', g, lp]));
const built = made; made = null;
const filterOf = (layer) => ({ type: layer.filter.type, frequency: layer.filter.frequency.value, Q: layer.filter.Q.value });
const droneOsc = chase.drone.osc, droneFilter = built.find((n) => n.kind === 'filter' && n.frequency.value === 120);
const graph = {
  panner: { panningModel: chase.panner.panningModel, distanceModel: chase.panner.distanceModel, refDistance: chase.panner.refDistance, rolloffFactor: chase.panner.rolloffFactor, maxDistance: chase.panner.maxDistance },
  breath: filterOf(chase.breath), wind: filterOf(chase.wind),
  drone: { type: droneOsc.type, frequency: droneOsc.frequency.value, filter: { type: droneFilter.type, frequency: droneFilter.frequency.value, Q: droneFilter.Q.value } },
  drumsVolume: chase.drums.volume,
};

// ---------------------------------------------------------------- the scripted chase
const DT = 1 / 30, FRAMES = 1260;
const calls = {
  0: [['countBeep', false]], 10: [['countBeep', false]], 20: [['countBeep', false]], 30: [['countBeep', true]],
  40: [['roar', 'spawn']], 200: [['roar', 'sight']], 300: [['boostWhoosh']], 400: [['roar', 'angry']], 401: [['closeCall']],
  450: [['crack']], 600: [['roar', 'giveup']], 700: [['boostWhoosh']], 900: [['stop']], 905: [['pop']], 920: [['gulp']],
  930: [['burp']], 940: [['spit']], 950: [['sting']], 1000: [['roar', 'wake']], 1210: [['fanfare']],
};
const input = (k) => {
  const chasing = (k >= 30 && k < 900) || (k >= 960 && k < 1200);
  let dist = Infinity;
  if (k >= 30 && k < 900) dist = Math.max(5, 420 * (1 - (k - 30) / 870) + 5 + 30 * Math.sin(k / 20));
  else if (k >= 900 && k < 960) dist = 3;
  else if (k >= 960 && k < 1200) dist = 250 + 100 * (k - 960) / 240;
  const boosting = (k >= 300 && k < 390) || (k >= 700 && k < 760);
  return { dist, chasing, boosting };
};
useSeed(2);
const frames = [];
for (let k = 0; k < FRAMES; k++) {
  ctx.currentTime = k * DT;
  log = [];
  const { dist, chasing, boosting } = input(k);
  const these = [...(calls[k] ?? [])];
  if (chasing && Number.isFinite(dist) && k % 15 === 7) these.push(['footfall', dist]);
  for (const [name, ...a] of these) chase[name](...a);
  timeouts.length = 0;
  chase.update(DT, dist, chasing, boosting);
  const later = timeouts.map((t) => t.ms);
  for (const t of timeouts) t.fn(); // the heartbeat's second thump, logged on this frame
  frames.push({
    dist: Number.isFinite(dist) ? dist : null, chasing, boosting, calls: these,
    layers: [chase.breath.gain.gain.value, chase.breath.filter.frequency.value, chase.drone.gain.gain.value, chase.drone.osc.frequency.value, chase.wind.gain.gain.value, chase.wind.filter.frequency.value],
    log, later,
  });
}
log = null;

// ---------------------------------------------------------------- each voice shape's AudioParam automation, at t = 10
const shapes = {};
const shape = (name, f) => {
  useSeed(3);
  ctx.currentTime = 10;
  made = [];
  f();
  shapes[name] = made.map((n) => ({
    kind: n.kind, type: n.type ?? null, start: n.started ?? null, stop: n.stopped ?? null, loop: n.loop ?? null, loopStart: n.loopStart ?? null,
    gain: n.gain, frequency: n.frequency, Q: n.Q, detune: n.detune,
  }));
  made = null;
};
shape('crack', () => chase.crack()); // bursts with and without a sweep, one 0.05 s late, and a tone
shape('closeCall', () => chase.closeCall()); // tones with a glide, one 0.12 s late
for (const kind of ['spawn', 'sight', 'angry', 'giveup', 'wake']) shape(`roar ${kind}`, () => chase.roar(kind));
shape('burp', () => chase.burp());

const commit = execSync('git rev-parse --short HEAD', { cwd: GAME }).toString().trim();
fs.writeFileSync(OUT, JSON.stringify({
  about: `FEAT-677: the TS chase sounds (game/src/audio/ChaseAudio.ts at ${commit}) recorded in Node by tools/audio_parity/chase_record.mjs: the graph's constants, a scripted chase at ${DT.toFixed(4)} s frames (calls then update; layers = breath gain and frequency, drone gain and frequency, wind gain and frequency; log = every voice call (a burst with its random draws), the stages and the drums; later = setTimeout delays in ms), and each voice shape's nodes at t = 10 (Math.random mulberry32, seeds 1 to 3).`,
  dt: DT, graph, frames, shapes,
}));
console.log(`${OUT}: ${(fs.statSync(OUT).size / 1024).toFixed(0)} KB, ${frames.reduce((s, f) => s + f.log.length, 0)} log entries`);
