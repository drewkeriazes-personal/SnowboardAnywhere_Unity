#!/usr/bin/env node
// PreToolUse hook for the builder (.claude/agents/builder.md; docs/dev/agent-team.md). Sessions share the main
// checkout, so a builder edits only inside a card worktree (../wt<n>, or MapPacker's ../wt-mp<n>, any suffix) or a
// temp folder; secret files are off limits. Reads the hook's JSON on stdin; exit 2 blocks the call and the reason on
// stderr goes back to the builder.

import fs from 'node:fs';
import path from 'node:path';

const SECRET_COMMAND = /(^|[\s'"=\\/])\.env(\.\w+)?(?=$|[\s'";|&])|credentials\S*\.json|secrets\S*\.json|\.netrc|\.npmrc/;
const SECRET_PATH = /(^|[\\/])(\.env(\.[^\\/]*)?|credentials[^\\/]*\.json|secrets[^\\/]*\.json|\.netrc|\.npmrc)$/i;
// Temp is the user's temp folder (scratchpads), never a Temp/ inside a checkout such as Unity's unity/Temp/.
const WRITABLE = /[\\/]wt(-mp)?\d+[\w-]*[\\/]|[\\/]AppData[\\/]Local[\\/]Temp[\\/]|^\/tmp\//i;

function reasonFor({ tool_name: tool, tool_input: input = {} }) {
  if (tool === 'Bash' || tool === 'PowerShell') {
    const command = input.command ?? '';
    return SECRET_COMMAND.test(command) ? `secret files are off limits: ${command}` : undefined;
  }
  const file = input.file_path ?? input.notebook_path ?? input.path ?? '';
  if (SECRET_PATH.test(file)) return `secret files are off limits: ${file}`;
  // Resolved, so a ../ step can't climb out of a worktree into the main checkout.
  if (['Edit', 'Write', 'NotebookEdit'].includes(tool) && !WRITABLE.test(path.resolve(file))) {
    return `the builder edits only inside its card worktree (../wt<n> or ../wt-mp<n>) or a temp folder: ${file}`;
  }
  return undefined;
}

const reason = reasonFor(JSON.parse(fs.readFileSync(0, 'utf8') || '{}'));
if (reason) {
  console.error(`Blocked by the builder guard (${reason}).`);
  process.exit(2);
}
