#!/usr/bin/env node
// The GPU round (docs/pc-runner.md > The GPU round): Drew's pending GPU checks, shot in one run on his PC, judged on
// one page, cleared or filed as cards from his marks.
//   node tools/gpu_round.mjs plan [--open] [--out <plan.json>]   the pending items of merged PRs labelled gpu: pending;
//                                                                 --open files the round issue (hosted job, GH_TOKEN)
//   node tools/gpu_round.mjs shoot [--unity <Unity.exe>]          PLAN (env, from plan): shoot TS (SBA_TS_REPO) and Unity
//                                                                 stills, run perf, write the page to round/ (PC job, no token)
//   node tools/gpu_round.mjs report <issue>                       STATUS (env, from shoot): the run's result on the issue
//   node tools/gpu_round.mjs apply <issue>                        act on Drew's marks: bad files a card, a PR whose items
//                                                                 all have a verdict loses the label
// A PR's items are its last `GPU round:` line, from a maintainer comment or else the PR body:
//   GPU round: stills vail prima-browns-face born-free; perf vail; a ride at Mid-Vail Wildwood
// `stills <pack> <spot>...` and `perf <pack> [spot...]` are shot; any other part is by hand, listed to be marked.
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { check, line } from './perf_budgets.mjs';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
export const LABEL = 'gpu: pending';
export const ROUND_LABEL = 'gpu round';
const SLUG = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
/** the first part of a verdict key that is not a pack */
const RESERVED = ['perf', 'hand', 'fix'];
const LINE = /^\s*(?:[-*]\s*)?(?:\*\*)?GPU round:(?:\*\*)?\s*(.+)$/im;

/** The maintainers in .github/maintainers.txt. */
export function maintainers(text) {
  return text.split('\n').map((l) => l.split('#')[0].trim()).filter(Boolean);
}

/** A PR's `GPU round:` text: the last maintainer comment carrying one, else the body's; null when neither has one. */
export function roundText(body, comments, trusted) {
  const fromComments = comments.filter((c) => trusted.includes(c.author)).map((c) => LINE.exec(c.body ?? '')).filter(Boolean);
  const m = fromComments.at(-1) ?? LINE.exec(body ?? '');
  return m ? m[1].trim() : null;
}

/** The parts of a `GPU round:` text: stills and perf items with checked slugs, the rest by hand. */
export function parseItems(text) {
  const items = [], errors = [];
  for (const part of text.split(';').map((p) => p.trim()).filter(Boolean)) {
    const [kind, ...words] = part.split(/\s+/);
    if (kind !== 'stills' && kind !== 'perf') { items.push({ kind: 'hand', text: part }); continue; }
    const [pack, ...spots] = words;
    const bad = [pack, ...spots].filter((w) => !SLUG.test(w ?? ''));
    if (RESERVED.includes(pack)) errors.push(`"${part}": ${pack} is not a pack`);
    else if (!pack || bad.length) errors.push(`"${part}": ${!pack ? 'no pack' : `not a slug: ${bad.join(', ')}`}`);
    else if (kind === 'stills' && spots.length === 0) errors.push(`"${part}": stills needs at least one spot`);
    else items.push({ kind, pack, spots });
  }
  return { items, errors };
}

/**
 * The round from the pending PRs ({ number, title, merged, body, comments: [{ author, body }] }): every verdict key with
 * the PRs that wait on it, the spots to shoot per pack, and the perf packs (an empty list is every spot).
 * hasSpot(pack, spot) says whether docs/compare/<pack>/<spot>/spot.json exists.
 */
