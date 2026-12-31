#!/usr/bin/env python3
"""FEAT-172 repo rules from CLAUDE.md that sessions keep forgetting, checked on a PR's own changes.

python tools/ci/repo_rules.py --base <ref> [--head <ref>]

Fails (exit 1) on:
  - an em dash in a line the PR adds to a Markdown file ("No em dashes in prose");
  - a commit in the PR with a Co-Authored-By or session-link trailer ("Commit messages: plain");
  - a pointer in docs/wiki-map.md whose path is gone, or whose `path#Symbol` symbol is no longer in that file
    (the whole map is checked, since a PR that deletes or renames code is what breaks a pointer);
  - an added line that is not UTF-8, in any text file;
  - a change to the game with no line for the What's new page (news/README.md), unless a commit message says `News: none, <why>`;
  - a TS idiom (csharp_rules.py) on an added line of a new .cs file, unless the PR moved the line there from another file.
Warns only (exit 0), as a GitHub annotation, on an added .cs line with any other TS idiom, with one of several card ids in a comment,
or over 140 characters.
Only the PR's added lines and commits are judged, so older text on main never fails a PR. Standard library only.
"""
import argparse
import functools
import json
import os
import re
import subprocess
import sys

import csharp_rules

EM_DASH = "—"
TRAILERS = [
    re.compile(r"^\s*co-authored-by:", re.I | re.M),
    re.compile(r"claude\.ai/code/session", re.I),
    re.compile(r"^\s*(session|claude-session):\s*https?://", re.I | re.M),
]
# what ships in the player, and what in those folders does not
PLAYER = re.compile(r"^unity/(Assets|Packages/com\.snowboardanywhere\.\w+)/")
NOT_PLAYER = re.compile(r"/(Tests|PlayModeTests|Editor)/|\.(meta|asmdef|md)$")
RELEASE_TAG = re.compile(r"\d+\.\d+\.\d+")
NO_NEWS = re.compile(r"^News: none\b", re.I | re.M)
SHIPPED_BEFORE = "tools/release/shipped_before.json"
WIKI_MAP = "docs/wiki-map.md"
NOT_UTF8 = re.compile("[\udc80-\udcff]")
POINTER = re.compile(r"`([^`\s#]+(?:/[^`\s#]*|\.[A-Za-z]+))(?:#([^`]+))?`")


def git(*args, ok=(0,)):
    """git's output; a byte that is not UTF-8 becomes a lone surrogate, which NOT_UTF8 finds"""
    ran = subprocess.run(["git", "-c", "core.quotePath=false", *args], capture_output=True)
    if ran.returncode not in ok:
        ran.check_returncode()
    return ran.stdout.decode("utf-8", "surrogateescape")


def added_lines(base, head):
    """(path, new line number, text) for every line the PR adds, from base...head"""
    out = git("diff", "--unified=0", "--no-color", "--no-ext-diff", f"{base}...{head}")
    path, line, left, res = None, 0, 0, []
    for raw in out.split("\n"):
        if left and raw.startswith("+"):
            if path:
                res.append((path, line, raw[1:].rstrip("\r")))
            line, left = line + 1, left - 1
        elif raw.startswith("+++ "):
            # git ends the header of a path with a space in it with a tab
            path = raw[6:].rstrip("\t") if raw.startswith("+++ b/") else None
        elif raw.startswith("@@"):
            m = re.match(r"@@ -\S+ \+(\d+)(?:,(\d+))?", raw)
            line, left = int(m.group(1)), int(m.group(2) or 1)
    return res


def not_utf8(added, head):
    """(path, line) of each added line that is not UTF-8. A file with a NUL byte is binary (.gitattributes has git
    diff every .asset as text)."""
    bad = [(path, line) for path, line, text in added if NOT_UTF8.search(text)]
    binary = {path for path in {p for p, _ in bad} if "\0" in git("show", f"{head}:{path}")}
    return [(path, line) for path, line in bad if path not in binary]


def csharp_findings(added, base, head):
    """(kind, message, path, line) for the added C# lines: idioms before the shape warnings, errors last"""
    lines = {}
    for path, line, text in added:
        if path.endswith(".cs"):
            lines.setdefault(path, {})[line] = text.strip()
    if not lines:
        return []
    fork = git("merge-base", base, head).strip()
    new = set(git("diff", "-M", "--name-only", "--diff-filter=A", fork, head).split("\n"))

    # a split of an unconverted file moves its lines as they are (csharp-conventions.md, rule 11)
    moved = {raw[1:].strip() for raw in git("diff", "-M", "--unified=0", fork, head, "--", "*.cs").split("\n") if raw.startswith("-")}

    @functools.lru_cache(maxsize=None)
    def interfaces():
        # as they were before the PR: a lowercase interface member the PR adds excuses nobody
        files = git("grep", "-lE", "interface +I", fork, "--", "*.cs", ok=(0, 1))  # 1: none
        return csharp_rules.interface_members(git("show", name) for name in files.splitlines())

    idioms, shape = [], []
    for path, mine in lines.items():
        text = git("show", f"{head}:{path}")
        for n, msg in csharp_rules.idioms(path, text, interfaces):
            if n in mine:
                idioms.append(("error" if path in new and mine[n] not in moved else "warning", msg, path, n))
        shape += [("warning", msg, path, n) for n, msg in csharp_rules.shape(text) if n in mine]
    return sorted(idioms + shape, key=lambda f: f[0] == "error")


