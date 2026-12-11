// FEAT-465 (U-91): shoot every compare spot of a resort in Unity, in one batchmode Editor run (replaces TS
// shoot_spots.mjs for the Unity column), and optionally the TS column and the side stacks.
//   node tools/unity_spots.mjs <pack> [spot ...] [--size 1280x720] [--compare <dir>] [--packs <dir>]
//        [--ts <dir> | --ts-shoot [--ts-repo <dir>] [--ts-build]] [--no-unity] [--unity <Unity.exe>]
// Spots: every <spot>/spot.json under --compare, else MapPacker's resorts/<pack>/compare/ (M-6; SBA_MAPPACKER is the
// MapPacker checkout), else docs/compare/<pack>/. Unity writes docs/compare/unity/<pack>/<spot>/eye-<view>.jpg (and the
// gitignored .png) through StillCapture (-spot takes the whole list, so the Editor starts once); the full Editor log
// is unity/Logs/unity_spots-<pack>.log. Needs the GPU and the project closed in the Editor.
//   --ts <dir>     a TS shoot_spots.mjs output folder (<spot>/eye-<view>.jpg): build side-<view>.jpg (TS above, Unity
//                  below) and diff.json with tools/side_stacks.py (Pillow)
//   --ts-shoot     run the TS game's shoot_spots.mjs --gpu for the same spots and size (--ts-repo or SBA_TS_REPO, the TS
//                  checkout; --ts-build runs npx vite build first, into SHOT_DIST when it is set so the checkout's dist/
//                  is left alone), SHOT_PACKS at the same packs, with this run's
//                  spot.json files; copy its stills in as ts-eye-<view>.jpg / .png, put back every file it overwrote in
//                  the TS checkout, then build the side stacks
//   --no-unity     skip the Unity shoot (re-stack, or the TS column only)
// pack.json beside the stills names the pack build each side shot, per spot (a side shot in this run is replaced, the
// other stays), so a pack refresh is not read as a difference between the games; side_stacks.py copies it into diff.json.
// Exits 1 when Unity, TS or the stacks fail.
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const args = process.argv.slice(2);
const valued = ['--size', '--compare', '--packs', '--ts', '--ts-repo', '--unity'];
const opt = (k) => (args.includes(k) ? args[args.indexOf(k) + 1] : undefined);
const positional = args.filter((a, i) => !a.startsWith('--') && !valued.includes(args[i - 1]));
const pack = positional[0];
if (!pack) { console.log('usage: node tools/unity_spots.mjs <pack> [spot ...] [--size WxH] [--ts <dir> | --ts-shoot] (see the header)'); process.exit(2); }
const size = opt('--size') ?? '1280x720';
const packs = path.resolve(opt('--packs') ?? process.env.SBA_PACKS ?? path.join(REPO, '..', 'packs'));
const mapPacker = process.env.SBA_MAPPACKER && path.join(process.env.SBA_MAPPACKER, 'resorts', pack, 'compare');
const compare = path.resolve(opt('--compare') ?? (mapPacker && fs.existsSync(mapPacker) ? mapPacker : path.join(REPO, 'docs', 'compare', pack)));
const outDir = path.join(REPO, 'docs', 'compare', 'unity', pack);
const spots = fs.existsSync(compare) ? fs.readdirSync(compare).filter((s) => fs.existsSync(path.join(compare, s, 'spot.json'))
  && (positional.length < 2 || positional.slice(1).includes(s))) : [];
if (spots.length === 0) { console.log(`no spots under ${compare}`); process.exit(1); }
const views = spots.reduce((n, s) => n + JSON.parse(fs.readFileSync(path.join(compare, s, 'spot.json'), 'utf8')).views.length, 0);
console.log(`${pack}: ${spots.length} spots, ${views} views from ${compare}, ${size}, packs ${packs}`);
const t0 = Date.now();
const secs = (t) => ((Date.now() - t) / 1000).toFixed(1);
let failed = false;

function unityExe() {
  if (opt('--unity')) return opt('--unity');
  const ver = /m_EditorVersion: (\S+)/.exec(fs.readFileSync(path.join(REPO, 'unity', 'ProjectSettings', 'ProjectVersion.txt'), 'utf8'))[1];
  return process.platform === 'darwin' ? `/Applications/Unity/Hub/Editor/${ver}/Unity.app/Contents/MacOS/Unity`
    : `C:\\Program Files\\Unity\\Hub\\Editor\\${ver}\\Editor\\Unity.exe`;
}

// the Unity column: one Editor, every spot; StillCapture lines and per-spot times on the console, the rest in the log
async function shootUnity() {
  const log = path.join(REPO, 'unity', 'Logs', `unity_spots-${pack}.log`);
  fs.mkdirSync(path.dirname(log), { recursive: true });
  const out = fs.createWriteStream(log);
  const cmd = ['-batchmode', '-projectPath', path.join(REPO, 'unity'), '-executeMethod', 'SnowboardAnywhere.Game.EditorTools.StillCapture.Run',
    '-logFile', '-', '-spot', spots.map((s) => `${pack}/${s}`).join(','), '-compare', compare, '-size', size, '-packs', packs];
  const t = Date.now();
  let spotT = 0, n = 0, buf = '';
  const p = spawn(unityExe(), cmd, { stdio: ['ignore', 'pipe', 'pipe'] });
  const read = (d) => {
    out.write(d);
    buf += d;
    const lines = buf.split('\n');
    buf = lines.pop();
    for (const l of lines) {
      if (!/^StillCapture:|Exception|error CS/.test(l)) continue;
      if (l.startsWith('StillCapture: pack ')) {
        if (n) console.log(`  ${spots[n - 1]}: ${secs(spotT)} s`);
        spotT = Date.now(); n++;
        if (n === 1) console.log(`  Editor up in ${secs(t)} s`);
      }
      console.log('  ' + l.trim().slice(0, 240));
    }
  };
  p.stdout.on('data', read);
  p.stderr.on('data', read);
  const code = await new Promise((r) => p.on('close', r));
  out.end();
  if (n) console.log(`  ${spots[n - 1]}: ${secs(spotT)} s`);
  console.log(`unity: exit ${code} after ${secs(t)} s (${n} of ${spots.length} spots started); log ${log}`);
  return code === 0;
}

