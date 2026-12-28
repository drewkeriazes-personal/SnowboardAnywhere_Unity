"""tools/menu_stills.mjs: the game's own shots as StillCapture reads them, and index.json's record of each picture."""
import json
import pathlib
import subprocess
import unittest

TOOLS = pathlib.Path(__file__).resolve().parent
ATTRACT = TOOLS.parent / "unity" / "Assets" / "StreamingAssets" / "attract"


def js(expr):
    script = f"import * as m from '{(TOOLS / 'menu_stills.mjs').as_uri()}'; console.log(JSON.stringify({expr}));"
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True)
    if out.returncode:
        raise AssertionError(out.stderr)
    return json.loads(out.stdout)


def shot(slug):
    return json.loads((ATTRACT / slug / "shots.json").read_text(encoding="utf-8"))[0]


class MenuStillsTests(unittest.TestCase):
    def test_the_games_shots_become_stillcapture_flags(self):
        vail, breck = shot("vail"), shot("breckenridge")
        self.assertEqual(js(f"m.conditionArgs({json.dumps(vail['conditions'])})"), ["-time", "11", "-month", "2", "-cloudtime", "0"])
        self.assertEqual(js(f"m.conditionArgs({json.dumps(breck['conditions'])})"), ["-month", "2", "-cloudtime", "0"], "the pack's sun")
        view = js(f"m.spot({json.dumps(vail)})")["views"][0]
        self.assertEqual((view["id"], view["weather"], view["eye"]["eye"]), ("back-bowls", "off", 9))

    def test_a_day_stillcapture_does_not_draw_is_refused(self):
        odd = dict(shot("vail")["conditions"], newSnow="powder")
        with self.assertRaisesRegex(AssertionError, "newSnow none"):
            js(f"m.conditionArgs({json.dumps(odd)})")

    def test_the_newest_format_of_a_resort_is_downloaded(self):
        catalog = {"resorts": [{"slug": "vail", "pack": {"formatVersion": 3, "build": "old"}}, {"slug": "vail"},
                               {"slug": "vail", "pack": {"formatVersion": 4, "build": "new"}},
                               {"slug": "alta", "pack": {"formatVersion": 5, "build": "other"}}]}
        self.assertEqual(js(f"m.newest({json.dumps(catalog)}, 'vail')")["build"], "new")
        with self.assertRaisesRegex(AssertionError, "aspen is not in the catalog"):
            js(f"m.newest({json.dumps(catalog)}, 'aspen')")

    def test_the_record_is_what_the_index_holds(self):
        index = json.loads((ATTRACT / "index.json").read_text(encoding="utf-8"))
        for slug, entry in index.items():
            s = shot(slug)
            held = entry["engines"]["unity"]["looks"][s["id"]]
            self.assertEqual(js(f"m.look({json.dumps(s)}, '{held['code']}', '{held['pack']}', '{held['taken']}')"), held, slug)

    def test_the_time_is_utc_to_the_second_as_the_menu_reads_it(self):
        self.assertEqual(js("m.utc(new Date(Date.UTC(2026, 11, 28, 9, 5, 7, 890)))"), "2026-12-28T09:05:07Z")


if __name__ == "__main__":
    unittest.main()
