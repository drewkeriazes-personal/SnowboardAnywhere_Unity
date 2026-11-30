// U-57: golden cloud and weather vectors for the C# sky model, printed from the TS game in Node.
// node tools/sky/cloud_vectors.mjs <TS game dir> fixtures/sky <ts commit>
//   e.g. node tools/sky/cloud_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game fixtures/sky 5c6113d
// Bundles TS world/Clouds.ts with the TS checkout's esbuild (its builtData cache stubbed to build at once) and writes
// clouds.json: the SHA-256 and a spread of samples of the two noise textures' bytes (makeNoise: base 64^3 RG, detail
// 32^3 R), the cover table and parseWeather. Nothing is written in the TS checkout.
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, OUT, COMMIT] = process.argv.slice(2);
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
const src = path.join(GAME, 'src', 'world', 'Clouds.ts');
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'cloudvec-')), 'clouds.mjs');
await build({
  stdin: { contents: fs.readFileSync(src, 'utf8') + '\nexport { makeNoise, COVER };\n', resolveDir: path.dirname(src), loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error',
  plugins: [{
    name: 'stub-built-data',
    setup(b) {
      b.onResolve({ filter: /builtData$/ }, () => ({ path: 'builtData', namespace: 'stub' }));
      b.onLoad({ filter: /.*/, namespace: 'stub' }, () => ({ contents: 'export const builtData = (_k, f) => Promise.resolve(f());', loader: 'js' }));
    },
  }],
});
const T = await import(pathToFileURL(bundle).href);

const noise = T.makeNoise();
/** a texture's bytes: hash, length and every stride-th byte (a spread to find where a mismatch starts) */
const tex = (b, stride) => ({
  sha256: crypto.createHash('sha256').update(b).digest('hex'), length: b.length,
  stride, samples: Array.from({ length: Math.ceil(b.length / stride) }, (_, i) => b[i * stride]),
});
const weathers = ['clear', 'off', 'cirrus', 'few', 'scattered', 'broken', 'overcast', 'flurries', 'storm', 'fog', '', null];
const out = {
  source: `TS ${COMMIT} world/Clouds.ts (tools/sky/cloud_vectors.mjs)`,
  base: tex(noise.base, 4099), detail: tex(noise.detail, 257),
  cover: T.COVER, covers: T.CLOUD_COVERS,
  parse: weathers.map((w) => ({ in: w, cover: T.parseWeather(w), overcast: T.parseWeather(w) ? T.isOvercast(T.parseWeather(w)) : null })),
};
fs.mkdirSync(OUT, { recursive: true });
fs.writeFileSync(path.join(OUT, 'clouds.json'), JSON.stringify(out) + '\n');
console.log(`clouds.json: base ${out.base.sha256.slice(0, 12)}, detail ${out.detail.sha256.slice(0, 12)}`);
