// Builds the Decision queue issue (office skill, Report step 4) from GitHub, so it never goes stale by hand:
// the ready PRs in merge order, each PR's taste calls and `Needs Drew:` line, recent merged PRs' taste calls,
// everything labelled `gpu: pending`, open GPU round issues, and the stop list (`human assistance requested`).
//
//   node tools/office/queue.mjs           # print the body
//   node tools/office/queue.mjs --write   # replace the body of the open issue titled `Decision queue` (made if none)
//   --days <n>                            # merged PRs from the last n days (default 7)
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const REPO = 'drewkeriazes-personal/SnowboardAnywhere_Unity';
const TITLE = 'Decision queue';
const DAY_MS = 86400000;

const ghJson = (path, args = []) =>
  JSON.parse(execFileSync('gh', ['api', '--paginate', '--slurp', path, ...args], { encoding: 'utf8', maxBuffer: 64 << 20 })).flat();

const hasLabel = (item, name) => item.labels.some((l) => l.name === name);

/** A PR body's taste call and `Needs Drew:` lines, trimmed of list markers. */
export function decisionLines(body) {
  const lines = (body ?? '').split(/\r?\n/).map((l) => l.replace(/^\s*(?:[-*]|\d+\.)\s+/, '').trim());
  return {
    taste: lines.filter((l) => /taste call/i.test(l) && !/^#|^taste calls?:\s*none\.?$|taste calls above/i.test(l)),
    needs: lines.flatMap((l, i) => {
      if (!/^\**needs drew:?\**/i.test(l) || /needs drew:?\**\s*nothing/i.test(l)) return [];
      if (/^\**needs drew:?\**\s*$/i.test(l)) {  // a bare heading: its list follows, up to the next blank line
        const end = lines.indexOf('', i + 1);
        const items = lines.slice(i + 1, end < 0 ? undefined : end);
        return items.length ? [`Needs Drew: ${items.join('; ')}`] : [];
      }
      return [l];
    }),
  };
}

/** Ready PRs in merge order: standalone PRs first (oldest first), then each stack, bottom PR first, and anything
 * that conflicts with its base (`mergeable_state` "dirty", from the single-PR endpoint) last, its whole stack with it. */
export function mergeOrder(prs) {
  const ready = [...prs].filter((p) => !p.draft).sort((a, b) => a.number - b.number);
  const onTop = (p) => ready.filter((q) => q.base.ref === p.head.ref);
  const roots = ready.filter((p) => !ready.some((q) => q.head.ref === p.base.ref));
  const stack = (p, seen = new Set([p])) =>
    [p, ...onTop(p).filter((q) => !seen.has(q) && seen.add(q)).flatMap((q) => stack(q, seen))];
  const stacks = roots.map((p) => stack(p));
  const dirty = (s) => s.some((p) => p.mergeable_state === 'dirty');
  const rank = (s) => (dirty(s) ? 2 : s.length > 1 ? 1 : 0);
  return stacks.map((s, i) => [s, i]).sort(([a, i], [b, j]) => rank(a) - rank(b) || i - j).flatMap(([s]) => s);
}

/** The queue body. `data`: { prs (open), merged (closed PRs), issues (open, PRs included), pending (labelled
 * `gpu: pending`, open or closed), now (ms), days }. */
export function buildQueue({ prs, merged, issues, pending = [], now, days = 7 }) {
  const out = [`What waits on Drew, built by \`node tools/office/queue.mjs --write\` (office skill, Report step 4). Updated ${new Date(now).toISOString().slice(0, 16).replace('T', ' ')} UTC.`, ''];

  const order = mergeOrder(prs);
  out.push('## Merge order (ready PRs)');
  if (!order.length) out.push('None.');
  order.forEach((p, i) => {
    const stacked = p.base.ref !== 'main' ? ` **stacked on ${p.base.ref}**` : '';
    const pending = hasLabel(p, 'gpu: pending') ? ' Label `gpu: pending`.' : '';
    const conflict = p.mergeable_state === 'dirty' ? ' **Conflicts with its base.**' : '';
    out.push(`${i + 1}. **#${p.number}** ${p.title}${stacked}.${conflict}${pending}`);
  });
  const drafts = prs.filter((p) => p.draft);
  if (drafts.length) out.push('', `Drafts, still being built: ${drafts.map((p) => `#${p.number}`).join(', ')}.`);

  const since = now - days * DAY_MS;
  const recent = merged.filter((p) => p.merged_at && Date.parse(p.merged_at) >= since).sort((a, b) => b.number - a.number);
  out.push('', '## Taste calls');
  let any = false;
  for (const p of [...order, ...recent]) {
    for (const t of decisionLines(p.body).taste) { out.push(`- #${p.number}${p.merged_at ? ' (merged)' : ''}: ${t}`); any = true; }
  }
  if (!any) out.push('None.');
  if (recent.length) out.push('', `Merged in the last ${days} days: ${recent.map((p) => `#${p.number}`).join(', ')}.`);

  out.push('', '## Needs Drew');
  any = false;
  const needs = new Map();  // the same ask on several PRs is listed once
  for (const p of [...order, ...recent]) {
    for (const n of decisionLines(p.body).needs) {
      const text = n.replace(/^\**needs drew:?\**\s*/i, '');
      needs.set(text, [...(needs.get(text) ?? []), `#${p.number}`]);
    }
  }
  for (const [text, refs] of needs) { out.push(`- ${refs.join(', ')}: ${text}`); any = true; }
  const gpu = [...pending].sort((a, b) => a.number - b.number);
  if (gpu.length) { out.push(`- GPU round list (\`gpu: pending\`, ${gpu.length}): ${gpu.map((i) => `#${i.number}`).join(', ')}.`); any = true; }
  for (const r of issues.filter((i) => hasLabel(i, 'gpu round'))) { out.push(`- Open GPU round: #${r.number} ${r.title}.`); any = true; }
  if (!any) out.push('Nothing.');

  out.push('', '## Stops');
  const stops = issues.filter((i) => hasLabel(i, 'human assistance requested'));
  out.push(...(stops.length ? stops.map((i) => `- #${i.number} ${i.title}`) : ['None.']));
  return out.join('\n') + '\n';
}

function main(argv) {
  const daysAt = argv.indexOf('--days');
  const days = daysAt >= 0 ? Number(argv[daysAt + 1]) : 7;
  const r = `repos/${REPO}`;
  const body = buildQueue({
    // the list endpoint has no mergeable state, so each ready PR is read on its own (GitHub may still be computing it)
    prs: ghJson(`${r}/pulls?state=open&per_page=100`).map((p) => (p.draft ? p : ghJson(`${r}/pulls/${p.number}`)[0])),
    merged: ghJson(`${r}/pulls?state=closed&sort=updated&direction=desc&per_page=100`).filter((p) => p.merged_at),
    issues: ghJson(`${r}/issues?state=open&per_page=100`),
    pending: ghJson(`${r}/issues?state=all&labels=${encodeURIComponent('gpu: pending')}&per_page=100`),
    now: Date.now(),
    days,
  });
  if (!argv.includes('--write')) { process.stdout.write(body); return; }
  const queue = ghJson(`${r}/issues?state=open&per_page=100`).find((i) => !i.pull_request && i.title === TITLE);
  // the body goes on stdin: as an argument it passes Windows' 32,767 character command line once the queue is long
  const args = ['api', '-X', queue ? 'PATCH' : 'POST', queue ? `${r}/issues/${queue.number}` : `${r}/issues`, '--input', '-',
    '-q', '.html_url'];
  const input = JSON.stringify(queue ? { body } : { body, title: TITLE });
  process.stdout.write(execFileSync('gh', args, { encoding: 'utf8', input }));
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) main(process.argv.slice(2));
