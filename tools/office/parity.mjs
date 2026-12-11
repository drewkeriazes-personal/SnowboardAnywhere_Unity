// What each card is worth to parity: the unfinished rows of docs/parity-audit.md's feature and check sections (2 to 5),
// counted per card of this repo named in the row's Card cell. claim.mjs takes the card that closes the most rows first,
// because the office's job is to bring the Unity game to TS parity (docs/port-decisions.md > After the port catches up).
// Sections 2 to 4 judge a row in an Outcome column (open, gap); section 5 in a Coverage column (partly, not ported).

const UNFINISHED = { outcome: (v) => v === 'open' || v === 'gap', coverage: (v) => /^(partly|not ported)\b/.test(v) };
const SECTIONS = /^## [2-5]\./;

const cellsOf = (line) => line.split('|').slice(1, -1).map((c) => c.trim());

/** Card number -> unfinished rows it covers, from the audit's Markdown. A card of another repo (`MapPacker#278`) is not counted. */
export function parityRows(md) {
  const rows = new Map();
  let inScope = false;
  let judge = -1;
  let card = -1;
  let unfinished = null;
  for (const raw of md.split('\n')) {
    const line = raw.trimEnd();
    if (line.startsWith('## ')) { inScope = SECTIONS.test(line); judge = -1; continue; }
    if (!inScope || !line.startsWith('|')) { judge = -1; continue; }
    const cells = cellsOf(line);
    if (judge < 0) { // a table's header row says which column judges the row and which names its card
      const names = cells.map((c) => c.toLowerCase());
      judge = names.findIndex((n) => n in UNFINISHED);
      card = names.indexOf('card');
      unfinished = judge >= 0 ? UNFINISHED[names[judge]] : null;
      if (judge < 0) judge = Infinity; // a table with neither column: skip its rows
      continue;
    }
    if (!unfinished || card < 0 || !unfinished(cells[judge] ?? '')) continue;
    for (const [, before, n] of (cells[card] ?? '').matchAll(/(\w*)#(\d+)/g)) {
      if (before) continue;
      rows.set(Number(n), (rows.get(Number(n)) ?? 0) + 1);
    }
  }
  return rows;
}
