// U-14 (FEAT-406): the laptop kit. Stages the SpikeMeasure player, a TS build and these scripts in
// unity/Builds/SpikeMeasureKit/ and zips it to unity/Builds/SpikeMeasureKit.zip (both gitignored; never uploaded).
// No packs inside: copy packs/vail beside it on the laptop (README-laptop.txt in the zip).
// node tools/spike_measure/kit.mjs --ts-dist <TS vite build>
//   (build the player first: SpikeAllScene.BuildPlayer; and the TS game: `npx vite build --outDir <dir>` in its game/)
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { HERE, VIEWS_FILE, opt } from './common.mjs';

const builds = path.join(HERE, '..', '..', 'unity', 'Builds');
const player = path.join(builds, 'SpikeMeasure');
const tsDist = path.resolve(opt('--ts-dist', ''));
if (!fs.existsSync(path.join(player, 'SpikeMeasure.exe'))) throw new Error(`no player in ${player}: run SpikeAllScene.BuildPlayer`);
if (!fs.existsSync(path.join(tsDist, 'index.html'))) throw new Error('--ts-dist <TS vite build folder> is needed');

const kit = path.join(builds, 'SpikeMeasureKit'), zip = `${kit}.zip`;
fs.rmSync(kit, { recursive: true, force: true });
fs.rmSync(zip, { force: true });
fs.cpSync(player, path.join(kit, 'SpikeMeasure'), { recursive: true, filter: (f) => !f.includes('_BurstDebugInformation_DoNotShip') });
fs.cpSync(tsDist, path.join(kit, 'ts-dist'), { recursive: true });
for (const f of ['common.mjs', 'unity.mjs', 'ts.mjs', 'report.mjs', 'procmem.ps1', 'README-laptop.txt']) fs.copyFileSync(path.join(HERE, f), path.join(kit, f));
fs.copyFileSync(VIEWS_FILE, path.join(kit, 'views.json'));
fs.writeFileSync(path.join(kit, 'package.json'), JSON.stringify({ name: 'sba-spike-measure', private: true, type: 'module', dependencies: { 'playwright-core': '1.64.1' } }, null, 2));
execFileSync('C:\\Windows\\System32\\tar.exe', ['-a', '-cf', zip, '-C', kit, '.'], { stdio: 'inherit' });
console.log(`kit: ${zip} (${(fs.statSync(zip).size / 1048576).toFixed(0)} MB)`);
