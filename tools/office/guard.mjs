#!/usr/bin/env node
// PreToolUse hook for the agent team's workers (.claude/agents/*.md); docs/dev/agent-team.md.
// Workers edit and test only: git writes, branch moves, gh, installs and secret files belong to the lead or Drew.
// --rules-only (the curator) also limits writes to the team's rule files, RULE_PATHS.
// Reads the hook's JSON on stdin; exit 2 blocks the call and the reason on stderr goes back to the worker.

import fs from 'node:fs';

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

function reasonFor({ tool_name: tool, tool_input: input = {} }) {
  if (tool === 'Bash' || tool === 'PowerShell') {
    const hit = BLOCKED_COMMANDS.find(([re]) => re.test(input.command ?? ''));
    return hit && `${hit[1]}: ${input.command}`;
  }
  const file = input.file_path ?? input.notebook_path ?? input.path ?? '';
  if (SECRET_PATH.test(file)) return `secret files are off limits: ${file}`;
  if (['Edit', 'Write', 'NotebookEdit'].includes(tool) && !WRITABLE.test(file)) {
    return `workers write only inside the card worktree (../wt<n>) or office/jobs/: ${file}`;
  }
  if (rulesOnly && ['Edit', 'Write', 'NotebookEdit'].includes(tool) && !RULE_PATHS.test(file)) {
    return `the curator edits only the team's rule files (RULE_PATHS in tools/office/guard.mjs): ${file}`;
  }
  if (rulesOnly && ['Edit', 'Write', 'NotebookEdit'].includes(tool) && CURATOR_NEVER.test(file)) {
    return `the curator never edits its own fence, settings or CLAUDE.md; put the suggested line in your result: ${file}`;
  }
  return undefined;
}

const reason = reasonFor(JSON.parse(fs.readFileSync(0, 'utf8') || '{}'));
if (reason) {
  console.error(`Blocked by the agent team guard (${reason}). Stop and return NEEDS-INFO or BLOCKED to the lead instead.`);
  process.exit(2);
}
