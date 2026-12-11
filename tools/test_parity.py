"""Tests for tools/office/parity.mjs: which cards cover the unfinished rows of docs/parity-audit.md (open and gap
features, partly and not ported checks)."""
import json
import os
import subprocess
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PARITY = os.path.join(REPO, "tools", "office", "parity.mjs").replace("\\", "/")

AUDIT = """# Parity audit

## 1. The plan's stories

| Story | Card | State | Left over |
| --- | --- | --- | --- |
| U-75 Build it | #59 | open | |

## 2. README features

| Feature (TS README) | Outcome | Evidence | Card |
| --- | --- | --- | --- |
| Ride a lift | open | `RideDriver.cs:107` | #172 |
| Trial gates | gap | nothing sets it | #378 |
| Duck the rope | gap | nothing calls it | #378, #380 |
| Terrain | done | `RideScene.cs` | #91 |
| Attract stills | open | MapPacker side | MapPacker#278 |

## 5. Every TS check and tool

| TS tool | Checks | Unity replacement | Coverage | Runs | Card |
| --- | --- | --- | --- | --- | --- |
| `airtime` | air time | none | not ported | | #386 |
| `crashcheck` | the open crash | `CrashTests.cs` | partly: slide, not the ghost | PC | #386 |
| `carvecheck` | carve | `CarveCheckTests.cs` | ported, 10 of 10 | CI | #83 |

## 6. Every compare spot

| Spot | Outcome | Evidence | Card |
| --- | --- | --- | --- |
| vail/a | open | not shot | #99 |
"""


def parity_rows(md):
    script = (f"import {{ parityRows }} from 'file:///{PARITY.lstrip('/')}';"
              "let md = ''; process.stdin.on('data', (d) => (md += d));"
              "process.stdin.on('end', () => console.log(JSON.stringify([...parityRows(md)])));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], input=md, capture_output=True, text=True,
                         check=True)
    return dict(json.loads(out.stdout))


class ParityRowsTests(unittest.TestCase):
    def test_counts_unfinished_rows_per_card_in_sections_2_to_5(self):
        self.assertEqual(parity_rows(AUDIT), {172: 1, 378: 2, 380: 1, 386: 2})

    def test_leaves_out_done_rows_other_repos_and_sections_outside_2_to_5(self):
        rows = parity_rows(AUDIT)
        for card in (59, 91, 278, 99, 83):
            self.assertNotIn(card, rows)

    def test_reads_windows_line_ends(self):
        self.assertEqual(parity_rows(AUDIT.replace("\n", "\r\n")), {172: 1, 378: 2, 380: 1, 386: 2})


if __name__ == "__main__":
    unittest.main()
