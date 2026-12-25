#!/usr/bin/env node
// Frame cost of the built player against the budgets in tools/perf_budgets.json (docs/dev/testing.md > Perf budgets).
//   node tools/perf_budgets.mjs <pack> [spot ...] [--budget desktop] [--preset low|medium|high] [--size 1920x1080]
//        [--hold 10] [--ride 10] [--vsync] [--compare <dir>] [--packs <dir>] [--exe <player>] [--out <json>]
//        [--against <old perf.json>] [--ablate] [--terms] [--marks] [--no-pc-load]
//        [--ao normals|off|depth] [--weather <cover>] [--timeout 60]
//   node tools/perf_budgets.mjs <pack> --load [--warm 2] [--ride 10] [--size ...] [--packs <dir>] [--exe <player>]
//   node tools/perf_budgets.mjs --check <perf.json> [--budget desktop] [--against <old perf.json>]
// Runs the player with -perf (unity/Assets/Game/App/Perf/PerfRun.cs) over the resort's compare spots, found as
// tools/unity_spots.mjs finds them, at noon under a clear sky (or --weather). The report lands in docs/compare/unity/<pack>/perf.json
// beside the stills. Prints a line per view and ride window, then every budget broken; a budgeted metric that was not
// measured is a break. --against also breaks on a time more than 20% over the old report's. --ablate also times each
// view with each scene group hidden in turn and without the shadow pass, and prints what each saves (TS playperf.mjs
// --ablate). --terms also times each view with each term of the terrain shader off in turn, each between two windows of
// the shipped shader, and prints what each costs (TS playperf.mjs --variants terrain-terms.json). --marks times each part
// of the main thread's frame in every window and prints the slow frames with what ran in them. Every run also says how
// busy the PC was (tools/pc_load.mjs), unless --no-pc-load. --check reads a saved
// report and runs no player. Every report also prints its launch's load (steps, sim ready, menu live: TS loadperf.mjs)
// and under each row the tiles that landed in it (TS tileperf.mjs). --load launches
// the player 1 + --warm times with no views, each a -perf run in a fresh user folder, prints each load and the repeat
// launches' median, writes every report to docs/compare/unity/<pack>/load.json and checks no budget. Exit 1 on a
// break or a failed run, 2 on a usage error. Needs the GPU and a built player.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { addPcLoad, pcLine, startPcSampler } from './pc_load.mjs';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
/** a time may rise this much over the --against report before it is a break */
const MAX_RISE = 0.2;
/** the time --against compares, per kind of row: a view's own GPU cost, a ride window's frame */
const COMPARED = { views: 'gpuMs.p15', ride: 'frameMs.median' };
/** an ablated group is printed when it saves a draw call or more than this many ms (playperf.mjs's filter) */
const ABLATE_MIN_MS = 0.3;
/** the window of the terrain shader as shipped, between the terms' windows (PerfReport.cs AblationWindow.Shipped) */
const SHIPPED = '(shipped)';

/** A row's metric by dotted path, or undefined when it was not measured: a count of -1, or a time with no samples. */
export function metric(row, key) {
  const parts = key.split('.');
  let v = row;
  for (const p of parts) {
    if (v == null || typeof v !== 'object') return undefined;
    if (parts.length > 1 && v.n === 0) return undefined;
    v = v[p];
  }
  return typeof v === 'number' && v >= 0 ? v : undefined;
}

const rowId = (row) => `${row.spot}/${row.view}`;

/** Every budget of a profile the report breaks, as lines naming the row and the metric. */
export function check(report, profile) {
  const breaks = [];
  if (profile.preset && report.preset !== profile.preset) breaks.push(`preset is ${report.preset}: this budget is for ${profile.preset}`);
  for (const kind of ['views', 'ride']) {
    for (const row of report[kind] ?? []) {
      if (!row.settled) breaks.push(`${rowId(row)}: still streaming after the wait, so the row is not its cost`);
      if (!(row.drawCalls > 0)) breaks.push(`${rowId(row)}: nothing was drawn (no draw calls counted), so this is not the player on the GPU`);
      for (const [key, max] of Object.entries(profile[kind] ?? {})) {
        const v = metric(row, key);
        if (v === undefined) {
          if (!(profile.optional ?? []).includes(key)) breaks.push(`${rowId(row)}: ${key} was not measured (budget ${max})`);
        } else if (v > max) breaks.push(`${rowId(row)}: ${key} ${round(v)} is over ${max}`);
      }
    }
  }
  return breaks;
}

