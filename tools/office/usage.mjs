// Where the office's tokens go: reads Claude Code's session transcripts for this repo and its worktrees
// (~/.claude/projects/<repo path>/*.jsonl and each session's subagents/) and reports cost per session, per agent type and
// per card, what fills the context (repeat reads, the biggest tool results) and how the bill splits between cache reads,
// cache writes and output. `--check` compares the latest runs with tools/office/usage_budgets.json and exits 1 on a breach,
// so a process change can be judged by the same numbers before and after (the office retro reads it).
//
//   node tools/office/usage.mjs [--since 2026-12-10] [--json] [--check] [--session <id>]
// --since keeps sessions written to since that date (file times); --check defaults it to the last 7 days.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

// $ per million tokens (claude-api skill, cached 2026-11-03). Cache writes cost 1.25x input (5 min) and 2x (1 h); this
// reproduces the cost-state totals Claude Code writes into each transcript to the cent.
const PRICES = {
  'claude-opus-5-5': { input: 4, output: 20, cacheRead: 0.2 },
  'claude-sonnet-5-5': { input: 2, output: 10, cacheRead: 0.1 },
  'claude-haiku-5-5': { input: 0.1, output: 0.5, cacheRead: 0.01 },
  'claude-fable-5-2': { input: 8, output: 40, cacheRead: 0.2 },
};

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');

/** Claude Code's folder name for a working directory: every non-alphanumeric character becomes '-'. */
const projectSlug = (dir) => dir.replace(/[^A-Za-z0-9]/g, '-');

function projectDirs() {
  const root = path.join(os.homedir(), '.claude', 'projects');
  const main = projectSlug(repoRoot);
  const worktrees = projectSlug(path.dirname(repoRoot)) + '-wt';
  return fs.readdirSync(root)
    .filter((d) => d === main || d.startsWith(worktrees))
    .map((d) => path.join(root, d));
}

function costOf(model, u) {
  const p = PRICES[model];
  if (!p) return { input: 0, cacheRead: 0, cacheWrite: 0, output: 0 }; // '<synthetic>' messages Claude Code writes itself
  const w5 = u.cache_creation?.ephemeral_5m_input_tokens ?? u.cache_creation_input_tokens ?? 0;
  const w1h = u.cache_creation?.ephemeral_1h_input_tokens ?? 0;
  return {
    input: (u.input_tokens ?? 0) * p.input / 1e6,
    cacheRead: (u.cache_read_input_tokens ?? 0) * p.cacheRead / 1e6,
    cacheWrite: (w5 * 1.25 + w1h * 2) * p.input / 1e6,
    output: (u.output_tokens ?? 0) * p.output / 1e6,
  };
}

// Text only: an image block is billed by its pixels (about 1.6k tokens for a screenshot), not by its base64 length.
const SCRATCH = /[\\/](Temp|tmp|scratchpad)[\\/]/i;
const REBUILD_TOKENS = 40000;

const sizeOf = (content) => (typeof content === 'string' ? content.length
  : (content ?? []).reduce((n, b) => n + (b.type === 'text' ? b.text.length : 0), 0));