def wiki_map_breaks(root="."):
    """(line, message) for each pointer in the wiki map that no longer resolves"""
    path = os.path.join(root, WIKI_MAP)
    if not os.path.exists(path):
        return []
    res = []
    with open(path, encoding="utf-8", errors="replace") as f:
        for n, text in enumerate(f, 1):
            for target, symbol in POINTER.findall(text):
                full = os.path.join(root, target)
                if not os.path.exists(full):
                    res.append((n, f"{target} does not exist"))
                elif symbol and os.path.isfile(full):
                    with open(full, encoding="utf-8", errors="replace") as g:
                        if symbol not in g.read():
                            res.append((n, f"{symbol} is not in {target}"))
    return res


def card_ids(paths):
    return {os.path.basename(p)[:-len(".json")] for p in paths if p.startswith("news/") and p.endswith(".json")}


def released_news(head):
    """The cards whose line is out already: a change to one of those files is never listed under the next release."""
    ids = set()
    if git("ls-tree", "--name-only", head, SHIPPED_BEFORE).strip():
        ids.update(*json.loads(git("show", f"{head}:{SHIPPED_BEFORE}")).values())
    tags = [t for t in git("tag", "--merged", head, "--sort=-v:refname").split() if RELEASE_TAG.fullmatch(t)]
    return ids | card_ids(git("ls-tree", "-r", "--name-only", tags[0], "news/").splitlines() if tags else [])


def missing_news(base, head):
    """The first file of the game a PR changes without a line of its own for the What's new page, or None"""
    changed = git("diff", "--name-only", "--no-renames", f"{base}...{head}").splitlines()
    game = [p for p in changed if PLAYER.match(p) and not NOT_PLAYER.search(p)]
    if not game or NO_NEWS.search(git("log", "--format=%B", f"{base}..{head}")) or card_ids(changed) - released_news(head):
        return None
    return game[0]


def annotate(kind, msg, path=None, line=None):
    loc = f" file={path}" + (f",line={line}" if line else "") if path else ""
    print(f"::{kind}{loc}::{msg}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True)
    ap.add_argument("--head", default="HEAD")
    a = ap.parse_args()
    fails = 0
    added = added_lines(a.base, a.head)

    # 1. C#: first, so its many warnings never push a failure out of the log's end, which the PR reviewer reads
    for kind, msg, path, line in csharp_findings(added, a.base, a.head):
        fails += kind == "error"
        annotate(kind, msg, path, line)

    # 2. lines that are not UTF-8
    for path, line in not_utf8(added, a.head):
        fails += 1
        annotate("error", "Not UTF-8: an editor or a tool saved this line in another encoding. Save the file as UTF-8.", path, line)

    # 3. em dashes in added Markdown lines
    for path, line, text in added:
        if path.endswith(".md") and EM_DASH in text:
            fails += 1
            annotate("error", "Em dash in prose (CLAUDE.md: no em dashes). Use a comma, colon, parentheses or a new sentence.", path, line)

    # 4. commit trailers
    log = git("log", "--format=%H%x00%s%x00%B%x1e", f"{a.base}..{a.head}")
    for entry in filter(None, (e.strip("\n") for e in log.split("\x1e"))):
        sha, subject, body = entry.split("\x00", 2)
        for pat in TRAILERS:
            if pat.search(body):
                fails += 1
                annotate("error", f"Commit {sha[:8]} ({subject[:60]}) has a Co-Authored-By or session trailer. "
                         "CLAUDE.md: plain commit messages. Reword it (git rebase, then push with --force-with-lease).")
                break

    # 5. a line for the What's new page
    unsaid = missing_news(a.base, a.head)
    if unsaid:
        fails += 1
        annotate("error", "This PR changes the game and brings no line for the What's new page. Add news/<card id>.json (news/README.md; a "
                 "card whose file is already in a release takes a second one, FEAT-923-b.json), or, when a player sees and feels nothing, "
                 "put `News: none, <why>` on a line of its own in a commit message.", unsaid)

    # 6. wiki map pointers
    for line, msg in wiki_map_breaks():
        fails += 1
        annotate("error", f"Broken pointer in {WIKI_MAP}: {msg}. Point it at the code's new home in this PR.", WIKI_MAP, line)

    print(f"repo rules: {fails} failure(s)")
    return 1 if fails else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(errors="backslashreplace")  # a commit subject can hold a byte that is not UTF-8
    sys.exit(main())
