"""Tests for tools/gpu_round.mjs: the pending list, the round issue, Drew's marks and the page."""
import json
import os
import subprocess
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TOOL = os.path.join(REPO, "tools", "gpu_round.mjs").replace("\\", "/")
TRUSTED = ["drewkeriazes"]
SPOTS = {"vail": ["born-free", "prima-browns-face", "mid-vail-wildwood"], "bigsky": ["castle-rock"]}


def js(expr, **values):
    """Evaluates expr with the module as m, hasSpot as the fake compare folders and each value as a const."""
    consts = "".join(f"const {k} = {json.dumps(v)};" for k, v in values.items())
    script = (f"import * as m from 'file:///{TOOL.lstrip('/')}';{consts}"
              f"const SPOTS = {json.dumps(SPOTS)};"
              "const hasSpot = (p, s) => s == null ? p in SPOTS : (SPOTS[p] ?? []).includes(s);"
              f"console.log(JSON.stringify(await (async () => {{ {expr} }})() ?? null));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True)
    if out.returncode:
        raise AssertionError(out.stderr)
    return json.loads(out.stdout)


def pr(number, body="", merged=True, comments=()):
    return {"number": number, "title": f"PR {number}", "merged": merged, "body": body,
            "comments": [{"author": a, "body": b, "url": f"c{i}"} for i, (a, b) in enumerate(comments)]}


def plan(*prs):
    return js("return m.planRound(prs, TRUSTED, hasSpot);", prs=list(prs), TRUSTED=TRUSTED)


def keys(p):
    return {k["key"]: k["prs"] for k in p["keys"]}


class Plan(unittest.TestCase):
    def test_only_merged_prs(self):
        p = plan(pr(1, "GPU round: stills vail born-free", merged=False), pr(2, "GPU round: stills vail prima-browns-face"))
        self.assertEqual(keys(p), {"vail/prima-browns-face": [2]})

    def test_a_maintainer_comment_wins_over_the_body_and_others_are_ignored(self):
        p = plan(pr(3, "Needs Drew: stills.\nGPU round: stills vail born-free",
                    comments=[("drewkeriazes", "GPU round: stills vail prima-browns-face"), ("someone", "GPU round: perf vail")]))
        self.assertEqual(keys(p), {"vail/prima-browns-face": [3]})
        self.assertEqual(p["perf"], {})

    def test_the_body_line_counts_without_comments(self):
        p = plan(pr(4, "**GPU round:** stills vail born-free; perf vail mid-vail-wildwood; a ride at Wildwood"))
        self.assertEqual(keys(p), {"vail/born-free": [4], "perf/vail": [4], "hand/4-1": [4]})
        self.assertEqual(p["perf"], {"vail": ["mid-vail-wildwood"]})

    def test_what_the_round_cannot_shoot_is_still_a_line(self):
        p = plan(pr(5, "nothing here"),
                 pr(6, "GPU round: stills vail no-such-spot born-free; stills Vail x; stills vail; perf atlantis; stills perf born-free"))
        k = keys(p)
        self.assertEqual(k["fix/5-1"], [5])
        self.assertEqual(sorted(x for x in k if x.startswith("fix/6-")), [f"fix/6-{i}" for i in range(1, 6)])
        self.assertEqual(k["vail/born-free"], [6])
        self.assertEqual(p["stills"], {"vail": ["born-free"]})
        self.assertEqual(p["perf"], {})

    def test_one_pack_from_several_prs_is_one_shoot(self):
        p = plan(pr(7, "GPU round: stills vail born-free; perf vail born-free"), pr(8, "GPU round: stills vail prima-browns-face; perf vail"),
                 pr(9, "GPU round: stills vail born-free; perf vail prima-browns-face"))
        self.assertEqual(p["stills"], {"vail": ["born-free", "prima-browns-face"]})
        self.assertEqual(p["perf"], {"vail": []}, "no spots is every spot, and a later subset does not narrow it")
        self.assertEqual(keys(p)["vail/born-free"], [7, 9])
        self.assertEqual(keys(p)["perf/vail"], [7, 8, 9])

    def test_nothing_pending(self):
        self.assertEqual(plan()["keys"], [])

    def test_a_plan_from_another_job_carries_only_slugs(self):
        for bad in [{"stills": {"vail": ["born-free; rm -rf /"]}, "perf": {}}, {"stills": {"../x": []}, "perf": {}},
                    {"stills": {}, "perf": {}, "issue": "1 && x"}]:
            with self.assertRaises(AssertionError):
                js("return m.checkPlan(p);", p=bad)
        js("return m.checkPlan(p);", p={"stills": {"vail": ["born-free"]}, "perf": {"vail": []}, "issue": 12})

    def test_shoot_commands(self):
        c = js("return m.shootCommands(p, 'U.exe');", p={"stills": {"vail": ["born-free"], "bigsky": ["castle-rock"]}, "perf": {"vail": []}})
        self.assertEqual([x["what"] for x in c], ["stills vail", "stills bigsky", "player", "perf vail"])
        self.assertIn("--ts-build", c[0]["cmd"])
        self.assertNotIn("--ts-build", c[1]["cmd"], "TS is built once per round")
        self.assertEqual(c[2]["cmd"][0], "U.exe")
        self.assertEqual(js("return m.shootCommands(p).map((c) => c.what);", p={"stills": {"vail": ["born-free"]}, "perf": {}}), ["stills vail"])


BODY = js("return m.issueBody(p, { date: '2026-12-11', id: '9', url: 'RUN' });",
          p={"keys": [{"key": "vail/born-free", "what": "TS against Unity", "prs": [1, 2]},
                      {"key": "perf/vail", "what": "perf against the desktop budget", "prs": [2]},
                      {"key": "hand/3-1", "what": "by hand: a ride", "prs": [3]}]})


def decide(body, comments=()):
    return js("return (() => { const r = m.decide(m.parseIssue(b), m.parseVerdicts(c, T)); return { ...r, now: r.now.map((n) => [n.key, n.verdict, n.note]) }; })();",
              b=body, c=[{"author": a, "body": t, "url": "u"} for a, t in comments], T=TRUSTED)


class Marks(unittest.TestCase):
    def test_the_body_lists_every_key(self):
        self.assertEqual([(l["key"], l["prs"], l["ticked"]) for l in js("return m.parseIssue(b);", b=BODY)],
                         [("vail/born-free", [1, 2], False), ("perf/vail", [2], False), ("hand/3-1", [3], False)])

    def test_a_tick_is_good(self):
        r = decide(BODY.replace("- [ ] `hand/3-1`", "- [x] `hand/3-1`"))
        self.assertEqual(r["now"], [["hand/3-1", "good", ""]])
        self.assertEqual(r["cleared"], [3])
        self.assertFalse(r["done"])

    def test_comments_last_line_wins_and_bots_are_ignored(self):
        r = decide(BODY, [("drewkeriazes", "bad vail/born-free: trees black\ngood perf/vail"), ("github-actions[bot]", "good hand/3-1"),
                          ("drewkeriazes", "good `vail/born-free`")])
        self.assertEqual(sorted(r["now"]), [["perf/vail", "good", ""], ["vail/born-free", "good", ""]])
        self.assertEqual(r["cleared"], [1, 2])

    def test_a_verdict_is_never_redone(self):
        marked = js("return m.markBody(b, [{ key: 'vail/born-free', verdict: 'bad', note: 'trees  black' }], { 'vail/born-free': 40 });", b=BODY)
        self.assertIn("- [x] `vail/born-free` TS against Unity; from #1, #2 -> **bad**: trees black (#40)", marked)
        self.assertIn("- [ ] `perf/vail`", marked, "the other lines stay as they were")
        r = decide(marked, [("drewkeriazes", "bad vail/born-free: still black\ngood perf/vail\ngood hand/3-1")])
        self.assertEqual(sorted(r["now"]), [["hand/3-1", "good", ""], ["perf/vail", "good", ""]], "no second card for born-free")
        self.assertTrue(r["done"])
        self.assertEqual(r["cleared"], [1, 2, 3])

    def test_marks_keep_ticks_made_since(self):
        ticked = BODY.replace("- [ ] `perf/vail`", "- [x] `perf/vail`")
        marked = js("return m.markBody(b, [{ key: 'hand/3-1', verdict: 'good', note: '' }], {});", b=ticked)
        self.assertIn("- [x] `perf/vail` perf against the desktop budget; from #2\n", marked + "\n")
        self.assertIn("- [x] `hand/3-1` by hand: a ride; from #3 -> **good**", marked)


class Page(unittest.TestCase):
    def test_sliders_perf_and_marks(self):
        with tempfile.TemporaryDirectory() as repo:
            os.makedirs(os.path.join(repo, "tools"))
            with open(os.path.join(REPO, "tools", "perf_budgets.json"), encoding="utf-8") as fh, \
                 open(os.path.join(repo, "tools", "perf_budgets.json"), "w", encoding="utf-8") as out:
                out.write(fh.read())
            spot = os.path.join(repo, "docs", "compare", "unity", "vail", "born-free")
            os.makedirs(spot)
            for f in ["eye-north.jpg", "ts-eye-north.jpg", "eye-west.jpg"]:
                open(os.path.join(spot, f), "wb").close()
            row = {"spot": "born-free", "view": "north", "settled": True, "drawCalls": 2000, "frameMs": {"median": 9, "n": 5}}
            with open(os.path.join(repo, "docs", "compare", "unity", "vail", "perf.json"), "w", encoding="utf-8") as fh:
                json.dump({"pack": "vail", "packBuild": "1", "preset": "medium", "size": "1920x1080", "gpu": "G", "api": "D3D",
                           "views": [row], "ride": []}, fh)
            out = os.path.join(repo, "round")
            p = {"keys": [{"key": "vail/born-free", "what": "TS against Unity", "prs": [1]}, {"key": "perf/vail", "what": "perf", "prs": [1]},
                          {"key": "bigsky/castle-rock", "what": "TS against Unity", "prs": [2]}, {"key": "hand/3-1", "what": "by hand: <b>ride</b>", "prs": [3]}],
                 "stills": {}, "perf": {}}
            js("m.writePage(p, { date: 'D', runs: [{ what: 'stills vail', code: 0, ok: true }] }, R, O, 'ISSUE');", p=p, R=repo, O=out)
            with open(os.path.join(out, "index.html"), encoding="utf-8") as fh:
                html = fh.read()
            self.assertEqual(html.count('class="slider"'), 1, "a slider only where both sides were shot")
            self.assertIn('src="vail/born-free/ts-eye-north.jpg"', html)
            self.assertIn("No TS still for this view.", html)
            self.assertTrue(os.path.isfile(os.path.join(out, "vail", "born-free", "ts-eye-north.jpg")))
            self.assertIn("drawCalls 2000 is over 1500", html)
            self.assertIn("No Unity stills: the shoot failed", html)
            self.assertIn("&lt;b&gt;ride&lt;/b&gt;", html)
            for k in ["vail/born-free", "perf/vail", "bigsky/castle-rock", "hand/3-1"]:
                self.assertIn(f'data-key="{k}"', html)
            self.assertIn('href="ISSUE"', html)


if __name__ == "__main__":
    unittest.main()
