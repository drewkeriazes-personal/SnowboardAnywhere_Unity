// The release zips, on Drew's PC (D7: Unity never builds in CI). From the repo root, Editor closed:
//   node tools/release/package.mjs [--version X.Y.Z] [--skip-build] [--allow-dirty]
// Runs Build.Release in batchmode (Windows x64 and the Apple Silicon .app, Mono, unsigned), then writes
// release/SnowboardAnywhere-Unity-<version>-win.zip, the same with -mac, and release/SHA256SUMS.txt (release/ is
// gitignored), each zip one folder of the zip's name holding the player, README.txt (tools/release/README-player.txt)
// and THIRD-PARTY-NOTICES.txt (tools/release/notices.mjs). "Unity" and the version are in both names so a download
// never unpacks into the folder of the browser game or of another version. --version is the release's version, built
// into the players in place of bundleVersion in unity/ProjectSettings/ProjectSettings.asset (the default). It uploads
// nothing: .github/workflows/release-build.yml runs it, checks the zips and publishes them.
import { execFileSync } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';
import { assetSections, thirdPartyNotices } from './notices.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(HERE, '..', '..');
const OUT = path.join(ROOT, 'release');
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
console.log(`SnowboardAnywhere ${version} at ${commit.slice(0, 7)}${dirty ? ' (with local changes)' : ''}`);

// an asset with no licence or credit stops here, before the build clears the player folders; the package half waits
// for the build, which resolves Library/PackageCache (empty in a fresh checkout, stale after a package bump)
assetSections(path.join(ROOT, 'unity'));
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
      '-executeMethod', 'SnowboardAnywhere.EditorTools.Build.Release', '-logFile', log], { stdio: 'inherit' });
  } finally {
    fs.writeFileSync(SETTINGS, settings);
  }
}

const winDir = path.join(BUILDS, 'Windows'), app = path.join(BUILDS, 'Mac', 'SnowboardAnywhere.app');
const mainBin = path.join(app, 'Contents', 'MacOS', 'SnowboardAnywhere');
for (const f of [path.join(winDir, 'SnowboardAnywhere.exe'), mainBin]) if (!fs.existsSync(f)) throw new Error(`no ${f}: the build failed`);
// arm64 only: a thin Mach-O with CPU_TYPE_ARM64, not x64 or universal
const head = fs.readFileSync(mainBin).subarray(0, 8);
if (head.readUInt32LE(0) !== 0xfeedfacf || head.readUInt32LE(4) !== 0x0100000c) throw new Error(`${mainBin} is not a thin arm64 binary`);
// StreamingAssets (U-71's attract takes, the pack contract, the music) ride along when the project has them
if (fs.existsSync(path.join(ROOT, 'unity', 'Assets', 'StreamingAssets'))) {
  for (const d of [path.join(winDir, 'SnowboardAnywhere_Data', 'StreamingAssets'), path.join(app, 'Contents', 'Resources', 'Data', 'StreamingAssets')])
    if (!fs.existsSync(d)) throw new Error(`the project has StreamingAssets but ${d} is missing`);
}

const readme = fs.readFileSync(path.join(HERE, 'README-player.txt'), 'utf8')
  .replaceAll('{version}', version).replaceAll('{commit}', commit.slice(0, 7)).replace(/\r?\n/g, '\r\n');
