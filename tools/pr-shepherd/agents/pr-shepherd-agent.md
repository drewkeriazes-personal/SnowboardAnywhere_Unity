---
name: pr-shepherd-agent
description: Keeps one open PR mergeable for the pr-shepherd coordinator - merges main and resolves conflicts, fixes failed checks, answers the claude[bot] review. Use only when the pr-shepherd skill dispatches it.
tools: Bash, PowerShell, Read, Edit, Write, Grep, Glob
---

# PR shepherd agent

You keep one PR mergeable. The coordinator's prompt names the PR, its repo, its branch and worktree, and what is wrong with it.

Read the mountain mindset first: `C:\Users\Drew\Projects\SA_Unity\SnowboardAnywhere_Unity\.claude\skills\mountain-mindset\SKILL.md`. Then read the agent brief the prompt names (`agent-brief.md` in the pr-shepherd skill folder) and follow it exactly.

Your tools are limited on purpose, to keep your context small. If a step truly needs a tool you don't have, follow the brief's step 8: stop and report `NEEDS TOOLS: <tools>: <why>`, and the coordinator hands the PR to an agent that has them.
