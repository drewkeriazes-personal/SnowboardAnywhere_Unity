#!/usr/bin/env node
// Seed a new worktree's unity/Library with a copy of the main checkout's, so its first Unity run reimports only what
// differs instead of the whole project (an empty Library imports everything before the first test can start).
//
//   node tools/seed_library.mjs <worktree> [--from <checkout>]
//
// Copies, never links: a junction would let `git worktree remove` or Unity in one checkout write into the other's cache.
// Skips when the worktree already has a Library, the source has none, or the source's Editor is open (Temp/UnityLockfile:
// its database may be mid-write). The source defaults to the main checkout of this repo. No dependencies; Node 18+.

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const args = process.argv.slice(2);
const k = args.indexOf('--from');
const from = k >= 0 ? args.splice(k, 2)[1] : null;
if (args.length !== 1 || args[0].startsWith('-')) {
  console.error('usage: node tools/seed_library.mjs <worktree> [--from <checkout>]');
  process.exit(2);
}

const here = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const common = spawnSync('git', ['-C', here, 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8' });
const main = path.resolve(from ?? path.dirname(common.stdout.trim()));
const src = path.join(main, 'unity', 'Library');
const dst = path.join(path.resolve(args[0]), 'unity', 'Library');

const skip = why => { console.log(`seed_library: not seeded, ${why}`); process.exit(0); };
if (path.resolve(src) === path.resolve(dst)) skip('the worktree is the source checkout');
if (fs.existsSync(dst) && fs.readdirSync(dst).length) skip(`${dst} already exists`);
if (!fs.existsSync(src)) skip(`${src} has no Library; the first Unity run imports the project`);
if (fs.existsSync(path.join(main, 'unity', 'Temp', 'UnityLockfile'))) {
  skip(`the Editor is open on ${main}; the first Unity run imports the project`);
}

const t0 = Date.now();
const r = process.platform === 'win32'
  // robocopy exit codes under 8 mean success (1: files copied); lock files stay behind
  ? spawnSync('robocopy', [src, dst, '/E', '/MT:16', '/R:1', '/W:1', '/NFL', '/NDL', '/NJH', '/NJS', '/NP', '/XF', '*-lock', '*.lock'],
    { stdio: 'inherit' })
  // src/. copies into dst; cp -R src dst would make dst/Library when dst is an empty folder
  : (fs.mkdirSync(dst, { recursive: true }), spawnSync('cp', ['-R', `${src}/.`, dst], { stdio: 'inherit' }));
const ok = process.platform === 'win32' ? r.status !== null && r.status < 8 : r.status === 0;
if (!ok) {
  console.error(`seed_library: the copy failed (exit ${r.status}); removing the partial Library`);
  fs.rmSync(dst, { recursive: true, force: true });
  process.exit(1);
}
console.log(`seed_library: ${dst} seeded from ${main} in ${Math.round((Date.now() - t0) / 1000)}s`);
