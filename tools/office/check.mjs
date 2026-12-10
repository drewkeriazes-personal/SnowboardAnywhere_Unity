#!/usr/bin/env node
// Gate 1 of the agent team (docs/dev/agent-team.md): the mechanical checks, run by the lead in a card's worktree
// before the gatekeeper sees the change, so no agent can claim a pass the script did not see.
//
//   node tools/office/check.mjs <issue>        (cwd: the card's worktree, the author's work committed)
//
// Repo rules, `dotnet test` on each test project compiling a changed file, tools tests, and tools/unity_tests.mjs for any
// change under unity/ (one Unity run at a time across sessions). Log: office/jobs/<issue>/check.log in the main
// checkout. Exit 1 on any failure.

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const UNITY_LOCK_WAIT_MS = 90 * 60 * 1000; // a cold worktree's first Unity import can take most of an hour
const UNITY_LOCK_STALE_MS = 3 * 60 * 60 * 1000;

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

function sleep(ms) {
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
}

// mkdir is atomic, so the first session to make the folder holds the lock; a lock older than the stale age is taken over.
function withUnityLock(lockDir, fn) {
  const start = Date.now();
  for (;;) {
    try {
      fs.mkdirSync(lockDir);
      break;
    } catch {
      const age = Date.now() - (fs.statSync(lockDir, { throwIfNoEntry: false })?.mtimeMs ?? Date.now());
      if (age > UNITY_LOCK_STALE_MS) fs.rmSync(lockDir, { recursive: true, force: true });
      else if (Date.now() - start > UNITY_LOCK_WAIT_MS) return { status: 1, stdout: '', stderr: `still locked: ${lockDir}` };
      else sleep(30_000);
    }
  }
  try {
    return fn();
  } finally {
    fs.rmSync(lockDir, { recursive: true, force: true });
  }
}

function main(issue) {
  const run = (cmd, args) => spawnSync(cmd, args, { encoding: 'utf8', maxBuffer: 64 << 20 });
  const git = (...args) => run('git', args).stdout.trim();
  const repo = git('rev-parse', '--show-toplevel');
  const mainCheckout = path.dirname(path.resolve(repo, git('rev-parse', '--git-common-dir')));
  const jobDir = path.join(mainCheckout, 'office', 'jobs', issue);
  fs.mkdirSync(jobDir, { recursive: true });

  const log = [`check ${issue} at ${git('rev-parse', '--short', 'HEAD')} on ${git('branch', '--show-current')}`];
  let fails = 0;
  const record = (name, cmd, args, r) => {
    const ok = r.status === 0;
    if (!ok) fails++;
    log.push(`\n## ${ok ? 'PASS' : 'FAIL'} ${name}\n$ ${[cmd, ...args].join(' ')}\n${(r.stdout ?? '') + (r.stderr ?? '')}`.trimEnd());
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
