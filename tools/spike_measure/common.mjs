// U-14 (FEAT-406): shared by unity.mjs and ts.mjs: the four views, a process-tree memory sampler (procmem.ps1), stats.
import { execFile } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const HERE = path.dirname(fileURLToPath(import.meta.url));
// views.json sits beside these scripts in the laptop kit, and in the Unity project in the repo
export const VIEWS_FILE = [path.join(HERE, 'views.json'), path.join(HERE, '..', '..', 'unity', 'Assets', 'Spike', 'Measure', 'views.json')].find((f) => fs.existsSync(f));
export const views = () => JSON.parse(fs.readFileSync(VIEWS_FILE, 'utf8'));

const args = process.argv.slice(2);
export const opt = (name, def) => (args.includes(name) ? args[args.indexOf(name) + 1] : def);
export const flag = (name) => args.includes(name);

/** one memory reading of a process tree: { pids, privateMB, workingSetMB, gpuDedicatedMB, gpuSharedMB } */
export const procmem = (target) => new Promise((resolve) => {
  const a = ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(HERE, 'procmem.ps1'), ...(typeof target === 'number' ? ['-Root', String(target)] : ['-Match', target])];
  execFile('powershell', a, { windowsHide: true }, (err, out) => {
    try { resolve(JSON.parse(out)); } catch { resolve(null); }
  });
});

/** sample procmem until stop(); each reading is filed under the phase() it started and ended in. Peak per phase. */
export function sampler(target, phase) {
  const peaks = {};
  let running = true;
  const keep = (label, m) => {
    const p = peaks[label] ??= {};
    for (const k of ['privateMB', 'workingSetMB', 'gpuDedicatedMB', 'gpuSharedMB']) p[k] = Math.max(p[k] ?? 0, m[k]);
  };
  const done = (async () => {
    while (running) {
      const before = phase();
      const m = await procmem(target);
      if (m && m.pids > 0) {
        keep('peak', m);
        if (before && before === phase()) keep(before, m);
      }
    }
  })();
  return { peaks, stop: async () => { running = false; await done; return peaks; } };
}

export function stats(a) {
  const s = [...a].sort((x, y) => x - y);
  const at = (q) => s[Math.min(s.length - 1, Math.floor(s.length * q))];
  return s.length ? { median: at(0.5), p15: at(0.15), p95: at(0.95), n: s.length } : { n: 0 };
}

export const stamp = () => new Date().toISOString().slice(0, 19).replace(/[-:]/g, '').replace('T', '-');