export function planRound(prs, trusted, hasSpot) {
  const keys = new Map(), stills = {}, perf = {};
  const add = (key, what, pr) => {
    const k = keys.get(key) ?? { key, what, prs: [] };
    if (!k.prs.includes(pr)) k.prs.push(pr);
    keys.set(key, k);
  };
  for (const pr of [...prs].sort((a, b) => a.number - b.number)) {
    if (!pr.merged) continue;
    // an item the round can't shoot is still a line to judge, so its PR's label can clear
    let hand = 0, fix = 0;
    const toFix = (why) => add(`fix/${pr.number}-${++fix}`, `not shot: ${why}`, pr.number);
    const text = roundText(pr.body, pr.comments ?? [], trusted);
    if (!text) { toFix(`labelled ${LABEL} but has no GPU round: line`); continue; }
    const parsed = parseItems(text);
    parsed.errors.forEach(toFix);
    for (const it of parsed.items) {
      if (it.kind === 'hand') { add(`hand/${pr.number}-${++hand}`, `by hand: ${it.text.replace(/\s+/g, ' ')}`, pr.number); continue; }
      if (!hasSpot(it.pack, null)) { toFix(`no docs/compare/${it.pack}/ for ${it.kind} ${it.pack}`); continue; }
      const missing = it.spots.filter((s) => !hasSpot(it.pack, s));
      if (missing.length) toFix(`no docs/compare/${it.pack}/<spot>/spot.json for ${missing.join(', ')}`);
      const spots = it.spots.filter((s) => hasSpot(it.pack, s));
      if (it.kind === 'perf') {
        if (it.spots.length && !spots.length) continue;
        // no spots asks for every spot, which covers any subset another PR asked for
        perf[it.pack] = spots.length === 0 || perf[it.pack]?.length === 0 ? [] : [...new Set([...(perf[it.pack] ?? []), ...spots])];
        add(`perf/${it.pack}`, 'perf against the desktop budget', pr.number);
      } else {
        stills[it.pack] = [...new Set([...(stills[it.pack] ?? []), ...spots])];
        for (const s of spots) add(`${it.pack}/${s}`, 'TS against Unity', pr.number);
      }
    }
  }
  return { keys: [...keys.values()], stills, perf };
}

/** Checks a plan that crossed a job boundary: only slugs reach a command line. */
export function checkPlan(plan) {
  const slugs = (o) => Object.entries(o ?? {}).every(([p, ss]) => SLUG.test(p) && Array.isArray(ss) && ss.every((s) => SLUG.test(s)));
  if (!plan || !slugs(plan.stills) || !slugs(plan.perf)) throw new Error('the plan has a pack or spot that is not a slug');
  if (plan.issue != null && !Number.isInteger(plan.issue)) throw new Error('the plan issue is not a number');
  return plan;
}

const VERDICT_LINE = /^- \[( |x|X)\] `([^`]+)` (.*?); from ((?:#\d+(?:, )?)+?)(?: -> \*\*(good|bad)\*\*(.*))?$/;

/** The round issue's body: a line per key. */
export function issueBody(plan, run) {
  const out = [
    `GPU round of ${run.date}: ${run.url}. The page is the run's artifact \`gpu-round-${run.id}\` (download it, open \`index.html\`).`,
    '',
    'Tick a box for good, or comment lines `good <key>` and `bad <key>: <what is wrong>` (the page\'s Copy button writes them).',
    'Bad files a card quoting the note; a PR whose every line has a verdict loses `gpu: pending`.',
    '',
    ...plan.keys.map((k) => `- [ ] \`${k.key}\` ${k.what}; from ${k.prs.map((n) => `#${n}`).join(', ')}`),
  ];
  return out.join('\n') + '\n';
}

/** The key lines of a round issue body. */
export function parseIssue(body) {
  return (body ?? '').split('\n').map((l) => VERDICT_LINE.exec(l.trimEnd())).filter(Boolean).map((m) => ({
    key: m[2], what: m[3], ticked: m[1] !== ' ', prs: m[4].split(', ').map((s) => Number(s.slice(1))),
    verdict: m[5] ?? null, rest: m[6] ?? '',
  }));
}

/** Verdict comments from maintainers: the last `good <key>` or `bad <key>: <note>` line per key wins. */
export function parseVerdicts(comments, trusted) {
  const v = new Map();
  for (const c of comments) {
    if (!trusted.includes(c.author)) continue;
    for (const l of (c.body ?? '').split('\n')) {
      const m = /^\s*(good|bad)\s+`?([a-z0-9/-]+)`?\s*(?::\s*(.*))?$/i.exec(l);
      if (m) v.set(m[2], { verdict: m[1].toLowerCase(), note: (m[3] ?? '').trim(), url: c.url });
    }
  }
  return v;
}

/**
 * What to do with a round issue: the keys that get a verdict now (a tick is good; a key that has one already is left
 * alone, so a rerun files no second card), the PRs whose every key then has one, and whether the round is done.
 */
