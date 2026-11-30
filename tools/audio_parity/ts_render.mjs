// Renders the TS GameAudio (game/src/audio/Audio.ts, unchanged) offline in Chromium for a recorded ride, and reads
// the reference vectors the Unity port's tests compare against. No edit to the TS checkout: the module is bundled
// here with esbuild, the jukebox and the dev hot-reload stubbed (the music is U-77, not this port), AudioContext
// swapped for an OfflineAudioContext that suspends every frame so update() runs at each frame's time, setTimeout
// replaced by a queue on that clock, and Math.random by mulberry32 (seed 1), reseeded after the constructor so the
// port draws the same sequence.
// node ts_render.mjs <TS game dir> <ride.json> <out dir>
import { createRequire } from 'node:module';
import fs from 'node:fs';
import path from 'node:path';

const [GAME, RIDE, OUT] = process.argv.slice(2);
const req = createRequire(path.join(GAME, 'package.json'));
const { build } = req('esbuild');
const { chromium } = req('playwright');

const stub = {
  name: 'stub',
  setup(b) {
    b.onResolve({ filter: /\/Jukebox$|\/hot$/ }, (a) => ({ path: a.path, namespace: 'stub' }));
    b.onLoad({ filter: /.*/, namespace: 'stub' }, (a) => ({
      contents: a.path.endsWith('Jukebox') ? 'export class Jukebox { constructor() { this.playing = false; this.trackName = ""; this.volume = 1; } play() {} stop() {} }' : 'export function hotSwap() {}',
      loader: 'js',
    }));
  },
};
const js = (await build({
  stdin: { contents: "export { GameAudio } from './src/audio/Audio.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'iife', globalName: 'TS', platform: 'browser', write: false, logLevel: 'error', plugins: [stub],
  define: { 'import.meta.env.BASE_URL': '"/"', 'import.meta.hot': 'undefined' },
})).outputFiles[0].text;

const ride = JSON.parse(fs.readFileSync(RIDE, 'utf8'));
const browser = await chromium.launch();
const page = await browser.newPage();
page.on('console', (m) => console.log('[page]', m.text()));
await page.setContent('<html><body></body></html>');
const result = await page.evaluate(async ({ js, ride }) => {
  // mulberry32, as sim/Rng.ts (and the Unity Sim.Rng)
  let s = 1;
  const rand = () => { let t = (s = (s + 0x6d2b79f5) >>> 0); t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
  Math.random = rand;
  const SR = 48000, frames = ride.frames, DUR = frames.length / 60 + 0.5;
  let octx = null;
  window.AudioContext = function () { octx = new OfflineAudioContext(1, Math.ceil(SR * DUR), SR); return octx; };
  window.fetch = () => Promise.reject(new Error('no playlist'));
  let now = 0; const timers = [];
  window.setTimeout = (fn, ms) => { timers.push({ at: now + (ms || 0) / 1000, fn }); return timers.length; };
  (0, eval)(js);
  const audio = new TS.GameAudio();
  audio.source = 'off';
  s = 1; // reseed: the constructor drew the jukebox seed
  audio.start();

  const L = ['flowGroom', 'flowPow', 'flowHard', 'flowCrust', 'carveToe', 'carveHeel', 'skidL', 'windLo', 'windHi', 'rockBody', 'breath'];
  const S = ['rockGrind', 'rockDrag', 'rockSkid'];
  const names = [...L.map((k) => k + '.gain'), ...L.map((k) => k + '.freq'), ...S.map((k) => k + '.gain'), ...S.map((k) => k + '.rate'), 'rumble.gain', 'rumble.freq', 'lift.gain'];
  const read = () => [...L.map((k) => audio[k].gain.gain.value), ...L.map((k) => audio[k].filter.frequency.value), ...S.map((k) => audio[k].gain.gain.value), ...S.map((k) => audio[k].src.playbackRate.value), audio.rumble.gain.gain.value, audio.rumble.osc.frequency.value, audio.liftGain.gain.value];
  const shots = [];
  const burst0 = audio.burst.bind(audio), tone0 = audio.tone.bind(audio);
  let frame = 0;
  audio.burst = (type, freq, dur, gain, q = 0.7, sweep) => { shots.push([frame, 'burst', type, freq, dur, gain, q, sweep ?? 0]); burst0(type, freq, dur, gain, q, sweep); };
  audio.tone = (freq, dur, gain, type = 'sine', glide) => { shots.push([frame, 'tone', type, freq, dur, gain, 0, glide ?? 0]); tone0(freq, dur, gain, type, glide); };
  const params = [], rng = [];
  const step = (f) => {
    const r = frames[f];
    frame = f; now = f / 60;
    for (let i = 0; i < timers.length;) { if (timers[i].at <= now + 1e-9) { const t = timers.splice(i, 1)[0]; t.fn(); } else i++; }
    audio.update(r, r.tuck, r.riding, r.dt, r.passedTower);
    params.push(read()); rng.push(s);
  };
  for (let f = 1; f < frames.length; f++) octx.suspend(f / 60).then(() => { step(f); octx.resume(); });
  step(0);
  const buf = await octx.startRendering();

  // reference vectors: biquad responses, an exponential ramp, the shaper and the oscillators, rendered by Chromium
  const vc = new OfflineAudioContext(1, 4800, SR);
  const freqs = new Float32Array([50, 100, 200, 400, 800, 1200, 1800, 2400, 3000, 4000, 5200, 7000, 10000, 15000]);
  const cfg = [['bandpass', 2200, 0.8], ['lowpass', 400, 0.5], ['highpass', 3500, 0.7], ['bandpass', 1200, 2.5], ['bandpass', 1180, 12], ['lowpass', 160, 0.7], ['bandpass', 3000, 1.6], ['bandpass', 5200, 1.2], ['lowpass', 300, 0.5], ['bandpass', 2400, 6], ['lowpass', 180, 1], ['lowpass', 110, 0.7], ['highpass', 4200, 1.5], ['lowpass', 20000, 0.5]];
  const biquad = cfg.map(([type, f, q]) => {
    const b = vc.createBiquadFilter(); b.type = type; b.frequency.value = f; b.Q.value = q;
    const mag = new Float32Array(freqs.length), ph = new Float32Array(freqs.length);
    b.getFrequencyResponse(freqs, mag, ph);
    return { type, f, q, mag: [...mag], phase: [...ph] };
  });
  const render = async (build) => { const c = new OfflineAudioContext(1, 4800, SR); build(c); return [...(await c.startRendering()).getChannelData(0)]; };
  const ramp = await render((c) => { const k = c.createConstantSource(); const g = c.createGain(); g.gain.setValueAtTime(0.6, 0); g.gain.exponentialRampToValueAtTime(0.001, 0.05); k.connect(g).connect(c.destination); k.start(); });
  const shaper = await render((c) => {
    const b = c.createBuffer(1, 4800, SR), d = b.getChannelData(0); for (let i = 0; i < 4800; i++) d[i] = -1.2 + 2.4 * i / 4799;
    const src = c.createBufferSource(); src.buffer = b; const sh = c.createWaveShaper(); const curve = new Float32Array(1024);
    for (let i = 0; i < 1024; i++) { const x = (i / 1023) * 2 - 1; curve[i] = Math.tanh(1.8 * x) / Math.tanh(1.8); } sh.curve = curve;
    src.connect(sh).connect(c.destination); src.start();
  });
  const osc = {};
  for (const [type, f] of [['sine', 440], ['triangle', 42], ['sawtooth', 55], ['square', 140]]) osc[type] = await render((c) => { const o = c.createOscillator(); o.type = type; o.frequency.value = f; o.connect(c.destination); o.start(); });
  const sel = (a, step) => a.filter((_, i) => i % step === 0);
  return {
    audio: [...buf.getChannelData(0)],
    vectors: { sampleRate: SR, names, params, rng, shots, biquad: { freqs: [...freqs], cfg: biquad }, ramp: sel(ramp, 10), shaper: sel(shaper, 10), osc: Object.fromEntries(Object.entries(osc).map(([k, v]) => [k, v.slice(0, 2400)])) },
  };
}, { js, ride });
await browser.close();
fs.writeFileSync(path.join(OUT, 'ts.f32'), Buffer.from(new Float32Array(result.audio).buffer));
fs.writeFileSync(path.join(OUT, 'ts-vectors.json'), JSON.stringify(result.vectors));
const a = result.audio; let peak = 0, sum = 0; for (const v of a) { peak = Math.max(peak, Math.abs(v)); sum += v * v; }
console.log(`rendered ${(a.length / 48000).toFixed(1)} s, peak ${peak.toFixed(3)}, rms ${Math.sqrt(sum / a.length).toFixed(4)}, ${result.vectors.shots.length} one-shots`);
