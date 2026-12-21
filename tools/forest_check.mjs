#!/usr/bin/env node
// The forest check (docs/dev/testing.md > Forest check): Drew's two Vail views from the chase camera at the game's
// 68 degrees, each on Low and High, with no new snow and with powder, shot from two sides on this PC's GPU, as one slider
// page, with the crown cover each side draws held against the lidar's canopy share (fixtures/forest/vail.json).
//   node tools/forest_check.mjs [--a <checkout>] [--b <checkout>] [--a-packs <dir>] [--b-packs <dir>] [--packs <dir>]
//        [--out <dir>] [--size 1280x720] [--unity <Unity.exe>]
// Sides: a (left, before) defaults to the main checkout (the one the worktrees hang off), b (right, after) to this one;
// a side's packs default to --packs, SBA_PACKS, else packs/ beside this checkout. So `main` against a branch is the
// default, and the published pack against a new one is --a-packs <old> --b-packs <new>. Both sides shoot this checkout's
// spot.json files. Each side is one batchmode StillCapture run (that checkout closed in the Editor, and it must have
// -quality and -newsnow, so a checkout from before FEAT-575 shoots nothing) into <out>/<a|b>/, its log beside it; the
// page is <out>/index.html (default out docs/compare/unity/forest-check/, gitignored). Exits 1 when a side's run fails,
// a still or a cover line is missing, or side b's High cover misses a reference point's band.
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { esc, slider, SLIDER_CSS, SLIDER_SCRIPT } from './slider_page.mjs';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
export const PACK = 'vail';
/** Drew's From The Slot and by the Back Bowls sign (BUG-131), chase views in docs/compare/vail/<spot>/spot.json */
export const VIEWS = [
  { spot: 'the-slot-corner', view: 'from-the-slot' },
  { spot: 'back-bowls-sign', view: 'by-the-sign' },
];
/** every condition in page order, as StillCapture names the stills: Low then High, each without new snow then with powder */
export const CONDITIONS = ['low', 'high'].flatMap((q) => ['none', 'powder'].map((s) => `${q}-${s}`));
/** the log lines worth showing while a side shoots */
const SHOWN = /^StillCapture: .*(crown cover|wrote|quality)|Exception|error CS/;
const COVER = /^StillCapture: (\S+) crown cover at (\S+),(\S+) quality (\S+) newsnow (\S+): (.+)$/;

/**
 * The cover lines of a StillCapture log, { '<view>/<quality>-<newsnow>': { x, y, cover: { '<radius>': share } } }, from
 * lines like `StillCapture: by-the-sign crown cover at -726,490.3 quality high newsnow none: 250 m 0.1733, 600 m 0.2451`.
 */
export function parseCover(log) {
  const out = {};
  for (const l of log.split(/\r?\n/)) {
    const m = COVER.exec(l.trim());
    if (!m) continue;
    const cover = {};
    for (const part of m[6].split(',')) {
      const r = /^\s*(\d+) m ([\d.]+)\s*$/.exec(part);
      if (r) cover[r[1]] = Number(r[2]);
    }
    out[`${m[1]}/${m[4]}-${m[5]}`] = { x: Number(m[2]), y: Number(m[3]), cover };
  }
  return out;
}

/**
 * One line per High cover (either snow) at a reference point (within 1 m) outside the point's band, or missing, and one
 * per point no High cover lands on (a view moved in spot.json), so the band is never skipped unchecked.
 */
export function coverFailures(reference, covers) {
  const fails = [];
  for (const p of reference.points) {
    const highs = Object.entries(covers).filter(([key, c]) => /\/high-/.test(key) && Math.hypot(c.x - p.x, c.y - p.y) <= 1);
    if (!highs.length) fails.push(`${p.name}: no High cover within 1 m of (${p.x}, ${p.y})`);
    for (const [key, c] of highs) {
      for (const [r, [lo, hi]] of Object.entries(p.band)) {
        const drawn = c.cover[r];
        if (drawn === undefined) fails.push(`${key}: no cover within ${r} m`);
        else if (drawn < lo || drawn > hi) fails.push(`${key}: ${drawn} within ${r} m, outside ${lo} to ${hi} (lidar ${p.lidar[r]})`);
      }
    }
  }
  return fails;
}

/** The page: per view and condition the slider of side a over side b, each side's crown cover under it. */
export function page(sides, reference, fails) {
  const rows = [];
  for (const { view } of VIEWS) {
    rows.push(`<h2>${esc(view)}</h2>`);
    for (const c of CONDITIONS) {
      const file = `eye-${view}-${c}.jpg`;
      const missing = sides.filter((s) => !fs.existsSync(path.join(s.dir, file)));
      const cover = sides.map((s) => {
        const v = s.covers[`${view}/${c}`];
        return `${s.name}: ${v ? Object.entries(v.cover).map(([r, x]) => `${x} within ${r} m`).join(', ') : 'no cover line'}`;
      }).join('; ');
      rows.push(`<h3>${esc(c.replace('-', ', new snow '))}</h3>`
        + (missing.length ? `<p class="fail">No still from ${missing.map((s) => esc(s.name)).join(' and ')}</p>`
          : slider(`a/${file}`, `b/${file}`, `a ${sides[0].label}`, `b ${sides[1].label}`))
        + `<p>Crown cover ${esc(cover)}</p>`);
    }
  }
  const refs = reference.points.map((p) => `${p.name} (${p.x}, ${p.y}): `
    + Object.entries(p.band).map(([r, [lo, hi]]) => `${lo} to ${hi} within ${r} m (lidar ${p.lidar[r]})`).join(', '));
  return `<!DOCTYPE html><html><head><meta charset="utf-8"><title>Forest check</title><style>
body{font:15px system-ui,sans-serif;margin:24px auto;max-width:1300px;background:#111;color:#ddd}.fail{color:#f88}.ok{color:#8d8}
${SLIDER_CSS}
</style></head><body>
<h1>Forest check</h1>
<p>a (left): ${esc(sides[0].label)}<br>b (right): ${esc(sides[1].label)}</p>
<p>The crown cover b must draw on High: ${esc(refs.join('; '))}</p>
${fails.length ? `<ul class="fail">${fails.map((f) => `<li>${esc(f)}</li>`).join('')}</ul>` : '<p class="ok">Every check passed.</p>'}
${rows.join('\n')}
<script>
${SLIDER_SCRIPT}
</script></body></html>
`;
}

