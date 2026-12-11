// What each card is worth to parity: the open and gap rows of docs/parity-audit.md's feature and check
// sections (2 to 5), counted per card of this repo named in the row's last cell. claim.mjs takes the card that closes
// the most rows first, because the office's job is to bring the Unity game to TS parity (docs/port-decisions.md >
// After the port catches up).

const OPEN = new Set(['open', 'gap']);
const SECTIONS = /^## [2-5]\./;

/** Card number -> open and gap rows it covers, from the audit's Markdown. A card of another repo (`MapPacker#278`) is not counted. */
export function parityRows(md) {
  const rows = new Map();
  let inScope = false;
  for (const line of md.split('\n')) {
    if (line.startsWith('## ')) inScope = SECTIONS.test(line);
    if (!inScope || !line.startsWith('|')) continue;
    const cells = line.split('|').slice(1, -1).map((c) => c.trim());
    if (cells.length < 3 || !OPEN.has(cells[1])) continue;
    for (const [, before, n] of cells[cells.length - 1].matchAll(/(\w*)#(\d+)/g)) {
      if (before) continue;
      rows.set(Number(n), (rows.get(Number(n)) ?? 0) + 1);
    }
  }
  return rows;
}

