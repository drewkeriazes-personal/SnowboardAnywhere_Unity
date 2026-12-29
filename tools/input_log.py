#!/usr/bin/env python3
"""How a player really uses the triggers and the stick, from the logs of `-inputLog <folder>`.

    python tools/input_log.py <file or folder> [...]

Counts only pulls made on the snow with the triggers swinging the board. A version 1 log has the stick after the
Input System's own dead zone; it is turned back into travel, and what that cut off reads as rest. Reads files, writes nothing.
"""
import array
import json
import math
import pathlib
import statistics
import sys

TOUCH, FIRM, TOP, FULL = 0.05, 0.3, 0.8, 0.97
NEAR, OVER = 0.2, 0.925  # a stick near its middle, and all the way over (of its travel)
QUICK = 0.12  # s: a tap of the jump
SOON = 1.5  # s after a pull a fall or a correction counts as its


def load(path):
    """(header, {column: [numbers]}) of one log; a row cut short by a crash is dropped"""
    data = pathlib.Path(path).read_bytes()
    line, _, body = data.partition(b"\n")
    head = json.loads(line)
    if head.get("format") != "sba-input" or head.get("version") not in (1, 2):
        raise ValueError(f"{path}: not an input log this script knows")
    names = head["columns"]
    raw = array.array("h", body[: len(body) - len(body) % (2 * len(names))])
    if sys.byteorder == "big":
        raw.byteswap()
    rows = {n: [v / scale for v in raw[i :: len(names)]] for i, (n, scale) in enumerate(names)}
    if head["version"] == 1:
        for n in ("stickX", "stickY"):
            if n in rows:
                rows[n] = [math.copysign(0.125 + 0.8 * abs(v), v) if v else 0.0 for v in rows[n]]
    return head, rows


def pulls(rows, hz):
    """each squeeze of one trigger with the other up, from the first touch to let go"""
    out = []
    for side, mine, other in ((-1, "left", "right"), (1, "right", "left")):
        t, start = rows[mine], None
        for i in range(len(t) + 1):
            down = i < len(t) and t[i] > TOUCH
            if down and start is None:
                start = i
            elif not down and start is not None:
                p = pull(rows, hz, side, start, i, t, rows[other])
                if p:
                    out.append(p)
                start = None
    return sorted(out, key=lambda p: p["at"])


def pull(rows, hz, side, a, b, t, other):
    span = t[a:b]
    if max(span) < 0.1 or rows["mode"][a] == 0 or rows["state"][a] != 0:
        return None
    if any(o > FIRM for o in other[a:b]):
        return {"at": a, "end": b, "side": side, "tuck": True}
    peak = max(span)
    rise = next(i for i, v in enumerate(span) if v >= 0.9 * peak) + 1
    held = span[rise - 1 :]
    top = [v for v in held if v >= TOP]
    after = slice(b, b + int(SOON * hz))
    return {
        "at": a, "end": b, "side": side, "tuck": False, "peak": peak, "time": len(span) / hz, "rise": rise / hz,
        "speed": peak / (rise / hz), "rests": statistics.median(held), "top": len(top) / hz, "pulses": pulses(held) if top else 0,
        "lost": rows["speed"][a] - rows["speed"][min(b, len(rows["speed"]) - 1)], "v": rows["speed"][a],
        "stick": statistics.fmean(rows["stickX"][a:b]) * side,
        "fell": any(rows["fall"][a:b]) or any(rows["fall"][after]),
    }


def pulses(held, least=0.06):
    """the times the finger eased off and came back by at least `least`"""
    n, high, low, easing = 0, held[0], held[0], False
    for v in held:
        if easing:
            low = min(low, v)
            if v > low + least:
                n, easing, high = n + 1, False, v
        else:
            high = max(high, v)
            if v < high - least:
                easing, low = True, v
    return n


def corrected(all_, hz):
    """the pulls followed at once by the other trigger: he had gone too far"""
    single = [p for p in all_ if not p["tuck"]]
    return sum(1 for p, q in zip(single, single[1:]) if q["side"] != p["side"] and q["at"] - p["end"] < 0.4 * hz)


def spread(values, unit="", scale=1):
    if not values:
        return "none"
    v = sorted(x * scale for x in values)
    at = lambda q: v[min(len(v) - 1, int(q * len(v)))]
    return f"{at(0.1):.0f} / {at(0.5):.0f} / {at(0.9):.0f}{unit}"


