// The release zips, on Drew's PC (D7: Unity never builds in CI). From the repo root, Editor closed:
//   node tools/release/package.mjs [--version X.Y.Z] [--menu-stills <dir>] [--skip-build] [--allow-dirty] [--update-test]
// Runs Build.Release in batchmode (Windows x64 and the Apple Silicon .app, Mono, unsigned), then writes
// release/SnowboardAnywhere-Unity-<version>-win.zip, the same with -mac, and release/SHA256SUMS.txt (release/ is
// gitignored), each zip one folder of the zip's name holding the player, README.txt (tools/release/README-player.txt)
// and THIRD-PARTY-NOTICES.txt (tools/release/notices.mjs). "Unity" and the version are in both names so a download
// never unpacks into the folder of the browser game or of another version. --version is the release's version, built
// into the players in place of bundleVersion in unity/ProjectSettings/ProjectSettings.asset (the default). --menu-stills
// is an attract/ folder tools/menu_stills.mjs shot at this commit, put over the project's own. It uploads
// nothing: .github/workflows/release-build.yml runs it, checks the zips and publishes them.
import { execFileSync } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';
import { assetSections, thirdPartyNotices } from './notices.mjs';
import { walk, writeZip } from './zip.mjs';
import { buildHelper, updateEntries } from './updater.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(HERE, '..', '..');
// --update-test: a Windows zip that asks a server on this PC for its updates (update_e2e.mjs), kept apart from real ones
const updateTest = process.argv.includes('--update-test');
const forMac = (...x) => (updateTest ? [] : x);
const OUT = path.join(ROOT, 'release', updateTest ? 'update-test' : '');
const BUILDS = path.join(ROOT, 'unity', 'Builds');
const UNITY = process.env.UNITY_EDITOR || 'C:\\Program Files\\Unity\\Hub\\Editor\\6000.3.29f1\\Editor\\Unity.exe';
const flag = (f) => process.argv.includes(f);
const git = (...a) => execFileSync('git', a, { cwd: ROOT, encoding: 'utf8' }).trim();

// fail before the several-minute build, not at the first zip entry
if (typeof zlib.crc32 !== 'function') throw new Error('needs Node 22.2 or newer (zlib.crc32)');
const SETTINGS = path.join(ROOT, 'unity', 'ProjectSettings', 'ProjectSettings.asset');
const BUNDLE_VERSION = /^(\s*bundleVersion: )(\S+)$/m;
const settings = fs.readFileSync(SETTINGS, 'utf8');
const asked = process.argv.indexOf('--version');
const version = asked < 0 ? BUNDLE_VERSION.exec(settings)?.[2] : process.argv[asked + 1];
if (!/^\d+\.\d+\.\d+$/.test(version ?? '')) throw new Error(`the version is '${version}', not X.Y.Z`);
const commit = git('rev-parse', 'HEAD');
// before the build: Unity itself rewrites packages-lock.json and the like
const dirty = git('status', '--porcelain');
if (dirty && !flag('--allow-dirty')) throw new Error(`uncommitted changes; commit them or pass --allow-dirty:\n${dirty}`);
const stills = process.argv.indexOf('--menu-stills');
if (stills > 0) fs.cpSync(process.argv[stills + 1], path.join(ROOT, 'unity', 'Assets', 'StreamingAssets', 'attract'), { recursive: true });
console.log(`SnowboardAnywhere ${version} at ${commit.slice(0, 7)}${dirty ? ' (with local changes)' : ''}`);

