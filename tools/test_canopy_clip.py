"""Tests for tools/canopy_clip.mjs: TS's flicker and pop measure on made-up clips, and the tool's failure paths."""
import glob
import json
import os
import shutil
import subprocess
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TOOL = os.path.join(REPO, "tools", "canopy_clip.mjs").replace("\\", "/")

# a clip as JS builds it: T frames of W x H grey, `paint(t, x, y)` the value of each pixel
CLIP = """
const W = 64, H = 48;
const clip = (T, paint) => { const v = new Uint8Array(T * W * H);
  for (let t = 0; t < T; t++) for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) v[(t * H + y) * W + x] = paint(t, x, y);
  return m.clipStatsRaw(v, W, H); };
"""


def js(expr, env=None):
    script = f"import * as m from 'file:///{TOOL.lstrip('/')}';{CLIP}console.log(JSON.stringify(await (async () => {{ {expr} }})() ?? null));"
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True,
                         env={**os.environ, **(env or {})})
    if out.returncode:
        raise AssertionError(out.stderr)
    return json.loads(out.stdout.strip().splitlines()[-1])


class ClipStatsTests(unittest.TestCase):
    def test_a_still_clip_has_no_flicker_and_no_pops(self):
        self.assertEqual(js("return clip(20, () => 120);"), {"flicker": 0, "pops": 0, "grid": [[0, 0, 0]] * 3})

    def test_a_block_that_appears_is_one_pop_in_its_ninth(self):
        # a 16 px block at the top left turns from 60 to 200 at frame 10 and stays
        s = js("return clip(20, (t, x, y) => (t >= 10 && x < 16 && y < 16 ? 200 : 60));")
        self.assertEqual(s["pops"], 1)
        self.assertEqual(s["grid"], [[1, 0, 0], [0, 0, 0], [0, 0, 0]])

    def test_a_bar_sliding_past_is_no_pop(self):
        # a bright bar 8 px wide moving 1 px a frame: each block brightens and darkens over frames, never in one step
        s = js("return clip(60, (t, x) => (x >= t && x < t + 8 ? 220 : 40));")
        self.assertEqual(s["pops"], 0)
        self.assertGreater(s["flicker"], 0, "the bar's edges still move")

    def test_a_flashing_block_is_flicker_not_a_pop(self):
        s = js("return clip(20, (t, x, y) => (x < 16 && y < 16 && t % 2 ? 200 : 60));")
        self.assertEqual(s["pops"], 0, "it never holds either side for 4 frames")
        self.assertGreater(s["flicker"], 10)

    def test_under_three_frames_is_no_flicker_not_a_division_by_zero(self):
        self.assertEqual(js("return clip(2, (t) => t * 100);")["flicker"], 0)

    def test_an_undecodable_file_is_null(self):
        with tempfile.TemporaryDirectory() as d:
            bad = os.path.join(d, "bad.mp4").replace("\\", "/")
            with open(bad, "w") as f:
                f.write("not a clip")
            self.assertIsNone(js(f"return m.clipStats({json.dumps(bad)});"))
            self.assertEqual(js(f"return m.statsLine({json.dumps(bad)}, null);"), f"{bad}: could not decode")


class ToolTests(unittest.TestCase):
    def run_tool(self, *args, env=None):
        return subprocess.run(["node", TOOL, *args], capture_output=True, text=True, env={**os.environ, **(env or {})})

    def test_without_ffmpeg_it_says_so_and_exits_1(self):
        r = self.run_tool("--stats", "x.mp4", env={"SBA_FFMPEG": "no-such-ffmpeg-here"})
        self.assertEqual(r.returncode, 1)
        self.assertIn("no ffmpeg (no-such-ffmpeg-here)", r.stdout)

    @unittest.skipUnless(shutil.which("ffmpeg"), "needs ffmpeg on PATH")
    def test_a_unity_that_fails_exits_1_and_leaves_no_frames_behind(self):
        with tempfile.TemporaryDirectory() as tmp:
            env = {"UNITY_EDITOR": os.path.join(tmp, "no-unity.exe"), "TMP": tmp, "TEMP": tmp, "TMPDIR": tmp}
            r = self.run_tool("vail", os.path.join(tmp, "out.mp4"), env=env)
            self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
            self.assertIn("unity: exit -1", r.stdout)
            self.assertEqual(glob.glob(os.path.join(tmp, "canopy-clip-*")), [])
            self.assertFalse(os.path.exists(os.path.join(tmp, "out.mp4")))


if __name__ == "__main__":
    unittest.main()
