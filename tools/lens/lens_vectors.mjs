// U-58: golden goggle lens vectors for the C# lens model and the lens shader, printed from the TS game in Node.
// node tools/lens/lens_vectors.mjs <TS game dir> fixtures/lens/lens.json <ts commit>
//   e.g. node tools/lens/lens_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game fixtures/lens/lens.json 5c6113d
// Bundles TS world/Lens.ts (with three.js) with the TS checkout's esbuild and writes:
//   uniforms  GoggleLens.updateLens for every lens at strengths 1, 0.5 and 0.002 (tint, weights, gain, exponents)
//   lods      GoggleLens.updateSize for some target sizes
//   auto      resolveLens for every setting over the weathers and sun heights
//   pixels    the lens fragment shader (FRAG in Lens.ts, here line for line in JS) on a set of inputs: the pixel and its two
//             blurs as the target holds them (sRGB encoded), and the display-linear colour out, per lens and strength
// Nothing is written in the TS checkout.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, OUT, COMMIT] = process.argv.slice(2);
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'lensvec-')), 'lens.mjs');
await build({
  stdin: { contents: `export * from './src/world/Lens.ts';`, resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
});
const T = await import(pathToFileURL(bundle).href);

const lens = new T.GoggleLens();
const u = lens.mat.uniforms;
const lenses = Object.keys(T.LENSES);
const strengths = [1, 0.5, 0.002];
const uniforms = [];
for (const id of lenses) for (const k of strengths) {
  lens.lens = id; lens.strength = k; lens.updateLens();
  uniforms.push({ lens: id, strength: k, active: lens.active, tint: u.uTint.value.toArray(), w: u.uW.value.toArray(), gain: u.uGain.value, local: u.uLocal.value, mid: u.uMid.value });
}
const lods = [[1280, 720], [1920, 1080], [2560, 1440], [800, 600], [320, 200], [64, 64]].map(([w, h]) => {
  lens.updateSize(w, h);
  return { w, h, lod1: u.uLod1.value, lod2: u.uLod2.value };
});
const weathers = ['off', 'few', 'cirrus', 'scattered', 'broken', 'overcast', 'flurries', 'storm', 'nonsense'];
const auto = [];
for (const setting of [...T.LENS_ORDER, 'nonsense', null]) for (const weather of weathers) for (const sunY of [-0.5, -0.031, -0.03, 0, 0.1, 0.1999, 0.2, 0.6, 1]) {
  auto.push({ setting, weather, sunY, lens: T.resolveLens(setting ?? undefined, weather, sunY) });
}

// FRAG, line for line (GLSL step(e, x) is x >= e)
const dec = (c) => c.map((v) => { v = Math.max(v, 0); return v >= 0.04045 ? ((v + 0.055) / 1.055) ** 2.4 : v / 12.92; });
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
function frag(s, s1, s2, U) {
  let c = dec(s);
  const L = dot(c, U.w) + 1e-3, b1 = dot(dec(s1), U.w) + 1e-3, b2 = dot(dec(s2), U.w) + 1e-3;
  const r1 = Math.log(L / b1), r2 = Math.log(b1 / b2);
  const g = Math.exp(U.local * r1 * Math.exp(-r1 * r1 * 60) + U.mid * r2 * Math.exp(-r2 * r2 * 25));
  c = c.map((v, i) => v * U.tint[i] * g * U.gain);
  const m = Math.max(...c);
  if (m > 0.85) c = c.map((v) => v * (0.85 + 0.15 * (1 - Math.exp((0.85 - m) / 0.15))) / m);
  return c.map((v) => Math.min(1, Math.max(0, v)));
}

// inputs: snow-like greys and blues, the tints' colours, darks, near-whites; each with blurs a little darker and brighter
// (the contrast terms), equal (no boost) and far off (a hard edge, faded out)
const base = [
  [0.92, 0.94, 0.97], [0.8, 0.82, 0.86], [0.62, 0.66, 0.74], [0.45, 0.5, 0.6], [0.3, 0.33, 0.4], [0.12, 0.12, 0.14],
  [0.02, 0.02, 0.03], [0.0, 0.0, 0.0], [1, 1, 1], [0.98, 0.96, 0.9], [0.55, 0.7, 0.95], [0.25, 0.45, 0.8],
  [0.35, 0.3, 0.2], [0.2, 0.35, 0.15], [0.9, 0.5, 0.3], [0.05, 0.3, 0.6], [0.7, 0.7, 0.7], [0.5, 0.5, 0.5],
];
const blurs = [[1, 1], [0.97, 1.02], [1.04, 0.95], [0.9, 1.1], [1.15, 0.85], [0.6, 1.4], [2.5, 0.3]];
const inputs = [];
for (const c of base) for (const [k1, k2] of blurs) inputs.push([c, c.map((v) => Math.min(1, v * k1)), c.map((v) => Math.min(1, v * k1 * k2))]);
const pixels = uniforms.map((U) => ({ lens: U.lens, strength: U.strength, out: inputs.map(([s, s1, s2]) => frag(s, s1, s2, U)) }));

const rows = (a) => '[\n' + a.map((r) => JSON.stringify(r)).join(',\n') + '\n]';
fs.mkdirSync(path.dirname(OUT), { recursive: true });
fs.writeFileSync(OUT, `{\n"ts": ${JSON.stringify(COMMIT)},\n"uniforms": ${rows(uniforms)},\n"lods": ${rows(lods)},\n"auto": ${rows(auto)},\n"inputs": ${rows(inputs)},\n"pixels": ${rows(pixels)}\n}\n`);
console.log(`wrote ${OUT}: ${uniforms.length} uniforms, ${lods.length} sizes, ${auto.length} auto rows, ${inputs.length} inputs x ${pixels.length} lens rows`);
