// U-56: golden sun and sky vectors for the C# sky model, printed from the TS game in Node.
// node tools/sky/sky_vectors.mjs <TS game dir> <packs dir> fixtures/sky <ts commit>
//   e.g. node tools/sky/sky_vectors.mjs C:/Users/Drew/git/SnowboardAnywhere/game C:/Users/Drew/Projects/SA_Unity/packs fixtures/sky a696dcf
// Bundles TS world/Sun.ts, SunClock.ts, Sky.ts (Environment, with three.js), Atmosphere.ts and scattering.ts with the TS
// checkout's esbuild and writes:
//   sun.json    sunPosition for each resort (its meta.json lonlat) over dates and hours, and SunClock.apply for the
//               Time of day modes (?time=<hour>, a set hour on the 15th of a month, the pack's own sun)
//   light.json  Environment.setSun per sun and weather: sun direction, colour and intensity, exposure, the hemisphere
//               fill, the shared atmosphere uniform (ATMO), the sun disc, and samples of the sky-view table
// Nothing is written in the TS checkout. Environment gets a stub renderer (it only sets toneMappingExposure).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [GAME, PACKS, OUT, COMMIT] = process.argv.slice(2);
const { build } = await import(pathToFileURL(path.join(GAME, 'node_modules', 'esbuild', 'lib', 'main.js')).href);
// The game's clear midday departs from TS on purpose (SkyLight.Midday.cs: snow brighter than its sky): the same change is
// made to the TS source as it is bundled, so the vectors still check everything else in the light and atmosphere.
const MIDDAY = 'const ramp = (el, from, over) => { const t = Math.min(1, Math.max(0, (el - from) / over)); return t * t * (3 - 2 * t); };\n'
  + 'const midday = (el) => ramp(el, 14, 14);\n';
const edits = {
  'Sky.ts': [['this.sun.intensity = (1.4 + 2.3 * warm) * up;',
      'this.sun.intensity = (1.4 + 2.3 * warm) * up * (this.storm || this.overcast ? 1 : 1 + 0.55 * midday(elevationDeg));'],
    ['const exposure = 0.75 * (0.55 + 0.45 * up);',
      'const exposure = 0.75 * (0.55 + 0.45 * up) * (this.storm || this.overcast ? 1 : 1 + (0.62 / 0.75 - 1) * ramp(elevationDeg, 14, 6));']],
  'Atmosphere.ts': [['const sat = 1 + 0.9 * w,', 'const sat = 1 + 0.9 * w * (1 - midday(st.sunElevationDeg)),'],
    ['* tr * SUN_E', '* tr * SUN_E * (1 - 0.35 * midday(st.sunElevationDeg))'],
    ['* tg * SUN_E', '* tg * SUN_E * (1 - 0.34 * midday(st.sunElevationDeg))'],
    ['* tb * SUN_E', '* tb * SUN_E * (1 - 0.2 * midday(st.sunElevationDeg))']],
};
const middayPlugin = {
  name: 'midday',
  setup(b) {
    b.onLoad({ filter: /world[\\/](Sky|Atmosphere)\.ts$/ }, (a) => {
      let src = fs.readFileSync(a.path, 'utf8');
      for (const [from, to] of edits[path.basename(a.path)]) {
        if (src.split(from).length !== 2) throw new Error(`${a.path}: expected once: ${from}`);
        src = src.replace(from, to);
      }
      return { contents: src + MIDDAY, loader: 'ts' };
    });
  },
};
const bundle = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'skyvec-')), 'sky.mjs');
await build({
  stdin: {
    contents: `export { sunPosition, guessUtcOffset } from './src/world/Sun.ts';
export { SunClock, RESORT_DEFAULT_HOUR } from './src/world/SunClock.ts';
export { Environment } from './src/world/Sky.ts';
export { ATMO } from './src/world/Atmosphere.ts';
export * as THREE from 'three';`,
    resolveDir: GAME, loader: 'ts',
  },
  bundle: true, format: 'esm', platform: 'node', outfile: bundle, logLevel: 'error', plugins: [middayPlugin],
});
const T = await import(pathToFileURL(bundle).href);

const resorts = ['vail', 'bigsky', 'synth'].map((slug) => {
  const m = JSON.parse(fs.readFileSync(path.join(PACKS, slug, 'meta.json'), 'utf8'));
  return { slug, build: m.build, lonlat: m.lonlat, sun: m.sun, zRange: m.zRange };
});

/** JSON with each row of the arrays named in `rows` on a line of its own */
const rowsJson = (o, rows) => '{\n' + Object.entries(o).map(([k, v]) => `"${k}": ` + (rows.includes(k) ? '[\n' + v.map((r) => JSON.stringify(r)).join(',\n') + '\n]' : JSON.stringify(v))).join(',\n') + '\n}\n';

