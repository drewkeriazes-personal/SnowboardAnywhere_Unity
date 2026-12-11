#!/usr/bin/env node
// The game's copy of MapPacker's contract/pack-contract.json: the values a pack and the game must agree on
// (MapPacker's docs/pack-format.md > Contract). MapPacker's file is the source; this copies it, byte for byte.
//
//   node tools/sync_contract.mjs              copy it from MapPacker's main on GitHub
//   node tools/sync_contract.mjs --from [p]   copy it from a MapPacker checkout (default: SBA_MAPPACKER, else
//                                             ~/git/MapPacker-SnowboardAnywhere), to pair a game PR with a MapPacker
//                                             PR before either lands
//   node tools/sync_contract.mjs --check      exit 1 when the copy differs from the source (as JSON)
//
// CI's check is the dotnet test PackContractTests.CopyMatchesMapPackerMain. reads.json beside the copy is this
// repo's own file (the formats the reader accepts): never written here. No dependencies; Node 18+.

import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const OURS = path.join(REPO, 'unity', 'Assets', 'StreamingAssets', 'pack', 'contract.json');
const REL = 'contract/pack-contract.json';
const MAIN_URL = `https://raw.githubusercontent.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere/main/${REL}`;

async function source(args) {
  const i = args.indexOf('--from');
  if (i < 0) {
    const r = await fetch(MAIN_URL);
    if (!r.ok) throw new Error(`${MAIN_URL}: HTTP ${r.status}`);
    return { text: await r.text(), where: MAIN_URL };
  }
  const next = args[i + 1];
  const dir = next && !next.startsWith('--') ? next
    : process.env.SBA_MAPPACKER || path.join(os.homedir(), 'git', 'MapPacker-SnowboardAnywhere');
  const p = fs.statSync(dir).isDirectory() ? path.join(dir, ...REL.split('/')) : dir;
  return { text: fs.readFileSync(p, 'utf8'), where: p };
}

const args = process.argv.slice(2);
const { text, where } = await source(args);
const rel = path.relative(REPO, OURS).replaceAll('\\', '/');
if (args.includes('--check')) {
  const same = JSON.stringify(JSON.parse(text)) === JSON.stringify(JSON.parse(fs.readFileSync(OURS, 'utf8')));
  console.log(same ? `ok: ${rel} matches ${where}` : `${rel} differs from ${where}: run node tools/sync_contract.mjs and commit the copy`);
  process.exitCode = same ? 0 : 1;
} else {
  JSON.parse(text); // refuse a file that is not JSON
  fs.mkdirSync(path.dirname(OURS), { recursive: true });
  fs.writeFileSync(OURS, text);
  console.log(`${rel} <- ${where}`);
}
