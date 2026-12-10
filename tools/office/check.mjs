#!/usr/bin/env node
// Gate 1 of the agent team (docs/dev/agent-team.md): the mechanical checks, run by the lead in a card's worktree
// before the gatekeeper sees the change, so no agent can claim a pass the script did not see.
//
//   node tools/office/check.mjs <issue>        (cwd: the card's worktree, the author's work committed)
//
// Repo rules, `dotnet test` on each test project compiling a changed file, tools tests, and tools/unity_tests.mjs for any
// change under unity/ (one Unity run at a time across sessions), all with the packs set (packEnv). Log:
// office/jobs/<issue>/check.log in the main checkout. Exit 1 on any failure.

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const UNITY_LOCK_WAIT_MS = 90 * 60 * 1000; // a cold worktree's first Unity import can take most of an hour
const UNITY_LOCK_EMPTY_MS = 60 * 1000;

// Every folder a .csproj compiles from: its own folder plus its Compile includes, then its project references'.
function sourceRoots(repo, csproj, seen = new Set()) {
  if (seen.has(csproj) || !fs.existsSync(csproj)) return [];
  seen.add(csproj);
  const dir = path.dirname(csproj);
  const roots = [dir];
  for (const [, kind, inc] of fs.readFileSync(csproj, 'utf8').matchAll(/<(Compile|ProjectReference) Include="([^"]+)"/g)) {
    const target = path.resolve(dir, inc.replace(/\\/g, '/'));
    if (kind === 'ProjectReference') roots.push(...sourceRoots(repo, target, seen));
    else roots.push(target.split('*')[0]);
  }
  return roots.map((r) => path.relative(repo, r).replace(/\\/g, '/'));
}

/** Which checks a list of changed repo paths needs: dotnet test projects, the tools tests, the Unity tests. */
export function testsFor(repo, changed) {
  const under = (f, root) => f === root || f.startsWith(`${root.replace(/\/$/, '')}/`);
  const dotnet = fs.readdirSync(path.join(repo, 'dotnet')).filter((d) => d.endsWith('.Tests')).filter((d) => {
    const roots = sourceRoots(repo, path.join(repo, 'dotnet', d, `${d}.csproj`));
    return changed.some((f) => roots.some((r) => under(f, r)));
  });
  return {
    dotnet,
    tools: changed.some((f) => /^tools\/.*\.(py|mjs)$/.test(f)),
    unity: changed.filter((f) => f.startsWith('unity/')),
  };
}

/**
 * The pack paths the tests run with: SBA_PACKS, else packs/ beside the main checkout (docs/dev/testing.md), and
 * SBA_SYNTH_PACK, else its synth/. A worktree has no packs/ of its own, so without these the pack-backed parity tests
 * skip and the suite still passes. `missing` lists the pack folders those tests need that have no meta.json.
 */
export function packEnv(env, mainCheckout) {
  const packs = env.SBA_PACKS || path.join(path.dirname(mainCheckout), 'packs');
  const synth = env.SBA_SYNTH_PACK || path.join(packs, 'synth');
  const missing = [synth, path.join(packs, 'vail')].filter((d) => !fs.existsSync(path.join(d, 'meta.json')));
  return { SBA_PACKS: packs, SBA_SYNTH_PACK: synth, missing };
}

/**
 * Tests a run skipped: dotnet's `Skipped: N` summed over suites, plus the total line of tools/unity_tests.mjs
 * (`N tests: p passed, f failed, s skipped`). Its per-assembly lines repeat those skips, so they are not counted.
 */
export function skippedCount(out) {
  const dotnet = [...out.matchAll(/Skipped:\s*(\d+)/g)];
  const unity = [...out.matchAll(/\d+ tests: \d+ passed, \d+ failed, (\d+) skipped/g)];
  return [...dotnet, ...unity].reduce((n, m) => n + Number(m[1]), 0);
}

/** Missing packs fail gate 1 only when a pack-backed suite (dotnet or Unity) would run and silently skip. */
export const packsFail = (missing, tests) => missing.length > 0 && (tests.dotnet.length > 0 || tests.unity.length > 0);

function sleep(ms) {
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
}

const readOwner = (lockDir) => {
  try {
    return Number(fs.readFileSync(path.join(lockDir, 'pid'), 'utf8')) || undefined;
  } catch {
    return undefined;
  }
};
const isAlive = (pid) => {
  try {
    process.kill(pid, 0);
    return true;
  } catch (e) {
    return e.code === 'EPERM';
  }
};

// A lock is stale only when its owner process is gone, so a long Unity run is never taken over. A folder with no pid
// file yet is a lock being made, unless it is older than a minute (its owner died between mkdir and the write).
function staleOwner(lockDir) {
  const owner = readOwner(lockDir);
  if (owner !== undefined) return isAlive(owner) ? undefined : owner;
  const made = fs.statSync(lockDir, { throwIfNoEntry: false })?.mtimeMs ?? Date.now();
  return Date.now() - made > UNITY_LOCK_EMPTY_MS ? 0 : undefined;
}