/** One transcript: its API calls (deduplicated by message id), tool calls, tool results and timing. */
export function readTranscript(file, counted = new Set()) {
  const calls = new Map(); // message id -> { model, usage }
  const toolNames = new Map(); // tool_use id -> name
  const tools = {};
  const resultChars = {};
  const reads = {};
  let firstEdit = null; // id of the first API call that edits a repo file: what came before is orientation
  let first = null;
  let last = null;
  let userPrompts = 0;
  let firstPrompt = '';
  for (const line of fs.readFileSync(file, 'utf8').split('\n')) {
    if (!line.startsWith('{')) continue;
    let d;
    try { d = JSON.parse(line); } catch { continue; }
    if (d.timestamp) { first ??= d.timestamp; last = d.timestamp; }
    const content = d.message?.content;
    if (d.type === 'assistant' && d.message?.id) {
      // A resumed or forked session copies its parent's transcript (and subagents): count each API call once.
      if (counted.has(d.message.id) && !calls.has(d.message.id)) continue;
      if (d.message.usage) calls.set(d.message.id, { model: d.message.model, usage: d.message.usage, at: d.timestamp });
      for (const b of Array.isArray(content) ? content : []) {
        if (b.type !== 'tool_use') continue;
        toolNames.set(b.id, b.name);
        tools[b.name] = (tools[b.name] ?? 0) + 1;
        const p = b.input?.file_path;
        if (b.name === 'Read' && p) reads[p] = (reads[p] ?? 0) + 1;
        if ((b.name === 'Edit' || b.name === 'Write') && p && !SCRATCH.test(p)) firstEdit ??= d.message.id;
      }
    } else if (d.type === 'user' && !d.isMeta) {
      if (typeof content === 'string' || (Array.isArray(content) && content.some((b) => b.type === 'text'))) {
        userPrompts++;
        if (!firstPrompt) firstPrompt = (typeof content === 'string' ? content : content.find((b) => b.type === 'text').text).slice(0, 200);
      }
      for (const b of Array.isArray(content) ? content : []) {
        if (b.type !== 'tool_result') continue;
        const name = toolNames.get(b.tool_use_id) ?? '?';
        const n = sizeOf(b.content);
        resultChars[name] = (resultChars[name] ?? 0) + n;
      }
    }
  }
  const cost = { input: 0, cacheRead: 0, cacheWrite: 0, output: 0 };
  let peakContext = 0;
  let contextSum = 0;
  const models = {};
  let orientation = 0;
  let rebuilds = 0;
  let rebuildCost = 0;
  let beforeEdit = firstEdit !== null;
  for (const id of calls.keys()) counted.add(id);
  for (const [id, { model, usage }] of calls) {
    const c = costOf(model, usage);
    for (const k in cost) cost[k] += c[k] ?? 0;
    const ctx = (usage.input_tokens ?? 0) + (usage.cache_read_input_tokens ?? 0) + (usage.cache_creation_input_tokens ?? 0);
    const all = c.input + c.cacheRead + c.cacheWrite + c.output;
    if (beforeEdit) orientation += all;
    if (id === firstEdit) beforeEdit = false;
    // The cache expired (5 minutes for subagents, an hour for the lead) and the whole context was written again.
    const written = usage.cache_creation_input_tokens ?? 0;
    if (contextSum && written > REBUILD_TOKENS && (usage.cache_read_input_tokens ?? 0) < written) {
      rebuilds++;
      rebuildCost += c.cacheWrite;
    }
    peakContext = Math.max(peakContext, ctx);
    contextSum += ctx;
    models[model] = (models[model] ?? 0) + 1;
  }
  const total = cost.input + cost.cacheRead + cost.cacheWrite + cost.output;
  const minutes = first && last ? (Date.parse(last) - Date.parse(first)) / 60000 : 0;
  return {
    file, calls: calls.size, cost, total, peakContext, meanContext: calls.size ? contextSum / calls.size : 0,
    models, tools, resultChars, reads,
    orientation: firstEdit === null ? null : orientation, rebuilds, rebuildCost, minutes, start: first, userPrompts, firstPrompt,
  };
}

