"""Tests for tools/side_stacks.py: diff.json names the pack build each game shot. Needs Pillow, so it skips without it."""
import json
import os
import sys
import tempfile
import unittest

try:
    from PIL import Image
except ImportError:
    Image = None

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))


@unittest.skipUnless(Image, "Pillow is not installed")
class PackBuildTests(unittest.TestCase):
    def stack(self, shot):
        """diff.json's rows by spot, for two spots with one view each and this pack.json (None: no file)"""
        import side_stacks
        with tempfile.TemporaryDirectory() as d:
            for spot in ("a", "b"):
                os.makedirs(os.path.join(d, spot))
                for name, grey in (("eye-north.jpg", 40), ("ts-eye-north.jpg", 60)):
                    Image.new("RGB", (8, 4), (grey, grey, grey)).save(os.path.join(d, spot, name))
            if shot is not None:
                with open(os.path.join(d, "pack.json"), "w", encoding="utf-8") as fh:
                    json.dump(shot, fh)
            with open(os.devnull, "w") as quiet:
                out, sys.stdout = sys.stdout, quiet
                try:
                    self.assertEqual(side_stacks.main(d, d), 0)
                finally:
                    sys.stdout = out
            with open(os.path.join(d, "diff.json"), encoding="utf-8") as fh:
                return {r["spot"]: r for r in json.load(fh)["views"]}

    def test_each_row_names_the_build_each_game_shot(self):
        rows = self.stack({"a": {"unity": "20261125-u", "ts": "20261125-t"}, "b": {"unity": "20261201-u"}})
        self.assertEqual(rows["a"]["pack"], {"unity": "20261125-u", "ts": "20261125-t"})
        self.assertEqual(rows["b"]["pack"], {"unity": "20261201-u", "ts": "not recorded"})

    def test_stills_with_no_record_say_so(self):
        self.assertEqual(self.stack(None)["a"]["pack"], {"unity": "not recorded", "ts": "not recorded"})


if __name__ == "__main__":
    unittest.main()