def edge_changes(x, hz):
    """the seconds from half way over on one side to half way over on the other, where it was one move"""
    out, side, at = [], 0, 0
    for i, v in enumerate(x):
        if abs(v) > 0.5:
            way = 1 if v > 0 else -1
            if side and way != side and i - at < 0.5 * hz:
                out.append((i - at) / hz)
            side, at = way, i
    return out


def jumps(rows, hz):
    """how long each jump begun on the snow was held (s)"""
    out, start = [], None
    for i, (b, state) in enumerate(zip(rows["buttons"], rows["state"])):
        down = int(b) & 1
        if down and start is None:
            start = (i, state)
        elif not down and start is not None:
            if start[1] == 0:
                out.append((i - start[0]) / hz)
            start = None
    return out


def stick(rows, hz):
    """the left stick while he rides on the snow, as shares of that time"""
    on = [i for i, (s, v) in enumerate(zip(rows["state"], rows["speed"])) if s == 0 and v > 3]
    if not on:
        return []
    far = [math.hypot(rows["stickX"][i], rows["stickY"][i]) for i in on]
    near = [d for d in far if d < NEAR]
    share = lambda n: f"{100 * n / len(on):.0f}%"
    held = jumps(rows, hz)
    return [
        f"stick, {len(on) / hz / 60:.1f} minutes on the snow: near its middle {share(len(near))}, "
        f"all the way to a side {share(sum(abs(rows['stickX'][i]) >= OVER for i in on))}",
        f"  how far off centre it is near the middle: {spread(near, '%', 100)}",
        f"  edge to edge: {spread(edge_changes(rows['stickX'], hz), ' ms', 1000)}",
        f"  jumps held for: {spread(held, ' ms', 1000)}, under {QUICK * 1000:.0f} ms: {sum(h < QUICK for h in held)} of {len(held)}",
    ]


def report(rows, hz):
    all_ = pulls(rows, hz)
    single = [p for p in all_ if not p["tuck"]]
    n = len(single)
    lines = [f"{len(rows['speed']) / hz / 60:.1f} minutes, {n} pulls on the snow, {len(all_) - n} with both triggers"]
    if not n:
        return lines
    share = lambda k: f"{k} of {n} ({100 * k / n:.0f}%)"
    lines += [
        "10th / 50th / 90th of 100:",
        f"  first touch to 90% of the deepest: {spread([p['rise'] for p in single], ' ms', 1000)}",
        f"  deepest: {spread([p['peak'] for p in single], '%', 100)}",
        f"  where the finger rests: {spread([p['rests'] for p in single], '%', 100)}",
        f"  held for: {spread([p['time'] for p in single], ' ms', 1000)}",
        f"  speed lost: {spread([p['lost'] for p in single], ' dm/s', 10)}",
        f"reached the top ({TOP:.0%}): {share(sum(p['peak'] >= TOP for p in single))}, all the way down: {share(sum(p['peak'] >= FULL for p in single))}",
        f"pulsed at the top: {share(sum(p['pulses'] >= 2 for p in single))}",
        f"with the stick the same way: {share(sum(p['stick'] > 0.3 for p in single))}, against it: {share(sum(p['stick'] < -0.3 for p in single))}",
        f"then the other trigger at once: {share(corrected(all_, hz))}",
        f"then a fall: {share(sum(p['fell'] for p in single))}",
    ]
    rests = [0] * 10
    for p in single:
        rests[min(9, int(p["rests"] * 10))] += 1
    lines.append("rests at: " + "  ".join(f"{10 * i}-{10 * i + 10}%: {c}" for i, c in enumerate(rests) if c))
    return lines


def main(argv):
    if not argv or argv[0] in ("-h", "--help"):
        print(__doc__)
        return 0 if argv else 2
    files = [f for a in map(pathlib.Path, argv) for f in (sorted(a.glob("*.sbalog")) if a.is_dir() else [a])]
    if not files:
        print("no .sbalog files there")
        return 1
    for f in files:
        head, rows = load(f)
        print(f"== {f.name}")
        print("\n".join(report(rows, head["hz"]) + stick(rows, head["hz"])))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
