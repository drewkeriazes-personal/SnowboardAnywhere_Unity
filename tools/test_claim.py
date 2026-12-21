"""Tests for tools/office/claim.mjs: the main checkout's state before a claim's push, and the steps after it.

Each test builds a bare origin and a clone of it (the main checkout) in a temp folder, so the claim's git steps run
against real git."""
import json
import os
import shutil
import subprocess
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CLAIM = os.path.join(REPO, "tools", "office", "claim.mjs").replace("\\", "/")
BRANCH = "issue-7-office"


def call(fn, *args):
    script = (f"import {{ {fn} }} from 'file:///{CLAIM.lstrip('/')}';"
              f"console.log(JSON.stringify({fn}(...{json.dumps(list(args))}) ?? null));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True)
    if out.returncode != 0:
        raise RuntimeError(out.stderr)
    return json.loads(out.stdout)


class Checkout:
    """A bare origin with one commit on main, and the main checkout cloned from it."""

    def __init__(self, tmp):
        self.origin = os.path.join(tmp, "origin.git")
        self.main = os.path.join(tmp, "main")
        self.worktree = os.path.join(tmp, "wt7")
        self.git(tmp, "init", "-q", "--bare", "-b", "main", self.origin)
        self.git(tmp, "clone", "-q", self.origin, self.main)
        self.commit("a")
        self.git(self.main, "push", "-q", "origin", "HEAD:main")

    @staticmethod
    def git(cwd, *args):
        env = {**os.environ, "GIT_AUTHOR_NAME": "t", "GIT_AUTHOR_EMAIL": "t@t", "GIT_COMMITTER_NAME": "t",
               "GIT_COMMITTER_EMAIL": "t@t"}
        return subprocess.run(["git", *args], cwd=cwd, env=env, capture_output=True, text=True, check=True).stdout.strip()

    def commit(self, msg):
        self.git(self.main, "commit", "-q", "--allow-empty", "-m", msg)
        return self.git(self.main, "rev-parse", "HEAD")

    def push_claim(self):
        """What the claim pushes: a new commit on origin/main's tree"""
        self.git(self.main, "fetch", "-q", "origin", "main")
        tree = self.git(self.main, "rev-parse", "origin/main^{tree}")
        commit = self.git(self.main, "commit-tree", tree, "-p", "origin/main", "-m", "claimed")
        self.git(self.main, "push", "-q", "origin", f"{commit}:refs/heads/{BRANCH}")
        return commit

    def state(self):
        return call("localState", self.main, BRANCH, self.worktree)


class LocalStateTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.co = Checkout(self.tmp.name)

    def tearDown(self):
        self.tmp.cleanup()

    def test_no_local_branch_makes_a_new_one(self):
        self.assertEqual(self.co.state(), {"reset": False})
        claim = self.co.push_claim()
        call("addWorktree", self.co.main, BRANCH, self.co.worktree, False)
        self.assertEqual(self.co.git(self.co.worktree, "rev-parse", "HEAD"), claim)

    def test_a_stale_merged_branch_is_moved_to_the_claim(self):
        # an earlier run's branch: its work merged into main, then main moved on
        self.co.git(self.co.main, "checkout", "-q", "-b", BRANCH)
        old = self.co.commit("earlier run")
        self.co.git(self.co.main, "checkout", "-q", "main")
        self.co.git(self.co.main, "merge", "-q", "--no-ff", "-m", "Merge pull request", BRANCH)
        self.co.commit("later on main")
        self.co.git(self.co.main, "push", "-q", "origin", "HEAD:main")
        self.co.git(self.co.main, "fetch", "-q", "origin", "main")
        self.assertEqual(self.co.state(), {"reset": True})
        claim = self.co.push_claim()
        call("addWorktree", self.co.main, BRANCH, self.co.worktree, True)
        self.assertEqual(self.co.git(self.co.worktree, "rev-parse", "HEAD"), claim)
        self.assertNotEqual(claim, old)
        self.assertEqual(self.co.git(self.co.worktree, "rev-parse", "--abbrev-ref", "@{upstream}"), f"origin/{BRANCH}")

    def test_an_unmerged_branch_stops_the_claim_and_is_left_alone(self):
        self.co.git(self.co.main, "branch", BRANCH)
        self.co.git(self.co.main, "checkout", "-q", BRANCH)
        tip = self.co.commit("work never merged")
        self.co.git(self.co.main, "checkout", "-q", "main")
        stop = self.co.state()["stop"]
        self.assertIn("not on origin/main", stop)
        self.assertIn(f"git branch -D {BRANCH}", stop)
        self.assertEqual(self.co.git(self.co.main, "rev-parse", BRANCH), tip)

    def test_a_branch_checked_out_in_a_live_worktree_stops_the_claim(self):
        held = os.path.join(self.tmp.name, "wt7-old")
        self.co.git(self.co.main, "worktree", "add", "-q", "-b", BRANCH, held)
        stop = self.co.state()["stop"]
        self.assertIn("is checked out in", stop)
        self.assertIn("rm_worktree.mjs", stop)

    def test_a_worktree_whose_folder_is_gone_is_pruned_and_its_branch_reset(self):
        held = os.path.join(self.tmp.name, "wt7-old")
        self.co.git(self.co.main, "worktree", "add", "-q", "-b", BRANCH, held)
        self.co.git(held, "commit", "-q", "--allow-empty", "-m", "earlier run")
        self.co.git(self.co.main, "merge", "-q", "--no-ff", "-m", "Merge", BRANCH)
        self.co.git(self.co.main, "push", "-q", "origin", "HEAD:main")
        self.co.git(self.co.main, "fetch", "-q", "origin", "main")
        shutil.rmtree(held)
        self.assertEqual(self.co.state(), {"reset": True})

    def test_a_non_empty_worktree_folder_stops_the_claim(self):
        os.makedirs(self.co.worktree)
        self.assertEqual(self.co.state(), {"reset": False})  # an empty folder is fine: git fills it
        open(os.path.join(self.co.worktree, "left.txt"), "w").close()
        self.assertIn("already exists", self.co.state()["stop"])

    def test_a_bad_ref_is_an_error_not_merged(self):
        self.co.git(self.co.main, "branch", BRANCH)
        self.co.git(self.co.main, "update-ref", "-d", "refs/remotes/origin/main")
        with self.assertRaises(RuntimeError):
            self.co.state()


class RunStepsTests(unittest.TestCase):
    def run_steps(self, fail_at):
        steps = ",".join(f"{{name:'s{i}',todo:'do s{i}',run:()=>{{if({i}==={fail_at})throw new Error('gh down')}}}}"
                         for i in range(4))
        script = (f"import {{ runSteps }} from 'file:///{CLAIM.lstrip('/')}';"
                  f"console.log(JSON.stringify(runSteps([{steps}])));")
        return json.loads(subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True,
                                         check=True).stdout)

    def test_a_failed_step_reports_what_is_done_and_left(self):
        self.assertEqual(self.run_steps(2), {"done": ["s0", "s1"], "error": "gh down", "left": ["do s2", "do s3"]})

    def test_all_steps_done_leaves_nothing(self):
        self.assertEqual(self.run_steps(-1), {"done": ["s0", "s1", "s2", "s3"], "left": []})


if __name__ == "__main__":
    unittest.main()
