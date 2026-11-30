#!/usr/bin/env node
// U-78: write the desktop game's Firebase client config from the TS game's web config.
//
//   node tools/firebase_config.mjs [<TS game/.env.local>] [--key <desktop API key>]
//
// Reads VITE_FIREBASE_API_KEY and VITE_FIREBASE_PROJECT_ID (default file:
// C:\Users\Drew\git\SnowboardAnywhere\game\.env.local) and writes
// unity/Assets/Game/Accounts/Resources/SnowboardAnywhere/firebase.json, which unity/.gitignore keeps out of git.
// The TS browser key only answers requests from the web game's sites, so with it the file also gets
// "referer": "http://localhost/" (the desktop game sends that header). --key <key> uses a desktop key
// instead (no website restriction, APIs limited to Identity Toolkit and Token Service) and drops the referer.
// Public client values, not secrets; still never committed. No dependencies; Node 18+.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const args = process.argv.slice(2);
const k = args.indexOf('--key');
const desktopKey = k >= 0 ? args.splice(k, 2)[1] : null;
const envPath = args[0] ?? 'C:\\Users\\Drew\\git\\SnowboardAnywhere\\game\\.env.local';

const env = {};
for (const line of fs.readFileSync(envPath, 'utf8').split(/\r?\n/)) {
  const m = /^\s*([A-Z0-9_]+)\s*=\s*(.*?)\s*$/.exec(line);
  if (m) env[m[1]] = m[2];
}
const projectId = env.VITE_FIREBASE_PROJECT_ID;
const apiKey = desktopKey ?? env.VITE_FIREBASE_API_KEY;
if (!projectId || !apiKey) {
  console.error(`firebase_config: ${envPath} has no VITE_FIREBASE_PROJECT_ID or VITE_FIREBASE_API_KEY`);
  process.exit(1);
}
const config = desktopKey ? { apiKey, projectId } : { apiKey, projectId, referer: 'http://localhost/' };
const out = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'unity', 'Assets', 'Game', 'Accounts', 'Resources', 'SnowboardAnywhere', 'firebase.json');
fs.writeFileSync(out, JSON.stringify(config, null, 2) + '\n');
console.log(`firebase_config: wrote ${out} (project ${projectId}, ${desktopKey ? 'desktop key' : 'browser key with referer'})`);
