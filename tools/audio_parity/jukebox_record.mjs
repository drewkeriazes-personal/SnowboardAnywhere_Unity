// U-77: records what the TS music does (game/src/audio/Audio.ts's playlists and queue, Jukebox.ts's score), in Node
// with a fake AudioContext and a fake <audio> element, for the Unity port's tests (fixtures/audio/jukebox.json).
// No edit to the TS checkout: the modules are bundled here with esbuild. Math.random is mulberry32, so the station
// seed and Shuffle all's order are reproducible.
// node jukebox_record.mjs <TS game dir> <out.json>
import { createRequire } from 'node:module';
import fs from 'node:fs';
import path from 'node:path';
import { execSync } from 'node:child_process';

const [GAME, OUT] = process.argv.slice(2);
const { build } = createRequire(path.join(GAME, 'package.json'))('esbuild');
// Every playlist plays shuffled (Drew, Dec 20), which TS doesn't: the same change goes into the bundle here, never into
// the TS checkout, so the queue scenarios are TS with it applied (MusicQueue.BuildQueue).
const TS_SHUFFLE = `    if (this.playlist === SHUFFLE_ALL) {
      for (let i = q.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [q[i], q[j]] = [q[j], q[i]]; }
    }`;
const SHUFFLE_EVERY = `    for (let i = q.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [q[i], q[j]] = [q[j], q[i]]; }
    const last = this.qi >= this.queue.length && this.queue.length > 0 ? this.queue[this.queue.length - 1] : null;
    if (last && 'track' in last && q.length > 1 && 'track' in q[0] && q[0].track.file === last.track.file) [q[0], q[q.length - 1]] = [q[q.length - 1], q[0]];`;