// Moves a stale lock aside by an atomic rename, so only one session can move a given folder. If what got moved is not
// the dead owner's (another session took over first and made a fresh lock), it goes back.
function takeOver(lockDir, dead) {
  const aside = `${lockDir}.stale-${process.pid}-${Date.now()}`;
  try {
    fs.renameSync(lockDir, aside);
  } catch {
    return; // another session moved it first
  }
  const moved = readOwner(aside);
  if (moved !== undefined && moved !== dead && isAlive(moved)) {
    try {
      fs.renameSync(aside, lockDir);
      return;
    } catch {
      // lockDir was made again meanwhile; the live owner's run goes on, its release finds no lock
    }
  }
  fs.rmSync(aside, { recursive: true, force: true });
}

/** Runs fn holding the machine-wide Unity lock: mkdir is atomic, so the first session to make lockDir owns it. */
export function withUnityLock(lockDir, fn, waitMs = UNITY_LOCK_WAIT_MS, pollMs = 30_000) {
  const start = Date.now();
  for (;;) {
    try {
      fs.mkdirSync(lockDir);
      fs.writeFileSync(path.join(lockDir, 'pid'), String(process.pid));
      break;
    } catch (e) {
      if (e.code !== 'EEXIST') throw e;
      const dead = staleOwner(lockDir);
      if (dead !== undefined) {
        takeOver(lockDir, dead);
        continue;
      }
      if (Date.now() - start >= waitMs) {
        return { status: 1, stdout: '', stderr: `still locked by pid ${readOwner(lockDir)}: ${lockDir}` };
      }
      sleep(pollMs);
    }
  }
  try {
    return fn();
  } finally {
    if (readOwner(lockDir) === process.pid) fs.rmSync(lockDir, { recursive: true, force: true });
  }
}

function main(issue) {
  const env = { ...process.env };
  const run = (cmd, args) => spawnSync(cmd, args, { encoding: 'utf8', maxBuffer: 64 << 20, env });
  const git = (...args) => run('git', args).stdout.trim();
  const repo = git('rev-parse', '--show-toplevel');
  const mainCheckout = path.dirname(path.resolve(repo, git('rev-parse', '--git-common-dir')));
  const jobDir = path.join(mainCheckout, 'office', 'jobs', issue);
  fs.mkdirSync(jobDir, { recursive: true });
  const { missing, ...packs } = packEnv(process.env, mainCheckout);
  Object.assign(env, packs);

  const log = [`check ${issue} at ${git('rev-parse', '--short', 'HEAD')} on ${git('branch', '--show-current')}`];
  log.push(`packs: SBA_PACKS=${packs.SBA_PACKS} SBA_SYNTH_PACK=${packs.SBA_SYNTH_PACK}`);
  let fails = 0;
  const record = (name, cmd, args, r) => {
    const ok = r.status === 0;
    if (!ok) fails++;
    const out = (r.stdout ?? '') + (r.stderr ?? '');
    const skipped = skippedCount(out);
    const head = `${ok ? 'PASS' : 'FAIL'} ${name}${skipped ? ` (SKIPPED ${skipped}: read why before trusting the pass)` : ''}`;
    log.push(`\n## ${head}\n$ ${[cmd, ...args].join(' ')}\n${out}`.trimEnd());
  };
  const step = (name, cmd, args) => record(name, cmd, args, run(cmd, args));

  const dirty = git('status', '--porcelain');
  if (dirty) {
    fails++;
    log.push(`\n## FAIL clean tree\nCommit the author's work first so the checks and the gatekeeper see the same diff:\n${dirty}`);
  }
  const changed = git('diff', '--name-only', 'origin/main...HEAD').split('\n').filter(Boolean);
  log.push(`\nchanged (${changed.length}): ${changed.join(', ') || 'none'}`);

  step('repo rules', 'python', ['tools/ci/repo_rules.py', '--base', 'origin/main', '--head', 'HEAD']);
  const tests = testsFor(repo, changed);
  if (packsFail(missing, tests)) {
    fails++;
    log.push(`\n## FAIL packs\nThe pack-backed tests would skip and pass: no meta.json in ${missing.join(', ')}. Set SBA_PACKS.`);
  }
  for (const d of tests.dotnet) step(`dotnet test ${d}`, 'dotnet', ['test', path.join('dotnet', d), '--configuration', 'Release']);
  if (tests.tools) step('tools tests', 'python', ['-m', 'unittest', 'discover', '-s', 'tools', '-p', 'test_*.py']);
  if (tests.unity.length) {
    const args = ['tools/unity_tests.mjs'];
    record('Unity tests', 'node', args, withUnityLock(path.join(mainCheckout, 'office', 'unity.lock'), () => run('node', args)));
  }

  log.push(`\ncheck ${issue}: ${fails ? `FAIL (${fails})` : 'PASS'}`);
  const text = log.join('\n');
  fs.writeFileSync(path.join(jobDir, 'check.log'), `${text}\n`);
  console.log(text.length > 6000 ? `${text.slice(0, 1500)}\n...\n${text.slice(-3000)}` : text);
  console.log(`log: ${path.join(jobDir, 'check.log')}`);
  return fails ? 1 : 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const issue = process.argv[2];
  if (!/^\d+$/.test(issue ?? '')) {
    console.error('usage: node tools/office/check.mjs <issue number>');
    process.exit(2);
  }
  process.exit(main(issue));
}
