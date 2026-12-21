// A short clip through the far forest handover, to see whether the forest pops or shimmers as you ride in (port of the
// TS game/tools/canopy_clip.mjs). Unity renders the frames (Trees/Editor/CanopyClip.cs: the eye glides down a path at
// riding speed, by default The Slot from below the Back Bowls sign, looking at the middle of the Sun Up Express, the
// terrain and trees ticked once a frame under the game's per-frame caps); ffmpeg encodes them and the clip's flicker
// and pops are printed. Needs the GPU, ffmpeg on PATH and the project closed in the Editor.
//   node tools/canopy_clip.mjs [pack] [out.mp4] [--quality high|medium|low] [--time 12] [--speed 25] [--seconds 20]
//     [--fps 30] [--size 1280x720] [--path "x,y;x,y;..."] [--look x,y,z] [--eye 1.7] [--weather clear] [--packs <dir>]
//   node tools/canopy_clip.mjs --stats a.mp4 b.mp4 ...   measures existing clips without rendering
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

/**
 * Flicker and pops over a grey clip, `v` W x H bytes a frame (TS clipStats, the same arithmetic). Flicker: the mean
 * |f[t+1] - 2 f[t] + f[t-1]| per pixel (smooth motion mostly cancels). Pops: a 16 px block whose mean steps by over 6 grey
 * levels between two frames while each side's 4 frames hold within a third of the step (something appeared or vanished
 * rather than slid past), at most one per block per 6 frames, binned to a 3x3 grid of the frame. Under 3 frames there is
 * no second difference, so the flicker is 0 (TS divided by zero there).
 */
export function clipStatsRaw(v, W, H) {
  const B = 16, STEP = 6, K = 4, hb = Math.floor(H / B), wb = W / B, px = W * H, T = Math.floor(v.length / px);
  let fl = 0;
  for (let t = 1; t < T - 1; t++) for (let i = 0; i < px; i++) fl += Math.abs(v[(t + 1) * px + i] - 2 * v[t * px + i] + v[(t - 1) * px + i]);
  const m = new Float32Array(T * hb * wb);
  for (let t = 0; t < T; t++) for (let y = 0; y < hb * B; y++) for (let x = 0; x < W; x++) m[(t * hb + Math.floor(y / B)) * wb + Math.floor(x / B)] += v[t * px + y * W + x] / (B * B);
  const grid = [[0, 0, 0], [0, 0, 0], [0, 0, 0]], last = new Map();
  let pops = 0;
  for (let t = K; t < T - K; t++) for (let by = 0; by < hb; by++) for (let bx = 0; bx < wb; bx++) {
    let b0 = 0, a0 = 0, bmin = 1e9, bmax = -1e9, amin = 1e9, amax = -1e9;
    for (let k = 0; k < K; k++) {
      const b = m[((t - K + k) * hb + by) * wb + bx], a = m[((t + k) * hb + by) * wb + bx];
      b0 += b; a0 += a; bmin = Math.min(bmin, b); bmax = Math.max(bmax, b); amin = Math.min(amin, a); amax = Math.max(amax, a);
    }
    const jump = Math.abs(a0 - b0) / K;
    if (jump > STEP && Math.max(bmax - bmin, amax - amin) < jump / 3) {
      const key = by * wb + bx;
      if (t - (last.get(key) ?? -99) > 6) { pops++; grid[Math.min(2, Math.floor((by * 3) / hb))][Math.min(2, Math.floor((bx * 3) / wb))]++; }
      last.set(key, t);
    }
  }
  return { flicker: T < 3 ? 0 : Math.round((fl / ((T - 2) * px)) * 100) / 100, pops, grid };
}

/** a clip decoded to 640x360 grey and measured, or null when ffmpeg cannot decode it */
export function clipStats(file, ffmpeg = 'ffmpeg') {
  const W = 640, H = 360;
  const r = spawnSync(ffmpeg, ['-loglevel', 'error', '-i', file, '-vf', `scale=${W}:${H}`, '-f', 'rawvideo', '-pix_fmt', 'gray', '-'], { maxBuffer: 1 << 30 });
  if (r.status !== 0 || !r.stdout) return null;
  return clipStatsRaw(r.stdout, W, H);
}

export const statsLine = (f, s) => (s
  ? `${path.basename(f)}: flicker ${s.flicker} | pops ${s.pops} | top ${JSON.stringify(s.grid[0])} mid ${JSON.stringify(s.grid[1])} bottom ${JSON.stringify(s.grid[2])}`
  : `${f}: could not decode`);

function unityExe() {
  if (process.env.UNITY_EDITOR) return process.env.UNITY_EDITOR;
  const ver = /m_EditorVersion: (\S+)/.exec(fs.readFileSync(path.join(REPO, 'unity', 'ProjectSettings', 'ProjectVersion.txt'), 'utf8'))[1];
  return process.platform === 'darwin' ? `/Applications/Unity/Hub/Editor/${ver}/Unity.app/Contents/MacOS/Unity`
    : `C:\\Program Files\\Unity\\Hub\\Editor\\${ver}\\Editor\\Unity.exe`;
}