/** Every session since `since`, with its subagents (agent type and description from each .meta.json). */
export function collect({ since = '', session = '' } = {}) {
  const sessions = [];
  const counted = new Set();
  for (const dir of projectDirs()) {
    for (const f of fs.readdirSync(dir)) {
      if (!f.endsWith('.jsonl')) continue;
      const id = f.slice(0, -6);
      if (session && id !== session) continue;
      const full = path.join(dir, f);
      if (since && fs.statSync(full).mtime.toISOString() < since) continue;
      const lead = readTranscript(full, counted);
      if (!lead.calls) continue;
      const subDir = path.join(dir, id, 'subagents');
      const agents = !fs.existsSync(subDir) ? [] : fs.readdirSync(subDir).filter((s) => s.endsWith('.jsonl')).map((s) => {
        const t = readTranscript(path.join(subDir, s), counted);
        const metaFile = path.join(subDir, s.replace(/\.jsonl$/, '.meta.json'));
        const meta = fs.existsSync(metaFile) ? JSON.parse(fs.readFileSync(metaFile, 'utf8')) : {};
        const card = /Card: #(\d+)/.exec(t.firstPrompt)?.[1];
        return { ...t, type: meta.agentType ?? 'general-purpose', description: meta.description ?? '', card: card ? Number(card) : null };
      }).filter((a) => a.calls);
      sessions.push({ id, dir: path.basename(dir), lead, agents, total: lead.total + agents.reduce((a, s) => a + s.total, 0) });
    }
  }
  return sessions.sort((a, b) => (a.lead.start < b.lead.start ? -1 : 1));
}

const median = (xs) => { const s = [...xs].sort((a, b) => a - b); return s.length ? s[Math.floor((s.length - 1) / 2)] : 0; };
const p90 = (xs) => { const s = [...xs].sort((a, b) => a - b); return s.length ? s[Math.floor((s.length - 1) * 0.9)] : 0; };

/** What part of these runs' cost `part` is. */
const share = (ts, part) => ts.reduce((a, t) => a + part(t), 0) / (ts.reduce((a, t) => a + t.total, 0) || 1);