/** Each row's compared time beside the old report's: `lines` to print, `breaks` for a rise over MAX_RISE. */
export function against(report, old) {
  const lines = [], breaks = [];
  for (const kind of ['views', 'ride']) {
    const key = COMPARED[kind];
    for (const row of report[kind] ?? []) {
      const was = (old[kind] ?? []).find((r) => rowId(r) === rowId(row));
      const a = was && metric(was, key), b = metric(row, key);
      if (a === undefined || b === undefined || a === 0) { lines.push(`${rowId(row)}: ${key} not in both reports`); continue; }
      const rise = (b - a) / a;
      lines.push(`${rowId(row)}: ${key} ${round(a)} -> ${round(b)} ms (${rise >= 0 ? '+' : ''}${(rise * 100).toFixed(1)}%)`);
      if (rise > MAX_RISE) breaks.push(`${rowId(row)}: ${key} rose ${(rise * 100).toFixed(1)}% (${round(a)} -> ${round(b)} ms), over ${MAX_RISE * 100}%`);
    }
  }
  return { lines, breaks };
}

const round = (v) => +v.toFixed(2);
const shown = (row, key, digits = 2) => { const v = metric(row, key); return v === undefined ? 'n/a' : v.toFixed(digits); };

/**
 * What switching each terrain term off saved at a view: the term's window against the mean of the shipped windows just
 * before and after it (playperf.mjs --variants; one neighbour when the other is missing), GPU and frame median ms, and
 * the GPU drift between those two shipped windows, the noise beside the saving. In run order. null for a view without.
 */
export function termCosts(row) {
  const windows = row.terms ?? [];
  if (!windows.length) return null;
  const shipped = (w) => w?.group === SHIPPED;
  const base = (before, after, key) => {
    const v = [before, after].filter(shipped).map((w) => metric(w, key)).filter((x) => x !== undefined);
    return v.length ? v.reduce((a, b) => a + b, 0) / v.length : undefined;
  };
  const rows = [];
  windows.forEach((w, i) => {
    if (shipped(w)) return;
    const [before, after] = [windows[i - 1], windows[i + 1]];
    const saved = (key) => {
      const b = base(before, after, key), t = metric(w, key);
      return b === undefined || t === undefined ? undefined : b - t;
    };
    const ends = [before, after].filter(shipped).map((s) => metric(s, 'gpuMs.median'));
    rows.push({ term: w.group, gpuMs: saved('gpuMs.median'), frameMs: saved('frameMs.median'), offGpuMs: metric(w, 'gpuMs.median'),
      shippedGpuMs: base(before, after, 'gpuMs.median'),
      driftMs: ends.length === 2 && !ends.includes(undefined) ? Math.abs(ends[0] - ends[1]) : undefined });
  });
  return rows;
}

/** A view's term costs as lines, as playperf.mjs printed --variants, with a WARN when "all detail off" saves under the noise. */
export function termLines(row) {
  const rows = termCosts(row);
  if (!rows) return [];
  const num = (v) => (v === undefined ? 'n/a' : v.toFixed(2));
  const lines = ['  terrain shader terms (3 s each, against the shipped shader just before and after; GPU and frame median ms):',
    ...rows.map((r) => `    GPU ${num(r.gpuMs).padStart(6)} ms saved (${num(r.offGpuMs)} against ${num(r.shippedGpuMs)}, drift`
      + ` ${num(r.driftMs)})  frame ${num(r.frameMs).padStart(6)} ms  ${r.term}`)];
  const all = rows[0];
  if (all && all.gpuMs !== undefined && all.driftMs !== undefined && all.gpuMs <= all.driftMs) {
    lines.push(`  WARN "${all.term}" saves ${num(all.gpuMs)} ms, no more than the drift (${num(all.driftMs)}): the term variants`
      + ' may be missing from this build, or the GPU is not the limit at this view');
  }
  return lines;
}