// the What's new page would list these under JUST ADDED in the release itself; "::warning::" shows it on the run's page
const FUN_LIST = 'unity/Assets/Game/UI/FunStuff/FunList.cs';
const undated = [...fs.readFileSync(path.join(ROOT, FUN_LIST), 'utf8')
  .matchAll(/new FunEntry\("([^"]+)"[^;{]*?,\s*Next,/g)].map((m) => m[1]);
if (undated.length) console.warn(`::warning::What's new cards with no release day (${FUN_LIST}): ${undated.join(', ')}`);

// an asset with no licence or credit stops here, before the build clears the player folders; the package half waits
// for the build, which resolves Library/PackageCache (empty in a fresh checkout, stale after a package bump)
assetSections(path.join(ROOT, 'unity'));
const helper = buildHelper(ROOT);
fs.mkdirSync(OUT, { recursive: true });
if (!flag('--skip-build')) {
  // Unity writes over a player folder without clearing it, so stale files would ship
  for (const d of ['Windows', 'Mac']) fs.rmSync(path.join(BUILDS, d), { recursive: true, force: true });
  const log = path.join(OUT, 'unity-build.log');
  console.log(`Unity batchmode Build.Release (log: ${log}), several minutes...`);
  // the players take their version from this file, so the release's version goes in for the build only: the file is
  // put back even when the build fails, and main never needs a bump first
  fs.writeFileSync(SETTINGS, settings.replace(BUNDLE_VERSION, `$1${version}`));
  try {
    execFileSync(UNITY, ['-batchmode', '-quit', '-projectPath', path.join(ROOT, 'unity'),
      '-executeMethod', `SnowboardAnywhere.EditorTools.Build.${updateTest ? 'UpdateTest' : 'Release'}`, '-logFile', log], { stdio: 'inherit' });
  } finally {
    fs.writeFileSync(SETTINGS, settings);
  }
}

const winDir = path.join(BUILDS, 'Windows'), app = path.join(BUILDS, 'Mac', 'SnowboardAnywhere.app');
const mainBin = path.join(app, 'Contents', 'MacOS', 'SnowboardAnywhere');
for (const f of [path.join(winDir, 'SnowboardAnywhere.exe'), ...forMac(mainBin)]) if (!fs.existsSync(f)) throw new Error(`no ${f}: the build failed`);
// arm64 only: a thin Mach-O with CPU_TYPE_ARM64, not x64 or universal
const head = updateTest ? null : fs.readFileSync(mainBin).subarray(0, 8);
if (head && (head.readUInt32LE(0) !== 0xfeedfacf || head.readUInt32LE(4) !== 0x0100000c)) throw new Error(`${mainBin} is not a thin arm64 binary`);
// StreamingAssets (U-71's attract takes, the pack contract, the music pin) ride along when the project has them; the
// music itself is its own download (music.mjs), so a player that carries it is a build gone wrong
if (fs.existsSync(path.join(ROOT, 'unity', 'Assets', 'StreamingAssets'))) {
  for (const d of [path.join(winDir, 'SnowboardAnywhere_Data', 'StreamingAssets'), ...forMac(path.join(app, 'Contents', 'Resources', 'Data', 'StreamingAssets'))]) {
    if (!fs.existsSync(d)) throw new Error(`the project has StreamingAssets but ${d} is missing`);
    if (fs.existsSync(path.join(d, 'music'))) throw new Error(`${d} carries music/: the music ships as its own bundle (tools/release/music.mjs)`);
  }
}

const readme = fs.readFileSync(path.join(HERE, 'README-player.txt'), 'utf8')
  .replaceAll('{version}', version).replaceAll('{commit}', commit.slice(0, 7)).replace(/\r?\n/g, '\r\n');
const notices = thirdPartyNotices(path.join(ROOT, 'unity'));
console.log(`THIRD-PARTY-NOTICES.txt: ${notices.count} packages and asset folders`);
// the names carry the version, so an earlier version's zips would otherwise stay beside the new ones
for (const f of fs.readdirSync(OUT)) if (f.endsWith('.zip') && !updateTest) fs.rmSync(path.join(OUT, f));
const sums = [];
for (const [os, src, name] of [['win', winDir, null], ...forMac(['mac', app, 'SnowboardAnywhere.app'])]) {
  const top = `SnowboardAnywhere-Unity-${version}-${os}`, zip = path.join(OUT, `${top}.zip`);
  const entries = [{ name: `${top}/README.txt`, data: Buffer.from(readme) },
    { name: `${top}/THIRD-PARTY-NOTICES.txt`, data: Buffer.from(notices.text) }];
  walk(src, name ? `${top}/${name}` : top, entries);
  if (os === 'win') entries.push(...updateEntries(helper, top, entries));
  writeZip(zip, entries);
  const bytes = fs.readFileSync(zip);
  sums.push(`${crypto.createHash('sha256').update(bytes).digest('hex')}  ${top}.zip`);
  console.log(`${zip}: ${(bytes.length / 1048576).toFixed(1)} MB, ${entries.length} entries`);
}
fs.writeFileSync(path.join(OUT, 'SHA256SUMS.txt'), sums.join('\n') + '\n');
if (updateTest) {
  console.log('\nAn update test build: never publish it. docs/dev/releases.md > Testing the self-update');
  process.exit(0);
}
console.log(`\nA build by hand is for trying the zips. The music is its own release (tools/release/music.mjs). To release (developer guide > Releases), the workflow builds its own:
  gh workflow run release-build.yml -f version=${version}`);
