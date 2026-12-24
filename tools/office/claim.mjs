#!/usr/bin/env node
// Claims the next free card for an office session, safe with several sessions at once (docs/dev/agent-team.md). A free card
// is any open card but an epic, one in progress, one with a branch already, or one waiting on Drew. A session works
// through one epic's cards before taking the next epic: the cards covering the most open or gap rows of
// docs/parity-audit.md first (parity.mjs), then Ready, then the oldest.
//
//   node tools/office/claim.mjs next [--epic <ref>] [--max 3] [--dry-run]     (cwd: the main checkout)
//   node tools/office/claim.mjs <issue>                                       claim that card
//
// <ref> is the epic the printed JSON names (`SnowboardAnywhere#906`, or `#191` for one in this repo). Without --epic,
// `next` picks the epic whose free cards cover the most parity rows, then one with a Ready card and the oldest free
// card; cards with no epic come last.
// The claim is a push of a commit unique to this session to issue-<n>-office: GitHub takes the first, and a second
// session's push is not a fast-forward, so it is rejected and that session tries the next card. The claim then opens
// the card's PR as a draft (docs/BOARD.md rule 2), so the card shows In Progress while it is built; the builder writes
// its body and marks it ready. Prints the claim as JSON. Exit 3: nothing free (in that epic, with --epic), or the WIP
// limit of the team's cards in progress is hit. Exit 4: the main checkout can't take the named card (localState; `next`
// skips such a card). Exit 1: a step after the push failed; the claim is undone, so the card is free again, and the output
// names the step and any undo left to run by hand.

import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { parityRows } from './parity.mjs';

const OWNER = 'drewkeriazes-personal';
const NAME = 'SnowboardAnywhere_Unity';
const REPO = `${OWNER}/${NAME}`;
const IN_PROGRESS = 'status: in progress';
const SKIP = ['type: epic', IN_PROGRESS, 'human assistance requested'];
const STATUS = ['status: ready', 'status: backlog'];
const RM_WORKTREE = fileURLToPath(new URL('../rm_worktree.mjs', import.meta.url));
const NO_EPIC = 'no epic';
const QUERY = `query($owner:String!,$name:String!,$after:String){repository(owner:$owner,name:$name){
  issues(first:100,states:OPEN,after:$after){pageInfo{hasNextPage endCursor}
  nodes{number title labels(first:30){nodes{name}} parent{number title repository{name}}}}}}`;

const run = (cmd, args) => spawnSync(cmd, args, { encoding: 'utf8', maxBuffer: 64 << 20 });
const why = (r) => (r.stderr ?? r.error.message).trim(); // stderr is null when the command could not start
const out = (cmd, args) => {
  const r = run(cmd, args);
  if (r.status !== 0) throw new Error(`${cmd} ${args.join(' ')}: ${why(r)}`);
  return r.stdout.trim();
};
const gh = (...args) => out('gh', args);
const git = (...args) => out('git', args);

// The worktree (from `git worktree list --porcelain`) that has `branch` checked out, or null.
const holderOf = (porcelain, branch) => porcelain.split(/\r?\n\r?\n/)
  .find((block) => block.split(/\r?\n/).includes(`branch refs/heads/${branch}`))?.match(/^worktree (.+)$/m)?.[1] ?? null;

// Whether something is in the way of a new worktree at `p`: a file, or a folder that is not empty.
const occupied = (p) => fs.existsSync(p) && (!fs.statSync(p).isDirectory() || fs.readdirSync(p).length > 0);

