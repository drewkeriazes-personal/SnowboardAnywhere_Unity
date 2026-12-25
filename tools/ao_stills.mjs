#!/usr/bin/env node
// The ambient occlusion modes (-ao) side by side, for picking one: the views below through StillCapture, the rider close
// up through RiderStills, each in every mode, on one page of sliders with TS beside them. On the GPU, the Editor closed on
// this checkout; an Editor run per mode and tool.
//   node tools/ao_stills.mjs [--out <dir>] [--packs <dir>] [--size 1280x720] [--unity <Unity.exe>] [--page]
// SBA_TS_REPO (the TS checkout, built) shoots TS's chase views; TS's eye views and rider are the ones kept in
// docs/compare/unity. --page only writes the page again. Output: docs/compare/unity/ao/ (gitignored), index.html.
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { esc, slider, SLIDER_CSS, SLIDER_SCRIPT } from './slider_page.mjs';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const PACK = 'vail';
export const MODES = [
  { id: 'normals', label: 'as now' },
  { id: 'off', label: 'off' },
  { id: 'depth', label: 'from depth' },
];
/** the forest check's two chase views, with the rider in them, then a dense stand and a lodge's deck by eye */
export const VIEWS = [
  { spot: 'the-slot-corner', view: 'from-the-slot' },
  { spot: 'back-bowls-sign', view: 'by-the-sign' },
  { spot: 'mid-vail-wildwood', view: 'east' },
  { spot: 'eagles-nest-deck', view: 'northeast' },
];
export const RIDER = ['stand', 'carve-toe', 'tuck'].map((s) => `${s}-heel`);

/** The page: each picture as now against each other mode on a slider, then TS. has(file) is whether it was shot. */
export function page(has) {
  const rows = [];
  const add = (title, file, ts) => {
    rows.push(`<h2>${esc(title)}</h2>`);
    for (const m of MODES.slice(1)) {
      const pair = [`${MODES[0].id}/${file}`, `${m.id}/${file}`], missing = pair.filter((f) => !has(f));
      rows.push(`<h3>${esc(MODES[0].label)} against ${esc(m.label)}</h3>` + (missing.length
        ? `<p class="fail">Not shot: ${missing.map(esc).join(', ')}</p>` : slider(...pair, MODES[0].label, m.label)));
    }
    rows.push('<h3>TS</h3>' + (has(ts)
      ? `<img class="solo" src="${esc(ts)}" alt="TS">` : `<p class="fail">No TS still: ${esc(ts)}</p>`));
  };
  for (const { spot, view } of VIEWS) add(`${spot}, ${view}`, `eye-${view}.jpg`, `ts/${view}.jpg`);
  for (const r of RIDER) add(`the rider: ${r}`, `rider/unity-${r}.jpg`, `ts/${r}.jpg`);
  return `<!DOCTYPE html><html><head><meta charset="utf-8"><title>Ambient occlusion</title><style>
body{font:15px system-ui,sans-serif;margin:24px auto;max-width:1300px;background:#111;color:#ddd}.fail{color:#f88}
${SLIDER_CSS}
</style></head><body>
<h1>Ambient occlusion: as now, off, from depth</h1>
<p>As now darkens only the rider, the crowd and the props. From depth darkens the whole picture, the snow and the trees too.</p>
${rows.join('\n')}
<script>
${SLIDER_SCRIPT}
</script></body></html>
`;
}

/** TS's chase stills into out/ts, and the committed ones of the eye views and the rider */
function shootTs(out, packs) {
  const dir = path.join(out, 'ts'), kept = path.join(REPO, 'docs', 'compare', 'unity');
  fs.mkdirSync(dir, { recursive: true });
  const copy = (from, to) => { if (fs.existsSync(from)) fs.copyFileSync(from, path.join(dir, to)); };
  for (const r of RIDER) copy(path.join(kept, 'rider', `ts-${r}.jpg`), `${r}.jpg`);
  let ok = true;
  for (const { spot, view } of VIEWS) {
    const spec = JSON.parse(fs.readFileSync(path.join(REPO, 'docs', 'compare', PACK, spot, 'spot.json'), 'utf8'));
    const c = spec.views.find((v) => v.id === view).chase;
    if (!c) { copy(path.join(kept, PACK, spot, `ts-eye-${view}.jpg`), `${view}.jpg`); continue; }
    if (!process.env.SBA_TS_REPO) { console.log(`ts: no ${view}, SBA_TS_REPO is not set`); continue; }
    const shot = path.join(dir, view);
    const r = spawnSync('node', [path.join('tools', 'compare.mjs'), '--a', 'here', '--b', 'here', '--pack', PACK,
      '--chase', [c.x, c.y, c.h, c.speed].join(), '--out', shot],
    { cwd: path.join(process.env.SBA_TS_REPO, 'game'), stdio: 'inherit', env: { ...process.env, SHOT_PACKS: packs } });
    copy(path.join(shot, 'b.jpg'), `${view}.jpg`);
    ok = ok && r.status === 0;
  }
  return ok;
}

function main() {
  const args = process.argv.slice(2), opt = (k) => (args.includes(k) ? args[args.indexOf(k) + 1] : undefined);
  const out = path.resolve(opt('--out') ?? path.join(REPO, 'docs', 'compare', 'unity', 'ao'));
  const packs = path.resolve(opt('--packs') ?? process.env.SBA_PACKS ?? path.join(REPO, '..', 'packs'));
  let ok = true;
  if (!args.includes('--page')) {
    const ver = /m_EditorVersion: (\S+)/.exec(fs.readFileSync(path.join(REPO, 'unity', 'ProjectSettings', 'ProjectVersion.txt'), 'utf8'))[1];
    const exe = opt('--unity') ?? `C:\\Program Files\\Unity\\Hub\\Editor\\${ver}\\Editor\\Unity.exe`;
    const unity = (method, dir, ...rest) => {
      fs.rmSync(dir, { recursive: true, force: true });
      fs.mkdirSync(dir, { recursive: true });
      const log = path.join(dir, 'unity.log');
      const r = spawnSync(exe, ['-batchmode', '-projectPath', path.join(REPO, 'unity'), '-executeMethod', method,
        '-logFile', log, '-out', dir, ...rest], { stdio: 'inherit' });
      console.log(`${method} ${rest.slice(-2).join(' ')}: exit ${r.status}; log ${log}`);
      ok = ok && r.status === 0;
    };
    for (const { id } of MODES) {
      unity('SnowboardAnywhere.Game.EditorTools.StillCapture.Run', path.join(out, id), '-withrider', '-packs', packs,
        '-spot', VIEWS.map((v) => `${PACK}/${v.spot}/${v.view}`).join(), '-size', opt('--size') ?? '1280x720', '-ao', id);
      unity('SnowboardAnywhere.Game.RiderBody.EditorTools.RiderStills.Run', path.join(out, id, 'rider'),
        '-only', RIDER.map((r) => r.replace(/-heel$/, '')).join(), '-ao', id);
    }
    ok = shootTs(out, packs) && ok;
  }
  fs.writeFileSync(path.join(out, 'index.html'), page((f) => fs.existsSync(path.join(out, f))));
  console.log(`${ok ? 'done' : 'FAILED'}: ${path.join(out, 'index.html')}`);
  process.exit(ok ? 0 : 1);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
