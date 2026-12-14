// The music bundle: music/ (the stations, playlist.json, CREDITS.md, README.md) zipped as its own release, downloaded
// by the game into <user dir>/music-bundle/<version>/ (MusicBundle.cs), so the players stay small. From the repo root:
//   node tools/release/music.mjs [--version N] [--pin]
// writes release/SnowboardAnywhere-Music-<N>.zip and its .sha256 (release/ is gitignored). The zip is stored, dated
// and ordered the same every time, so the same files give the same sha256. --pin writes the game's manifest
// (unity/Assets/StreamingAssets/music-bundle.json: version, url, sha256, bytes). Without --version it is the pinned
// version, and music/ that no longer matches that pin stops it: a changed bundle needs a new version. It uploads
// nothing; the publish command it prints is for Drew.
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { walk, writeZip } from './zip.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(HERE, '..', '..');
const SRC = path.join(ROOT, 'music'), OUT = path.join(ROOT, 'release');
const PIN = path.join(ROOT, 'unity', 'Assets', 'StreamingAssets', 'music-bundle.json');
const REPO = 'drewkeriazes/releases';
const DATE = new Date(2026, 0, 1); // any fixed time: the zip's bytes must not depend on when it was built
const tag = (v) => `snowboardanywhere/music/${v}`;
const zipName = (v) => `SnowboardAnywhere-Music-${v}.zip`;

const pin = fs.existsSync(PIN) ? JSON.parse(fs.readFileSync(PIN, 'utf8')) : null;
const asked = process.argv.indexOf('--version');
const version = asked < 0 ? pin?.version ?? 1 : Number(process.argv[asked + 1]);
if (!Number.isInteger(version) || version < 1) throw new Error(`the version is '${process.argv[asked + 1]}', not a whole number from 1`);

const entries = [{ name: 'music/', dir: true }];
walk(SRC, 'music', entries);
// a checkout without `git lfs pull` holds pointer files, which would zip as 130-byte "tracks"
for (const e of entries) {
  if (e.name.endsWith('.ogg') && e.data.subarray(0, 4).toString('latin1') !== 'OggS')
    throw new Error(`${e.name} is not Ogg audio (an LFS pointer? run git lfs pull)`);
}
fs.mkdirSync(OUT, { recursive: true });
const name = zipName(version), file = path.join(OUT, name);
writeZip(file, entries, { store: true, date: DATE });
const bytes = fs.readFileSync(file);
const sha256 = crypto.createHash('sha256').update(bytes).digest('hex');
fs.writeFileSync(`${file}.sha256`, `${sha256}  ${name}\n`);
console.log(`${file}: ${(bytes.length / 1048576).toFixed(1)} MB, ${entries.length} entries, sha256 ${sha256}`);

if (pin && pin.version === version && pin.sha256 !== sha256 && !process.argv.includes('--pin'))
  throw new Error(`music/ changed since bundle ${version} was pinned (${pin.sha256}): run with --version ${version + 1} --pin`);
if (process.argv.includes('--pin')) {
  const url = `https://github.com/${REPO}/releases/download/${tag(version)}/${name}`;
  fs.writeFileSync(PIN, JSON.stringify({ version, url, sha256, bytes: bytes.length }, null, 2) + '\n');
  console.log(`pinned ${path.relative(ROOT, PIN)}: version ${version}`);
}
console.log(`\nTo publish (Drew; the game downloads it from there):
  gh release create ${tag(version)} -R ${REPO} --target main --title "SnowboardAnywhere music ${version}" --notes "The music bundle the game downloads, version ${version}." "release/${name}" "release/${name}.sha256"`);