export function decide(lines, verdicts) {
  const now = [];
  for (const l of lines) {
    if (l.verdict) continue;
    const said = verdicts.get(l.key);
    if (said) now.push({ ...l, ...said });
    else if (l.ticked) now.push({ ...l, verdict: 'good', note: '' });
  }
  const has = (k) => lines.find((l) => l.key === k)?.verdict || now.some((n) => n.key === k);
  const prs = [...new Set(lines.flatMap((l) => l.prs))].sort((a, b) => a - b);
  const cleared = prs.filter((pr) => lines.filter((l) => l.prs.includes(pr)).every((l) => has(l.key)));
  return { now, cleared, done: lines.length > 0 && lines.every((l) => has(l.key)) };
}

/** The body with each new verdict written into its line (and its card, for a bad one), every other line as it was. */
export function markBody(body, now, cards) {
  return body.split('\n').map((l) => {
    const m = VERDICT_LINE.exec(l.trimEnd());
    const n = m && !m[5] && now.find((x) => x.key === m[2]);
    if (!n) return l;
    const note = n.note ? `: ${n.note.replace(/\s+/g, ' ')}` : '';
    const card = cards[n.key] ? ` (#${cards[n.key]})` : '';
    return `- [x] \`${n.key}\` ${m[3]}; from ${m[4]} -> **${n.verdict}**${note}${card}`;
  }).join('\n');
}

/** The commands that shoot a round, in order: Unity and TS stills per pack, then a player and perf per pack. */
export function shootCommands(plan, unity) {
  const u = unity ? ['--unity', unity] : [];
  const cmds = Object.entries(plan.stills).map(([pack, spots], i) => ({
    what: `stills ${pack}`, pack, cmd: ['node', 'tools/unity_spots.mjs', pack, ...spots, '--ts-shoot', ...(i === 0 ? ['--ts-build'] : []), ...u],
  }));
  if (Object.keys(plan.perf).length) {
    cmds.push({ what: 'player', cmd: [unity ?? 'Unity.exe', '-batchmode', '-quit', '-projectPath', 'unity', '-executeMethod',
      'SnowboardAnywhere.EditorTools.Build.Windows', '-logFile', 'unity/Logs/gpu_round-build.log'] });
    for (const [pack, spots] of Object.entries(plan.perf)) {
      cmds.push({ what: `perf ${pack}`, pack, cmd: ['node', 'tools/perf_budgets.mjs', pack, ...spots] });
    }
  }
  return cmds;
}

const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);

/**
 * Writes the round's page to outDir: a slider per view (TS left, Unity right) with the two stills side by side under
 * it, the perf rows against the budget, the by-hand lines, and a good / bad mark and note per key that builds the
 * verdict comment. Stills are read from docs/compare/unity/<pack>/<spot>/{ts-,}eye-<view>.jpg under repo.
 */