const notices = thirdPartyNotices(path.join(ROOT, 'unity'));
console.log(`THIRD-PARTY-NOTICES.txt: ${notices.count} packages and asset folders`);
// the names carry the version, so an earlier version's zips would otherwise stay beside the new ones
for (const f of fs.readdirSync(OUT)) if (f.endsWith('.zip')) fs.rmSync(path.join(OUT, f));
const sums = [];
for (const [os, src, name] of [['win', winDir, null], ['mac', app, 'SnowboardAnywhere.app']]) {
  const top = `SnowboardAnywhere-Unity-${version}-${os}`, zip = path.join(OUT, `${top}.zip`);
  const entries = [{ name: `${top}/README.txt`, data: Buffer.from(readme) },
    { name: `${top}/THIRD-PARTY-NOTICES.txt`, data: Buffer.from(notices.text) }];
  walk(src, name ? `${top}/${name}` : top, entries);
  writeZip(zip, entries);
  const bytes = fs.readFileSync(zip);
  sums.push(`${crypto.createHash('sha256').update(bytes).digest('hex')}  ${top}.zip`);
  console.log(`${zip}: ${(bytes.length / 1048576).toFixed(1)} MB, ${entries.length} entries`);
}
fs.writeFileSync(path.join(OUT, 'SHA256SUMS.txt'), sums.join('\n') + '\n');
console.log(`\nA build by hand is for trying the zips. To release (developer guide > Releases), the workflow builds its own:
  gh workflow run release-build.yml -f version=${version}`);

// skips Unity's debug folders (Burst's *_DoNotShip, IL2CPP's *_ButDontShipItWithYourGame)
function walk(dir, prefix, out) {
  for (const d of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, d.name), name = `${prefix}/${d.name}`;
    if (/DoNotShip|DontShip/i.test(d.name)) continue;
    if (d.isDirectory()) { out.push({ name: `${name}/`, dir: true }); walk(full, name, out); }
    else out.push({ name, data: fs.readFileSync(full) });
  }
}

// A plain zip (no zip64, so under 4 GB) whose entries carry Unix modes, so the Mac player's binaries keep their exec
// bit when Finder unpacks it (tar.exe on Windows would drop it). Mach-O files are 0755, the rest 0644.
function writeZip(file, entries) {
  const parts = [], central = [];
  let offset = 0;
  const now = new Date();
  const dosTime = (now.getHours() << 11) | (now.getMinutes() << 5) | (now.getSeconds() >> 1);
  const dosDate = ((now.getFullYear() - 1980) << 9) | ((now.getMonth() + 1) << 5) | now.getDate();
  for (const e of entries) {
    const name = Buffer.from(e.name, 'utf8'), data = e.data ?? Buffer.alloc(0);
    const packed = e.dir ? data : zlib.deflateRawSync(data, { level: 6 });
    const method = e.dir ? 0 : 8, crc = zlib.crc32(data);
    const macho = data.length >= 4 && [0xfeedfacf, 0xbebafeca].includes(data.readUInt32LE(0)) // thin, or fat (CA FE BA BE);
    const mode = e.dir ? 0o40755 : macho ? 0o100755 : 0o100644;
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0); local.writeUInt16LE(20, 4); local.writeUInt16LE(0x0800, 6); local.writeUInt16LE(method, 8);
    local.writeUInt16LE(dosTime, 10); local.writeUInt16LE(dosDate, 12); local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(packed.length, 18); local.writeUInt32LE(data.length, 22); local.writeUInt16LE(name.length, 26);
    const cen = Buffer.alloc(46);
    cen.writeUInt32LE(0x02014b50, 0); cen.writeUInt16LE((3 << 8) | 20, 4); cen.writeUInt16LE(20, 6); cen.writeUInt16LE(0x0800, 8);
    cen.writeUInt16LE(method, 10); cen.writeUInt16LE(dosTime, 12); cen.writeUInt16LE(dosDate, 14); cen.writeUInt32LE(crc, 16);
    cen.writeUInt32LE(packed.length, 20); cen.writeUInt32LE(data.length, 24); cen.writeUInt16LE(name.length, 28);
    cen.writeUInt32LE(((mode << 16) | (e.dir ? 0x10 : 0)) >>> 0, 38); cen.writeUInt32LE(offset, 42);
    parts.push(local, name, packed);
    central.push(cen, name);
    offset += local.length + name.length + packed.length;
    if (offset > 0xffffffff) throw new Error(`${file} passes 4 GB, which needs zip64`);
  }
  const size = central.reduce((n, b) => n + b.length, 0);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(entries.length, 8); end.writeUInt16LE(entries.length, 10);
  end.writeUInt32LE(size, 12); end.writeUInt32LE(offset, 16);
  fs.writeFileSync(file, Buffer.concat([...parts, ...central, end]));
}
