"""TS idioms, card ids and long lines in C# (docs/dev/csharp-conventions.md), found in one file's text.

repo_rules.py passes in each changed file and the lines the PR added. The whole file is read, not the diff, so an
idiom named in a comment or a string is never a hit. Standard library only.
"""
import re

LINE_MAX = 140
STYLE = "docs/dev/csharp-conventions.md > C# conventions"
SHAPE = "docs/dev/csharp-conventions.md > Code architecture"

TESTS = re.compile(r"Tests/")
# where a result must match TS bit for bit: the sim, seeded placement, and the parity tests
JS_MATH_HOMES = re.compile(r"com\.snowboardanywhere\.sim/|Game/Trees/Generation/|Game/People/|Tests/")

# {code} in an interpolated string; the code may hold plain strings
HOLE = r'\{(?!\{)(?:"[^"\n]*"|[^{}"])*\}'
TOKENS = re.compile(rf"""
    (?P<comment> //[^\n]* | /\*.*?(?:\*/|\Z) )
  | (?P<interpolated> (?:\$@|@\$)"(?:\{{\{{|{HOLE}|[^"]|"")*" | \$"(?:\\.|\{{\{{|{HOLE}|[^"\\\n])*" )
  | @"(?:[^"]|"")*"
  | "(?:\\.|[^"\\\n])*"
  | '(?:\\[^'\n]+|\\'|[^'\\\n])'""", re.S | re.X)
INTERPOLATED = re.compile(rf"\{{\{{|(?P<hole>{HOLE})|[^\n]")
MODIFIER = (r"(?:static|readonly|const|volatile|virtual|override|abstract|sealed|new|extern|unsafe|async|partial"
            r"|event|delegate|ref)\b")
# `public`, modifiers, a type (a tuple or a name; generics and [] are blanked first), then a lowercase name, which
# may follow PascalCase ones in `public double X, y;`
MEMBER = re.compile(rf"""
    \bpublic\s+ (?P<modifiers>(?:{MODIFIER}\s+)*) (?!{MODIFIER})
    (?: \((?:[^()]|\([^()]*\))*\) | [\w.:]+ ) [?*\s]*\s
    (?:[A-Z]\w*\s*,\s*)*
    (?!(?:this|operator)\b) (?P<name>@?[a-z]\w*) \s* (?P<after>=>|[;=,{{(:]|$)""", re.X | re.M)
DICTIONARY = re.compile(r"\bI?Dictionary\s*<\s*string\s*,\s*object\s*\??\s*>")
JS_MATH = re.compile(r"\b(?:Js|DetMath)\s*\.")
ACTION = re.compile(r"\bAction\s*<")
INTERFACE = re.compile(r"\binterface\s+(\w+)([^{;]*)\{")
# a type, then the name: `=> twice(x)` in a default body is no declaration
INTERFACE_MEMBER = re.compile(r"[\w)?*]\s+(@?(?!this\b)[a-z]\w*)\s*(?:[({;]|=>)")
TYPE = re.compile(r"(?P<partial>\bpartial\s+)?\b(?:class|struct)\s+\w+(?P<bases>[^{;]*)\{")
CARD_ID = re.compile(r"\b(?:FEAT|BUG|DATA|U)-\d+")


def _blank(m):
    return re.sub(r"[^\n]", " ", m.group())


def _split(text):
    """(the code with comments and strings blanked, [(offset, comment)]); every offset and line stays put"""
    comments = []

    def blank(m):
        if m.group("comment"):
            comments.append((m.start(), m.group()))
        if m.group("interpolated"):
            return INTERPOLATED.sub(lambda h: TOKENS.sub(blank, h["hole"]) if h["hole"] else _blank(h), m.group())
        return _blank(m)
    return TOKENS.sub(blank, text), comments


def _without_brackets(code):
    """the code with every <...> and [...] blanked, innermost first"""
    for pattern in (r"<[^<>;{}]*>", r"\[[^\[\]]*\]"):
        found = 1
        while found:
            code, found = re.subn(pattern, _blank, code)
    return code


def _line(text, offset):
    return text.count("\n", 0, offset) + 1


def _closing(code, start, opens="<([{", closes=">)]}"):
    """(offset of the bracket that closes the one just before start, the commas between them at the top level)"""
    depth, commas = 1, 0
    for i in range(start, len(code)):
        if code[i] in opens:
            depth += 1
        elif code[i] in closes:
            depth -= 1
            if depth == 0:
                return i, commas
        elif code[i] == "," and depth == 1:
            commas += 1
    return len(code), commas


