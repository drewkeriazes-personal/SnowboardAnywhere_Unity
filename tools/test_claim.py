"""Tests for tools/office/claim.mjs: the main checkout's state before a claim's push, the steps after it and their undo.

Each test builds a bare origin and a clone of it (the main checkout) in a temp folder, so the claim's git steps run
against real git. The CLI tests put a fake `gh` first on PATH, so nothing reaches GitHub."""
import json
import os
import shutil
import subprocess
import sys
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
        self.assertIn("not a PR's head", stop)
        self.assertIn(f"git branch -D {BRANCH}", stop)
        self.assertEqual(self.co.git(self.co.main, "rev-parse", BRANCH), tip)

    def closed_pr(self, commits=1):
        """An earlier run's branch, `commits` long, whose PR #3 was closed unmerged; main is checked out again."""
        self.co.git(self.co.main, "checkout", "-q", "-b", BRANCH)
        for i in range(commits):
            self.co.commit(f"closed run {i}")
        self.co.git(self.co.main, "push", "-q", "origin", "HEAD:refs/pull/3/head")
        self.co.git(self.co.main, "checkout", "-q", "main")

    def test_a_branch_a_closed_pr_holds_is_moved_to_the_claim(self):
        self.closed_pr()
        self.assertEqual(self.co.state(), {"reset": True, "keptBy": "#3"})

    def test_a_branch_behind_its_closed_pr_still_stops_the_claim(self):
        self.closed_pr(commits=2)
        self.co.git(self.co.main, "branch", "-f", BRANCH, f"{BRANCH}~1")
        self.assertIn("not a PR's head", self.co.state()["stop"])

    def test_an_origin_that_does_not_answer_is_an_error_not_safe(self):
        self.closed_pr()
        self.co.git(self.co.main, "remote", "set-url", "origin", os.path.join(self.tmp.name, "gone.git"))
        with self.assertRaises(RuntimeError):
            self.co.state()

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


class UndoTests(unittest.TestCase):
    setUp, tearDown = LocalStateTests.setUp, LocalStateTests.tearDown

    def undo(self, commit):
        return call("undoWorktree", self.co.main, BRANCH, self.co.worktree, commit)

    def test_a_local_branch_not_at_the_claim_is_left(self):
        # `worktree add -B` failed before it moved the earlier run's branch
        self.co.git(self.co.main, "branch", BRANCH)
        claim = self.co.push_claim()
        self.assertIsNone(self.undo(claim))
        self.assertTrue(self.co.git(self.co.main, "branch", "--list", BRANCH))

    def test_a_worktree_with_a_later_commit_is_left(self):
        claim = self.co.push_claim()
        call("addWorktree", self.co.main, BRANCH, self.co.worktree, False)
        self.co.git(self.co.worktree, "commit", "-q", "--allow-empty", "-m", "work")
        self.assertIn("left alone", self.undo(claim))
        self.assertTrue(os.path.exists(self.co.worktree))

    def test_a_pushed_branch_that_moved_on_is_left(self):
        claim = self.co.push_claim()
        moved = self.co.commit("another session's work")
        self.co.git(self.co.main, "push", "-q", "-f", "origin", f"{moved}:refs/heads/{BRANCH}")
        with self.assertRaises(RuntimeError):
            call("undoPush", self.co.main, BRANCH, claim)
        self.assertIn(moved, self.co.git(self.co.main, "ls-remote", "origin", BRANCH))