/** One row as a line: the times, then the counts. */
export function line(row) {
  const passes = (row.passes ?? []).map((p) => `${p.name} ${p.gpuMs.toFixed(2)}`).join(', ');
  return `${rowId(row).padEnd(34)} GPU ${shown(row, 'gpuMs.median')} ms (p15 ${shown(row, 'gpuMs.p15')}), frame ${shown(row, 'frameMs.median')}`
    + ` (p95 ${shown(row, 'frameMs.p95')}, p99 ${shown(row, 'frameMs.p99')}, max ${shown(row, 'frameMs.max')}, over 33 ms ${row.frameMs?.over33 ?? 'n/a'}),`
    + ` CPU main ${shown(row, 'cpuMainMs.median')} (max ${shown(row, 'cpuMainMs.max')}); ${shown(row, 'drawCalls', 0)} draw calls,`
    + ` ${shown(row, 'triangles', 0)} triangles, ${row.chunks} chunks, ${row.treesLive} trees, heap ${shown(row, 'gcUsedMB', 0)} MB,`
    + ` used ${shown(row, 'totalUsedMB', 0)} MB${gcLine(row)}${passes ? `; passes (GPU ms): ${passes}` : ''}`;
}

/** The collections in the window and the slowest frame one finished in; nothing for a report from before they were counted. */
function gcLine(row) {
  if (!(row.gcCollections >= 0)) return '';
  if (row.gcCollections === 0) return ', no GC';
  return `, GC ${row.gcCollections} (frame max ${shown(row, 'gcFrameMs.max')} ms)`;
}

const ms = (v) => `${Math.round(v)} ms`;

/** The row's coarse height fallbacks as tileperf.mjs printed them (TS BUG-100), the steps on a ride row; null in an older report. */
export function fallbackLine(row) {
  if (row.physicsFallbacks === undefined) return null;
  const steps = row.spot === 'ride' ? ` (${row.coarseSteps}/${row.steps} steps on a coarser set)` : '';
  return `  coarse height fallbacks: physics ${row.physicsFallbacks}${steps}, other (cameras, tracks, chunk builds) ${row.otherFallbacks}`;
}

/** One set's tiles in a window as tileperf.mjs prints a set's line; worker read and decode, then the main thread's share. */
export function tileLines(tiles) {
  if (!tiles?.length) return ['  no tiles'];
  return tiles.map((t) => `  ${t.set.padEnd(7)} ${String(t.tiles).padStart(4)} tiles ${t.mb.toFixed(1).padStart(6)} MB  read ${(t.readMs / t.tiles).toFixed(1)}`
    + ` decode ${(t.decodeMs / t.tiles).toFixed(1)} ms/tile (max ${t.decodeMaxMs.toFixed(1)})  |  main thread ${t.applyMs.toFixed(1)} ms`
    + ` (max ${t.applyMaxMs.toFixed(1)})  |  last at ${ms(t.lastAtMs)}, ${t.resident} resident`);
}

/** A launch's load as loadperf.mjs prints one: sim ready, menu live, each step's start and length, then its tiles. */
export function loadLines(load, label = 'load') {
  if (!load?.steps?.length) return [`${label}: not in this report`];
  return [`${label}: sim ready ${ms(load.simReadyMs)}, menu live ${ms(load.menuLiveMs)} (from launch)`,
    ...load.steps.map((s) => `  ${String(Math.round(s.startMs)).padStart(6)} +${String(Math.round(s.ms)).padStart(5)}  ${s.step}`),
    `${label} tiles, launch to menu live:`, ...tileLines(load.tiles)];
}

/** The median of the repeat launches (all but the first), as loadperf.mjs's warm median; null with none. */
export function repeatMedian(reports) {
  const repeats = reports.slice(1).map((r) => r.load);
  if (!repeats.length) return null;
  const med = (k) => { const v = repeats.map((l) => l[k]).sort((a, b) => a - b); return v[v.length >> 1]; };
  return { n: repeats.length, simReadyMs: med('simReadyMs'), menuLiveMs: med('menuLiveMs') };
}