def _interfaces(code):
    """(name, parents, [(offset, lowercase member name)]) for each interface in bracket-free code"""
    for m in INTERFACE.finditer(code):
        body = code[m.end():_closing(code, m.end(), "{", "}")[0]]
        body = re.sub(r"(?<=\{)[^{}]*(?=\})", _blank, body)  # accessors and default bodies declare nothing
        yield m.group(1), re.findall(r"\w+", m.group(2)), [(m.end() + d.start(1), d.group(1)) for d in INTERFACE_MEMBER.finditer(body)]


def interface_members(texts):
    """{interface: the lowercase member names a type has to use to implement it}, parents included"""
    own, parents = {}, {}
    for text in texts:
        for name, above, declared in _interfaces(_without_brackets(_split(text)[0])):
            own.setdefault(name, set()).update(member for _, member in declared)
            parents.setdefault(name, set()).update(above)

    def members(name, seen):
        if name in seen or name not in own:
            return set()
        return own[name].union(*(members(p, seen | {name}) for p in parents[name]))
    return {name: members(name, set()) for name in own}


def _required(code, offset, known):
    """the lowercase names the type around offset has to use. A partial type can name its interfaces in another file,
    so any known interface counts for it."""
    around = [m for m in TYPE.finditer(code, 0, offset) if _closing(code, m.end(), "{", "}")[0] > offset]
    if not around:
        return set()
    names = known if around[-1].group("partial") else re.findall(r"\w+", around[-1].group("bases"))
    return set().union(*(known.get(name, ()) for name in names))


def _lowercase_members(code, interfaces):
    """[(offset, name)], one per declaration"""
    res = [found for _, _, declared in _interfaces(code) for found in declared]
    for m in MEMBER.finditer(code):
        if "override" in m.group("modifiers"):
            continue
        # a field implements no interface; an event can
        field = "event" not in m.group("modifiers") and m.group("after") in (";", "=", ",")
        if field or m.group("name") not in _required(code, m.start(), interfaces()):
            res.append((m.start("name"), m.group("name")))
    return res


def idioms(path, text, interfaces):
    """[(line, message)] for the TS idioms in a file. interfaces: a function returning interface_members' result,
    called only when a lowercase member needs it."""
    code = _split(text)[0]
    res = [(_line(code, offset), f"Lowercase public member `{name}`: public names are PascalCase ({STYLE}).")
           for offset, name in _lowercase_members(_without_brackets(code), interfaces)]
    if not TESTS.search(path):
        res += [(_line(code, m.start()), f"`Dictionary<string, object>` as a JS object: use a typed class ({STYLE}).")
                for m in DICTIONARY.finditer(code)]
    if not JS_MATH_HOMES.search(path):
        res += [(_line(code, m.start()), "JS number semantics (`Js.`, `DetMath.`) outside sim/, Game/Trees/Generation/ and "
                 f"Game/People/: use System.Math or Mathf ({STYLE}).") for m in JS_MATH.finditer(code)]
    res += [(_line(code, m.start()), f"`Action<>` with 3 or more parameters: use an event or a small args struct ({STYLE}).")
            for m in ACTION.finditer(code) if _closing(code, m.end())[1] >= 2]
    return sorted(res)


def shape(text):
    """[(line, message)] for card ids past one per comment, then for lines over LINE_MAX"""
    res, runs, end = [], [], None
    for offset, comment in _split(text)[1]:
        # `//` lines with only indentation between them are one comment
        joins = end is not None and comment.startswith("//") and re.fullmatch(r"\n[ \t]*", text[end:offset])
        if not joins:
            runs.append([])
        runs[-1] += [_line(text, offset + m.start()) for m in CARD_ID.finditer(comment)]
        end = offset + len(comment) if comment.startswith("//") else None
    for lines in runs:
        if len(lines) > 1:
            res += [(n, f"More than one card id in a comment: the history lives in git and the cards ({SHAPE}, rule 2).")
                    for n in sorted(set(lines))]
    res += [(n, f"Line is {len(line)} characters, over {LINE_MAX} ({SHAPE}, rule 9).")
            for n, line in enumerate(text.split("\n"), 1) if len(line) > LINE_MAX]
    return res
