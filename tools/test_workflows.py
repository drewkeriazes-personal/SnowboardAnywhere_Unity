"""Guards on .github/workflows (run by CI's tools tests): every action runs on node24, app tokens use client-id."""
import glob
import os
import re
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# The first major of each action whose action.yml runs on node24; GitHub warns on every run of an older one and
# will stop running node20 actions. A SHA pin carries its version in the trailing comment. An action not listed
# fails until its action.yml is checked and it is added.
NODE24_FLOOR = {"actions/checkout": 5, "actions/setup-dotnet": 5, "actions/cache": 5,
                "actions/upload-artifact": 6, "actions/download-artifact": 7,
                "actions/create-github-app-token": 3, "actions/add-to-project": 2,
                "game-ci/unity-builder": 5, "game-ci/unity-test-runner": 4,
                "anthropics/claude-code-action": 1}     # composite; its one inner action (setup-bun v2.2.0) is node24

USES = re.compile(r"\s*(?:-\s*)?uses:\s*([\w.-]+/[\w.-]+)(?:/[\w./-]+)?@(\S+)(?:\s*#\s*(\S+))?")


def workflow_files():
    return sorted(glob.glob(os.path.join(ROOT, ".github", "workflows", "*.yml")))


def old_actions(lines):
    """(line number, line) for each `uses:` below its action's node24 floor, unlisted, or with no v<major>."""
    old = []
    for n, line in enumerate(lines, 1):
        m = USES.match(line)
        if not m:
            continue
        major = re.match(r"v(\d+)", m[3] or m[2])
        if not major or int(major[1]) < NODE24_FLOOR.get(m[1], 10**6):
            old.append((n, line.strip()))
    return old


def app_id_inputs(lines):
    """Line numbers of `app-id:` inputs in create-github-app-token steps (v3 deprecates it; `client-id` takes
    the App ID too)."""
    hits, in_token_step = [], False
    for n, line in enumerate(lines, 1):
        if re.match(r"\s*-\s", line):
            in_token_step = False
        if "create-github-app-token@" in line:
            in_token_step = True
        elif in_token_step and re.match(r"\s*app-id:", line):
            hits.append(n)
    return hits


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read().splitlines()


class Node24Tests(unittest.TestCase):
    def test_every_action_is_on_a_node24_major(self):
        old = [f"{os.path.basename(p)}:{n}: {line}" for p in workflow_files() for n, line in old_actions(read(p))]
        self.assertEqual(old, [])

    def test_workflows_are_found(self):
        self.assertTrue(any(USES.match(line) for p in workflow_files() for line in read(p)))

    def test_old_major_is_flagged_at_any_indent(self):
        lines = ["      - uses: actions/cache@v4", "        uses: actions/upload-artifact@v4", "  uses: actions/cache@v6"]
        self.assertEqual([n for n, _ in old_actions(lines)], [1, 2])

    def test_sha_pin_reads_the_comment(self):
        sha = "f2c1f1fa649a891be84948ea89b5dfba1526ef05"
        lines = [f"- uses: actions/add-to-project@{sha} # v1.0.2", f"- uses: actions/add-to-project@{sha} # v2.0.1"]
        self.assertEqual([n for n, _ in old_actions(lines)], [1])

    def test_unlisted_action_or_no_major_is_flagged(self):
        lines = ["- uses: someone/new-action@v9", "- uses: actions/cache@main",
                 "- uses: actions/cache@0123456789abcdef0123456789abcdef01234567"]
        self.assertEqual([n for n, _ in old_actions(lines)], [1, 2, 3])

    def test_comments_and_other_keys_are_not_uses(self):
        self.assertEqual(old_actions(["# uses: actions/cache@v1", "  statuses: write"]), [])


class AppTokenTests(unittest.TestCase):
    def test_app_tokens_name_the_app_by_client_id(self):
        hits = [f"{os.path.basename(p)}:{n}" for p in workflow_files() for n in app_id_inputs(read(p))]
        self.assertEqual(hits, [])

    def test_app_id_in_a_token_step_is_flagged(self):
        lines = ["      - uses: actions/create-github-app-token@v3", "        with:",
                 "          app-id: ${{ secrets.X }}", "      - uses: other/step@v1", "        with:", "          app-id: 1"]
        self.assertEqual(app_id_inputs(lines), [3])


if __name__ == "__main__":
    unittest.main()
