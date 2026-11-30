// Joins the ride, the TS vectors and the TS render's RMS envelope (per 0.25 s) into the Unity repo's fixture.
// node fixture.mjs <dir> <out.json>
import fs from 'node:fs';
const [dir, out] = process.argv.slice(2);
const ride = JSON.parse(fs.readFileSync(`${dir}/ride.json`, 'utf8'));
const v = JSON.parse(fs.readFileSync(`${dir}/ts-vectors.json`, 'utf8'));
const a = new Float32Array(fs.readFileSync(`${dir}/ts.f32`).buffer.slice(0));
const W = v.sampleRate / 4, rms = [];
for (let i = 0; i + W <= a.length; i += W) { let s = 0; for (let k = i; k < i + W; k++) s += a[k] * a[k]; rms.push(Math.sqrt(s / W)); }
const f32 = (x) => (typeof x === 'number' ? Math.fround(x) : x);
const doc = {
  about: 'U-76 audio parity (FEAT-459): a 20 s Born Free ride on vail ridden by the TS Rider plus a 6 s chair ride, as the per-frame GameAudio.update inputs, and what the TS GameAudio did with them in Chromium (mulberry32 seed 1): the AudioParam values after each frame, the rng state, the one-shots, biquad responses, an exponential ramp, the shaper, the oscillators and the render RMS per 0.25 s. Made by tools/audio_parity/ (docs/developer-guide.md > Ride sounds).',
  run: ride.run, pack: ride.pack, start: ride.start, frames: ride.frames,
  ts: { ...v, params: v.params.map((r) => r.map(f32)), rms },
};
fs.writeFileSync(out, JSON.stringify(doc));
console.log(`${out}: ${(fs.statSync(out).size / 1024).toFixed(0)} KB`);