const shuffleEvery = {
  name: 'shuffle-every-playlist',
  setup(b) {
    b.onLoad({ filter: /[\\/]audio[\\/]Audio\.ts$/ }, (a) => {
      const src = fs.readFileSync(a.path, 'utf8').replace(/\r\n/g, '\n');
      if (!src.includes(TS_SHUFFLE)) throw new Error('Audio.ts buildQueue changed: update the shuffle patch');
      return { contents: src.replace(TS_SHUFFLE, SHUFFLE_EVERY), loader: 'ts' };
    });
  },
};
const js = (await build({
  stdin: { contents: "export { GameAudio, parsePlaylists, PLAYLISTS, SHUFFLE_ALL } from './src/audio/Audio.ts'; export { Jukebox } from './src/audio/Jukebox.ts';", resolveDir: GAME, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'node', write: false, logLevel: 'error', plugins: [shuffleEvery],
  define: { 'import.meta.env.BASE_URL': '"/"', 'import.meta.hot': 'undefined' },
})).outputFiles[0].text;
const m = await import('data:text/javascript;base64,' + Buffer.from(js).toString('base64'));

const mulberry = (seed) => { let s = seed >>> 0; return () => { let t = (s = (s + 0x6d2b79f5) >>> 0); t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; };

// ---------------------------------------------------------------- fakes
const param = (value) => {
  const p = { value, calls: [] };
  for (const k of ['setValueAtTime', 'linearRampToValueAtTime', 'exponentialRampToValueAtTime', 'setTargetAtTime', 'cancelScheduledValues']) p[k] = (...a) => { p.calls.push([k, ...a]); return p; };
  return p;
};
const node = () => ({
  connect: (n) => n, disconnect() {}, start() {}, stop() {},
  gain: param(1), frequency: param(350), Q: param(1), detune: param(0), playbackRate: param(1),
  threshold: param(-24), knee: param(30), ratio: param(12), attack: param(0.003), release: param(0.25),
});
const ctx = {
  currentTime: 0, sampleRate: 48000, state: 'running', destination: node(), resume() {},
  createGain: node, createBiquadFilter: node, createOscillator: node, createBufferSource: node, createWaveShaper: node, createDynamicsCompressor: node,
  createBuffer: (c, n, sr) => ({ length: n, sampleRate: sr, getChannelData: () => new Float32Array(n) }),
};
let intervalFn = null, lastTimeout = null;
globalThis.window = {
  setInterval: (fn) => { intervalFn = fn; return 1; }, clearInterval: () => { intervalFn = null; },
  setTimeout: (fn, ms) => { lastTimeout = { fn, ms }; return 2; }, clearTimeout: () => {},
};
globalThis.AudioContext = function () { return ctx; };
const played = [];
globalThis.Audio = class {
  constructor() { this.src = ''; this.paused = true; this.error = null; this.volume = 1; this.playbackRate = 1; this.on = {}; }
  addEventListener(k, fn) { this.on[k] = fn; }
  play() { this.paused = false; played.push(`file:${this.src.replace(/^\/music\//, '')}`); return Promise.resolve(); }
  pause() { this.paused = true; }
};
const PLAYLIST = {
  playlists: {
    'Ska-punk': [
      { file: 'ska/01-beach-ska.ogg', title: 'Beach Ska', artist: 'DavidKBD', license: 'CC BY 4.0', url: 'https://davidkbd.itch.io/' },
      { file: 'ska/02-born-to-be-wild.ogg', title: 'Born to be Wild', artist: 'DavidKBD' },
      'ska/03-plain-name.mp3',
    ],
    Metal: ['my-own-riff.ogg'],
    'Road trip': ['trip/a.wav', { file: 'trip/b.ogg', title: '' }, { title: 'no file' }, 7],
    Empty: [],
  },
};
let playlistJson = PLAYLIST;
globalThis.fetch = async () => ({ ok: true, json: async () => playlistJson });

// ---------------------------------------------------------------- playlists.json parsing
const parse = [PLAYLIST, ['a.ogg', { file: 'b.ogg', title: 'B' }], [], { playlists: { X: 'not a list' } }, null, 'text', { other: 1 }].map((raw) => ({
  raw, out: [...m.parsePlaylists(raw)].map(([name, ts]) => ({ name, tracks: ts })),
}));

// ---------------------------------------------------------------- the queue
const item = (it) => ('track' in it ? `${it.list}|${it.track.file}` : `${it.list}|${it.style}|${it.seed}`);
async function scenario(name, seed, ops, json = PLAYLIST) {
  playlistJson = json;
  played.length = 0;
  Math.random = mulberry(seed);
  const a = new m.GameAudio();
  const juke0 = m.Jukebox.prototype.play;
  const steps = [];
  const startSeed = a.seed;
  a.start();
  const jb = a.jukebox;
  jb.play = function (s, style) { played.push(`builtin:${style}:${s}`); juke0.call(this, s, style); intervalFn = null; };
  Math.random = mulberry(seed + 1000); // the jukebox's noise buffer drew from it; the port's queue draws only its own
  const snap = (op) => {
    steps.push({ op, queue: a.queue.map(item), qi: a.qi, played: played.splice(0), nowPlaying: a.nowPlaying, trackName: a.trackName });
  };
  for (const op of ops) {
    if (op.source) a.source = op.source;
    if (op.playlist) a.playlist = op.playlist;
    if (op.op === 'load') await a.loaded;
    else if (op.op === 'next') a.nextTrack();
    else if (op.op === 'ended') a.music.on.ended();
    else if (op.op === 'error') a.music.on.error();
    else if (op.op === 'jukeboxEnded') { jb.stop(); jb.onEnded(); }
    else if (op.op === 'setPlaylist') a.setPlaylist(op.name);
    else if (op.op === 'setSource') a.setSource(op.src);
    snap(op);
  }
  return { name, seed, json, startSeed, playlistNames: a.playlistNames, credits: a.credits, steps };
}
const n = (k) => Array.from({ length: k }, () => ({ op: 'next' }));
const queue = [
  await scenario('files, Ska-punk, next and ended loop', 1, [{ op: 'load', playlist: 'Ska-punk' }, ...n(2), { op: 'ended' }, { op: 'next' }]),
  await scenario('Lofi hip-hop with no files plays its jukebox, six seeds a lap', 2, [{ op: 'load' }, ...n(6), { op: 'jukeboxEnded' }]),
  await scenario('Shuffle all', 3, [{ op: 'load', playlist: 'all' }, ...n(4), { op: 'setPlaylist', name: 'Metal' }, { op: 'next' }, { op: 'setPlaylist', name: 'all' }, ...n(15)]),
  await scenario('Shuffle all, another seed', 4, [{ op: 'load', playlist: 'all' }, ...n(3)]),
  await scenario('built-in source', 5, [{ op: 'load', playlist: 'Ska-punk', source: 'builtin' }, { op: 'next' }, { op: 'setSource', src: 'files' }, { op: 'setSource', src: 'off' }, { op: 'next' }]),
  await scenario('unknown playlist plays the first station', 6, [{ op: 'load', playlist: 'Nope' }, { op: 'next' }]),
  await scenario('an extra playlist', 7, [{ op: 'load', playlist: 'Road trip' }, ...n(2)]),
  await scenario('failed files fall back to the jukebox', 8, [{ op: 'load', playlist: 'Ska-punk' }, { op: 'error' }, { op: 'error' }, { op: 'error' }, { op: 'next' }, { op: 'setPlaylist', name: 'Metal' }]),
  await scenario('no playlist.json', 9, [{ op: 'load', playlist: 'Metal' }, { op: 'next' }], {}),
];

// ---------------------------------------------------------------- the music bus low-pass and gains
Math.random = mulberry(1);
const bus = new m.GameAudio();
bus.start();
await bus.loaded;
ctx.currentTime = 12.5;
const f = bus.musicFilter, g = bus.musicGain.gain;
const lowpass = { type: f.type, frequency: f.frequency.value, Q: f.Q.value, gainAtStart: g.value };
bus.setVolumes(0.8, 0.3); lowpass.afterVolumes = g.value;
bus.setMusicStage(0.4, 900); lowpass.stage = { call: f.frequency.calls.at(-1), gain: g.value };
bus.setDuck(0.3); lowpass.ducked = g.value;
bus.setDuck(1); bus.resumeMusic(); lowpass.resume = { call: f.frequency.calls.at(-1), gain: g.value };

// ---------------------------------------------------------------- the jukebox score
const INSTR = ['kick', 'hit', 'bass', 'sub', 'chord', 'chug', 'pad', 'pluck', 'epiano', 'horn', 'leadNote', 'tom', 'crackle', 'riser'];
const P = m.Jukebox.prototype;
let log = null;
for (const k of INSTR) { const f0 = P[k]; P[k] = function (t, ...a) { log?.push([k, t - 0.1, ...a]); return f0.call(this, t, ...a); }; }
const jctx = { ...ctx, currentTime: 0 };
Math.random = mulberry(1);
const jb = new m.Jukebox(jctx, node());
const comp = { out: jb.out.gain.value, shaper: Array.from(jb.shaper.curve), oversample: jb.shaper.oversample };
function score(style, seed, maxSec) {
  jctx.currentTime = 0; log = []; lastTimeout = null;
  jb.play(seed, style);
  const st = { style, seed, trackName: jb.trackName, bpm: jb.bpm, root: jb.root, prog: jb.prog, lead: jb.lead, riff: jb.riff, arp: jb.arp, kickPat: jb.kickPat };
  while (jb.playing && jctx.currentTime < maxSec) { jctx.currentTime += 0.08; intervalFn(); }
  jb.stop();
  return { ...st, maxSec: Math.min(maxSec, 1e6), ended: lastTimeout?.ms ?? null, events: log };
}
const scores = [
  score('ska', 11, 1e9), score('house', 12, 1e9), score('metal', 13, 1e9), score('hiphop', 14, 1e9), score('chase', 15, 20),
  score('ska', 2023, 12), score('house', 7, 12), score('metal', 999, 12), score('hiphop', 0, 12),
];
log = null;

const commit = execSync('git rev-parse --short HEAD', { cwd: GAME }).toString().trim();
fs.writeFileSync(OUT, JSON.stringify({
  about: `U-77: the TS music (game/src/audio/Audio.ts and Jukebox.ts at ${commit}) recorded in Node by tools/audio_parity/jukebox_record.mjs: playlist.json parsing, the play queue through next / ended / error / setPlaylist / setSource (Math.random mulberry32; every playlist shuffled, patched into the bundle), the music bus low-pass and gains, the jukebox chain constants, and every instrument call of the jukebox score (t in seconds from the first beat).`,
  stations: m.PLAYLISTS, shuffleAll: m.SHUFFLE_ALL, playlist: PLAYLIST, parse, queue, lowpass, comp, scores,
}));
console.log(`${OUT}: ${(fs.statSync(OUT).size / 1024).toFixed(0)} KB, ${scores.reduce((s, x) => s + x.events.length, 0)} score events`);
