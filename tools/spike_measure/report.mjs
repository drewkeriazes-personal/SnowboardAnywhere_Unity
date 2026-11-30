// U-14 (FEAT-406): one markdown table from a results folder (ts-*.json, unity-*.json from ts.mjs and unity.mjs).
// node tools/spike_measure/report.mjs <results dir>
import fs from 'node:fs';
import path from 'node:path';

const dir = process.argv[2];
// TS in Chrome first, then Playwright's Chromium, then the Unity passes
const order = (f) => ['ts-chrome', 'ts-', 'unity-spike', 'unity-'].findIndex((k) => f.startsWith(k));
const runs = fs.readdirSync(dir).filter((f) => /^(ts|unity)-.*\.json$/.test(f))
  .sort((a, b) => order(a) - order(b) || a.localeCompare(b))
  .map((f) => JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8')));
const name = (r) => (r.game === 'ts' ? `TS (${r.browser})` : `Unity ${r.pass}`);
const ms = (s) => (s?.n ? `${s.median.toFixed(2)} (${s.p15.toFixed(2)})` : 'n/a');
const mb = (x) => (x == null || x < 0 ? 'n/a' : `${Math.round(x)}`);
const row = (label, f) => `| ${label} | ${runs.map(f).join(' | ')} |`;
const lines = [`| ${runs[0]?.gpu ?? ''}, ${runs[0]?.size ?? ''} | ${runs.map(name).join(' | ')} |`, `|---|${runs.map(() => '---:').join('|')}|`];
for (const v of runs[0].views.map((x) => x.id)) {
  const at = (r) => r.views.find((x) => x.id === v);
  lines.push(row(`${v}: GPU ms, median (p15)`, (r) => ms(at(r)?.gpuMs)));
  lines.push(row(`${v}: CPU main thread ms (TS: one stepped frame)`, (r) => ms(at(r)?.cpuMainMs)));
  lines.push(row(`${v}: draw calls / triangles`, (r) => `${at(r)?.drawCalls ?? 'n/a'} / ${at(r)?.triangles >= 0 ? `${(at(r).triangles / 1e6).toFixed(2)} M` : 'n/a'}`));
}
lines.push(row('time to first ride, s', (r) => (r.firstRideMs / 1000).toFixed(1)));
const peak = (r, k) => Math.max(...r.views.map((v) => v.proc?.[k] ?? -1));
lines.push(row('process private MB (peak over the views)', (r) => mb(peak(r, 'privateMB'))));
lines.push(row('GPU dedicated / shared MB (peak)', (r) => `${mb(peak(r, 'gpuDedicatedMB'))} / ${mb(peak(r, 'gpuSharedMB'))}`));
lines.push(row('JS heap MB (TS) / Unity total used MB', (r) => mb(Math.max(...r.views.map((v) => v.jsHeapMB ?? v.totalUsedMB ?? -1)))));
console.log(lines.join('\n'));