/** Unity's frames into `frames`; true on exit 0. CanopyClip lines go to the console, everything to the log. */
async function renderFrames(pack, frames, opts, log) {
  fs.mkdirSync(path.dirname(log), { recursive: true });
  const out = fs.createWriteStream(log);
  const cmd = ['-batchmode', '-projectPath', path.join(REPO, 'unity'), '-executeMethod', 'SnowboardAnywhere.Game.Trees.EditorTools.CanopyClip.Run',
    '-logFile', '-', '-pack', pack, '-out', frames, '-packs', opts.packs, '-quality', opts.quality, '-time', opts.time, '-speed', opts.speed,
    '-seconds', opts.seconds, '-fps', opts.fps, '-size', opts.size, '-eye', opts.eye, '-cover', opts.weather,
    ...(opts.path ? ['-path', opts.path] : []), ...(opts.look ? ['-look', opts.look] : [])];
  const p = spawn(unityExe(), cmd, { stdio: ['ignore', 'pipe', 'pipe'] });
  let buf = '';
  const read = (d) => {
    out.write(d);
    buf += d;
    const lines = buf.split('\n');
    buf = lines.pop();
    for (const l of lines) if (/^CanopyClip:|^StillCapture: (pack|trees settled)|Exception|error CS/.test(l)) console.log('  ' + l.trim().slice(0, 240));
  };
  p.stdout.on('data', read);
  p.stderr.on('data', read);
  // 'exit', not 'close': Unity's helpers (the compiler server, the shader compiler) can keep its pipes open after it quits
  const code = await new Promise((r) => { p.on('exit', r); p.on('error', () => r(-1)); });
  p.stdout.destroy(); p.stderr.destroy();
  out.end();
  console.log(`unity: exit ${code}; log ${log}`);
  return code === 0;
}

/** the frames in `frames` as an H.264 clip; true on success */
export function encode(frames, fps, outFile, ffmpeg = 'ffmpeg') {
  const r = spawnSync(ffmpeg, ['-loglevel', 'error', '-y', '-framerate', String(fps), '-i', path.join(frames, 'f%05d.jpg'),
    '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-crf', '20', outFile], { stdio: 'inherit' });
  return r.status === 0;
}

export async function main(args = process.argv.slice(2)) {
  const ffmpeg = process.env.SBA_FFMPEG ?? 'ffmpeg';
  if (spawnSync(ffmpeg, ['-version']).status !== 0) { console.log(`no ffmpeg (${ffmpeg}): put it on PATH or set SBA_FFMPEG`); return 1; }
  if (args[0] === '--stats') { for (const f of args.slice(1)) console.log(statsLine(f, clipStats(f, ffmpeg))); return 0; }
  const valued = ['--quality', '--time', '--speed', '--seconds', '--fps', '--size', '--path', '--look', '--eye', '--weather', '--packs'];
  const opt = (k, d) => (args.includes(k) ? args[args.indexOf(k) + 1] : d);
  const positional = args.filter((a, i) => !a.startsWith('--') && !valued.includes(args[i - 1]));
  const [pack = 'vail', outFile = path.join(REPO, 'docs', 'compare', 'unity', 'canopy-clip.mp4')] = positional;
  const opts = {
    quality: opt('--quality', 'high'), time: opt('--time', '12'), speed: opt('--speed', '25'), seconds: opt('--seconds', '20'),
    fps: opt('--fps', '30'), size: opt('--size', '1280x720'), eye: opt('--eye', '1.7'), weather: opt('--weather', 'clear'),
    path: opt('--path'), look: opt('--look'), packs: path.resolve(opt('--packs') ?? process.env.SBA_PACKS ?? path.join(REPO, '..', 'packs')),
  };
  const frames = fs.mkdtempSync(path.join(os.tmpdir(), 'canopy-clip-'));
  try {
    const t0 = Date.now();
    if (!await renderFrames(pack, frames, opts, path.join(REPO, 'unity', 'Logs', `canopy_clip-${pack}.log`))) return 1;
    console.log(`frames in ${((Date.now() - t0) / 1000).toFixed(0)} s`);
    fs.mkdirSync(path.dirname(path.resolve(outFile)), { recursive: true });
    if (!encode(frames, opts.fps, outFile, ffmpeg)) { console.log('ffmpeg failed'); return 1; }
    console.log(`wrote ${outFile}`);
    console.log(statsLine(outFile, clipStats(outFile, ffmpeg)));
    return 0;
  } finally {
    fs.rmSync(frames, { recursive: true, force: true });
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exit(await main());
