#!/usr/bin/env node
// The weekly retro and drift sweep (docs/dev/agent-team.md), run by a Windows scheduled task on Drew's PC, since the
// job logs it reads live only in this checkout's office/jobs/. Runs `claude -p` with the office skill's "curate"
// route and a fixed tool list: it reads, writes its report to office/jobs/, and files Backlog cards; it changes no rule.
//
//   node tools/office/weekly_curate.mjs [--dry-run]     (any cwd; runs in the main checkout)

import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const date = new Date().toISOString().slice(0, 10);
const logFile = path.join(repo, 'office', 'jobs', `weekly-${date}.log`);
const PROMPT = `curate (the weekly run, unattended). Follow the office skill's "curate" route: run the curator in curate mode,
including its drift sweep. File each proposal as its own card per docs/BOARD.md (python tools/card_id.py before and after),
labelled "type: feature" and "status: backlog", without agent-ok, so Drew triages it. Change no rule file and open no PR.
End with a summary: the report path, the cards filed, and anything that needs Drew.`;
const TOOLS = [
  'Read', 'Grep', 'Glob', 'Skill(office)', 'Agent(curator)', 'Edit(/office/jobs/**)',
  'Bash(git log *)', 'Bash(git fetch *)', 'Bash(gh issue list *)', 'Bash(gh issue view *)', 'Bash(gh issue create *)',
  'Bash(gh issue comment *)', 'Bash(gh pr list *)', 'Bash(gh pr view *)', 'Bash(python tools/card_id.py*)',
];

fs.mkdirSync(path.dirname(logFile), { recursive: true });
// dontAsk denies whatever TOOLS (and the settings' allow rules) don't pre-approve; under the default auto mode the
// list only pre-approves, and other gh calls went through on the first run.
const args = ['-p', PROMPT, '--permission-mode', 'dontAsk', '--allowedTools', TOOLS.join(',')];
if (process.argv.includes('--dry-run')) {
  console.log(`cwd ${repo}\nclaude ${args.map((a) => JSON.stringify(a)).join(' ')}\nlog ${logFile}`);
  process.exit(0);
}
spawnSync('git', ['fetch', '-q', 'origin'], { cwd: repo });
const r = spawnSync('claude', args, { cwd: repo, encoding: 'utf8', maxBuffer: 64 << 20, timeout: 60 * 60 * 1000 });
fs.writeFileSync(logFile, `exit ${r.status}\n${r.stdout ?? ''}${r.stderr ?? ''}`);
console.log(`weekly curate: exit ${r.status}, log ${logFile}`);
process.exit(r.status ?? 1);
