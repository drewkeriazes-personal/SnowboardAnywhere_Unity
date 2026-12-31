// The What's new page's data and the release notes' lines, from the news files (news/README.md). From the repo root:
//   node tools/release/whats_new.mjs [--version X.Y.Z]   writes unity/Assets/StreamingAssets/whats-new.json (gitignored)
//   node tools/release/whats_new.mjs --notes X.Y.Z       prints what X.Y.Z brings, as Markdown; nothing when it brings nothing
//   node tools/release/whats_new.mjs --check             only checks the news files; needs no git
// A line's release is the first release tag whose tree holds its file. --version is the release being built, which gets the
// lines no tag holds yet; without it they stay under a null version. --root <dir> reads another checkout.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const OUT = 'unity/Assets/StreamingAssets/whats-new.json';
/** what came out before there were news files: version to card ids, best first. Frozen: a new file never goes in it. */
const BEFORE = 'tools/release/shipped_before.json';
const VERSION = /^\d+\.\d+\.\d+$/;
const ID = /^(FEAT|BUG|DATA)-\d+(-[a-z0-9]+)?$/;
const DOES = ['nothing', 'switch', 'park', 'pipe', 'lamps', 'gear', 'replay'];
/** what else a card may hold, and its kind (FunEntry.cs says what each is for) */
const FIELDS = {
  does: 'string', row: 'string', on: 'string', off: 'string', alsoOn: 'string', needs: 'string', then: 'string', foundAt: 'string',
  onAtFirst: 'boolean', realisticOnly: 'boolean', needsSwing: 'boolean', keyWords: 'string', actions: 'array',
};
/** Markdown, rich text, a link (github.com alone too), a card or a mention: the lines go into the public release notes and into the game's labels */
const MARKUP = /[<>[\]*_`#@\\\u2014]|:\/\/|\b(FEAT|BUG|DATA|EPIC)-\d|\w\.[a-z]{2}/i;
const TITLE_MOST = 40, LINE_MOST = 140;

const newer = (a, b) => b.localeCompare(a, 'en', { numeric: true });
const kind = (v) => (Array.isArray(v) ? 'array' : typeof v);

/** what is wrong with one news file, [] for nothing */
export function problems(id, news, before = []) {
  const wrong = [];
  if (!ID.test(id) && !before.includes(id)) wrong.push('the file is named for its card: FEAT-923.json, or FEAT-923-b.json for a second line');
  for (const [name, most] of [['title', TITLE_MOST], ['line', LINE_MOST]]) {
    const text = news[name];
    if (typeof text !== 'string' || !text.trim()) { wrong.push(`no ${name}`); continue; }
    if (text.length > most) wrong.push(`the ${name} is ${text.length} letters, over ${most}`);
    if (MARKUP.test(text) || /[\r\n]/.test(text)) wrong.push(`the ${name} is plain text: no links, card numbers, Markdown or long dashes`);
  }
  if (typeof news.line === 'string' && !/[.!?]$/.test(news.line)) wrong.push('the line is a sentence and ends as one');
  for (const [name, value] of Object.entries(news)) {
    if (name === 'title' || name === 'line') continue;
    if (!FIELDS[name]) wrong.push(`there is no '${name}'`);
    else if (kind(value) !== FIELDS[name]) wrong.push(`${name} is a ${kind(value)}, not a ${FIELDS[name]}`);
    else if (news.does === undefined) wrong.push(`${name} is for a card: say what its button does ("does": ${DOES.join(', ')})`);
  }
  if (news.does !== undefined && !DOES.includes(news.does)) wrong.push(`does is one of ${DOES.join(', ')}`);
  if ((news.does === 'switch') !== (news.row !== undefined)) wrong.push('a switch, and only a switch, names its settings row');
  if (news.then !== undefined && news.then !== 'trial') wrong.push('then is trial or left out');
  if ((news.keyWords === undefined) !== (news.actions === undefined)) wrong.push('keyWords and actions go together');
  return wrong;
}

const read = (file) => JSON.parse(fs.readFileSync(file, 'utf8'));
const isNews = (file) => file.endsWith('.json');
const idOf = (file) => path.posix.basename(file, '.json');

/** every news file as id to contents; throws with everything that is wrong in any of them */
export function readNews(root) {
  const dir = path.join(root, 'news');
  const before = Object.values(read(path.join(root, BEFORE))).flat();
  const news = new Map(), wrong = [];
  for (const file of fs.readdirSync(dir, { recursive: true }).map((f) => f.replaceAll('\\', '/')).filter(isNews)) {
    const id = idOf(file);
    try {
      if (news.has(id)) throw new Error('a second file of this name');
      const item = read(path.join(dir, file));
      if (kind(item) !== 'object' || item === null) throw new Error('not a JSON object');
      const bad = problems(id, item, before);
      if (bad.length) throw new Error(bad.join('; '));
      news.set(id, item);
    } catch (e) { wrong.push(`news/${file}: ${e.message}`); }
  }
  if (wrong.length) throw new Error(wrong.join('\n'));
  return news;
}

/** the releases in this commit's history, oldest first, each with the ids of the lines it is the first to hold */
function shipped(root, git) {
  const before = read(path.join(root, BEFORE));
  if (git('rev-parse', '--is-shallow-repository') === 'true')
    throw new Error('a shallow checkout has no history to date the news by: fetch it all, with the tags (fetch-depth: 0)');
  const releases = git('for-each-ref', '--merged', 'HEAD', '--format=%(refname:short) %(creatordate:short)', 'refs/tags').split('\n')
    .map((l) => l.split(' ')).filter(([v]) => VERSION.test(v)).map(([version, day]) => ({ version, day, ids: before[version] ?? [] }))
    .sort((a, b) => newer(b.version, a.version));
  const missing = Object.keys(before).filter((v) => !releases.some((r) => r.version === v));
  if (missing.length) throw new Error(`no release tag ${missing.join(', ')} in this commit's history: git fetch --tags`);
  // no tag up to the last of those has a news folder to look in
  const last = Object.keys(before).sort(newer)[0];
  const seen = new Set(Object.values(before).flat());
  for (const r of releases) {
    if (last && newer(r.version, last) >= 0) continue;
    const held = git('ls-tree', '-r', '--name-only', r.version, 'news/').split('\n').filter(isNews).map(idOf);
    r.ids = held.filter((id) => !seen.has(id)).sort(newer);
    for (const id of r.ids) seen.add(id);
  }
  return { releases, seen };
}