export function writePage(plan, status, repo, outDir, issueUrl) {
  fs.mkdirSync(outDir, { recursive: true });
  const budgets = JSON.parse(fs.readFileSync(path.join(repo, 'tools', 'perf_budgets.json'), 'utf8'));
  const sections = [];
  const mark = (key) => `<div class="mark" data-key="${esc(key)}"><label><input type="radio" name="${esc(key)}" value="good"> good</label>`
    + `<label><input type="radio" name="${esc(key)}" value="bad"> bad</label><input type="text" placeholder="what is wrong (bad)"></div>`;
  for (const k of plan.keys) {
    const head = `<h2><code>${esc(k.key)}</code> ${esc(k.what)} <small>from ${k.prs.map((n) => `#${n}`).join(', ')}</small></h2>`;
    const [pack, spot] = k.key.split('/');
    let body = '';
    if (pack === 'perf') {
      const file = path.join(repo, 'docs', 'compare', 'unity', spot, 'perf.json');
      if (!fs.existsSync(file)) body = '<p class="fail">No perf report: the run failed (see the job log).</p>';
      else {
        const report = JSON.parse(fs.readFileSync(file, 'utf8'));
        fs.copyFileSync(file, path.join(outDir, `perf-${spot}.json`));
        const breaks = check(report, budgets.desktop);
        body = `<p>${esc(report.gpu)} (${esc(report.api)}), ${esc(report.size)}, ${esc(report.preset)}, pack build ${esc(report.packBuild)}</p>`
          + `<pre>${[...report.views, ...report.ride].map((r) => esc(line(r))).join('\n')}</pre>`
          + (breaks.length
            ? `<p class="fail">${breaks.length} over the desktop budget:</p><ul>${breaks.map((b) => `<li>${esc(b)}</li>`).join('')}</ul>`
            : '<p class="ok">Within the desktop budget.</p>');
      }
    } else if (!RESERVED.includes(pack)) {
      const src = path.join(repo, 'docs', 'compare', 'unity', pack, spot);
      const views = fs.existsSync(src) ? fs.readdirSync(src).filter((f) => /^eye-.*\.jpg$/.test(f)).sort() : [];
      if (views.length === 0) body = '<p class="fail">No Unity stills: the shoot failed (see the job log).</p>';
      for (const f of views) {
        const view = f.slice(4, -4);
        const dir = path.join(outDir, pack, spot);
        fs.mkdirSync(dir, { recursive: true });
        fs.copyFileSync(path.join(src, f), path.join(dir, f));
        const ts = fs.existsSync(path.join(src, `ts-${f}`));
        if (ts) fs.copyFileSync(path.join(src, `ts-${f}`), path.join(dir, `ts-${f}`));
        const rel = `${pack}/${spot}`;
        body += `<h3>${esc(view)}</h3>` + (ts
          ? `<div class="slider" tabindex="0"><img src="${rel}/eye-${view}.jpg" alt="Unity">`
            + `<div class="top"><img src="${rel}/ts-eye-${view}.jpg" alt="TS"></div>`
            + '<div class="bar"></div><span class="l">TS</span><span class="r">Unity</span></div>'
            + `<div class="pair"><figure><img src="${rel}/ts-eye-${view}.jpg"><figcaption>TS</figcaption></figure>`
            + `<figure><img src="${rel}/eye-${view}.jpg"><figcaption>Unity</figcaption></figure></div>`
          : `<p class="fail">No TS still for this view.</p><img class="solo" src="${rel}/eye-${view}.jpg">`);
      }
    }
    sections.push(`<section>${head}${body}${mark(k.key)}</section>`);
  }
  const runs = (status.runs ?? []).map((r) => `<li class="${r.code === 0 ? 'ok' : 'fail'}">${esc(r.what)}: exit ${r.code}</li>`).join('');
  const html = `<!DOCTYPE html><html><head><meta charset="utf-8"><title>GPU round ${esc(status.date ?? '')}</title><style>
body{font:15px system-ui,sans-serif;margin:24px auto;max-width:1300px;background:#111;color:#ddd}a{color:#8cf}
section{border-top:1px solid #333;padding:8px 0 24px}small{color:#888;font-weight:normal}.fail{color:#f88}.ok{color:#8d8}
.slider{position:relative;display:inline-block;max-width:100%;cursor:ew-resize;user-select:none;outline:none}
.slider img{display:block;max-width:100%}.slider .top{position:absolute;inset:0;width:50%;overflow:hidden}
.slider .top img{max-width:none;height:100%}.slider .bar{position:absolute;top:0;bottom:0;left:50%;width:2px;background:#fff}
.slider span{position:absolute;top:6px;padding:2px 6px;background:#000a}.slider .l{left:6px}.slider .r{right:6px}
.pair{display:flex;gap:8px}.pair figure{margin:0;flex:1}.pair img,.solo{width:100%}
.mark{margin-top:8px}.mark label{margin-right:12px}.mark input[type=text]{width:60%}textarea{width:100%;height:140px}
</style></head><body>
<h1>GPU round ${esc(status.date ?? '')}</h1>
<p>TS ${esc(status.ts ?? 'not recorded')}; Unity ${esc(status.unity ?? 'not recorded')}. Drag a slider or focus it and use the arrow keys.</p>
<ul>${runs}</ul>
${sections.join('\n')}
<h2>Your marks</h2><p>Copy this into a comment on <a href="${esc(issueUrl ?? '#')}">the round issue</a>.</p>
<textarea id="out" readonly></textarea><p><button id="copy">Copy</button></p>
<script>
for (const s of document.querySelectorAll('.slider')) {
  const top = s.querySelector('.top'), bar = s.querySelector('.bar'), img = top.querySelector('img');
  let f = 0.5;
  const set = (v) => {
    f = Math.min(1, Math.max(0, v));
    top.style.width = bar.style.left = (f * 100) + '%';
    img.style.width = s.clientWidth + 'px';
  };
  const at = (e) => set((e.clientX - s.getBoundingClientRect().left) / s.clientWidth);
  s.addEventListener('pointerdown', (e) => { s.setPointerCapture(e.pointerId); at(e); });
  s.addEventListener('pointermove', (e) => { if (e.buttons) at(e); });
  s.addEventListener('keydown', (e) => { if (e.key === 'ArrowLeft') set(f - 0.05); if (e.key === 'ArrowRight') set(f + 0.05); });
  addEventListener('resize', () => set(f));
  s.querySelector('img').addEventListener('load', () => set(f));
  set(f);
}
const out = document.getElementById('out');
const write = () => { out.value = [...document.querySelectorAll('.mark')].map((m) => {
  const v = m.querySelector('input:checked')?.value, note = m.querySelector('input[type=text]').value.trim();
  return v ? v + ' ' + m.dataset.key + (v === 'bad' && note ? ': ' + note : '') : null; }).filter(Boolean).join('\\n'); };
document.addEventListener('input', write);
document.getElementById('copy').onclick = () => { out.select(); navigator.clipboard?.writeText(out.value); };
</script></body></html>
`;
  fs.writeFileSync(path.join(outDir, 'index.html'), html);
  fs.writeFileSync(path.join(outDir, 'status.json'), JSON.stringify(status, null, 1) + '\n');
}

