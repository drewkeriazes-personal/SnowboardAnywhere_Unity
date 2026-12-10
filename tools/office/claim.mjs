#!/usr/bin/env node
// Claims the next free Ready card (not human-only or pair) for a lead session, safe with several sessions at once (docs/dev/agent-team.md).
//
//   node tools/office/claim.mjs next [--max 3] [--dry-run]     (cwd: the main checkout)
//   node tools/office/claim.mjs <issue>                        claim that card
//
// The claim is a push of a commit unique to this session to issue-<n>-office: GitHub takes the first, and a second
// session's push is not a fast-forward, so it is rejected and that session tries the next card. Prints the claim as
// JSON ({issue, title, branch, worktree}). Exit 3: nothing free, or the WIP limit of the team's cards in progress is hit.

import crypto from 'node:crypto';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const REPO = 'drewkeriazes-personal/SnowboardAnywhere_Unity';
const run = (cmd, args) => spawnSync(cmd, args, { encoding: 'utf8' });
const out = (cmd, args) => {
  const r = run(cmd, args);
  if (r.status !== 0) throw new Error(`${cmd} ${args.join(' ')}: ${r.stderr.trim()}`);
  return r.stdout.trim();
};
const gh = (...args) => out('gh', args);
const git = (...args) => out('git', args);
const OPT_OUT = ['human-only', 'pair'];
const issues = (label) => JSON.parse(gh('issue', 'list', '-R', REPO, '--state', 'open', '--label', label,
  '--json', 'number,title,labels', '--limit', '200'))
  .filter((c) => !c.labels.some((l) => OPT_OUT.includes(l.name))).sort((a, b) => a.number - b.number);

const args = process.argv.slice(2);
const opt = (name, dflt) => (args.includes(name) ? args[args.indexOf(name) + 1] : dflt);
const target = args[0];
if (!target || !(target === 'next' || /^\d+$/.test(target))) {
  console.error('usage: node tools/office/claim.mjs next|<issue> [--max 3] [--dry-run]');
  process.exit(2);
}

const main = git('rev-parse', '--show-toplevel');
git('fetch', '-q', 'origin', 'main');
const heads = git('ls-remote', '--heads', 'origin').split('\n');
const numbers = (re) => new Set(heads.map((l) => l.match(re)?.[1]).filter(Boolean).map(Number));
const taken = numbers(/refs\/heads\/issue-(\d+)-/);
const teamBranches = numbers(/refs\/heads\/issue-(\d+)-office$/);

let candidates;
if (target === 'next') {
  const inFlight = issues('status: in progress').filter((c) => teamBranches.has(c.number)).length;
  const max = Number(opt('--max', 3));
  if (inFlight >= max) {
    console.log(`WIP limit: ${inFlight} of the team's cards in progress (max ${max}). Review or merge some first.`);
    process.exit(3);
  }
  candidates = issues('status: ready').filter((c) => !taken.has(c.number));
} else if (taken.has(Number(target))) {
  console.log(`#${target} already has a branch on origin: someone is on it.`);
  process.exit(3);
} else {
  candidates = [{ number: Number(target), title: gh('issue', 'view', target, '-R', REPO, '--json', 'title', '-q', '.title') }];
}
if (args.includes('--dry-run')) {
  console.log(candidates.map((c) => `#${c.number} ${c.title}`).join('\n') || 'none free');
  process.exit(0);
}

for (const card of candidates) {
  const branch = `issue-${card.number}-office`;
  const nonce = crypto.randomBytes(4).toString('hex');
  const tree = git('rev-parse', 'origin/main^{tree}');
  const commit = git('commit-tree', tree, '-p', 'origin/main', '-m', `${card.title.split(':')[0]}: claimed by the agent team (${nonce})`);
  if (run('git', ['push', '-q', 'origin', `${commit}:refs/heads/${branch}`]).status !== 0) continue; // another session won it

  const worktree = path.resolve(main, '..', `wt${card.number}`);
  git('fetch', '-q', 'origin', branch);
  git('worktree', 'add', '-q', '-b', branch, worktree, `origin/${branch}`);
  git('-C', worktree, 'branch', '-q', '--set-upstream-to', `origin/${branch}`);
  gh('issue', 'edit', String(card.number), '-R', REPO, '--add-label', 'status: in progress', '--remove-label', 'status: ready');
  gh('issue', 'comment', String(card.number), '-R', REPO, '--body', `Started by the agent team, branch \`${branch}\`.`);
  console.log(JSON.stringify({ issue: card.number, title: card.title, branch, worktree }));
  process.exit(0);
}
console.log('none free: no unclaimed Ready card (human-only and pair are skipped)');
process.exit(3);