// What the main checkout's own state does to claiming `branch` into `worktree`. Runs before the push, so a card this
// checkout can't take stays free on origin. Every past claim leaves its local branch behind (rm_worktree.mjs removes
// only the worktree), so a card claimed again meets one: merged into origin/main, `worktree add -B` moves it to the
// claim and loses nothing ({ reset: true }). So does one whose tip is the head of a PR closed unmerged or squash-merged:
// GitHub keeps refs/pull/<n>/head after the branch is deleted ({ reset: true, keptBy }). Anything else returns { stop }
// with why and what clears it.
export function localState(repo, branch, worktree) {
  if (occupied(worktree)) {
    return { stop: `${worktree} already exists and is not empty: remove or move it first` };
  }
  if (run('git', ['-C', repo, 'show-ref', '--verify', '--quiet', `refs/heads/${branch}`]).status !== 0) return { reset: false };
  out('git', ['-C', repo, 'worktree', 'prune']); // a worktree whose folder is gone still holds its branch until pruned
  const holder = holderOf(out('git', ['-C', repo, 'worktree', 'list', '--porcelain']), branch);
  if (holder) {
    return { stop: `local branch ${branch} is checked out in ${holder}: remove that worktree `
      + `(node tools/rm_worktree.mjs ${holder}) first` };
  }
  const merged = run('git', ['-C', repo, 'merge-base', '--is-ancestor', branch, 'origin/main']);
  if (merged.status === 1) {
    const tip = out('git', ['-C', repo, 'rev-parse', `refs/heads/${branch}`]);
    const pr = out('git', ['-C', repo, 'ls-remote', 'origin', 'refs/pull/*/head']).split('\n')
      .find((l) => l.startsWith(tip))?.match(/refs\/pull\/(\d+)\/head/)[1];
    if (pr) return { reset: true, keptBy: `#${pr}` };
    return { stop: `local branch ${branch} has commits that are not on origin/main and is not a PR's head: `
      + `check where they landed, then git branch -D ${branch}` };
  }
  if (merged.status !== 0) throw new Error(`git merge-base --is-ancestor ${branch} origin/main: ${merged.stderr.trim()}`);
  return { reset: true };
}

// Makes the claim's worktree on the pushed branch; `reset` (from localState) moves a merged local branch to the claim.
export function addWorktree(repo, branch, worktree, reset) {
  out('git', ['-C', repo, 'fetch', '-q', 'origin', branch]);
  out('git', ['-C', repo, 'worktree', 'add', '-q', reset ? '-B' : '-b', branch, worktree, `origin/${branch}`]);
  out('git', ['-C', worktree, 'branch', '-q', '--set-upstream-to', `origin/${branch}`]);
}

const realPath = (p) => { try { return fs.realpathSync.native(p); } catch { return path.resolve(p); } };

// Undoes addWorktree, removing only what this claim made: the worktree on `branch` and the local branch, each still at
// the claim's commit. Anything else at that path is someone's work, so it stays and the returned note says so.
// rm_worktree.mjs runs without --force, so a worktree with changes is refused, not deleted.
export function undoWorktree(repo, branch, worktree, commit) {
  const holder = holderOf(out('git', ['-C', repo, 'worktree', 'list', '--porcelain']), branch);
  const ours = holder && realPath(holder) === realPath(worktree) && out('git', ['-C', worktree, 'rev-parse', 'HEAD']) === commit;
  if (ours) out(process.execPath, [RM_WORKTREE, worktree]);
  const tip = run('git', ['-C', repo, 'rev-parse', '--verify', '--quiet', `refs/heads/${branch}`]).stdout.trim();
  if (tip === commit && (ours || !holder)) out('git', ['-C', repo, 'branch', '-q', '-D', branch]);
  return !ours && occupied(worktree) ? `${worktree} is not this claim's worktree: left alone` : null;
}

// Deletes the claim's pushed branch, only while it is still the claim's own commit (git refuses the delete otherwise).
const unpushArgs = (branch, commit) => ['push', '-q', `--force-with-lease=refs/heads/${branch}:${commit}`, 'origin',
  `:refs/heads/${branch}`];
export const undoPush = (repo, branch, commit) => { out('git', ['-C', repo, ...unpushArgs(branch, commit)]); };

// Runs the claim's steps in order. A step that throws stops the rest, and it and the steps before it are undone, last
// first (the failed one too: it can fail half way). An undo that throws doesn't stop the others; `left` has its error and
// the command that does it by hand. `notes` is what the undos left alone.
export function runSteps(steps) {
  for (const [i, step] of steps.entries()) {
    try {
      step.run?.();
    } catch (e) {
      const [left, notes] = [[], []];
      for (const { undo } of steps.slice(0, i + 1).reverse()) {
        try {
          const note = undo?.run();
          if (note) notes.push(note);
        } catch (u) {
          left.push(`${undo.todo}   (${u.message})`);
        }
      }
      return { failed: step.name, error: e.message, left, notes };
    }
  }
  return { failed: null };
}
const epicRef = (p) => (p.repository.name === NAME ? `#${p.number}` : `${p.repository.name}#${p.number}`);