/**
 * What hiding each group saved at a view, against the window with everything drawn: GPU and frame median ms, draw calls
 * and triangles (undefined where either side was not measured). Kept when it saves a draw call or more than
 * ABLATE_MIN_MS of GPU (else frame) time; the shadow pass always. Most GPU ms saved first. null for a view not ablated.
 */
export function ablation(row) {
  const [all, ...hidden] = row.ablation ?? [];
  if (!all) return null;
  const saved = (w, key) => {
    const a = metric(all, key), b = metric(w, key);
    return a === undefined || b === undefined ? undefined : a - b;
  };
  const rows = hidden.map((w) => ({ group: w.group, gpuMs: saved(w, 'gpuMs.median'), frameMs: saved(w, 'frameMs.median'),
    calls: saved(w, 'drawCalls'), tris: saved(w, 'triangles') }))
    .filter((r) => r.group === '(shadow pass)' || r.calls > 0 || (r.gpuMs ?? r.frameMs) > ABLATE_MIN_MS)
    .sort((a, b) => (b.gpuMs ?? b.frameMs ?? -Infinity) - (a.gpuMs ?? a.frameMs ?? -Infinity));
  return { all, rows };
}

/** The ablation of a view as lines, as playperf.mjs printed it, or none. */
export function ablationLines(row) {
  const a = ablation(row);
  if (!a) return [];
  const num = (v, digits, scale = 1) => (v === undefined ? 'n/a' : (v / scale).toFixed(digits));
  return [`  ablation (${a.all.frameMs?.n ?? 0} frames each): all drawn GPU ${shown(a.all, 'gpuMs.median')} ms,`
    + ` frame ${shown(a.all, 'frameMs.median')} ms,`
    + ` ${shown(a.all, 'drawCalls', 0)} calls, ${num(metric(a.all, 'triangles'), 2, 1e6)} M triangles; hiding each group saves:`,
  ...a.rows.map((r) => `    GPU ${num(r.gpuMs, 2).padStart(6)} ms  frame ${num(r.frameMs, 2).padStart(6)} ms`
    + `  ${num(r.calls, 0).padStart(5)} calls`
    + `  ${num(r.tris, 2, 1e6).padStart(5)} M tris  ${r.group}`)];
}

/** what --marks prints of a row: the slow frames, and the parts of each, worst first */
const SLOW_SHOWN = 8, PARTS_SHOWN = 4;

/** A row's marks as lines: the worst frame and the count over 33 ms, each slow frame's largest parts, then the slowest parts. */
export function markLines(row) {
  const m = row.marks;
  if (!m?.frames) return [];
  const ran = (v) => (m.ranMeasured ? `, ran ${v.toFixed(1)}` : '');
  return [`  main thread (${m.frames} frames): worst ${m.worstMs.toFixed(1)} ms, over 33 ms ${m.over33}`,
    ...m.slow.slice(0, SLOW_SHOWN).map((f) => `    ${f.ms.toFixed(1)} ms${ran(f.ranMs)} at ${f.atS.toFixed(2)} s: `
      + f.parts.slice(0, PARTS_SHOWN).map((p) => `${p.part} ${p.ms.toFixed(1)}${ran(p.ranMs)} (usual ${p.usualMs.toFixed(1)})`).join('; ')),
    `    slowest parts (max, p99, median ms): ${m.parts.slice(0, 8)
      .map((p) => `${p.part} ${p.maxMs.toFixed(1)}/${p.p99Ms.toFixed(1)}/${p.medianMs.toFixed(1)}`).join('; ')}`];
}

/** The player's command line for a run. */
export function playerArgs({ pack, packs, out, spotFiles, size, hold, ride, preset, vsync, ablate, terms, marks, ao, weather = 'clear', log }) {
  const [w, h] = size.split('x');
  return ['-pack', pack, '-packs', packs, '-perf', out, ...(spotFiles.length ? ['-perfSpots', spotFiles.join(';')] : []),
    '-perfHold', String(hold), '-perfRide', String(ride),
    ...(preset ? ['-perfPreset', preset] : []), ...(vsync ? ['-vsync'] : []), ...(ablate ? ['-perfAblate'] : []),
    ...(terms ? ['-perfTerms'] : []), ...(marks ? ['-perfMarks'] : []),
    ...(ao ? ['-ao', ao] : []),
    '-weather', weather, '-time', '12',
    // no sound, the audio still running, so the run neither plays over the desk nor costs less than a played one
    '-mute',
    // a borderless window of exactly this size, so the back buffer is the size asked for
    '-screen-width', w, '-screen-height', h, '-screen-fullscreen', '0', '-popupwindow', '-logFile', log];
}