// ---- the command line: gh and the shoot ----

const gh = (...a) => {
  const r = spawnSync('gh', a, { encoding: 'utf8', maxBuffer: 64 << 20 });
  if (r.status !== 0) throw new Error(`gh ${a.slice(0, 3).join(' ')} failed: ${r.stderr.trim()}`);
  return r.stdout;
};
const ghJson = (...a) => JSON.parse(gh(...a));
const trustedHere = () => maintainers(fs.readFileSync(path.join(REPO, '.github', 'maintainers.txt'), 'utf8'));
const comments = (list) => (list ?? []).map((c) => ({ author: c.author?.login ?? '', body: c.body, url: c.url }));
const output = (k, v) => { if (process.env.GITHUB_OUTPUT) fs.appendFileSync(process.env.GITHUB_OUTPUT, `${k}=${v}\n`); };
const today = () => new Date().toISOString().slice(0, 10);
const GITHUB = `${process.env.GITHUB_SERVER_URL ?? 'https://github.com'}/`
  + `${process.env.GITHUB_REPOSITORY ?? 'drewkeriazes-personal/SnowboardAnywhere_Unity'}`;
const runUrl = () => (process.env.GITHUB_RUN_ID ? `${GITHUB}/actions/runs/${process.env.GITHUB_RUN_ID}` : 'a local run');

function hasSpot(pack, spot) {
  const dir = path.join(REPO, 'docs', 'compare', pack);
  return spot == null ? fs.existsSync(dir) : fs.existsSync(path.join(dir, spot, 'spot.json'));
}