// ---------------------------------------------------------------- sun.json
const dates = [[2026, 2, 15], [2026, 11, 29], [2025, 12, 21], [2026, 6, 21], [2024, 2, 29], [2024, 3, 20], [2026, 1, 1], [2026, 12, 31]];
const hours = [0, 3, 5.5, 6.25, 7, 8.5, 9, 10, 11.75, 12, 13, 14.5, 16, 16.5, 17.25, 18, 19.5, 21, 23.9];
const position = [];
for (const r of resorts) {
  const [lon, lat] = r.lonlat;
  for (const [y, mo, d] of dates) for (const h of hours) for (const off of [T.guessUtcOffset(lon), -6]) {
    const p = T.sunPosition(lon, lat, new Date(Date.UTC(y, mo - 1, d)), h, off);
    position.push({ slug: r.slug, date: [y, mo, d], hour: h, utcOffset: off, azimuth: p.azimuth, elevation: p.elevation });
  }
}
// SunClock.apply: the sun the game sets for ?time= and the Time of day setting (a set hour uses the 15th of the
// month of the current year: recorded as `year`)
const clock = [];
const year = new Date().getFullYear();
for (const r of resorts) {
  const pack = { meta: { lonlat: r.lonlat, sun: r.sun } };
  const cases = [{ time: null, timeOfDay: 'pack', month: 2 }];
  for (const month of [1, 2, 3, 4, 12]) for (const h of [6, 7.5, 9, 12, 13, 15, 16.5, 18, 20]) {
    cases.push({ time: h, timeOfDay: 'pack', month });
    cases.push({ time: null, timeOfDay: h, month });
  }
  for (const c of cases) {
    let set = null;
    const env = { setSun: (a, e) => { set = [a, e]; } };
    const sc = new T.SunClock(env, pack, c.time);
    const s = { timeOfDay: c.timeOfDay, month: c.month };
    sc.apply(s);
    clock.push({ slug: r.slug, ...c, hour: sc.hour(s), utcOffset: sc.utcOff, azimuth: set[0], elevation: set[1] });
  }
}
fs.mkdirSync(OUT, { recursive: true });
fs.writeFileSync(path.join(OUT, 'sun.json'), rowsJson({ ts: COMMIT, year, resorts, position, clock }, ['resorts', 'position', 'clock']));

// ---------------------------------------------------------------- light.json
const rgb = (c) => [c.r, c.g, c.b];
const v3 = (v) => [v.x, v.y, v.z];
const vail = resorts[0];
const [z0, z1] = vail.zRange;
const renderer = { toneMappingExposure: 0 };
const env = new T.Environment(new T.THREE.Scene(), renderer, vail.sun.azimuth, vail.sun.elevation, z0, (z0 + z1) / 2);
const atmo = env.atmo;
const lutIdx = [0, 1, 31, 32, 500, 777, 1024, 1500, 2000, 2047];
const suns = [[160, 30], [135, 12.5], [210, 45.2], [95, 2], [260, -1.5], [300, -5], [180, 60], [72.3, 7.7]];
const weathers = [{}, { bluebird: true }, { overcast: true }, { storm: true }, { cirrus: true, bluebird: true }, { valleyFog: true }, { valleyFog: true, bluebird: true }];
const light = [];
for (const w of weathers) for (const [az, el] of suns) {
  env.bluebird = !!w.bluebird; env.overcast = !!w.overcast; env.storm = !!w.storm; env.cirrus = !!w.cirrus; env.valleyFog = !!w.valleyFog;
  env.setCanopy(0);
  env.setSun(az, el);
  const row = {
    weather: w, azimuth: az, elevation: el,
    sunDir: v3(env.sunDir), sunIntensity: env.sun.intensity, sunColor: rgb(env.sun.color), shadow: env.sun.shadow.intensity,
    exposure: renderer.toneMappingExposure,
    hemiIntensity: env.hemi.intensity, hemiColor: rgb(env.hemi.color), hemiGround: rgb(env.hemi.groundColor),
    atmo: Array.from(T.ATMO), atmoSunColor: rgb(atmo.sunColor), hazeLinear: rgb(atmo.hazeLinear), hazeDisplay: rgb(atmo.hazeDisplay),
    sunDisc: v3(atmo.mat.uniforms.uSunDisc.value), deck: [...atmo.mat.uniforms.uDeck.value.toArray()], cirrus: atmo.mat.uniforms.uCirrus.value,
    lut: lutIdx.map((i) => [i, ...[0, 1, 2].map((c) => T.THREE.DataUtils.fromHalfFloat(atmo.half[i * 4 + c]))]),
  };
  env.setCanopy(0.6);
  row.canopy = { c: 0.6, sunIntensity: env.sun.intensity, hemiIntensity: env.hemi.intensity, hemiColor: rgb(env.hemi.color) };
  env.setCanopy(0);
  light.push(row);
}
fs.writeFileSync(path.join(OUT, 'light.json'), rowsJson({ ts: COMMIT, slug: vail.slug, valleyY: z0, viewerAlt: (z0 + z1) / 2, light }, ['light']));
console.log(`sun.json: ${position.length} positions, ${clock.length} clock rows (year ${year}); light.json: ${light.length} rows`);