function defaultExe() {
  return process.platform === 'darwin'
    ? path.join(REPO, 'unity', 'Builds', 'Mac', 'SnowboardAnywhere.app', 'Contents', 'MacOS', 'SnowboardAnywhere')
    : path.join(REPO, 'unity', 'Builds', 'Windows', 'SnowboardAnywhere.exe');
}

async function run(o) {
  // the spots, as tools/unity_spots.mjs finds them; a --load run holds no views
  const mapPacker = process.env.SBA_MAPPACKER && path.join(process.env.SBA_MAPPACKER, 'resorts', o.pack, 'compare');
  const compare = path.resolve(o.compare ?? (mapPacker && fs.existsSync(mapPacker) ? mapPacker : path.join(REPO, 'docs', 'compare', o.pack)));
  const spots = o.load || !fs.existsSync(compare) ? [] : fs.readdirSync(compare).filter((s) => fs.existsSync(path.join(compare, s, 'spot.json'))
    && (o.spots.length === 0 || o.spots.includes(s)));
  if (spots.length === 0 && !o.load) { console.log(`no spots under ${compare}`); return null; }
  if (!fs.existsSync(o.exe)) {
    console.log(`no player at ${o.exe}: build it (CLAUDE.md > Setup, Editor, builds) or give --exe`);
    return null;
  }
  fs.mkdirSync(path.dirname(o.out), { recursive: true });
  fs.rmSync(o.out, { force: true });
  const log = path.join(REPO, 'unity', 'Logs', `perf_budgets-${o.pack}.log`);
  fs.mkdirSync(path.dirname(log), { recursive: true });
  const args = playerArgs({ ...o, spotFiles: spots.map((s) => path.join(compare, s, 'spot.json')), log });
  console.log(`${o.pack}: ${spots.length} spots from ${compare}, ${o.size}, packs ${o.packs}\n${o.exe} ${args.join(' ')}`);
  const pc = o.pcLoad ? startPcSampler() : null;
  const player = spawn(o.exe, args, { stdio: 'ignore' });
  const timer = setTimeout(() => { console.log(`the player ran over ${o.timeout} min: stopped`); player.kill(); }, o.timeout * 60000);
  const code = await new Promise((r) => player.on('close', r));
  clearTimeout(timer);
  const samples = pc?.stop() ?? [];
  if (code !== 0 || !fs.existsSync(o.out)) { console.log(`the player exited ${code} and wrote ${fs.existsSync(o.out) ? 'a' : 'no'} report; log ${log}`); return null; }
  const report = addPcLoad(JSON.parse(fs.readFileSync(o.out, 'utf8')), samples, player.pid);
  fs.writeFileSync(o.out, JSON.stringify(report, null, 2));
  return report;
}

