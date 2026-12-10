#!/usr/bin/env node
// PreToolUse hook for the agent team's workers (.claude/agents/*.md); docs/dev/agent-team.md.
// Workers edit and test only: git writes, branch moves, gh, installs and secret files belong to the lead or Drew.
// --rules-only (the curator) also limits writes to the team's rule files, RULE_PATHS.
// Reads the hook's JSON on stdin; exit 2 blocks the call and the reason on stderr goes back to the worker.

import fs from 'node:fs';
import { spawnSync } from 'node:child_process';

const GIT_WRITES = 'commit|push|pull|fetch|checkout|switch|reset|rebase|merge|cherry-pick|revert|stash|tag|worktree|clean|rm'
  + '|branch\\s+-[dDmM]';
const BLOCKED_COMMANDS = [
  [new RegExp(`\\bgit\\s+(?:-C\\s+\\S+\\s+)?(${GIT_WRITES})\\b`), 'git writes and branch moves are the lead\'s job'],
  [/(^|[\s;&|(])gh\s/, 'gh (issues, PRs, comments) is the lead\'s job'],
  [/\b(npm|pnpm|yarn)\s+(i|install|add|ci|update)\b|\bpip3?\s+install\b|\bdotnet\s+(add|tool|new|workload)\b|\bwinget\b|\bchoco\b/,
    'installs need Drew'],
  [/(^|[\s'"=\\/])\.env(\.\w+)?(?=$|[\s'";|&])|credentials\S*\.json|secrets\S*\.json|\.netrc|\.npmrc/, 'secret files are off limits'],
];
const SECRET_PATH = /(^|[\\/])(\.env(\.[^\\/]*)?|credentials[^\\/]*\.json|secrets[^\\/]*\.json|\.netrc|\.npmrc)$/i;
// Workers write only in a card worktree (../wt<n>) or the job folder; never in the main checkout's tracked files.
const WRITABLE = /[\\/]wt\d+[\\/]|[\\/]office[\\/]jobs[\\/]/i;
// The team's own rules. A PR touching any of them gets the rules-change label and the gatekeeper's rules mode.
const RULE_PATHS = new RegExp('[\\\\/]wt\\d+[\\\\/](' + [
  '\\.claude[\\\\/]', 'tools[\\\\/]office[\\\\/]', 'tools[\\\\/]ci[\\\\/]repo_rules\\.py$', 'tools[\\\\/]test_repo_rules\\.py$',
  'CLAUDE\\.md$', 'docs[\\\\/](BOARD|wiki-map)\\.md$', 'docs[\\\\/]dev[\\\\/]agent-team\\.md$',
].join('|') + ')|[\\\\/]office[\\\\/]jobs[\\\\/]', 'i');
// Rule files the curator only suggests lines for: its own fence and role, settings and hooks, and the repo's rules.
const CURATOR_NEVER = new RegExp('[\\\\/](' + [
  'tools[\\\\/]office[\\\\/]guard\\.mjs', '\\.claude[\\\\/]agents[\\\\/]curator\\.md',
  '\\.claude[\\\\/]settings[^\\\\/]*\\.json', 'CLAUDE\\.md',
].join('|') + ')$', 'i');
const rulesOnly = process.argv.includes('--rules-only');
// The curator's shell is read and test only, as an allowlist: a blocklist of write tricks (sed -i, tee, node -e) leaks.
// Every segment of a chain or pipe must start with one of these, with no file redirect and no command substitution.
const CURATOR_COMMANDS = new RegExp('^(' + [
  'cd\\s', 'git\\s+(-C\\s+\\S+\\s+)?(log|diff|show|status|grep|rev-parse|ls-files)\\b', '(grep|ls|cat|head|tail|wc)\\b',
  'find\\s', 'python3?\\s+-m\\s+unittest\\b', 'python3?\\s+tools/ci/repo_rules\\.py\\b',
  'node\\s+--test\\b', 'node\\s+tools/office/check\\.mjs\\b', 'dotnet\\s+test\\b',
].join('|') + ')');
const FILE_REDIRECT = />(?!&\d|\s*\/dev\/null)/;
// Flags that make an allowed read write a file or run a program: git's --output, pager and external diff, find's actions.
const WRITING_FLAGS = /\s(--output\b|-O\S*|--open-files-in-pager\b|--ext-diff\b|-(exec|execdir|ok|okdir|delete|fls|fprint\w*)\b)/;

function curatorShellReason(command) {
  if (FILE_REDIRECT.test(command.replace(/\d>&\d/g, '')) || /\$\(|`/.test(command)) {
    return 'the curator\'s shell may not redirect into files or substitute commands';
  }
  if (WRITING_FLAGS.test(command)) return `the curator's shell may not use flags that write files or run programs: ${command}`;
  const bad = command.split(/&&|\|\||[;|\n]/).map((s) => s.trim()).find((s) => s && !CURATOR_COMMANDS.test(s));
  return bad && `the curator's shell runs only reads and tests (CURATOR_COMMANDS), not: ${bad}`;
}

function reasonFor({ tool_name: tool, tool_input: input = {} }) {
  if (tool === 'Bash' || tool === 'PowerShell') {
    const command = input.command ?? '';
    const hit = BLOCKED_COMMANDS.find(([re]) => re.test(command));
    if (hit) return `${hit[1]}: ${command}`;
    if (!rulesOnly) return undefined;
    return tool === 'PowerShell' ? 'the curator uses Bash only' : curatorShellReason(command);
  }
  const file = input.file_path ?? input.notebook_path ?? input.path ?? '';
  if (SECRET_PATH.test(file)) return `secret files are off limits: ${file}`;
  if (!['Edit', 'Write', 'NotebookEdit'].includes(tool)) return undefined;
  if (!WRITABLE.test(file)) return `workers write only inside the card worktree (../wt<n>) or office/jobs/: ${file}`;
  if (rulesOnly && !RULE_PATHS.test(file)) {
    return `the curator edits only the team's rule files (RULE_PATHS in tools/office/guard.mjs): ${file}`;
  }
  if (rulesOnly && CURATOR_NEVER.test(file)) {
    return `the curator never edits its own fence, settings or CLAUDE.md; put the suggested line in your result: ${file}`;
  }
  return undefined;
}

// --curator-diff (the lead, in a curator card's worktree): the shell fence can't stop a test or check script the
// curator edited and then ran from writing a fenced file, so the diff is checked for CURATOR_NEVER files afterwards.
if (process.argv.includes('--curator-diff')) {
  const git = (...a) => spawnSync('git', a, { encoding: 'utf8' }).stdout.split('\n');
  const changed = [...git('diff', '--name-only', 'origin/main...HEAD'), ...git('status', '--porcelain', '-uall').map((l) => l.slice(3))];
  const hits = [...new Set(changed.filter((f) => f && CURATOR_NEVER.test(`/${f}`)))];
  console.log(hits.length ? `curator diff touches fenced files: ${hits.join(', ')}` : 'curator diff: no fenced files');
  process.exit(hits.length ? 1 : 0);
}

const reason = reasonFor(JSON.parse(fs.readFileSync(0, 'utf8') || '{}'));
if (reason) {
  console.error(`Blocked by the agent team guard (${reason}). Stop and return NEEDS-INFO or BLOCKED to the lead instead.`);
  process.exit(2);
}
