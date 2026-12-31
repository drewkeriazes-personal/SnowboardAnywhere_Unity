# News: what each change brings a player

A PR that changes what a player sees, hears or feels adds one file here, named for its card. That is the only step: the release works out its version and day from the tags (`tools/release/whats_new.mjs`), and the file becomes a line on the What's new page, in the release's notes and on the public downloads page.

**A small change** (a fix, a better look), `news/FEAT-717.json`:

```json
{
  "title": "Tidier boundary ropes",
  "line": "The boundary rope is one clean line, however far away you see it."
}
```

**A card**, for something to try, has `does` as well: what its button does.

```json
{
  "title": "Riders in the park",
  "line": "Some other riders now hit the jumps, and the rest share your runs and lifts.",
  "does": "switch",
  "row": "otherRiders"
}
```

- `title`: up to 40 letters. `line`: one plain sentence for a player, up to 140 letters. Plain text: no links, card numbers, Markdown or long dashes, because the lines are public.
- `does`: `switch` (a setting, named by `row`), `park`, `pipe`, `lamps`, `gear`, `replay`, or `nothing` for a move with no button. Make a card only of what a player could miss and would want to try; the menu counts cards as NEW and the lift tips name them.
- A card's other fields: `on`, `off` and `alsoOn` (the row's values when they are not true and false), `needs`, `then`, `onAtFirst`, `realisticOnly`, `needsSwing`, `foundAt`, and `keyWords` with `actions` for the keys it names. `FunEntry` in `unity/Assets/Game/UI/FunStuff/FunList.cs` says what each is for; `butters.json` and `challenge-ghosts.json` show most of them.
- **Never rename a file:** its name is what a save holds, and what dates it. Fix its words at any time; its release stays.
- **More for a card whose line is already out** is a second file: `FEAT-717-b.json`.
- **Nothing for a player to notice?** Put `News: none, <why>` on a line of its own in a commit message. CI fails a PR that changes the game and has neither. In a batch, each merged card branch answers for itself; the batch can add the card's file, or say `News: none for FEAT-717, <why>`. Deleting a file, or editing one a release holds, is no answer.

`node tools/release/whats_new.mjs --check` checks the files, and `node tools/release/whats_new.mjs --notes 9.9.9` prints what the next release will say.
