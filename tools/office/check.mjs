#!/usr/bin/env node
// Build X's check script (docs/BOARD.md rule 2): run in the card's checkout before the PR opens, so the PR quotes a
// pass the script saw, not one a session claims.
//
//   node tools/office/check.mjs <issue>        (cwd: the card's checkout, the work committed)
//
// Only what CI can't run: `dotnet test` with the packs (packEnv) on each test project compiling a changed file, and
// tools/unity_tests.mjs for any change under unity/ (which waits for one of the machine's Unity slots, tools/unity_lock.mjs).
// Repo rules and tools tests are CI's (checks.yml). Log: office/check.log in the checkout it runs in (gitignored), so a run
// never writes outside its own worktree. A pass is not rerun on the same commit: delete the log to force one. Exit 1 on any
// failure.

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';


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

/** Which suites a list of changed repo paths needs: dotnet test projects and the Unity tests. */
export function testsFor(repo, changed) {
  const under = (f, root) => f === root || f.startsWith(`${root.replace(/\/$/, '')}/`);
  const dotnet = fs.readdirSync(path.join(repo, 'dotnet')).filter((d) => d.endsWith('.Tests')).filter((d) => {
    const roots = sourceRoots(repo, path.join(repo, 'dotnet', d, `${d}.csproj`));
    return changed.some((f) => roots.some((r) => under(f, r)));
  });
  return { dotnet, unity: changed.filter((f) => f.startsWith('unity/')) };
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

/** Missing packs fail the check only when a pack-backed suite (dotnet or Unity) would run and silently skip. */
export const packsFail = (missing, tests) => missing.length > 0 && (tests.dotnet.length > 0 || tests.unity.length > 0);

/** Whether a check log records a pass at this commit: its first line names the commit, its last the result. */
export function passedAt(logText, sha) {
  const lines = logText.trim().split('\n');
  return lines[0].split(' ').includes(sha) && / PASS$/.test(lines[lines.length - 1]);
}

function main(issue) {
  const env = { ...process.env };
  const run = (cmd, args) => spawnSync(cmd, args, { encoding: 'utf8', maxBuffer: 64 << 20, env });
  const git = (...args) => run('git', args).stdout.trim();
  const repo = git('rev-parse', '--show-toplevel');
  const mainCheckout = path.dirname(path.resolve(repo, git('rev-parse', '--git-common-dir')));
  const logFile = path.join(repo, 'office', 'check.log');
  const sha = git('rev-parse', '--short', 'HEAD');
  const dirty = git('status', '--porcelain');
  if (!dirty && fs.existsSync(logFile) && passedAt(fs.readFileSync(logFile, 'utf8'), sha)) {
    console.log(`check ${issue}: PASS (already passed at ${sha}, not rerun)\nlog: ${logFile}`);
    return 0;
  }
  const { missing, ...packs } = packEnv(process.env, mainCheckout);
  Object.assign(env, packs);

  const log = [`check ${issue} at ${sha} on ${git('branch', '--show-current')}`];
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

  if (dirty) {
    fails++;
    log.push(`\n## FAIL clean tree\nCommit the work first so the checks see the PR's diff:\n${dirty}`);
  }
  const changed = git('diff', '--name-only', 'origin/main...HEAD').split('\n').filter(Boolean);
  log.push(`\nchanged (${changed.length}): ${changed.join(', ') || 'none'}`);

  const tests = testsFor(repo, changed);
  if (packsFail(missing, tests)) {
    fails++;
    log.push(`\n## FAIL packs\nThe pack-backed tests would skip and pass: no meta.json in ${missing.join(', ')}. Set SBA_PACKS.`);
  }
  for (const d of tests.dotnet) step(`dotnet test ${d}`, 'dotnet', ['test', path.join('dotnet', d), '--configuration', 'Release']);
  if (tests.unity.length) {
    const args = ['tools/unity_tests.mjs'];
    record('Unity tests', 'node', args, run('node', args));
  }

  log.push(`\ncheck ${issue}: ${fails ? `FAIL (${fails})` : 'PASS'}`);
  const text = log.join('\n');
  fs.mkdirSync(path.dirname(logFile), { recursive: true });
  fs.writeFileSync(logFile, `${text}\n`);
  console.log(text.length > 6000 ? `${text.slice(0, 1500)}\n...\n${text.slice(-3000)}` : text);
  console.log(`log: ${logFile}`);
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