async function main(argv) {
  const valued = ['--budget', '--preset', '--size', '--hold', '--ride', '--compare', '--packs', '--exe', '--out',
    '--against', '--timeout', '--check', '--warm', '--ao', '--weather'];
  const opt = (k) => (argv.includes(k) ? argv[argv.indexOf(k) + 1] : undefined);
  const positional = argv.filter((a, i) => !a.startsWith('--') && !valued.includes(argv[i - 1]));
  const budgets = JSON.parse(fs.readFileSync(path.join(REPO, 'tools', 'perf_budgets.json'), 'utf8'));
  const name = opt('--budget') ?? 'desktop';
  const profile = budgets[name];
  const saved = opt('--check');
  if (!profile || (!saved && !positional[0])) {
    console.log(`usage: node tools/perf_budgets.mjs <pack> [spot ...] [--budget ${Object.keys(budgets).join('|')}] | --check <perf.json> (see the header)`);
    return 2;
  }
  const size = opt('--size') ?? profile.size ?? '1920x1080';
  const o = {
    pack: positional[0], spots: positional.slice(1), size, preset: opt('--preset') ?? profile.preset, vsync: argv.includes('--vsync'),
    ablate: argv.includes('--ablate'), terms: argv.includes('--terms'), marks: argv.includes('--marks'),
    ao: opt('--ao'), weather: opt('--weather'), pcLoad: !argv.includes('--no-pc-load'),
    hold: Number(opt('--hold') ?? 10), ride: Number(opt('--ride') ?? 10), compare: opt('--compare'), timeout: Number(opt('--timeout') ?? 60),
    packs: path.resolve(opt('--packs') ?? process.env.SBA_PACKS ?? path.join(REPO, '..', 'packs')), exe: path.resolve(opt('--exe') ?? defaultExe()),
    out: path.resolve(opt('--out') ?? path.join(REPO, 'docs', 'compare', 'unity', positional[0] ?? '', 'perf.json')),
  };
  if (argv.includes('--load') && !saved) return loads(o, Number(opt('--warm') ?? 2));
  const report = saved ? JSON.parse(fs.readFileSync(saved, 'utf8')) : await run(o);
  if (!report) return 1;

  console.log(`${report.pack} build ${report.packBuild}, ${report.preset}, ${report.size}, ${report.vsync ? 'vsync on' : 'vsync and frame cap off'}, `
    + `${report.development ? 'development' : 'release'} player ${report.version} (Unity ${report.unityVersion}); ${report.gpu} (${report.api}), ${report.cpu}`);
  console.log(pcLine(report));
  for (const l of loadLines(report.load)) console.log(l);
  for (const row of [...report.views, ...report.ride]) {
    console.log(line(row));
    if (row.pc) console.log(`  ${pcLine(row)}`);
    for (const l of markLines(row)) console.log(l);
    for (const l of ablationLines(row)) console.log(l);
    for (const l of termLines(row)) console.log(l);
    if (row.tiles) for (const l of tileLines(row.tiles)) console.log(l);
    if (fallbackLine(row)) console.log(fallbackLine(row));
  }
  const breaks = check(report, profile);
  if (!saved && report.size !== size) breaks.push(`the player drew ${report.size}, not ${size}: the display is too small for this budget's size`);
  if (opt('--against')) {
    const cmp = against(report, JSON.parse(fs.readFileSync(opt('--against'), 'utf8')));
    console.log(`against ${opt('--against')}:`);
    for (const l of cmp.lines) console.log(`  ${l}`);
    breaks.push(...cmp.breaks);
  }
  console.log(`budgets (${name}: ${profile.note}): ${breaks.length ? `${breaks.length} BROKEN` : 'PASS'}`);
  for (const b of breaks) console.log(`  BREAK ${b}`);
  return breaks.length ? 1 : 0;
}

/** --load: 1 + warm launches, each its load and its ride rows' tiles, then the repeat launches' median. */
async function loads(o, warm) {
  const reports = [];
  for (let i = 0; i <= warm; i++) {
    const label = i === 0 ? 'first launch' : `repeat ${i}`;
    const report = await run({ ...o, load: true, out: o.out.replace(/\.json$/, `-load${i}.json`) });
    if (!report) { console.log(`${label}: the run failed`); return 1; }
    reports.push(report);
    for (const l of loadLines(report.load, label)) console.log(l);
    for (const row of report.ride) {
      console.log(`${label} ${row.spot}/${row.view} tiles:`);
      for (const l of tileLines(row.tiles)) console.log(l);
      if (fallbackLine(row)) console.log(fallbackLine(row));
    }
  }
  const med = repeatMedian(reports);
  if (med) console.log(`median of ${med.n} repeat launches: sim ready ${ms(med.simReadyMs)}, menu live ${ms(med.menuLiveMs)}`);
  const out = path.join(path.dirname(o.out), 'load.json');
  fs.writeFileSync(out, JSON.stringify({ tool: 'load', loads: reports }, null, 2));
  console.log(`wrote ${out}`);
  return 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exit(await main(process.argv.slice(2)));
