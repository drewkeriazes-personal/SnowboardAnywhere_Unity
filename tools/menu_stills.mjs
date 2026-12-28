// Shoots the game's own menu pictures again: unity/Assets/StreamingAssets/attract/<slug>/unity/<shot>.jpg, what the menu
// shows while a new build first loads. The shot, its weather and hour come from the resort's shots.json, so the picture
// matches the live view it fades into; index.json records what each was shot from.
//   node tools/menu_stills.mjs [slug ...] [--packs <dir>] [--unity <Unity.exe>]
// Every resort in attract/index.json, or the ones named. --packs defaults to the packs the game downloaded, which are what
// players have (SBA_PACKS is pinned to old builds for the tests). Needs the GPU and the project closed in the Editor;
// full logs in unity/Logs/menu_stills-<slug>.log. Look at the pictures before committing them. Exits 1 when one fails.
// A pack's own menu picture is MapPacker's (pipeline/unity_attract.py), which shoots the same way.
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { withUnitySlot } from './unity_lock.mjs';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const ATTRACT = path.join(REPO, 'unity', 'Assets', 'StreamingAssets', 'attract');
const DOWNLOADED = path.join(os.homedir(), 'AppData', 'LocalLow', 'SnowboardAnywhere', 'SnowboardAnywhere', 'packs');

/** a menu shot as a compare spot with one view, the form StillCapture reads */
export const spot = ({ id, x, y, h, pitch, fov, eye, conditions }) =>
  ({ views: [{ id, eye: { x, y, h, pitch, fov, eye }, weather: conditions.clouds }] });

/** StillCapture's flags for a shot's conditions; it always draws the mid-season day with no new snow, so another is refused */
export function conditionArgs({ timeOfDay, month, cloudTime, valleyFog, newSnow, snowDay }) {
  if (newSnow !== 'none' || snowDay !== 'mid') throw new Error(`StillCapture draws newSnow none, snowDay mid, not ${newSnow}, ${snowDay}`);
  return [...(typeof timeOfDay === 'number' ? ['-time', String(timeOfDay)] : []), // "pack": the pack's own sun
    '-month', String(month), '-cloudtime', String(cloudTime), ...(valleyFog ? ['-valleyfog'] : [])];
}

/** index.json's record of a picture: the menu shows it while the shot is still this one */
export const look = ({ x, y, h, pitch, fov, eye, conditions }, code, pack) =>
  ({ code, pack, shot: { x, y, h, pitch, fov, eye, conditions } });

const json = (file) => JSON.parse(fs.readFileSync(file, 'utf8'));

function shoot(slug, unity, packs) {
  const [shot] = json(path.join(ATTRACT, slug, 'shots.json'));
  const build = json(path.join(packs, slug, 'meta.json')).build;
  console.log(`${slug}: ${shot.id} on pack build ${build}`);
  const log = path.join(REPO, 'unity', 'Logs', `menu_stills-${slug}.log`);
  fs.mkdirSync(path.dirname(log), { recursive: true });
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'menu_stills-'));
  try {
    fs.mkdirSync(path.join(tmp, shot.id));
    fs.writeFileSync(path.join(tmp, shot.id, 'spot.json'), JSON.stringify(spot(shot)));
    const r = spawnSync(unity, ['-batchmode', '-projectPath', path.join(REPO, 'unity'), '-executeMethod',
      'SnowboardAnywhere.Game.EditorTools.StillCapture.Run', '-logFile', log, '-spot', `${slug}/${shot.id}`, '-compare', tmp,
      '-out', path.join(tmp, 'out'), '-size', '1920x1080', '-packs', packs, ...conditionArgs(shot.conditions)], { stdio: 'inherit' });
    const jpg = path.join(tmp, 'out', `eye-${shot.id}.jpg`);
    if (r.status !== 0 || !fs.existsSync(jpg)) throw new Error(`no picture (${r.error?.message ?? `Unity exit ${r.status}`}), log ${log}`);
    const to = path.join(ATTRACT, slug, 'unity', `${shot.id}.jpg`);
    fs.copyFileSync(jpg, to);
    const file = path.join(ATTRACT, 'index.json');
    const index = json(file);
    const code = spawnSync('git', ['-C', REPO, 'rev-parse', '--short=16', 'HEAD'], { encoding: 'utf8' }).stdout.trim();
    index[slug].engines.unity = { stills: [shot.id], looks: { [shot.id]: look(shot, code, build) } };
    fs.writeFileSync(file, JSON.stringify(index, null, 2) + '\n');
    console.log(`  ${to}`);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
}

function main(args) {
  const opt = (k) => (args.includes(k) ? args[args.indexOf(k) + 1] : undefined);
  const named = args.filter((a, i) => !a.startsWith('--') && !args[i - 1]?.startsWith('--'));
  const slugs = named.length ? named : Object.keys(json(path.join(ATTRACT, 'index.json')));
  const packs = path.resolve(opt('--packs') ?? DOWNLOADED);
  const version = /m_EditorVersion: (\S+)/.exec(fs.readFileSync(path.join(REPO, 'unity', 'ProjectSettings', 'ProjectVersion.txt'), 'utf8'))[1];
  const unity = opt('--unity') ?? process.env.UNITY_EDITOR ?? `C:\\Program Files\\Unity\\Hub\\Editor\\${version}\\Editor\\Unity.exe`;
  const git = spawnSync('git', ['-C', REPO, 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8' });
  const r = withUnitySlot(path.join(path.dirname(git.stdout.trim()), 'office'), () => {
    let status = 0;
    for (const slug of slugs) {
      try { shoot(slug, unity, packs); } catch (e) { console.error(`${slug}: ${e.message}`); status = 1; }
    }
    return { status };
  }, { onWait: (pids) => console.log(`waiting for a Unity slot, held by pids ${pids.join(', ')}`) });
  if (r.stderr) console.error(r.stderr);
  return r.status;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exit(main(process.argv.slice(2)));