/** why this commit can't be released as the version, or null */
function refusal(version, releases, waiting, git) {
  if (!VERSION.test(version)) return `the version is '${version}', not X.Y.Z`;
  const last = releases.at(-1)?.version;
  if (!last || newer(version, last) < 0) return null;
  // the same version again at its own tag is a re-run of a release's last jobs
  if (last !== version || git('rev-parse', `${version}^{commit}`) !== git('rev-parse', 'HEAD'))
    return `${version} is not above ${last}, the last release here`;
  return waiting.length ? `${version} is out without ${waiting.join(', ')}` : null;
}

/**
 * the page's data: the releases that brought something, newest first, the lines no release has yet under a null version. A
 * version that can't be released throws, or by hand is no release: a warning, and the lines still wait for one.
 */
export function whatsNew(root, version = null, byHand = false) {
  const git = (...a) => execFileSync('git', a, { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] }).trim();
  const news = readNews(root);
  const { releases, seen } = shipped(root, git);
  const ids = [...news.keys()].filter((id) => !seen.has(id)).sort(newer);
  const why = version === null ? null : refusal(version, releases, ids, git);
  if (why && !byHand) throw new Error(why);
  if (why) {
    console.warn(`::warning::What's new: ${why}. A build by hand goes on, with its page as before a release: never publish it`);
    version = null;
  }
  // the day its tag will have
  const next = { version, day: version === null ? null : git('log', '-1', '--format=%cs', 'HEAD'), ids };
  return {
    version,
    releases: [...releases, next].reverse().map(({ ids, ...release }) => {
      const lines = ids.filter((id) => news.has(id)).map((id) => ({ id, ...news.get(id) }));
      return { ...release, news: [...lines.filter((n) => n.does), ...lines.filter((n) => !n.does)] };
    }).filter((r) => r.news.length),
  };
}

const brought = (data, version) => data.releases.find((r) => r.version === version)?.news ?? [];

/** what a release brings, for its notes; '' for nothing */
export function notes(root, version) {
  const news = brought(whatsNew(root, version), version);
  return news.length ? `## What's new\n${news.map((n) => `- **${n.title}**: ${n.line}\n`).join('')}` : '';
}

/** writes the page's data and says in the log what this build adds */
export function write(root, version = null, byHand = false) {
  const data = whatsNew(root, version, byHand);
  fs.writeFileSync(path.join(root, OUT), JSON.stringify(data, null, 1) + '\n');
  const news = brought(data, data.version), what = data.version ?? 'The next version';
  console.log(news.length ? `What's new: ${what} brings ${news.map((n) => n.id).join(', ')}`
    : `${data.version ? '::notice::' : ''}What's new: ${what} brings nothing a player sees`);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const after = (flag) => { const i = process.argv.indexOf(flag); return i < 0 ? null : process.argv[i + 1] ?? ''; };
  const root = path.resolve(after('--root') ?? path.join(path.dirname(fileURLToPath(import.meta.url)), '..', '..'));
  try {
    if (process.argv.includes('--check')) console.log(`${readNews(root).size} news files`);
    else if (after('--notes') !== null) process.stdout.write(notes(root, after('--notes')));
    else write(root, after('--version'));
  } catch (e) {
    console.error(`::error::What's new: ${e.message}`);
    process.exit(1);
  }
}
