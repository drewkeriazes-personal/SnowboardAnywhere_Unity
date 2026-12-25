// How busy the PC was while a player was measured (tools/perf_budgets.mjs), so a slow result can be told apart as the
// game's or the PC's. It keeps the PC's total CPU and GPU use and how many other programs were heavy, never which: the
// numbers are pasted into a public repo, and the sampler does not read a program's name. Windows only; elsewhere nothing
// is sampled. The sampler is one PowerShell process, about 0.5% of a 12-core PC, and it ends with this one.
import { spawn } from 'node:child_process';

/** a program is heavy from this mean share, % of all cores or % of the GPU; a PC with no heavy one but the game is quiet */
export const HEAVY = 5;

const LOOP = `
$parent = __PARENT__
$cores = [Environment]::ProcessorCount
while (Get-Process -Id $parent -ErrorAction SilentlyContinue) {
  $cpu = @(Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Property IDProcess,PercentProcessorTime |
    Where-Object { $_.IDProcess -ne 0 -and $_.PercentProcessorTime -gt 0 } |
    ForEach-Object { ,@($_.IDProcess, [math]::Round($_.PercentProcessorTime / $cores, 2)) })
  $gpu = @(Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -Property Name,UtilizationPercentage |
    Where-Object { $_.UtilizationPercentage -gt 0 -and $_.Name -match '^pid_([0-9]+)_' } |
    ForEach-Object { ,@([int]$Matches[1], $_.UtilizationPercentage) })
  $at = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
  [Console]::Out.WriteLine((ConvertTo-Json -Compress -Depth 4 @{ at = $at; cpu = $cpu; gpu = $gpu }))
  Start-Sleep -Milliseconds 700
}`;

/**
 * The PC's load over some samples (each `at`, Unix ms, and `cpu` and `gpu` as [process id, %] pairs): the mean total CPU
 * and GPU, and how many processes but the game took HEAVY or more of either on average. Null for no samples.
 */
export function load(samples, gamePid) {
  if (!samples.length) return null;
  const mean = new Map();
  let cpu = 0, gpu = 0;
  const add = (key, pid, pct) => {
    const m = mean.get(pid) ?? mean.set(pid, { cpu: 0, gpu: 0 }).get(pid);
    m[key] += pct / samples.length;
  };
  for (const s of samples) {
    for (const [pid, pct] of s.cpu) { cpu += pct; add('cpu', pid, pct); }
    // a process has a row per GPU engine: its busiest is its share
    const busiest = new Map();
    for (const [pid, pct] of s.gpu) busiest.set(pid, Math.min(100, Math.max(busiest.get(pid) ?? 0, pct)));
    let engines = 0;
    for (const [pid, pct] of busiest) { engines += pct; add('gpu', pid, pct); }
    gpu += Math.min(100, engines);
  }
  const heavy = [...mean].filter(([pid, m]) => pid !== gamePid && (m.cpu >= HEAVY || m.gpu >= HEAVY)).length;
  const pct = (v) => Math.min(100, Math.round(v / samples.length));
  return { samples: samples.length, cpuPct: pct(cpu), gpuPct: pct(gpu), heavy };
}

/**
 * Puts the load on the report (the whole run) and on each row (the samples in its window or up to a second after it, as
 * a sample covers the time before it).
 */
export function addPcLoad(report, samples, gamePid) {
  if (!samples.length) return report;
  report.pc = load(samples, gamePid);
  for (const row of [...report.views, ...report.ride]) {
    if (row.fromMs) row.pc = load(samples.filter((s) => s.at >= row.fromMs && s.at <= row.toMs + 1000), gamePid);
  }
  return report;
}

/** The load of a report or a row in words. */
export function pcLine({ pc }) {
  if (!pc) return 'PC load: not recorded';
  return `PC ${pc.heavy ? 'BUSY' : 'QUIET'}: ${pc.heavy} other heavy programs,`
    + ` total CPU ${pc.cpuPct}%, GPU ${pc.gpuPct}% (${pc.samples} samples)`;
}

/** Starts sampling; `stop()` ends it and gives the samples (none off Windows, or if PowerShell would not start). */
export function startPcSampler() {
  if (process.platform !== 'win32') return { stop: () => [] };
  const script = Buffer.from(LOOP.replace('__PARENT__', String(process.pid)), 'utf16le').toString('base64');
  const args = ['-NoProfile', '-NonInteractive', '-EncodedCommand', script];
  const child = spawn('powershell', args, { stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true });
  const samples = [];
  let rest = '';
  child.on('error', (e) => console.log(`PC load: not recorded (${e.message})`));
  child.stdout.on('data', (d) => {
    const lines = (rest + d).split(/\r?\n/);
    rest = lines.pop();
    for (const l of lines) if (l.startsWith('{')) samples.push(JSON.parse(l));
  });
  return { stop: () => { child.kill(); return samples; } };
}