class RunStepsTests(unittest.TestCase):
    def run_steps(self, fail_at, undo_fails_at=-1):
        """Four steps, s3 with no undo; returns the result and the order the undos ran in."""
        steps = ",".join(
            f"{{name:'s{i}',run:()=>{{if({i}==={fail_at})throw new Error('gh down')}}"
            + (f",undo:{{todo:'undo s{i}',run:()=>{{ran.push({i});if({i}==={undo_fails_at})throw new Error('no net')}}}}}}"
               if i < 3 else "}") for i in range(4))
        script = (f"import {{ runSteps }} from 'file:///{CLAIM.lstrip('/')}'; const ran = [];"
                  f"console.log(JSON.stringify([runSteps([{steps}]), ran]));")
        return json.loads(subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True,
                                         check=True).stdout)

    def test_a_failed_step_and_those_before_it_are_undone_last_first(self):
        self.assertEqual(self.run_steps(1), [{"failed": "s1", "error": "gh down", "left": [], "notes": []}, [1, 0]])

    def test_an_undo_that_fails_is_left_and_the_others_still_run(self):
        result, ran = self.run_steps(3, undo_fails_at=1)
        self.assertEqual(ran, [2, 1, 0])
        self.assertEqual(result["left"], ["undo s1   (no net)"])

    def test_all_steps_done_undoes_nothing(self):
        self.assertEqual(self.run_steps(-1), [{"failed": None}, []])


# Logs each call; answers the card list; fails a call whose arguments hold $FAKE_FAIL, after running $FAKE_FIRST.
FAKE_GH = """#!/bin/sh
echo "$*" >> "$FAKE_DIR/log"
case "$*" in
  "api graphql"*) cat "$FAKE_DIR/cards.json"; exit 0;;
esac
if [ -n "$FAKE_FAIL" ]; then
  case "$*" in *"$FAKE_FAIL"*) eval "$FAKE_FIRST"; echo "gh down" >&2; exit 1;; esac
fi
case "$*" in "pr create"*) echo "https://example.test/pull/9";; esac
"""


