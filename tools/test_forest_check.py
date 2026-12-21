"""Tests for tools/forest_check.mjs: reading the cover lines, holding them to the reference band, and the page."""
import json
import os
import subprocess
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TOOL = os.path.join(REPO, "tools", "forest_check.mjs").replace("\\", "/")
REFERENCE = {"points": [{"name": "sign", "x": -726, "y": 490.3, "lidar": {"250": 0.178, "600": 0.258},
                         "band": {"250": [0.169, 0.187], "600": [0.245, 0.271]}}]}
LOG = "\n".join([
    "StillCapture: options ...",
    "StillCapture: by-the-sign crown cover at -726,490.3 quality high newsnow none: 250 m 0.1733, 600 m 0.2451, 1500 m 0.2100",
    "StillCapture: by-the-sign crown cover at -726,490.3 quality low newsnow powder: 250 m 0.0900, 600 m 0.1200, 1500 m 0.0800\r",
    "StillCapture: from-the-slot crown cover at -682.3,488.3 quality high newsnow powder: 250 m 0.1000, 600 m 0.2000",
])


def js(expr, **values):
    consts = "".join(f"const {k} = {json.dumps(v)};" for k, v in values.items())
    script = (f"import * as m from 'file:///{TOOL.lstrip('/')}';{consts}"
              f"console.log(JSON.stringify(await (async () => {{ {expr} }})() ?? null));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True)
    if out.returncode:
        raise AssertionError(out.stderr)
    return json.loads(out.stdout)


class ForestCheckTests(unittest.TestCase):
    def test_cover_lines_by_view_and_condition(self):
        c = js("return m.parseCover(LOG);", LOG=LOG)
        self.assertEqual(sorted(c), ["by-the-sign/high-none", "by-the-sign/low-powder", "from-the-slot/high-powder"])
        self.assertEqual(c["by-the-sign/high-none"], {"x": -726, "y": 490.3, "cover": {"250": 0.1733, "600": 0.2451, "1500": 0.21}})

    def test_only_high_at_a_reference_point_is_held_to_its_band(self):
        c = js("return m.parseCover(LOG);", LOG=LOG)
        self.assertEqual(js("return m.coverFailures(R, C);", R=REFERENCE, C=c), [], "Low and The Slot print only")
        c["by-the-sign/high-none"]["cover"]["600"] = 0.2449
        del c["by-the-sign/high-none"]["cover"]["250"]
        fails = js("return m.coverFailures(R, C);", R=REFERENCE, C=c)
        self.assertEqual(len(fails), 2)
        self.assertIn("no cover within 250 m", fails[0])
        self.assertIn("0.2449 within 600 m, outside 0.245 to 0.271", fails[1])

    def test_a_reference_point_no_high_cover_lands_on_fails(self):
        c = js("return m.parseCover(LOG);", LOG=LOG)
        c["by-the-sign/high-none"]["x"] = -730
        self.assertEqual(js("return m.coverFailures(R, C);", R=REFERENCE, C=c),
                         ["sign: no High cover within 1 m of (-726, 490.3)"])

    def test_the_page_has_a_slider_per_view_and_condition_both_sides_shot(self):
        with tempfile.TemporaryDirectory() as out:
            sides = []
            for name in ["a", "b"]:
                d = os.path.join(out, name)
                os.makedirs(d)
                for view in ["from-the-slot", "by-the-sign"]:
                    for cond in ["low-none", "low-powder", "high-none", "high-powder"]:
                        if not (name == "b" and view == "by-the-sign" and cond == "low-powder"):
                            open(os.path.join(d, f"eye-{view}-{cond}.jpg"), "wb").close()
                sides.append({"name": name, "dir": d, "label": f"side {name}", "covers": {}})
            html = js("return m.page(S, R, ['b: something']);", S=sides, R=REFERENCE)
        self.assertEqual(html.count('class="slider"'), 7, "eight conditions, one missing on b")
        self.assertIn("No still from b", html)
        self.assertIn('src="a/eye-from-the-slot-high-powder.jpg"', html)
        self.assertIn("b: something", html)


if __name__ == "__main__":
    unittest.main()
