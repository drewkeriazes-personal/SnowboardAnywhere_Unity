#!/usr/bin/env node
// The recording booth for the rider's voice: serves index.html on this PC only and puts the takes Drew keeps in the game's
// voice folders (docs/dev/audio.md > The board's sounds and the rider's voice).
//
//   node tools/ride_sounds/booth/booth.mjs [--port 5190] [--no-open]

import fs from 'node:fs';
import { randomUUID } from 'node:crypto';
import http from 'node:http';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { SLOTS } from './takes.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const REPO = path.resolve(HERE, '../../..');
const AUDIO = path.join(REPO, 'unity/Assets/Game/Audio');
const RIDES = path.join(REPO, 'docs/compare/unity/audio/ride'); // the shipped ride, rendered by listen.py
const PAGE = { '/': ['index.html', 'text/html; charset=utf-8'], '/takes.mjs': ['takes.mjs', 'text/javascript; charset=utf-8'] };
const LARGEST = 8 << 20; // bytes: over a minute of voice

const IMPORT = { // as the board's recordings are imported
  take: `AudioImporter:
  externalObjects: {}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: 1
    quality: 1
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {}
  forceToMono: 1
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
`,
  folder: `folderAsset: yes
DefaultImporter:
  externalObjects: {}
`,
};

/** Unity's .meta beside an asset, before the asset, so an open Editor never makes its own; one that is there stays */
function meta(asset, kind) {
  if (fs.existsSync(asset + '.meta')) return;
  const guid = randomUUID().replaceAll('-', '');
  const end = '  userData: \n  assetBundleName: \n  assetBundleVariant: \n';
  fs.writeFileSync(`${asset}.meta`, `fileFormatVersion: 2\nguid: ${guid}\n${IMPORT[kind]}${end}`);
}

/** the game's own level for the rider's voice */
export function voiceLevel() {
  const quiet = /const double Quiet = ([\d.]+);/.exec(fs.readFileSync(path.join(AUDIO, 'Dsp/RiderVoice.cs'), 'utf8'));
  if (!quiet) throw new Error('RiderVoice.cs has no Quiet level: point voiceLevel at its new name');
  return Number(quiet[1]);
}

/** the request handler over a voice folder; `port` is the one it is reached on, `bin` where deleted takes go */
export function booth(voice, bin, port) {
  const takes = (slot) => {
    const dir = path.join(voice, slot);
    return fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => /\.(wav|ogg|mp3)$/i.test(f)).sort() : [];
  };
  const all = () => Object.fromEntries(SLOTS.map(({ slot }) => [slot, takes(slot)]));
  const answer = async (req, res) => {
    const say = (code, body, type = 'application/json') => {
      res.writeHead(code, { 'content-type': type, 'cache-control': 'no-store' });
      res.end(type === 'application/json' ? JSON.stringify(body) : body);
    };
    // only this page may write here: another site open in the browser can reach a local port too
    const mine = [`localhost:${port}`, `127.0.0.1:${port}`];
    const from = req.headers.origin;
    const ours = mine.includes(req.headers.host) && (!from || mine.some((h) => from === `http://${h}`));
    if (!ours) return say(403, { error: 'not this page' });
    const url = new URL(req.url, 'http://booth');
    const [page, type] = PAGE[url.pathname] ?? [];
    if (req.method === 'GET' && page) return say(200, fs.readFileSync(path.join(HERE, page)), type);
    if (req.method === 'GET' && url.pathname === '/takes') return say(200, all());
    if (req.method === 'GET' && url.pathname === '/level') return say(200, voiceLevel());
    const [root, slot, file] = url.pathname.split('/').slice(1).map(decodeURIComponent);
    if (req.method === 'GET' && root === 'ride' && SLOTS.some((s) => s.ride?.[0] === slot))
      return say(200, fs.readFileSync(path.join(RIDES, `${slot}.mp3`)), 'audio/mpeg');
    if (root !== 'take' || !SLOTS.some((s) => s.slot === slot)) return say(404, { error: 'no such thing here' });
    if (req.method === 'POST' && !file) {
      const parts = [];
      let size = 0;
      for await (const part of req) {
        if ((size += part.length) > LARGEST) return say(413, { error: 'too long a take' });
        parts.push(part);
      }
      const body = Buffer.concat(parts);
      if (body.toString('latin1', 0, 4) !== 'RIFF') return say(400, { error: 'not a WAV' });
      let n = 1;
      while (takes(slot).some((f) => path.parse(f).name === `${slot}-${n}`)) n++;
      const dir = path.join(voice, slot), take = path.join(dir, `${slot}-${n}.wav`);
      fs.mkdirSync(dir, { recursive: true });
      meta(voice, 'folder');
      meta(dir, 'folder');
      meta(take, 'take');
      fs.writeFileSync(take, body);
      return say(200, all());
    }
    if (!takes(slot).includes(file)) return say(404, { error: 'no such take' });
    const full = path.join(voice, slot, file);
    if (req.method === 'GET') return say(200, fs.readFileSync(full), 'audio/' + path.extname(file).slice(1));
    if (req.method === 'DELETE') {
      fs.mkdirSync(bin, { recursive: true });
      fs.renameSync(full, path.join(bin, `${Date.now()}-${file}`));
      fs.rmSync(full + '.meta', { force: true });
      for (const dir of [path.dirname(full), voice]) { // git keeps no empty folder, so its .meta would be left alone
        if (fs.readdirSync(dir).length) break;
        fs.rmdirSync(dir);
        fs.rmSync(dir + '.meta', { force: true });
      }
      return say(200, all());
    }
    return say(405, { error: 'no' });
  };
  return (req, res) => answer(req, res).catch((e) => { // one bad request never closes the booth
    console.error(e);
    if (!res.headersSent) res.writeHead(500, { 'content-type': 'application/json' });
    res.end(JSON.stringify({ error: e.message }));
  });
}

function main() {
  const args = process.argv.slice(2);
  const port = args.includes('--port') ? Number(args[args.indexOf('--port') + 1]) : 5190;
  const voice = path.join(AUDIO, 'Resources/RideSounds/voice'), bin = path.join(REPO, 'raw/voice-booth');
  const server = http.createServer(booth(voice, bin, port));
  server.on('error', (e) => {
    const taken = `Port ${port} is taken: the booth may be open already. If not, add --port ${port + 1}.`;
    console.error(e.code === 'EADDRINUSE' ? taken : e.message);
    process.exit(1);
  });
  server.listen(port, '127.0.0.1', () => {
    const url = `http://localhost:${port}/`;
    console.log(`The booth is open: ${url}\nTakes go in ${voice}\nDeleted ones go in ${bin}\nCtrl+C closes it.`);
    if (args.includes('--no-open')) return;
    const [cmd, ...rest] = { win32: ['cmd', '/c', 'start', '', url], darwin: ['open', url] }[process.platform] ?? ['xdg-open', url];
    spawn(cmd, rest, { stdio: 'ignore', detached: true }).on('error', () => {}).unref();
  });
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