@unittest.skipIf(sys.platform == "win32", "Node can't start a script as gh on Windows; CI runs these")
class CliTests(unittest.TestCase):
    def setUp(self):
        LocalStateTests.setUp(self)
        self.bin = os.path.join(self.tmp.name, "bin")
        os.mkdir(self.bin)
        gh = os.path.join(self.bin, "gh")
        with open(gh, "w") as f:
            f.write(FAKE_GH)
        os.chmod(gh, 0o755)

    tearDown = LocalStateTests.tearDown

    def claim(self, fail="", first="", labels=("status: ready",)):
        node = {"number": 7, "title": "BUG-1: Drew's card", "labels": {"nodes": [{"name": n} for n in labels]}, "parent": None}
        issues = {"pageInfo": {"hasNextPage": False, "endCursor": None}, "nodes": [node]}
        with open(os.path.join(self.bin, "cards.json"), "w") as f:
            json.dump({"data": {"repository": {"issues": issues}}}, f)
        open(os.path.join(self.bin, "log"), "w").close()
        env = {**os.environ, "PATH": self.bin + os.pathsep + os.environ["PATH"], "FAKE_DIR": self.bin, "FAKE_FAIL": fail,
               "FAKE_FIRST": first, "WT": self.co.worktree, "GIT_AUTHOR_NAME": "t", "GIT_AUTHOR_EMAIL": "t@t",
               "GIT_COMMITTER_NAME": "t", "GIT_COMMITTER_EMAIL": "t@t"}
        return subprocess.run(["node", CLAIM, "7"], cwd=self.co.main, env=env, capture_output=True, text=True)

    def edits(self):
        with open(os.path.join(self.bin, "log")) as f:
            return [line.strip().split("SnowboardAnywhere_Unity ")[1] for line in f if line.startswith("issue edit")]

    def on_origin(self):
        return self.co.git(self.co.main, "ls-remote", "origin", BRANCH)

    def assert_undone(self, r):
        self.assertEqual(r.returncode, 1, r.stderr)
        self.assertIn("the card is free again", r.stderr)
        self.assertEqual(self.on_origin(), "")
        self.assertEqual(self.co.git(self.co.main, "branch", "--list", BRANCH), "")

    def before_the_worktree(self, script):
        """Runs `script` between the claim's local checks and its worktree step."""
        hook = os.path.join(self.co.main, ".git", "hooks", "pre-push")
        os.makedirs(os.path.dirname(hook), exist_ok=True)
        with open(hook, "w") as f:
            f.write(f"#!/bin/sh\n[ -e \"$WT\" ] && exit 0\n{script}\n")
        os.chmod(hook, 0o755)

    def test_a_label_failure_undoes_the_claim_and_the_card_can_be_claimed_again(self):
        r = self.claim(fail="--add-label status: in progress")
        self.assert_undone(r)
        self.assertIn("step 'label' failed", r.stderr)
        self.assertIn("gh down", r.stderr)
        self.assertFalse(os.path.exists(self.co.worktree))
        self.assertEqual(self.edits()[-1], "--add-label status: ready --remove-label status: in progress")
        again = self.claim()
        self.assertEqual(again.returncode, 0, again.stderr)
        self.assertEqual(json.loads(again.stdout)["pr"], "https://example.test/pull/9")

    def test_a_card_in_progress_already_keeps_that_label(self):
        self.assert_undone(self.claim(fail="--remove-label status: ready", labels=("status: in progress", "status: ready")))
        self.assertEqual(self.edits()[-1], "--add-label status: ready")

    def test_a_card_whose_labels_the_claim_does_not_change_gets_no_label_undo(self):
        self.assert_undone(self.claim(fail="issue edit", labels=("status: in progress",)))
        self.assertEqual(len(self.edits()), 1)

    def test_someone_elses_worktree_in_the_way_is_left_alone(self):
        self.before_the_worktree('git worktree add -q -b theirs "$WT" && echo work > "$WT/work.txt"')
        r = self.claim()
        self.assert_undone(r)
        self.assertIn("step 'worktree' failed", r.stderr)
        self.assertIn("left alone", r.stderr)
        self.assertTrue(os.path.exists(os.path.join(self.co.worktree, "work.txt")))
        self.assertEqual(self.co.git(self.co.worktree, "rev-parse", "--abbrev-ref", "HEAD"), "theirs")

    def test_changes_in_the_claims_worktree_are_never_deleted(self):
        r = self.claim(fail="--add-label status: in progress", first='echo work > "$WT/work.txt"')
        self.assertEqual(r.returncode, 1)
        self.assertIn("not undone, by hand", r.stderr)
        self.assertIn("rm_worktree.mjs", r.stderr)
        self.assertTrue(os.path.exists(os.path.join(self.co.worktree, "work.txt")))
        self.assertEqual(self.on_origin(), "")

    def test_a_worktree_step_that_fails_before_it_makes_one(self):
        self.before_the_worktree('echo "in the way" > "$WT"')
        r = self.claim()
        self.assert_undone(r)
        self.assertIn("step 'worktree' failed", r.stderr)
        self.assertTrue(os.path.isfile(self.co.worktree))

    def test_a_failed_pr_or_comment_only_warns(self):
        for fail, what in (("pr create", "draft PR"), ("issue comment", "card comment")):
            with self.subTest(what):
                r = self.claim(fail=fail)
                self.assertEqual(r.returncode, 0, r.stderr)
                self.assertIn(f"{what} failed, the claim stands: gh down", r.stderr)
                self.assertIn(f"by hand: gh {fail}", r.stderr)
                self.assertEqual(json.loads(r.stdout)["branch"], BRANCH)
                self.assertTrue(self.on_origin())
            self.tearDown()
            self.setUp()

    def test_a_card_whose_pr_was_closed_unmerged_is_claimed_again(self):
        LocalStateTests.closed_pr(self)
        r = self.claim()
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertIn("#3 keeps its old commits", r.stderr)
        self.assertIn(self.co.git(self.co.worktree, "rev-parse", "HEAD"), self.on_origin())


if __name__ == "__main__":
    unittest.main()
