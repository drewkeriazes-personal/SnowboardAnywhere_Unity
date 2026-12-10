#!/usr/bin/env node
// Gate 1 of the agent team (docs/dev/agent-team.md): the mechanical checks, run by the lead in a card's worktree
// before the gatekeeper sees the change, so no agent can claim a pass the script did not see.
//
//   node tools/office/check.mjs <issue>        (cwd: the card's worktree, the author's work committed)
//
// Runs the repo rules on origin/main...HEAD, `dotnet test` on every test project that compiles a changed file, and the
// tools tests when a tools/*.py changed. Unity-only changes are listed for tools/unity_tests.mjs, which needs the
// Editor closed and a license, so the lead runs it. Writes the log to office/jobs/<issue>/check.log in the main
// checkout and exits 1 on any failure.

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const issue = process.argv[2];
if (!/^\d+$/.test(issue ?? '')) {
  console.error('usage: node tools/office/check.mjs <issue number>');
  process.exit(2);
}

const run = (cmd, args) => spawnSync(cmd, args, { encoding: 'utf8', maxBuffer: 64 << 20 });
const git = (...args) => run('git', args).stdout.trim();
const repo = git('rev-parse', '--show-toplevel');
const mainCheckout = path.dirname(path.resolve(repo, git('rev-parse', '--git-common-dir')));
const jobDir = path.join(mainCheckout, 'office', 'jobs', issue);
fs.mkdirSync(jobDir, { recursive: true });

const log = [`check ${issue} at ${git('rev-parse', '--short', 'HEAD')} on ${git('branch', '--show-current')}`];
let fails = 0;
function step(name, cmd, args) {
  const r = run(cmd, args);
  const ok = r.status === 0;
  if (!ok) fails++;
  log.push(`\n## ${ok ? 'PASS' : 'FAIL'} ${name}\n$ ${[cmd, ...args].join(' ')}\n${(r.stdout ?? '') + (r.stderr ?? '')}`.trimEnd());
}

const dirty = git('status', '--porcelain');
if (dirty) {
  fails++;
  log.push(`\n## FAIL clean tree\nCommit the author's work first so the checks and the gatekeeper see the same diff:\n${dirty}`);
}
const changed = git('diff', '--name-only', 'origin/main...HEAD').split('\n').filter(Boolean);
log.push(`\nchanged (${changed.length}): ${changed.join(', ') || 'none'}`);

step('repo rules', 'python', ['tools/ci/repo_rules.py', '--base', 'origin/main', '--head', 'HEAD']);

// Every folder a .csproj compiles from: its own folder plus its Compile includes, then its project references'.
function sourceRoots(csproj, seen = new Set()) {
  if (seen.has(csproj) || !fs.existsSync(csproj)) return [];
  seen.add(csproj);
  const dir = path.dirname(csproj);
  const roots = [dir];
  for (const [, kind, inc] of fs.readFileSync(csproj, 'utf8').matchAll(/<(Compile|ProjectReference) Include="([^"]+)"/g)) {
    const target = path.resolve(dir, inc.replace(/\\/g, '/'));
    if (kind === 'ProjectReference') roots.push(...sourceRoots(target, seen));
    else roots.push(target.split('*')[0]);
  }
  return roots.map((r) => path.relative(repo, r).replace(/\\/g, '/'));
}
const under = (f, root) => f === root || f.startsWith(`${root.replace(/\/$/, '')}/`);
const covered = new Set();
for (const d of fs.readdirSync(path.join(repo, 'dotnet')).filter((n) => n.endsWith('.Tests'))) {
  const roots = sourceRoots(path.join(repo, 'dotnet', d, `${d}.csproj`));
  const hits = changed.filter((f) => roots.some((r) => under(f, r)));
  if (!hits.length) continue;
  hits.forEach((f) => covered.add(f));
  step(`dotnet test ${d}`, 'dotnet', ['test', path.join('dotnet', d), '--configuration', 'Release']);
}

if (changed.some((f) => /^tools\/[^/]+\.py$/.test(f))) {
  step('tools tests', 'python', ['-m', 'unittest', 'discover', '-s', 'tools', '-p', 'test_*.py']);
}
const unityOnly = changed.filter((f) => /^unity\/.*\.cs$/.test(f) && !covered.has(f));
if (unityOnly.length) log.push(`\n## NOTE Unity code changed; the lead runs node tools/unity_tests.mjs: ${unityOnly.join(', ')}`);

log.push(`\ncheck ${issue}: ${fails ? `FAIL (${fails})` : 'PASS'}`);
const text = log.join('\n');
fs.writeFileSync(path.join(jobDir, 'check.log'), `${text}\n`);
console.log(text.length > 6000 ? `${text.slice(0, 1500)}\n...\n${text.slice(-3000)}` : text);
console.log(`log: ${path.join(jobDir, 'check.log')}`);
process.exit(fails ? 1 : 0);