/** The figures the report prints and the budgets check. */
export function summarize(sessions) {
  const all = sessions.flatMap((s) => [{ ...s.lead, type: 'lead' }, ...s.agents]);
  const byType = {};
  for (const t of all) (byType[t.type] ??= []).push(t);
  const types = Object.fromEntries(Object.entries(byType).map(([type, ts]) => [type, {
    runs: ts.length,
    total: ts.reduce((a, t) => a + t.total, 0),
    median: median(ts.map((t) => t.total)),
    p90: p90(ts.map((t) => t.total)),
    medianCalls: median(ts.map((t) => t.calls)),
    medianPeakContext: median(ts.map((t) => t.peakContext)),
    orientationShare: share(ts.filter((t) => t.orientation !== null), (t) => t.orientation),
    rebuildShare: share(ts, (t) => t.rebuildCost),
    models: ts.reduce((m, t) => { for (const k in t.models) m[k] = (m[k] ?? 0) + t.models[k]; return m; }, {}),
  }]));
  const split = { input: 0, cacheRead: 0, cacheWrite: 0, output: 0 };
  for (const t of all) for (const k in split) split[k] += t.cost[k];
  const reads = {};
  const results = {};
  for (const t of all) {
    for (const [p, n] of Object.entries(t.reads)) {
      const key = p.replace(/\\/g, '/').replace(/^.*?\/(wt\d+|SnowboardAnywhere_Unity)\//, '');
      reads[key] = (reads[key] ?? 0) + n;
    }
    for (const [tool, n] of Object.entries(t.resultChars)) results[tool] = (results[tool] ?? 0) + n;
  }
  const cards = {}; // card -> builder runs, to spot a card built more than once
  for (const s of sessions) for (const a of s.agents) if (a.card && a.type === 'builder') (cards[a.card] ??= []).push(+a.total.toFixed(2));
  return {
    sessions: sessions.length,
    total: all.reduce((a, t) => a + t.total, 0),
    split,
    types,
    leads: sessions.map((s) => ({ id: s.id.slice(0, 8), start: s.lead.start, total: +s.total.toFixed(2), lead: +s.lead.total.toFixed(2),
      agents: s.agents.length, prompts: s.lead.userPrompts, calls: s.lead.calls, peakContext: s.lead.peakContext })),
    topReads: Object.entries(reads).sort((a, b) => b[1] - a[1]).slice(0, 15),
    resultCharsByTool: Object.entries(results).sort((a, b) => b[1] - a[1]).slice(0, 10),
    cards,
  };
}

const usd = (n) => `$${n.toFixed(2)}`;
const k = (n) => `${Math.round(n / 1000)}k`;

function print(s) {
  console.log(`${s.sessions} sessions, ${usd(s.total)} at API prices`);
  const t = s.total || 1;
  console.log(`Split: cache reads ${(100 * s.split.cacheRead / t).toFixed(0)}%, cache writes ${(100 * s.split.cacheWrite / t).toFixed(0)}%,`
    + ` output ${(100 * s.split.output / t).toFixed(0)}%, uncached input ${(100 * s.split.input / t).toFixed(0)}%`);
  console.log('\nBy agent type: runs, total, median, p90, median API calls, median peak context, before first edit, cache rebuilds');
  const pct = (x) => `${(100 * x).toFixed(0)}%`.padStart(4);
  for (const [type, v] of Object.entries(s.types).sort((a, b) => b[1].total - a[1].total)) {
    console.log(`  ${type.padEnd(18)} ${String(v.runs).padStart(4)}  ${usd(v.total).padStart(9)}  ${usd(v.median).padStart(7)}`
      + `  ${usd(v.p90).padStart(7)}  ${String(v.medianCalls).padStart(4)}  ${k(v.medianPeakContext).padStart(5)}`
      + `  ${pct(v.orientationShare)}  ${pct(v.rebuildShare)}`);
  }
  console.log('\nLead sessions: start, total (lead itself), subagents, prompts, API calls, peak context');
  for (const l of s.leads) {
    console.log(`  ${l.id} ${String(l.start).slice(0, 16)}  ${usd(l.total).padStart(8)} (${usd(l.lead)})`
      + `  ${l.agents} agents  ${l.prompts} prompts`
      + `  ${l.calls} calls  ${k(l.peakContext)}`);
  }
  console.log('\nMost-read files (all agents):');
  for (const [p, n] of s.topReads) console.log(`  ${String(n).padStart(4)}  ${p}`);
  console.log('\nTool result characters into context, by tool:');
  for (const [tool, n] of s.resultCharsByTool) console.log(`  ${tool.padEnd(30)} ${k(n)} chars`);
}

/** Budgets: each is a ceiling on a figure from summarize(); a breach prints and fails the check. */
function check(s, budgets) {
  const b = s.types.builder ?? {};
  const figures = {
    builderMedianUsd: b.median ?? 0,
    builderP90Usd: b.p90 ?? 0,
    builderOrientationShare: b.orientationShare ?? 0,
    builderRebuildShare: b.rebuildShare ?? 0,
    criticMedianUsd: s.types.critic?.median ?? 0,
    leadMedianPeakContextTokens: s.types.lead?.medianPeakContext ?? 0,
  };
  let failed = false;
  for (const [name, limit] of Object.entries(budgets)) {
    if (name.startsWith('_') || !(name in figures)) continue;
    const ok = figures[name] <= limit;
    failed ||= !ok;
    console.log(`${ok ? 'ok  ' : 'OVER'} ${name}: ${+figures[name].toFixed(3)} (budget ${limit})`);
  }
  return failed ? 1 : 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const arg = (name) => { const i = process.argv.indexOf(name); return i > 0 ? process.argv[i + 1] : ''; };
  // The check judges the last week by default, so one old, long session does not fail it for ever.
  const lastWeek = process.argv.includes('--check') ? new Date(Date.now() - 7 * 864e5).toISOString() : '';
  const s = summarize(collect({ since: arg('--since') || lastWeek, session: arg('--session') }));
  if (process.argv.includes('--json')) console.log(JSON.stringify(s, null, 2));
  else print(s);
  if (process.argv.includes('--check')) {
    const budgets = JSON.parse(fs.readFileSync(path.join(repoRoot, 'tools/office/usage_budgets.json'), 'utf8'));
    process.exitCode = check(s, budgets);
  }
}
