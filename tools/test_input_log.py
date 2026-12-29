"""python -m unittest tools/test_input_log.py"""
import array
import json
import math
import pathlib
import sys
import tempfile
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import input_log

NAMES = ["stickX", "left", "right", "speed", "state", "fall", "mode"]


def ride(seconds, right=lambda t: 0, left=lambda t: 0, stick=0, fall=None):
    rows = {n: [] for n in NAMES}
    for i in range(int(seconds * 120)):
        t = i / 120
        for n, v in zip(NAMES, (stick, left(t), right(t), 15 - t, 0, 1 if fall and abs(t - fall) < 0.004 else 0, 2)):
            rows[n].append(v)
    return rows


class InputLog(unittest.TestCase):
    def test_a_log_reads_back_and_a_cut_row_is_dropped(self):
        with tempfile.TemporaryDirectory() as d:
            f = pathlib.Path(d, "ride-1.sbalog")
            head = {"format": "sba-input", "version": 1, "hz": 120, "columns": [["left", 1000], ["speed", 100]]}
            f.write_bytes(json.dumps(head).encode() + b"\n" + array.array("h", [500, 1234, -1, 7]).tobytes() + b"x")
            _, rows = input_log.load(f)
            self.assertEqual(rows, {"left": [0.5, -0.001], "speed": [12.34, 0.07]})
            for version, reads in ((1, [0.525, 0.0, -0.925]), (2, [0.5, 0.0, -1.0])):
                head = {"format": "sba-input", "version": version, "hz": 120, "columns": [["stickX", 1000]]}
                f.write_bytes(json.dumps(head).encode() + b"\n" + array.array("h", [500, 0, -1000]).tobytes())
                for got, want in zip(input_log.load(f)[1]["stickX"], reads):
                    self.assertAlmostEqual(got, want)
            f.write_bytes(b'{"format":"other"}\n')
            self.assertRaises(ValueError, input_log.load, f)

    def test_a_quick_pull_pulsed_at_the_top(self):
        p, = input_log.pulls(ride(3, lambda t: 0 if t < 1 or t > 2 else min((t - 1) * 10, 0.9 + 0.1 * math.sin(14 * t))), 120)
        self.assertLess(p["rise"], 0.12)
        self.assertGreaterEqual(p["pulses"], 2)
        self.assertGreater(p["top"], 0.8)
        self.assertAlmostEqual(p["lost"], 1, delta=0.05)

    def test_a_tuck_is_no_pull_and_a_correction_and_a_fall_are_counted(self):
        both = lambda t: 0.8 if 1 < t < 2 else 0
        self.assertTrue(all(p["tuck"] for p in input_log.pulls(ride(3, both, both), 120)))
        rows = ride(4, lambda t: 1 if 1 < t < 1.3 else 0, lambda t: 1 if 1.4 < t < 1.6 else 0, stick=0.5, fall=2)
        text = "\n".join(input_log.report(rows, 120))
        self.assertIn("then the other trigger at once: 1 of 2", text)
        self.assertIn("then a fall: 2 of 2", text)
        self.assertIn("the same way: 1 of 2 (50%), against it: 1 of 2", text)

    def test_the_stick_and_the_jump_taps(self):
        n = 240
        rows = {"stickX": [0.03] * 60 + [1.0] * 60 + [0.0] * 12 + [-1.0] * 108, "stickY": [0.0] * n, "speed": [10] * n, "state": [0] * n,
                "buttons": [1 if 20 <= i < 26 or 100 <= i < 160 else 0 for i in range(n)]}
        text = "\n".join(input_log.stick(rows, 120))
        self.assertIn("near its middle 30%, all the way to a side 70%", text)
        self.assertIn("edge to edge: 108 / 108 / 108 ms", text)
        self.assertIn("under 120 ms: 1 of 2", text)
        self.assertEqual(input_log.stick({**rows, "state": [1] * n}, 120), [])


if __name__ == "__main__":
    unittest.main()
