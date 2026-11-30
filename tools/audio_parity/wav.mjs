// Raw float32 mono at 48 kHz to a 16-bit mono WAV at 24 kHz (a 64-tap windowed-sinc low-pass at 11 kHz, then every
// second sample), the same for both renders. With two inputs it also prints how the renders compare per section.
// node wav.mjs <in.f32> <out.wav> [<other.f32>]
import fs from 'node:fs';
const [inp, out, other] = process.argv.slice(2);
const read = (f) => new Float32Array(fs.readFileSync(f).buffer.slice(0));
const a = read(inp);
const N = 64, fc = 11000 / 48000, h = [];
for (let i = 0; i < N; i++) { const m = i - (N - 1) / 2, w = 0.42 - 0.5 * Math.cos(2 * Math.PI * i / (N - 1)) + 0.08 * Math.cos(4 * Math.PI * i / (N - 1)); h.push(2 * fc * (m === 0 ? 1 : Math.sin(2 * Math.PI * fc * m) / (2 * Math.PI * fc * m)) * w); }
const n = Math.floor(a.length / 2), pcm = Buffer.alloc(44 + n * 2);
for (let j = 0; j < n; j++) { let s = 0; for (let k = 0; k < N; k++) { const i = 2 * j - k + N / 2; if (i >= 0 && i < a.length) s += h[k] * a[i]; } pcm.writeInt16LE(Math.max(-32768, Math.min(32767, Math.round(s * 32767))), 44 + j * 2); }
pcm.write('RIFF', 0); pcm.writeUInt32LE(36 + n * 2, 4); pcm.write('WAVE', 8); pcm.write('fmt ', 12); pcm.writeUInt32LE(16, 16); pcm.writeUInt16LE(1, 20); pcm.writeUInt16LE(1, 22);
pcm.writeUInt32LE(24000, 24); pcm.writeUInt32LE(48000, 28); pcm.writeUInt16LE(2, 32); pcm.writeUInt16LE(16, 34); pcm.write('data', 36); pcm.writeUInt32LE(n * 2, 40);
fs.writeFileSync(out, pcm);
console.log(`${out}: ${(n / 24000).toFixed(1)} s, ${(pcm.length / 1024).toFixed(0)} KB`);
if (other) {
  const b = read(other);
  for (const [name, t0, t1] of [['carve and wind', 2, 8], ['pop and landing', 8.9, 10.2], ['tuck (most wind)', 13, 16], ['brake', 18.5, 20], ['chair', 20.5, 26], ['whole', 0, 27]]) {
    let ab = 0, aa = 0, bb = 0;
    for (let i = Math.floor(t0 * 48000); i < Math.min(a.length, b.length, t1 * 48000); i++) { ab += a[i] * b[i]; aa += a[i] * a[i]; bb += b[i] * b[i]; }
    console.log(`${name.padEnd(18)} ${t0}-${t1} s: correlation ${(ab / Math.sqrt(aa * bb)).toFixed(3)}, level ${(10 * Math.log10(aa / bb)).toFixed(2)} dB`);
  }
}