function cmdPlan(argv) {
  const prs = ghJson('pr', 'list', '--label', LABEL, '--state', 'merged', '--limit', '200', '--json', 'number,title,body')
    .map((p) => ({ ...p, merged: true, comments: comments(ghJson('pr', 'view', String(p.number), '--json', 'comments').comments) }));
  const plan = planRound(prs, trustedHere(), hasSpot);
  for (const k of plan.keys) console.log(`${k.key.padEnd(36)} ${k.what}; from ${k.prs.map((n) => `#${n}`).join(', ')}`);
  if (plan.keys.length === 0) { console.log(`nothing pending: no merged PR is labelled ${LABEL}`); output('pending', 'false'); return 0; }
  if (argv.includes('--open')) {
    const run = { date: today(), id: process.env.GITHUB_RUN_ID ?? 'local', url: runUrl() };
    const url = gh('issue', 'create', '--title', `GPU round ${run.date}`, '--label', ROUND_LABEL, '--body', issueBody(plan, run)).trim();
    plan.issue = Number(url.split('/').pop());
    console.log(`round issue ${url}`);
    output('issue', String(plan.issue));
  }
  const out = argv.includes('--out') ? argv[argv.indexOf('--out') + 1] : null;
  if (out) fs.writeFileSync(out, JSON.stringify(plan, null, 1) + '\n');
  output('pending', 'true');
  output('plan', JSON.stringify(plan));
  return 0;
}

/** The TS checkout the TS column is shot from: branch, commit and how far behind origin/main (as of its last fetch). */
function tsState(ts) {
  const git = (...a) => spawnSync('git', ['-C', ts, ...a], { encoding: 'utf8' }).stdout?.trim() ?? '';
  const branch = git('branch', '--show-current') || 'detached', commit = git('log', '-1', '--format=%h %cs');
  const behind = Number(git('rev-list', '--count', 'HEAD..origin/main') || NaN);
  return { text: `${ts} on ${branch} at ${commit}, ${Number.isNaN(behind) ? 'origin/main unknown' : `${behind} commits behind origin/main`}`,
    current: branch === 'main' && behind === 0 };
}

function cmdShoot(argv) {
  const plan = checkPlan(JSON.parse(process.env.PLAN ?? 'null'));
  const unity = argv.includes('--unity') ? argv[argv.indexOf('--unity') + 1] : undefined;
  if (!process.env.SBA_TS_REPO) { console.log('SBA_TS_REPO (the TS checkout) is not set'); return 2; }
  const ts = path.resolve(process.env.SBA_TS_REPO);
  const tsNow = tsState(ts);
  const status = { date: today(), unity: spawnSync('git', ['-C', REPO, 'log', '-1', '--format=main at %h %cs'], { encoding: 'utf8' }).stdout.trim(),
    ts: tsNow.text, tsCurrent: tsNow.current, runs: [] };
  // stale stills of a spot (committed ones included) must not stand in for a failed shoot
  for (const [pack, spots] of Object.entries(plan.stills)) {
    for (const s of spots) fs.rmSync(path.join(REPO, 'docs', 'compare', 'unity', pack, s), { recursive: true, force: true });
  }
  let built = true;
  for (const c of shootCommands(plan, unity)) {
    if (c.what.startsWith('perf') && !built) { status.runs.push({ what: c.what, code: -1, note: 'no player' }); continue; }
    console.log(`::group::${c.what}: ${c.cmd.join(' ')}`);
    const r = spawnSync(c.cmd[0], c.cmd.slice(1), { cwd: REPO, stdio: 'inherit', env: { ...process.env, SBA_TS_REPO: ts } });
    console.log('::endgroup::');
    const code = r.status ?? -1;
    // perf exits 1 on a broken budget, which the page shows; only a missing report is a failed run
    const ok = c.what.startsWith('perf') ? fs.existsSync(path.join(REPO, 'docs', 'compare', 'unity', c.pack, 'perf.json')) : code === 0;
    if (c.what === 'player') built = ok;
    status.runs.push({ what: c.what, code, ok });
  }
  const issueUrl = plan.issue ? `${GITHUB}/issues/${plan.issue}` : null;
  writePage(plan, status, REPO, path.join(REPO, 'round'), issueUrl);
  output('status', JSON.stringify(status));
  console.log(`page: ${path.join(REPO, 'round', 'index.html')}`);
  return status.runs.every((r) => r.ok) ? 0 : 1;
}

function cmdReport([issue]) {
  if (!/^\d+$/.test(issue ?? '')) { console.log(`not an issue number: '${issue}'`); return 2; }
  const status = JSON.parse(process.env.STATUS || '{"runs":[]}');
  const run = runUrl();
  const lines = [
    status.runs.length ? `The shoot finished: ${run} (artifact \`gpu-round-${process.env.GITHUB_RUN_ID}\`, open \`index.html\`).`
      : `The shoot did not report back: ${run}. Its log says why; the lines above still need a verdict.`,
    '', `- Unity: ${status.unity ?? 'not recorded'}`,
    `- TS: ${status.ts ?? 'not recorded'}${status.ts && !status.tsCurrent ? ' **(not main at origin/main: the TS column may be stale)**' : ''}`,
    ...status.runs.map((r) => `- ${r.what}: ${r.ok ? 'ok' : `**failed** (exit ${r.code}${r.note ? `, ${r.note}` : ''})`}`),
  ];
  gh('issue', 'comment', String(issue), '--body', lines.join('\n'));
  return 0;
}

function fileCard(n, roundUrl) {
  // card_id.py reads the issues of all three repos: the workflow's token sees only this one, so it uses the board's
  // classic token, which can read the other public repos
  const token = process.env.BOARD_TOKEN || process.env.GH_TOKEN;
  const r = spawnSync(process.env.PYTHON ?? 'python', [path.join(REPO, 'tools', 'card_id.py'), 'BUG'],
    { encoding: 'utf8', env: { ...process.env, ...(token ? { GH_TOKEN: token } : {}) } });
  const id = (r.stdout ?? '').trim();
  if (!/^BUG-\d+$/.test(id)) {
    throw new Error(`tools/card_id.py BUG gave no id (exit ${r.status ?? r.error?.code}): ${(r.stderr ?? '').trim() || id}`);
  }
  const note = n.note || '(no note)';
  const body = [`From the GPU round ${roundUrl}: Drew marked \`${n.key}\` (${n.what}) bad.`, '', `> ${note}`, '',
    `Waited on by ${n.prs.map((p) => `#${p}`).join(', ')}.${n.url ? ` Mark: ${n.url}` : ''}`, '',
    '## Done when', `- [ ] \`${n.key}\` looks right against TS on the next GPU round (\`GPU round: \` line on the fix PR).`].join('\n');
  const url = gh('issue', 'create', '--title', `${id}: ${n.key}: ${note.slice(0, 80)}`, '--label', 'type: bug', '--label', 'status: ready',
    '--body', body).trim();
  if (process.env.BOARD_TOKEN) {
    const r = spawnSync('gh', ['project', 'item-add', '2', '--owner', 'drewkeriazes', '--url', url],
      { encoding: 'utf8', env: { ...process.env, GH_TOKEN: process.env.BOARD_TOKEN } });
    if (r.status !== 0) console.log(`::warning::${url} is not on the board: ${r.stderr.trim()}`);
  } else console.log(`::warning::${url} is not on the board: no BOARD_TOKEN`);
  return Number(url.split('/').pop());
}

function cmdApply([issue]) {
  if (!/^\d+$/.test(issue ?? '')) { console.log(`not an issue number: '${issue}'`); return 2; }
  // the marks are read from maintainers only, and the run is started only by one (WHO: the actor, in the workflow)
  const who = process.env.WHO;
  if (who && !trustedHere().includes(who)) { console.log(`${who} is not a maintainer: nothing to do`); return 0; }
  const read = () => ghJson('issue', 'view', String(issue), '--json', 'body,comments,state,url,labels');
  const it = read();
  if (!it.labels.some((l) => l.name === ROUND_LABEL)) { console.log(`#${issue} is not a ${ROUND_LABEL} issue`); return 0; }
  const { now, cleared, done } = decide(parseIssue(it.body), parseVerdicts(comments(it.comments), trustedHere()));
  if (now.length === 0) { console.log('no new verdicts'); return 0; }
  const cards = {};
  for (const n of now.filter((x) => x.verdict === 'bad')) cards[n.key] = fileCard(n, it.url);
  // ticks Drew made while the cards were filed are kept: the body is read again just before it is written
  gh('issue', 'edit', String(issue), '--body', markBody(read().body, now, cards));
  for (const n of now) console.log(`${n.key}: ${n.verdict}${cards[n.key] ? ` -> #${cards[n.key]}` : ''}`);
  const lines = parseIssue(markBody(it.body, now, cards));
  // a PR cleared on an earlier run has no line left without a verdict, so it has none in `now`
  for (const pr of cleared.filter((p) => now.some((n) => n.prs.includes(p)))) {
    const mine = lines.filter((l) => l.prs.includes(pr)).map((l) => `- \`${l.key}\`: ${l.verdict}${l.rest}`);
    const head = `GPU round ${it.url}: every item has a verdict, so \`${LABEL}\` is cleared.`;
    gh('pr', 'comment', String(pr), '--body', [head, '', ...mine].join('\n'));
    gh('pr', 'edit', String(pr), '--remove-label', LABEL);
  }
  if (done && it.state === 'OPEN') gh('issue', 'close', String(issue), '--comment', 'Every line has a verdict.');
  return 0;
}

const COMMANDS = { plan: cmdPlan, shoot: cmdShoot, report: cmdReport, apply: cmdApply };
if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [cmd, ...rest] = process.argv.slice(2);
  if (!COMMANDS[cmd]) {
    console.log('usage: node tools/gpu_round.mjs plan [--open] [--out <file>] | shoot [--unity <exe>] | report <issue> | apply <issue>');
    process.exit(2);
  }
  process.exit(COMMANDS[cmd](rest));
}
