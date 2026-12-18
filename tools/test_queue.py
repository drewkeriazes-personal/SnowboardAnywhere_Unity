"""Tests for tools/office/queue.mjs: the Decision queue body built from PRs and issues, no gh calls."""
import json
import os
import subprocess
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
QUEUE = os.path.join(REPO, "tools", "office", "queue.mjs").replace("\\", "/")
NOW = 1_766_000_000_000  # 2025-12-17 UTC, in ms


def run(fn, arg):
    script = (f"import * as q from 'file:///{QUEUE.lstrip('/')}';"
              f"console.log(JSON.stringify(q.{fn}({json.dumps(arg)})));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True, check=True)
    return json.loads(out.stdout)


def pr(n, base="main", draft=False, body="", labels=(), merged_at=None):
    return {"number": n, "title": f"PR {n}", "draft": draft, "base": {"ref": base}, "head": {"ref": f"issue-{n}"},
            "body": body, "labels": [{"name": l} for l in labels], "merged_at": merged_at}


def issue(n, *labels):
    return {"number": n, "title": f"Card {n}", "labels": [{"name": l} for l in labels]}


class QueueTests(unittest.TestCase):
    def test_stacked_pr_comes_after_the_one_it_sits_on(self):
        order = run("mergeOrder", [pr(9, base="issue-7"), pr(7), pr(8), pr(10, draft=True), pr(11, base="issue-9")])
        self.assertEqual([p["number"] for p in order], [8, 7, 9, 11])

    def test_a_conflicting_pr_goes_last_with_its_stack(self):
        late = dict(pr(3), mergeable_state="dirty")
        order = run("mergeOrder", [late, pr(4, base="issue-3"), pr(5), pr(6, base="issue-5"), pr(7)])
        self.assertEqual([p["number"] for p in order], [7, 5, 6, 3, 4])
        body = run("buildQueue", {"prs": [late], "merged": [], "issues": [], "now": NOW})
        self.assertIn("**#3** PR 3. **Conflicts with its base.**", body)

    def test_decision_lines_skip_none_and_nothing(self):
        got = run("decisionLines", "- Taste call: the name `RunOptions`.\nTaste calls: none.\nNeeds Drew: a ride.\n"
                                   "Needs Drew: nothing on the GPU.\n\nNeeds Drew:\n- one\n- two\n\n## Tuning (taste calls, reply to flip)\nNot checked: Mac.")
        self.assertEqual(got, {"taste": ["Taste call: the name `RunOptions`."], "needs": ["Needs Drew: a ride.", "Needs Drew: one; two"]})

    def test_body_has_every_section(self):
        body = run("buildQueue", {
            "prs": [pr(5, body="Taste call: X.\nNeeds Drew: a look.", labels=["gpu: pending"])],
            "merged": [pr(3, body="- Taste call, reply to flip it: Y.", merged_at="2025-12-16T00:00:00Z"),
                       pr(2, body="Taste call: old.", merged_at="2025-11-01T00:00:00Z")],
            "issues": [issue(6, "gpu round"), issue(11, "human assistance requested")],
            "pending": [issue(5, "gpu: pending"), issue(4, "gpu: pending")],
            "now": NOW, "days": 7})
        self.assertIn("1. **#5** PR 5. Label `gpu: pending`.", body)
        self.assertIn("- #5: Taste call: X.", body)
        self.assertIn("- #3 (merged): Taste call, reply to flip it: Y.", body)
        self.assertNotIn("old.", body)
        self.assertIn("- #5: a look.", body)
        self.assertIn("(`gpu: pending`, 2): #4, #5.", body)
        self.assertIn("- Open GPU round: #6 Card 6.", body)
        self.assertIn("- #11 Card 11", body)

    def test_the_same_ask_on_two_prs_is_listed_once(self):
        body = run("buildQueue", {"prs": [pr(5, body="Needs Drew: a ride."), pr(6, body="Needs Drew: a ride.")],
                                  "merged": [], "issues": [], "now": NOW})
        self.assertIn("- #5, #6: a ride.", body)

    def test_empty_board_says_none(self):
        body = run("buildQueue", {"prs": [], "merged": [], "issues": [], "now": NOW})
        self.assertIn("## Merge order (ready PRs)\nNone.", body)
        self.assertIn("## Stops\nNone.", body)


if __name__ == "__main__":
    unittest.main()
