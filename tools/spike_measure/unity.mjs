// U-14 (FEAT-406): run the SpikeMeasure player (unity/Builds/SpikeMeasure, from SpikeAllScene.BuildPlayer) once per pass
// with -measure, sample its memory from outside while it holds each view, and write <out>/unity-<pass>.json.
// node tools/spike_measure/unity.mjs [--exe <SpikeMeasure.exe>] [--packs <packs folder>] [--out <dir>]
//   [--passes spike,tslike] [--hold 10] [--warmup 3] [--size 1920x1080 | --size native] [--shots]
// Passes: "spike" is the spike as merged (sun shadows off); "tslike" turns on the TS High shadow and tree settings
// (SpikeMeasure.cs). Fullscreen; --size native keeps the desktop resolution (the laptop).
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { HERE, flag, opt, sampler, stamp } from './common.mjs';

const exe = path.resolve(opt('--exe', [path.join(HERE, 'SpikeMeasure', 'SpikeMeasure.exe'), path.join(HERE, '..', '..', 'unity', 'Builds', 'SpikeMeasure', 'SpikeMeasure.exe')].find((f) => fs.existsSync(f)) ?? 'SpikeMeasure.exe'));
const packs = path.resolve(opt('--packs', process.env.SBA_PACKS ?? path.join(HERE, 'packs')));
const out = path.resolve(opt('--out', path.join(HERE, `results-${os.hostname()}-${stamp()}`)));
const size = opt('--size', '1920x1080');
if (!fs.existsSync(path.join(packs, 'vail', 'meta.json'))) throw new Error(`no vail pack in ${packs} (--packs)`);
fs.mkdirSync(out, { recursive: true });

for (const pass of opt('--passes', 'spike,tslike').split(',')) {
  const json = path.join(out, `unity-${pass}.json`), status = path.join(out, `unity-${pass}.status`);
  fs.writeFileSync(status, 'start');
  const a = ['-measure', '-packs', packs, '-out', json, '-status', status, '-logFile', path.join(out, `unity-${pass}.log`),
    '-hold', opt('--hold', '10'), '-warmup', opt('--warmup', '3'), '-screen-fullscreen', '1'];
  if (pass === 'tslike') a.push('-tslike');
  if (size !== 'native') { const [w, h] = size.split('x'); a.push('-screen-width', w, '-screen-height', h); }
  if (flag('--shots')) a.push('-shots', out);
  console.log(`unity ${pass}: ${exe} ${a.join(' ')}`);
  const child = spawn(exe, a, { stdio: 'ignore' });
  const phase = () => { try { return fs.readFileSync(status, 'utf8'); } catch { return null; } };
  const mem = sampler(child.pid, phase);
  const code = await new Promise((r) => child.on('exit', r));
  const peaks = await mem.stop();
  fs.rmSync(status, { force: true });
  if (code !== 0 || !fs.existsSync(json)) throw new Error(`unity ${pass}: exit ${code}, no ${json}; see the log beside it`);
  const r = JSON.parse(fs.readFileSync(json, 'utf8'));
  r.proc = peaks.peak;
  r.firstRideProc = peaks.load;
  for (const v of r.views) v.proc = peaks[`hold ${v.id}`] ?? null;
  fs.writeFileSync(json, JSON.stringify(r, null, 2));
  console.log(`unity ${pass}: first ride ${(r.firstRideMs / 1000).toFixed(1)} s; ${r.views.map((v) => `${v.id} GPU ${v.gpuMs.median.toFixed(2)} ms`).join(', ')} -> ${json}`);
}
console.log(`results in ${out}`);