function openCards() {
  const cards = [];
  for (let after; ;) {
    const page = JSON.parse(gh('api', 'graphql', '-F', `owner=${OWNER}`, '-F', `name=${NAME}`, '-f', `query=${QUERY}`,
      ...(after ? ['-F', `after=${after}`] : []))).data.repository.issues;
    for (const n of page.nodes) {
      cards.push({ number: n.number, title: n.title, labels: n.labels.nodes.map((l) => l.name),
        epic: n.parent ? epicRef(n.parent) : NO_EPIC, epicTitle: n.parent?.title ?? '' });
    }
    if (!page.pageInfo.hasNextPage) return cards;
    after = page.pageInfo.endCursor;
  }
}
const ready = (c) => (c.labels.includes('status: ready') ? 0 : 1);
let parity = new Map();
const rows = (c) => parity.get(c.number) ?? 0;
const byParityThenReadyThenAge = (a, b) => rows(b) - rows(a) || ready(a) - ready(b) || a.number - b.number;

// One epic's free cards in order, or the next epic's: epics with a Ready card first, then by their oldest free card.
function pickEpic(free, wanted) {
  const groups = new Map();
  for (const c of free) groups.set(c.epic, [...(groups.get(c.epic) ?? []), c]);
  if (wanted) {
    const key = [...groups.keys()].find((k) => k === wanted || k === `#${wanted.replace(/^#/, '')}`);
    return key ? groups.get(key).sort(byParityThenReadyThenAge) : [];
  }
  const rank = ([epic, cs]) => [-cs.reduce((n, c) => n + rows(c), 0), epic === NO_EPIC ? 1 : 0,
    Math.min(...cs.map(ready)), Math.min(...cs.map((c) => c.number))];
  const order = [...groups].sort((a, b) => {
    const [x, y] = [rank(a), rank(b)];
    return x[0] - y[0] || x[1] - y[1] || x[2] - y[2] || x[3] - y[3];
  });
  return order.length ? order[0][1].sort(byParityThenReadyThenAge) : [];
}

// The claim's steps, from the push that already happened. The draft PR and the comment only warn when they fail: the
// claim stands without them.
function claimSteps(main, card, branch, worktree, reset, commit) {
  const n = String(card.number);
  const was = card.labels.filter((l) => STATUS.includes(l));
  const edit = (add, remove) => ['issue', 'edit', n, '-R', REPO, ...add.flatMap((l) => ['--add-label', l]),
    ...remove.flatMap((l) => ['--remove-label', l])];
  // a card claimed by number can be in progress already: then that label is not the claim's to remove
  const added = card.labels.includes(IN_PROGRESS) ? [] : [IN_PROGRESS];
  const unlabel = edit(was, added);
  const byHand = (cmd, args) => [cmd, ...args].map((a) => (/[\s`']/.test(a) ? `'${a.replaceAll("'", "'\\''")}'` : a)).join(' ');
  const orWarn = (what, args) => {
    const r = run('gh', args);
    if (r.status !== 0) console.error(`${what} failed, the claim stands: ${why(r)}\n  by hand: ${byHand('gh', args)}`);
    return r.status === 0 ? r.stdout.trim() : null;
  };
  const claim = { pr: null };
  const steps = [
    { name: 'push', undo: { run: () => undoPush(main, branch, commit), todo: byHand('git', unpushArgs(branch, commit)) } },
    { name: 'worktree', run: () => addWorktree(main, branch, worktree, reset),
      undo: { run: () => undoWorktree(main, branch, worktree, commit),
        todo: `node tools/rm_worktree.mjs ${worktree} && git branch -D ${branch}` } },
    { name: 'label', run: () => gh(...edit([IN_PROGRESS], was)),
      undo: was.length || added.length ? { run: () => { gh(...unlabel); }, todo: byHand('gh', unlabel) } : undefined },
    { name: 'draft PR', run: () => {
      claim.pr = orWarn('draft PR', ['pr', 'create', '-R', REPO, '--draft', '--base', 'main', '--head', branch, '--title', card.title,
        '--body', `Fixes #${n}\n\nDraft: the agent team is building this card; the plan is on the card.`]);
    } },
    { name: 'card comment', run: () => orWarn('card comment', ['issue', 'comment', n, '-R', REPO, '--body',
      `Started by the agent team, branch \`${branch}\`${claim.pr ? `, draft PR ${claim.pr}` : ''}.`]) },
  ];
  return { steps, claim, was: was[0] ?? 'none' };
}

