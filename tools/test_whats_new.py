"""tools/release/whats_new.mjs: a made-up history of tags, and which release each news file's line lands in."""
import json
import os
import pathlib
import subprocess
import tempfile
import unittest

TOOLS = pathlib.Path(__file__).resolve().parent
SCRIPT = TOOLS / "release" / "whats_new.mjs"
BEFORE, OUT = "tools/release/shipped_before.json", "unity/Assets/StreamingAssets/whats-new.json"


def line(title="A thing", **card):
    return json.dumps({"title": title, "line": "It does a thing.", **card})


class WhatsNewTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = pathlib.Path(folder.name, "repo")
        (self.root / OUT).parent.mkdir(parents=True)
        self.git("init", "-q")
        self.commit("2027-01-01", {BEFORE: "{}", "news/README.md": "how"})

    def git(self, *args, day=None):
        env = {**os.environ, **({"GIT_COMMITTER_DATE": f"{day}T23:30:00-0500"} if day else {})}
        subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "core.autocrlf=false",
                        "-c", "commit.gpgsign=false", *args], cwd=self.root, env=env, check=True, capture_output=True)

    def commit(self, day, files, tag=None):
        for name, text in files.items():
            (self.root / name).parent.mkdir(parents=True, exist_ok=True)
            (self.root / name).write_text(text, encoding="utf-8")
        self.git("add", "-A")
        self.git("commit", "-q", "--allow-empty", "-m", "change", day=day)
        if tag:
            self.git("tag", tag)

    def run_script(self, *args, root=None):
        return subprocess.run(["node", str(SCRIPT), "--root", str(root or self.root), *args], capture_output=True, text=True, encoding="utf-8")

    def page(self, *args):
        """(version, day, ids) of each release on the page, and what the run printed"""
        ran = self.run_script(*args)
        self.assertEqual(ran.returncode, 0, ran.stderr)
        data = json.loads((self.root / OUT).read_text(encoding="utf-8"))
        return [(r["version"], r["day"], [n["id"] for n in r["news"]]) for r in data["releases"]], ran.stdout

    def refused(self, text, *args, root=None):
        ran = self.run_script(*args, root=root)
        self.assertEqual(ran.returncode, 1, ran.stdout)
        self.assertIn("::error::", ran.stderr)
        self.assertIn(text, ran.stderr)

    def test_each_line_lands_in_the_first_release_that_holds_it(self):
        self.commit("2027-01-02", {"news/FEAT-1.json": line()}, "0.9.0")
        self.commit("2027-01-05", {"news/FEAT-2.json": line(), "news/BUG-3.json": line()})
        self.commit("2027-01-06", {}, "0.10.0")
        self.commit("2027-01-07", {"news/FEAT-4.json": line()})
        self.assertEqual(self.page()[0], [(None, None, ["FEAT-4"]), ("0.10.0", "2027-01-06", ["FEAT-2", "BUG-3"]),
                                          ("0.9.0", "2027-01-02", ["FEAT-1"])], "0.10 is above 0.9")

    def test_a_line_edited_or_moved_later_keeps_its_first_release(self):
        self.commit("2027-01-02", {"news/FEAT-1.json": line(), "news/FEAT-2.json": line()}, "0.5.0")
        self.commit("2027-01-03", {"news/FEAT-1.json": line("Better words")}, "0.5.1")
        (self.root / "news" / "2027").mkdir()
        self.git("mv", "news/FEAT-2.json", "news/2027/FEAT-2.json")
        self.commit("2027-01-04", {"news/2027/FEAT-3.json": line()}, "0.5.2")
        self.assertEqual(self.page()[0], [("0.5.2", "2027-01-04", ["FEAT-3"]), ("0.5.0", "2027-01-02", ["FEAT-2", "FEAT-1"])])
        self.assertIn("Better words", (self.root / OUT).read_text(encoding="utf-8"))

    def test_the_release_being_built_gets_what_no_tag_holds_and_the_day_its_tag_will_have(self):
        self.commit("2027-01-02", {"news/FEAT-1.json": line()}, "0.5.0")
        self.commit("2027-01-04", {"news/FEAT-2.json": line()})
        built, said = self.page("--version", "0.6.0")
        self.assertEqual(built[0], ("0.6.0", "2027-01-04", ["FEAT-2"]))
        self.assertIn("0.6.0 brings FEAT-2", said)
        self.git("tag", "0.6.0")
        self.assertEqual(self.page()[0], built, "the next build says the same")
        self.assertEqual(self.page("--version", "0.6.0")[0], built, "and so does a re-run of the release's own jobs")

    def test_a_release_with_nothing_for_a_player_says_so_and_is_left_out(self):
        self.commit("2027-01-02", {"news/FEAT-1.json": line()}, "0.5.0")
        self.commit("2027-01-03", {"tools/x.py": "x"})
        releases, said = self.page("--version", "0.5.1")
        self.assertEqual(releases, [("0.5.0", "2027-01-02", ["FEAT-1"])])
        self.assertIn("::notice::What's new: 0.5.1 brings nothing", said)
        self.assertEqual(self.run_script("--notes", "0.5.1").stdout, "")

    def test_cards_come_before_small_changes(self):
        self.commit("2027-01-02", {"news/FEAT-3.json": line(), "news/FEAT-1.json": line(does="park"), "news/FEAT-2.json": line(does="gear")})
        self.assertEqual(self.page()[0], [(None, None, ["FEAT-2", "FEAT-1", "FEAT-3"])])

    def test_what_came_out_before_the_news_files_is_where_the_map_says(self):
        self.commit("2027-01-02", {}, "0.4.0")
        self.commit("2027-01-03", {}, "0.4.1")
        self.commit("2027-01-04", {BEFORE: '{"0.4.1": ["FEAT-2", "old-name"], "0.4.0": ["FEAT-1"]}', "news/old-name.json": line(),
                                   **{f"news/FEAT-{n}.json": line() for n in (1, 2, 3)}}, "0.4.2")
        self.assertEqual(self.page()[0], [("0.4.2", "2027-01-04", ["FEAT-3"]), ("0.4.1", "2027-01-03", ["FEAT-2", "old-name"]),
                                          ("0.4.0", "2027-01-02", ["FEAT-1"])])

    def test_a_tag_that_is_no_release_or_not_in_this_history_counts_for_nothing(self):
        self.commit("2027-01-02", {}, "0.5.0")
        self.git("checkout", "-q", "-b", "side")
        self.commit("2027-01-03", {"news/FEAT-1.json": line()}, "0.5.1")
        self.git("tag", "try-1")
        self.git("checkout", "-q", "-")
        self.commit("2027-01-04", {"news/FEAT-1.json": line()})
        self.assertEqual(self.page()[0], [(None, None, ["FEAT-1"])])

    def test_the_notes_are_the_lines_of_that_release_alone(self):
        self.commit("2027-01-02", {"news/FEAT-1.json": line("Old")}, "0.5.0")
        self.commit("2027-01-03", {"news/FEAT-2.json": line("Lamps")})
        self.assertEqual(self.run_script("--notes", "0.6.0").stdout, "## What's new\n- **Lamps**: It does a thing.\n")

    def test_a_version_that_is_not_the_next_one_is_refused(self):
        self.commit("2027-01-02", {}, "0.5.0")
        self.commit("2027-01-03", {})
        for version in ("0.5.0", "0.4.9"):
            self.refused(f"{version} is not above 0.5.0", "--version", version)
        self.refused("not X.Y.Z", "--version", "next")

    def test_a_build_by_hand_goes_on_as_no_release_and_the_workflows_does_not(self):
        self.commit("2027-01-02", {"news/FEAT-1.json": line()}, "0.5.0")
        self.commit("2027-01-03", {"news/FEAT-2.json": line()})
        call = (f"import {{ write }} from '{SCRIPT.as_uri()}'; write(process.argv[1], '0.5.0', process.argv[2] === 'by hand');")
        for how in ("by hand", "release"):
            ran = subprocess.run(["node", "--input-type=module", "-e", call, str(self.root), how], capture_output=True, text=True)
            self.assertEqual(ran.returncode, 0 if how == "by hand" else 1, ran.stderr)
            self.assertIn("0.5.0 is not above 0.5.0", ran.stderr)
        self.assertEqual(json.loads((self.root / OUT).read_text(encoding="utf-8"))["version"], None)
        workflow = (TOOLS.parent / ".github" / "workflows" / "release-build.yml").read_text(encoding="utf-8")
        self.assertIn('package.mjs --version "$VER" --release ', workflow)
        self.assertIn("!flag('--release')", (TOOLS / "release" / "package.mjs").read_text(encoding="utf-8"))

    def test_a_checkout_with_no_history_or_no_tags_is_refused(self):
        self.commit("2027-01-02", {}, "0.4.0")
        self.commit("2027-01-03", {BEFORE: '{"0.4.0": ["FEAT-1"]}', "news/FEAT-1.json": line()})
        shallow = self.root.parent / "shallow"
        self.git("clone", "-q", "--depth", "1", self.root.as_uri(), str(shallow))
        self.refused("shallow", root=shallow)
        self.git("tag", "-d", "0.4.0")
        self.refused("no release tag 0.4.0")

    def test_a_file_that_would_not_read_well_is_refused_by_name(self):
        for name, text, why in (
                ("FEAT-1", "{", "FEAT-1.json"), ("FEAT-1", "[]", "not a JSON object"), ("lamps", line(), "named for its card"),
                ("FEAT-1", '{"title": "A"}', "no line"), ("FEAT-1", line("See #12"), "plain text"), ("FEAT-1", line("<b>Big"), "plain text"),
                ("FEAT-1", line("Follows FEAT-923"), "plain text"), ("FEAT-1", line("See github.com/x"), "plain text"),
                ("FEAT-1", line("x" * 41), "over 40"), ("FEAT-1", line(does="fly"), "does is one of"), ("FEAT-1", line(rwo="a"), "no 'rwo'"),
                ("FEAT-1", line(does="switch"), "settings row"), ("FEAT-1", line(foundAt="Vail"), "is for a card"),
                ("FEAT-1", line(does="park", keyWords="{0}"), "go together")):
            with self.subTest(text):
                file = self.root / "news" / f"{name}.json"
                file.write_text(text, encoding="utf-8")
                self.refused(why, "--check")
                file.unlink()

    def test_the_repos_own_news_files_are_good(self):
        ran = self.run_script("--check", root=TOOLS.parent)
        self.assertEqual(ran.returncode, 0, ran.stderr)


if __name__ == "__main__":
    unittest.main()
