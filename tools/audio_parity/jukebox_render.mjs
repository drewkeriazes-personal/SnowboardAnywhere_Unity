// U-77: renders the TS jukebox (game/src/audio/Jukebox.ts, unchanged) offline in Chromium, 10 s of each station's
// style (ska 11, house 12, metal 13, hiphop 14), one after the other, to raw float32 mono at 48 kHz. The schedule
// timer runs every 0.08 s of the render's clock; Math.random is mulberry32 (seed 3). With the C# render
// (JukeboxParityTests.RenderForEars) it prints how each style compares: correlation is meaningless here (the
// noise and the oscillators' phases differ), so it compares level, per style and per 0.25 s.
// node jukebox_render.mjs <TS game dir> <out.f32> [<unity.f32>]
import { createRequire } from 'node:module';
import fs from 'node:fs';
import path from 'node:path';

const [GAME, OUT, OTHER] = process.argv.slice(2);
const STYLES = [['ska', 11], ['house', 12], ['metal', 13], ['hiphop', 14]];
const SEC = 10, SR = 48000;
const req = createRequire(path.join(GAME, 'package.json'));
const js = (await req('esbuild').build({
  stdin: { contents: "export { Jukebox } from './src/audio/Jukebox.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'iife', globalName: 'TS', platform: 'browser', write: false, logLevel: 'error',
  define: { 'import.meta.hot': 'undefined' },
})).outputFiles[0].text;
const browser = await req('playwright').chromium.launch();
const page = await browser.newPage();
await page.setContent('<html><body></body></html>');
const audio = await page.evaluate(async ({ js, STYLES, SEC, SR }) => {
  let s = 3;
  Math.random = () => { let t = (s = (s + 0x6d2b79f5) >>> 0); t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
  let tick = null;
  window.setInterval = (fn) => { tick = fn; return 1; };
  window.clearInterval = () => { tick = null; };
  (0, eval)(js);
  const out = [];
  for (const [style, seed] of STYLES) {
    const ctx = new OfflineAudioContext(1, SR * SEC, SR);
    const jb = new TS.Jukebox(ctx, ctx.destination);
    jb.play(seed, style);
    for (let k = 1; k * 0.08 < SEC; k++) ctx.suspend(k * 0.08).then(() => { tick?.(); ctx.resume(); });
    for (const v of (await ctx.startRendering()).getChannelData(0)) out.push(v);
  }
  return out;
}, { js, STYLES, SEC, SR });
await browser.close();
fs.writeFileSync(OUT, Buffer.from(new Float32Array(audio).buffer));
const read = (f) => new Float32Array(fs.readFileSync(f).buffer.slice(0));
const rms = (a, i0, i1) => { let s = 0; for (let i = i0; i < i1; i++) s += a[i] * a[i]; return Math.sqrt(s / (i1 - i0)); };
console.log(`${OUT}: ${(audio.length / SR).toFixed(1)} s`);
if (OTHER) {
  const a = read(OUT), b = read(OTHER), W = SR / 4;
  STYLES.forEach(([style, seed], k) => {
    const i0 = k * SEC * SR, diffs = [];
    for (let i = i0 + SR; i + W <= i0 + SEC * SR; i += W) { const x = rms(a, i, i + W), y = rms(b, i, i + W); if (x > 1e-3 && y > 1e-3) diffs.push(Math.abs(20 * Math.log10(x / y))); }
    diffs.sort((p, q) => p - q);
    const lvl = 20 * Math.log10(rms(a, i0, i0 + SEC * SR) / rms(b, i0, i0 + SEC * SR));
    console.log(`${style.padEnd(7)} seed ${seed}: TS rms ${rms(a, i0, i0 + SEC * SR).toFixed(3)}, level TS - Unity ${lvl.toFixed(2)} dB; per 0.25 s |dB| median ${diffs[diffs.length >> 1].toFixed(2)}, worst ${diffs.at(-1).toFixed(2)}`);
  });
}
