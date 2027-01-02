#!/usr/bin/env node
// The recording booth for the rider's voice: serves index.html on this PC only and puts the takes Drew keeps in the game's
// voice folders (docs/dev/audio.md > The board's sounds and the rider's voice).
//
//   node tools/ride_sounds/booth/booth.mjs [--port 5190] [--no-open]

import fs from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { SLOTS } from './takes.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const VOICE = path.resolve(HERE, '../../../unity/Assets/Game/Audio/Resources/RideSounds/voice');
const PAGE = { '/': ['index.html', 'text/html; charset=utf-8'], '/takes.mjs': ['takes.mjs', 'text/javascript; charset=utf-8'] };
const LARGEST = 8 << 20; // bytes: over a minute of voice

/** the request handler over a voice folder; `port` is the one it is reached on */
export function booth(voice, port) {
  const takes = (slot) => {
    const dir = path.join(voice, slot);
    return fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => /\.(wav|ogg|mp3)$/i.test(f)).sort() : [];
  };
  const all = () => Object.fromEntries(SLOTS.map(({ slot }) => [slot, takes(slot)]));
  return async (req, res) => {
    const say = (code, body, type = 'application/json') => {
      res.writeHead(code, { 'content-type': type, 'cache-control': 'no-store' });
      res.end(type === 'application/json' ? JSON.stringify(body) : body);
    };
    // only this page may write here: another site open in the browser can reach a local port too
    const mine = [`localhost:${port}`, `127.0.0.1:${port}`];
    const from = req.headers.origin;
    if (!mine.includes(req.headers.host) || (from && !mine.some((h) => from === `http://${h}`))) return say(403, { error: 'not this page' });
    const url = new URL(req.url, `http://${req.headers.host}`);
    if (req.method === 'GET' && PAGE[url.pathname]) return say(200, fs.readFileSync(path.join(HERE, PAGE[url.pathname][0])), PAGE[url.pathname][1]);
    if (req.method === 'GET' && url.pathname === '/takes') return say(200, all());
    const [, root, slot, file] = url.pathname.split('/');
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
      fs.mkdirSync(path.join(voice, slot), { recursive: true });
      fs.writeFileSync(path.join(voice, slot, `${slot}-${n}.wav`), body);
      return say(200, all());
    }
    if (!takes(slot).includes(file)) return say(404, { error: 'no such take' });
    const full = path.join(voice, slot, file);
    if (req.method === 'GET') return say(200, fs.readFileSync(full), 'audio/' + path.extname(file).slice(1));
    if (req.method === 'DELETE') {
      fs.rmSync(full);
      fs.rmSync(full + '.meta', { force: true });
      return say(200, all());
    }
    return say(405, { error: 'no' });
  };
}

function main() {
  const args = process.argv.slice(2);
  const port = Number(args[args.indexOf('--port') + 1] || 0) || 5190;
  http.createServer(booth(VOICE, port)).listen(port, '127.0.0.1', () => {
    const url = `http://localhost:${port}/`;
    console.log(`The booth is open: ${url}\nTakes go in ${VOICE}\nCtrl+C closes it.`);
    if (args.includes('--no-open')) return;
    const [cmd, ...rest] = { win32: ['cmd', '/c', 'start', '', url], darwin: ['open', url] }[process.platform] ?? ['xdg-open', url];
    spawn(cmd, rest, { stdio: 'ignore', detached: true }).on('error', () => {}).unref();
  });
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