const git = (dir, ...a) => spawnSync('git', ['-C', dir, ...a], { encoding: 'utf8' }).stdout.trim();

function unityExe(opt) {
  if (opt('--unity')) return opt('--unity');
  const ver = /m_EditorVersion: (\S+)/.exec(fs.readFileSync(path.join(REPO, 'unity', 'ProjectSettings', 'ProjectVersion.txt'), 'utf8'))[1];
  return process.platform === 'darwin' ? `/Applications/Unity/Hub/Editor/${ver}/Unity.app/Contents/MacOS/Unity`
    : `C:\\Program Files\\Unity\\Hub\\Editor\\${ver}\\Editor\\Unity.exe`;
}

/** one side's StillCapture run: every view in every condition into side.dir; the log is written beside it */
async function shoot(side, exe, size) {
  fs.rmSync(side.dir, { recursive: true, force: true });
  fs.mkdirSync(side.dir, { recursive: true });
  const cmd = ['-batchmode', '-projectPath', path.join(side.checkout, 'unity'), '-executeMethod',
    'SnowboardAnywhere.Game.EditorTools.StillCapture.Run', '-logFile', '-',
    '-spot', VIEWS.map((v) => `${PACK}/${v.spot}/${v.view}`).join(','), '-compare', path.join(REPO, 'docs', 'compare', PACK),
    '-quality', 'low,high', '-newsnow', 'none,powder', '-size', size, '-packs', side.packs, '-out', side.dir];
  const t = Date.now();
  let log = '';
  const p = spawn(exe, cmd, { stdio: ['ignore', 'pipe', 'pipe'] });
  const read = (d) => {
    log += d;
    for (const l of String(d).split('\n')) {
      if (SHOWN.test(l)) console.log(`  ${side.name}: ${l.trim().slice(0, 200)}`);
    }
  };
  p.stdout.on('data', read);
  p.stderr.on('data', read);
  const code = await new Promise((r) => p.on('close', r));
  fs.writeFileSync(path.join(side.dir, 'unity.log'), log);
  console.log(`${side.name}: exit ${code} after ${((Date.now() - t) / 1000).toFixed(0)} s; log ${path.join(side.dir, 'unity.log')}`);
  return { code, covers: parseCover(log) };
}

async function main() {
  const args = process.argv.slice(2);
  const opt = (k) => (args.includes(k) ? args[args.indexOf(k) + 1] : undefined);
  const main = path.resolve(path.dirname(git(REPO, 'rev-parse', '--path-format=absolute', '--git-common-dir')));
  const packs = path.resolve(opt('--packs') ?? process.env.SBA_PACKS ?? path.join(REPO, '..', 'packs'));
  const out = path.resolve(opt('--out') ?? path.join(REPO, 'docs', 'compare', 'unity', 'forest-check'));
  const sides = ['a', 'b'].map((name) => {
    const checkout = path.resolve(opt(`--${name}`) ?? (name === 'a' ? main : REPO));
    const sidePacks = path.resolve(opt(`--${name}-packs`) ?? packs);
    const meta = path.join(sidePacks, PACK, 'meta.json');
    const build = fs.existsSync(meta) ? JSON.parse(fs.readFileSync(meta, 'utf8')).build : 'no pack';
    return { name, checkout, packs: sidePacks, dir: path.join(out, name),
      label: `${git(checkout, 'log', '-1', '--format=%h %s').slice(0, 70)} (${path.basename(checkout)}), ${PACK} ${build}` };
  });
  if (sides[0].checkout === sides[1].checkout && sides[0].packs === sides[1].packs) {
    console.log(`a and b are the same checkout and packs (${sides[0].checkout}): give --a, --b, or the packs to compare`);
    process.exit(2);
  }
  const reference = JSON.parse(fs.readFileSync(path.join(REPO, 'fixtures', 'forest', `${PACK}.json`), 'utf8'));
  const exe = unityExe(opt);
  const fails = [];
  for (const s of sides) {
    console.log(`${s.name}: ${s.label}, packs ${s.packs}`);
    const r = await shoot(s, exe, opt('--size') ?? '1280x720');
    s.covers = r.covers;
    if (r.code !== 0) fails.push(`${s.name}: StillCapture exited ${r.code} (${path.join(s.dir, 'unity.log')})`);
    for (const { view } of VIEWS) {
      for (const c of CONDITIONS) {
        if (!fs.existsSync(path.join(s.dir, `eye-${view}-${c}.jpg`))) fails.push(`${s.name}: no still ${view} ${c}`);
        if (!s.covers[`${view}/${c}`]) fails.push(`${s.name}: no crown cover line for ${view} ${c}`);
      }
    }
  }
  fails.push(...coverFailures(reference, sides[1].covers).map((f) => `b: ${f}`));
  fs.writeFileSync(path.join(out, 'index.html'), page(sides, reference, fails));
  for (const f of fails) console.log(`FAIL ${f}`);
  console.log(`${fails.length ? 'FAIL' : 'PASS'}: ${path.join(out, 'index.html')}`);
  process.exit(fails.length ? 1 : 0);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) await main();