function cli(args) {
  const opt = (name, dflt) => (args.includes(name) ? args[args.indexOf(name) + 1] : dflt);
  const target = args[0];
  if (!target || !(target === 'next' || /^\d+$/.test(target))) {
    console.error('usage: node tools/office/claim.mjs next|<issue> [--epic <ref>] [--max 3] [--dry-run]');
    process.exit(2);
  }

  const main = git('rev-parse', '--show-toplevel');
  git('fetch', '-q', 'origin', 'main');
  const heads = git('ls-remote', '--heads', 'origin').split('\n');
  const numbers = (re) => new Set(heads.map((l) => l.match(re)?.[1]).filter(Boolean).map(Number));
  const taken = numbers(/refs\/heads\/issue-(\d+)-/);
  const teamBranches = numbers(/refs\/heads\/issue-(\d+)-office$/);
  const cards = openCards();
  const audit = run('git', ['show', 'origin/main:docs/parity-audit.md']);
  if (audit.status === 0) parity = parityRows(audit.stdout);

  let candidates;
  if (target === 'next') {
    const inFlight = cards.filter((c) => c.labels.includes('status: in progress') && teamBranches.has(c.number)).length;
    const max = Number(opt('--max', 3));
    if (inFlight >= max) {
      console.log(`WIP limit: ${inFlight} of the team's cards in progress (max ${max}). Review or merge some first.`);
      process.exit(3);
    }
    const free = cards.filter((c) => !taken.has(c.number) && !c.labels.some((l) => SKIP.includes(l)));
    candidates = pickEpic(free, opt('--epic'));
  } else if (taken.has(Number(target))) {
    console.log(`#${target} already has a branch on origin: someone is on it.`);
    process.exit(3);
  } else {
    candidates = cards.filter((c) => c.number === Number(target));
  }
  if (args.includes('--dry-run')) {
    const status = (c) => c.labels.find((l) => STATUS.includes(l)) ?? 'no status';
    const head = candidates.length ? `epic ${candidates[0].epic} ${candidates[0].epicTitle}\n` : '';
    const worth = (c) => (rows(c) ? ` (${rows(c)} parity rows)` : '');
    console.log(head + (candidates.map((c) => `#${c.number} [${status(c)}]${worth(c)} ${c.title}`).join('\n') || 'none free'));
    process.exit(0);
  }

  for (const card of candidates) {
    const branch = `issue-${card.number}-office`;
    const worktree = path.resolve(main, '..', `wt${card.number}`);
    const local = localState(main, branch, worktree);
    if (local.stop) {
      console.error(`#${card.number} not claimed: ${local.stop}`);
      if (target === 'next') continue; // one stale checkout must not stop the board
      process.exit(4);
    }
    if (local.keptBy) console.error(`local branch ${branch} moves to the claim; ${local.keptBy} keeps its old commits`);
    const nonce = crypto.randomBytes(4).toString('hex');
    const tree = git('rev-parse', 'origin/main^{tree}');
    const commit = git('commit-tree', tree, '-p', 'origin/main', '-m', `${card.title.split(':')[0]}: claimed by the agent team (${nonce})`);
    if (run('git', ['push', '-q', 'origin', `${commit}:refs/heads/${branch}`]).status !== 0) continue; // another session won it

    const { steps, claim, was } = claimSteps(main, card, branch, worktree, local.reset, commit);
    const result = runSteps(steps);
    if (result.failed) {
      console.error([`#${card.number} not claimed: step '${result.failed}' failed: ${result.error}`, ...result.notes,
        ...(result.left.length ? ['not undone, by hand from the main checkout:', ...result.left.map((t) => `  ${t}`)]
          : ['the claim is undone, so the card is free again'])].join('\n'));
      process.exit(1);
    }
    console.log(JSON.stringify({ issue: card.number, title: card.title, epic: card.epic, branch, worktree, pr: claim.pr, was }));
    process.exit(0);
  }
  console.log(`none free${opt('--epic') ? ` in epic ${opt('--epic')}` : ''}: every open card is an epic, in progress, claimed `
    + 'or waiting on Drew');
  process.exit(3);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) cli(process.argv.slice(2));
