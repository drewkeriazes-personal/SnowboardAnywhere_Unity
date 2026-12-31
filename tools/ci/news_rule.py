"""repo_rules.py's rule for the What's new page: whoever changes the game brings a line for it (news/README.md).

A PR may be a batch of merged card branches, so each branch answers for its own commits: with a news file no release
holds yet, or with `News: none, <why>` on a line of a commit message. The batch may answer for a card: with a file named
for it, or `News: none for FEAT-9, <why>`.
"""
import json
import os
import re

# what ships in the player, and what in those folders does not
PLAYER = re.compile(r"^unity/(Assets|Packages/com\.snowboardanywhere\.\w+)/")
NOT_PLAYER = re.compile(r"/(Tests|PlayModeTests|Editor)/|\.(meta|asmdef|md)$")
RELEASE_TAG = re.compile(r"\d+\.\d+\.\d+")
SHIPPED_BEFORE = "tools/release/shipped_before.json"
ID = r"(?:FEAT|BUG|DATA)-\d+"
IDS = rf"(?:{ID}(?:, | and )?)+"
CARDS = re.compile(rf"^{IDS}", re.M)  # the cards a commit is for, before its colon
NONE = re.compile(rf"^News: none\b(?! for {ID})", re.I | re.M)
NONE_FOR = re.compile(rf"^News: none for ({IDS})", re.I | re.M)


class Branch:
    """commits that answer for themselves"""
    def __init__(self, name, message=""):
        self.name, self.cards, self.files, self.none = name, [], set(), bool(NONE.search(message))
        self.add_cards(message)

    def add_cards(self, text):
        for found in CARDS.findall(text):
            self.cards += [c for c in re.findall(ID, found) if c not in self.cards]

    def add(self, message, files):
        self.add_cards(message.split("\n")[0])
        self.files.update(files)
        self.none |= bool(NONE.search(message))


def branches(git, base, head):
    """The PR's own commits (apart by card in a batch) and each branch merged into it, but main; and every message"""
    main = ["origin/main"] if git("for-each-ref", "refs/remotes/origin/main") else []
    log = git("log", "--no-renames", "--name-only", "--format=%x1e%H%x1f%P%x1f%B%x1f", head, "--not", base, *main)
    commits = {}
    for entry in log.split("\x1e")[1:]:
        sha, parents, message, files = entry.split("\x1f")
        commits[sha] = parents.split(), message, files.split("\n")
    seen, merged = set(), []

    def walk(tip, branch_of):
        line = []
        while tip in commits and tip not in seen:
            line.append(tip)
            tip = commits[tip][0][0] if commits[tip][0] else None
        for sha in reversed(line):  # oldest first, so a branch never answers for what was there before its merge
            seen.add(sha)
            parents, message, files = commits[sha]
            for parent in parents[1:]:
                branch = Branch(f"The branch of \"{message.splitlines()[0]}\"", message)
                walk(parent, lambda _, b=branch: b)
                if branch.files:
                    merged.append(branch)
            if len(parents) < 2:
                branch_of(message).add(message, files)

    own = {}

    def own_branch(message):
        cards = CARDS.match(message)
        return own.setdefault(cards and cards[0], Branch("This branch's own commits"))

    walk(git("rev-parse", head).strip(), own_branch)
    if not merged:
        whole = Branch("This PR")
        for branch in own.values():
            whole.cards += branch.cards
            whole.files |= branch.files
            whole.none |= branch.none
        own = {None: whole}
    return [*own.values(), *merged], [message for _, message, _ in commits.values()]


def news_ids(paths):
    return {os.path.basename(p)[:-len(".json")] for p in paths if p.startswith("news/") and p.endswith(".json")}


def card_of(news_id):
    """FEAT-923 for FEAT-923-b; a name from before the news files is its own"""
    card = re.match(ID, news_id)
    return card[0] if card else news_id


def released(git, head):
    """The files any release holds, in this history or not: what they say now is never listed under the next one."""
    ids = set()
    if git("ls-tree", "--name-only", head, SHIPPED_BEFORE).strip():
        ids.update(*json.loads(git("show", f"{head}:{SHIPPED_BEFORE}")).values())
    for tag in git("tag").split():
        if RELEASE_TAG.fullmatch(tag):
            ids |= news_ids(git("ls-tree", "-r", "--name-only", f"refs/tags/{tag}", "news/").splitlines())
    return ids


def missing(git, base, head):
    """(who, a file of the game it changes) for each branch that brings no line"""
    kept = git("diff", "--name-only", "--no-renames", "--diff-filter=d", f"{base}...{head}").splitlines()
    changed = git("diff", "--name-only", "--no-renames", f"{base}...{head}").splitlines()
    game = [p for p in changed if PLAYER.match(p) and not NOT_PLAYER.search(p)]
    if not game:
        return []
    brought = news_ids(kept) - released(git, head)
    asked, messages = branches(git, base, head)
    excused = {c for m in messages for found in NONE_FOR.findall(m) for c in re.findall(ID, found.upper())}
    res = []
    for branch in asked:
        first = next((p for p in game if p in branch.files), None)
        others = {c for b in asked if b is not branch for c in b.cards} - set(branch.cards)
        named = {i for i in brought if card_of(i) in branch.cards}
        mine = {i for i in brought & news_ids(branch.files) if card_of(i) not in others}
        if first and not branch.none and not named | mine and not excused & set(branch.cards):
            res.append((", ".join(branch.cards) if branch.cards and branch.name != "This PR" else branch.name, first))
    return res
