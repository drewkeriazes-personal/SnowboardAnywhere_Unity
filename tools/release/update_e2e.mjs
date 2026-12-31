// The self-update end to end on Windows, with no release and none of the player's own installs, saves or packs:
//   node tools/release/update_e2e.mjs <old zip> <new zip> <packs dir> [offline|cut|badhash|locked]
// Both zips come from `package.mjs --version X.Y.Z --update-test`. It unzips the old one into a temp folder as Explorer
// does (a folder in a folder of the same name), adds files of a player's own, serves the new one on this PC as GitHub
// would, opens the old game and waits for the menu. With no last word the new version must be the one that is up; with
// one, the old must, whole. It needs a desktop: the game opens in a window. Exit 0 when every check holds.
import { execFileSync, spawn } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import http from 'node:http';
import os from 'node:os';
import path from 'node:path';

const [oldZip, newZip, packs, fault = 'none'] = process.argv.slice(2);
const FAULTS = ['none', 'offline', 'cut', 'badhash', 'locked'];
if (!packs || !FAULTS.includes(fault)) throw new Error('usage: update_e2e.mjs <old zip> <new zip> <packs dir> [offline|cut|badhash|locked]');
const nameOf = (zip) => path.basename(zip, '.zip');
const versionOf = (zip) => /-(\d+\.\d+\.\d+)-win$/.exec(nameOf(zip))[1];
const sleep = (ms) => new Promise((done) => setTimeout(done, ms));
const MENU_WAIT_MS = 300000;

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'sba-update-e2e-'));
const install = path.join(tmp, 'Downloads', nameOf(oldZip), nameOf(oldZip)), exe = path.join(install, 'SnowboardAnywhere.exe');
const log = path.join(tmp, 'player.log');
execFileSync('powershell', ['-NoProfile', '-Command', 'Expand-Archive -LiteralPath $env:FROM -DestinationPath $env:TO'],
  { env: { ...process.env, FROM: path.resolve(oldZip), TO: path.dirname(install) }, stdio: 'inherit' });

const mine = {
  'my-settings.bat': 'start SnowboardAnywhere.exe -mute\r\n',
  'packs/notes.txt': 'a file beside my packs',
  'SnowboardAnywhere_Data/my-notes.txt': 'a file inside the game',
};
for (const [file, text] of Object.entries(mine)) {
  fs.mkdirSync(path.dirname(path.join(install, file)), { recursive: true });
  fs.writeFileSync(path.join(install, file), text);
}

const zipBytes = fs.readFileSync(newZip), zipName = path.basename(newZip);
const sha = fault === 'badhash' ? '0'.repeat(64) : crypto.createHash('sha256').update(zipBytes).digest('hex');
const asked = [];
const server = http.createServer((req, res) => {
  asked.push(req.url);
  const file = req.url.split('/').pop();
  if (req.url === '/latest') res.end(JSON.stringify({ tag_name: versionOf(newZip), assets: [{ name: zipName, size: zipBytes.length }] }));
  else if (file === 'SHA256SUMS.txt') res.end(`${sha}  ${zipName}\n`);
  else if (!req.url.startsWith('/files/')) res.writeHead(302, { Location: `/files/${file}` }).end(); // GitHub redirects a download too
  else if (fault === 'cut') {
    res.writeHead(200, { 'Content-Length': zipBytes.length });
    res.write(zipBytes.subarray(0, zipBytes.length / 2), () => res.destroy());
  } else res.end(zipBytes);
});
await new Promise((done) => server.listen(0, '127.0.0.1', done));
const port = server.address().port;
if (fault === 'offline') await new Promise((done) => server.close(done));

// a program that holds a file in the game's data folder open, as a virus scan would, for the whole run
const holder = fault !== 'locked' ? null : spawn('powershell', ['-NoProfile', '-Command',
  '$f = [IO.File]::Open($env:HELD, "Open", "Read", "Read"); Start-Sleep 600'],
{ env: { ...process.env, HELD: path.join(install, 'SnowboardAnywhere_Data', 'app.info') }, stdio: 'ignore' });
if (holder) await sleep(3000);

const env = { ...process.env, SBA_UPDATE_FEED: String(port), SBA_USER_DIR: path.join(tmp, 'user') };
delete env.SBA_PACKS;
fs.mkdirSync(env.SBA_USER_DIR);
const started = Date.now();
spawn(exe, ['-packs', path.resolve(packs), '-mute', '-logFile', log, '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720'],
  { env, stdio: 'ignore', detached: true }).unref();

const read = (file) => (fs.existsSync(file) ? fs.readFileSync(file, 'utf8') : '');
const moved = fault === 'none' || fault === 'locked'; // these restart the game, which starts the log again
const up = () => read(log).includes('App: menu live') && (!moved || /-(updated|updateFailed)/.test(read(log)));
while (!up() && Date.now() - started < MENU_WAIT_MS) await sleep(500);
const text = read(log), seconds = ((Date.now() - started) / 1000).toFixed(0);
await sleep(8000); // the leftovers go a few seconds after the start
// only the game this run started: the one whose exe is in its temp folder
execFileSync('powershell', ['-NoProfile', '-Command', 'Get-Process SnowboardAnywhere -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $env:EXE } | Stop-Process -Force'],
  { env: { ...process.env, EXE: exe }, stdio: 'inherit' });
holder?.kill();
server.close();
await sleep(2000);

const want = versionOf(fault === 'none' ? newZip : oldZip);
const list = read(path.join(install, 'SnowboardAnywhere_Data', 'update', 'files.txt')).split('\n').filter(Boolean);
const left = path.join(install, '.sba-update');
const checks = {
  'the menu came up': text.includes('App: menu live'),
  [`the game in the folder is ${want}`]: read(path.join(install, 'README.txt')).startsWith(`SnowboardAnywhere ${want} `),
  'every file of that release is there': list.length > 100 && list.every((f) => fs.existsSync(path.join(install, f))),
  "the player's own files are as they were": Object.entries(mine).every(([f, t]) => read(path.join(install, f)) === t),
  'no exception in the log': !text.includes('Exception'),
  'nothing half done is left': !fs.existsSync(path.join(left, 'swap.txt')) && (fault !== 'none' || !fs.existsSync(left)),
  'the update was asked for': fault === 'offline' || asked.includes('/latest'),
};
for (const [what, held] of Object.entries(checks)) console.log(`${held ? 'ok  ' : 'FAIL'} ${what}`);
const ok = Object.values(checks).every(Boolean);
console.log(`${fault}: ${ok ? 'PASS' : 'FAIL'}, menu up after ${seconds} s; asked ${asked.join(' ') || 'nothing'}; ${ok ? 'removed' : 'kept'} ${tmp}`);
if (ok) fs.rmSync(tmp, { recursive: true, force: true });
process.exit(ok ? 0 : 1);