// the TS column: shoot_spots.mjs in the TS checkout with this run's spot.json files, then put its files back
function shootTs() {
  const ts = path.resolve(opt('--ts-repo') ?? process.env.SBA_TS_REPO ?? '');
  const game = path.join(ts, 'game');
  if (!fs.existsSync(path.join(game, 'tools', 'shoot_spots.mjs'))) { console.log(`ts: no game/tools/shoot_spots.mjs in ${ts} (--ts-repo or SBA_TS_REPO)`); return false; }
  const git = (...a) => spawnSync('git', ['-C', ts, ...a], { encoding: 'utf8' }).stdout.trim();
  const statusBefore = git('status', '--porcelain');
  const t = Date.now();
  const distDir = process.env.SHOT_DIST ? path.resolve(process.env.SHOT_DIST) : path.join(game, 'dist');
  if (args.includes('--ts-build')) {
    const out = process.env.SHOT_DIST ? ['--outDir', distDir, '--emptyOutDir'] : [];
    const b = spawnSync('npx', ['vite', 'build', ...out], { cwd: game, stdio: 'inherit', shell: process.platform === 'win32' });
    if (b.status) { console.log('ts: npx vite build failed'); return false; }
  }
  const tsCompare = path.join(ts, 'docs', 'compare', pack);
  const backup = fs.mkdtempSync(path.join(os.tmpdir(), 'unity_spots-'));
  const had = {};
  for (const s of spots) {
    const d = path.join(tsCompare, s);
    had[s] = fs.existsSync(d) ? fs.readdirSync(d).filter((f) => fs.statSync(path.join(d, f)).isFile()) : null;
    if (had[s]) { fs.mkdirSync(path.join(backup, s)); for (const f of had[s]) fs.copyFileSync(path.join(d, f), path.join(backup, s, f)); }
    fs.mkdirSync(d, { recursive: true });
    fs.copyFileSync(path.join(compare, s, 'spot.json'), path.join(d, 'spot.json'));
  }
  let ok = false;
  try {
    const dist = path.join(distDir, 'index.html');
    console.log(`ts: ${ts} at ${git('log', '-1', '--format=%h %cd', '--date=iso')}, dist built ${fs.existsSync(dist) ? fs.statSync(dist).mtime.toISOString() : 'never (--ts-build)'}`);
    const r = spawnSync('node', [path.join('tools', 'shoot_spots.mjs'), pack, ...spots, '--gpu', '--size', size],
      { cwd: game, stdio: 'inherit', env: { ...process.env, SHOT_PACKS: packs } });
    ok = r.status === 0;
    for (const s of spots) {
      const d = path.join(tsCompare, s);
      fs.mkdirSync(path.join(outDir, s), { recursive: true });
      for (const f of fs.readdirSync(d).filter((f) => /^eye-.*\.(jpg|png)$/.test(f) && fs.statSync(path.join(d, f)).mtimeMs >= t)) fs.copyFileSync(path.join(d, f), path.join(outDir, s, 'ts-' + f));
    }
  } finally {
    for (const s of spots) {
      const d = path.join(tsCompare, s);
      if (!had[s]) { fs.rmSync(d, { recursive: true, force: true }); continue; }
      for (const f of fs.readdirSync(d)) if (!had[s].includes(f)) fs.rmSync(path.join(d, f), { recursive: true, force: true });
      for (const f of had[s]) fs.copyFileSync(path.join(backup, s, f), path.join(d, f));
    }
    fs.rmSync(backup, { recursive: true, force: true });
  }
  const statusAfter = git('status', '--porcelain');
  console.log(`ts: shoot_spots.mjs ${ok ? 'ok' : 'failed'} after ${secs(t)} s; TS checkout ${statusAfter === statusBefore ? 'left as it was' : 'CHANGED:\n' + statusAfter}`);
  return ok && statusAfter === statusBefore;
}

function recordPack(side) {
  const file = path.join(outDir, 'pack.json');
  const shot = fs.existsSync(file) ? JSON.parse(fs.readFileSync(file, 'utf8')) : {};
  const build = JSON.parse(fs.readFileSync(path.join(packs, pack, 'meta.json'), 'utf8')).build;
  for (const s of spots) shot[s] = { ...shot[s], [side]: build };
  fs.writeFileSync(file, JSON.stringify(shot, null, 1) + '\n');
}

function stack(tsDir) {
  const py = process.env.PYTHON ?? (process.platform === 'win32' ? 'python' : 'python3');
  const r = spawnSync(py, [path.join(REPO, 'tools', 'side_stacks.py'), outDir, tsDir], { stdio: 'inherit' });
  return r.status === 0;
}

if (!args.includes('--no-unity')) { if (await shootUnity()) recordPack('unity'); else failed = true; }
if (args.includes('--ts-shoot')) { if (shootTs()) recordPack('ts'); else failed = true; }
const tsDir = opt('--ts') ?? (args.includes('--ts-shoot') ? outDir : undefined);
if (tsDir && !stack(path.resolve(tsDir))) failed = true;
console.log(`done in ${secs(t0)} s${failed ? ', with failures' : ''}; stills in ${outDir}`);
process.exit(failed ? 1 : 0);
